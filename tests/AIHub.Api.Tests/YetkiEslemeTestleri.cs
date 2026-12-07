using AIHub.Api.Tests.Altyapi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace AIHub.Api.Tests;

// Spec 0022, AC-6 (R-7): her panel endpoint'i ya bir yetkiye bağlıdır ya da açıkça "yalnızca giriş" olarak işaretlidir.
// Yeni eklenen ama bağlanmamış bir endpoint bu testte yakalanır (çalışma anında da varsayılan olarak 403 alır).
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class YetkiEslemeTestleri(ContainerFixture containers)
{
    /// <summary>Panel yetki modelinin dışındaki uçlar: anahtarla log kabulü ve anonim giriş (R-6).</summary>
    private static readonly HashSet<string> ModelDisi = ["POST /api/logs", "POST /api/auth/login"];

    [Fact]
    public async Task AC6_Her_panel_endpointi_yetkiye_ya_da_yalnizca_girise_bagli()
    {
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false };
        var uclar = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints;

        var panelUclari = PanelUclari(uclar).ToArray();
        // 0022: 18 uç; 0023: rol listesi, ekleme, düzenleme, silme ve kullanıcının rolünü değiştirme (5 uç).
        Assert.True(panelUclari.Length >= 23, $"Beklenenden az panel ucu bulundu ({panelUclari.Length}).");
        Assert.Empty(Eslenmemis(panelUclari));
    }

    [Fact]
    public void AC6_Denetim_eslenmemis_ve_panel_politikasi_olmayan_endpointi_yakalar()
    {
        var eslenmis = Uc("/api/ornek", "GET", new PermissionMetadataBenzeri(), new AuthorizeAttribute("Panel"));
        var eslenmemis = Uc("/api/unutulan", "POST", new AuthorizeAttribute("Panel"));
        // Review 1, F-1: yetki metadata'sı var ama panel politikası yok; grup dışında tanımlanmış gibi.
        var politikasiz = Uc("/api/grup-disi", "GET", new PermissionMetadataBenzeri());

        var bulunan = Eslenmemis(PanelUclari([eslenmis, eslenmemis, politikasiz]));

        Assert.Equal(["GET /api/grup-disi", "POST /api/unutulan"], bulunan);
    }

    private static IEnumerable<RouteEndpoint> PanelUclari(IEnumerable<Endpoint> uclar) =>
        uclar.OfType<RouteEndpoint>()
            .Where(u => u.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
            .Where(u => !ModelDisi.Contains(Ad(u)));

    /// <summary>
    /// Ne yetkiye bağlı, ne "yalnızca giriş", ne "yalnızca Süper Admin" (Spec 0023) olarak işaretli uçlar ile panel politikasını
    /// taşımayan uçlar. Panel politikası olmadan metadata hiçbir şey denetlemez: istek fallback politikasıyla (API anahtarı)
    /// doğrulanırdı (review 1, F-1).
    /// Metadata türleri Api'de internal olduğu için adla tanınır.
    /// </summary>
    private static string[] Eslenmemis(IEnumerable<RouteEndpoint> uclar) =>
        uclar.Where(u => !u.Metadata.Any(m => m.GetType().Name is "PermissionMetadata" or "PanelOnlyMetadata" or "SuperAdminOnlyMetadata" or nameof(PermissionMetadataBenzeri))
                || !u.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == "Panel"))
            .Select(Ad)
            .Order()
            .ToArray();

    private static string Ad(RouteEndpoint uc) =>
        $"{uc.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.FirstOrDefault()} {uc.RoutePattern.RawText}";

    private static RouteEndpoint Uc(string yol, string metot, params object[] metadata) =>
        new(_ => Task.CompletedTask, RoutePatternFactory.Parse(yol), 0,
            new EndpointMetadataCollection([new HttpMethodMetadata([metot]), .. metadata]), yol);

    /// <summary>Negatif örnekte eşlenmiş ucu temsil eder.</summary>
    private sealed class PermissionMetadataBenzeri;
}
