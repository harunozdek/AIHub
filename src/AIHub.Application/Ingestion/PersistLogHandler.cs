using AIHub.Application.Abstractions;
using AIHub.Domain.Logs;

namespace AIHub.Application.Ingestion;

/// <summary>
/// Kuyruk tüketicisinin kullanım senaryosu: kuyruktan gelen (zaten maskelenmiş) kayıtları kalıcı depoya
/// yazar. Depo hatası exception olarak yukarı çıkar; tüketici kaydı onaylamaz ve yeniden dener (R-7).
/// AI analizi tetikleme (BR-5) ileride bu noktaya eklenir.
/// </summary>
public sealed class PersistLogHandler(ILogEntryRepository repository)
{
    /// <summary>Tek kayıt: geçiş boşaltması ve partideki kalıcı hatanın ayrıştırılması (Spec 0021, R-4).</summary>
    public Task HandleAsync(LogEntry entry, CancellationToken cancellationToken) =>
        repository.AddIfAbsentAsync(entry, cancellationToken);

    /// <summary>Bir parti tek işlemde yazılır (Spec 0021, R-1). Boş parti depoya gitmez.</summary>
    public Task HandleBatchAsync(IReadOnlyList<LogEntry> entries, CancellationToken cancellationToken) =>
        entries.Count == 0 ? Task.CompletedTask : repository.AddRangeIfAbsentAsync(entries, cancellationToken);
}
