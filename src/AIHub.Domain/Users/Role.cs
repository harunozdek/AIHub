namespace AIHub.Domain.Users;

/// <summary>
/// Kullanıcının rolü (Spec 0022, R-2, R-3; ADR 0005). Her kullanıcının tam olarak bir rolü vardır. Süper Admin rolü
/// sabittir: bütün yetkilere (sonradan eklenecekler dahil) sahiptir ve adından değil bayrağından tanınır.
/// </summary>
public sealed class Role
{
    /// <summary>Geçişte ve açılışta kullanılan sabit Süper Admin rolü.</summary>
    public static readonly Guid SuperAdminId = new("00000000-0000-7000-8000-000000000001");

    /// <summary>Geçişte mevcut kullanıcılara verilen, bütün yetkileri taşıyan düzenlenebilir rol (C-5).</summary>
    public static readonly Guid FullAccessId = new("00000000-0000-7000-8000-000000000002");

    public const string SuperAdminName = "Süper Admin";
    public const string FullAccessName = "Tam yetki";

    /// <summary>EF için: alanlar okunurken doldurulur.</summary>
    private Role()
    {
        Name = "";
        NormalizedName = "";
        Permissions = [];
    }

    private Role(Guid id, string name, bool isSuperAdmin, IEnumerable<string> permissions, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        NormalizedName = Normalize(name);
        IsSuperAdmin = isSuperAdmin;
        Permissions = permissions.Distinct(StringComparer.Ordinal).ToList();
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    /// <summary>Rol adları büyük/küçük harf duyarsız tekildir (R-2).</summary>
    public string NormalizedName { get; private set; }

    public bool IsSuperAdmin { get; private set; }

    /// <summary>Seçili yetki kodları. Süper Admin için boştur; yetkisi bayraktan gelir.</summary>
    public List<string> Permissions { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Role Create(Guid id, string name, IEnumerable<string> permissions, DateTimeOffset createdAt) =>
        new(id, name.Trim(), isSuperAdmin: false, permissions, createdAt.ToUniversalTime());

    /// <summary>Sabit Süper Admin rolü (geçişin eklediği satırla aynı).</summary>
    public static Role SuperAdmin(DateTimeOffset createdAt) =>
        new(SuperAdminId, SuperAdminName, isSuperAdmin: true, [], createdAt.ToUniversalTime());

    /// <summary>Geçişin eklediği "Tam yetki" rolü: bütün yetkiler.</summary>
    public static Role FullAccess(DateTimeOffset createdAt) =>
        new(FullAccessId, FullAccessName, isSuperAdmin: false, Users.Permissions.AllCodes, createdAt.ToUniversalTime());

    public static string Normalize(string name) => name.Trim().ToUpperInvariant();

    /// <summary>Rolün karşıladığı yetki kodları (Yönet'in kapsadığı Görüntüle dahil); Süper Admin için hepsi.</summary>
    public IReadOnlyList<string> EffectivePermissions() =>
        IsSuperAdmin ? Users.Permissions.AllCodes : Users.Permissions.Effective(Permissions.ToHashSet(StringComparer.Ordinal));

    public bool Has(string permission) =>
        IsSuperAdmin || Users.Permissions.Grants(Permissions.ToHashSet(StringComparer.Ordinal), permission);
}
