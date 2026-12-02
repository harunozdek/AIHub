using AIHub.Application.LogSources;

namespace AIHub.Application.Tests.LogSources;

// Spec 0018: kullanım tamponu. Anahtar başına tek satır; ilk ve son zaman korunur; boşaltılamayan kullanım geri
// konunca bu arada gelenle birleşir.
public sealed class KeyUsageBufferTestleri
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Ayni_anahtarin_kullanimlari_tek_satirda_ilk_ve_son_zamanla_birlesir()
    {
        var tampon = new KeyUsageBuffer();
        var anahtar = Guid.CreateVersion7();
        tampon.Record(anahtar, "odeme", T0.AddSeconds(5));
        tampon.Record(anahtar, "odeme", T0);
        tampon.Record(anahtar, "odeme", T0.AddSeconds(9));

        var kullanim = Assert.Single(tampon.TakeAll());
        Assert.Equal(anahtar, kullanim.KeyId);
        Assert.Equal("odeme", kullanim.ServiceName);
        Assert.Equal(T0, kullanim.FirstAt);
        Assert.Equal(T0.AddSeconds(9), kullanim.LastAt);
    }

    [Fact]
    public void TakeAll_tamponu_bosaltir_farkli_anahtarlar_ayri_satirdir()
    {
        var tampon = new KeyUsageBuffer();
        Assert.True(tampon.IsEmpty);
        tampon.Record(Guid.CreateVersion7(), "a", T0);
        tampon.Record(Guid.CreateVersion7(), "b", T0);
        Assert.False(tampon.IsEmpty);

        Assert.Equal(2, tampon.TakeAll().Count);
        Assert.True(tampon.IsEmpty);
        Assert.Empty(tampon.TakeAll());
    }

    [Fact]
    public void Geri_konan_kullanim_bu_arada_gelenle_birlesir_ve_bilgi_kaybolmaz()
    {
        var tampon = new KeyUsageBuffer();
        var anahtar = Guid.CreateVersion7();
        tampon.Record(anahtar, "odeme", T0);
        var alinan = tampon.TakeAll();
        tampon.Record(anahtar, "odeme", T0.AddSeconds(30));

        tampon.PutBack(alinan);

        var kullanim = Assert.Single(tampon.TakeAll());
        Assert.Equal(T0, kullanim.FirstAt);
        Assert.Equal(T0.AddSeconds(30), kullanim.LastAt);
    }

    [Fact]
    public void Ayni_anda_kaydedilen_kullanimlar_kaybolmaz()
    {
        var tampon = new KeyUsageBuffer();
        var anahtarlar = Enumerable.Range(0, 20).Select(_ => Guid.CreateVersion7()).ToArray();

        Parallel.For(0, 2_000, i => tampon.Record(anahtarlar[i % anahtarlar.Length], "s", T0.AddMilliseconds(i)));

        var hepsi = tampon.TakeAll();
        Assert.Equal(20, hepsi.Count);
        Assert.All(hepsi, k => Assert.Equal(T0.AddMilliseconds(1_980 + Array.IndexOf(anahtarlar, k.KeyId)), k.LastAt));
    }
}
