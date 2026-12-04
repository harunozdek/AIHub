using AIHub.Application.Abstractions;
using AIHub.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace AIHub.Infrastructure.Persistence;

/// <summary>
/// Roller (Spec 0023). Kullanıcı deposuyla aynı bağlamı paylaşır: yazmalar <see cref="UserRepository.RunSerializedAsync{T}"/>
/// işleminin içinde kalır. <c>users.role_id</c> yabancı anahtarı (Restrict) kullanıcısı olan rolün silinmesine karşı son
/// savunmadır.
/// </summary>
internal sealed class RoleRepository(AIHubDbContext db) : IRoleRepository
{
    public async Task<IReadOnlyList<(Role Role, int UserCount)>> ListWithUserCountsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Roles.AsNoTracking()
            .Select(r => new { Role = r, UserCount = db.Users.Count(u => u.RoleId == r.Id) })
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.Role, r.UserCount)).ToArray();
    }

    public Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Roles.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Role?> FindByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken) =>
        db.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.NormalizedName == normalizedName, cancellationToken);

    public Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken) =>
        db.Users.CountAsync(u => u.RoleId == roleId, cancellationToken);

    public void Add(Role role) => db.Roles.Add(role);

    public void Remove(Role role) => db.Roles.Remove(role);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
