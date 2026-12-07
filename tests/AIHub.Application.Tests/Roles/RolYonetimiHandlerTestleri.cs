using AIHub.Application.Roles;
using AIHub.Application.Tests.Users;
using AIHub.Domain.Users;

namespace AIHub.Application.Tests.Roles;

// Spec 0023: rol oluşturma ve düzenleme (R-2, AC-1…AC-3), sabit roller (R-1, AC-4), silme (R-3, AC-5), liste (R-4).
public sealed class RolYonetimiHandlerTestleri
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly SahteKullaniciDeposu _depo = new();
    private readonly SahteRolDeposu _roller;

    public RolYonetimiHandlerTestleri() => _roller = new SahteRolDeposu(_depo);

    private SaveRoleHandler Kaydedici() => new(_depo, _roller, new AyarlanabilirSaat(Simdi));

    [Fact]
    public async Task Olusturma_adi_kirpar_secili_yetkileri_saklar_yonet_goruntuleyi_kapsar()
    {
        var sonuc = await Kaydedici().HandleAsync(new SaveRoleCommand(null, "  Kaynak yöneticisi ", [Permissions.LogSourcesManage]), CancellationToken.None);

        Assert.True(sonuc.IsSuccess);
        var rol = _depo.Roles[sonuc.Value];
        Assert.Equal("Kaynak yöneticisi", rol.Name);
        Assert.Equal([Permissions.LogSourcesManage], rol.Permissions);
        Assert.True(rol.Has(Permissions.LogSourcesView));
        Assert.False(rol.IsFixed);
    }

    [Theory]
    [InlineData("süper admin")]
    [InlineData("SÜPER ADMİN")]
    [InlineData("YETKİSİZ")]
    [InlineData("yetkısız")]
    [InlineData(" tam YETKI ")]
    public async Task Olusturma_kullanilan_ad_buyuk_kucuk_harf_farkiyla_da_reddedilir_sabit_adlar_ve_turkce_i_dahil(string ad)
    {
        var sayi = _depo.Roles.Count;

        var sonuc = await Kaydedici().HandleAsync(new SaveRoleCommand(null, ad, []), CancellationToken.None);

        Assert.Equal(RoleErrors.NameTaken, Assert.Single(sonuc.Errors));
        Assert.Equal(sayi, _depo.Roles.Count);
    }

    [Fact]
    public async Task Olusturma_gecersiz_ad_ve_bilinmeyen_yetki_birlikte_doner_rol_olusmaz()
    {
        var sayi = _depo.Roles.Count;

        var sonuc = await Kaydedici().HandleAsync(new SaveRoleCommand(null, " ", ["roles.manage"]), CancellationToken.None);

        Assert.Equal(["name", "permissions"], sonuc.Errors.Select(e => e.Field).Order());
        Assert.Equal(sayi, _depo.Roles.Count);
        Assert.Equal(0, _roller.SaveCount);
    }

    [Fact]
    public async Task Duzenleme_ad_ve_yetkileri_degistirir_ayni_adla_kaydetmek_ad_cakismasi_sayilmaz()
    {
        var id = (await Kaydedici().HandleAsync(new SaveRoleCommand(null, "Okuyucu", [Permissions.LogsView]), CancellationToken.None)).Value;

        var ayniAd = await Kaydedici().HandleAsync(new SaveRoleCommand(id, "OKUYUCU", [Permissions.DashboardView]), CancellationToken.None);

        Assert.True(ayniAd.IsSuccess);
        Assert.Equal("OKUYUCU", _depo.Roles[id].Name);
        Assert.Equal([Permissions.DashboardView], _depo.Roles[id].Permissions);
    }

    [Fact]
    public async Task Duzenleme_baska_rolun_adini_alamaz_silinmis_rol_bulunamaz()
    {
        var id = (await Kaydedici().HandleAsync(new SaveRoleCommand(null, "Birinci", []), CancellationToken.None)).Value;
        await Kaydedici().HandleAsync(new SaveRoleCommand(null, "İkinci", []), CancellationToken.None);

        Assert.Equal(RoleErrors.NameTaken, Assert.Single((await Kaydedici().HandleAsync(new SaveRoleCommand(id, "ikinci", []), CancellationToken.None)).Errors));
        Assert.Equal(RoleErrors.NotFound, Assert.Single((await Kaydedici().HandleAsync(new SaveRoleCommand(Guid.CreateVersion7(), "Yok", []), CancellationToken.None)).Errors));
        Assert.Equal("Birinci", _depo.Roles[id].Name);
    }

    [Fact]
    public async Task Sabit_roller_duzenlenemez_ve_silinemez_tam_yetki_duzenlenir_ve_kullanicisi_yokken_silinir()
    {
        var silici = new DeleteRoleHandler(_depo, _roller);

        Assert.Equal(RoleErrors.Fixed, Assert.Single((await Kaydedici().HandleAsync(new SaveRoleCommand(Role.SuperAdminId, "Yeni", []), CancellationToken.None)).Errors));
        Assert.Equal(RoleErrors.Fixed, Assert.Single((await Kaydedici().HandleAsync(new SaveRoleCommand(Role.NoAccessId, "Yeni", [Permissions.LogsView]), CancellationToken.None)).Errors));
        Assert.Equal(RoleErrors.Fixed, Assert.Single((await silici.HandleAsync(Role.SuperAdminId, CancellationToken.None)).Errors));
        Assert.Equal(RoleErrors.Fixed, Assert.Single((await silici.HandleAsync(Role.NoAccessId, CancellationToken.None)).Errors));
        Assert.Equal(Role.SuperAdminName, _depo.Roles[Role.SuperAdminId].Name);
        Assert.Empty(_depo.Roles[Role.NoAccessId].Permissions);

        Assert.True((await Kaydedici().HandleAsync(new SaveRoleCommand(Role.FullAccessId, "Geniş yetki", [Permissions.LogsView]), CancellationToken.None)).IsSuccess);
        Assert.True((await silici.HandleAsync(Role.FullAccessId, CancellationToken.None)).IsSuccess);
        Assert.False(_depo.Roles.ContainsKey(Role.FullAccessId));
    }

    [Fact]
    public async Task Silme_kullanicisi_olan_rol_yalnizca_pasif_kullanicisi_olsa_da_sayiyla_reddedilir()
    {
        var id = (await Kaydedici().HandleAsync(new SaveRoleCommand(null, "Dolu", []), CancellationToken.None)).Value;
        _depo.Ekle("pasif-a", aktif: false, rol: id);
        _depo.Ekle("pasif-b", aktif: false, rol: id);

        var sonuc = await new DeleteRoleHandler(_depo, _roller).HandleAsync(id, CancellationToken.None);

        Assert.Equal(RoleErrors.InUse(2), Assert.Single(sonuc.Errors));
        Assert.Contains("2 kullanıcı", sonuc.Errors[0].Message);
        Assert.True(_depo.Roles.ContainsKey(id));
    }

    [Fact]
    public async Task Silme_bulunamayan_rol()
    {
        Assert.Equal(RoleErrors.NotFound, Assert.Single((await new DeleteRoleHandler(_depo, _roller).HandleAsync(Guid.CreateVersion7(), CancellationToken.None)).Errors));
    }

    [Fact]
    public async Task Liste_once_super_admin_sonra_yetkisiz_sonra_ada_gore_kullanici_sayisi_ve_etkin_yetkilerle()
    {
        var zeta = (await Kaydedici().HandleAsync(new SaveRoleCommand(null, "Zeta", [Permissions.UsersManage]), CancellationToken.None)).Value;
        await Kaydedici().HandleAsync(new SaveRoleCommand(null, "Alfa", []), CancellationToken.None);
        _depo.Ekle("z-kullanici", rol: zeta);
        _depo.Ekle("tam");

        var liste = await new ListRolesHandler(_roller).HandleAsync(CancellationToken.None);

        Assert.Equal([Role.SuperAdminName, Role.NoAccessName, "Alfa", Role.FullAccessName, "Zeta"], liste.Select(r => r.Name));
        var super = liste[0];
        Assert.True(super.IsFixed && super.IsSuperAdmin);
        Assert.Equal(Permissions.AllCodes, super.EffectivePermissions);
        Assert.True(liste[1].IsFixed);
        Assert.Empty(liste[1].EffectivePermissions);
        var z = liste.Single(r => r.Name == "Zeta");
        Assert.Equal(1, z.UserCount);
        Assert.Equal([Permissions.UsersManage], z.Permissions);
        Assert.Equal([Permissions.UsersView, Permissions.UsersManage], z.EffectivePermissions);
        Assert.Equal(1, liste.Single(r => r.Name == Role.FullAccessName).UserCount);
    }

    /// <summary>Review 1 F-1: özel roller Türkçe alfabeye göre sıralanır; kod noktası sırası Ç, Ö, Ş, Ü'yü Z'den sonraya atar.</summary>
    [Fact]
    public async Task Liste_ozel_rolleri_turkce_alfabeye_gore_buyuk_kucuk_harf_duyarsiz_siralar()
    {
        foreach (var ad in new[] { "Zeta", "Üretim", "şube", "Öğrenci işleri", "Destek", "Çağrı merkezi", "ılık", "Ceza" })
        {
            Assert.True((await Kaydedici().HandleAsync(new SaveRoleCommand(null, ad, []), CancellationToken.None)).IsSuccess);
        }

        var liste = await new ListRolesHandler(_roller).HandleAsync(CancellationToken.None);

        Assert.Equal(
            [Role.SuperAdminName, Role.NoAccessName, "Ceza", "Çağrı merkezi", "Destek", "ılık", "Öğrenci işleri", "şube", Role.FullAccessName, "Üretim", "Zeta"],
            liste.Select(r => r.Name));
    }
}
