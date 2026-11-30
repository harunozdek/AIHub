using System.Text;
using AIHub.Application.LogSources;
using AIHub.Application.Tests.Users;
using AIHub.Domain.LogSources;
using AIHub.Domain.Monitoring;

namespace AIHub.Application.Tests.LogSources;

// Spec 0017 — R-1, R-2, R-4, R-6 / AC-2, AC-3, AC-5, AC-6, AC-7.
public class LogKaynagiHandlerTestleri
{
    private static readonly DateTimeOffset Simdi = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
    private readonly SahteLogKaynagiDeposu _depo = new();
    private readonly SiraliAnahtarUretici _anahtarlar = new();
    private readonly SahteKullaniciDeposu _kullanicilar = new();
    private readonly AyarlanabilirSaat _saat = new(Simdi);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AddLogSourceHandler Ekle => new(_depo, _anahtarlar, _saat);

    private RegenerateLogSourceKeyHandler Yenile => new(_depo, _anahtarlar, _saat);

    private RevokeLogSourceKeyHandler Iptal => new(_depo, _saat);

    private ListLogSourcesHandler Listele => new(_depo, _kullanicilar);

    [Fact]
    public async Task Ekleme_ham_anahtari_bir_kez_dondurur_depoya_yalnizca_hash_gider()
    {
        var ekleyen = _kullanicilar.Ekle("ayse");

        var sonuc = await Ekle.HandleAsync(new AddLogSourceCommand("  odeme-servisi ", ekleyen.Id), Ct);

        Assert.True(sonuc.IsSuccess);
        Assert.Equal("aih_test0001", sonuc.Value.ApiKey);
        Assert.Equal("odeme-servisi", sonuc.Value.ServiceName);
        var kaynak = Assert.Single(_depo.Sources);
        Assert.Equal(sonuc.Value.Id, kaynak.Id);
        Assert.Equal(Simdi, kaynak.CreatedAt);
        var anahtar = Assert.Single(_depo.Keys);
        Assert.Equal("hash:aih_test0001", Encoding.UTF8.GetString(anahtar.Hash));
        Assert.DoesNotContain("aih_test0001", sonuc.Value.ToString());
    }

    [Theory]
    [InlineData("   ", "serviceName.required")]
    [InlineData("AIHub.Panel", "serviceName.reserved")]
    public async Task Gecersiz_ad_reddedilir_kaynak_ve_anahtar_eklenmez(string ad, string kod)
    {
        var sonuc = await Ekle.HandleAsync(new AddLogSourceCommand(ad, Guid.CreateVersion7()), Ct);

        Assert.Equal(kod, Assert.Single(sonuc.Errors).Code);
        Assert.Empty(_depo.Sources);
        Assert.Empty(_depo.Keys);
    }

    [Fact]
    public async Task Zaten_kaynak_olan_ad_alan_hatasiyla_reddedilir_ve_yeni_anahtar_saklanmaz()
    {
        await Ekle.HandleAsync(new AddLogSourceCommand("odeme", Guid.CreateVersion7()), Ct);

        var sonuc = await Ekle.HandleAsync(new AddLogSourceCommand("odeme", Guid.CreateVersion7()), Ct);

        Assert.Equal(LogSourceErrors.ServiceNameTaken, Assert.Single(sonuc.Errors));
        Assert.Equal("serviceName", LogSourceErrors.ServiceNameTaken.Field);
        Assert.Single(_depo.Keys);
    }

