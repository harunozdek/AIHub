using AIHub.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace AIHub.Api.Tests;

// Backend'in RabbitMQ bağlantı ayarları: Spec 0019 AC-5 ve AC-8 (geçersiz alan) ile Spec 0020 AC-8 (RabbitMQ zorunlu).
// Konteyner gerekmez: AddLogIngestion kayıt anında hiçbir dış sisteme bağlanmaz.
public sealed class RabbitMqAyarTestleri
{
    private const string Sifre = "gizli-sifre-0019";

    private static Dictionary<string, string?> Gecerli() => new()
    {
        ["RabbitMq:Host"] = "araci.yerel",
        ["RabbitMq:Port"] = "5673",
        ["RabbitMq:VirtualHost"] = "aihub",
        ["RabbitMq:UserName"] = "aihub-kullanici",
        ["RabbitMq:Password"] = Sifre,
    };

    private static IServiceCollection Kaydet(Dictionary<string, string?> ayarlar)
    {
        ayarlar["ConnectionStrings:Postgres"] = "Host=localhost;Database=kayit_testi";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(ayarlar).Build();
        return new ServiceCollection().AddLogging().AddInfrastructure(configuration).AddLogIngestion(configuration);
    }

    [Fact]
    public void AC5_Gecerli_ayarlar_baglanti_fabrikasina_aynen_gecer()
    {
        using var provider = Kaydet(Gecerli()).BuildServiceProvider();

        var fabrika = Assert.IsType<ConnectionFactory>(provider.GetRequiredService<IConnectionFactory>());
        Assert.Equal("araci.yerel", fabrika.HostName);
        Assert.Equal(5673, fabrika.Port);
        Assert.Equal("aihub", fabrika.VirtualHost);
        Assert.Equal("aihub-kullanici", fabrika.UserName);
        Assert.Equal(Sifre, fabrika.Password);
    }

    [Fact]
    public void AC5_Port_ve_sanal_host_verilmezse_5672_ve_kok_kullanilir()
    {
        var ayarlar = Gecerli();
        ayarlar.Remove("RabbitMq:Port");
        ayarlar.Remove("RabbitMq:VirtualHost");
        using var provider = Kaydet(ayarlar).BuildServiceProvider();

        var fabrika = Assert.IsType<ConnectionFactory>(provider.GetRequiredService<IConnectionFactory>());
        Assert.Equal(5672, fabrika.Port);
        Assert.Equal("/", fabrika.VirtualHost);
    }

    [Fact]
    public void Spec0020_Yayin_zaman_asimi_baglanti_suresine_de_uygulanir()
    {
        var ayarlar = Gecerli();
        ayarlar["Ingestion:PublishTimeout"] = "00:00:03";
        using var provider = Kaydet(ayarlar).BuildServiceProvider();

        var fabrika = Assert.IsType<ConnectionFactory>(provider.GetRequiredService<IConnectionFactory>());
        Assert.Equal(TimeSpan.FromSeconds(3), fabrika.RequestedConnectionTimeout);
        Assert.False(fabrika.AutomaticRecoveryEnabled);
    }

    [Fact]
    public void Spec0020_AC8_Bolum_yokken_acilis_rabbitmq_gerektirir_hatasiyla_durur()
    {
        var hata = Assert.Throws<InvalidOperationException>(() => Kaydet([]));

        Assert.Contains("Log kabulü RabbitMQ gerektirir", hata.Message);
        Assert.Contains("RabbitMq", hata.Message);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("False")]
    public void Spec0020_AC8_Kapaliyken_acilis_durur_sifre_mesajda_yok(string kapali)
    {
        var ayarlar = Gecerli();
        ayarlar["RabbitMq:Enabled"] = kapali;

        var hata = Assert.Throws<InvalidOperationException>(() => Kaydet(ayarlar));

        Assert.Contains("Log kabulü RabbitMQ gerektirir", hata.Message);
        Assert.Contains("RabbitMq:Enabled", hata.Message);
        Assert.DoesNotContain(Sifre, hata.Message);
    }

