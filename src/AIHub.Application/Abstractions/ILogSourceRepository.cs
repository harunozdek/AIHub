using AIHub.Domain.LogSources;

namespace AIHub.Application.Abstractions;

public enum AddLogSourceOutcome
{
    Added,
    ServiceNameTaken,
}

/// <summary>Listedeki kaynak ve o ServiceName'in iptal edilmemiş bir anahtarı olup olmadığı (Spec 0017, R-5).</summary>
public sealed record LogSourceListItem(LogSource Source, bool HasActiveKey);

public interface ILogSourceRepository
{
    Task<IReadOnlyList<LogSourceListItem>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Kaynağı ve ilk anahtarının hash'ini tek işlemde ekler. ServiceName zaten bir kaynaksa (yarışta da)
    /// hiçbir şey eklenmez (Spec 0017, R-1, R-2).
    /// </summary>
    Task<AddLogSourceOutcome> AddWithKeyAsync(LogSource source, byte[] keyHash, CancellationToken cancellationToken);

    /// <summary>
    /// Kaynak satırı kilitliyken o ServiceName'in iptal edilmemiş bütün anahtarlarını <paramref name="now"/> ile iptal
    /// eder, <paramref name="newKeyHash"/> verilmişse tek yeni anahtar ekler ve <paramref name="apply"/>'ı kaynağa
    /// uygular; hepsi tek işlemdedir. Aynı anda iki yenileme sıraya girer, sonunda tek aktif anahtar kalır
    /// (Spec 0017, R-4, R-5). Kaynak yoksa <c>false</c> döner.
    /// </summary>
    Task<bool> ReplaceKeyAsync(Guid id, byte[]? newKeyHash, DateTimeOffset now, Action<LogSource> apply, CancellationToken cancellationToken);
}
