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
/// <item>İlk kullanım: işaretlenmemiş anahtarlar <c>SELECT … WHERE first_used_at IS NULL ORDER BY id FOR UPDATE</c> ile
/// kimlik sırasıyla kilitlenir. Aynı anahtarı aynı anda işleyen ikinci işlem (aynı anda gelen ilk gönderimler, birden çok
/// Api örneği) birincinin commit'ini bekler ve satırı artık dolu bulur. Kaydı yazılan anahtarlar ayrı bir <c>UPDATE</c> ile
/// işaretlenir; bağlantı kaydı yalnızca bir kez yazılır (AC-2).</item>
/// <item>Her anahtarın bağlantı kaydı ayrı yazılır; yalnızca yazılabilen anahtar işaretlenir. Yazılamayan anahtar işaretsiz
/// kalır ve sonraki boşaltmada yeniden denenir. Kuyruğa yazılıp commit'in başarısız olduğu nadir durumda kayıt ikinci kez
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

            var tx = (NpgsqlTransaction)transaction.GetDbTransaction();
            var firstAtById = usages.ToDictionary(u => u.KeyId, u => u.FirstAt.ToUniversalTime());

            // İşaretlenmemiş anahtarlar kimlik sırasıyla kilitlenir: iki Api örneği aynı anahtarları farklı sırada getirse de
            // kilitlenme (deadlock) olmaz (0018 review 1 N-2). Aynı anahtarı aynı anda işleyen ikinci işlem burada bekler ve
            // birincinin commit'inden sonra satırı dolu bulur (AC-2).
            var candidates = new List<(Guid Id, string ServiceName)>();
            await using (var lockCandidates = new NpgsqlCommand(
                "SELECT id, service_name FROM service_api_keys WHERE id = ANY(@ids) AND first_used_at IS NULL ORDER BY id FOR UPDATE",
                connection,
                tx))
            {
                lockCandidates.Parameters.AddWithValue("ids", firstAtById.Keys.ToArray());
                await using var reader = await lockCandidates.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    candidates.Add((reader.GetGuid(0), reader.GetString(1)));
                }
            }

            // Her anahtarın kaydı ayrı yazılır; yalnızca yazılabilenler işaretlenir. Bir anahtarın kuyruk hatası,
            // kaydı zaten yazılmış başka bir anahtarın işaretini geri almaz (0018 review 1 F-1: yoksa o anahtar sonraki
            // boşaltmada ikinci kez "bağlandı" yazardı). Yazılamayan anahtar işaretsiz kalır, sonraki boşaltmada denenir.
            // Kuyruğa yazmaya başlandıktan sonra iptal dikkate alınmaz: kayıt yazılıp işlem kapanış iptaliyle geri alınsaydı,
            // kapanıştaki son boşaltma kaydı ikinci kez yazardı (0018 review 1 F-2). Kalan adımlar kısadır, kuyruk yayın
            // süresi (Ingestion:PublishTimeout, Spec 0020) ve PostgreSQL zaman aşımlarıyla sınırlıdır.
            var marked = new List<Guid>();
            foreach (var (id, serviceName) in candidates)
            {
                if (await TryWriteAsync(writeConnectionLog, serviceName))
                {
                    marked.Add(id);
                }
            }

            if (marked.Count > 0)
            {
                await using var mark = new NpgsqlCommand(
                    """
                    UPDATE service_api_keys k
                    SET first_used_at = v.at
                    FROM unnest(@ids, @ats) AS v(id, at)
                    WHERE k.id = v.id
                    """,
                    connection,
                    tx);
                mark.Parameters.AddWithValue("ids", marked.ToArray());
                mark.Parameters.AddWithValue("ats", marked.Select(id => firstAtById[id]).ToArray());
                await mark.ExecuteNonQueryAsync(CancellationToken.None);
            }

            await transaction.CommitAsync(CancellationToken.None);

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
            await advance.ExecuteNonQueryAsync(CancellationToken.None);

            // Son alınma her durumda ilerletilir; yazılamayan bağlantı kaydı varsa sonuç false olur ve kullanım yeniden
            // denenir (işaretlenenler tekrar yazılmaz, ilerletme tekrarlanabilir).
            return marked.Count == candidates.Count;
        }
        catch (Exception ex) when (ex is DbException or TimeoutException || ex.InnerException is DbException or TimeoutException)
        {
            logger.LogWarning(ex, "Anahtar kullanımı depoya yazılamadı.");
            return false;
        }
    }

    /// <summary>
    /// Bir anahtarın kaydını yazar; beklenmeyen bir hata o anahtar için "yazılamadı" sayılır. Hata yukarı çıksaydı işlem geri
    /// alınır ve aynı boşaltmada kaydı zaten yazılmış anahtarlar işaretsiz kalıp sonraki boşaltmada ikinci kez "bağlandı"
    /// yazardı (0018 review 2 N-a).
    /// </summary>
    private async Task<bool> TryWriteAsync(Func<string, CancellationToken, Task<bool>> writeConnectionLog, string serviceName)
    {
        try
        {
            return await writeConnectionLog(serviceName, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Bağlantı kaydı yazılamadı; sonraki boşaltmada yeniden denenecek.");
            return false;
        }
    }
}
