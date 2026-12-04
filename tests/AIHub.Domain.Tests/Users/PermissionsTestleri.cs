using AIHub.Domain.Users;

namespace AIHub.Domain.Tests.Users;

// Spec 0022, R-1…R-3: sabit yetki listesi, Yönet ⊇ Görüntüle, Süper Admin her şeye sahip.
public sealed class PermissionsTestleri
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static HashSet<string> Kume(params string[] kodlar) => kodlar.ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Liste_spec_tablosundaki_sekiz_yetkiyi_tekil_kodlarla_tasir()
    {
        Assert.Equal(
            ["dashboard.view", "logs.view", "monitored-apps.view", "monitored-apps.manage", "log-sources.view",
             "log-sources.manage", "users.view", "users.manage"],
            Permissions.AllCodes);
        Assert.Equal(Permissions.AllCodes.Count, Permissions.AllCodes.Distinct().Count());
        Assert.DoesNotContain(Permissions.All, p => p.Screen is "Dashboard" or "Loglar" && p.Kind == PermissionKind.Manage);
    }

    [Theory]
    [InlineData("log-sources.manage", "log-sources.view", true)]
    [InlineData("log-sources.manage", "log-sources.manage", true)]
    [InlineData("log-sources.view", "log-sources.manage", false)]
    [InlineData("log-sources.manage", "users.view", false)]
    [InlineData("users.manage", "monitored-apps.view", false)]
    public void Yonet_ayni_ekranin_goruntulesini_kapsar_baska_ekrani_kapsamaz(string elde, string istenen, bool beklenen)
    {
        Assert.Equal(beklenen, Permissions.Grants(Kume(elde), istenen));
    }

    [Fact]
    public void Bilinmeyen_kod_hicbir_seyi_karsilamaz_ve_istenemez()
    {
        Assert.False(Permissions.Grants(Kume("eski.yetki"), "logs.view"));
        Assert.False(Permissions.Grants(Kume(Permissions.AllCodes.ToArray()), "eski.yetki"));
    }

    [Fact]
    public void Rolun_etkin_yetkileri_yonetin_kapsadigi_goruntuleyi_icerir_bilinmeyeni_icermez()
    {
        var rol = Role.Create(Guid.CreateVersion7(), "Operatör", ["log-sources.manage", "dashboard.view", "eski.yetki"], Simdi);

        Assert.Equal(["dashboard.view", "log-sources.view", "log-sources.manage"], rol.EffectivePermissions());
        Assert.True(rol.Has("log-sources.view"));
        Assert.False(rol.Has("users.view"));
        Assert.False(rol.IsSuperAdmin);
    }

    [Fact]
    public void Yetkisiz_rol_hicbir_yetkiye_sahip_degildir()
    {
        var rol = Role.Create(Guid.CreateVersion7(), "Misafir", [], Simdi);

        Assert.Empty(rol.EffectivePermissions());
        Assert.All(Permissions.AllCodes, kod => Assert.False(rol.Has(kod)));
    }

    [Fact]
    public void Rol_adi_buyuk_kucuk_harf_duyarsiz_normalize_edilir()
    {
        Assert.Equal(Role.Normalize("  operatör "), Role.Create(Guid.CreateVersion7(), "OPERATÖR", [], Simdi).NormalizedName);
    }
}
