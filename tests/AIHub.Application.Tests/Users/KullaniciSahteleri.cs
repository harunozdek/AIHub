using AIHub.Application.Abstractions;
using AIHub.Domain.Users;

namespace AIHub.Application.Tests.Users;

internal sealed class AyarlanabilirSaat(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

/// <summary>Hash'i okunur tutar; testler şifrenin hash yerine saklanmadığını Infrastructure'da ayrıca doğrular.</summary>
internal sealed class SahteHasher : IPasswordHasher
{
    public int VerifyCount { get; private set; }

    public string Hash(string password) => "h:" + password;

    public bool Verify(string password, string passwordHash)
    {
        VerifyCount++;
        return passwordHash == "h:" + password;
    }
}

internal sealed class SahteTokenUretici : IPanelTokenIssuer
{
    public PanelToken Issue(User user, DateTimeOffset now, DateTimeOffset expiresAt) =>
        new($"{user.Id}:{user.SecurityStamp}", expiresAt);
}

internal sealed class SahteKullaniciDeposu : IUserRepository
{
    public List<User> Users { get; } = [];

    public int SaveCount { get; private set; }

    public bool NextAddConflicts { get; set; }

    public Task<User?> FindByNormalizedNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(u => u.NormalizedUserName == normalizedUserName));

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(u => u.Id == id));

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(Users.Count > 0);

    public Task<int> CountActiveAsync(CancellationToken cancellationToken) => Task.FromResult(Users.Count(u => u.IsActive));

    /// <summary>Spec 0022 ve 0023: geçişlerin eklediği üç rol; testler başka roller ekleyebilir.</summary>
    public Dictionary<Guid, Role> Roles { get; } = new()
    {
        [Role.SuperAdminId] = Role.SuperAdmin(DateTimeOffset.UnixEpoch),
        [Role.FullAccessId] = Role.FullAccess(DateTimeOffset.UnixEpoch),
        [Role.NoAccessId] = Role.NoAccess(DateTimeOffset.UnixEpoch),
    };

    public Task<int> CountActiveSuperAdminsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Users.Count(u => u.IsActive && Roles[u.RoleId].IsSuperAdmin));

    public Task<Role?> FindRoleOfAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(u => u.Id == userId) is { } user ? Roles[user.RoleId] : null);

    public Task<(User User, Role Role)?> FindWithRoleAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(u => u.Id == userId) is { } user ? (user, Roles[user.RoleId]) : ((User, Role)?)null);

    public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<User>>([.. Users]);

    public Task<bool> AddAsync(User user, CancellationToken cancellationToken)
    {
        if (NextAddConflicts)
        {
            return Task.FromResult(false);
        }

        Users.Add(user);
        return Task.FromResult(true);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<T> RunSerializedAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken) => action();

    /// <summary>Kilit alınıp satır yeniden okunurken başka bir isteğin yaptığı değişikliği taklit eder.</summary>
    public Action<User>? WhileLocking { get; set; }

    public Task<T> RunLockedAsync<T>(User user, Func<Task<T>> action, CancellationToken cancellationToken)
    {
        WhileLocking?.Invoke(user);
        return action();
    }

    public User Ekle(string ad, string sifre = "dogru-sifre-123", bool aktif = true, Guid? rol = null)
    {
        var user = User.Create(Guid.CreateVersion7(), UserName.Create(ad).Value, ad, "h:" + sifre, DateTimeOffset.UnixEpoch, null, rol ?? Role.FullAccessId).Value;
        if (!aktif)
        {
            user.Deactivate(Guid.CreateVersion7(), DateTimeOffset.UnixEpoch);
        }

        Users.Add(user);
        return user;
    }
}

/// <summary>Rol deposu (Spec 0023): rolleri ve kullanıcıları <see cref="SahteKullaniciDeposu"/> ile paylaşır.</summary>
internal sealed class SahteRolDeposu(SahteKullaniciDeposu kullanicilar) : IRoleRepository
{
    public int SaveCount { get; private set; }

    public Task<IReadOnlyList<(Role Role, int UserCount)>> ListWithUserCountsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<(Role, int)>>(
            [.. kullanicilar.Roles.Values.Select(r => (r, kullanicilar.Users.Count(u => u.RoleId == r.Id)))]);

    public Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(kullanicilar.Roles.GetValueOrDefault(id));

    public Task<Role?> FindByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken) =>
        Task.FromResult(kullanicilar.Roles.Values.SingleOrDefault(r => r.NormalizedName == normalizedName));

    public Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken) =>
        Task.FromResult(kullanicilar.Users.Count(u => u.RoleId == roleId));

    public void Add(Role role) => kullanicilar.Roles[role.Id] = role;

    public void Remove(Role role) => kullanicilar.Roles.Remove(role.Id);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
