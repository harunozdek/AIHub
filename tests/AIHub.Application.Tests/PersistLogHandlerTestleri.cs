using AIHub.Application.Abstractions;
using AIHub.Application.Ingestion;
using AIHub.Domain.Logs;

namespace AIHub.Application.Tests;

// Spec 0021, R-1: parti depoya tek çağrıyla (tek işlem) gider; boş parti depoya gitmez.
public sealed class PersistLogHandlerTestleri
{
    private sealed class SayanDepo : ILogEntryRepository
    {
        public List<IReadOnlyList<LogEntry>> Partiler { get; } = [];

        public int TekKayitCagrisi { get; private set; }

        public Task AddIfAbsentAsync(LogEntry entry, CancellationToken cancellationToken)
        {
            TekKayitCagrisi++;
            return Task.CompletedTask;
        }

        public Task AddRangeIfAbsentAsync(IReadOnlyList<LogEntry> entries, CancellationToken cancellationToken)
        {
            Partiler.Add(entries);
            return Task.CompletedTask;
        }
    }

    private static LogEntry Kayit(int i) =>
        LogEntry.Create(Guid.CreateVersion7(), "svc", LogLevel.Info, $"m{i}", null, null, null, null, DateTimeOffset.UtcNow).Value;

    [Fact]
    public async Task Parti_depoya_tek_cagriyla_gider()
    {
        var depo = new SayanDepo();
        var parti = Enumerable.Range(0, 3).Select(Kayit).ToArray();

        await new PersistLogHandler(depo).HandleBatchAsync(parti, CancellationToken.None);

        Assert.Same(parti, Assert.Single(depo.Partiler));
        Assert.Equal(0, depo.TekKayitCagrisi);
    }

    [Fact]
    public async Task Bos_parti_depoya_gitmez()
    {
        var depo = new SayanDepo();

        await new PersistLogHandler(depo).HandleBatchAsync([], CancellationToken.None);

        Assert.Empty(depo.Partiler);
    }
}
