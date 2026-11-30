using AIHub.Application.Abstractions;
using AIHub.Domain.LogSources;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AIHub.Infrastructure.Persistence;

/// <summary>
/// Log kaynakları ve anahtarları (Spec 0017). Anahtarlar <c>service_api_keys</c>'te kalır; log kabulü
/// (<see cref="ApiKeyStore"/>) bu depodan habersizdir. Aktif/İptal durumu anahtarlardan hesaplanır.
/// </summary>
internal sealed class LogSourceRepository(AIHubDbContext db) : ILogSourceRepository
{
    public async Task<IReadOnlyList<LogSourceListItem>> ListAsync(CancellationToken cancellationToken)
    {
        var sources = await db.LogSources.AsNoTracking().ToListAsync(cancellationToken);
        var active = (await db.ServiceApiKeys.AsNoTracking()
                .Where(k => k.RevokedAt == null)
                .Select(k => k.ServiceName)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        return sources.Select(s => new LogSourceListItem(s, active.Contains(s.ServiceName))).ToArray();
    }

    public async Task<AddLogSourceOutcome> AddWithKeyAsync(LogSource source, byte[] keyHash, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.LogSources.AnyAsync(s => s.ServiceName == source.ServiceName, cancellationToken))
        {
            return AddLogSourceOutcome.ServiceNameTaken;
        }

        // Kaynağı olmayan ama anahtarı olan bir ad (aktarımdan sonra veritabanına elle eklenmiş anahtar, plan 0017
        // risk 3): eski anahtar iptal edilir; kaynağın en fazla bir aktif anahtarı olur (R-4).
        await RevokeActiveKeysAsync(source.ServiceName, source.CreatedAt, cancellationToken);
        db.LogSources.Add(source);
        db.ServiceApiKeys.Add(NewKey(source.ServiceName, keyHash, source.CreatedAt));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Aynı ad o arada eklendi: işlem geri alınır (iptal dahil), hiçbir şey değişmez.
            db.ChangeTracker.Clear();
            return AddLogSourceOutcome.ServiceNameTaken;
        }

        await transaction.CommitAsync(cancellationToken);
        return AddLogSourceOutcome.Added;
    }

    public async Task<bool> ReplaceKeyAsync(Guid id, byte[]? newKeyHash, DateTimeOffset now, Action<LogSource> apply, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM log_sources WHERE id = {id} FOR UPDATE", cancellationToken);
        var source = await db.LogSources.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (source is null)
        {
            return false;
        }

        // Bağlam satırı daha önce izlemiş olabilir: kilit alındıktan sonraki hal okunur.
        await db.Entry(source).ReloadAsync(cancellationToken);
        await RevokeActiveKeysAsync(source.ServiceName, now, cancellationToken);
        if (newKeyHash is not null)
        {
            db.ServiceApiKeys.Add(NewKey(source.ServiceName, newKeyHash, now));
        }

        apply(source);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private Task<int> RevokeActiveKeysAsync(string serviceName, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var revokedAt = now.ToUniversalTime();
        return db.ServiceApiKeys
            .Where(k => k.ServiceName == serviceName && k.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(k => k.RevokedAt, revokedAt), cancellationToken);
    }

    private static ServiceApiKey NewKey(string serviceName, byte[] hash, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        ServiceName = serviceName,
        KeyHash = hash,
        CreatedAt = now.ToUniversalTime(),
    };
}
