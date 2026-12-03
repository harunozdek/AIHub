using RabbitMQ.Client;

namespace AIHub.Infrastructure.Messaging;

/// <summary>
/// RabbitMQ bağlantı ayarları (Spec 0019). Spec 0020'den beri log kabulü RabbitMQ gerektirir: bölüm yoksa ya da
/// <see cref="Enabled"/> false ise açılış durur (R-8). Kullanıcı adı ve şifre depoda değil, user-secrets / ortam
/// değişkeninden gelir (docs/security.md).
/// </summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public bool Enabled { get; init; } = true;

    public string Host { get; init; } = "";

    public int Port { get; init; } = 5672;

    public string VirtualHost { get; init; } = "/";

    public string UserName { get; init; } = "";

    public string Password { get; init; } = "";

    /// <summary>Geçersiz alanların yapılandırma adları; değerleri, özellikle şifreyi, içermez (R-7, R-10).</summary>
    public IReadOnlyList<string> InvalidFields()
    {
        var invalid = new List<string>();
        if (string.IsNullOrWhiteSpace(Host))
        {
            invalid.Add($"{SectionName}:Host (boş olamaz)");
        }

        if (Port is < 1 or > 65535)
        {
            invalid.Add($"{SectionName}:Port (1–65535 arasında olmalı)");
        }

        if (string.IsNullOrWhiteSpace(UserName))
        {
            invalid.Add($"{SectionName}:UserName (boş olamaz)");
        }

        if (string.IsNullOrEmpty(Password))
        {
            invalid.Add($"{SectionName}:Password (boş olamaz)");
        }

        return invalid;
    }

    /// <summary>
    /// Bağlantı fabrikası. Otomatik kurtarma kapalıdır: kopan bağlantıyı yayıncı bir sonraki gönderimde, tüketici
    /// kendi döngüsünde yeniden kurar (plan 0020, sapma D-9). Böylece yarım kalmış bir kanal sessizce beklemez.
    /// </summary>
    public ConnectionFactory CreateFactory(TimeSpan connectTimeout) => new()
    {
        HostName = Host,
        Port = Port,
        VirtualHost = VirtualHost,
        UserName = UserName,
        Password = Password,
        ClientProvidedName = "AIHub.Api",
        AutomaticRecoveryEnabled = false,
        TopologyRecoveryEnabled = false,
        RequestedConnectionTimeout = connectTimeout,
    };

    /// <summary>Şifreyi göstermez; kazara loglanırsa sır sızmaz (R-10).</summary>
    public override string ToString() => $"RabbitMq(Enabled={Enabled}, {Host}:{Port}{VirtualHost})";
}
