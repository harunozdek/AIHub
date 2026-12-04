using System.Diagnostics;
using System.Threading.Channels;
using AIHub.Application.Ingestion;
using AIHub.Domain.Logs;
using AIHub.Infrastructure.Queue;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AIHub.Infrastructure.Messaging;

/// <summary>
/// RabbitMQ kuyruğundan partiler hâlinde okuyup kalıcı depoya yazar (Spec 0020, Spec 0021, ADR 0004).
/// <list type="bullet">
/// <item>Teslim geri çağrısı mesajı yalnızca oturumun iç kuyruğuna koyar. Kanalı (yayın, ack) yalnızca parti döngüsü
/// kullanır.</item>
/// <item>Parti <see cref="IngestionOptions.BatchSize"/>'a ulaşınca ya da ilk mesajından
/// <see cref="IngestionOptions.BatchMaxWait"/> geçince işlenir ve tek işlemde yazılır (R-1, R-2).</item>
/// <item>Kayıpsızlık: parti ancak depo yazımı ve ölü mesaj yayınları bittikten sonra tek bir toplu ack
/// (<c>multiple</c>) ile onaylanır. Onaylanmamış mesajlar kanal kapanınca aracıda kuyruğa döner ve yeniden teslim
/// edilir; depo idempotent olduğu için ikinci satır oluşmaz (R-3).</item>
/// </list>
/// </summary>
internal sealed class RabbitMqLogConsumer(
    IConnectionFactory factory,
    IServiceScopeFactory scopeFactory,
    IOptions<IngestionOptions> options,
    ILogger<RabbitMqLogConsumer> logger) : BackgroundService
{
    private readonly IngestionOptions _options = options.Value;

    /// <summary>Teslim edilen mesajın parti döngüsüne geçen kopyası; gövde geri çağrı bitince geçersiz olur.</summary>
    private sealed record Teslim(ulong Tag, string? MessageId, byte[] Body);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retryDelay = _options.PollInterval;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var started = Stopwatch.GetTimestamp();
                await ConsumeUntilBrokenAsync(stoppingToken);

                // Kısa ömürlü oturumlardan sonra da artan aralıkla beklenir: kanalı her seferinde kıran bir durum
                // gecikmesiz bir yeniden bağlanma döngüsü ve log seli üretmesin (0020 review 1, N-3).
                if (Stopwatch.GetElapsedTime(started) > _options.MaxRetryDelay)
                {
                    retryDelay = _options.PollInterval;
                }

                await Task.Delay(retryDelay, stoppingToken);
                retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, _options.MaxRetryDelay.Ticks));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Aracı kapalıyken backend açık kalır (R-6); bağlantı artan aralıkla yeniden denenir.
                logger.LogWarning(ex, "RabbitMQ kuyruğu okunamıyor; {Delay} sonra yeniden denenecek.", retryDelay);
                await Task.Delay(retryDelay, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
                retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, _options.MaxRetryDelay.Ticks));
            }
        }
    }

    /// <summary>Bağlanır, tüketir ve bağlantı, kanal ya da parti döngüsü kırılana dek bekler; sonra döner ve döngü yeniden kurar.</summary>
    private async Task ConsumeUntilBrokenAsync(CancellationToken stoppingToken)
    {
        await using var connection = await factory.CreateConnectionAsync("AIHub.Api.consumer", stoppingToken);
        await using var channel = await connection.CreateChannelAsync(LogQueueTopology.ConfirmedChannel, stoppingToken);
        await LogQueueTopology.DeclareAsync(channel, _options, stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: (ushort)_options.PrefetchCount, global: false, stoppingToken);

        var broken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, _) =>
        {
            broken.TrySetResult();
            return Task.CompletedTask;
        };

        // Oturuma ait iç kuyruk: prefetch onu zaten sınırlar. Oturum bitince içindekiler onaylanmadan bırakılır.
        var inbox = Channel.CreateUnbounded<Teslim>(new UnboundedChannelOptions { SingleReader = true });
        var consumer = new AsyncEventingBasicConsumer(channel);
        // Aracı tüketiciyi kanal açıkken de iptal edebilir (ör. kuyruk silinince basic.cancel). Kanal kapanmadığı
        // için yalnızca kapanışı beklemek tüketimi sessizce durdururdu; tüketici yeniden kurulur (0020 review 1, F-1).
        consumer.UnregisteredAsync += (_, _) =>
        {
            // Kanal kapanırken (normal kapanış, bağlantı kopması) istemci de bu olayı tetikler; o durumda neden kapanıştır
            // ve ayrıca loglanır. Uyarı yalnızca kanal açıkken gelen gerçek iptal için yazılır (0020 review 2, NIT-1).
            if (channel.IsOpen)
            {
                logger.LogWarning("RabbitMQ tüketicisi aracı tarafından iptal edildi (ör. kuyruk silindi); yeniden kurulacak.");
            }

            broken.TrySetResult();
            return Task.CompletedTask;
        };
        consumer.ReceivedAsync += (_, delivery) =>
        {
            inbox.Writer.TryWrite(new Teslim(delivery.DeliveryTag, delivery.BasicProperties.MessageId, delivery.Body.ToArray()));
            return Task.CompletedTask;
        };

        using var session = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var batches = RunBatchesAsync(channel, inbox.Reader, session.Token);
        try
        {
            await channel.BasicConsumeAsync(_options.QueueName, autoAck: false, consumer, stoppingToken);
            await Task.WhenAny(broken.Task, batches).WaitAsync(stoppingToken);
            if (batches.IsFaulted)
            {
                // Onaylanamayan parti kanalda takılı kalmasın: kanal yeniden kurulur, parti yeniden teslim edilir.
                logger.LogWarning(batches.Exception?.GetBaseException(), "Parti işlenemedi; kanal yeniden kurulacak.");
            }
            else
            {
                logger.LogWarning("RabbitMQ tüketim oturumu bitti ({Reason}); yeniden bağlanılacak.",
                    channel.CloseReason?.ReplyText ?? "tüketici iptal edildi");
            }
        }
        finally
        {
            // Parti döngüsü kanal kapanmadan durdurulur; yarım parti onaylanmaz ve aracıda kuyruğa döner (plan 0021, risk 7).
            inbox.Writer.TryComplete();
            await session.CancelAsync();
            await batches.ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    /// <summary>
    /// İlk mesajı bekler; sonra parti <see cref="IngestionOptions.BatchSize"/>'a ulaşana ya da ilk mesajdan
    /// <see cref="IngestionOptions.BatchMaxWait"/> geçene dek toplar ve işler (R-1, R-2).
    /// </summary>
    private async Task RunBatchesAsync(IChannel channel, ChannelReader<Teslim> inbox, CancellationToken cancellationToken)
    {
        while (true)
        {
            var batch = new List<Teslim> { await inbox.ReadAsync(cancellationToken) };
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                wait.CancelAfter(_options.BatchMaxWait);
                try
                {
                    while (batch.Count < _options.BatchSize)
                    {
                        if (inbox.TryRead(out var next))
                        {
                            batch.Add(next);
                        }
                        else if (!await inbox.WaitToReadAsync(wait.Token))
                        {
                            break;
                        }
                    }
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // Bekleme süresi doldu: eldekiler yazılır.
                }
            }

            await ProcessBatchAsync(channel, batch, cancellationToken);
        }
    }

    private async Task ProcessBatchAsync(IChannel channel, List<Teslim> batch, CancellationToken cancellationToken)
    {
        var valid = new List<(Teslim Delivery, LogEntry Entry)>(batch.Count);
        var deadLetters = new List<(Teslim Delivery, string Reason)>();
        foreach (var delivery in batch)
        {
            if (QueuedMessages.TryDecode(delivery.Body) is { } entry)
            {
                valid.Add((delivery, entry));
            }
            else
            {
                // Okunamayan mesaj partiyi tıkamasın; incelenmek üzere ölü mesaj kuyruğuna taşınır (R-4).
                deadLetters.Add((delivery, "çözülemedi"));
            }
        }

        await PersistBatchWithRetryAsync(valid, deadLetters, cancellationToken);

        // Ölü mesajlar ancak parti yazımı bittikten sonra, ack'ten hemen önce yayınlanır: parti uzun bir depo kesintisinde
        // elde tutulurken oturum kırılırsa aynı mesaj ölü kuyruğa ikinci kez düşmez (review 1, F-2).
        foreach (var (delivery, reason) in deadLetters)
        {
            await DeadLetterAsync(channel, delivery, reason, cancellationToken);
        }

        // Toplu ack, partideki en büyük etikete kadar bütün mesajları onaylar (plan 0021, risk 4). Önceki partiler zaten
        // onaylıdır. Teslim sırasına güvenilmez: ileride tüketici eşzamanlılığı artırılırsa da onaysız mesaj kalmaz
        // (review 1, F-4).
        await channel.BasicAckAsync(batch.Max(d => d.Tag), multiple: true, cancellationToken);
    }

    /// <summary>
    /// Parti tek işlemde yazılır. Geçici depo hatasında parti onaylanmadan elde tutulur ve bütünüyle artan aralıkla
    /// yeniden denenir (R-3; plan 0020, risk 5). Kalıcı veri hatasında hangi kaydın bozuk olduğu bilinmez: parti tek
    /// tek yazılır ve yalnızca reddedilen kayıt ölü mesaja gider (R-4; plan 0021, risk 5).
    /// </summary>
    private async Task PersistBatchWithRetryAsync(
        List<(Teslim Delivery, LogEntry Entry)> valid, List<(Teslim Delivery, string Reason)> deadLetters, CancellationToken cancellationToken)
    {
        if (valid.Count == 0)
        {
            return;
        }

        var retryDelay = _options.PollInterval;
        while (true)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PersistLogHandler>()
                    .HandleBatchAsync(valid.Select(v => v.Entry).ToArray(), cancellationToken);
                return;
            }
            catch (Exception ex) when (QueuedMessages.IsPermanentDataError(ex))
            {
                logger.LogWarning(ex, "{Count} kayıtlık parti kalıcı bir veri hatası yüzünden yazılamadı; kayıtlar tek tek yazılacak.", valid.Count);
                foreach (var (delivery, entry) in valid)
                {
                    if (!await PersistOneWithRetryAsync(delivery, entry, cancellationToken))
                    {
                        deadLetters.Add((delivery, "depo reddetti"));
                    }
                }

                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "{Count} kayıtlık parti depoya yazılamadı; {Delay} sonra yeniden denenecek. Mesajlar onaylanmadan bekler.",
                    valid.Count, retryDelay);
                await Task.Delay(retryDelay, cancellationToken);
                retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, _options.MaxRetryDelay.Ticks));
            }
        }
    }

    /// <summary>Kaydı kendi işleminde yazar; depo kalıcı olarak reddederse false döner (ölü mesaja gidecek).</summary>
    private async Task<bool> PersistOneWithRetryAsync(Teslim delivery, LogEntry entry, CancellationToken cancellationToken)
    {
        var retryDelay = _options.PollInterval;
        while (true)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PersistLogHandler>().HandleAsync(entry, cancellationToken);
                return true;
            }
            catch (Exception ex) when (QueuedMessages.IsPermanentDataError(ex))
            {
                // Depo bu kaydı hiçbir denemede kabul etmeyecek; partinin geri kalanını durdurmasın (R-4).
                logger.LogError(ex, "Mesaj {MessageId} depoya yazılamaz.", delivery.MessageId);
                return false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Kayıt depoya yazılamadı; {Delay} sonra yeniden denenecek. Mesaj onaylanmadan bekler.", retryDelay);
                await Task.Delay(retryDelay, cancellationToken);
                retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, _options.MaxRetryDelay.Ticks));
            }
        }
    }

    /// <summary>
    /// Ölü mesaj kuyruğuna onaylı yayın; asıl mesaj ancak partinin ack'iyle onaylanır, böylece taşıma sırasında da
    /// mesaj kaybolmaz (ADR 0004).
    /// </summary>
    private async Task DeadLetterAsync(IChannel channel, Teslim delivery, string reason, CancellationToken cancellationToken)
    {
        logger.LogError("Mesaj {MessageId} ölü mesaj kuyruğuna taşındı: {Reason}.", delivery.MessageId, reason);
        var headers = new Dictionary<string, object?> { [LogQueueTopology.ReasonHeader] = reason };
        await channel.BasicPublishAsync(
            exchange: "",
            routingKey: _options.DeadLetterQueueName,
            mandatory: true,
            basicProperties: LogQueueTopology.PersistentMessage(delivery.MessageId, headers),
            body: delivery.Body,
            cancellationToken: cancellationToken);
    }
}
