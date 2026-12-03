using System.Text.Json;
using AIHub.Domain.Logs;
using Npgsql;

namespace AIHub.Infrastructure.Queue;

/// <summary>RabbitMQ tüketicisinin ve Redis boşaltıcısının paylaştığı çözme ve hata sınıflandırma kuralları.</summary>
internal static class QueuedMessages
{
    /// <summary>Mesaj gövdesini kayda çevirir; okunamıyorsa ya da kayıt geçersizse null döner (ölü mesaja gider, R-4).</summary>
    public static LogEntry? TryDecode(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            var result = JsonSerializer.Deserialize<QueuedLogEntry>(utf8Json)?.ToLogEntry();
            return result is { IsSuccess: true } ? result.Value : null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>SQLSTATE sınıfı 22 (data exception): veri kendisi geçersiz, yeniden denemek sonucu değiştirmez.</summary>
    public static bool IsPermanentDataError(Exception ex) =>
        (ex as PostgresException ?? ex.InnerException as PostgresException)?.SqlState.StartsWith("22", StringComparison.Ordinal) == true;
}
