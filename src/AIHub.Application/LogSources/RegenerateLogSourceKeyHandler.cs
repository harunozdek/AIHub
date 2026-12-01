using AIHub.Application.Abstractions;
using AIHub.Domain.Common;

namespace AIHub.Application.LogSources;

public sealed record RegenerateLogSourceKeyCommand(Guid Id, Guid ActorId);

/// <summary>
/// "Anahtarı yenile" (Spec 0017, R-4, R-5, AC-5, AC-6, AC-8): o ServiceName'in bütün aktif anahtarları iptal
/// edilir ve tek yeni anahtar üretilir; ikisi tek işlemdedir. Yeni anahtar yalnızca bu sonuçta bir kez döner.
/// </summary>
public sealed class RegenerateLogSourceKeyHandler(ILogSourceRepository sources, IApiKeyFactory keys, IClock clock)
{
    public async Task<Result<IssuedLogSourceKey>> HandleAsync(RegenerateLogSourceKeyCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var key = keys.Create();
        string? serviceName = null;
        var found = await sources.ReplaceKeyAsync(
            command.Id,
            key.Hash,
            now,
            source =>
            {
                source.KeyGenerated(command.ActorId, now);
                serviceName = source.ServiceName;
            },
            cancellationToken);

        return found
            ? Result<IssuedLogSourceKey>.Success(new IssuedLogSourceKey(command.Id, serviceName!, key.Raw))
            : Result<IssuedLogSourceKey>.Failure(LogSourceErrors.NotFound);
    }
}
