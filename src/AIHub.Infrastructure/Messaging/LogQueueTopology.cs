using AIHub.Infrastructure.Queue;
using RabbitMQ.Client;

namespace AIHub.Infrastructure.Messaging;

/// <summary>
/// Log kuyruklarının bildirimi (ADR 0004): ana kuyruk ve ölü mesaj kuyruğu kalıcı (durable) klasik kuyruklardır.
/// Bildirim idempotenttir; yayıncı ve tüketici her yeni kanalda çağırır, hangisi önce açılırsa kuyruğu o kurar.
/// </summary>
internal static class LogQueueTopology
{
    /// <summary>Ölü mesaja taşınma sebebi (R-4); yönetim arayüzünde mesaj başlığında görünür.</summary>
    public const string ReasonHeader = "x-aihub-reason";

    /// <summary>Publisher confirm açık ve izlenen kanal: yayın, aracı mesajı kalıcı olarak alana dek bekler (R-1).</summary>
    public static CreateChannelOptions ConfirmedChannel { get; } =
        new(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);

    public static async Task DeclareAsync(IChannel channel, IngestionOptions options, CancellationToken cancellationToken)
    {
        await channel.QueueDeclareAsync(options.QueueName, durable: true, exclusive: false, autoDelete: false,
            arguments: null, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(options.DeadLetterQueueName, durable: true, exclusive: false, autoDelete: false,
            arguments: null, cancellationToken: cancellationToken);
    }

    /// <summary>Kalıcı mesaj: aracı yeniden başlasa da kuyrukta kalır (R-3).</summary>
    public static BasicProperties PersistentMessage(string? messageId, IDictionary<string, object?>? headers = null) => new()
    {
        Persistent = true,
        ContentType = "application/json",
        MessageId = messageId,
        Headers = headers,
    };
}
