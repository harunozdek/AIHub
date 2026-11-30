using AIHub.Application.Abstractions;
using AIHub.Domain.Common;
using AIHub.Domain.LogSources;

namespace AIHub.Application.LogSources;

public sealed record AddLogSourceCommand(string? ServiceName, Guid ActorId);

/// <summary>
/// Log kaynağı ekler ve ona özgü anahtarı üretir (Spec 0017, R-1, R-2, AC-2, AC-3). Reddedilen eklemede
/// anahtar saklanmaz; ham anahtar yalnızca başarı sonucunda bir kez döner.
/// </summary>
public sealed class AddLogSourceHandler(ILogSourceRepository sources, IApiKeyFactory keys, IClock clock)
{
    public async Task<Result<IssuedLogSourceKey>> HandleAsync(AddLogSourceCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var created = LogSource.Create(Guid.CreateVersion7(now), command.ServiceName, now, command.ActorId);
        if (!created.IsSuccess)
        {
            return Result<IssuedLogSourceKey>.Failure(created.Errors);
        }

        var source = created.Value;
        var key = keys.Create();
        return await sources.AddWithKeyAsync(source, key.Hash, cancellationToken) == AddLogSourceOutcome.Added
            ? Result<IssuedLogSourceKey>.Success(new IssuedLogSourceKey(source.Id, source.ServiceName, key.Raw))
            : Result<IssuedLogSourceKey>.Failure(LogSourceErrors.ServiceNameTaken);
    }
}
