using AIHub.Application.Abstractions;

namespace AIHub.Application.LogSources;

/// <summary>
/// Boşaltılmayı bekleyen kullanım (Spec 0018). Anahtar başına tek satır tutar; gönderim sayısı ne olursa olsun yalnızca
/// aktif anahtar sayısı kadar büyür (anahtarı doğrulanmamış istek buraya hiç gelmez). İş parçacığı güvenlidir.
/// </summary>
public sealed class KeyUsageBuffer : IKeyUsageRecorder
{
    private readonly Lock _lock = new();
    private Dictionary<Guid, KeyUsage> _pending = [];

    public void Record(Guid keyId, string serviceName, DateTimeOffset at)
    {
        lock (_lock)
        {
            Merge(new KeyUsage(keyId, serviceName, at, at));
        }
    }

    public bool IsEmpty
    {
        get
        {
            lock (_lock)
            {
                return _pending.Count == 0;
            }
        }
    }

    /// <summary>Bekleyen kullanımın hepsini alır ve tamponu boşaltır.</summary>
    public IReadOnlyList<KeyUsage> TakeAll()
    {
        lock (_lock)
        {
            var all = _pending.Values.ToList();
            _pending = [];
            return all;
        }
    }

    /// <summary>Boşaltılamayan kullanımı geri koyar; bu arada gelen kullanımla birleşir, hiçbir zaman bilgi kaybetmez.</summary>
    public void PutBack(IEnumerable<KeyUsage> usages)
    {
        lock (_lock)
        {
            foreach (var usage in usages)
            {
                Merge(usage);
            }
        }
    }

    private void Merge(KeyUsage usage)
    {
        _pending[usage.KeyId] = _pending.TryGetValue(usage.KeyId, out var existing)
            ? existing with
            {
                FirstAt = usage.FirstAt < existing.FirstAt ? usage.FirstAt : existing.FirstAt,
                LastAt = usage.LastAt > existing.LastAt ? usage.LastAt : existing.LastAt,
            }
            : usage;
    }
}
