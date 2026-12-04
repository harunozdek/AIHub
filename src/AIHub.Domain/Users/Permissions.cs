namespace AIHub.Domain.Users;

/// <summary>Yetkinin türü: ekranı okumak ya da ekranda değişiklik yapmak (Spec 0022, C-2).</summary>
public enum PermissionKind
{
    View,
    Manage,
}

/// <summary>Bir yetki: kalıcı kod (veritabanında ve API'de), ekran ve Türkçe ad.</summary>
public sealed record Permission(string Code, string Screen, PermissionKind Kind, string Name);

/// <summary>
/// Sabit yetki listesi (Spec 0022, R-1; ADR 0005). Roller bu listeden seçer. Yönet yetkisi aynı ekranın Görüntüle
/// yetkisini de kapsar. Kodlar kalıcıdır: değiştirmek ya da kaldırmak geçiş gerektirir; bilinmeyen kodlar yok sayılır.
/// </summary>
public static class Permissions
{
    public const string DashboardView = "dashboard.view";
    public const string LogsView = "logs.view";
    public const string MonitoredAppsView = "monitored-apps.view";
    public const string MonitoredAppsManage = "monitored-apps.manage";
    public const string LogSourcesView = "log-sources.view";
    public const string LogSourcesManage = "log-sources.manage";
    public const string UsersView = "users.view";
    public const string UsersManage = "users.manage";

    public static IReadOnlyList<Permission> All { get; } =
    [
        new(DashboardView, "Dashboard", PermissionKind.View, "Dashboard: görüntüle"),
        new(LogsView, "Loglar", PermissionKind.View, "Loglar: görüntüle"),
        new(MonitoredAppsView, "İzlenen uygulamalar", PermissionKind.View, "İzlenen uygulamalar: görüntüle"),
        new(MonitoredAppsManage, "İzlenen uygulamalar", PermissionKind.Manage, "İzlenen uygulamalar: yönet"),
        new(LogSourcesView, "Log kaynakları", PermissionKind.View, "Log kaynakları: görüntüle"),
        new(LogSourcesManage, "Log kaynakları", PermissionKind.Manage, "Log kaynakları: yönet"),
        new(UsersView, "Kullanıcılar", PermissionKind.View, "Kullanıcılar: görüntüle"),
        new(UsersManage, "Kullanıcılar", PermissionKind.Manage, "Kullanıcılar: yönet"),
    ];

    public static IReadOnlyList<string> AllCodes { get; } = All.Select(p => p.Code).ToArray();

    private static readonly Dictionary<string, Permission> ByCode = All.ToDictionary(p => p.Code, StringComparer.Ordinal);

    /// <summary>Kod sabit listede mi? <c>null</c> bilinmeyen sayılır (review 1 F-3: istekte null öğe 500 değil alan hatası).</summary>
    public static bool IsKnown(string? code) => code is not null && ByCode.ContainsKey(code);

    /// <summary>
    /// Elde tutulan kodlar istenen yetkiyi karşılıyor mu? İstenen kodun kendisi ya da (Görüntüle istenmişse) aynı ekranın
    /// Yönet yetkisi yeter. Bilinmeyen kodlar hiçbir şeyi karşılamaz.
    /// </summary>
    public static bool Grants(IReadOnlySet<string> held, string required)
    {
        if (!ByCode.TryGetValue(required, out var permission))
        {
            return false;
        }

        if (held.Contains(required))
        {
            return true;
        }

        return permission.Kind == PermissionKind.View
            && All.Any(p => p.Screen == permission.Screen && p.Kind == PermissionKind.Manage && held.Contains(p.Code));
    }

    /// <summary>Kodlardan karşılanan bütün yetkiler (Yönet'in kapsadığı Görüntüle dahil), liste sırasıyla.</summary>
    public static IReadOnlyList<string> Effective(IReadOnlySet<string> held) =>
        AllCodes.Where(code => Grants(held, code)).ToArray();
}
