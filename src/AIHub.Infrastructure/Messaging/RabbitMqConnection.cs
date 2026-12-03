using AIHub.Infrastructure.Queue;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace AIHub.Infrastructure.Messaging;

/// <summary>
/// Yayıncının ve sağlık denetiminin paylaştığı tek RabbitMQ bağlantısı (Spec 0020). Bağlantı açılışta değil ilk
/// kullanımda kurulur: aracı kapalıyken backend açılır (R-6). Kopan bağlantı ya da kanal bir sonraki çağrıda
/// yeniden kurulur; aracı geri gelince backend yeniden başlatılmadan gönderim kabul edilir (R-5).
/// </summary>
internal sealed class RabbitMqConnection(IConnectionFactory factory, IOptions<IngestionOptions> options) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _publishChannel;
    private IChannel? _depthChannel;
    private volatile bool _disposed;

    /// <summary>Confirm izlemeli yayın kanalı; kuyruklar bildirilmiş olarak döner.</summary>
    public async Task<IChannel> GetPublishChannelAsync(CancellationToken cancellationToken)
    {
        var channel = Volatile.Read(ref _publishChannel);
        if (channel is { IsOpen: true })
        {
            return channel;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_publishChannel is { IsOpen: true })
            {
                return _publishChannel;
            }

            Discard(Interlocked.Exchange(ref _publishChannel, null));
            var connection = await OpenConnectionAsync(cancellationToken);
            var created = await connection.CreateChannelAsync(LogQueueTopology.ConfirmedChannel, cancellationToken);
            try
            {
                await LogQueueTopology.DeclareAsync(created, options.Value, cancellationToken);
            }
            catch
            {
                Discard(created);
                throw;
            }

            Volatile.Write(ref _publishChannel, created);
            return created;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Hata ya da zaman aşımı yaşayan kanalı bırakır; bir sonraki yayın yenisini açar. Askıdaki bir aracıda kapatma
    /// da askıda kalabileceği için kapatma beklenmez.
    /// </summary>
    public void Invalidate(IChannel? channel)
    {
        if (channel is not null && Interlocked.CompareExchange(ref _publishChannel, null, channel) == channel)
        {
            Discard(channel);
        }
    }

    /// <summary>
    /// Sağlık denetimi: aracıyla gerçek bir gidiş-dönüş (kanal açıp kapatma). Açık görünen ama yanıt vermeyen
    /// bağlantı da böylece yakalanır.
    /// </summary>
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        IConnection connection;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            connection = await OpenConnectionAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.CloseAsync(cancellationToken);
    }

    /// <summary>
    /// Kuyrukta bekleyen (henüz tüketiciye verilmemiş) mesaj sayısı (Spec 0021, R-5, E-1). Yayın kanalını meşgul
    /// etmesin diye ayrı, confirm'siz bir kanal kullanılır; kanal hata alırsa atılır, bir sonraki çağrı yenisini açar.
    /// </summary>
    public async Task<uint> GetQueueDepthAsync(string queue, CancellationToken cancellationToken)
    {
        IChannel channel;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_depthChannel is not { IsOpen: true })
            {
                Discard(Interlocked.Exchange(ref _depthChannel, null));
                var connection = await OpenConnectionAsync(cancellationToken);
                _depthChannel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            }

            channel = _depthChannel;
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            return (await channel.QueueDeclarePassiveAsync(queue, cancellationToken)).MessageCount;
        }
        catch
        {
            if (Interlocked.CompareExchange(ref _depthChannel, null, channel) == channel)
            {
                Discard(channel);
            }

            throw;
        }
    }

    private async Task<IConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        Discard(Interlocked.Exchange(ref _connection, null));
        var connection = await factory.CreateConnectionAsync(cancellationToken);
        _connection = connection;
        return connection;
    }

    private static void Discard(IAsyncDisposable? resource)
    {
        if (resource is null)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await resource.DisposeAsync();
            }
            catch (Exception)
            {
                // Kopmuş bir bağlantının kapatılması hata verebilir; kaynak artık kullanılmıyor.
            }
        });
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        IAsyncDisposable?[] resources = [Interlocked.Exchange(ref _publishChannel, null), Interlocked.Exchange(ref _depthChannel, null), Interlocked.Exchange(ref _connection, null)];
        foreach (var resource in resources)
        {
            if (resource is null)
            {
                continue;
            }

            try
            {
                await resource.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (Exception)
            {
                // Kapanışta aracı yanıt vermiyorsa beklenmez.
            }
        }
    }
}
