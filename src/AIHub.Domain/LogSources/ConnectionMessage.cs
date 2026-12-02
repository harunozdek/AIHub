namespace AIHub.Domain.LogSources;

/// <summary>
/// Bir anahtarla ilk gönderim kabul edilince AIHub'ın kendi adına yazdığı bağlantı kaydı (Spec 0018, R-1). Kayıt
/// <c>AIHub.Api</c> ServiceName'iyle ve <c>Info</c> seviyesinde yazılır; anahtarın hiçbir parçasını taşımaz.
/// </summary>
public static class ConnectionMessage
{
    public static string For(string serviceName) => $"{serviceName} uygulaması API anahtarıyla bağlandı.";
}
