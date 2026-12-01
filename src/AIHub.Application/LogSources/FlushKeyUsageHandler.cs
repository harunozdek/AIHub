using AIHub.Application.Abstractions;
using AIHub.Application.Ingestion;
using AIHub.Domain.Logs;
using AIHub.Domain.LogSources;
using AIHub.Domain.Monitoring;

namespace AIHub.Application.LogSources;

/// <summary>
/// Kullanım tamponunu boşaltır (Spec 0018). İlk kez kullanılan anahtar için bağlantı kaydını normal ingestion yoluyla
/// yazar: maskeleme ve doğrulama diğer kayıtlarla aynıdır, kayıt Loglar ekranında görünür (R-1). Boşaltılamayan kullanım
/// tampona geri konur ve bir sonraki boşaltmada yeniden denenir.
/// </summary>
public sealed class FlushKeyUsageHandler(KeyUsageBuffer buffer, IKeyUsageStore store, IngestLogHandler ingest)
{
    /// <returns>Tampon boşaldıysa ya da zaten boşsa <c>true</c>.</returns>
    public async Task<bool> HandleAsync(CancellationToken cancellationToken)
    {
        var batch = buffer.TakeAll();
        if (batch.Count == 0)
        {
            return true;
        }

        var stored = false;
        try
        {
            stored = await store.RecordAsync(batch, WriteConnectionLogAsync, cancellationToken);
            return stored;
        }
        finally
        {
            if (!stored)
            {
                buffer.PutBack(batch);
            }
        }
    }

    private async Task<bool> WriteConnectionLogAsync(string serviceName, CancellationToken cancellationToken)
    {
        var command = new IngestLogCommand(
            SystemActor.ApiServiceName,
            LogLevel.Info,
            ConnectionMessage.For(serviceName),
            ExceptionType: null,
            StackTrace: null,
            Metadata: null,
            OccurredAt: null);
        return (await ingest.HandleAsync(command, cancellationToken)).IsSuccess;
    }
}
