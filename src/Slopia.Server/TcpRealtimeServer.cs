using System.Net;
using System.Net.Sockets;
using Slopia.Contracts;

namespace Slopia.Server;

/// <summary>
/// Transporte TCP com TCP_NODELAY habilitado (latência mínima para passos em grid estilo Tibia).
/// </summary>
public sealed class TcpRealtimeServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly AuthoritativeWorldLoop _worldLoop;
    private readonly CancellationTokenSource _cts = new();

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public TcpRealtimeServer(IPAddress bindAddress, int port, AuthoritativeWorldLoop worldLoop)
    {
        _worldLoop = worldLoop;
        _listener = new TcpListener(bindAddress, port);
        _listener.Server.NoDelay = true;
    }

    public void Start() => _listener.Start();

    public async Task AcceptSingleHandshakeStepAsync(CancellationToken ct = default)
    {
        using var client = await _listener.AcceptTcpClientAsync(ct);
        client.NoDelay = true;
        await using var stream = client.GetStream();

        var buffer = new byte[4096];
        var filled = 0;

        while (!PacketCodec.TryPeekFrameLength(buffer.AsSpan(0, filled), out var frameBytes))
        {
            var read = await stream.ReadAsync(buffer.AsMemory(filled, buffer.Length - filled), ct);
            if (read == 0)
                return;
            filled += read;
            if (PacketCodec.TryPeekFrameLength(buffer.AsSpan(0, filled), out frameBytes))
            {
                var incoming = PacketCodec.DecodeFrame(buffer.AsSpan(0, frameBytes));
                if (incoming is PingPacket ping)
                {
                    var pongBytes = PacketCodec.Encode(new PongPacket(ping.ClientTimestampMs, _worldLoop.CurrentTick));
                    await stream.WriteAsync(pongBytes, ct);
                }
                return;
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        _cts.Dispose();
        return ValueTask.CompletedTask;
    }
}
