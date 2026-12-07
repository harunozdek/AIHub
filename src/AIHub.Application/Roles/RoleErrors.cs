using AIHub.Domain.Common;

namespace AIHub.Application.Roles;

public static class RoleErrors
{
    public static readonly Error NotFound = new("role.notFound", "Rol bulunamadı.");

    /// <summary>Ad büyük/küçük harf duyarsız olarak bütün rollerde tekildir (Spec 0023, R-2).</summary>
    public static readonly Error NameTaken = new("name.taken", "Bu rol adı zaten kullanılıyor.", "name");

    /// <summary>Süper Admin ve Yetkisiz değiştirilemez ve silinemez (Spec 0023, R-1).</summary>
    public static readonly Error Fixed = new("role.fixed", "Sabit rol değiştirilemez ve silinemez.");

    /// <summary>Kullanıcısı olan rol silinemez; mesaj kullanıcı sayısını söyler (Spec 0023, R-3, C-2).</summary>
    public static Error InUse(int userCount) =>
        new("role.inUse", $"Bu rolde {userCount} kullanıcı var. Önce kullanıcıları başka bir role alın.");
}