    [Fact]
    public async Task Yenileme_eski_anahtari_kapatir_yeni_anahtari_bir_kez_dondurur_ve_yapani_kaydeder()
    {
        var eklenen = (await Ekle.HandleAsync(new AddLogSourceCommand("odeme", Guid.CreateVersion7()), Ct)).Value;
        var yenileyen = _kullanicilar.Ekle("mehmet");
        _saat.UtcNow = Simdi.AddHours(1);

        var sonuc = await Yenile.HandleAsync(new RegenerateLogSourceKeyCommand(eklenen.Id, yenileyen.Id), Ct);

        Assert.Equal("aih_test0002", sonuc.Value.ApiKey);
        Assert.Equal("odeme", sonuc.Value.ServiceName);
        Assert.Equal([false, true], _depo.Keys.Select(k => k.Active));
        var satir = Assert.Single(await Listele.HandleAsync(Ct));
        Assert.True(satir.HasActiveKey);
        Assert.Equal(LogSourceKeyAction.Generated, satir.KeyAction);
        Assert.Equal("mehmet", satir.KeyActionBy);
        Assert.Equal(Simdi.AddHours(1), satir.KeyActionAt);
    }

    [Fact]
    public async Task Iptal_aktif_anahtari_kapatir_satir_Iptal_edildi_ve_iptal_edeni_gosterir()
    {
        var ekleyen = _kullanicilar.Ekle("ayse");
        var eklenen = (await Ekle.HandleAsync(new AddLogSourceCommand("odeme", ekleyen.Id), Ct)).Value;
        var iptalEden = _kullanicilar.Ekle("zeynep");
        _saat.UtcNow = Simdi.AddMinutes(30);

        Assert.True((await Iptal.HandleAsync(new RevokeLogSourceKeyCommand(eklenen.Id, iptalEden.Id), Ct)).IsSuccess);

        var satir = Assert.Single(await Listele.HandleAsync(Ct));
        Assert.False(satir.HasActiveKey);
        Assert.Equal(LogSourceKeyAction.Revoked, satir.KeyAction);
        Assert.Equal("zeynep", satir.KeyActionBy);
        Assert.Equal(Simdi.AddMinutes(30), satir.KeyActionAt);
        Assert.Equal("ayse", satir.CreatedBy);
    }

    [Fact]
    public async Task Iptal_edilmis_kaynakta_yenile_yeni_aktif_anahtar_uretir()
    {
        var eklenen = (await Ekle.HandleAsync(new AddLogSourceCommand("odeme", Guid.CreateVersion7()), Ct)).Value;
        await Iptal.HandleAsync(new RevokeLogSourceKeyCommand(eklenen.Id, Guid.CreateVersion7()), Ct);

        await Yenile.HandleAsync(new RegenerateLogSourceKeyCommand(eklenen.Id, Guid.CreateVersion7()), Ct);

        Assert.True(Assert.Single(await Listele.HandleAsync(Ct)).HasActiveKey);
    }

    [Fact]
    public async Task Olmayan_kaynakta_yenile_ve_iptal_bulunamadi_doner()
    {
        Assert.Equal(LogSourceErrors.NotFound, Assert.Single((await Yenile.HandleAsync(new RegenerateLogSourceKeyCommand(Guid.CreateVersion7(), Guid.CreateVersion7()), Ct)).Errors));
        Assert.Equal(LogSourceErrors.NotFound, Assert.Single((await Iptal.HandleAsync(new RevokeLogSourceKeyCommand(Guid.CreateVersion7(), Guid.CreateVersion7()), Ct)).Errors));
    }

    [Fact]
    public async Task Liste_ServiceNamee_gore_alfabetik_ve_aktarilan_kayitlar_Sistem_gorunur()
    {
        await Ekle.HandleAsync(new AddLogSourceCommand("zeta", _kullanicilar.Ekle("ayse").Id), Ct);
        await Ekle.HandleAsync(new AddLogSourceCommand("Beta", Guid.CreateVersion7()), Ct);
        _depo.Sources.Add(LogSource.Create(Guid.CreateVersion7(), "alfa", Simdi, SystemActor.Id).Value);

        var liste = await Listele.HandleAsync(Ct);

        Assert.Equal(["Beta", "alfa", "zeta"], liste.Select(s => s.ServiceName));
        Assert.Equal("Sistem", liste[1].CreatedBy);
        Assert.Equal("Sistem", liste[1].KeyActionBy);
        Assert.False(liste[1].HasActiveKey);
        Assert.Equal("ayse", liste[2].CreatedBy);
    }
}
