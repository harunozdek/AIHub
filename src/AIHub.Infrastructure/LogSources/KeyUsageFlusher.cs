using AIHub.Application.LogSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIHub.Infrastructure.LogSources;

/// <summary>
/// Kullanım tamponunu düzenli aralıkla boşaltır (Spec 0018). Bir boşaltmanın hatası döngüyü durdurmaz; kullanım tamponda
/// kalır ve sonraki turda yeniden denenir. Düzgün kapanışta son bir boşaltma yapılır (plan 0018 risk 3).
/// </summary>
internal sealed class KeyUsageFlusher(
    KeyUsageBuffer buffer,
    IServiceScopeFactory scopes,
    IOptions<KeyUsageOptions> options,
    ILogger<KeyUsageFlusher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.FlushInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await FlushAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FlushAsync(cancellationToken);
    }

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        // Boş tamponda kapsam açılmaz ve bağımlılık çözülmez: kapanışta henüz kurulmamış bir bağımlılığı (ör. Redis
        // bağlantısı) çözmek, sağlayıcı kapanırken hata verir.
        if (buffer.IsEmpty)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (!await scope.ServiceProvider.GetRequiredService<FlushKeyUsageHandler>().HandleAsync(cancellationToken))
            {
                logger.LogWarning("Anahtar kullanımı kaydedilemedi; sonraki boşaltmada yeniden denenecek.");
            }
        }
        catch (ObjectDisposedException)
        {
            // Servis sağlayıcı (loglayıcı dahil) kapanmış: boşaltma da hata kaydı da yapılamaz. Kullanım kaybolur; ilk
            // bağlantı kaydı bir sonraki gönderimde yazılır (plan 0018 risk 3).
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Anahtar kullanımı boşaltılırken beklenmeyen hata; sonraki boşaltmada yeniden denenecek.");
        }
    }
}
