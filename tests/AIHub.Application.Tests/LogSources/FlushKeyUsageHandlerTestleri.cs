using AIHub.Application.Abstractions;
using AIHub.Application.Ingestion;
using AIHub.Application.LogSources;
using AIHub.Domain.Logs;

namespace AIHub.Application.Tests.LogSources;

// Spec 0018, R-1 ve R-3 (AC-1, AC-5'in mantığı): bağlantı kaydı yalnızca ilk kez işaretlenen anahtar için, AIHub.Api
// adına, Info seviyesinde ve sabit mesajla yazılır; boşaltma başarısızsa kullanım kaybolmaz.
public sealed class FlushKeyUsageHandlerTestleri
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Gerçek deponun sözleşmesini taklit eder: ilk kullanımı bir kez işaretler, kayıt yazılamazsa işaretlemez.</summary>
    private sealed class SahteKullanimDeposu : IKeyUsageStore
    {
        public HashSet<Guid> Kullanilmis { get; } = [];

        public Dictionary<string, DateTimeOffset> SonAlinma { get; } = [];

        public bool Erisilemez { get; set; }

        public async Task<bool> RecordAsync(
            IReadOnlyCollection<KeyUsage> usages,
            Func<string, CancellationToken, Task<bool>> writeConnectionLog,
            CancellationToken cancellationToken)
        {
            if (Erisilemez)
            {
                return false;
            }

            var yeni = usages.Where(u => !Kullanilmis.Contains(u.KeyId)).ToList();
            foreach (var u in yeni)
            {
                if (!await writeConnectionLog(u.ServiceName, cancellationToken))
                {
                    return false;
                }
            }

            foreach (var u in yeni)
            {
                Kullanilmis.Add(u.KeyId);
            }

            foreach (var u in usages)
            {
                SonAlinma[u.ServiceName] = SonAlinma.TryGetValue(u.ServiceName, out var once) && once > u.LastAt ? once : u.LastAt;
            }

            return true;
        }
    }

    private readonly KeyUsageBuffer _tampon = new();
    private readonly SahteKullanimDeposu _depo = new();
    private readonly FakeLogQueue _kuyruk = new();

    private FlushKeyUsageHandler Isleyici() => new(_tampon, _depo, new IngestLogHandler(_kuyruk, new FakeClock(T0)));

    [Fact]
    public async Task Ilk_kullanimda_AIHub_Api_adina_Info_baglanti_kaydi_yazilir_sonraki_kullanimlarda_yazilmaz()
    {
        var anahtar = Guid.CreateVersion7();
        _tampon.Record(anahtar, "odeme-servisi", T0);
        Assert.True(await Isleyici().HandleAsync(CancellationToken.None));

        var kayit = Assert.Single(_kuyruk.Enqueued);
        Assert.Equal("AIHub.Api", kayit.ServiceName);
        Assert.Equal(LogLevel.Info, kayit.Level);
        Assert.Equal("odeme-servisi uygulaması API anahtarıyla bağlandı.", kayit.Message);

        _tampon.Record(anahtar, "odeme-servisi", T0.AddSeconds(10));
        Assert.True(await Isleyici().HandleAsync(CancellationToken.None));
        _tampon.Record(anahtar, "odeme-servisi", T0.AddSeconds(20));
        Assert.True(await Isleyici().HandleAsync(CancellationToken.None));

        Assert.Single(_kuyruk.Enqueued);
        Assert.Equal(T0.AddSeconds(20), _depo.SonAlinma["odeme-servisi"]);
    }

    [Fact]
    public async Task Bos_tamponda_depoya_gidilmez()
    {
        _depo.Erisilemez = true;

        Assert.True(await Isleyici().HandleAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Depo_erisilemezse_kullanim_tamponda_kalir_ve_sonraki_bosaltmada_yazilir()
    {
        var anahtar = Guid.CreateVersion7();
        _tampon.Record(anahtar, "stok", T0);
        _depo.Erisilemez = true;

        Assert.False(await Isleyici().HandleAsync(CancellationToken.None));
        Assert.Empty(_kuyruk.Enqueued);

        _depo.Erisilemez = false;
        Assert.True(await Isleyici().HandleAsync(CancellationToken.None));
        Assert.Single(_kuyruk.Enqueued);
        Assert.Equal(T0, _depo.SonAlinma["stok"]);
    }

    [Fact]
    public async Task Kuyruk_yazilamazsa_anahtar_isaretlenmez_kayit_sonraki_bosaltmada_bir_kez_yazilir()
    {
        var anahtar = Guid.CreateVersion7();
        _tampon.Record(anahtar, "stok", T0);
        _kuyruk.Unavailable = true;

        Assert.False(await Isleyici().HandleAsync(CancellationToken.None));
        Assert.DoesNotContain(anahtar, _depo.Kullanilmis);

        _kuyruk.Unavailable = false;
        Assert.True(await Isleyici().HandleAsync(CancellationToken.None));
        Assert.Single(_kuyruk.Enqueued);
        Assert.Contains(anahtar, _depo.Kullanilmis);
    }
}
