using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AIHub.Api.Tests.Altyapi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0017 — log kaynaklarının HTTP yüzeyi: AC-2 (ekleme, anahtar bir kez), AC-3 (red), AC-4 (anahtarla gönderim),
// AC-5 (yenile), AC-6 (iptal), AC-7 (son işlemi yapan), AC-9 (yetki, sızıntı, maskeleme, no-store).
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class LogKaynagiTestleri(ContainerFixture containers) : IAsyncLifetime
{
    private const string Uc = "/api/log-sources";

    private readonly LogYakalayici _loglar = new();
    private AIHubFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _factory = new AIHubFactory(containers) { TestServices = s => s.AddSingleton<ILoggerProvider>(_loglar) };
        _ = _factory.Services;
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static string YeniAd() => "lk-" + Guid.NewGuid().ToString("N")[..10];

    private HttpClient Panel() => _factory.PanelIstemcisi();

    private static async Task<(Guid Id, string Anahtar)> EkleAsync(HttpClient panel, string ad)
    {
        var yanit = await panel.PostAsJsonAsync(Uc, new { serviceName = ad }, Ct);
        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        var govde = await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (govde.GetProperty("id").GetGuid(), govde.GetProperty("apiKey").GetString()!);
    }

    private static async Task<JsonElement?> SatirAsync(HttpClient panel, string ad)
    {
        var liste = await panel.GetFromJsonAsync<JsonElement>(Uc, Ct);
        return liste.EnumerateArray().Cast<JsonElement?>().FirstOrDefault(s => s!.Value.GetProperty("serviceName").GetString() == ad);
    }

    private async Task<HttpResponseMessage> GonderAsync(string anahtar, object govde)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", anahtar);
        return await client.GonderAsync(govde);
    }

    private async Task<long> AnahtarSayisiAsync(string ad)
    {
        await using var ds = NpgsqlDataSource.Create(containers.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand("SELECT count(*) FROM service_api_keys WHERE service_name = $1");
        cmd.Parameters.AddWithValue(ad);
        return (long)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task Ekleme_anahtari_bir_kez_dondurur_liste_anahtar_tasimaz_ve_yanitlar_onbellege_alinmaz()
    {
        var ad = YeniAd();
        var panel = Panel();

        var yanit = await panel.PostAsJsonAsync(Uc, new { serviceName = "  " + ad + " " }, Ct);

        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        Assert.Equal("no-store", yanit.Headers.CacheControl?.ToString());
        var govde = await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var anahtar = govde.GetProperty("apiKey").GetString()!;
        Assert.Matches("^aih_[0-9a-f]{48}$", anahtar);
        Assert.Equal(ad, govde.GetProperty("serviceName").GetString());

        var listeYaniti = await panel.GetAsync(Uc, Ct);
        Assert.Equal("no-store", listeYaniti.Headers.CacheControl?.ToString());
        var listeMetni = await listeYaniti.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(anahtar, listeMetni);
        Assert.DoesNotContain("apiKey", listeMetni);

        var satir = (await SatirAsync(panel, ad))!.Value;
        Assert.True(satir.GetProperty("hasActiveKey").GetBoolean());
        Assert.Equal("Panel Testi", satir.GetProperty("createdBy").GetString());
        Assert.Equal("Generated", satir.GetProperty("keyAction").GetString());
        Assert.Equal("Panel Testi", satir.GetProperty("keyActionBy").GetString());
        Assert.Equal(1, await AnahtarSayisiAsync(ad));
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("AIHub.Api")]
    [InlineData("AIHub.Panel")]
    public async Task Gecersiz_ya_da_ayrilmis_ad_alan_hatasiyla_reddedilir_ve_anahtar_uretilmez(string ad)
    {
        var yanit = await Panel().PostAsJsonAsync(Uc, new { serviceName = ad }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        var govde = await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(govde.GetProperty("errors").TryGetProperty("serviceName", out _));
        Assert.Equal(0, await AnahtarSayisiAsync(ad.Trim()));
    }

    [Fact]
    public async Task Sinirdaki_uzunluk_kabul_edilir_bir_fazlasi_reddedilir()
    {
        var sinir = YeniAd() + new string('x', 200 - 13);
        Assert.Equal(200, sinir.Length);

        Assert.Equal(HttpStatusCode.Created, (await Panel().PostAsJsonAsync(Uc, new { serviceName = sinir }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Panel().PostAsJsonAsync(Uc, new { serviceName = sinir + "y" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Zaten_kaynak_olan_ad_reddedilir_ve_yeni_anahtar_uretilmez()
    {
        var ad = YeniAd();
        var (_, anahtar) = await EkleAsync(Panel(), ad);

        var yanit = await Panel().PostAsJsonAsync(Uc, new { serviceName = ad }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        var govde = await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Bu ServiceName zaten bir log kaynağı.", govde.GetProperty("errors").GetProperty("serviceName")[0].GetString());
        Assert.Equal(1, await AnahtarSayisiAsync(ad));
        Assert.Equal(HttpStatusCode.Accepted, (await GonderAsync(anahtar, new { level = "Info", message = "hala calisir" })).StatusCode);
    }

    [Fact]
    public async Task Uretilen_anahtarla_gonderim_kabul_edilir_kaynak_adiyla_saklanir_ve_mesajdaki_anahtar_maskelenir()
    {
        var ad = YeniAd();
        var (_, anahtar) = await EkleAsync(Panel(), ad);

        var yanit = await GonderAsync(anahtar, new { serviceName = "baska-servis", level = "Error", message = $"anahtar sizdi: {anahtar}" });

        Assert.Equal(HttpStatusCode.Accepted, yanit.StatusCode);
        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, ad)).Count == 1, TimeSpan.FromSeconds(10)));
        var kayit = Assert.Single(await TestVerisi.KayitlariOkuAsync(containers, ad));
        Assert.Equal(ad, kayit.ServiceName);
        Assert.DoesNotContain(anahtar, kayit.Message);
        Assert.Contains("[MASKED:", kayit.Message);
        Assert.DoesNotContain(await TestVerisi.KayitlariOkuAsync(containers, "baska-servis"), k => k.Message.Contains("anahtar sizdi"));
    }

    [Fact]
    public async Task Yenilemeden_sonra_eski_anahtar_reddedilir_yeni_anahtar_kabul_edilir()
    {
        var ad = YeniAd();
        var panel = Panel();
        var (id, eski) = await EkleAsync(panel, ad);

        var yanit = await panel.PostAsync($"{Uc}/{id}/key", null, Ct);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal("no-store", yanit.Headers.CacheControl?.ToString());
        var yeni = (await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("apiKey").GetString()!;
        Assert.NotEqual(eski, yeni);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GonderAsync(eski, new { level = "Info", message = "eski" })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await GonderAsync(yeni, new { level = "Info", message = "yeni" })).StatusCode);
        Assert.True((await SatirAsync(panel, ad))!.Value.GetProperty("hasActiveKey").GetBoolean());
    }

    [Fact]
    public async Task Iptalden_sonra_gonderim_reddedilir_kayit_olusmaz_ve_yenile_yeni_aktif_anahtar_uretir()
    {
        var ad = YeniAd();
        var panel = Panel();
        var (id, anahtar) = await EkleAsync(panel, ad);

        var iptal = await panel.DeleteAsync($"{Uc}/{id}/key", Ct);

        Assert.Equal(HttpStatusCode.NoContent, iptal.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GonderAsync(anahtar, new { level = "Error", message = "iptal sonrasi" })).StatusCode);
        var satir = (await SatirAsync(panel, ad))!.Value;
        Assert.False(satir.GetProperty("hasActiveKey").GetBoolean());
        Assert.Equal("Revoked", satir.GetProperty("keyAction").GetString());
        Assert.Equal("Panel Testi", satir.GetProperty("keyActionBy").GetString());

        var yenile = await panel.PostAsync($"{Uc}/{id}/key", null, Ct);
        var yeni = (await yenile.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("apiKey").GetString()!;
        Assert.Equal(HttpStatusCode.Accepted, (await GonderAsync(yeni, new { level = "Info", message = "yeniden" })).StatusCode);
        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, ad)).Count == 1, TimeSpan.FromSeconds(10)));
        Assert.Equal("yeniden", Assert.Single(await TestVerisi.KayitlariOkuAsync(containers, ad)).Message);
    }

    [Fact]
    public async Task Olmayan_kaynakta_yenile_ve_iptal_404_alir()
    {
        var id = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.NotFound, (await Panel().PostAsync($"{Uc}/{id}/key", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Panel().DeleteAsync($"{Uc}/{id}/key", Ct)).StatusCode);
    }

    [Fact]
    public async Task Oturumsuz_ya_da_servis_anahtariyla_butun_uclar_401_alir_ve_hicbir_sey_degismez()
    {
        var ad = YeniAd();
        var (id, anahtar) = await EkleAsync(Panel(), ad);
        var baska = YeniAd();

        using var oturumsuz = _factory.CreateClient();
        using var servis = _factory.CreateClient();
        servis.DefaultRequestHeaders.Add("X-Api-Key", anahtar);
        foreach (var istemci in new[] { oturumsuz, servis })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await istemci.GetAsync(Uc, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await istemci.PostAsJsonAsync(Uc, new { serviceName = baska }, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await istemci.PostAsync($"{Uc}/{id}/key", null, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await istemci.DeleteAsync($"{Uc}/{id}/key", Ct)).StatusCode);
        }

        Assert.Null(await SatirAsync(Panel(), baska));
        Assert.Equal(1, await AnahtarSayisiAsync(ad));
        Assert.Equal(HttpStatusCode.Accepted, (await GonderAsync(anahtar, new { level = "Info", message = "degismedi" })).StatusCode);
    }

    [Fact]
    public async Task Ham_anahtar_hata_yanitlarina_ve_surec_loguna_girmez()
    {
        var ad = YeniAd();
        var panel = Panel();
        var (id, ilk) = await EkleAsync(panel, ad);
        var yenile = await panel.PostAsync($"{Uc}/{id}/key", null, Ct);
        var ikinci = (await yenile.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("apiKey").GetString()!;

        var reddedilen = await GonderAsync(ilk, new { level = "Info", message = "eski anahtar" });
        var hataMetni = await reddedilen.Content.ReadAsStringAsync(Ct);
        var tekrar = await panel.PostAsJsonAsync(Uc, new { serviceName = ad }, Ct);
        var tekrarMetni = await tekrar.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, reddedilen.StatusCode);
        foreach (var anahtar in new[] { ilk, ikinci })
        {
            Assert.DoesNotContain(anahtar, hataMetni);
            Assert.DoesNotContain(anahtar, tekrarMetni);
            Assert.DoesNotContain(_loglar.Satirlar, s => s.Contains(anahtar, StringComparison.Ordinal));
            Assert.DoesNotContain(_loglar.Satirlar, s => s.Contains(anahtar[4..], StringComparison.Ordinal));
        }
    }

    private sealed class LogYakalayici : ILoggerProvider
    {
        public ConcurrentQueue<string> Satirlar { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Yakalayici(this);

        public void Dispose()
        {
        }

        private sealed class Yakalayici(LogYakalayici sahip) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                sahip.Satirlar.Enqueue(formatter(state, exception) + " " + exception);
        }
    }
}
