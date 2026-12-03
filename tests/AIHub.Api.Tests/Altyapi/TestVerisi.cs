using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using AIHub.Infrastructure.Persistence;
using Npgsql;
using RabbitMQ.Client;
using StackExchange.Redis;

namespace AIHub.Api.Tests.Altyapi;

public sealed record SaklananKayit(
    Guid Id,
    string ServiceName,
    string Level,
    string Message,
    string? ExceptionType,
    string? StackTrace,
    string? Metadata,
    DateTimeOffset? OccurredAt,
    DateTimeOffset ReceivedAt);

/// <summary>
/// Testlerin veriye doğrudan bakışı. Her test kendi benzersiz servis adıyla çalışır; böylece aynı koşu
/// içindeki testler birbirinin satırlarını görmez.
/// </summary>
public static class TestVerisi
{
    public const string StreamKey = "aihub:logs";

    public static string YeniServisAdi() => "svc-" + Guid.NewGuid().ToString("N")[..12];

    /// <summary>Spec 0002 gelene kadar anahtarları testler doğrudan hazırlar (Spec 0001, Constraints).</summary>
    public static async Task<string> AnahtarEkleAsync(ContainerFixture c, string servisAdi, bool iptalEdilmis = false)
    {
        var hamAnahtar = "aih_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        await using var ds = NpgsqlDataSource.Create(c.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand(
            "INSERT INTO service_api_keys (id, service_name, key_hash, created_at, revoked_at) VALUES ($1, $2, $3, now(), $4)");
        cmd.Parameters.AddWithValue(Guid.CreateVersion7());
        cmd.Parameters.AddWithValue(servisAdi);
        cmd.Parameters.AddWithValue(ApiKeyHasher.Hash(hamAnahtar));
        cmd.Parameters.AddWithValue(iptalEdilmis ? DateTimeOffset.UtcNow : DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
        return hamAnahtar;
    }

