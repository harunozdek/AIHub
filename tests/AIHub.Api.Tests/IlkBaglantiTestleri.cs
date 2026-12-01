using System.Security.Cryptography;
using AIHub.Api.Tests.Altyapi;
using AIHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0018: ilk bağlantı kaydı ve son log alınma. Her test kendi boş veritabanında çalışır; böylece AIHub.Api'nin
// bağlantı kayıtları ve kaynak satırları başka testlerle karışmaz. Aktarım testi migration'ı bir önceki sürüme kadar
// uygular (plan 0018 risk 2).
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class IlkBaglantiTestleri(ContainerFixture containers) : IAsyncLifetime
{
    private const string OncekiMigration = "20261130122425_LogKaynaklari";
    private static readonly DateTimeOffset Simdi = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private AIHubFactory _factory = null!;
    private string _baglanti = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        _factory = new AIHubFactory(containers)
        {
            ConsumerEnabled = false,
            MigrateOnStartup = false,
            PostgresConnectionOverride = _baglanti,
        };
        _ = _factory.Services;
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private async Task MigrateAsync(string? hedef = null)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AIHubDbContext>();
        await db.GetService<IMigrator>().MigrateAsync(hedef, Ct);
    }

    private async Task<T?> TekDegerAsync<T>(string sql, params object[] degerler)
    {
        await using var ds = NpgsqlDataSource.Create(_baglanti);
        await using var cmd = ds.CreateCommand(sql);
        foreach (var deger in degerler)
        {
            cmd.Parameters.AddWithValue(deger);
        }

        var sonuc = await cmd.ExecuteScalarAsync(Ct);
        return sonuc is null or DBNull ? default : (T)sonuc;
    }

    private async Task KomutAsync(string sql, params object[] degerler) => await TekDegerAsync<object>(sql, degerler);

    private async Task AnahtarEkleAsync(string servisAdi, DateTimeOffset? iptal = null) =>
        await KomutAsync(
            "INSERT INTO service_api_keys (id, service_name, key_hash, created_at, revoked_at) VALUES ($1, $2, $3, $4, $5)",
            Guid.CreateVersion7(),
            servisAdi,
            RandomNumberGenerator.GetBytes(32),
            Simdi.AddDays(-30),
            iptal is { } i ? i : DBNull.Value);

    private async Task LogEkleAsync(string servisAdi, DateTimeOffset alinma) =>
        await KomutAsync(
            "INSERT INTO log_entries (id, service_name, level, message, received_at) VALUES ($1, $2, 'Info', 'm', $3)",
            Guid.CreateVersion7(alinma),
            servisAdi,
            alinma);

    private async Task KaynakEkleAsync(string servisAdi) =>
        await KomutAsync(
            "INSERT INTO log_sources (id, service_name, created_at, created_by, key_action, key_action_at, key_action_by) " +
            "VALUES ($1, $2, $3, $4, 'Generated', $3, $4)",
            Guid.CreateVersion7(),
            servisAdi,
            Simdi.AddDays(-30),
            Guid.Empty);

    /// <summary>
    /// Plan 0018 risk 2: bu spec'ten önce log göndermiş anahtarlar "kullanılmış" sayılır, geriye dönük bağlantı kaydı
    /// üretmez. Kaynağın son log alınması o adın en yeni kaydıdır. Logu olmayan ad ve iptal edilmiş anahtar boş kalır.
    /// </summary>
    [Fact]
    public async Task Aktarim_logu_olan_aktif_anahtari_kullanilmis_sayar_ve_son_alinmayi_doldurur()
    {
        await MigrateAsync(OncekiMigration);
        await KaynakEkleAsync("loglu");
        await AnahtarEkleAsync("loglu");
        await AnahtarEkleAsync("loglu", iptal: Simdi.AddDays(-20));
        await LogEkleAsync("loglu", Simdi.AddDays(-10));
        await LogEkleAsync("loglu", Simdi.AddDays(-2));
        await KaynakEkleAsync("logsuz");
        await AnahtarEkleAsync("logsuz");

        await MigrateAsync();

        Assert.Equal(
            Simdi.AddDays(-10).UtcDateTime,
            await TekDegerAsync<DateTime>("SELECT first_used_at FROM service_api_keys WHERE service_name = 'loglu' AND revoked_at IS NULL"));
        Assert.Equal(
            0L,
            await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE service_name = 'loglu' AND revoked_at IS NOT NULL AND first_used_at IS NOT NULL"));
        Assert.Equal(
            Simdi.AddDays(-2).UtcDateTime,
            await TekDegerAsync<DateTime>("SELECT last_log_received_at FROM log_sources WHERE service_name = 'loglu'"));
        Assert.Equal(
            0L,
            await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE service_name = 'logsuz' AND first_used_at IS NOT NULL"));
        Assert.Equal(
            0L,
            await TekDegerAsync<long>("SELECT count(*) FROM log_sources WHERE service_name = 'logsuz' AND last_log_received_at IS NOT NULL"));
    }

    [Fact]
    public async Task Migration_geri_alinabilir()
    {
        await MigrateAsync();
        await MigrateAsync(OncekiMigration);

        Assert.Equal(
            0L,
            await TekDegerAsync<long>(
                "SELECT count(*) FROM information_schema.columns WHERE column_name IN ('first_used_at', 'last_log_received_at')"));
    }
}
