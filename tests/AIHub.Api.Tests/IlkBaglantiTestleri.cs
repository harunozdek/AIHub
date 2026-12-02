using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using AIHub.Api.Tests.Altyapi;
using AIHub.Application.Abstractions;
using AIHub.Application.Ingestion;
using AIHub.Application.LogSources;
using AIHub.Domain.Logs;
using AIHub.Domain.LogSources;
using AIHub.Infrastructure.LogSources;
using AIHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0018: ilk bağlantı kaydı ve son log alınma.
// - Her test kendi boş veritabanında ve kendi Redis stream'inde çalışır: AIHub.Api'nin bağlantı kayıtları başka
//   testlerle karışmaz ve başka bir testin tüketicisi bu testin kayıtlarını almaz.
// - Boşaltma elle yapılır (KeyUsage:Enabled=false): sonuçlar zamanlayıcıya bağlı değildir. Arka plan servisi aynı
//   işleyiciyi çağırır.
// - Aktarım testi migration'ı bir önceki sürüme kadar uygular (plan 0018 risk 2).
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class IlkBaglantiTestleri(ContainerFixture containers) : IAsyncLifetime
{
    private const string OncekiMigration = "20261130122425_LogKaynaklari";
    private static readonly DateTimeOffset Simdi = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private AIHubFactory? _factory;
    private string _baglanti = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AIHubFactory Fabrika => _factory!;

    public async ValueTask InitializeAsync() => _baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    /// <summary>Uygulamayı bu testin veritabanı ve stream'iyle başlatır.</summary>
    private void Baslat(bool migrate)
    {
        var ek = Guid.NewGuid().ToString("N")[..8];
        _factory = new AIHubFactory(containers)
        {
            ConsumerEnabled = migrate,
            MigrateOnStartup = migrate,
            PostgresConnectionOverride = _baglanti,
            Settings = new Dictionary<string, string?>
            {
                ["Ingestion:StreamKey"] = $"aihub:logs:ilk-baglanti:{ek}",
                ["Ingestion:DeadLetterStreamKey"] = $"aihub:logs:ilk-baglanti:{ek}:dead",
                ["KeyUsage:Enabled"] = "false",
            },
        };
        _ = _factory.Services;
    }

    private async Task MigrateAsync(string? hedef = null)
    {
        await using var scope = Fabrika.Services.CreateAsyncScope();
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

    /// <summary>Anahtarı hash'iyle ekler, ham anahtarı döndürür.</summary>
    private async Task<string> AnahtarEkleAsync(string servisAdi, DateTimeOffset? iptal = null)
    {
        var ham = "aih_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        await KomutAsync(
            "INSERT INTO service_api_keys (id, service_name, key_hash, created_at, revoked_at) VALUES ($1, $2, $3, $4, $5)",
            Guid.CreateVersion7(),
            servisAdi,
            ApiKeyHasher.Hash(ham),
            Simdi.AddDays(-30),
            iptal is { } i ? i : DBNull.Value);
        return ham;
    }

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

    private async Task<HttpStatusCode> GonderAsync(string anahtar, string mesaj)
    {
        using var client = Fabrika.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", anahtar);
        using var yanit = await client.GonderAsync(new { level = "Info", message = mesaj });
        return yanit.StatusCode;
    }

    private async Task<bool> BosaltAsync()
    {
        await using var scope = Fabrika.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FlushKeyUsageHandler>().HandleAsync(Ct);
    }

    /// <summary>
    /// Bu ana kadar kuyruğa yazılanların hepsi depoya ulaşır. Kuyruğa bir işaret kaydı yazılır ve depoda görünmesi
    /// beklenir; tüketici kayıtları sırayla işler. Kaydın yazılmadığını söyleyen testler bu yüzden boşa geçemez.
    /// </summary>
    private async Task KuyrukIslenenekadarBekleAsync()
    {
        var isaret = "isaret-" + Guid.NewGuid().ToString("N")[..12];
        await using (var scope = Fabrika.Services.CreateAsyncScope())
        {
            var sonuc = await scope.ServiceProvider.GetRequiredService<IngestLogHandler>()
                .HandleAsync(new IngestLogCommand(isaret, LogLevel.Info, "isaret", null, null, null, null), Ct);
            Assert.True(sonuc.IsSuccess);
        }

        Assert.True(
            await TestVerisi.BekleAsync(
                async () => await TekDegerAsync<long>("SELECT count(*) FROM log_entries WHERE service_name = $1", isaret) == 1,
                TimeSpan.FromSeconds(15)),
            "işaret kaydı depoya ulaşmadı");
    }

    private async Task<long> BaglantiKaydiSayisiAsync(string servisAdi) =>
        await TekDegerAsync<long>(
            "SELECT count(*) FROM log_entries WHERE service_name = 'AIHub.Api' AND level = 'Info' AND message = $1",
            ConnectionMessage.For(servisAdi));

    private static string YeniAd() => "kaynak-" + Guid.NewGuid().ToString("N")[..10];

    // --- Aktarım (plan 0018 risk 2) ------------------------------------------------------------------------------

    /// <summary>
    /// Bu spec'ten önce log göndermiş anahtarlar "kullanılmış" sayılır ve geriye dönük bağlantı kaydı üretmez. Kaynağın
    /// son log alınması o adın en yeni kaydıdır. Logu olmayan ad ve iptal edilmiş anahtar boş kalır.
    /// </summary>
    [Fact]
    public async Task Aktarim_logu_olan_aktif_anahtari_kullanilmis_sayar_ve_son_alinmayi_doldurur()
    {
        Baslat(migrate: false);
        await MigrateAsync(OncekiMigration);
        await KaynakEkleAsync("loglu");
        await AnahtarEkleAsync("loglu");
        await AnahtarEkleAsync("loglu", iptal: Simdi.AddDays(-20));
        await LogEkleAsync("loglu", Simdi.AddDays(-10));
        await LogEkleAsync("loglu", Simdi.AddDays(-2));
        await KaynakEkleAsync("logsuz");
        await AnahtarEkleAsync("logsuz");
        // Review 1 F-3: güncellemeden önce yenilenmiş, yeni anahtarla hiç log gelmemiş kaynak. Eski anahtarın logu yeni
        // anahtarı "kullanılmış" yapmaz; yeni anahtarın ilk kullanımı bağlantı kaydı üretir.
        await KaynakEkleAsync("yenilenmis");
        await AnahtarEkleAsync("yenilenmis", iptal: Simdi.AddDays(-1));
        await LogEkleAsync("yenilenmis", Simdi.AddDays(-5));
        await KomutAsync(
            "INSERT INTO service_api_keys (id, service_name, key_hash, created_at) VALUES ($1, 'yenilenmis', $2, $3)",
            Guid.CreateVersion7(),
            RandomNumberGenerator.GetBytes(32),
            Simdi.AddDays(-1));

        await MigrateAsync();
        Assert.Equal(
            0L,
            await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE service_name = 'yenilenmis' AND first_used_at IS NOT NULL"));
        Assert.Equal(
            Simdi.AddDays(-5).UtcDateTime,
            await TekDegerAsync<DateTime>("SELECT last_log_received_at FROM log_sources WHERE service_name = 'yenilenmis'"));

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
        Baslat(migrate: false);
        await MigrateAsync();
        await MigrateAsync(OncekiMigration);

        Assert.Equal(
            0L,
            await TekDegerAsync<long>(
                "SELECT count(*) FROM information_schema.columns WHERE column_name IN ('first_used_at', 'last_log_received_at')"));
    }

    /// <summary>Aktarımla "kullanılmış" sayılan anahtar, güncellemeden sonraki ilk gönderiminde bağlantı kaydı yazmaz (R-1).</summary>
    [Fact]
    public async Task Aktarimda_kullanilmis_sayilan_anahtar_yeniden_baglandi_yazmaz()
    {
        Baslat(migrate: false);
        var ad = YeniAd();
        await MigrateAsync(OncekiMigration);
        await KaynakEkleAsync(ad);
        var anahtar = await AnahtarEkleAsync(ad);
        await LogEkleAsync(ad, Simdi.AddDays(-3));
        await MigrateAsync();
        await _factory!.DisposeAsync();
        Baslat(migrate: true);

        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(anahtar, "guncellemeden sonra"));
        Assert.True(await BosaltAsync());
        await KuyrukIslenenekadarBekleAsync();

        Assert.Equal(0, await BaglantiKaydiSayisiAsync(ad));
    }

    // --- AC-1, AC-2, AC-3 ----------------------------------------------------------------------------------------

    [Fact]
    public async Task AC1_ilk_gonderimden_sonra_tek_baglanti_kaydi_ikinci_ve_ucuncu_gonderim_yeni_kayit_uretmez()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        await KaynakEkleAsync(ad);
        var anahtar = await AnahtarEkleAsync(ad);

        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(anahtar, "ilk"));
        Assert.True(await BosaltAsync());
        await KuyrukIslenenekadarBekleAsync();
        Assert.Equal(1, await BaglantiKaydiSayisiAsync(ad));

        foreach (var mesaj in new[] { "ikinci", "ucuncu" })
        {
            Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(anahtar, mesaj));
            Assert.True(await BosaltAsync());
        }

        await KuyrukIslenenekadarBekleAsync();
        Assert.Equal(1, await BaglantiKaydiSayisiAsync(ad));

        // Kayıtta anahtarın hiçbir parçası yoktur: anahtarın her 8 karakterlik dilimi aranır.
        var kayit = await TekDegerAsync<string>("SELECT message || coalesce(metadata::text, '') FROM log_entries WHERE service_name = 'AIHub.Api'");
        Assert.NotNull(kayit);
        for (var i = 4; i + 8 <= anahtar.Length; i++)
        {
            Assert.DoesNotContain(anahtar.Substring(i, 8), kayit, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AC2_ayni_anda_10_ilk_gonderimden_sonra_tek_baglanti_kaydi()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        await KaynakEkleAsync(ad);
        var anahtar = await AnahtarEkleAsync(ad);

        var kodlar = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => GonderAsync(anahtar, $"esz-{i}")));
        Assert.All(kodlar, k => Assert.Equal(HttpStatusCode.Accepted, k));
        Assert.True(await BosaltAsync());
        await KuyrukIslenenekadarBekleAsync();

        Assert.Equal(1, await BaglantiKaydiSayisiAsync(ad));
    }

    /// <summary>
    /// Birden çok Api örneği: aynı anahtarın kullanımı iki örnekte aynı anda boşaltılsa da bağlantı kaydı bir kez
    /// yazılır. İlk kullanım işareti satır kilidiyle sıralanır.
    /// </summary>
    [Fact]
    public async Task AC2_iki_bosaltici_ayni_anda_ayni_anahtari_isaretlese_de_kayit_bir_kez_yazilir()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        await KaynakEkleAsync(ad);
        await AnahtarEkleAsync(ad);
        var anahtarId = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", ad);
        var kullanim = new KeyUsage(anahtarId, ad, Simdi, Simdi);
        var yazilan = 0;

        var sonuclar = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(
            async () =>
            {
                await using var scope = Fabrika.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<IKeyUsageStore>().RecordAsync(
                    [kullanim],
                    async (_, _) =>
                    {
                        Interlocked.Increment(ref yazilan);
                        await Task.Delay(300, Ct);
                        return true;
                    },
                    Ct);
            },
            Ct)));

        Assert.All(sonuclar, Assert.True);
        Assert.Equal(1, yazilan);
    }

    [Fact]
    public async Task AC3_anahtar_yenilenince_yeni_anahtarla_ilk_gonderim_yeni_kayit_uretir()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        await KaynakEkleAsync(ad);
        var eski = await AnahtarEkleAsync(ad);
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(eski, "eski"));
        Assert.True(await BosaltAsync());

        await KomutAsync("UPDATE service_api_keys SET revoked_at = now() WHERE service_name = $1", ad);
        var yeni = await AnahtarEkleAsync(ad);
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(yeni, "yeni"));
        Assert.True(await BosaltAsync());
        await KuyrukIslenenekadarBekleAsync();

        Assert.Equal(2, await BaglantiKaydiSayisiAsync(ad));
    }

    // --- AC-4 ----------------------------------------------------------------------------------------------------

    private async Task<JsonElement> ListeSatiriAsync(string servisAdi)
    {
        using var panel = Fabrika.PanelIstemcisi();
        var liste = await panel.GetFromJsonAsync<JsonElement>("/api/log-sources", Ct);
        return liste.EnumerateArray().Single(s => s.GetProperty("serviceName").GetString() == servisAdi);
    }

    [Fact]
    public async Task AC4_bosaltmadan_sonra_liste_son_log_alinmayi_gosterir_hic_log_yoksa_bos_iptalden_sonra_korunur()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        var logsuz = YeniAd();
        await KaynakEkleAsync(ad);
        await KaynakEkleAsync(logsuz);
        var anahtar = await AnahtarEkleAsync(ad);
        await AnahtarEkleAsync(logsuz);
        Assert.Equal(JsonValueKind.Null, (await ListeSatiriAsync(ad)).GetProperty("lastLogReceivedAt").ValueKind);

        var once = DateTimeOffset.UtcNow;
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(anahtar, "son alinma"));
        var sonra = DateTimeOffset.UtcNow;
        Assert.True(await BosaltAsync());

        var deger = (await ListeSatiriAsync(ad)).GetProperty("lastLogReceivedAt").GetDateTimeOffset();
        Assert.InRange(deger, once, sonra);
        Assert.Equal(JsonValueKind.Null, (await ListeSatiriAsync(logsuz)).GetProperty("lastLogReceivedAt").ValueKind);

        using (var panel = Fabrika.PanelIstemcisi())
        {
            var id = (await ListeSatiriAsync(ad)).GetProperty("id").GetString();
            Assert.Equal(HttpStatusCode.NoContent, (await panel.DeleteAsync($"/api/log-sources/{id}/key", Ct)).StatusCode);
        }

        var iptalden = await ListeSatiriAsync(ad);
        Assert.False(iptalden.GetProperty("hasActiveKey").GetBoolean());
        Assert.Equal(deger, iptalden.GetProperty("lastLogReceivedAt").GetDateTimeOffset());
    }

    /// <summary>
    /// "En fazla 1 dakika geriden" (R-2): varsayılan boşaltma aralığı 30 sn. Bir boşaltma başarısız olsa bile sonraki sınır
    /// içinde kalır. Arka plan servisi varsayılan olarak açıktır.
    /// </summary>
    [Fact]
    public async Task AC4_varsayilan_bosaltma_araligi_30_sn_ve_arka_plan_servisi_acik()
    {
        // Test fabrikası boşaltıcıyı varsayılan kapatır (review 1 N-3); uygulamanın varsayılanı açık.
        Assert.True(new KeyUsageOptions().Enabled);
        await using var varsayilan = new AIHubFactory(containers) { ConsumerEnabled = false, KeyUsageEnabled = true };

        var secenekler = varsayilan.Services.GetRequiredService<IOptions<KeyUsageOptions>>().Value;
        Assert.Equal(TimeSpan.FromSeconds(30), secenekler.FlushInterval);
        Assert.Contains(varsayilan.Services.GetServices<IHostedService>(), s => s.GetType().Name == "KeyUsageFlusher");

    }

    /// <summary>
    /// 0018 review 1 N-2: iki Api örneği aynı iki anahtarı ters sırada boşaltır. Kilitler kimlik sırasıyla alındığı için
    /// ikisi de kilitlenmeden (deadlock) biter ve her anahtarın kaydı bir kez yazılır. Not: PostgreSQL bu sorguda satırları
    /// zaten sabit sırayla okuyor; ORDER BY kaldırılınca da bu test yeşil kalıyor (denendi). Test davranışı korur,
    /// ORDER BY ise sıranın sorgu planına bağlı kalmamasını garanti eder.
    /// </summary>
    [Fact]
    public async Task Iki_bosaltici_ayni_anahtarlari_ters_sirada_islese_de_kilitlenme_olmaz_ve_her_kayit_bir_kez_yazilir()
    {
        Baslat(migrate: true);
        var (a, b) = (YeniAd(), YeniAd());
        await KaynakEkleAsync(a);
        await KaynakEkleAsync(b);
        await AnahtarEkleAsync(a);
        await AnahtarEkleAsync(b);
        var idA = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", a);
        var idB = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", b);
        KeyUsage[][] siralar = [[new(idA, a, Simdi, Simdi), new(idB, b, Simdi, Simdi)], [new(idB, b, Simdi, Simdi), new(idA, a, Simdi, Simdi)]];
        var yazilan = new System.Collections.Concurrent.ConcurrentBag<string>();

        var sonuclar = await Task.WhenAll(siralar.Select(sira => Task.Run(
            async () =>
            {
                await using var scope = Fabrika.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<IKeyUsageStore>().RecordAsync(
                    sira,
                    async (ad, _) =>
                    {
                        yazilan.Add(ad);
                        await Task.Delay(200, Ct);
                        return true;
                    },
                    Ct);
            },
            Ct)));

        Assert.All(sonuclar, Assert.True);
        Assert.Equal(new[] { a, b }.Order(StringComparer.Ordinal), yazilan.Order(StringComparer.Ordinal));
    }

    /// <summary>0018 review 1 N-1: 1 dakika sınırını bozan ya da zamanlayıcıyı kıran aralıkla uygulama açılmaz.</summary>
    [Theory]
    [InlineData("00:00:00")]
    [InlineData("00:01:00")]
    [InlineData("00:05:00")]
    public async Task Gecersiz_bosaltma_araligiyla_uygulama_acilmaz(string aralik)
    {
        await using var fabrika = new AIHubFactory(containers)
        {
            ConsumerEnabled = false,
            Settings = new Dictionary<string, string?> { ["KeyUsage:FlushInterval"] = aralik },
        };

        var hata = Assert.ThrowsAny<Exception>(() => fabrika.Services);
        Assert.Contains("KeyUsage:FlushInterval", hata.ToString(), StringComparison.Ordinal);
    }

    // --- AC-5 ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Kaynak tablosu kilitliyken gönderim yine hemen kabul edilir: kabul yanıtı kullanım yazımını beklemez. Kilit
    /// kalkınca bekleyen kullanım yazılır.
    /// </summary>
    [Fact]
    public async Task AC5_kaynak_tablosu_kilitliyken_gonderim_hemen_kabul_edilir_kilit_kalkinca_deger_yazilir()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        await KaynakEkleAsync(ad);
        var anahtar = await AnahtarEkleAsync(ad);
        // Boşaltmanın kilitte beklemesi için tamponda kullanım olmalı.
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(anahtar, "kilitten once"));

        await using var kilitBaglantisi = new NpgsqlConnection(_baglanti);
        await kilitBaglantisi.OpenAsync(Ct);
        await using var kilit = await kilitBaglantisi.BeginTransactionAsync(Ct);
        await using (var komut = new NpgsqlCommand("LOCK TABLE log_sources IN ACCESS EXCLUSIVE MODE", kilitBaglantisi, kilit))
        {
            await komut.ExecuteNonQueryAsync(Ct);
        }

        var bekleyenBosaltma = Task.Run(BosaltAsync, Ct);
        await Task.Delay(300, Ct);
        Assert.False(bekleyenBosaltma.IsCompleted, "boşaltma kilitte beklemeliydi");
        var sure = Stopwatch.StartNew();
        Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(anahtar, "kilitliyken"));
        Assert.True(sure.Elapsed < TimeSpan.FromSeconds(1), $"kabul {sure.Elapsed} sürdü");
        Assert.False(bekleyenBosaltma.IsCompleted, "boşaltma kilitte beklemeliydi");

        await kilit.RollbackAsync(Ct);
        await bekleyenBosaltma;
        Assert.True(await BosaltAsync());
        Assert.NotEqual(
            default,
            await TekDegerAsync<DateTime>("SELECT last_log_received_at FROM log_sources WHERE service_name = $1", ad));
    }

    /// <summary>
    /// Kaynak tablosu yazılamıyorken boşaltma başarısız olur, gönderim yine kabul edilir; tablo geri gelince değer yazılır
    /// ve bağlantı kaydı ikinci kez yazılmaz.
    /// </summary>
    [Fact]
    public async Task AC5_son_alinma_yazilamazken_gonderim_kabul_edilir_sonra_yazilir_kayit_tekrarlanmaz()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        await KaynakEkleAsync(ad);
        var anahtar = await AnahtarEkleAsync(ad);

        await KomutAsync("ALTER TABLE log_sources RENAME TO log_sources_ariza");
        try
        {
            Assert.Equal(HttpStatusCode.Accepted, await GonderAsync(anahtar, "ariza sirasinda"));
            Assert.False(await BosaltAsync());
        }
        finally
        {
            await KomutAsync("ALTER TABLE log_sources_ariza RENAME TO log_sources");
        }

        Assert.True(await BosaltAsync());
        await KuyrukIslenenekadarBekleAsync();
        Assert.Equal(1, await BaglantiKaydiSayisiAsync(ad));
        Assert.NotEqual(
            default,
            await TekDegerAsync<DateTime>("SELECT last_log_received_at FROM log_sources WHERE service_name = $1", ad));
    }

    /// <summary>
    /// 0018 review 1 F-1: aynı boşaltmada iki anahtarın ilk kullanımı var ve yalnızca ikincinin kaydı yazılamıyor. İlki
    /// işaretli kalır, yani sonraki boşaltma onun kaydını tekrarlamaz. İkincisi işaretsiz kalır ve sonraki boşaltmada
    /// yalnız o yazılır. Son alınma iki kaynakta da ilerler.
    /// </summary>
    [Fact]
    public async Task Bir_anahtarin_kaydi_yazilamazsa_digerinin_isareti_kalir_ve_kaydi_tekrarlanmaz()
    {
        Baslat(migrate: true);
        var (a, b) = (YeniAd(), YeniAd());
        await KaynakEkleAsync(a);
        await KaynakEkleAsync(b);
        await AnahtarEkleAsync(a);
        await AnahtarEkleAsync(b);
        var idA = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", a);
        var idB = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", b);
        KeyUsage[] kullanim = [new(idA, a, Simdi, Simdi), new(idB, b, Simdi, Simdi.AddSeconds(5))];
        await using var scope = Fabrika.Services.CreateAsyncScope();
        var depo = scope.ServiceProvider.GetRequiredService<IKeyUsageStore>();

        var ilkTur = new List<string>();
        Assert.False(await depo.RecordAsync(kullanim, (ad, _) => { ilkTur.Add(ad); return Task.FromResult(ad == a); }, Ct));
        Assert.Equal(1L, await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE id = $1 AND first_used_at IS NOT NULL", idA));
        Assert.Equal(0L, await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE id = $1 AND first_used_at IS NOT NULL", idB));
        Assert.Equal(2L, await TekDegerAsync<long>("SELECT count(*) FROM log_sources WHERE service_name = ANY($1) AND last_log_received_at IS NOT NULL", (object)new[] { a, b }));

        var ikinciTur = new List<string>();
        Assert.True(await depo.RecordAsync(kullanim, (ad, _) => { ikinciTur.Add(ad); return Task.FromResult(true); }, Ct));
        Assert.Equal([b], ikinciTur);
        Assert.Equal(2, ilkTur.Count);
    }

    /// <summary>
    /// 0018 review 2 N-a: bir anahtarın kaydı yazılırken beklenmeyen bir hata fırlarsa, aynı boşaltmada kaydı yazılmış
    /// anahtarın işareti korunur; hata o anahtar için "yazılamadı" sayılır ve sonraki boşaltmada yalnız o denenir.
    /// </summary>
    [Fact]
    public async Task Kayit_yazilirken_hata_firlarsa_digerinin_isareti_korunur()
    {
        Baslat(migrate: true);
        var (a, b) = (YeniAd(), YeniAd());
        await KaynakEkleAsync(a);
        await KaynakEkleAsync(b);
        await AnahtarEkleAsync(a);
        await AnahtarEkleAsync(b);
        var idA = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", a);
        var idB = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", b);
        KeyUsage[] kullanim = [new(idA, a, Simdi, Simdi), new(idB, b, Simdi, Simdi)];
        await using var scope = Fabrika.Services.CreateAsyncScope();
        var depo = scope.ServiceProvider.GetRequiredService<IKeyUsageStore>();

        Assert.False(await depo.RecordAsync(
            kullanim,
            (ad, _) => ad == b ? throw new ObjectDisposedException("kuyruk") : Task.FromResult(true),
            Ct));

        Assert.Equal(1L, await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE id = $1 AND first_used_at IS NOT NULL", idA));
        Assert.Equal(0L, await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE id = $1 AND first_used_at IS NOT NULL", idB));
        var ikinciTur = new List<string>();
        Assert.True(await depo.RecordAsync(kullanim, (ad, _) => { ikinciTur.Add(ad); return Task.FromResult(true); }, Ct));
        Assert.Equal([b], ikinciTur);
    }

    /// <summary>
    /// 0018 review 1 F-2: kapanış iptali, bağlantı kaydı kuyruğa yazıldıktan sonra gelirse işaret yine kalıcı olur. Yoksa
    /// kapanıştaki son boşaltma kaydı ikinci kez yazardı.
    /// </summary>
    [Fact]
    public async Task Kayit_yazildiktan_sonra_gelen_iptal_isareti_geri_aldirmaz()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        await KaynakEkleAsync(ad);
        await AnahtarEkleAsync(ad);
        var anahtarId = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", ad);
        await using var scope = Fabrika.Services.CreateAsyncScope();
        var depo = scope.ServiceProvider.GetRequiredService<IKeyUsageStore>();
        using var kapanis = new CancellationTokenSource();

        var sonuc = await depo.RecordAsync(
            [new KeyUsage(anahtarId, ad, Simdi, Simdi)],
            async (_, _) =>
            {
                await kapanis.CancelAsync();
                return true;
            },
            kapanis.Token);

        Assert.True(sonuc);
        Assert.Equal(1L, await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE id = $1 AND first_used_at IS NOT NULL", anahtarId));
    }

    /// <summary>Bağlantı kaydı kuyruğa yazılamazsa ilk kullanım işaretlenmez; kayıt sonraki boşaltmada yazılır.</summary>
    [Fact]
    public async Task AC5_baglanti_kaydi_yazilamazsa_ilk_kullanim_isaretlenmez()
    {
        Baslat(migrate: true);
        var ad = YeniAd();
        await KaynakEkleAsync(ad);
        await AnahtarEkleAsync(ad);
        var anahtarId = await TekDegerAsync<Guid>("SELECT id FROM service_api_keys WHERE service_name = $1", ad);
        await using var scope = Fabrika.Services.CreateAsyncScope();
        var depo = scope.ServiceProvider.GetRequiredService<IKeyUsageStore>();

        Assert.False(await depo.RecordAsync([new KeyUsage(anahtarId, ad, Simdi, Simdi)], (_, _) => Task.FromResult(false), Ct));
        Assert.Equal(0L, await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE id = $1 AND first_used_at IS NOT NULL", anahtarId));

        Assert.True(await depo.RecordAsync([new KeyUsage(anahtarId, ad, Simdi, Simdi)], (_, _) => Task.FromResult(true), Ct));
        Assert.Equal(1L, await TekDegerAsync<long>("SELECT count(*) FROM service_api_keys WHERE id = $1 AND first_used_at IS NOT NULL", anahtarId));
    }
}
