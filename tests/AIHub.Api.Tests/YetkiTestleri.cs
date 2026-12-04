using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AIHub.Api.Tests.Altyapi;
using AIHub.Application.Users;
using AIHub.Domain.Users;
using AIHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0022 — backend koruması: her panel endpoint'i bağlı olduğu yetkiyle açılır, onsuz 403 (AC-3, AC-4, AC-5);
// değişiklik hemen etkili (AC-7); kendi bilgisi (AC-8); Süper Admin koruması (AC-9); ilk yönetici ve yeni kullanıcının
// rolü (AC-2). Kendi boş veritabanında çalışır: kullanıcı ve rol sayıları başka testlere karışmaz.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class YetkiTestleri(ContainerFixture containers) : IAsyncLifetime
{
    private AIHubFactory _factory = null!;
    private string _baglanti = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Sınıfın testleri tek bir boş veritabanını paylaşır: xUnit her test için yeni örnek oluşturur ve her yeni
    /// veritabanı Npgsql'de ayrı bir bağlantı havuzu açar; test başına veritabanı PostgreSQL'in bağlantı sınırını
    /// doldururdu (53300). Testler yalnızca kendi oluşturduğu rol ve kullanıcılara dayanır.
    /// </summary>
    private static readonly SemaphoreSlim OrtakKilit = new(1, 1);
    private static string? _ortakBaglanti;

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

    /// <summary>Her endpoint, gereken yetki ve örnek istek. Kaynak kimlikleri her denemede yeniden oluşturulur.</summary>
    private sealed record Uc(HttpMethod Metot, string Yol, string Yetki, Func<string, object?>? Govde = null);

    private static readonly Dictionary<string, Uc> Uclar = new()
    {
        ["loglar"] = new(HttpMethod.Get, "/api/panel/logs", Permissions.LogsView),
        ["log-ayrinti"] = new(HttpMethod.Get, "/api/panel/logs/{log}", Permissions.LogsView),
        ["servisler"] = new(HttpMethod.Get, "/api/panel/services", Permissions.LogsView),
        ["dashboard"] = new(HttpMethod.Get, "/api/panel/dashboard", Permissions.DashboardView),
        ["izlenen-liste"] = new(HttpMethod.Get, "/api/monitored-apps", Permissions.MonitoredAppsView),
        ["izlenen-ekle"] = new(HttpMethod.Post, "/api/monitored-apps", Permissions.MonitoredAppsManage,
            ad => new { serviceName = ad, healthUrl = "http://127.0.0.1:9/health" }),
        ["izlenen-guncelle"] = new(HttpMethod.Put, "/api/monitored-apps/{izlenen}", Permissions.MonitoredAppsManage,
            _ => new { healthUrl = "http://127.0.0.1:10/health" }),
        ["izlenen-sil"] = new(HttpMethod.Delete, "/api/monitored-apps/{izlenen}", Permissions.MonitoredAppsManage),
        ["kaynak-liste"] = new(HttpMethod.Get, "/api/log-sources", Permissions.LogSourcesView),
        ["kaynak-ekle"] = new(HttpMethod.Post, "/api/log-sources", Permissions.LogSourcesManage, ad => new { serviceName = ad }),
        ["kaynak-anahtar-yenile"] = new(HttpMethod.Post, "/api/log-sources/{kaynak}/key", Permissions.LogSourcesManage),
        ["kaynak-anahtar-iptal"] = new(HttpMethod.Delete, "/api/log-sources/{kaynak}/key", Permissions.LogSourcesManage),
        ["kullanici-liste"] = new(HttpMethod.Get, "/api/users", Permissions.UsersView),
        ["kullanici-ekle"] = new(HttpMethod.Post, "/api/users", Permissions.UsersManage,
            ad => new { userName = ad, displayName = ad, password = "yeni-kullanici-sifresi" }),
        ["kullanici-pasif"] = new(HttpMethod.Post, "/api/users/{kullanici}/deactivate", Permissions.UsersManage),
        ["kullanici-aktif"] = new(HttpMethod.Post, "/api/users/{kullanici}/activate", Permissions.UsersManage),
    };

    public static TheoryData<string> UcAdlari() => new(Uclar.Keys);

    [Theory]
    [MemberData(nameof(UcAdlari))]
    public async Task AC3_AC4_Her_endpoint_yetkiyle_acilir_yetkisiz_403_ve_degisiklik_yok(string ad)
    {
        var uc = Uclar[ad];
        var yetki = Permissions.All.Single(p => p.Code == uc.Yetki);
        var ayniEkran = Permissions.All.Where(p => p.Screen == yetki.Screen).ToArray();

        // Yetkisiz (AC-3, AC-5): 403, sabit başlık, yetki adı yanıtta yok, veritabanı değişmez.
        await YasakliAsync(uc, await _factory.RolluKullaniciAsync());
        // Yönet isteyen uçta yalnızca aynı ekranın Görüntüle yetkisi yetmez (AC-4).
        if (yetki.Kind == PermissionKind.Manage)
        {
            await YasakliAsync(uc, await _factory.RolluKullaniciAsync(ayniEkran.Single(p => p.Kind == PermissionKind.View).Code));
        }

        // Görüntüle isteyen uçta aynı ekranın Yönet yetkisi yeter (AC-4); ekranın Yönet'i yoksa atlanır.
        if (yetki.Kind == PermissionKind.View && ayniEkran.SingleOrDefault(p => p.Kind == PermissionKind.Manage) is { } yonet)
        {
            await IzinliAsync(uc, await _factory.RolluKullaniciAsync(yonet.Code));
        }

        // Tam olarak gereken yetkiyle istek geçer (AC-3).
        await IzinliAsync(uc, await _factory.RolluKullaniciAsync(uc.Yetki));
    }

    [Fact]
    public async Task AC5_Yetkisiz_rol_yalnizca_kendi_bilgisi_ve_sifresi_girissiz_401_log_kabulu_ve_saglik_degismez()
    {
        var yetkisiz = await _factory.RolluKullaniciAsync();
        var istemci = _factory.PanelIstemcisi(TestToken.Create(yetkisiz));

        Assert.Equal(HttpStatusCode.OK, (await istemci.GetAsync("/api/me", Ct)).StatusCode);
        var sifre = await istemci.PostAsJsonAsync("/api/me/password",
            new { currentPassword = RolYardimcilari.Sifre, newPassword = "yeni-rollu-sifre-123" }, Ct);
        Assert.Equal(HttpStatusCode.OK, sifre.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/users", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateClient().GetAsync("/health", Ct)).StatusCode);
        var servis = TestVerisi.YeniServisAdi();
        var anahtarli = _factory.CreateClient();
        anahtarli.DefaultRequestHeaders.Add("X-Api-Key", await AnahtarEkleAsync(servis));
        Assert.Equal(HttpStatusCode.Accepted, (await anahtarli.GonderAsync(new { level = "Info", message = "yetki-disi" })).StatusCode);
    }

    [Fact]
    public async Task AC7_Yetki_ve_rol_degisikligi_ayni_oturumda_sonraki_istekte_etkili()
    {
        var rol = await _factory.RolEkleAsync(Permissions.UsersView);
        var kullanici = await _factory.KullaniciEkleAsync(rol.Id);
        var istemci = _factory.PanelIstemcisi(TestToken.Create(kullanici));
        Assert.Equal(HttpStatusCode.OK, (await istemci.GetAsync("/api/users", Ct)).StatusCode);

        await _factory.RolYetkileriniAyarlaAsync(rol.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await istemci.GetAsync("/api/users", Ct)).StatusCode);

        await _factory.RolYetkileriniAyarlaAsync(rol.Id, Permissions.UsersView);
        Assert.Equal(HttpStatusCode.OK, (await istemci.GetAsync("/api/users", Ct)).StatusCode);

        // Kullanıcının rolü değişince de: yetkisiz bir role alınır, aynı token 403 alır.
        var bos = await _factory.RolEkleAsync();
        await _factory.KullaniciRolunuAyarlaAsync(kullanici.Id, bos.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await istemci.GetAsync("/api/users", Ct)).StatusCode);
    }

    [Fact]
    public async Task AC8_Kendi_bilgisi_rol_adi_super_admin_bayragi_ve_etkin_yetki_kodlari()
    {
        var super = await MeAsync(await _factory.IlkYoneticiAsync());
        Assert.Equal(Role.SuperAdminName, super.GetProperty("role").GetProperty("name").GetString());
        Assert.True(super.GetProperty("role").GetProperty("isSuperAdmin").GetBoolean());
        Assert.Equal(Permissions.AllCodes, Kodlar(super));

        var tam = await MeAsync(_factory.PanelKullanicisi());
        Assert.Equal(Role.FullAccessName, tam.GetProperty("role").GetProperty("name").GetString());
        Assert.False(tam.GetProperty("role").GetProperty("isSuperAdmin").GetBoolean());
        Assert.Equal(Permissions.AllCodes, Kodlar(tam));

        var ozel = await MeAsync(await _factory.RolluKullaniciAsync(Permissions.LogSourcesManage, Permissions.DashboardView));
        Assert.Equal(["dashboard.view", "log-sources.view", "log-sources.manage"], Kodlar(ozel));
    }

    [Fact]
    public async Task AC9_Super_admin_olmayan_super_admini_degistiremez_super_admin_digerini_pasiflestirebilir()
    {
        var ilkYonetici = await _factory.IlkYoneticiAsync();
        var tamYetkili = _factory.PanelIstemcisi(TestToken.Create(_factory.PanelKullanicisi()));

        var yanit = await tamYetkili.PostAsync($"/api/users/{ilkYonetici.Id}/deactivate", null, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
        Assert.Equal("Bu işlem için yetkiniz yok.", (await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("title").GetString());
        Assert.True((await _factory.IlkYoneticiAsync()).IsActive);

        // Başka bir aktif Süper Admin varken Süper Admin onu pasifleştirebilir.
        var ikinciSuper = await _factory.KullaniciEkleAsync(Role.SuperAdminId);
        var superIstemci = _factory.PanelIstemcisi(TestToken.Create(ilkYonetici));
        Assert.Equal(HttpStatusCode.NoContent, (await superIstemci.PostAsync($"/api/users/{ikinciSuper.Id}/deactivate", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tamYetkili.PostAsync($"/api/users/{ikinciSuper.Id}/activate", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task AC9_Iki_super_admin_ayni_anda_birbirini_pasiflestirirse_son_super_admin_korunur()
    {
        // Kendi veritabanında: yarış ilk yöneticiyi pasifleştirebilir, ortak veritabanını kullanan testleri bozmasın.
        var baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        try
        {
            await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, PostgresConnectionOverride = baglanti };
            var a = await factory.IlkYoneticiAsync();
            var b = await factory.KullaniciEkleAsync(Role.SuperAdminId);
            _ = factory.PanelKullanicisi(); // Son aktif kullanıcı kuralı devreye girmesin: üçüncü bir aktif kullanıcı.

            async Task<AIHub.Domain.Common.Result<bool>> PasiflestirAsync(Guid hedef, Guid yapan)
            {
                await using var scope = factory.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<SetUserActiveHandler>()
                    .HandleAsync(new SetUserActiveCommand(hedef, false, yapan, ActorIsSuperAdmin: true), Ct);
            }

            var sonuclar = await Task.WhenAll(PasiflestirAsync(a.Id, b.Id), PasiflestirAsync(b.Id, a.Id));

            Assert.Single(sonuclar, s => s.IsSuccess);
            Assert.Equal(UserErrors.CannotDeactivateLastSuperAdmin, Assert.Single(Assert.Single(sonuclar, s => !s.IsSuccess).Errors));
            await using var kontrol = factory.Services.CreateAsyncScope();
            Assert.Equal(1, await kontrol.ServiceProvider.GetRequiredService<AIHub.Application.Abstractions.IUserRepository>().CountActiveSuperAdminsAsync(Ct));
        }
        finally
        {
            // Tek kullanımlık veritabanının boştaki bağlantıları açık kalmasın.
            NpgsqlConnection.ClearPool(new NpgsqlConnection(baglanti));
        }
    }

    // Spec 0023, R-6 bu iddiayı değiştirdi (AC-14): Süper Admin olmayanın (burada "Tam yetki") panelden eklediği kullanıcı
    // artık "Tam yetki" değil "Yetkisiz" rolünü alır. Süper Admin'in seçtiği rol RolYonetimiTestleri.AC8_*'de sınanır.
    [Fact]
    public async Task AC2_Ilk_yonetici_super_admin_super_admin_olmayanin_panelden_ekledigi_kullanici_yetkisiz()
    {
        Assert.Equal(Role.SuperAdminId, (await _factory.IlkYoneticiAsync()).RoleId);

        var ad = "yeni-" + Guid.NewGuid().ToString("N")[..8];
        var yanit = await _factory.PanelIstemcisi().PostAsJsonAsync("/api/users", new { userName = ad, displayName = ad, password = "yeni-kullanici-sifresi" }, Ct);

        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        var id = (await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        await using var scope = _factory.Services.CreateAsyncScope();
        Assert.Equal(Role.NoAccessId, (await scope.ServiceProvider.GetRequiredService<AIHubDbContext>().Users.SingleAsync(u => u.Id == id, Ct)).RoleId);
    }

    private async Task YasakliAsync(Uc uc, User kullanici)
    {
        var istek = await HazirlaAsync(uc);
        var once = await DurumAsync();
        var yanit = await GonderAsync(istek, kullanici);

        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
        var govde = await yanit.Content.ReadAsStringAsync(Ct);
        Assert.Equal("Bu işlem için yetkiniz yok.", JsonDocument.Parse(govde).RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain(uc.Yetki, govde);
        Assert.DoesNotContain("Exception", govde);
        Assert.Equal(once, await DurumAsync());
    }

    private async Task IzinliAsync(Uc uc, User kullanici)
    {
        var yanit = await GonderAsync(await HazirlaAsync(uc), kullanici);
        // Yalnızca rastgele kimlikle istenen log ayrıntısı 404 döner; öteki uçlar gerçek kaynakla başarılı olmalı (review 1, N-1).
        var beklenenYok = uc.Yol.Contains("{log}", StringComparison.Ordinal);
        Assert.True(beklenenYok ? yanit.StatusCode == HttpStatusCode.NotFound : yanit.IsSuccessStatusCode,
            $"{uc.Metot} {uc.Yol} yetkiyle {(int)yanit.StatusCode} döndü: {await yanit.Content.ReadAsStringAsync(Ct)}");
    }

    /// <summary>Kaynakları (izlenen uygulama, log kaynağı, hedef kullanıcı) Süper Admin ile taze oluşturur ve isteği hazırlar.</summary>
    private async Task<HttpRequestMessage> HazirlaAsync(Uc uc)
    {
        var super = _factory.PanelIstemcisi(TestToken.Create(await _factory.IlkYoneticiAsync()));
        var yol = uc.Yol;
        if (yol.Contains("{izlenen}"))
        {
            var eklendi = await super.PostAsJsonAsync("/api/monitored-apps", new { serviceName = TestVerisi.YeniServisAdi(), healthUrl = "http://127.0.0.1:9/health" }, Ct);
            yol = yol.Replace("{izlenen}", (await eklendi.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetString());
        }

        if (yol.Contains("{kaynak}"))
        {
            var eklendi = await super.PostAsJsonAsync("/api/log-sources", new { serviceName = TestVerisi.YeniServisAdi() }, Ct);
            yol = yol.Replace("{kaynak}", eklendi.Headers.Location!.ToString().Split('/')[^1]);
        }

        if (yol.Contains("{kullanici}"))
        {
            var hedef = await _factory.KullaniciEkleAsync(Role.FullAccessId);
            if (yol.EndsWith("/activate", StringComparison.Ordinal))
            {
                await super.PostAsync($"/api/users/{hedef.Id}/deactivate", null, Ct);
            }

            yol = yol.Replace("{kullanici}", hedef.Id.ToString());
        }

        yol = yol.Replace("{log}", Guid.CreateVersion7().ToString());
        var istek = new HttpRequestMessage(uc.Metot, yol);
        if (uc.Govde is not null)
        {
            istek.Content = JsonContent.Create(uc.Govde(TestVerisi.YeniServisAdi()));
        }

        return istek;
    }

    private Task<HttpResponseMessage> GonderAsync(HttpRequestMessage istek, User kullanici) =>
        _factory.PanelIstemcisi(TestToken.Create(kullanici)).SendAsync(istek, Ct);

    /// <summary>Yetkiyle değişebilecek tabloların içerik özeti: 403 sonrası aynı kalmalı.</summary>
    private async Task<string> DurumAsync()
    {
        await using var ds = NpgsqlDataSource.Create(_baglanti);
        await using var cmd = ds.CreateCommand(
            """
            SELECT concat_ws('|',
                (SELECT md5(coalesce(string_agg(t::text, ',' ORDER BY t.id), '')) FROM users t),
                (SELECT md5(coalesce(string_agg(t::text, ',' ORDER BY t.id), '')) FROM roles t),
                (SELECT md5(coalesce(string_agg(t::text, ',' ORDER BY t.id), '')) FROM monitored_apps t),
                (SELECT md5(coalesce(string_agg(t::text, ',' ORDER BY t.id), '')) FROM log_sources t),
                (SELECT md5(coalesce(string_agg(t::text, ',' ORDER BY t.id), '')) FROM service_api_keys t))
            """);
        return (string)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private async Task<JsonElement> MeAsync(User kullanici)
    {
        var yanit = await _factory.PanelIstemcisi(TestToken.Create(kullanici)).GetAsync("/api/me", Ct);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static string[] Kodlar(JsonElement me) =>
        me.GetProperty("permissions").EnumerateArray().Select(e => e.GetString()!).ToArray();

    private async Task<string> AnahtarEkleAsync(string servis)
    {
        var anahtar = "aih_" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        await using var ds = NpgsqlDataSource.Create(_baglanti);
        await using var cmd = ds.CreateCommand(
            "INSERT INTO service_api_keys (id, service_name, key_hash, created_at) VALUES ($1, $2, $3, now())");
        cmd.Parameters.AddWithValue(Guid.CreateVersion7());
        cmd.Parameters.AddWithValue(servis);
        cmd.Parameters.AddWithValue(ApiKeyHasher.Hash(anahtar));
        await cmd.ExecuteNonQueryAsync(Ct);
        return anahtar;
    }
}
