using System.Diagnostics;
using AIHub.Application.Ingestion;
using AIHub.Infrastructure.Queue;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AIHub.Infrastructure.Messaging;

/// <summary>
/// RabbitMQ kuyruğundan okuyup kalıcı depoya yazar (Spec 0020, ADR 0004). Kayıpsızlık şuna dayanır: bir mesaj
/// yalnızca depo yazımı ya da ölü mesaj kuyruğuna onaylı yayın bittikten sonra onaylanır (ack). Onaylanmamış mesaj,
/// kanal kapanınca (yeniden başlatma, bağlantı kopması) aracıda kuyruğa geri döner ve yeniden teslim edilir;
/// depo idempotent olduğu için ikinci satır oluşmaz (R-2, R-3).
/// </summary>
internal sealed class RabbitMqLogConsumer(
    IConnectionFactory factory,
    IServiceScopeFactory scopeFactory,
    IOptions<IngestionOptions> options,
    ILogger<RabbitMqLogConsumer> logger) : BackgroundService
{
    private readonly IngestionOptions _options = options.Value;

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
                // gecikmesiz bir yeniden bağlanma döngüsü ve log seli üretmesin (review 1, N-3).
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

    /// <summary>Bağlanır, tüketir ve bağlantı ya da kanal kapanana dek bekler; kapanınca döner ve döngü yeniden kurar.</summary>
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

        var consumer = new AsyncEventingBasicConsumer(channel);
        // Aracı tüketiciyi kanal açıkken de iptal edebilir (ör. kuyruk silinince basic.cancel). Kanal kapanmadığı
        // için yalnızca kapanışı beklemek tüketimi sessizce durdururdu; tüketici yeniden kurulur (review 1, F-1).
        consumer.UnregisteredAsync += (_, _) =>
        {
            // Kanal kapanırken (normal kapanış, bağlantı kopması) istemci de bu olayı tetikler; o durumda neden kapanıştır
            // ve ayrıca loglanır. Uyarı yalnızca kanal açıkken gelen gerçek iptal için yazılır (review 2, NIT-1).
            if (channel.IsOpen)
            {
                logger.LogWarning("RabbitMQ tüketicisi aracı tarafından iptal edildi (ör. kuyruk silindi); yeniden kurulacak.");
            }

            broken.TrySetResult();
            return Task.CompletedTask;
        };
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                await HandleAsync(channel, delivery, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Kapanış: mesaj onaylanmadı, kanal kapanınca aracıda kuyruğa döner.
            }
            catch (Exception ex)
            {
                // Onaylanamayan mesaj kanalda takılı kalmasın: kanal yeniden kurulur, mesaj yeniden teslim edilir.
                logger.LogWarning(ex, "Mesaj {MessageId} işlenemedi; kanal yeniden kurulacak.", delivery.BasicProperties.MessageId);
                broken.TrySetResult();
            }
        };

        await channel.BasicConsumeAsync(_options.QueueName, autoAck: false, consumer, stoppingToken);
        await broken.Task.WaitAsync(stoppingToken);
        logger.LogWarning("RabbitMQ tüketim oturumu bitti ({Reason}); yeniden bağlanılacak.", channel.CloseReason?.ReplyText ?? "tüketici iptal edildi");
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        // Gövde yalnızca bu çağrı süresince geçerlidir; ölü mesaja yayın için kopyalanır.
        var body = delivery.Body.ToArray();
        var entry = QueuedMessages.TryDecode(body);

        if (entry is null)
        {
            // Okunamayan mesaj kuyruğu tıkamasın; incelenmek üzere ölü mesaj kuyruğuna taşınır (R-4).
            await DeadLetterAsync(channel, delivery, body, "çözülemedi", stoppingToken);
        }
        else
        {
            await PersistWithRetryAsync(channel, delivery, body, entry, stoppingToken);
        }

        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
    }

    /// <summary>
    /// Geçici depo hatasında mesaj onaylanmadan elde tutulur ve artan aralıkla yeniden denenir (plan 0020, risk 5):
    /// depo yokken yeni mesaj çekmenin anlamı yoktur ve geri kuyruğa koyma döngüsü aracıyı boşuna meşgul eder.
    /// </summary>
    private async Task PersistWithRetryAsync(
        IChannel channel, BasicDeliverEventArgs delivery, byte[] body, Domain.Logs.LogEntry entry, CancellationToken stoppingToken)
    {
        var retryDelay = _options.PollInterval;
        while (true)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PersistLogHandler>().HandleAsync(entry, stoppingToken);
                return;
            }
            catch (Exception ex) when (QueuedMessages.IsPermanentDataError(ex))
            {
                // Depo bu kaydı hiçbir denemede kabul etmeyecek; arkasındakileri durdurmasın (R-4).
                logger.LogError(ex, "Mesaj {MessageId} depoya yazılamaz.", delivery.BasicProperties.MessageId);
                await DeadLetterAsync(channel, delivery, body, "depo reddetti", stoppingToken);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Kayıt depoya yazılamadı; {Delay} sonra yeniden denenecek. Mesaj onaylanmadan bekler.", retryDelay);
                await Task.Delay(retryDelay, stoppingToken);
                retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, _options.MaxRetryDelay.Ticks));
            }
        }
    }

    /// <summary>
    /// Ölü mesaj kuyruğuna onaylı yayın; asıl mesaj ancak bundan sonra onaylanır, böylece taşıma sırasında da mesaj
    /// kaybolmaz (ADR 0004).
    /// </summary>
    private async Task DeadLetterAsync(
        IChannel channel, BasicDeliverEventArgs delivery, byte[] body, string reason, CancellationToken stoppingToken)
    {
        logger.LogError("Mesaj {MessageId} ölü mesaj kuyruğuna taşındı: {Reason}.", delivery.BasicProperties.MessageId, reason);
        var headers = new Dictionary<string, object?> { [LogQueueTopology.ReasonHeader] = reason };
        await channel.BasicPublishAsync(
            exchange: "",
            routingKey: _options.DeadLetterQueueName,
            mandatory: true,
            basicProperties: LogQueueTopology.PersistentMessage(delivery.BasicProperties.MessageId, headers),
            body: body,
            cancellationToken: stoppingToken);
    }
}
