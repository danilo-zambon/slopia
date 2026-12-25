using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading.Channels;
using Slopia.Contracts;

namespace Slopia.Client.Network;

/// <summary>
/// Cliente TCP assíncrono não-bloqueante com TCP_NODELAY para o loop de 60 FPS do MonoGame.
/// Suporta latência RTT simulada preservando estritamente a ordem FIFO dos pacotes TCP.
/// </summary>
public sealed class TcpGameClient : IAsyncDisposable
{
    private readonly ConcurrentQueue<IWirePacket> _incoming = new();
    private readonly Channel<(long DeliverAtTimestamp, IWirePacket Packet)> _delayedInbound =
        Channel.CreateUnbounded<(long, IWirePacket)>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private readonly Channel<(long SendAtTimestamp, byte[] Frame)> _delayedOutbound =
        Channel.CreateUnbounded<(long, byte[])>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private CancellationTokenSource? _cts;
    private Task? _readTask;
    private Task? _inboundDelayTask;
    private Task? _outboundDelayTask;
    private volatile bool _connected;

    public bool IsConnected => _connected && _tcp?.Connected == true;

    /// <summary>
    /// Latência RTT simulada opcional (ex.: 150 ms = 75 ms envio + 75 ms recepção) mantendo ordem FIFO.
    /// </summary>
    public int SimulatedRoundTripLatencyMs { get; set; }

    public async Task ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        await DisconnectAsync();

        var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync(host, port, ct);

        _tcp = tcp;
        _stream = tcp.GetStream();
        _connected = true;
        _cts = new CancellationTokenSource();
        _readTask = Task.Run(() => ReadLoopAsync(_stream, _cts.Token));
        _inboundDelayTask = Task.Run(() => DrainDelayedInboundLoopAsync(_cts.Token));
        _outboundDelayTask = Task.Run(() => DrainDelayedOutboundLoopAsync(_stream, _cts.Token));
    }

    public bool TryDequeuePacket(out IWirePacket? packet) => _incoming.TryDequeue(out packet);

    public async Task SendAsync(IWirePacket packet, CancellationToken ct = default)
    {
        var stream = _stream;
        if (stream is null || _tcp?.Connected != true)
            return;

        var frame = PacketCodec.Encode(packet);
        var halfRtt = SimulatedRoundTripLatencyMs / 2;
        if (halfRtt > 0)
        {
            var due = Stopwatch.GetTimestamp() + (long)(halfRtt * (Stopwatch.Frequency / 1000.0));
            _delayedOutbound.Writer.TryWrite((due, frame));
            return;
        }

        await WriteRawFrameAsync(stream, frame, ct);
    }

    private async Task WriteRawFrameAsync(NetworkStream stream, byte[] frame, CancellationToken ct)
    {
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

    private async Task DrainDelayedOutboundLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        try
        {
            await foreach (var (sendAt, frame) in _delayedOutbound.Reader.ReadAllAsync(ct))
            {
                var remainingTicks = sendAt - Stopwatch.GetTimestamp();
                if (remainingTicks > 0)
                {
                    var ms = (int)Math.Ceiling(remainingTicks * 1000.0 / Stopwatch.Frequency);
                    if (ms > 0)
                        await Task.Delay(ms, ct);
                }
                await WriteRawFrameAsync(stream, frame, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task DrainDelayedInboundLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var (deliverAt, pkt) in _delayedInbound.Reader.ReadAllAsync(ct))
            {
                var remainingTicks = deliverAt - Stopwatch.GetTimestamp();
                if (remainingTicks > 0)
                {
                    var ms = (int)Math.Ceiling(remainingTicks * 1000.0 / Stopwatch.Frequency);
                    if (ms > 0)
                        await Task.Delay(ms, ct);
                }
                _incoming.Enqueue(pkt);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task ReadLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        const int maxFrameBytes = PacketCodec.HeaderSize + PacketCodec.MaxPayloadBytes;
        var buffer = new byte[64 * 1024];
        var filled = 0;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                while (TryPeekOrGrow(ref buffer, filled, maxFrameBytes, out var frameBytes))
                {
                    var decoded = PacketCodec.DecodeFrame(buffer.AsSpan(0, frameBytes));
                    var halfRtt = SimulatedRoundTripLatencyMs / 2;
                    if (halfRtt > 0)
                    {
                        var due = Stopwatch.GetTimestamp() + (long)(halfRtt * (Stopwatch.Frequency / 1000.0));
                        _delayedInbound.Writer.TryWrite((due, decoded));
                    }
                    else
                    {
                        _incoming.Enqueue(decoded);
                    }

                    var rem = filled - frameBytes;
                    if (rem > 0)
                        buffer.AsSpan(frameBytes, rem).CopyTo(buffer);
                    filled = rem;
                }

                if (filled == buffer.Length)
                {
                    if (buffer.Length >= maxFrameBytes)
                        break;
                    Array.Resize(ref buffer, Math.Min(maxFrameBytes, buffer.Length * 2));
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
        finally
        {
            _connected = false;
        }
    }

    private static bool TryPeekOrGrow(ref byte[] buffer, int filled, int maxFrameBytes, out int frameBytes)
    {
        if (filled < PacketCodec.HeaderSize)
        {
            frameBytes = 0;
            return false;
        }

        if (PacketCodec.TryPeekFrameLength(buffer.AsSpan(0, filled), out frameBytes))
            return true;

        if (frameBytes > buffer.Length && frameBytes <= maxFrameBytes)
            Array.Resize(ref buffer, Math.Min(maxFrameBytes, Math.Max(frameBytes, buffer.Length * 2)));

        return false;
    }

    public async Task DisconnectAsync()
    {
        _connected = false;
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
        if (_inboundDelayTask is not null)
        {
            try { await _inboundDelayTask.WaitAsync(TimeSpan.FromMilliseconds(250)); } catch { }
            _inboundDelayTask = null;
        }
        if (_outboundDelayTask is not null)
        {
            try { await _outboundDelayTask.WaitAsync(TimeSpan.FromMilliseconds(250)); } catch { }
            _outboundDelayTask = null;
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
