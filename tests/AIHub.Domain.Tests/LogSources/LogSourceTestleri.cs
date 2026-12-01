using AIHub.Domain.Logs;
using AIHub.Domain.LogSources;

namespace AIHub.Domain.Tests.LogSources;

// Spec 0017 — R-1, R-6, AC-3, AC-7: log kaynağı kuralları.
public class LogSourceTestleri
{
    private static readonly DateTimeOffset Simdi = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ekleyen = Guid.CreateVersion7();

    [Fact]
    public void Yeni_kaynak_kirpilmis_adla_ve_anahtari_uretilmis_olarak_dogar()
    {
        var kaynak = LogSource.Create(Guid.CreateVersion7(), "  odeme-servisi ", Simdi, Ekleyen).Value;

        Assert.Equal("odeme-servisi", kaynak.ServiceName);
        Assert.Equal(Simdi, kaynak.CreatedAt);
        Assert.Equal(Ekleyen, kaynak.CreatedBy);
        Assert.Equal(LogSourceKeyAction.Generated, kaynak.KeyAction);
        Assert.Equal(Simdi, kaynak.KeyActionAt);
        Assert.Equal(Ekleyen, kaynak.KeyActionBy);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Bos_ServiceName_alan_hatasiyla_reddedilir(string? ad)
    {
        var sonuc = LogSource.Create(Guid.CreateVersion7(), ad, Simdi, Ekleyen);

        var hata = Assert.Single(sonuc.Errors);
        Assert.Equal("serviceName.required", hata.Code);
        Assert.Equal("serviceName", hata.Field);
    }

    [Fact]
    public void Sinirdaki_uzunluk_kabul_edilir_bir_fazlasi_reddedilir()
    {
        Assert.True(LogSource.Create(Guid.CreateVersion7(), new string('a', ServiceNamePolicy.MaxLength), Simdi, Ekleyen).IsSuccess);

        var sonuc = LogSource.Create(Guid.CreateVersion7(), new string('a', ServiceNamePolicy.MaxLength + 1), Simdi, Ekleyen);
        Assert.Equal("serviceName.length", Assert.Single(sonuc.Errors).Code);
    }

    [Theory]
    [InlineData("AIHub.Api")]
    [InlineData("AIHub.Panel")]
    [InlineData(" AIHub.Api ")]
    public void AIHubin_kendi_adlari_kaynak_olamaz(string ad)
    {
        var hata = Assert.Single(LogSource.Create(Guid.CreateVersion7(), ad, Simdi, Ekleyen).Errors);

        Assert.Equal("serviceName.reserved", hata.Code);
        Assert.Equal("serviceName", hata.Field);
    }

    [Fact]
    public void Ayrilmis_adlara_benzeyen_farkli_adlar_kabul_edilir()
    {
        // Karşılaştırma log kayıtlarındaki gibi birebirdir (Spec 0017, R-1; 0005).
        Assert.True(LogSource.Create(Guid.CreateVersion7(), "aihub.api", Simdi, Ekleyen).IsSuccess);
        Assert.True(LogSource.Create(Guid.CreateVersion7(), "AIHub.Api2", Simdi, Ekleyen).IsSuccess);
    }

    [Fact]
    public void Iptal_ve_yeniden_uretim_son_islemi_yapan_ve_zamani_kaydeder()
    {
        var kaynak = LogSource.Create(Guid.CreateVersion7(), "odeme-servisi", Simdi, Ekleyen).Value;
        var iptalEden = Guid.CreateVersion7();

        kaynak.KeyRevoked(iptalEden, Simdi.AddMinutes(5));
        Assert.Equal(LogSourceKeyAction.Revoked, kaynak.KeyAction);
        Assert.Equal(iptalEden, kaynak.KeyActionBy);
        Assert.Equal(Simdi.AddMinutes(5), kaynak.KeyActionAt);

        kaynak.KeyGenerated(Ekleyen, Simdi.AddMinutes(9));
        Assert.Equal(LogSourceKeyAction.Generated, kaynak.KeyAction);
        Assert.Equal(Ekleyen, kaynak.KeyActionBy);
        Assert.Equal(Simdi.AddMinutes(9), kaynak.KeyActionAt);
        Assert.Equal(Ekleyen, kaynak.CreatedBy);
    }
}
