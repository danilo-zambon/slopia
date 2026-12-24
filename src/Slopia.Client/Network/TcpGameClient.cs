using System.Collections.Concurrent;
using System.Net.Sockets;
using Slopia.Contracts;

namespace Slopia.Client.Network;

/// <summary>
/// Cliente TCP assíncrono não-bloqueante com TCP_NODELAY para o loop de 60 FPS do MonoGame.
/// </summary>
public sealed class TcpGameClient : IAsyncDisposable
{
    private readonly ConcurrentQueue<IWirePacket> _incoming = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private CancellationTokenSource? _cts;
    private Task? _readTask;

    public bool IsConnected => _tcp?.Connected == true;

    public async Task ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        await DisconnectAsync();

        var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync(host, port, ct);

        _tcp = tcp;
        _stream = tcp.GetStream();
        _cts = new CancellationTokenSource();
        _readTask = Task.Run(() => ReadLoopAsync(_stream, _cts.Token));
    }

    public bool TryDequeuePacket(out IWirePacket? packet) => _incoming.TryDequeue(out packet);

    public async Task SendAsync(IWirePacket packet, CancellationToken ct = default)
    {
        var stream = _stream;
        if (stream is null || _tcp?.Connected != true)
            return;

        var frame = PacketCodec.Encode(packet);
        await _sendLock.WaitAsync(ct);
        try
        {
            await stream.WriteAsync(frame, ct);
        }
        catch
        {
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task ReadLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        var filled = 0;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                while (PacketCodec.TryPeekFrameLength(buffer.AsSpan(0, filled), out var frameBytes))
                {
                    var decoded = PacketCodec.DecodeFrame(buffer.AsSpan(0, frameBytes));
                    _incoming.Enqueue(decoded);

                    var rem = filled - frameBytes;
                    if (rem > 0)
                        buffer.AsSpan(frameBytes, rem).CopyTo(buffer);
                    filled = rem;
                }

                var read = await stream.ReadAsync(buffer.AsMemory(filled, buffer.Length - filled), ct);
                if (read == 0)
                    break;
                filled += read;
            }
        }
        catch
        {
        }
    }

    public async Task DisconnectAsync()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync();
            _cts.Dispose();
            _cts = null;
        }

        if (_readTask is not null)
        {
            try { await _readTask.WaitAsync(TimeSpan.FromMilliseconds(250)); } catch { }
            _readTask = null;
        }

        _stream?.Dispose();
        _stream = null;
        _tcp?.Dispose();
        _tcp = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _sendLock.Dispose();
    }
}
