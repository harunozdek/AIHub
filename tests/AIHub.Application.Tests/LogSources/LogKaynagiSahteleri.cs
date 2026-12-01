using AIHub.Application.Abstractions;
using AIHub.Domain.LogSources;

namespace AIHub.Application.Tests.LogSources;

/// <summary>Bellekte log kaynakları ve anahtar hash'leri. Bir ServiceName'in birden çok aktif anahtarı olabilir (aktarım, R-5).</summary>
internal sealed class SahteLogKaynagiDeposu : ILogSourceRepository
{
    public List<LogSource> Sources { get; } = [];

    public List<(string ServiceName, byte[] Hash, bool Active)> Keys { get; } = [];

    public Task<IReadOnlyList<LogSourceListItem>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LogSourceListItem>>(
            [.. Sources.Select(s => new LogSourceListItem(s, Keys.Any(k => k.ServiceName == s.ServiceName && k.Active)))]);

    public Task<AddLogSourceOutcome> AddWithKeyAsync(LogSource source, byte[] keyHash, CancellationToken cancellationToken)
    {
        if (Sources.Any(s => s.ServiceName == source.ServiceName))
        {
            return Task.FromResult(AddLogSourceOutcome.ServiceNameTaken);
        }

        Sources.Add(source);
        Keys.Add((source.ServiceName, keyHash, true));
        return Task.FromResult(AddLogSourceOutcome.Added);
    }

    public Task<bool> ReplaceKeyAsync(Guid id, byte[]? newKeyHash, DateTimeOffset now, Action<LogSource> apply, CancellationToken cancellationToken)
    {
        var source = Sources.SingleOrDefault(s => s.Id == id);
        if (source is null)
        {
            return Task.FromResult(false);
        }

        for (var i = 0; i < Keys.Count; i++)
        {
            if (Keys[i].ServiceName == source.ServiceName)
            {
                Keys[i] = Keys[i] with { Active = false };
            }
        }

        if (newKeyHash is not null)
        {
            Keys.Add((source.ServiceName, newKeyHash, true));
        }

        apply(source);
        return Task.FromResult(true);
    }
}

/// <summary>Sıradaki anahtarı belirli bir değerle üretir; hash ham değerin baytlarıdır.</summary>
internal sealed class SiraliAnahtarUretici : IApiKeyFactory
{
    private int _sira;

    public NewApiKey Create()
    {
        var raw = $"aih_test{++_sira:D4}";
        return new NewApiKey(raw, System.Text.Encoding.UTF8.GetBytes("hash:" + raw));
    }
}
