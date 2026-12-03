using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AIHub.Api.Tests.Altyapi;
using AIHub.Infrastructure.Queue;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AIHub.Api.Tests;

// Spec 0020 — log kuyruğunun RabbitMQ'ya taşınması: kabul ve kalıcılık (AC-1), tekrarsızlık (AC-2), bozuk mesaj
// (AC-5) ve aracı erişilemezken davranış (AC-6). Testler kendi kuyruklarını kullanır; paylaşılan kuyruktaki başka
// testlerin mesajları sayımları bozmaz.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class RabbitMqKuyrukTestleri(ContainerFixture containers)
{
    private static readonly TimeSpan Kisa = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Uzun = TimeSpan.FromSeconds(60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string YeniKuyruk() => "aihub.logs.test-" + Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task AC1_Kabul_edilen_log_kuyruktan_veritabanina_maskeli_bir_kez_yazilir_redise_yazilmaz()
    {
        var servis = TestVerisi.YeniServisAdi();
        var isaret = "isaret-" + Guid.NewGuid();
        await using var factory = new AIHubFactory(containers) { QueueName = YeniKuyruk() };
        var client = await factory.AnahtarliIstemciAsync(containers, servis);

        var yanit = await client.GonderAsync(new { level = "Warning", message = $"{isaret} kullanici@ornek.com" });

        Assert.Equal(HttpStatusCode.Accepted, yanit.StatusCode);
        var kimlik = (await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 1, Kisa));
        await Task.Delay(500, Ct);
        var kayit = Assert.Single(await TestVerisi.KayitlariOkuAsync(containers, servis));
        Assert.Equal(kimlik, kayit.Id);
        Assert.Equal($"{isaret} [MASKED:email]", kayit.Message);
        Assert.DoesNotContain(await TestVerisi.StreamIcerigiAsync(containers), p => p.Contains(isaret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC1_202_dondugunde_mesaj_araci_yeniden_baslasa_da_kuyrukta_kalir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();
        Guid kimlik;
        await using (var kabul = new AIHubFactory(containers) { ConsumerEnabled = false, QueueName = kuyruk })
        {
            var client = await kabul.AnahtarliIstemciAsync(containers, servis);
            var yanit = await client.GonderAsync(new { level = "Error", message = "kalici" });
            Assert.Equal(HttpStatusCode.Accepted, yanit.StatusCode);
            kimlik = (await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        }

        await containers.RabbitMqUygulamasiniDurdurAsync(Ct);
        await containers.RabbitMqUygulamasiniBaslatAsync(Ct);

        var mesaj = Assert.Single(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk));
        Assert.Equal(kimlik.ToString(), mesaj.MessageId);
        Assert.Contains("kalici", mesaj.Govde, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC2_Ayni_mesaj_iki_kez_teslim_edilirse_tek_kayit_kalir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();
        var girdi = new QueuedLogEntry(Guid.CreateVersion7(), servis, "Info", "tekrar", null, null, null, null, DateTimeOffset.UtcNow);
        var govde = JsonSerializer.SerializeToUtf8Bytes(girdi);
        await TestVerisi.KuyrugaYayinlaAsync(containers, govde, girdi.Id.ToString(), kuyruk);
        await TestVerisi.KuyrugaYayinlaAsync(containers, govde, girdi.Id.ToString(), kuyruk);

        await using var factory = new AIHubFactory(containers) { QueueName = kuyruk };
        _ = factory.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(async () => await TestVerisi.KuyrukSayilariAsync(containers, kuyruk) is (0, _)
            && (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count >= 1, Kisa));
        await Task.Delay(500, Ct);
        var kayit = Assert.Single(await TestVerisi.KayitlariOkuAsync(containers, servis));
        Assert.Equal(girdi.Id, kayit.Id);
        Assert.Empty(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk + ".dead"));
    }

    [Fact]
    public async Task AC5_Bozuk_mesaj_ve_kalici_veri_hatasi_olu_kuyruga_gider_arkasindakiler_yazilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();
        var kayitlar = new BellekLogSaglayici();

        // Api sınırını atlayıp kuyruğa doğrudan iki zehirli mesaj yazılır: okunamayan gövde ve depo tarafından kalıcı
        // olarak reddedilecek bir kayıt (NUL içeren Message → SQLSTATE 22021). Ardından normal bir gönderim yapılır.
        var okunamayanKimlik = Guid.CreateVersion7().ToString();
        await TestVerisi.KuyrugaYayinlaAsync(containers, Encoding.UTF8.GetBytes("{bozuk"), okunamayanKimlik, kuyruk);
        var zehirli = new QueuedLogEntry(Guid.CreateVersion7(), servis, "Error", "a\0b", null, null, null, null, DateTimeOffset.UtcNow);
        await TestVerisi.KuyrugaYayinlaAsync(containers, JsonSerializer.SerializeToUtf8Bytes(zehirli), zehirli.Id.ToString(), kuyruk);

        await using var temel = new AIHubFactory(containers)
        {
            QueueName = kuyruk,
            TestServices = s => s.AddSingleton<ILoggerProvider>(kayitlar),
        };
        await using var factory = temel.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace)));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", await TestVerisi.AnahtarEkleAsync(containers, servis));

        Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "normal" })).StatusCode);

        Assert.True(
            await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Any(k => k.Message == "normal"), Kisa),
            "Bozuk mesajların arkasındaki kayıt yazılmadı.");
        var olu = await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk + ".dead");
        Assert.Equal(2, olu.Count);
        Assert.Contains(olu, m => m.MessageId == okunamayanKimlik && m.Sebep == "çözülemedi" && m.Govde == "{bozuk");
        Assert.Contains(olu, m => m.MessageId == zehirli.Id.ToString() && m.Sebep == "depo reddetti");
        Assert.DoesNotContain(await TestVerisi.KayitlariOkuAsync(containers, servis), k => k.Id == zehirli.Id);
        Assert.Empty(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk));
        Assert.Contains(kayitlar.Satirlar, s => s.StartsWith("Error ", StringComparison.Ordinal) && s.Contains(okunamayanKimlik, StringComparison.Ordinal));
        Assert.Contains(kayitlar.Satirlar, s => s.StartsWith("Error ", StringComparison.Ordinal) && s.Contains(zehirli.Id.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC6_Araci_durdurulmusken_503_ic_ayrinti_yok_geri_gelince_yeniden_baslatmadan_kabul_edilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var reddedilen = "reddedilen-" + Guid.NewGuid();
        await using var factory = new AIHubFactory(containers) { QueueName = YeniKuyruk() };
        var client = await factory.AnahtarliIstemciAsync(containers, servis);
        Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "once" })).StatusCode);
        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 1, Kisa));

        await containers.RabbitMqUygulamasiniDurdurAsync(Ct);
        HttpResponseMessage yanit;
        try
        {
            yanit = await client.GonderAsync(new { level = "Error", message = reddedilen });
        }
        finally
        {
            await containers.RabbitMqUygulamasiniBaslatAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, yanit.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(5), yanit.Headers.RetryAfter?.Delta);
        DayaniklilikTestleri.IcAyrintiIcermez(await yanit.Content.ReadAsStringAsync(Ct),
            "RabbitMQ", "AMQP", ContainerFixture.RabbitMqSifre, containers.RabbitMqPort.ToString());

        // Aracı geri geldi: aynı host yeniden başlatılmadan kabul eder; tüketici de yeniden bağlanıp yazar.
        Assert.True(
            await TestVerisi.BekleAsync(async () => (await client.GonderAsync(new { level = "Info", message = "sonra" })).StatusCode == HttpStatusCode.Accepted, Kisa),
            "Aracı geri geldikten sonra gönderim kabul edilmedi.");
        Assert.True(
            await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Any(k => k.Message == "sonra"), Uzun),
            "Aracı geri geldikten sonra tüketici yazmayı sürdürmedi.");
        Assert.DoesNotContain(await TestVerisi.KayitlariOkuAsync(containers, servis), k => k.Message == reddedilen);
    }

    /// <summary>Review 1, F-1: kuyruk canlıyken silinirse aracı tüketiciyi iptal eder; tüketici yeniden kurulmalı (R-2).</summary>
    [Fact]
    public async Task Kuyruk_calisirken_silinirse_tuketici_yeniden_kurulur_ve_yazim_surer()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();
        await using var factory = new AIHubFactory(containers) { QueueName = kuyruk };
        var client = await factory.AnahtarliIstemciAsync(containers, servis);
        Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "once" })).StatusCode);
        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 1, Kisa));

        await using (var baglanti = await containers.RabbitMqBaglantisiAsync(Ct))
        await using (var kanal = await baglanti.CreateChannelAsync(cancellationToken: Ct))
        {
            await kanal.QueueDeleteAsync(kuyruk, ifUnused: false, ifEmpty: false, cancellationToken: Ct);
        }

        // Yayıncı silinen kuyruğa ilk gönderimde 503 alabilir (mandatory return); sonraki gönderim kuyruğu yeniden bildirir.
        Assert.True(
            await TestVerisi.BekleAsync(async () => (await client.GonderAsync(new { level = "Info", message = "sonra" })).StatusCode == HttpStatusCode.Accepted, Kisa),
            "Kuyruk silindikten sonra gönderim kabul edilmedi.");
        Assert.True(
            await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Any(k => k.Message == "sonra"), Kisa),
            $"Kuyruk silindikten sonra tüketici yazmayı sürdürmedi. {await TestVerisi.KuyrukDurumuAsync(containers, kuyruk)}");
    }

    /// <summary>Review 2, NIT-1: "aracı iptal etti" uyarısı normal kapanışta yazılmamalı (yanıltıcı log).</summary>
    [Fact]
    public async Task Normal_kapanista_tuketici_iptal_uyarisi_yazilmaz()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kayitlar = new BellekLogSaglayici();
        await using (var temel = new AIHubFactory(containers)
        {
            QueueName = YeniKuyruk(),
            TestServices = s => s.AddSingleton<ILoggerProvider>(kayitlar),
        })
        {
            await using var factory = temel.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace)));
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Add("X-Api-Key", await TestVerisi.AnahtarEkleAsync(containers, servis));
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "kapanis" })).StatusCode);
            Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 1, Kisa));
        }

        Assert.DoesNotContain(kayitlar.Satirlar, s => s.Contains("aracı tarafından iptal edildi", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC6_Araci_yanit_vermezse_yaklasik_2_sn_icinde_503_alir()
    {
        var servis = TestVerisi.YeniServisAdi();
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, QueueName = YeniKuyruk() };
        var client = await factory.AnahtarliIstemciAsync(containers, servis);
        // Yayın kanalı önceden açılır: duraklatılan aracıda bekleyen şey bağlantı değil, onaydır.
        Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "once" })).StatusCode);

        await containers.RabbitMq.PauseAsync(Ct);
        HttpResponseMessage yanit;
        var sure = Stopwatch.StartNew();
        try
        {
            yanit = await client.GonderAsync(new { level = "Error", message = "askida" });
            sure.Stop();
        }
        finally
        {
            await containers.RabbitMq.UnpauseAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, yanit.StatusCode);
        // 2 sn zaman aşımı + CI payı (plan 0020, risk 2).
        Assert.True(sure.Elapsed < TimeSpan.FromSeconds(3), $"503 yanıtı {sure.Elapsed} sürdü.");
        Assert.True(
            await TestVerisi.BekleAsync(async () => (await client.GonderAsync(new { level = "Info", message = "sonra" })).StatusCode == HttpStatusCode.Accepted, Kisa),
            "Aracı yeniden yanıt verdikten sonra gönderim kabul edilmedi.");
    }
}
