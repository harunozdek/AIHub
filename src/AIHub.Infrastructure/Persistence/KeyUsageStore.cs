using System.Data.Common;
using AIHub.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AIHub.Infrastructure.Persistence;

/// <summary>
/// Kullanımı kalıcı yapar (Spec 0018).
/// <list type="bullet">
/// <item>İlk kullanım: <c>UPDATE … WHERE first_used_at IS NULL RETURNING</c> satır kilidiyle sıralanır. Aynı anahtarı aynı
/// anda işaretlemeye çalışan ikinci işlem (aynı anda gelen ilk gönderimler, birden çok Api örneği), birincinin commit'ini
/// bekler ve satırı artık dolu bulur. Bağlantı kaydı yalnızca bir kez yazılır (AC-2).</item>
/// <item>Bağlantı kaydı kuyruğa, işaretle aynı işlem içinde yazılır. Kuyruk yazılamazsa işlem geri alınır ve kayıt bir
/// sonraki boşaltmada yeniden denenir. Kuyruğa yazılıp commit'in başarısız olduğu nadir durumda kayıt ikinci kez
/// yazılabilir; kayıp kayıttan daha az zararlıdır (plan 0018 risk 4).</item>
/// <item>Son log alınma, <c>GREATEST</c> ile yalnızca ileri alınır.</item>
/// </list>
/// </summary>
internal sealed class KeyUsageStore(IDbContextFactory<AIHubDbContext> contexts, ILogger<KeyUsageStore> logger) : IKeyUsageStore
{
    public async Task<bool> RecordAsync(
        IReadOnlyCollection<KeyUsage> usages,
        Func<string, CancellationToken, Task<bool>> writeConnectionLog,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await contexts.CreateDbContextAsync(cancellationToken);
            // Bağlantı açıkça açılır: EF, kendi açtığı bağlantıyı işlem bitince kapatır; son alınma güncellemesi işlemden
            // sonra aynı bağlantıda koşar.
            await db.Database.OpenConnectionAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();

            var firstUses = new List<string>();
            await using (var mark = new NpgsqlCommand(
                """
                UPDATE service_api_keys k
                SET first_used_at = v.at
                FROM unnest(@ids, @ats) AS v(id, at)
                WHERE k.id = v.id AND k.first_used_at IS NULL
                RETURNING k.service_name
                """,
                connection,
                (NpgsqlTransaction)transaction.GetDbTransaction()))
            {
                mark.Parameters.AddWithValue("ids", usages.Select(u => u.KeyId).ToArray());
                mark.Parameters.AddWithValue("ats", usages.Select(u => u.FirstAt.ToUniversalTime()).ToArray());
                await using var reader = await mark.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    firstUses.Add(reader.GetString(0));
                }
            }

            foreach (var serviceName in firstUses)
            {
                if (!await writeConnectionLog(serviceName, cancellationToken))
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return false;
                }
            }

            await transaction.CommitAsync(cancellationToken);

            var lastBySource = usages.GroupBy(u => u.ServiceName, StringComparer.Ordinal)
                .Select(g => (Name: g.Key, At: g.Max(u => u.LastAt).ToUniversalTime()))
                .ToArray();
            await using var advance = new NpgsqlCommand(
                """
                UPDATE log_sources s
                SET last_log_received_at = GREATEST(s.last_log_received_at, v.at)
                FROM unnest(@names, @ats) AS v(name, at)
                WHERE s.service_name = v.name
                """,
                connection);
            advance.Parameters.AddWithValue("names", lastBySource.Select(x => x.Name).ToArray());
            advance.Parameters.AddWithValue("ats", lastBySource.Select(x => x.At).ToArray());
            await advance.ExecuteNonQueryAsync(cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is DbException or TimeoutException || ex.InnerException is DbException or TimeoutException)
        {
            logger.LogWarning(ex, "Anahtar kullanımı depoya yazılamadı.");
            return false;
        }
    }
}
