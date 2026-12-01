using System.Security.Cryptography;
using AIHub.Application.Abstractions;
using AIHub.Infrastructure.Persistence;

namespace AIHub.Infrastructure.Security;

/// <summary>
/// <c>aih_</c> + 24 rastgele baytın küçük harf hex'i (192 bit). Önek, anahtar bir log içeriğine düşerse
/// <c>SensitiveDataMasker</c>'ın API anahtarı deseniyle maskelenmesini sağlar (Spec 0017, R-2).
/// </summary>
internal sealed class ApiKeyFactory : IApiKeyFactory
{
    public const string Prefix = "aih_";

    public NewApiKey Create()
    {
        var raw = Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        return new NewApiKey(raw, ApiKeyHasher.Hash(raw));
    }
}
