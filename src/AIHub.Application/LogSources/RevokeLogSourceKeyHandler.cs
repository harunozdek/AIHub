using AIHub.Application.Abstractions;
using AIHub.Domain.Common;

namespace AIHub.Application.LogSources;

public sealed record RevokeLogSourceKeyCommand(Guid Id, Guid ActorId);

/// <summary>
/// "Anahtarı iptal et" (Spec 0017, R-4, R-5, AC-6, AC-8): o ServiceName'in bütün aktif anahtarları iptal edilir;
/// kaynağın aktif anahtarı kalmaz. İptal anında etkilidir: log kabulü anahtarı her istekte depodan okur.
/// </summary>
public sealed class RevokeLogSourceKeyHandler(ILogSourceRepository sources, IClock clock)
{
    public async Task<Result<bool>> HandleAsync(RevokeLogSourceKeyCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var found = await sources.ReplaceKeyAsync(command.Id, null, now, source => source.KeyRevoked(command.ActorId, now), cancellationToken);
        return found ? Result<bool>.Success(true) : Result<bool>.Failure(LogSourceErrors.NotFound);
    }
}
