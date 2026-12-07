using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AIHub.Api.Tests.Altyapi;
using AIHub.Application.Abstractions;
using AIHub.Application.Roles;
using AIHub.Application.Users;
using AIHub.Domain.Users;
using AIHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0023 — rol yönetimi ve rol atamanın backend yüzü (AC-1…AC-9). Testler kendi boş veritabanını paylaşır: rol ve
// kullanıcı sayıları başka testlere karışmaz. Her test yalnızca kendi oluşturduğu rollere ve kullanıcılara dayanır.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class RolYonetimiTestleri(ContainerFixture containers) : IAsyncLifetime
{
    private const string Yasak = "Bu işlem için yetkiniz yok.";

    private static readonly SemaphoreSlim OrtakKilit = new(1, 1);
    private static string? _ortakBaglanti;

    private AIHubFactory _factory = null!;
    private string _baglanti = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await OrtakKilit.WaitAsync(Ct);
        try
        {
            _ortakBaglanti ??= await TestVerisi.BosVeritabaniAsync(containers, Ct);
        }
        finally
        {
            OrtakKilit.Release();
        }

        _baglanti = _ortakBaglanti;
        _factory = new AIHubFactory(containers) { ConsumerEnabled = false, PostgresConnectionOverride = _baglanti };
        _ = _factory.Services;
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    private static string YeniAd() => "Rol " + Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task AC1_Super_admin_rol_olusturur_listede_gorunur_yalnizca_yonet_secilen_ekranin_goruntulesi_etkin()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var ad = YeniAd();

        var yanit = await super.PostAsJsonAsync("/api/roles", new { name = "  " + ad + " ", permissions = new[] { Permissions.LogSourcesManage } }, Ct);

        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        var id = (await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var rol = await RolAsync(super, id);
        Assert.Equal(ad, rol.GetProperty("name").GetString());
        Assert.False(rol.GetProperty("isFixed").GetBoolean());
        Assert.Equal(0, rol.GetProperty("userCount").GetInt32());
        Assert.Equal([Permissions.LogSourcesManage], Kodlar(rol, "permissions"));
        Assert.Equal([Permissions.LogSourcesView, Permissions.LogSourcesManage], Kodlar(rol, "effectivePermissions"));

        // Rolü taşıyan kullanıcı Görüntüle isteyen ucu da açar.
        var kullanici = await _factory.KullaniciEkleAsync(id);
        Assert.Equal(HttpStatusCode.OK, (await _factory.PanelIstemcisi(TestToken.Create(kullanici)).GetAsync("/api/log-sources", Ct)).StatusCode);
    }

    [Fact]
    public async Task AC1_Liste_yetki_listesini_ve_sabit_rolleri_sirayla_doner()
    {
        var govde = await (await _factory.SuperAdminIstemcisiAsync()).GetFromJsonAsync<JsonElement>("/api/roles", Ct);

        var roller = govde.GetProperty("roles").EnumerateArray().ToArray();
        Assert.Equal(Role.SuperAdminName, roller[0].GetProperty("name").GetString());
        Assert.True(roller[0].GetProperty("isSuperAdmin").GetBoolean());
        Assert.Equal(Permissions.AllCodes, Kodlar(roller[0], "effectivePermissions"));
        Assert.Equal(Role.NoAccessName, roller[1].GetProperty("name").GetString());
        Assert.True(roller[1].GetProperty("isFixed").GetBoolean());
        Assert.All(roller.Skip(2), r => Assert.False(r.GetProperty("isFixed").GetBoolean()));
        Assert.Equal(Permissions.AllCodes, govde.GetProperty("permissions").EnumerateArray().Select(p => p.GetProperty("code").GetString()));
        Assert.Equal("manage", govde.GetProperty("permissions")[3].GetProperty("kind").GetString());
    }

    /// <summary>Review 1 F-1: özel roller Türkçe alfabeye göre sıralanır (Ç, C ile D arasında; Ö, Z'den önce).</summary>
    [Fact]
    public async Task AC1_Ozel_roller_turkce_alfabeye_gore_siralanir()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var ek = Guid.NewGuid().ToString("N")[..8];
        string[] beklenen = [$"Ceza {ek}", $"Çağrı {ek}", $"Destek {ek}", $"Öğrenci {ek}", $"Zeta {ek}"];
        foreach (var ad in beklenen.Reverse())
        {
            Assert.Equal(HttpStatusCode.Created, (await super.PostAsJsonAsync("/api/roles", new { name = ad, permissions = Array.Empty<string>() }, Ct)).StatusCode);
        }

        var govde = await super.GetFromJsonAsync<JsonElement>("/api/roles", Ct);

        var adlar = govde.GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("name").GetString()!).Where(a => a.EndsWith(ek, StringComparison.Ordinal));
        Assert.Equal(beklenen, adlar);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("51")]
    [InlineData("süper ADMİN")]
    [InlineData("yetkısız")]
    [InlineData("TAM YETKİ")]
    public async Task AC2_Gecersiz_ya_da_kullanilan_ad_400_ve_rol_olusmaz(string ad)
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        if (ad == "51")
        {
            ad = new string('a', 51);
        }

        var once = await RolSayisiAsync();
        var yanit = await super.PostAsJsonAsync("/api/roles", new { name = ad, permissions = Array.Empty<string>() }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.True((await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty("name", out _));
        Assert.Equal(once, await RolSayisiAsync());
    }

    /// <summary>Review 1 F-3: yetki seçiminde null öğe 500 değil, <c>permissions</c> alan hatasıyla 400'dür.</summary>
    [Fact]
    public async Task AC2_Yetki_seciminde_null_oge_400_ve_rol_olusmaz()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var once = await RolSayisiAsync();

        var yanit = await super.PostAsJsonAsync("/api/roles", new { name = YeniAd(), permissions = new string?[] { Permissions.LogsView, null } }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.True((await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty("permissions", out _));
        Assert.Equal(once, await RolSayisiAsync());
    }

    [Fact]
    public async Task AC2_Elli_karakterlik_ad_kabul_ozel_rol_adinin_harf_farkli_yazimi_reddedilir()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var ad = "r" + Guid.NewGuid().ToString("N") + new string('x', 17);
        Assert.Equal(50, ad.Length);

        Assert.Equal(HttpStatusCode.Created, (await super.PostAsJsonAsync("/api/roles", new { name = ad, permissions = Array.Empty<string>() }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await super.PostAsJsonAsync("/api/roles", new { name = ad.ToUpperInvariant(), permissions = Array.Empty<string>() }, Ct)).StatusCode);
    }

    [Fact]
    public async Task AC3_Duzenleme_ad_ve_yetkileri_degistirir_ayni_oturumla_sonraki_istek_yeni_yetkiyle()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var id = await RolOlusturAsync(super, Permissions.UsersView);
        var istemci = _factory.PanelIstemcisi(TestToken.Create(await _factory.KullaniciEkleAsync(id)));
        Assert.Equal(HttpStatusCode.OK, (await istemci.GetAsync("/api/users", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await istemci.GetAsync("/api/panel/dashboard", Ct)).StatusCode);

        var yeniAd = YeniAd();
        var duzenle = await super.PutAsJsonAsync($"/api/roles/{id}", new { name = yeniAd, permissions = new[] { Permissions.DashboardView } }, Ct);

        Assert.Equal(HttpStatusCode.NoContent, duzenle.StatusCode);
        Assert.Equal(yeniAd, (await RolAsync(super, id)).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await istemci.GetAsync("/api/users", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await istemci.GetAsync("/api/panel/dashboard", Ct)).StatusCode);
    }

    [Fact]
    public async Task AC3_Silinmis_rolu_duzenleme_404()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();

        var yanit = await super.PutAsJsonAsync($"/api/roles/{Guid.CreateVersion7()}", new { name = YeniAd(), permissions = Array.Empty<string>() }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        Assert.Equal("Rol bulunamadı.", (await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task AC4_Sabit_roller_duzenlenemez_ve_silinemez_rol_degismez()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var once = await DurumAsync();

        foreach (var sabit in new[] { Role.SuperAdminId, Role.NoAccessId })
        {
            var duzenle = await super.PutAsJsonAsync($"/api/roles/{sabit}", new { name = YeniAd(), permissions = new[] { Permissions.LogsView } }, Ct);
            var sil = await super.DeleteAsync($"/api/roles/{sabit}", Ct);

            Assert.Equal(HttpStatusCode.Conflict, duzenle.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, sil.StatusCode);
            Assert.Equal("Sabit rol değiştirilemez ve silinemez.", (await sil.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("title").GetString());
        }

        Assert.Equal(once, await DurumAsync());
    }

    [Fact]
    public async Task AC4_Tam_yetki_duzenlenebilir_ve_kullanicisi_yokken_silinebilir()
    {
        // Kendi veritabanında: "Tam yetki"yi silmek ortak veritabanındaki test kullanıcısını etkilemesin.
        var baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        try
        {
            await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, PostgresConnectionOverride = baglanti };
            var super = await factory.SuperAdminIstemcisiAsync();

            var duzenle = await super.PutAsJsonAsync($"/api/roles/{Role.FullAccessId}", new { name = "Geniş yetki", permissions = new[] { Permissions.LogsView } }, Ct);
            Assert.Equal(HttpStatusCode.NoContent, duzenle.StatusCode);

            Assert.Equal(HttpStatusCode.NoContent, (await super.DeleteAsync($"/api/roles/{Role.FullAccessId}", Ct)).StatusCode);
            var roller = (await super.GetFromJsonAsync<JsonElement>("/api/roles", Ct)).GetProperty("roles").EnumerateArray();
            Assert.DoesNotContain(roller, r => r.GetProperty("id").GetGuid() == Role.FullAccessId);
        }
        finally
        {
            NpgsqlConnection.ClearPool(new NpgsqlConnection(baglanti));
        }
    }

    [Fact]
    public async Task AC5_Kullanicisi_olmayan_rol_silinir_yalnizca_pasif_kullanicisi_olan_rol_sayiyla_reddedilir()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var bos = await RolOlusturAsync(super);
        var dolu = await RolOlusturAsync(super);
        var pasif = await _factory.KullaniciEkleAsync(dolu);
        Assert.Equal(HttpStatusCode.NoContent, (await super.PostAsync($"/api/users/{pasif.Id}/deactivate", null, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await super.DeleteAsync($"/api/roles/{bos}", Ct)).StatusCode);
        var sil = await super.DeleteAsync($"/api/roles/{dolu}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, sil.StatusCode);
        Assert.Equal("Bu rolde 1 kullanıcı var. Önce kullanıcıları başka bir role alın.",
            (await sil.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("title").GetString());
        Assert.Equal(1, (await RolAsync(super, dolu)).GetProperty("userCount").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await super.DeleteAsync($"/api/roles/{bos}", Ct)).StatusCode);
    }

    [Fact]
    public async Task AC6_Rol_degistirme_sonraki_istekte_etkili_super_admin_rolune_ve_pasif_kullanicida_da()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var okuyucu = await RolOlusturAsync(super, Permissions.LogsView);
        var kullanici = await _factory.KullaniciEkleAsync(Role.NoAccessId);
        var istemci = _factory.PanelIstemcisi(TestToken.Create(kullanici));
        Assert.Equal(HttpStatusCode.Forbidden, (await istemci.GetAsync("/api/panel/services", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync($"/api/users/{kullanici.Id}/role", new { roleId = okuyucu }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await istemci.GetAsync("/api/panel/services", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync($"/api/users/{kullanici.Id}/role", new { roleId = Role.SuperAdminId }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await istemci.GetAsync("/api/roles", Ct)).StatusCode);

        var pasif = await _factory.KullaniciEkleAsync(Role.NoAccessId);
        await super.PostAsync($"/api/users/{pasif.Id}/deactivate", null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync($"/api/users/{pasif.Id}/role", new { roleId = okuyucu }, Ct)).StatusCode);
        Assert.Equal(okuyucu, (await KullaniciAsync(pasif.Id)).RoleId);
    }

    [Fact]
    public async Task AC6_Rol_secilmezse_ya_da_rol_yoksa_400_kullanici_yoksa_404()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var kullanici = await _factory.KullaniciEkleAsync(Role.NoAccessId);

        var secilmedi = await super.PutAsJsonAsync($"/api/users/{kullanici.Id}/role", new { roleId = (Guid?)null }, Ct);
        var yok = await super.PutAsJsonAsync($"/api/users/{kullanici.Id}/role", new { roleId = Guid.CreateVersion7() }, Ct);
        var kullaniciYok = await super.PutAsJsonAsync($"/api/users/{Guid.CreateVersion7()}/role", new { roleId = Role.FullAccessId }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, secilmedi.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, yok.StatusCode);
        Assert.True((await yok.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty("roleId", out _));
        Assert.Equal(HttpStatusCode.NotFound, kullaniciYok.StatusCode);
        Assert.Equal(Role.NoAccessId, (await KullaniciAsync(kullanici.Id)).RoleId);
    }

    [Fact]
    public async Task AC7_Super_admin_kendi_rolunu_degistiremez_baska_aktif_super_admin_varken_digerini_baska_role_alir()
    {
        var ilk = await _factory.IlkYoneticiAsync();
        var super = await _factory.SuperAdminIstemcisiAsync();

        var kendi = await super.PutAsJsonAsync($"/api/users/{ilk.Id}/role", new { roleId = Role.FullAccessId }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, kendi.StatusCode);
        Assert.Equal("Kendi rolünüzü değiştiremezsiniz.", (await kendi.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("title").GetString());
        Assert.Equal(Role.SuperAdminId, (await KullaniciAsync(ilk.Id)).RoleId);

        var ikinci = await _factory.KullaniciEkleAsync(Role.SuperAdminId);
        Assert.Equal(HttpStatusCode.NoContent, (await super.PutAsJsonAsync($"/api/users/{ikinci.Id}/role", new { roleId = Role.FullAccessId }, Ct)).StatusCode);
        Assert.Equal(Role.FullAccessId, (await KullaniciAsync(ikinci.Id)).RoleId);
    }

    /// <summary>
    /// "Son aktif Süper Admin" durumu API üzerinden sırayla kurulamaz: aktör her zaman aktif bir Süper Admin'dir ve kendi rolünü
    /// değiştiremez (0022 D-6 ile aynı). Kural iki Süper Admin'in birbirini aynı anda başka role aldığı yarışta devreye girer;
    /// yarış handler üzerinden kurulur (plan 0023, D-4).
    /// </summary>
    [Fact]
    public async Task AC7_Iki_super_admin_ayni_anda_birbirini_baska_role_alirsa_son_super_admin_korunur()
    {
        var baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        try
        {
            await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, PostgresConnectionOverride = baglanti };
            var a = await factory.IlkYoneticiAsync();
            var b = await factory.KullaniciEkleAsync(Role.SuperAdminId);

            async Task<AIHub.Domain.Common.Result<bool>> BaskaRoleAlAsync(Guid hedef, Guid yapan)
            {
                await using var scope = factory.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<ChangeUserRoleHandler>()
                    .HandleAsync(new ChangeUserRoleCommand(hedef, Role.FullAccessId, yapan, ActorIsSuperAdmin: true), Ct);
            }

            var sonuclar = await Task.WhenAll(BaskaRoleAlAsync(a.Id, b.Id), BaskaRoleAlAsync(b.Id, a.Id));

            Assert.Single(sonuclar, s => s.IsSuccess);
            Assert.Equal(UserErrors.CannotRemoveLastSuperAdmin, Assert.Single(Assert.Single(sonuclar, s => !s.IsSuccess).Errors));
            await using var kontrol = factory.Services.CreateAsyncScope();
            Assert.Equal(1, await kontrol.ServiceProvider.GetRequiredService<IUserRepository>().CountActiveSuperAdminsAsync(Ct));
        }
        finally
        {
            NpgsqlConnection.ClearPool(new NpgsqlConnection(baglanti));
        }
    }

    /// <summary>
    /// Review 1 F-2: rol silme ile o rolle kullanıcı ekleme aynı anda gelirse ikisi aynı kilitte sıraya girer: ya rol silinir
    /// ve ekleme "Seçilen rol bulunamadı." alır ya da kullanıcı eklenir ve silme kullanıcı sayısıyla reddedilir. Yabancı
    /// anahtar ihlali (500) oluşmaz. Gerçek eşzamanlılıkla birkaç kez kurulur; hangi sıranın geleceği zamanlamaya bağlıdır.
    /// Düzeltmeyi belirlenimci olarak kanıtlayan test bir sonrakidir (review 2 R2-1).
    /// </summary>
    [Fact]
    public async Task AC5_Rol_silme_ile_o_rolle_kullanici_ekleme_ayni_anda_gelirse_ikisi_sirayla_sonuclanir()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var ekleyen = await _factory.IlkYoneticiAsync();
        for (var i = 0; i < 5; i++)
        {
            var rol = await RolOlusturAsync(super);

            async Task<AIHub.Domain.Common.Result<Guid>> EkleAsync()
            {
                await using var scope = _factory.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<CreateUserHandler>().HandleAsync(
                    new CreateUserCommand($"yaris-{Guid.NewGuid():N}"[..30], "Yarış", KullaniciSifresi, ekleyen.Id, rol, ActorIsSuperAdmin: true), Ct);
            }

            async Task<AIHub.Domain.Common.Result<bool>> SilAsync()
            {
                await using var scope = _factory.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<DeleteRoleHandler>().HandleAsync(rol, Ct);
            }

            var eklemeGorevi = EkleAsync();
            var silmeGorevi = SilAsync();
            await Task.WhenAll(eklemeGorevi, silmeGorevi);
            var ekleme = await eklemeGorevi;
            var silme = await silmeGorevi;

            Assert.True(ekleme.IsSuccess != silme.IsSuccess, $"deneme {i}: tam olarak biri başarılı olmalı");
            if (silme.IsSuccess)
            {
                Assert.Equal(UserErrors.RoleNotFound, Assert.Single(ekleme.Errors));
            }
            else
            {
                Assert.Equal(RoleErrors.InUse(1).Message, Assert.Single(silme.Errors).Message);
                Assert.Equal(rol, (await KullaniciAsync(ekleme.Value)).RoleId);
            }
        }
    }

    /// <summary>
    /// Review 2 R2-1: yarışın en kötü sırası belirlenimci olarak kurulur. Ekleme rolü ilk kez okuduğu anda (kilitten önceki
    /// alan doğrulaması) rol başka bir istekle silinir. Rol denetimi ve ekleme silmeyle aynı kilitte olduğu için ekleme
    /// "Seçilen rol bulunamadı." alır; kilitsiz eklemede bu sıra yabancı anahtar ihlaliyle (500) biterdi.
    /// </summary>
    [Fact]
    public async Task AC5_Ekleme_rolu_okuduktan_sonra_rol_silinirse_ekleme_rol_bulunamadi_alir()
    {
        var baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        var arada = new AradaSilme();
        try
        {
            await using var factory = new AIHubFactory(containers)
            {
                ConsumerEnabled = false,
                PostgresConnectionOverride = baglanti,
                TestServices = services => AradaSilenRolDeposu.Kaydet(services, arada),
            };
            arada.Kok = factory.Services;
            var ekleyen = await factory.IlkYoneticiAsync();
            Guid rol;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                rol = (await scope.ServiceProvider.GetRequiredService<SaveRoleHandler>().HandleAsync(new SaveRoleCommand(null, YeniAd(), []), Ct)).Value;
            }

            arada.Hedef = rol;
            var ad = $"arada-{Guid.NewGuid():N}"[..30];
            AIHub.Domain.Common.Result<Guid> sonuc;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                sonuc = await scope.ServiceProvider.GetRequiredService<CreateUserHandler>().HandleAsync(
                    new CreateUserCommand(ad, "Arada", KullaniciSifresi, ekleyen.Id, rol, ActorIsSuperAdmin: true), Ct);
            }

            Assert.True(arada.Silindi, "rol, ekleme rolü okuduktan sonra silinmiş olmalı");
            Assert.Equal(UserErrors.RoleNotFound, Assert.Single(sonuc.Errors));
            await using var kontrol = factory.Services.CreateAsyncScope();
            var db = kontrol.ServiceProvider.GetRequiredService<AIHubDbContext>();
            Assert.False(await db.Users.AnyAsync(u => u.UserName == ad, Ct));
            Assert.False(await db.Roles.AnyAsync(r => r.Id == rol, Ct));
        }
        finally
        {
            NpgsqlConnection.ClearPool(new NpgsqlConnection(baglanti));
        }
    }

    [Fact]
    public async Task AC8_Super_admin_rol_secmezse_400_sectigi_rolle_kullanici_eklenir()
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var rol = await RolOlusturAsync(super, Permissions.LogsView);
        var once = await KullaniciSayisiAsync();

        var secmedi = await super.PostAsJsonAsync("/api/users", Kullanici(rolId: null), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, secmedi.StatusCode);
        Assert.True((await secmedi.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").TryGetProperty("roleId", out _));
        Assert.Equal(once, await KullaniciSayisiAsync());

        var secti = await super.PostAsJsonAsync("/api/users", Kullanici(rol), Ct);
        Assert.Equal(HttpStatusCode.Created, secti.StatusCode);
        var id = (await secti.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        Assert.Equal(rol, (await KullaniciAsync(id)).RoleId);
    }

    [Fact]
    public async Task AC8_Super_admin_olmayanin_ekledigi_yetkisiz_rol_gonderirse_403_ve_kullanici_olusmaz()
    {
        var yonetici = _factory.PanelIstemcisi(TestToken.Create(await _factory.RolluKullaniciAsync(Permissions.UsersManage)));
        var once = await KullaniciSayisiAsync();

        var gonderdi = await yonetici.PostAsJsonAsync("/api/users", Kullanici(Role.SuperAdminId), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, gonderdi.StatusCode);
        Assert.Equal(Yasak, (await gonderdi.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("title").GetString());
        Assert.Equal(once, await KullaniciSayisiAsync());

        var eklendi = await yonetici.PostAsJsonAsync("/api/users", Kullanici(rolId: null), Ct);
        Assert.Equal(HttpStatusCode.Created, eklendi.StatusCode);
        var id = (await eklendi.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        Assert.Equal(Role.NoAccessId, (await KullaniciAsync(id)).RoleId);

        // "Yetkisiz" kullanıcı yalnızca kendi bilgisini okur ve kendi şifresini değiştirir; öteki her panel isteği 403.
        var yetkisiz = _factory.PanelIstemcisi(TestToken.Create(await KullaniciAsync(id)));
        Assert.Equal(HttpStatusCode.OK, (await yetkisiz.GetAsync("/api/me", Ct)).StatusCode);
        foreach (var yol in new[] { "/api/users", "/api/panel/dashboard", "/api/panel/logs", "/api/monitored-apps", "/api/log-sources", "/api/roles" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await yetkisiz.GetAsync(yol, Ct)).StatusCode);
        }

        var sifre = await yetkisiz.PostAsJsonAsync("/api/me/password", new { currentPassword = KullaniciSifresi, newPassword = "yetkisiz-yeni-sifre-1" }, Ct);
        Assert.Equal(HttpStatusCode.OK, sifre.StatusCode);
    }

    public static TheoryData<string> YalnizcaSuperAdminUclari() =>
        new(["rol-liste", "rol-ekle", "rol-duzenle", "rol-sil", "kullanici-rol"]);

    /// <summary>AC-9: bütün yetkilere sahip "Tam yetki" bile Süper Admin uçlarında sabit 403 alır, veritabanı değişmez.</summary>
    [Theory]
    [MemberData(nameof(YalnizcaSuperAdminUclari))]
    public async Task AC9_Super_admin_olmayan_tam_yetki_dahil_yalnizca_super_admin_uclarinda_403_ve_degisiklik_yok(string uc)
    {
        var super = await _factory.SuperAdminIstemcisiAsync();
        var rol = await RolOlusturAsync(super);
        var hedef = await _factory.KullaniciEkleAsync(Role.NoAccessId);
        HttpRequestMessage Istek() => uc switch
        {
            "rol-liste" => new HttpRequestMessage(HttpMethod.Get, "/api/roles"),
            "rol-ekle" => new HttpRequestMessage(HttpMethod.Post, "/api/roles") { Content = JsonContent.Create(new { name = YeniAd(), permissions = Array.Empty<string>() }) },
            "rol-duzenle" => new HttpRequestMessage(HttpMethod.Put, $"/api/roles/{rol}") { Content = JsonContent.Create(new { name = YeniAd(), permissions = new[] { Permissions.LogsView } }) },
            "rol-sil" => new HttpRequestMessage(HttpMethod.Delete, $"/api/roles/{rol}"),
            _ => new HttpRequestMessage(HttpMethod.Put, $"/api/users/{hedef.Id}/role") { Content = JsonContent.Create(new { roleId = Role.SuperAdminId }) },
        };
        // Test kullanıcısı ("Tam yetki") ilk çağrıda oluşur: özetten önce hazırlanır.
        var tamYetkili = _factory.PanelIstemcisi(TestToken.Create(_factory.PanelKullanicisi()));
        var once = await DurumAsync();

        var yanit = await tamYetkili.SendAsync(Istek(), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
        Assert.Equal(Yasak, JsonDocument.Parse(await yanit.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("title").GetString());
        Assert.Equal(once, await DurumAsync());

        // Aynı istek Süper Admin ile geçer: uç gerçekten çalışıyor, 403 yalnızca yetkiden.
        var superYanit = await super.SendAsync(Istek(), Ct);
        Assert.True(superYanit.IsSuccessStatusCode, $"{uc}: {(int)superYanit.StatusCode} {await superYanit.Content.ReadAsStringAsync(Ct)}");
    }

    private const string KullaniciSifresi = "rol-test-sifresi-1";

    private static object Kullanici(Guid? rolId)
    {
        var ad = "k-" + Guid.NewGuid().ToString("N")[..10];
        return new { userName = ad, displayName = ad, password = KullaniciSifresi, roleId = rolId };
    }

    private async Task<Guid> RolOlusturAsync(HttpClient super, params string[] yetkiler)
    {
        var yanit = await super.PostAsJsonAsync("/api/roles", new { name = YeniAd(), permissions = yetkiler }, Ct);
        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        return (await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> RolAsync(HttpClient super, Guid id) =>
        (await super.GetFromJsonAsync<JsonElement>("/api/roles", Ct)).GetProperty("roles").EnumerateArray()
            .Single(r => r.GetProperty("id").GetGuid() == id);

    private static string[] Kodlar(JsonElement rol, string alan) =>
        rol.GetProperty(alan).EnumerateArray().Select(e => e.GetString()!).ToArray();

    private async Task<User> KullaniciAsync(Guid id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AIHubDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id, Ct);
    }

    private async Task<int> KullaniciSayisiAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AIHubDbContext>().Users.CountAsync(Ct);
    }

    private async Task<int> RolSayisiAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AIHubDbContext>().Roles.CountAsync(Ct);
    }

    /// <summary>Rol ve kullanıcı tablolarının içerik özeti: 403 ve 409 sonrası aynı kalmalı.</summary>
    private async Task<string> DurumAsync()
    {
        await using var ds = NpgsqlDataSource.Create(_baglanti);
        await using var cmd = ds.CreateCommand(
            """
            SELECT concat_ws('|',
                (SELECT md5(coalesce(string_agg(t::text, ',' ORDER BY t.id), '')) FROM users t),
                (SELECT md5(coalesce(string_agg(t::text, ',' ORDER BY t.id), '')) FROM roles t))
            """);
        return (string)(await cmd.ExecuteScalarAsync(Ct))!;
    }
}

/// <summary>Review 2 R2-1: <see cref="AradaSilenRolDeposu"/>'nun hedefi ve sonucu.</summary>
internal sealed class AradaSilme
{
    public IServiceProvider? Kok { get; set; }

    /// <summary>Okunduğu ilk anda silinecek rol; null iken depo yalnızca aktarır.</summary>
    public Guid? Hedef { get; set; }

    public bool Silindi { get; private set; }

    /// <summary>Bir kez tetiklenir: silmenin kendi okuması yeniden tetiklemez.</summary>
    public bool Tetikle(Guid id)
    {
        if (Silindi || Hedef != id)
        {
            return false;
        }

        Silindi = true;
        return true;
    }
}

/// <summary>
/// Gerçek rol deposunu sarar. Hedef rol ilk kez okunduğunda, okumayı döndürmeden önce rolü ayrı bir scope'ta
/// <see cref="DeleteRoleHandler"/> ile siler: yarışın "okuduktan sonra silindi" sırası belirlenimci olarak kurulur.
/// </summary>
internal sealed class AradaSilenRolDeposu(IRoleRepository ic, AradaSilme arada) : IRoleRepository
{
    public static void Kaydet(IServiceCollection services, AradaSilme arada)
    {
        var asil = services.Single(d => d.ServiceType == typeof(IRoleRepository));
        services.Remove(asil);
        services.AddScoped<IRoleRepository>(sp =>
            new AradaSilenRolDeposu((IRoleRepository)ActivatorUtilities.CreateInstance(sp, asil.ImplementationType!), arada));
    }

    public async Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var rol = await ic.FindByIdAsync(id, cancellationToken);
        if (rol is not null && arada.Tetikle(id))
        {
            await using var scope = arada.Kok!.CreateAsyncScope();
            var silme = await scope.ServiceProvider.GetRequiredService<DeleteRoleHandler>().HandleAsync(id, cancellationToken);
            Assert.True(silme.IsSuccess, "arada silme başarılı olmalı");
        }

        return rol;
    }

    public Task<IReadOnlyList<(Role Role, int UserCount)>> ListWithUserCountsAsync(CancellationToken cancellationToken) =>
        ic.ListWithUserCountsAsync(cancellationToken);

    public Task<Role?> FindByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken) =>
        ic.FindByNormalizedNameAsync(normalizedName, cancellationToken);

    public Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken) => ic.CountUsersAsync(roleId, cancellationToken);

    public void Add(Role role) => ic.Add(role);

    public void Remove(Role role) => ic.Remove(role);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => ic.SaveChangesAsync(cancellationToken);
}
