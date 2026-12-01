namespace AIHub.Application.Abstractions;

/// <summary>
/// Kabul edilen gönderimin hangi anahtarla yapıldığını not eder (Spec 0018). Yalnızca bellekte çalışır: veritabanına ya
/// da kuyruğa gitmez, beklemez ve hata fırlatmaz. Kabul yanıtı bu yüzden gecikmez (R-3, 0001 BR-1).
/// </summary>
public interface IKeyUsageRecorder
{
    void Record(Guid keyId, string serviceName, DateTimeOffset at);
}
