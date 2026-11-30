namespace AIHub.Application.Abstractions;

/// <summary>Yeni bir API anahtarı: ham değer yalnızca bir kez gösterilmek içindir, saklanan yalnızca hash'tir.</summary>
public sealed record NewApiKey(string Raw, byte[] Hash)
{
    /// <summary>Kayıt bir yere yazdırılırsa ham anahtar görünmesin (Spec 0017, R-2).</summary>
    public override string ToString() => "NewApiKey { Raw = ***, Hash = *** }";
}

public interface IApiKeyFactory
{
    NewApiKey Create();
}
