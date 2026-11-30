using AIHub.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace AIHub.Api.Tests;

// Spec 0019 — backend'in RabbitMQ bağlantı ayarları (AC-5…AC-8). Konteyner gerekmez: AddInfrastructure kayıt
// anında hiçbir dış sisteme bağlanmaz; Postgres ve Redis için yalnızca dize verilir.
public sealed class RabbitMqAyarTestleri
{
    private const string Sifre = "gizli-sifre-0019";

    private static Dictionary<string, string?> Gecerli() => new()
    {
        ["RabbitMq:Enabled"] = "true",
        ["RabbitMq:Host"] = "araci.yerel",
        ["RabbitMq:Port"] = "5673",
        ["RabbitMq:VirtualHost"] = "aihub",
        ["RabbitMq:UserName"] = "aihub-kullanici",
        ["RabbitMq:Password"] = Sifre,
    };

    private static IServiceCollection Kaydet(Dictionary<string, string?> ayarlar)
    {
        ayarlar["ConnectionStrings:Postgres"] = "Host=localhost;Database=kayit_testi";
        ayarlar["ConnectionStrings:Redis"] = "127.0.0.1:1";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(ayarlar).Build();
        return new ServiceCollection().AddInfrastructure(configuration);
    }

    private static bool FabrikaKayitli(IServiceCollection services) =>
        services.Any(d => d.ServiceType == typeof(IConnectionFactory));

    [Fact]
    public void AC5_Acikken_gecerli_ayarlar_baglanti_fabrikasina_aynen_gecer()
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
    public void AC6_Bolum_yokken_baglanti_kaydedilmez()
    {
        Assert.False(FabrikaKayitli(Kaydet([])));
    }

    [Fact]
    public void AC6_Gelistirme_ayarinda_rabbitmq_kapalidir_ve_sir_yoktur()
    {
        var yol = Path.Combine(RepoKoku(), "src", "AIHub.Api", "appsettings.Development.json");
        var bolum = new ConfigurationBuilder().AddJsonFile(yol).Build().GetSection("RabbitMq");

        Assert.True(bolum.Exists(), "Geliştirme ayarında RabbitMq bölümü olmalı.");
        Assert.Equal("false", bolum["Enabled"], ignoreCase: true);
        Assert.Null(bolum["UserName"]);
        Assert.Null(bolum["Password"]);

        var ayarlar = bolum.AsEnumerable().Where(p => p.Value is not null)
            .ToDictionary(p => p.Key, p => p.Value);
        Assert.False(FabrikaKayitli(Kaydet(ayarlar)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("abc")]
    public void AC7_Kapaliyken_gecersiz_alanlar_dogrulanmaz(string port)
    {
        var services = Kaydet(new()
        {
            ["RabbitMq:Enabled"] = "false",
            ["RabbitMq:Host"] = "",
            ["RabbitMq:Port"] = port,
            ["RabbitMq:Password"] = "",
        });

        Assert.False(FabrikaKayitli(services));
    }

    [Theory]
    [InlineData("Host", "", "RabbitMq:Host")]
    [InlineData("Host", "   ", "RabbitMq:Host")]
    [InlineData("Port", "0", "RabbitMq:Port")]
    [InlineData("Port", "65536", "RabbitMq:Port")]
    [InlineData("UserName", "", "RabbitMq:UserName")]
    [InlineData("Password", "", "RabbitMq:Password")]
    public void AC8_Acikken_gecersiz_alan_acilisi_alan_adiyla_durdurur(string alan, string deger, string beklenenAd)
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
