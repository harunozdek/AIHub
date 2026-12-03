using System.Net;
using System.Text.Json;
using AIHub.Api.Tests.Altyapi;
using AIHub.Infrastructure.Queue;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using StackExchange.Redis;

namespace AIHub.Api.Tests;

// Spec 0020, AC-9 — geçiş boşaltması: açılışta Redis Stream'de kalan loglar veritabanına bir kez yazılır ve Redis'ten
// silinir; dead-letter kayıtları yerinde kalır; Redis erişilemez ya da yapılandırılmamışsa açılış ve log kabulü
// çalışır. Her test kendi stream'ini kullanır.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class RedisBosaltmaTestleri(ContainerFixture containers)
{
    private const string Grup = "aihub-persist";
    private static readonly TimeSpan Kisa = TimeSpan.FromSeconds(15);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (string Stream, string Olu) YeniStream()
    {
        var ek = Guid.NewGuid().ToString("N")[..8];
        return ($"aihub:logs:bosaltma-{ek}", $"aihub:logs:bosaltma-{ek}:dead");
    }

    private AIHubFactory Bosaltici(string stream, string olu, BellekLogSaglayici? kayitlar = null, string? redis = null) => new(containers)
    {
        ConsumerEnabled = false,
        RedisDrainEnabled = true,
        RedisConnectionOverride = redis,
        Settings = new Dictionary<string, string?>
        {
            ["Ingestion:StreamKey"] = stream,
            ["Ingestion:DeadLetterStreamKey"] = olu,
        },
        TestServices = kayitlar is null ? null : s => s.AddSingleton<ILoggerProvider>(kayitlar),
    };

    private static QueuedLogEntry Girdi(string servis, string mesaj) =>
        new(Guid.CreateVersion7(), servis, "Info", mesaj, null, null, null, null, DateTimeOffset.UtcNow);

    private static Task<RedisValue> EkleAsync(IDatabase db, string stream, QueuedLogEntry girdi) =>
        db.StreamAddAsync(stream, "payload", JsonSerializer.Serialize(girdi));

    [Fact]
    public async Task AC9_Okunmamis_ve_onaylanmamis_girdiler_bir_kez_yazilir_redisten_silinir_dead_letter_kalir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var (stream, olu) = YeniStream();
        // Şema hazır olsun (önceden yazılmış kayıt için); bu host boşaltma yapmaz.
        await using (var sema = new AIHubFactory(containers) { ConsumerEnabled = false })
        {
            _ = sema.CreateClient();
        }

        await using var factory = Bosaltici(stream, olu);
        var eski = Girdi(servis, "eski-tuketicide-bekleyen");
        var kendi = Girdi(servis, "kendi-tuketicisinde-bekleyen");
        var okunmamis = Girdi(servis, "okunmamis");

        await using (var redis = await ConnectionMultiplexer.ConnectAsync(containers.Redis.GetConnectionString()))
        {
            var db = redis.GetDatabase();
            await EkleAsync(db, stream, eski);
            await EkleAsync(db, stream, kendi);
            await EkleAsync(db, stream, okunmamis);
            await db.StreamCreateConsumerGroupAsync(stream, Grup, "0");
            // Eski sürümün tüketicisi "eski"yi okudu, yazdı ama onaylayamadan kapandı; boşaltma onu ikinci kez yazmaz.
            Assert.Single(await db.StreamReadGroupAsync(stream, Grup, "eski-surum", ">", 1));
            // Aynı adlı tüketici "kendi"yi okudu ve yazamadan kapandı.
            Assert.Single(await db.StreamReadGroupAsync(stream, Grup, factory.ConsumerName, ">", 1));
            await db.StreamAddAsync(olu, [new NameValueEntry("source_id", "1-0"), new NameValueEntry("reason", "çözülemedi"), new NameValueEntry("payload", "{bozuk")]);
        }

        await OncedenYazAsync(eski);

        _ = factory.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 3, Kisa),
            "Redis'te kalan loglar veritabanına yazılmadı.");
        await using (var redis = await ConnectionMultiplexer.ConnectAsync(containers.Redis.GetConnectionString()))
        {
            var db = redis.GetDatabase();
            Assert.True(await TestVerisi.BekleAsync(async () => await db.StreamLengthAsync(stream) == 0, Kisa), "Boşaltılan girdiler Redis'ten silinmedi.");
            Assert.Equal(0, (await db.StreamPendingAsync(stream, Grup)).PendingMessageCount);
            Assert.Equal(1, await db.StreamLengthAsync(olu));
        }

        await Task.Delay(500, Ct);
        var kayitlar = await TestVerisi.KayitlariOkuAsync(containers, servis);
        Assert.Equal(new[] { eski.Id, kendi.Id, okunmamis.Id }.Order(), kayitlar.Select(k => k.Id).Order());
        // Boşaltılan loglar RabbitMQ'ya yeniden yayınlanmaz, doğrudan depoya yazılır.
        Assert.DoesNotContain(await TestVerisi.KuyrukIcerigiAsync(containers), m => m.Govde.Contains(servis, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC9_Grubu_hic_kurulmamis_streamdeki_girdiler_de_bosaltilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var (stream, olu) = YeniStream();
        await using (var redis = await ConnectionMultiplexer.ConnectAsync(containers.Redis.GetConnectionString()))
        {
            await EkleAsync(redis.GetDatabase(), stream, Girdi(servis, "grupsuz-1"));
            await EkleAsync(redis.GetDatabase(), stream, Girdi(servis, "grupsuz-2"));
        }

        await using var factory = Bosaltici(stream, olu);
        _ = factory.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 2, Kisa));
    }

    [Fact]
    public async Task AC9_Redis_erisilemezken_acilis_ve_log_kabulu_calisir_bosaltma_yeniden_denenir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var (stream, olu) = YeniStream();
        var kayitlar = new BellekLogSaglayici();
        await using var temel = Bosaltici(stream, olu, kayitlar, redis: "127.0.0.1:1,connectTimeout=500");
        await using var factory = temel.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace)));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", await TestVerisi.AnahtarEkleAsync(containers, servis));

        // Tüketici kapalı: kabulün kanıtı 202 ve kuyruktaki mesajdır.
        Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "redis-yokken" })).StatusCode);
        Assert.True(await TestVerisi.BekleAsync(
            () => Task.FromResult(kayitlar.Satirlar.Count(s => s.Contains("Redis Stream boşaltılamadı", StringComparison.Ordinal)) >= 2),
            Kisa), "Boşaltma Redis erişilemezken yeniden denenmedi.");
    }

    /// <summary>Review 1, F-4: bozuk bağlantı dizesi backend'i durdurmaz; boşaltma hata kaydıyla atlanır, şifre loglanmaz.</summary>
    [Fact]
    public async Task Bozuk_redis_baglanti_dizesi_backendi_durdurmaz_bosaltma_atlanir()
    {
        const string sifre = "GizliRedis9";
        var (stream, olu) = YeniStream();
        var kayitlar = new BellekLogSaglayici();
        await using var temel = Bosaltici(stream, olu, kayitlar, redis: $"127.0.0.1:1,password={sifre},bilinmeyenAnahtar=1");
        await using var factory = temel.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace)));
        var istemci = factory.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(
            () => Task.FromResult(kayitlar.Satirlar.Any(s => s.StartsWith("Error ", StringComparison.Ordinal) && s.Contains("geçiş boşaltması atlandı", StringComparison.Ordinal))),
            Kisa), "Bozuk bağlantı dizesi hata kaydıyla bildirilmedi.");
        await Task.Delay(500, Ct);
        Assert.Equal(HttpStatusCode.OK, (await istemci.GetAsync("/health", Ct)).StatusCode);
        Assert.DoesNotContain(kayitlar.Satirlar, s => s.Contains(sifre, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Redis_ayari_yoksa_bosaltma_bilgi_kaydiyla_atlanir()
    {
        var (stream, olu) = YeniStream();
        var kayitlar = new BellekLogSaglayici();
        await using var temel = Bosaltici(stream, olu, kayitlar, redis: "");
        await using var factory = temel.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace)));

        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/health", Ct)).StatusCode);
        Assert.True(await TestVerisi.BekleAsync(
            () => Task.FromResult(kayitlar.Satirlar.Any(s => s.Contains("Redis yapılandırılmamış; geçiş boşaltması atlandı.", StringComparison.Ordinal))),
            Kisa));
    }

    /// <summary>Eski tüketicinin yazıp onaylayamadığı durum: kayıt veritabanında zaten vardır.</summary>
    private async Task OncedenYazAsync(QueuedLogEntry girdi)
    {
        await using var ds = NpgsqlDataSource.Create(containers.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand(
            "INSERT INTO log_entries (id, service_name, level, message, received_at) VALUES ($1, $2, $3, $4, $5)");
        cmd.Parameters.AddWithValue(girdi.Id);
        cmd.Parameters.AddWithValue(girdi.ServiceName);
        cmd.Parameters.AddWithValue(girdi.Level);
        cmd.Parameters.AddWithValue(girdi.Message);
        cmd.Parameters.AddWithValue(girdi.ReceivedAt);
        await cmd.ExecuteNonQueryAsync(Ct);
    }
}
