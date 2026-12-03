using System.Text.Json;
using AIHub.Application.Abstractions;
using AIHub.Application.Ingestion;
using AIHub.Domain.Common;
using AIHub.Domain.Logs;
using AIHub.Infrastructure.Queue;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace AIHub.Infrastructure.Messaging;

/// <summary>
/// Kabul edilen logu RabbitMQ kuyruğuna kalıcı mesaj olarak yazar (Spec 0020, ADR 0004). Gönderim ancak aracı
/// mesajı kalıcı olarak aldığını onayladıktan sonra kabul edilir (R-1). Bağlantı, yayın ya da onay
/// <see cref="IngestionOptions.PublishTimeout"/> içinde bitmezse ya da aracı reddederse gönderim kabul edilmez:
/// <see cref="IngestionErrors.QueueUnavailable"/> döner, Api 503 verir (R-5).
/// </summary>
internal sealed class RabbitMqLogQueue(
    RabbitMqConnection rabbit,
    QueueDepthGuard depthGuard,
    IOptions<IngestionOptions> options,
    ILogger<RabbitMqLogQueue> logger) : ILogQueue
{
    public async Task<Result<Guid>> EnqueueAsync(LogEntry entry, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(QueuedLogEntry.From(entry));
        var timeout = options.Value.PublishTimeout;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);

        IChannel? channel = null;
        try
        {
            // Spec 0021, R-5: kuyruk sınırdaysa yayınlanmaz. Sebep, dolu/boş geçişinde guard tarafından loglanır.
            if (await depthGuard.IsFullAsync(limit.Token).WaitAsync(limit.Token))
            {
                return Result<Guid>.Failure(IngestionErrors.QueueUnavailable);
            }

            // WaitAsync: istemcinin iptali dinlemediği yerlerde de (askıdaki aracı) süre aşılmaz.
            channel = await rabbit.GetPublishChannelAsync(limit.Token).WaitAsync(limit.Token);
            await channel.BasicPublishAsync(
                    exchange: "",
                    routingKey: options.Value.QueueName,
                    mandatory: true,
                    basicProperties: LogQueueTopology.PersistentMessage(entry.Id.ToString()),
                    body: body,
                    cancellationToken: limit.Token)
                .AsTask()
                .WaitAsync(limit.Token);
            return Result<Guid>.Success(entry.Id);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Kendi hatamız kendi logumuza düşmez: yalnızca süreç logu (docs/conventions.md). İstisna mesajı sunucu
            // adını taşıyabilir ama şifreyi taşımaz (R-11).
            logger.LogWarning(ex, "Kayıt RabbitMQ kuyruğuna yazılamadı; gönderim reddedildi.");
            rabbit.Invalidate(channel);
            return Result<Guid>.Failure(IngestionErrors.QueueUnavailable);
        }
    }
}
