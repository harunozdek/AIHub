using AIHub.Domain.Users;

namespace AIHub.Application.Abstractions;

/// <summary>
/// Roller (Spec 0023). Yazmalar <see cref="IUserRepository.RunSerializedAsync{T}"/> içinde yapılır: rol silme ile o role
/// kullanıcı atama, ve ad tekilliği denetimi birbirine karşı sıraya girer (plan 0023, risk 7).
/// </summary>
public interface IRoleRepository
{
    /// <summary>Bütün roller ve her birinin kullanıcı sayısı (aktif ve pasif).</summary>
    Task<IReadOnlyList<(Role Role, int UserCount)>> ListWithUserCountsAsync(CancellationToken cancellationToken);

    /// <summary>Değiştirilmek üzere izlenen rol; yoksa null.</summary>
    Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Role?> FindByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken);

    /// <summary>Roldeki kullanıcı sayısı (aktif ve pasif).</summary>
    Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken);

    void Add(Role role);

    void Remove(Role role);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
