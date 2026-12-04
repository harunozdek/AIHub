using System.Diagnostics;
using AIHub.Infrastructure.Queue;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIHub.Infrastructure.Messaging;

/// <summary>
/// Kuyruk üst sınırı (Spec 0021, R-5; plan 0021 risk 1, karar c). Kuyrukta bekleyen mesaj sayısı
/// <see cref="IngestionOptions.MaxQueueLength"/>'e ulaşmışsa yeni gönderim yayınlanmaz ve 503 alır.
/// <list type="bullet">
/// <item>Derinlik <see cref="IngestionOptions.QueueDepthCacheTtl"/> boyunca önbellekte tutulur; her gönderim aracıya
/// ek bir gidiş-dönüş yapmaz. Bu yüzden sınır yaklaşıktır: en çok önbellek süresi ve derinlik okuma süresi içinde gelenler kadar aşılabilir
/// (spec revizyon 1).</item>
/// <item>Aynı anda tek yenileme yapılır; yenileme sürerken öteki gönderimler son bilinen değeri kullanır.</item>
/// <item>Derinlik okunamazsa (kuyruk henüz yok, aracı erişilemez) gönderim engellenmez; aracı erişilemezse yayının
/// kendisi 503 alır.</item>
/// <item>Sebep her gönderimde değil, yalnızca doluluk durumu değiştiğinde loglanır; "altına indi" için %5 pay vardır.</item>
/// </list>
/// </summary>
internal sealed class QueueDepthGuard(RabbitMqConnection rabbit, IOptions<IngestionOptions> options, ILogger<QueueDepthGuard> logger)
{
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private long _depth = -1;
    private long _readAt;
    private int _loggedFull;

    /// <summary>Kuyruk sınıra ulaşmışsa true; gönderim kabul edilmemelidir.</summary>
    public async Task<bool> IsFullAsync(CancellationToken cancellationToken)
    {
        var ttl = options.Value.QueueDepthCacheTtl;
        var depth = Interlocked.Read(ref _depth);
        var fresh = depth >= 0 && Stopwatch.GetElapsedTime(Interlocked.Read(ref _readAt)) < ttl;
        if (!fresh)
        {
            // İlk okumada değer yoktur: beklenir. Sonrasında yenilemeyi tek bir gönderim yapar, ötekiler beklemez.
            var acquired = depth < 0
                ? await _refresh.WaitAsync(Timeout.InfiniteTimeSpan, cancellationToken)
                : _refresh.Wait(0, CancellationToken.None);
            if (acquired)
            {
                try
                {
                    depth = await ReadDepthAsync(cancellationToken);
                }
                finally
                {
                    _refresh.Release();
                }
            }
        }

        if (depth < 0)
        {
            return false;
        }

        var max = options.Value.MaxQueueLength;
        var full = depth >= max;
        LogTransition(depth, max, full);
        return full;
    }

    /// <summary>
    /// Doluluk geçişini loglar. Kabul kararı payın dışındadır (sınırda her zaman 503). Yalnızca "altına indi" logu
    /// sınırın %95'inin altında yazılır: kuyruk sınırda gidip gelirken log seli oluşmaz (review 1, F-3).
    /// </summary>
    private void LogTransition(long depth, long max, bool full)
    {
        if (full)
        {
            if (Interlocked.CompareExchange(ref _loggedFull, 1, 0) == 0)
            {
                logger.LogWarning("Log kuyruğu üst sınıra ulaştı ({Depth}/{Max}); yeni gönderimler 503 alacak.", depth, max);
            }
        }
        else if (depth < max * 0.95 && Interlocked.CompareExchange(ref _loggedFull, 0, 1) == 1)
        {
            logger.LogInformation("Log kuyruğu üst sınırın altına indi ({Depth}/{Max}); gönderimler yeniden kabul ediliyor.", depth, max);
        }
    }

    private async Task<long> ReadDepthAsync(CancellationToken cancellationToken)
    {
        try
        {
            long depth = await rabbit.GetQueueDepthAsync(options.Value.QueueName, cancellationToken);
            Interlocked.Exchange(ref _depth, depth);
            Interlocked.Exchange(ref _readAt, Stopwatch.GetTimestamp());
            return depth;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Kuyruk henüz bildirilmemiş ya da aracı erişilemez: sınır uygulanamaz, yayın yolu karar verir.
            logger.LogDebug(ex, "Log kuyruğunun derinliği okunamadı; üst sınır bu gönderimde uygulanmadı.");
            return Interlocked.Read(ref _depth);
        }
    }
}
