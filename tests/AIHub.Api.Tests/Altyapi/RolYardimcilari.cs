using AIHub.Application.Abstractions;
using AIHub.Application.Users;
using AIHub.Domain.Users;
using AIHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AIHub.Api.Tests.Altyapi;

/// <summary>Spec 0022 testleri için: verilen yetkilerle rol ve o rolde kullanıcı; rolün ya da kullanıcının değiştirilmesi.</summary>
public static class RolYardimcilari
{
    public const string Sifre = "rollu-kullanici-sifresi";

    /// <summary>Verilen yetkilerle yeni bir rol ve o rolde yeni bir kullanıcı oluşturur; kullanıcıyı (güncel damgasıyla) döner.</summary>
    public static async Task<User> RolluKullaniciAsync(this AIHubFactory factory, params string[] yetkiler)
    {
        var rol = await factory.RolEkleAsync(yetkiler);
        return await factory.KullaniciEkleAsync(rol.Id);
    }

    public static async Task<Role> RolEkleAsync(this AIHubFactory factory, params string[] yetkiler)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AIHubDbContext>();
        var rol = Role.Create(Guid.CreateVersion7(), "rol-" + Guid.NewGuid().ToString("N")[..8], yetkiler, DateTimeOffset.UtcNow);
        db.Roles.Add(rol);
        await db.SaveChangesAsync();
        return rol;
    }

    public static async Task<User> KullaniciEkleAsync(this AIHubFactory factory, Guid rolId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var ad = "rollu-" + Guid.NewGuid().ToString("N")[..10];
        var sonuc = await scope.ServiceProvider.GetRequiredService<CreateUserHandler>()
            .HandleAsync(new CreateUserCommand(ad, ad, Sifre, null, rolId), CancellationToken.None);
        return (await scope.ServiceProvider.GetRequiredService<IUserRepository>().FindByIdAsync(sonuc.Value, CancellationToken.None))!;
    }

    /// <summary>Rolün yetkilerini doğrudan depoda değiştirir (rol ekranı 0023'te gelir).</summary>
    public static async Task RolYetkileriniAyarlaAsync(this AIHubFactory factory, Guid rolId, params string[] yetkiler)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AIHubDbContext>();
        var liste = yetkiler.ToList();
        await db.Roles.Where(r => r.Id == rolId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Permissions, liste));
    }

    /// <summary>Kullanıcının rolünü doğrudan depoda değiştirir (rol atama 0023'te gelir).</summary>
    public static async Task KullaniciRolunuAyarlaAsync(this AIHubFactory factory, Guid kullaniciId, Guid rolId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AIHubDbContext>();
        await db.Users.Where(u => u.Id == kullaniciId).ExecuteUpdateAsync(s => s.SetProperty(u => u.RoleId, rolId));
    }

    /// <summary>İlk yöneticinin (Süper Admin) token'ıyla panel istemcisi (Spec 0023).</summary>
    public static async Task<HttpClient> SuperAdminIstemcisiAsync(this AIHubFactory factory) =>
        factory.PanelIstemcisi(TestToken.Create(await factory.IlkYoneticiAsync()));

    /// <summary>Açılışta oluşturulan ilk yönetici (Süper Admin).</summary>
    public static async Task<User> IlkYoneticiAsync(this AIHubFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .FindByNormalizedNameAsync(UserName.Normalize(AIHubFactory.BootstrapUserName), CancellationToken.None))!;
    }
}
