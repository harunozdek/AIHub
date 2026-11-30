namespace AIHub.Infrastructure.Messaging;

/// <summary>
/// RabbitMQ bağlantı ayarları (Spec 0019). Varsayılan kapalı: bölüm yoksa ya da <see cref="Enabled"/> false ise
/// alanlar doğrulanmaz ve bağlantı kaydedilmez. Kullanıcı adı ve şifre depoda değil, user-secrets / ortam
/// değişkeninden gelir (docs/security.md).
/// </summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public bool Enabled { get; init; }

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

    /// <summary>Şifreyi göstermez; kazara loglanırsa sır sızmaz (R-10).</summary>
    public override string ToString() => $"RabbitMq(Enabled={Enabled}, {Host}:{Port}{VirtualHost})";
}
