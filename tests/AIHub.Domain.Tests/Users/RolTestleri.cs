using AIHub.Domain.Users;

namespace AIHub.Domain.Tests.Users;

// Spec 0023: rol adı ve yetki seçimi kuralı (R-2, AC-2), sabit roller (R-1, AC-4), rol düzenleme (AC-1, AC-3).
public sealed class RolTestleri
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Ad_kurali_bos_ve_yalnizca_bosluk_reddedilir(string? ad)
    {
        Assert.Equal("name", Assert.Single(RoleNamePolicy.Validate(ad, [])).Field);
    }

    [Fact]
    public void Ad_kurali_50_karakter_kabul_51_red_kirpma_sonrasi_sayilir()
    {
        Assert.Empty(RoleNamePolicy.Validate(new string('a', 50), []));
        Assert.Empty(RoleNamePolicy.Validate("  " + new string('a', 50) + "  ", []));
        Assert.Equal("name", Assert.Single(RoleNamePolicy.Validate(new string('a', 51), [])).Field);
    }

    [Fact]
    public void Yetki_secimi_bos_olabilir_bilinmeyen_kod_reddedilir()
    {
        Assert.Empty(RoleNamePolicy.Validate("Operatör", []));
        Assert.Empty(RoleNamePolicy.Validate("Operatör", [Permissions.LogsView, Permissions.UsersManage]));
        Assert.Equal("permissions", Assert.Single(RoleNamePolicy.Validate("Operatör", ["roles.manage"])).Field);
    }

    /// <summary>Review 1 F-3: istekteki null öğe istisna değil, alan hatasıdır.</summary>
    [Fact]
    public void Yetki_seciminde_null_oge_alan_hatasidir()
    {
        Assert.Equal("permissions", Assert.Single(RoleNamePolicy.Validate("Operatör", [Permissions.LogsView, null!])).Field);
        Assert.False(Permissions.IsKnown(null));
    }

    [Theory]
    [InlineData("Yetkisiz", "YETKİSİZ")]
    [InlineData("Yetkisiz", "yetkısız")]
    [InlineData("İzleyici", "izleyici")]
    [InlineData("Süper Admin", " süper admİn ")]
    public void Ad_karsilastirmasi_buyuk_kucuk_harf_ve_turkce_i_duyarsiz(string a, string b)
    {
        Assert.Equal(Role.Normalize(a), Role.Normalize(b));
    }

    [Fact]
    public void Ad_karsilastirmasi_farkli_adlari_ayirir()
    {
        Assert.NotEqual(Role.Normalize("Okuyucu"), Role.Normalize("Okuyucu 2"));
    }

    [Fact]
    public void Sabit_rol_super_admin_ve_yetkisiz_tam_yetki_sabit_degil()
    {
        Assert.True(Role.SuperAdmin(Simdi).IsFixed);
        Assert.True(Role.NoAccess(Simdi).IsFixed);
        Assert.False(Role.FullAccess(Simdi).IsFixed);
        Assert.False(Role.Create(Guid.CreateVersion7(), "Özel", [], Simdi).IsFixed);
    }

    [Fact]
    public void Sabit_rol_yetkisiz_hicbir_yetki_tasimaz()
    {
        var yetkisiz = Role.NoAccess(Simdi);

        Assert.Equal(Role.NoAccessName, yetkisiz.Name);
        Assert.False(yetkisiz.IsSuperAdmin);
        Assert.Empty(yetkisiz.EffectivePermissions());
        Assert.All(Permissions.AllCodes, kod => Assert.False(yetkisiz.Has(kod)));
    }

    [Fact]
    public void Sabit_rol_duzenlenemez()
    {
        Assert.Throws<InvalidOperationException>(() => Role.SuperAdmin(Simdi).Update("Yeni", []));
        Assert.Throws<InvalidOperationException>(() => Role.NoAccess(Simdi).Update("Yeni", [Permissions.LogsView]));
    }

    [Fact]
    public void Duzenleme_adi_kirpar_normalize_eder_yetkileri_degistirir_yonet_goruntuleyi_kapsar()
    {
        var rol = Role.Create(Guid.CreateVersion7(), "Eski", [Permissions.UsersView], Simdi);

        rol.Update("  Log okuyucu ", [Permissions.LogSourcesManage, Permissions.LogSourcesManage]);

        Assert.Equal("Log okuyucu", rol.Name);
        Assert.Equal("LOG OKUYUCU", rol.NormalizedName);
        Assert.Equal([Permissions.LogSourcesManage], rol.Permissions);
        Assert.Equal([Permissions.LogSourcesView, Permissions.LogSourcesManage], rol.EffectivePermissions());
        Assert.False(rol.Has(Permissions.UsersView));
    }
}
