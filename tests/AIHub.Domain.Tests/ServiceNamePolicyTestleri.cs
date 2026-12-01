using AIHub.Domain.Logs;
using AIHub.Domain.Monitoring;

namespace AIHub.Domain.Tests;

// Spec 0017 — R-1: log kaynağı ve izlenen uygulama aynı ServiceName kuralını kullanır.
public class ServiceNamePolicyTestleri
{
    [Fact]
    public void Izlenen_uygulama_ile_ayni_kural_ve_ayni_sinir()
    {
        Assert.Equal(200, ServiceNamePolicy.MaxLength);
        Assert.Equal(ServiceNamePolicy.MaxLength, MonitoringLimits.ServiceNameMaxLength);
        Assert.Equal(ServiceNamePolicy.Validate("  "), MonitoredApp.ValidateServiceName("  "));
        Assert.Equal(ServiceNamePolicy.Validate(new string('x', 201)), MonitoredApp.ValidateServiceName(new string('x', 201)));
        Assert.Null(ServiceNamePolicy.Validate(" odeme "));
    }
}
