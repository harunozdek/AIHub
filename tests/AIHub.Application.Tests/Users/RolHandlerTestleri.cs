using AIHub.Application.Users;
using AIHub.Domain.Users;

namespace AIHub.Application.Tests.Users;

// Spec 0022: Süper Admin koruması (R-10, AC-9), oturumun yetkileri (R-8), kendi bilgisi (R-9, AC-8) ve yeni
// kullanıcının rolü (R-5, AC-2).
public sealed class RolHandlerTestleri
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly SahteKullaniciDeposu _depo = new();
    private readonly SahteHasher _hasher = new();
    private readonly AyarlanabilirSaat _saat = new(Simdi);

    private Task<AIHub.Domain.Common.Result<bool>> Pasiflestir(User hedef, User aktor, bool aktorSuperAdmin) =>
        new SetUserActiveHandler(_depo, _saat).HandleAsync(new SetUserActiveCommand(hedef.Id, false, aktor.Id, aktorSuperAdmin), CancellationToken.None);

    [Fact]
    public async Task Super_admin_olmayan_super_admini_pasiflestiremez_ve_etkinlestiremez()
    {
        var super = _depo.Ekle("super", rol: Role.SuperAdminId);
        var pasifSuper = _depo.Ekle("pasif-super", aktif: false, rol: Role.SuperAdminId);
        var yonetici = _depo.Ekle("yonetici");

        Assert.Equal(UserErrors.Forbidden, Assert.Single((await Pasiflestir(super, yonetici, aktorSuperAdmin: false)).Errors));
        var etkinlestir = await new SetUserActiveHandler(_depo, _saat)
            .HandleAsync(new SetUserActiveCommand(pasifSuper.Id, true, yonetici.Id, ActorIsSuperAdmin: false), CancellationToken.None);
        Assert.Equal(UserErrors.Forbidden, Assert.Single(etkinlestir.Errors));

        Assert.True(super.IsActive);
        Assert.False(pasifSuper.IsActive);
        Assert.Equal(0, _depo.SaveCount);
    }

    [Fact]
    public async Task Son_aktif_super_admin_pasiflestirilemez_baska_super_admin_varken_pasiflestirilir()
    {
        var birinci = _depo.Ekle("birinci", rol: Role.SuperAdminId);
        var ikinci = _depo.Ekle("ikinci", rol: Role.SuperAdminId);
        _depo.Ekle("tam-yetkili");

        Assert.True((await Pasiflestir(ikinci, birinci, aktorSuperAdmin: true)).IsSuccess);
        Assert.False(ikinci.IsActive);

        // Artık tek aktif Süper Admin "birinci": başka bir Süper Admin (pasif olsa da) onu pasifleştiremez.
        var sonuc = await Pasiflestir(birinci, ikinci, aktorSuperAdmin: true);
        Assert.Equal(UserErrors.CannotDeactivateLastSuperAdmin, Assert.Single(sonuc.Errors));
        Assert.True(birinci.IsActive);
    }

    [Fact]
    public async Task Super_admin_olmayan_kullanici_super_admin_olmayani_yine_pasiflestirebilir()
    {
        _depo.Ekle("super", rol: Role.SuperAdminId);
        var yonetici = _depo.Ekle("yonetici");
        var hedef = _depo.Ekle("hedef");

        Assert.True((await Pasiflestir(hedef, yonetici, aktorSuperAdmin: false)).IsSuccess);
        Assert.False(hedef.IsActive);
    }

    [Fact]
    public async Task Oturum_rolun_etkin_yetkilerini_tasir_super_admin_hepsini()
    {
        var operatorRol = Role.Create(Guid.CreateVersion7(), "Operatör", [Permissions.LogSourcesManage], Simdi);
        _depo.Roles[operatorRol.Id] = operatorRol;
        var op = _depo.Ekle("operator.kullanici", rol: operatorRol.Id);
        var super = _depo.Ekle("super", rol: Role.SuperAdminId);
        var dogrulayici = new PanelSessionValidator(_depo);

        var opOturum = await dogrulayici.ValidateAsync(op.Id, op.SecurityStamp, CancellationToken.None);
        var superOturum = await dogrulayici.ValidateAsync(super.Id, super.SecurityStamp, CancellationToken.None);

        Assert.NotNull(opOturum);
        Assert.Equal(["log-sources.view", "log-sources.manage"], opOturum.Permissions);
        Assert.True(opOturum.Has(Permissions.LogSourcesView));
        Assert.False(opOturum.Has(Permissions.UsersView));
        Assert.Equal("Operatör", opOturum.RoleName);
        Assert.NotNull(superOturum);
        Assert.True(superOturum.IsSuperAdmin);
        Assert.Equal(Permissions.AllCodes, superOturum.Permissions);
    }

    [Fact]
    public async Task Rolun_yetkisi_degisince_sonraki_dogrulama_yeni_yetkiyi_tasir()
    {
        var rol = Role.Create(Guid.CreateVersion7(), "Değişen", [Permissions.UsersView], Simdi);
        _depo.Roles[rol.Id] = rol;
        var kullanici = _depo.Ekle("kullanici", rol: rol.Id);
        var dogrulayici = new PanelSessionValidator(_depo);
        Assert.True((await dogrulayici.ValidateAsync(kullanici.Id, kullanici.SecurityStamp, CancellationToken.None))!.Has(Permissions.UsersView));

        _depo.Roles[rol.Id] = Role.Create(rol.Id, "Değişen", [], Simdi);

        Assert.False((await dogrulayici.ValidateAsync(kullanici.Id, kullanici.SecurityStamp, CancellationToken.None))!.Has(Permissions.UsersView));
    }

    [Fact]
    public async Task Kendi_bilgisi_rol_adi_super_admin_bayragi_ve_etkin_yetkileri_doner()
    {
        var tam = _depo.Ekle("tam");

        var ben = await new CurrentUserHandler(_depo).HandleAsync(tam.Id, CancellationToken.None);

        Assert.NotNull(ben);
        Assert.Equal(Role.FullAccessName, ben.RoleName);
        Assert.False(ben.IsSuperAdmin);
        Assert.Equal(Permissions.AllCodes, ben.Permissions);
        Assert.Null(await new CurrentUserHandler(_depo).HandleAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    // Spec 0023, R-6 (0022 R-5'i değiştirir; AC-14): "panelden eklenen kullanıcı Tam yetki alır" iddiası R-6'ya göre güncellendi.
    [Fact]
    public async Task Yeni_kullanici_ilk_yonetici_super_admin_super_admin_secer_digerleri_yetkisiz_alir()
    {
        var bootstrap = await new BootstrapAdminHandler(_depo, Ekleyici())
            .HandleAsync(new BootstrapAdminCommand("ilk-yonetici", "İlk Yönetici", "ilk-yonetici-sifresi"), CancellationToken.None);
        var superSecti = await Ekleyici().HandleAsync(Ekle("secilen", Role.FullAccessId, aktorSuperAdmin: true), CancellationToken.None);
        var superOlmayan = await Ekleyici().HandleAsync(Ekle("yetkisiz", rol: null, aktorSuperAdmin: false), CancellationToken.None);

        Assert.True(bootstrap.IsSuccess);
        Assert.Equal(Role.SuperAdminId, _depo.Users.Single(u => u.UserName == "ilk-yonetici").RoleId);
        Assert.Equal(Role.FullAccessId, _depo.Users.Single(u => u.Id == superSecti.Value).RoleId);
        Assert.Equal(Role.NoAccessId, _depo.Users.Single(u => u.Id == superOlmayan.Value).RoleId);
    }

    [Fact]
    public async Task Yeni_kullanici_super_admin_rol_secmezse_ya_da_rol_yoksa_alan_hatasi_kullanici_olusmaz()
    {
        var secmedi = await Ekleyici().HandleAsync(Ekle("a-kullanici", rol: null, aktorSuperAdmin: true), CancellationToken.None);
        var yokRol = await Ekleyici().HandleAsync(Ekle("b-kullanici", Guid.CreateVersion7(), aktorSuperAdmin: true), CancellationToken.None);

        Assert.Equal(UserErrors.RoleRequired, Assert.Single(secmedi.Errors));
        Assert.Equal(UserErrors.RoleNotFound, Assert.Single(yokRol.Errors));
        Assert.Empty(_depo.Users);
    }

    [Fact]
    public async Task Yeni_kullanici_super_admin_olmayan_rol_gonderirse_yetki_hatasi_kullanici_olusmaz()
    {
        var sonuc = await Ekleyici().HandleAsync(Ekle("gonderen", Role.SuperAdminId, aktorSuperAdmin: false), CancellationToken.None);

        Assert.Equal(UserErrors.Forbidden, Assert.Single(sonuc.Errors));
        Assert.Empty(_depo.Users);
    }

    [Fact]
    public async Task Rol_degistirme_super_admin_rolu_degistirir_pasif_kullanicida_da_super_admin_rolune_alabilir()
    {
        var super = _depo.Ekle("super", rol: Role.SuperAdminId);
        var aktif = _depo.Ekle("aktif");
        var pasif = _depo.Ekle("pasif", aktif: false);

        Assert.True((await RolDegistir(aktif, Role.NoAccessId, super)).IsSuccess);
        Assert.True((await RolDegistir(pasif, Role.SuperAdminId, super)).IsSuccess);

        Assert.Equal(Role.NoAccessId, aktif.RoleId);
        Assert.Equal(Role.SuperAdminId, pasif.RoleId);
    }

    [Fact]
    public async Task Rol_degistirme_kendi_rolu_super_admin_olmayan_ve_bulunamayan_rol_reddedilir()
    {
        var super = _depo.Ekle("super", rol: Role.SuperAdminId);
        var ikinci = _depo.Ekle("ikinci", rol: Role.SuperAdminId);
        var hedef = _depo.Ekle("hedef");

        Assert.Equal(UserErrors.CannotChangeOwnRole, Assert.Single((await RolDegistir(super, Role.FullAccessId, super)).Errors));
        Assert.Equal(UserErrors.Forbidden, Assert.Single((await RolDegistir(hedef, Role.NoAccessId, hedef, aktorSuperAdmin: false)).Errors));
        Assert.Equal(UserErrors.RoleNotFound, Assert.Single((await RolDegistir(hedef, Guid.CreateVersion7(), super)).Errors));

        Assert.Equal(Role.SuperAdminId, super.RoleId);
        Assert.Equal(Role.SuperAdminId, ikinci.RoleId);
        Assert.Equal(Role.FullAccessId, hedef.RoleId);
        Assert.Equal(0, _depo.SaveCount);
    }

    [Fact]
    public async Task Rol_degistirme_son_aktif_super_admin_baska_role_alinamaz_baska_aktif_super_admin_varken_alinir()
    {
        var birinci = _depo.Ekle("birinci", rol: Role.SuperAdminId);
        var ikinci = _depo.Ekle("ikinci", rol: Role.SuperAdminId);
        _depo.Ekle("pasif-super", aktif: false, rol: Role.SuperAdminId);

        Assert.True((await RolDegistir(ikinci, Role.FullAccessId, birinci)).IsSuccess);

        // Artık tek aktif Süper Admin "birinci"; pasif Süper Admin sayılmaz. "ikinci" Süper Admin değil, ama kural handler'da
        // aktörün kendisinden bağımsız olarak denetlenir: başka bir Süper Admin oturumu taklit edilir.
        var sonuc = await RolDegistir(birinci, Role.FullAccessId, ikinci);
        Assert.Equal(UserErrors.CannotRemoveLastSuperAdmin, Assert.Single(sonuc.Errors));
        Assert.Equal(Role.SuperAdminId, birinci.RoleId);
    }

    private CreateUserHandler Ekleyici() => new(_depo, new SahteRolDeposu(_depo), _hasher, _saat);

    private static CreateUserCommand Ekle(string ad, Guid? rol, bool aktorSuperAdmin) =>
        new(ad, ad, "yeni-sifre-1234", Guid.CreateVersion7(), rol, aktorSuperAdmin);

    private Task<AIHub.Domain.Common.Result<bool>> RolDegistir(User hedef, Guid rol, User aktor, bool aktorSuperAdmin = true) =>
        new ChangeUserRoleHandler(_depo, new SahteRolDeposu(_depo))
            .HandleAsync(new ChangeUserRoleCommand(hedef.Id, rol, aktor.Id, aktorSuperAdmin), CancellationToken.None);
}