    /// <summary>Servis adından bağımsız: verilen mesajı taşıyan kayıt sayısı, bütün servislerde.</summary>
    public static async Task<long> MesajliKayitSayisiAsync(ContainerFixture c, string mesaj)
    {
        await using var ds = NpgsqlDataSource.Create(c.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand("SELECT count(*) FROM log_entries WHERE message = $1");
        cmd.Parameters.AddWithValue(mesaj);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    public static async Task<IReadOnlyList<SaklananKayit>> KayitlariOkuAsync(ContainerFixture c, string servisAdi)
    {
        await using var ds = NpgsqlDataSource.Create(c.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand(
            "SELECT id, service_name, level, message, exception_type, stack_trace, metadata::text, occurred_at, received_at " +
            "FROM log_entries WHERE service_name = $1 ORDER BY id");
        cmd.Parameters.AddWithValue(servisAdi);
        await using var reader = await cmd.ExecuteReaderAsync();
        var kayitlar = new List<SaklananKayit>();
        while (await reader.ReadAsync())
        {
            kayitlar.Add(new SaklananKayit(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7),
                reader.GetFieldValue<DateTimeOffset>(8)));
        }

        return kayitlar;
    }

    /// <summary>Redis Stream'de duran girdilerin ham içeriği (Spec 0020: yeni loglar Redis'e yazılmaz, R-1).</summary>
    public static async Task<IReadOnlyList<string>> StreamIcerigiAsync(ContainerFixture c)
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(c.Redis.GetConnectionString());
        var girdiler = await redis.GetDatabase().StreamRangeAsync(StreamKey);
        return girdiler.Select(g => (string?)g["payload"] ?? "").ToArray();
    }

    public const string QueueName = "aihub.logs";

    /// <summary>Kuyruktaki mesaj: gövde, mesaj kimliği ve ölü mesaja taşınma sebebi (varsa).</summary>
    public sealed record KuyrukMesaji(string Govde, string? MessageId, string? Sebep);

    /// <summary>
    /// Kuyrukta şu an bekleyen (hiçbir tüketiciye teslim edilmemiş) mesajlar. Mesajlar onaylanmadan alınır ve kanal
    /// kapanınca kuyruğa geri döner; kuyruk değişmez. Kuyruk yoksa boş döner.
    /// </summary>
    public static async Task<IReadOnlyList<KuyrukMesaji>> KuyrukIcerigiAsync(ContainerFixture c, string kuyruk = QueueName)
    {
        await using var baglanti = await c.RabbitMqBaglantisiAsync(CancellationToken.None);
        await using var kanal = await baglanti.CreateChannelAsync();
        try
        {
            await kanal.QueueDeclarePassiveAsync(kuyruk);
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
        {
            return [];
        }

        var mesajlar = new List<KuyrukMesaji>();
        while (await kanal.BasicGetAsync(kuyruk, autoAck: false) is { } mesaj)
        {
            var sebep = mesaj.BasicProperties.Headers?.TryGetValue("x-aihub-reason", out var deger) == true && deger is byte[] b
                ? Encoding.UTF8.GetString(b)
                : null;
            mesajlar.Add(new KuyrukMesaji(Encoding.UTF8.GetString(mesaj.Body.Span), mesaj.BasicProperties.MessageId, sebep));
        }

        await kanal.CloseAsync();
        return mesajlar;
    }

    /// <summary>Kuyrukta bekleyen (hazır) ve bir tüketicide onay bekleyen mesaj sayıları.</summary>
    public static async Task<(uint Hazir, uint Tuketici)> KuyrukSayilariAsync(ContainerFixture c, string kuyruk = QueueName)
    {
        await using var baglanti = await c.RabbitMqBaglantisiAsync(CancellationToken.None);
        await using var kanal = await baglanti.CreateChannelAsync();
        var durum = await kanal.QueueDeclarePassiveAsync(kuyruk);
        return (durum.MessageCount, durum.ConsumerCount);
    }

    /// <summary>
    /// Assert mesajı için kuyruğun o anki durumu: hazır mesaj ve tüketici sayısı. Seyrek düşen testlerde nedenin CI
    /// çıktısından okunabilmesi için (R-03).
    /// </summary>
    public static async Task<string> KuyrukDurumuAsync(ContainerFixture c, string kuyruk = QueueName)
    {
        try
        {
            var (hazir, tuketici) = await KuyrukSayilariAsync(c, kuyruk);
            return $"kuyruk {kuyruk}: hazır {hazir}, tüketici {tuketici}";
        }
        catch (Exception ex)
        {
            return $"kuyruk {kuyruk} okunamadı: {ex.GetType().Name}";
        }
    }

    /// <summary>Kuyruğa doğrudan, kalıcı ve onaylı yayın (yeniden teslim ve bozuk mesaj senaryoları için).</summary>
    public static Task KuyrugaYayinlaAsync(ContainerFixture c, byte[] govde, string? messageId = null, string kuyruk = QueueName) =>
        KuyrugaTopluYayinlaAsync(c, [(govde, messageId)], kuyruk);

    /// <summary>Çok sayıda mesajı tek bağlantı ve kanaldan, sırayla, kalıcı ve onaylı yayınlar (Spec 0021 parti testleri).</summary>
    public static async Task KuyrugaTopluYayinlaAsync(ContainerFixture c, IEnumerable<(byte[] Govde, string? MessageId)> mesajlar, string kuyruk = QueueName)
    {
        await using var baglanti = await c.RabbitMqBaglantisiAsync(CancellationToken.None);
        await using var kanal = await baglanti.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
        await kanal.QueueDeclareAsync(kuyruk, durable: true, exclusive: false, autoDelete: false);
        foreach (var (govde, messageId) in mesajlar)
        {
            await kanal.BasicPublishAsync("", kuyruk, mandatory: true,
                new BasicProperties { Persistent = true, MessageId = messageId, ContentType = "application/json" }, govde);
        }
    }

    /// <summary>Kuyruğu boşaltır; kuyruk yoksa bir şey yapmaz.</summary>
    public static async Task KuyruguTemizleAsync(ContainerFixture c, string kuyruk = QueueName)
    {
        await using var baglanti = await c.RabbitMqBaglantisiAsync(CancellationToken.None);
        await using var kanal = await baglanti.CreateChannelAsync();
        try
        {
            await kanal.QueuePurgeAsync(kuyruk);
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
        {
        }
    }

    public static async Task<bool> BekleAsync(Func<Task<bool>> kosul, TimeSpan sure)
    {
        var bitis = DateTime.UtcNow + sure;
        while (DateTime.UtcNow < bitis)
        {
            if (await kosul())
            {
                return true;
            }

            await Task.Delay(50);
        }

        return await kosul();
    }

    /// <summary>
    /// Host'u başlatır (migration'lar uygulanır), servis için anahtar ekler ve anahtarı taşıyan bir
    /// istemci döner.
    /// </summary>
    public static async Task<HttpClient> AnahtarliIstemciAsync(this AIHubFactory factory, ContainerFixture c, string servisAdi)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", await AnahtarEkleAsync(c, servisAdi));
        return client;
    }

    public static Task<HttpResponseMessage> GonderAsync(this HttpClient client, object govde) =>
        client.PostAsJsonAsync("/api/logs", govde);

    public static Task<HttpResponseMessage> GonderHamAsync(this HttpClient client, string json) =>
        client.PostAsync("/api/logs", new StringContent(json, Encoding.UTF8, "application/json"));

    public static Task<HttpResponseMessage> GonderBaytAsync(this HttpClient client, byte[] govde)
    {
        var icerik = new ByteArrayContent(govde);
        icerik.Headers.ContentType = new("application/json") { CharSet = "utf-8" };
        return client.PostAsync("/api/logs", icerik);
    }

    /// <summary>
    /// Aynı PostgreSQL container'ında boş bir veritabanı açar: kullanıcı tablosunun tümüne bakan testler
    /// (ilk yönetici, "son aktif kullanıcı") ortak veriyi bozmadan çalışır.
    /// </summary>
    public static async Task<string> BosVeritabaniAsync(ContainerFixture c, CancellationToken cancellationToken)
    {
        var ad = "bos_" + Guid.NewGuid().ToString("N")[..12];
        await using (var baglanti = new NpgsqlConnection(c.Postgres.GetConnectionString()))
        {
            await baglanti.OpenAsync(cancellationToken);
            await using var komut = new NpgsqlCommand($"CREATE DATABASE {ad}", baglanti);
            await komut.ExecuteNonQueryAsync(cancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(c.Postgres.GetConnectionString()) { Database = ad }.ConnectionString;
    }

    /// <summary>
    /// Panel kullanıcısının istemcisi: depodaki gerçek bir test kullanıcısına bağlı, geçerli bir oturum
    /// token'ı taşır (Spec 0004, ADR 0002).
    /// </summary>
    public static HttpClient PanelIstemcisi(this AIHubFactory factory, string? token = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token ?? TestToken.Create(factory.PanelKullanicisi()));
        return client;
    }

    /// <summary>
    /// Kaydı kuyruğu atlayarak doğrudan depoya yazar: alınma zamanı testin kontrolündedir (ör. "25 saat
    /// önce"). Kimlik, gerçek akıştaki gibi alınma zamanından türetilen GUID v7'dir.
    /// </summary>
    public static async Task<Guid> KayitEkleAsync(
        ContainerFixture c,
        string servisAdi,
        DateTimeOffset alinma,
        string level = "Error",
        string message = "m",
        string? exceptionType = null,
        string? stackTrace = null,
        string? metadataJson = null,
        DateTimeOffset? kaynakZamani = null)
    {
        var id = Guid.CreateVersion7(alinma);
        await using var ds = NpgsqlDataSource.Create(c.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand(
            "INSERT INTO log_entries (id, service_name, level, message, exception_type, stack_trace, metadata, occurred_at, received_at) " +
            "VALUES ($1, $2, $3, $4, $5, $6, CAST($7 AS jsonb), $8, $9)");
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(servisAdi);
        cmd.Parameters.AddWithValue(level);
        cmd.Parameters.AddWithValue(message);
        cmd.Parameters.AddWithValue((object?)exceptionType ?? DBNull.Value);
        cmd.Parameters.AddWithValue((object?)stackTrace ?? DBNull.Value);
        cmd.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text, (object?)metadataJson ?? DBNull.Value);
        cmd.Parameters.AddWithValue((object?)kaynakZamani?.ToUniversalTime() ?? DBNull.Value);
        cmd.Parameters.AddWithValue(alinma.ToUniversalTime());
        await cmd.ExecuteNonQueryAsync();
        return id;
    }
}
