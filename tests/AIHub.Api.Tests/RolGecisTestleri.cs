using AIHub.Api.Tests.Altyapi;
using AIHub.Domain.Users;
using AIHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0022, AC-1 (R-4, E-1) — geçiş: ilk oluşturulan aktif kullanıcı Süper Admin olur, ötekiler "Tam yetki" rolüne
// alınır. Migration bir önceki sürüme kadar uygulanır, kullanıcılar eklenir, sonra son migration uygulanır (0018'in
// aktarım testindeki desen). Her test kendi boş veritabanında çalışır.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class RolGecisTestleri(ContainerFixture containers)
{
    private const string OncekiMigration = "20261201123105_IlkBaglantiVeSonAlinma";
    private const string Spec0022Migration = "20261204073137_RollerVeYetkiler";
    private static readonly DateTimeOffset T0 = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC1_Ilk_olusturulan_aktif_kullanici_super_admin_digerleri_tam_yetki()
    {
        var baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, MigrateOnStartup = false, PostgresConnectionOverride = baglanti };
        await MigrateAsync(factory, OncekiMigration);

        // İlk oluşturulan kullanıcı pasif: Süper Admin, ondan sonraki aktif kullanıcıdır (E-1).
        var pasifIlk = await KullaniciEkleAsync(baglanti, "pasif-ilk", T0, aktif: false);
        var aktifIkinci = await KullaniciEkleAsync(baglanti, "aktif-ikinci", T0.AddMinutes(1), aktif: true);
        var aktifUcuncu = await KullaniciEkleAsync(baglanti, "aktif-ucuncu", T0.AddMinutes(2), aktif: true);

        await MigrateAsync(factory, null);

        Assert.Equal(Role.FullAccessId, await RolAsync(baglanti, pasifIlk));
        Assert.Equal(Role.SuperAdminId, await RolAsync(baglanti, aktifIkinci));
        Assert.Equal(Role.FullAccessId, await RolAsync(baglanti, aktifUcuncu));

        // "Tam yetki" bütün yetkileri taşır: geçişten sonra kimsenin erişimi daralmaz (R-4).
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AIHubDbContext>();
        var tamYetki = await db.Roles.SingleAsync(r => r.Id == Role.FullAccessId, Ct);
        Assert.Equal(Permissions.AllCodes.Order(), tamYetki.Permissions.Order());
        Assert.False(tamYetki.IsSuperAdmin);
        var superAdmin = await db.Roles.SingleAsync(r => r.Id == Role.SuperAdminId, Ct);
        Assert.True(superAdmin.IsSuperAdmin);
        Assert.Equal(Role.SuperAdminName, superAdmin.Name);
    }

    [Fact]
    public async Task AC1_Hic_aktif_kullanici_yoksa_ilk_olusturulan_super_admin_olur()
    {
        var baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, MigrateOnStartup = false, PostgresConnectionOverride = baglanti };
        await MigrateAsync(factory, OncekiMigration);
        var ilk = await KullaniciEkleAsync(baglanti, "pasif-a", T0, aktif: false);
        var ikinci = await KullaniciEkleAsync(baglanti, "pasif-b", T0.AddMinutes(1), aktif: false);

        await MigrateAsync(factory, null);

        Assert.Equal(Role.SuperAdminId, await RolAsync(baglanti, ilk));
        Assert.Equal(Role.FullAccessId, await RolAsync(baglanti, ikinci));
    }

    [Fact]
    public async Task Bos_veritabaninda_gecis_yalnizca_iki_rolu_ekler()
    {
        var baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, MigrateOnStartup = false, PostgresConnectionOverride = baglanti };

        // Spec 0023'ün "Yetkisiz" geçişi ayrı bir migration'dır; bu test 0022'nin geçişine kadar uygular (plan 0023, D-2).
        await MigrateAsync(factory, Spec0022Migration);

        await using var ds = NpgsqlDataSource.Create(baglanti);
        await using var cmd = ds.CreateCommand("SELECT count(*) FROM roles");
        Assert.Equal(2L, (long)(await cmd.ExecuteScalarAsync(Ct))!);
    }

    // Spec 0023, R-1 ve "Geçiş": sabit "Yetkisiz" rolü eklenir, yetkisi ve kullanıcısı yoktur; mevcut kullanıcıların rolü
    // değişmez.
    [Fact]
    public async Task Spec0023_gecisi_yetkisiz_rolu_ekler_mevcut_kullanicilarin_rolu_degismez()
    {
        var baglanti = await TestVerisi.BosVeritabaniAsync(containers, Ct);
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, MigrateOnStartup = false, PostgresConnectionOverride = baglanti };
        await MigrateAsync(factory, OncekiMigration);
        var ilk = await KullaniciEkleAsync(baglanti, "ilk", T0, aktif: true);
        var ikinci = await KullaniciEkleAsync(baglanti, "ikinci", T0.AddMinutes(1), aktif: true);
        await MigrateAsync(factory, Spec0022Migration);

        await MigrateAsync(factory, null);

        Assert.Equal(Role.SuperAdminId, await RolAsync(baglanti, ilk));
        Assert.Equal(Role.FullAccessId, await RolAsync(baglanti, ikinci));
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AIHubDbContext>();
        var yetkisiz = await db.Roles.SingleAsync(r => r.Id == Role.NoAccessId, Ct);
        Assert.Equal(Role.NoAccessName, yetkisiz.Name);
        Assert.Equal(Role.Normalize(Role.NoAccessName), yetkisiz.NormalizedName);
        Assert.False(yetkisiz.IsSuperAdmin);
        Assert.Empty(yetkisiz.Permissions);
        Assert.Equal(0, await db.Users.CountAsync(u => u.RoleId == Role.NoAccessId, Ct));
        Assert.Equal(3, await db.Roles.CountAsync(Ct));
    }

    private static async Task MigrateAsync(AIHubFactory factory, string? hedef)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AIHubDbContext>();
        await db.GetService<IMigrator>().MigrateAsync(hedef, Ct);
    }

    private static async Task<Guid> KullaniciEkleAsync(string baglanti, string ad, DateTimeOffset olusturma, bool aktif)
    {
        var id = Guid.CreateVersion7();
        await using var ds = NpgsqlDataSource.Create(baglanti);
        await using var cmd = ds.CreateCommand(
            "INSERT INTO users (id, user_name, normalized_user_name, display_name, password_hash, is_active, failed_login_count, security_stamp, created_at) " +
            "VALUES ($1, $2, $3, $2, 'h', $4, 0, $5, $6)");
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(ad);
        cmd.Parameters.AddWithValue(ad.ToUpperInvariant());
        cmd.Parameters.AddWithValue(aktif);
        cmd.Parameters.AddWithValue(Guid.NewGuid());
        cmd.Parameters.AddWithValue(olusturma);
        await cmd.ExecuteNonQueryAsync(Ct);
        return id;
    }

    private static async Task<Guid> RolAsync(string baglanti, Guid kullanici)
    {
        await using var ds = NpgsqlDataSource.Create(baglanti);
        await using var cmd = ds.CreateCommand("SELECT role_id FROM users WHERE id = $1");
        cmd.Parameters.AddWithValue(kullanici);
        return (Guid)(await cmd.ExecuteScalarAsync(Ct))!;
    }
}
