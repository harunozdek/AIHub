using AIHub.Application.Abstractions;
using AIHub.Domain.Monitoring;

namespace AIHub.Application.LogSources;

/// <summary>
/// Log kaynakları ServiceName'e göre alfabetik (Spec 0017, UX). Ekleyen ve son anahtar işlemini yapan görünen
/// adlara çevrilir; aktarılan kayıtlar "Sistem" görünür (R-5, R-6).
/// </summary>
public sealed class ListLogSourcesHandler(ILogSourceRepository sources, IUserRepository users)
{
    public async Task<IReadOnlyList<LogSourceSummary>> HandleAsync(CancellationToken cancellationToken)
    {
        var all = await sources.ListAsync(cancellationToken);
        var names = (await users.ListAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.DisplayName);
        string? NameOf(Guid id) => id == SystemActor.Id ? SystemActor.DisplayName : names.GetValueOrDefault(id);

        return all
            .OrderBy(i => i.Source.ServiceName, StringComparer.Ordinal)
            .Select(i => new LogSourceSummary(
                i.Source.Id,
                i.Source.ServiceName,
                i.HasActiveKey,
                i.Source.CreatedAt,
                NameOf(i.Source.CreatedBy),
                i.Source.KeyAction,
                i.Source.KeyActionAt,
                NameOf(i.Source.KeyActionBy),
                i.Source.LastLogReceivedAt))
            .ToArray();
    }
}