    [Fact]
    public void Spec0020_Kuyruk_kullanmayan_araclar_rabbitmq_ayari_istemez()
    {
        // DemoSeed yalnızca AddInfrastructure'ı çağırır (plan 0020, risk 8).
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = "Host=localhost;Database=kayit_testi",
        }).Build();

        var services = new ServiceCollection().AddInfrastructure(configuration);

        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IConnectionFactory));
    }

    [Fact]
    public void Spec0020_Gelistirme_ayarinda_rabbitmq_acik_ve_sir_yok()
    {
        var yol = Path.Combine(RepoKoku(), "src", "AIHub.Api", "appsettings.Development.json");
        var bolum = new ConfigurationBuilder().AddJsonFile(yol).Build().GetSection("RabbitMq");

        Assert.True(bolum.Exists(), "Geliştirme ayarında RabbitMq bölümü olmalı.");
        Assert.Null(bolum["Enabled"]);
        Assert.Equal("localhost", bolum["Host"]);
        Assert.Null(bolum["UserName"]);
        Assert.Null(bolum["Password"]);
    }

    [Fact]
    public void Spec0021_AC7_Ayar_verilmezse_parti_ve_sinir_varsayilanlari_200_250ms_1000000()
    {
        var varsayilan = new AIHub.Infrastructure.Queue.IngestionOptions();

        Assert.Equal(200, varsayilan.BatchSize);
        Assert.Equal(TimeSpan.FromMilliseconds(250), varsayilan.BatchMaxWait);
        Assert.Equal(1_000_000, varsayilan.MaxQueueLength);
        Assert.True(varsayilan.PrefetchCount >= varsayilan.BatchSize);
        Assert.Empty(varsayilan.InvalidFields());
        // Varsayılanlarla kayıt hatasız tamamlanır.
        Kaydet(Gecerli());
    }

    [Theory]
    [InlineData("BatchSize", "0")]
    [InlineData("BatchSize", "-1")]
    [InlineData("BatchMaxWait", "00:00:00")]
    [InlineData("BatchMaxWait", "-00:00:01")]
    [InlineData("MaxQueueLength", "0")]
    [InlineData("MaxQueueLength", "-5")]
    public void Spec0021_AC7_Sifir_ya_da_negatif_deger_acilisi_alan_adiyla_durdurur(string alan, string deger)
    {
        var ayarlar = Gecerli();
        ayarlar[$"Ingestion:{alan}"] = deger;

        var hata = Assert.Throws<InvalidOperationException>(() => Kaydet(ayarlar));

        Assert.Contains($"Ingestion:{alan}", hata.Message);
    }

    [Fact]
    public void Spec0021_Prefetch_parti_boyutundan_kucukse_acilis_durur()
    {
        var ayarlar = Gecerli();
        ayarlar["Ingestion:BatchSize"] = "300";
        ayarlar["Ingestion:PrefetchCount"] = "100";

        var hata = Assert.Throws<InvalidOperationException>(() => Kaydet(ayarlar));

        Assert.Contains("Ingestion:PrefetchCount", hata.Message);
    }

    [Theory]
    [InlineData("Host", "", "RabbitMq:Host")]
    [InlineData("Host", "   ", "RabbitMq:Host")]
    [InlineData("Port", "0", "RabbitMq:Port")]
    [InlineData("Port", "65536", "RabbitMq:Port")]
    [InlineData("UserName", "", "RabbitMq:UserName")]
    [InlineData("Password", "", "RabbitMq:Password")]
    public void AC8_Gecersiz_alan_acilisi_alan_adiyla_durdurur(string alan, string deger, string beklenenAd)
    {
        var ayarlar = Gecerli();
        ayarlar[$"RabbitMq:{alan}"] = deger;

        var hata = Assert.Throws<InvalidOperationException>(() => Kaydet(ayarlar));

        Assert.Contains(beklenenAd, hata.Message);
        Assert.DoesNotContain(Sifre, hata.Message);
    }

    [Fact]
    public void AC8_Kullanici_ve_sifre_hic_verilmezse_ikisi_de_adlandirilir()
    {
        var ayarlar = Gecerli();
        ayarlar.Remove("RabbitMq:UserName");
        ayarlar.Remove("RabbitMq:Password");

        var hata = Assert.Throws<InvalidOperationException>(() => Kaydet(ayarlar));

        Assert.Contains("RabbitMq:UserName", hata.Message);
        Assert.Contains("RabbitMq:Password", hata.Message);
    }

    private static string RepoKoku()
    {
        var dizin = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dizin.FullName, "AIHub.slnx")))
        {
            dizin = dizin.Parent ?? throw new InvalidOperationException("Repo kökü (AIHub.slnx) bulunamadı.");
        }

        return dizin.FullName;
    }
}
