using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using Slopia.Core.Protocol;
using Slopia.Server.World;

namespace Slopia.Server.Networking;

/// <summary>
/// Gerencia sessões WebSocket conectadas e despacha mensagens geradas pelo tick loop autoritativo.
/// </summary>
public sealed class WebSocketSessionManager
{
    private readonly ConcurrentDictionary<string, WebSocketSession> _sessions = new(StringComparer.Ordinal);
    private readonly WorldSimulation _world;
    private readonly ILogger<WebSocketSessionManager> _logger;

    public WebSocketSessionManager(WorldSimulation world, ILogger<WebSocketSessionManager> logger)
    {
        _world = world;
        _logger = logger;
    }

    public async Task HandleConnectionAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        string? playerId = null;
        WebSocketSession? session = null;

        try
        {
            // Aguarda primeira mensagem de LoginIntent (timeout de 10s)
            using var loginCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            loginCts.CancelAfter(TimeSpan.FromSeconds(10));

            var initialJson = await ReceiveTextMessageAsync(socket, loginCts.Token);
            if (initialJson is null)
                return;

            var initialMsg = ProtocolSerializer.DeserializeClient(initialJson);
            if (initialMsg is not LoginIntent login)
            {
                await SendDirectAsync(socket, ProtocolSerializer.SerializeServer(new ErrorMessage("Envie usuario e senha para entrar.")), cancellationToken);
                return;
            }

            var (player, initialOutbox, authError, replacedExisting) = _world.TryAuthenticateAndConnectPlayer(
                login.PlayerName,
                login.Password,
                login.SpecializedClassId,
                login.Appearance);

            if (player is null)
            {
                await SendDirectAsync(socket, ProtocolSerializer.SerializeServer(new ErrorMessage(authError ?? "Falha na autenticacao.")), cancellationToken);
                return;
            }

            playerId = player.Record.Id;
            session = new WebSocketSession(playerId, socket);

            if (replacedExisting && _sessions.TryGetValue(playerId, out var oldSession))
            {
                _sessions[playerId] = session;
                await oldSession.SendAsync(ProtocolSerializer.SerializeServer(new ErrorMessage("Sua conta foi conectada em outro cliente.")), CancellationToken.None);
                await oldSession.CloseAsync("Sessao transferida para outro cliente");
            }
            else
            {
                _sessions[playerId] = session;
            }

            _logger.LogInformation("Jogador autenticado: {Name} ({Id})", player.Record.Name, playerId);

            await DispatchOutboxAsync(initialOutbox, cancellationToken);

            // Loop de recebimento de intenções do cliente
            while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                var json = await ReceiveTextMessageAsync(socket, cancellationToken);
                if (json is null)
                    break;

                try
                {
                    var cmd = ProtocolSerializer.DeserializeClient(json);
                    if (cmd is not null)
                    {
                        _world.EnqueueCommand(playerId, cmd);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Mensagem inválida recebida de {PlayerId}", playerId);
                    await session.SendAsync(ProtocolSerializer.SerializeServer(new ErrorMessage("Comando inválido.")), cancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Encerramento normal
        }
        catch (WebSocketException ex)
        {
            _logger.LogDebug(ex, "Conexão WebSocket encerrada para {PlayerId}", playerId ?? "desconhecido");
        }
        finally
        {
            // Só desconecta o personagem do mundo se esta ainda for a sessão ativa (não substituída por outro cliente!)
            if (playerId is not null && session is not null &&
                _sessions.TryGetValue(playerId, out var current) && ReferenceEquals(current, session))
            {
                _sessions.TryRemove(new KeyValuePair<string, WebSocketSession>(playerId, session));
                var disconnectOutbox = _world.DisconnectPlayer(playerId);
                await DispatchOutboxAsync(disconnectOutbox, CancellationToken.None);
                _logger.LogInformation("Jogador desconectado: {Id}", playerId);
            }

            if (socket.State == WebSocketState.Open)
            {
                try
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Encerrando", CancellationToken.None);
                }
                catch
                {
                    // Ignorar erro ao fechar socket já encerrado
                }
            }
        }
    }

    private static async Task SendDirectAsync(WebSocket socket, string json, CancellationToken ct)
    {
        if (socket.State != WebSocketState.Open) return;
        var bytes = Encoding.UTF8.GetBytes(json);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
    }

    public async Task DispatchOutboxAsync(List<OutboundMessage> outbox, CancellationToken cancellationToken)
    {
        if (outbox.Count == 0)
            return;

        foreach (var item in outbox)
        {
            if (!_sessions.TryGetValue(item.PlayerId, out var session))
                continue;

            var json = ProtocolSerializer.SerializeServer(item.Message);
            await session.SendAsync(json, cancellationToken);
        }
    }

    private static async Task<string?> ReceiveTextMessageAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var ms = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;

            ms.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
                return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    private sealed class WebSocketSession(string playerId, WebSocket socket)
    {
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        public string PlayerId { get; } = playerId;

        public async Task SendAsync(string json, CancellationToken cancellationToken)
        {
            if (socket.State != WebSocketState.Open)
                return;

            var bytes = Encoding.UTF8.GetBytes(json);
            await _sendLock.WaitAsync(cancellationToken);
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
                }
            }
            catch
            {
                // Ignora envio em socket fechado abruptamente
            }
            finally
            {
                _sendLock.Release();
            }
        }
        public async Task CloseAsync(string reason)
        {
            await _sendLock.WaitAsync();
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, reason, CancellationToken.None);
                }
            }
            catch
            {
                // Ignora erro ao encerrar socket substituído
            }
            finally
            {
                _sendLock.Release();
            }
        }
    }
}
