using AIHub.Api.Tests.Altyapi;
using AIHub.Application.Abstractions;
using AIHub.Domain.Logs;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0021, R-1 ve R-3: parti tek işlemde yazılır (hepsi ya da hiçbiri); partideki ve depodaki tekrarlar atlanır.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class LogEntryDeposuTestleri(ContainerFixture containers)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static LogEntry Kayit(string servis, string mesaj, string? metadata = null) =>
        LogEntry.Create(Guid.CreateVersion7(), servis, LogLevel.Warning, mesaj, "Ex", "at X", metadata,
            DateTimeOffset.UtcNow.AddSeconds(-1), DateTimeOffset.UtcNow).Value;

    private async Task<T> DepoIleAsync<T>(Func<ILogEntryRepository, Task<T>> is_)
    {
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false };
        await using var scope = factory.Services.CreateAsyncScope();
        return await is_(scope.ServiceProvider.GetRequiredService<ILogEntryRepository>());
    }

    [Fact]
    public async Task Parti_tek_islemde_yazilir_tekrarlar_atlanir_alanlar_korunur()
    {
        var servis = TestVerisi.YeniServisAdi();
        var onceden = Kayit(servis, "onceden");
        var a = Kayit(servis, "a", """{"k":1}""");
        var b = Kayit(servis, "b");

        await DepoIleAsync(async depo =>
        {
            await depo.AddIfAbsentAsync(onceden, Ct);
            // Partide önceden yazılmış kayıt ve aynı kaydın ikinci teslimi de var.
            await depo.AddRangeIfAbsentAsync([a, b, a, onceden], Ct);
            return 0;
        });

        var kayitlar = await TestVerisi.KayitlariOkuAsync(containers, servis);
        Assert.Equal(3, kayitlar.Count);
        var okunan = Assert.Single(kayitlar, k => k.Id == a.Id);
        Assert.Equal(("a", "Warning", "Ex", "at X"), (okunan.Message, okunan.Level, okunan.ExceptionType, okunan.StackTrace));
        Assert.Equal("""{"k": 1}""", okunan.Metadata);
        Assert.Equal(a.ReceivedAt.ToUnixTimeMilliseconds(), okunan.ReceivedAt.ToUnixTimeMilliseconds());
        // a ve b aynı işlemde yazıldı; önceden yazılan ayrı işlemdeydi.
        Assert.Equal(2, await IslemSayisiAsync(servis));
    }

    [Fact]
    public async Task Partide_kalici_veri_hatasi_varsa_hicbir_kayit_yazilmaz()
    {
        var servis = TestVerisi.YeniServisAdi();

        var hata = await Assert.ThrowsAnyAsync<Exception>(() => DepoIleAsync<int>(async depo =>
        {
            await depo.AddRangeIfAbsentAsync([Kayit(servis, "gecerli"), Kayit(servis, "a\0b")], Ct);
            return 0;
        }));

        Assert.Equal("22021", (hata as PostgresException ?? hata.InnerException as PostgresException)?.SqlState);
        Assert.Empty(await TestVerisi.KayitlariOkuAsync(containers, servis));
    }

    private async Task<long> IslemSayisiAsync(string servis)
    {
        await using var ds = NpgsqlDataSource.Create(containers.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand("SELECT count(DISTINCT xmin::text) FROM log_entries WHERE service_name = $1");
        cmd.Parameters.AddWithValue(servis);
        return (long)(await cmd.ExecuteScalarAsync(Ct))!;
    }
}
