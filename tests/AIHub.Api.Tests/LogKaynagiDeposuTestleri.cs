using System.Net;
using System.Security.Cryptography;
using AIHub.Api.Tests.Altyapi;
using AIHub.Application.Abstractions;
using AIHub.Domain.LogSources;
using AIHub.Domain.Monitoring;
using AIHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0017 — R-4, R-5 / AC-8 (mevcut anahtarların aktarımı; yenile/iptal o adın bütün anahtarlarını kapatır),
// R-1 ve R-4 yarışları (aynı ad bir kez eklenir; eşzamanlı yenilemede tek aktif anahtar kalır).
// Her test kendi boş veritabanında çalışır; aktarım testi migration'ı bir önceki sürüme kadar uygular.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class LogKaynagiDeposuTestleri(ContainerFixture containers) : IAsyncLifetime
{
    private const string OncekiMigration = "20261125105938_DashboardPencereIndeksleri";
    private static readonly DateTimeOffset Simdi = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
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

    private async Task<T> DepoIleAsync<T>(Func<ILogSourceRepository, Task<T>> islem)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await islem(scope.ServiceProvider.GetRequiredService<ILogSourceRepository>());
    }

    private async Task<string> AnahtarEkleAsync(string servisAdi, DateTimeOffset olusturma, DateTimeOffset? iptal = null)
    {
        var ham = "aih_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        await using var ds = NpgsqlDataSource.Create(_baglanti);
        await using var cmd = ds.CreateCommand(
            "INSERT INTO service_api_keys (id, service_name, key_hash, created_at, revoked_at) VALUES ($1, $2, $3, $4, $5)");
        cmd.Parameters.AddWithValue(Guid.CreateVersion7(olusturma));
        cmd.Parameters.AddWithValue(servisAdi);
        cmd.Parameters.AddWithValue(ApiKeyHasher.Hash(ham));
        cmd.Parameters.AddWithValue(olusturma);
        cmd.Parameters.AddWithValue(iptal is { } i ? i : DBNull.Value);
        await cmd.ExecuteNonQueryAsync(Ct);
        return ham;
    }

    private async Task<long> AktifAnahtarSayisiAsync(string servisAdi)
    {
        await using var ds = NpgsqlDataSource.Create(_baglanti);
        await using var cmd = ds.CreateCommand("SELECT count(*) FROM service_api_keys WHERE service_name = $1 AND revoked_at IS NULL");
        cmd.Parameters.AddWithValue(servisAdi);
        return (long)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private async Task<HttpStatusCode> GonderAsync(string anahtar)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", anahtar);
        using var yanit = await client.GonderAsync(new { level = "Info", message = "deneme" });
        return yanit.StatusCode;
    }

    [Fact]
    public async Task Mevcut_anahtarlar_Sistem_adina_bir_kez_kaynak_olarak_aktarilir()
    {
        await MigrateAsync(OncekiMigration);
        await AnahtarEkleAsync("iki-aktif", Simdi.AddDays(-10));
        await AnahtarEkleAsync("iki-aktif", Simdi.AddDays(-3));
        await AnahtarEkleAsync("hepsi-iptal", Simdi.AddDays(-8), iptal: Simdi.AddDays(-2));
        await AnahtarEkleAsync("hepsi-iptal", Simdi.AddDays(-7), iptal: Simdi.AddDays(-1));
        await AnahtarEkleAsync(new string('u', 201), Simdi.AddDays(-5));
        // AIHub'ın kendi adları kaynak olamaz (E-2): aktarılmaz, anahtarları çalışmaya devam eder (0017 review 1 F-3).
        var apiAnahtari = await AnahtarEkleAsync("AIHub.Api", Simdi.AddDays(-4));
        await AnahtarEkleAsync("AIHub.Panel", Simdi.AddDays(-4));

        await MigrateAsync();
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(apiAnahtari));

        var liste = await DepoIleAsync(d => d.ListAsync(Ct));
        Assert.Equal(["hepsi-iptal", "iki-aktif"], liste.Select(k => k.Source.ServiceName).Order(StringComparer.Ordinal));

        var aktif = liste.Single(k => k.Source.ServiceName == "iki-aktif");
        Assert.True(aktif.HasActiveKey);
        Assert.Equal(SystemActor.Id, aktif.Source.CreatedBy);
        Assert.Equal(Simdi.AddDays(-10), aktif.Source.CreatedAt);
        Assert.Equal(LogSourceKeyAction.Generated, aktif.Source.KeyAction);
        Assert.Equal(Simdi.AddDays(-3), aktif.Source.KeyActionAt);
        Assert.Equal(SystemActor.Id, aktif.Source.KeyActionBy);
        Assert.Equal(7, aktif.Source.Id.Version);

        var iptal = liste.Single(k => k.Source.ServiceName == "hepsi-iptal");
        Assert.False(iptal.HasActiveKey);
        Assert.Equal(LogSourceKeyAction.Revoked, iptal.Source.KeyAction);
        Assert.Equal(Simdi.AddDays(-1), iptal.Source.KeyActionAt);
    }

    [Fact]
    public async Task Iki_aktif_anahtarli_aktarilmis_kaynakta_iptal_ikisini_de_kapatir()
    {
        await MigrateAsync(OncekiMigration);
        var birinci = await AnahtarEkleAsync("eski-iptal", Simdi.AddDays(-10));
        var ikinci = await AnahtarEkleAsync("eski-iptal", Simdi.AddDays(-3));
        await MigrateAsync();
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(birinci));
        var kaynak = (await DepoIleAsync(d => d.ListAsync(Ct))).Single().Source;
        var iptalEden = Guid.CreateVersion7();

        Assert.True(await DepoIleAsync(d => d.ReplaceKeyAsync(kaynak.Id, null, Simdi, s => s.KeyRevoked(iptalEden, Simdi), Ct)));

        Assert.Equal(HttpStatusCode.Unauthorized, await GonderAsync(birinci));
        Assert.Equal(HttpStatusCode.Unauthorized, await GonderAsync(ikinci));
        var sonra = (await DepoIleAsync(d => d.ListAsync(Ct))).Single();
        Assert.False(sonra.HasActiveKey);
        Assert.Equal(LogSourceKeyAction.Revoked, sonra.Source.KeyAction);
        Assert.Equal(iptalEden, sonra.Source.KeyActionBy);
    }

    [Fact]
    public async Task Iki_aktif_anahtarli_aktarilmis_kaynakta_yenile_ikisini_kapatip_tek_anahtar_uretir()
    {
        await MigrateAsync(OncekiMigration);
        var birinci = await AnahtarEkleAsync("eski-yenile", Simdi.AddDays(-10));
        var ikinci = await AnahtarEkleAsync("eski-yenile", Simdi.AddDays(-3));
        await MigrateAsync();
        var kaynak = (await DepoIleAsync(d => d.ListAsync(Ct))).Single().Source;
        var yeni = _factory.Services.GetRequiredService<IApiKeyFactory>().Create();

        Assert.True(await DepoIleAsync(d => d.ReplaceKeyAsync(kaynak.Id, yeni.Hash, Simdi, s => s.KeyGenerated(Guid.CreateVersion7(), Simdi), Ct)));

        Assert.Equal(HttpStatusCode.Unauthorized, await GonderAsync(birinci));
        Assert.Equal(HttpStatusCode.Unauthorized, await GonderAsync(ikinci));
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(yeni.Raw));
        Assert.Equal(1, await AktifAnahtarSayisiAsync("eski-yenile"));
    }

    /// <summary>
    /// 0017 review 1 F-1: aktarımdan sonra elle eklenmiş (kaynağı olmayan) aktif anahtar, aynı ad ekrandan kaynak olarak
    /// eklenince iptal olur; ad tek aktif anahtarla kalır (R-4). Davranış docs/security.md ve web/README.md'de yazılıdır.
    /// </summary>
    [Fact]
    public async Task Kaynagi_olmayan_aktif_anahtar_ayni_ad_eklenince_iptal_olur_ve_tek_anahtar_kalir()
    {
        await MigrateAsync();
        var yetim = await AnahtarEkleAsync("yetim-anahtar", Simdi.AddDays(-1));
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(yetim));
        Assert.Empty(await DepoIleAsync(d => d.ListAsync(Ct)));
        var yeni = _factory.Services.GetRequiredService<IApiKeyFactory>().Create();
        var kaynak = LogSource.Create(Guid.CreateVersion7(), "yetim-anahtar", Simdi, Guid.CreateVersion7()).Value;

        Assert.Equal(AddLogSourceOutcome.Added, await DepoIleAsync(d => d.AddWithKeyAsync(kaynak, yeni.Hash, Ct)));

        Assert.Equal(HttpStatusCode.Unauthorized, await GonderAsync(yetim));
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(yeni.Raw));
        Assert.Equal(1, await AktifAnahtarSayisiAsync("yetim-anahtar"));
    }

    [Fact]
    public async Task Ayni_anda_yapilan_yenilemelerden_sonra_tek_aktif_anahtar_kalir()
    {
        await MigrateAsync();
        var anahtarlar = _factory.Services.GetRequiredService<IApiKeyFactory>();
        var kaynak = LogSource.Create(Guid.CreateVersion7(), "yaris-yenile", Simdi, Guid.CreateVersion7()).Value;
        Assert.Equal(AddLogSourceOutcome.Added, await DepoIleAsync(d => d.AddWithKeyAsync(kaynak, anahtarlar.Create().Hash, Ct)));

        var yeniler = Enumerable.Range(0, 8).Select(_ => anahtarlar.Create()).ToArray();
        await Task.WhenAll(yeniler.Select(y => Task.Run(
            () => DepoIleAsync(d => d.ReplaceKeyAsync(kaynak.Id, y.Hash, Simdi, s => s.KeyGenerated(kaynak.CreatedBy, Simdi), Ct)), Ct)));

        Assert.Equal(1, await AktifAnahtarSayisiAsync("yaris-yenile"));
        var kabul = 0;
        foreach (var y in yeniler)
        {
            kabul += await GonderAsync(y.Raw) == HttpStatusCode.Accepted ? 1 : 0;
        }

        Assert.Equal(1, kabul);
    }

    [Fact]
    public async Task Ayni_ad_ayni_anda_eklenince_bir_kez_eklenir_ve_tek_anahtar_uretilir()
    {
        await MigrateAsync();
        var anahtarlar = _factory.Services.GetRequiredService<IApiKeyFactory>();

        var sonuclar = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => DepoIleAsync(d => d.AddWithKeyAsync(
            LogSource.Create(Guid.CreateVersion7(), "yaris-ekle", Simdi, Guid.CreateVersion7()).Value,
            anahtarlar.Create().Hash,
            Ct)), Ct)));

        Assert.Single(sonuclar, s => s == AddLogSourceOutcome.Added);
        Assert.Single(await DepoIleAsync(d => d.ListAsync(Ct)));
        Assert.Equal(1, await AktifAnahtarSayisiAsync("yaris-ekle"));
    }

    [Fact]
    public async Task Olmayan_kaynakta_anahtar_degisimi_false_doner()
    {
        await MigrateAsync();

        Assert.False(await DepoIleAsync(d => d.ReplaceKeyAsync(Guid.CreateVersion7(), null, Simdi, _ => { }, Ct)));
    }

    [Fact]
    public async Task Migration_geri_alinabilir()
    {
        await MigrateAsync();
        await MigrateAsync(OncekiMigration);

        await using var ds = NpgsqlDataSource.Create(_baglanti);
        await using var cmd = ds.CreateCommand("SELECT to_regclass('log_sources') IS NULL");
        Assert.True((bool)(await cmd.ExecuteScalarAsync(Ct))!);
    }
}
