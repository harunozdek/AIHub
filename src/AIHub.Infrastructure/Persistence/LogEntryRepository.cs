using AIHub.Application.Abstractions;
using AIHub.Domain.Logs;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace AIHub.Infrastructure.Persistence;

internal sealed class LogEntryRepository(AIHubDbContext db) : ILogEntryRepository
{
    // ON CONFLICT DO NOTHING: kuyruk aynı kaydı ikinci kez teslim ederse (ACK'ten önce çökme)
    // ikinci satır oluşmaz ve mevcut satır güncellenmez (Spec 0001, R-6 ve R-9).
    public Task AddIfAbsentAsync(LogEntry entry, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO log_entries (id, service_name, level, message, exception_type, stack_trace, metadata, occurred_at, received_at)
            VALUES ({entry.Id}, {entry.ServiceName}, {entry.Level.ToString()}, {entry.Message}, {entry.ExceptionType},
                    {entry.StackTrace}, CAST({entry.Metadata} AS jsonb), {entry.OccurredAt}, {entry.ReceivedAt})
            ON CONFLICT (id) DO NOTHING
            """,
            cancellationToken);

    /// <summary>
    /// Parti tek bir SQL deyimiyle yazılır (Spec 0021, R-1): tek deyim tek işlemdir, ya bütün satırlar eklenir ya
    /// hiçbiri; N kayıt için tek gidiş-dönüş yapılır. Aynı partide aynı kimlik birden çok kez varsa (aynı mesajın
    /// yeniden teslimi) yalnızca biri gönderilir; zaten var olan kimlikler atlanır (R-3).
    /// </summary>
    public Task AddRangeIfAbsentAsync(IReadOnlyList<LogEntry> entries, CancellationToken cancellationToken)
    {
        var unique = entries.DistinctBy(e => e.Id).ToArray();
        if (unique.Length == 0)
        {
            return Task.CompletedTask;
        }

        return db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO log_entries (id, service_name, level, message, exception_type, stack_trace, metadata, occurred_at, received_at)
            SELECT u.id, u.service_name, u.level, u.message, u.exception_type, u.stack_trace, CAST(u.metadata AS jsonb),
                   u.occurred_at, u.received_at
            FROM unnest(@ids, @services, @levels, @messages, @exceptionTypes, @stackTraces, @metadata, @occurredAt, @receivedAt)
                 AS u(id, service_name, level, message, exception_type, stack_trace, metadata, occurred_at, received_at)
            ON CONFLICT (id) DO NOTHING
            """,
            [
                Array("ids", NpgsqlDbType.Uuid, unique.Select(e => e.Id).ToArray()),
                Array("services", NpgsqlDbType.Text, unique.Select(e => e.ServiceName).ToArray()),
                Array("levels", NpgsqlDbType.Text, unique.Select(e => e.Level.ToString()).ToArray()),
                Array("messages", NpgsqlDbType.Text, unique.Select(e => e.Message).ToArray()),
                Array("exceptionTypes", NpgsqlDbType.Text, unique.Select(e => e.ExceptionType).ToArray()),
                Array("stackTraces", NpgsqlDbType.Text, unique.Select(e => e.StackTrace).ToArray()),
                Array("metadata", NpgsqlDbType.Text, unique.Select(e => e.Metadata).ToArray()),
                Array("occurredAt", NpgsqlDbType.TimestampTz, unique.Select(e => e.OccurredAt).ToArray()),
                Array("receivedAt", NpgsqlDbType.TimestampTz, unique.Select(e => e.ReceivedAt).ToArray()),
            ],
            cancellationToken);
    }

    private static NpgsqlParameter Array(string name, NpgsqlDbType elementType, object values) =>
        new(name, NpgsqlDbType.Array | elementType) { Value = values };
}
