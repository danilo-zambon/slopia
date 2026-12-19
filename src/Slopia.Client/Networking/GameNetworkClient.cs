using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using Slopia.Client.Services;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.Networking;

public sealed record UiLogEntry(string Category, string Text);

public sealed record ClientStateSnapshot(
    WelcomeMessage? Welcome,
    WorldSnapshotMessage? World,
    CharacterSheetMessage? Sheet,
    BattleStateMessage? Battle,
    PartyStateDto? Party,
    PartyInviteDto? PendingPartyInvite,
    TradeSessionDto? ActiveTrade,
    string? PendingTradeFromId,
    string? PendingTradeFromName,
    DuelInviteMessage? PendingDuelInvite,
    NpcDialogStateDto? ActiveNpcDialog,
    int NpcDialogVersion,
    WorldEventSummaryDto? ActiveWorldEvent,
    InstanceStateMessage? InstanceState,
    List<RaidProgressDto> RaidProgress,
    DeathStateDto? PendingDeath,
    List<WaystoneDto> DiscoveredWaystones,
    bool NearWaystone,
    int WaystoneOpenVersion,
    AwakeningProgressMessage? LatestAwakening = null,
    GrimoireInspectMessage? InspectedGrimoire = null,
    FieldEffectEventMessage? LatestFieldEffect = null,
    WorldMapStateMessage? WorldMap = null,
    DepotStateMessage? DepotState = null,
    ForgeStateMessage? ForgeState = null,
    JournalAndBountiesMessage? JournalState = null,
    BestiaryStateMessage? BestiaryState = null,
    GuildStateMessage? GuildState = null,
    RankingStateMessage? RankingState = null,
    string? NpcStreamingNpcId = null,
    string? NpcStreamingText = null);

/// <summary>
/// Cliente WebSocket assíncrono desacoplado do loop gráfico do SadConsole.
/// </summary>
public sealed class GameNetworkClient : IAsyncDisposable
{
    private readonly object _stateLock = new();
    private Channel<ClientMessage> _outbound = Channel.CreateUnbounded<ClientMessage>();
    private readonly ConcurrentQueue<UiLogEntry> _logs = new();
    private readonly ConcurrentQueue<SpeechBubbleMessage> _speechBubbles = new();

    private ClientWebSocket? _socket;
    private CancellationTokenSource? _cts;
    private Task? _networkTask;
    private string _activeServerUrl = string.Empty;
    private string _activeUsername = string.Empty;
    private int _cachedVpOriginX;
    private int _cachedVpOriginY;
    private int _cachedVpZ = int.MinValue;
    private string[]? _cachedVpTileRows;
    private string[]? _cachedVpBiomeRows;
    private string[]? _cachedVpBelowTileRows;

    public Action<string, string>? OnAuthenticated { get; set; }

    public bool IsConnected { get; private set; }
    public bool IsConnecting { get; private set; }
    public string StatusText { get; private set; } = "Desconectado";

    public WelcomeMessage? Welcome { get; private set; }
    public WorldSnapshotMessage? LatestWorld { get; private set; }
    public CharacterSheetMessage? CharacterSheet { get; private set; }
    public BattleStateMessage? ActiveBattle { get; private set; }
    public PartyStateDto? Party { get; private set; }
    public PartyInviteDto? PendingPartyInvite { get; private set; }
    public TradeSessionDto? ActiveTrade { get; private set; }
    public string? PendingTradeFromId { get; private set; }
    public string? PendingTradeFromName { get; private set; }
    public DuelInviteMessage? PendingDuelInvite { get; private set; }
    public NpcDialogStateDto? ActiveNpcDialog { get; private set; }
    public int NpcDialogVersion { get; private set; }
    public WorldEventSummaryDto? ActiveWorldEvent { get; private set; }
    public InstanceStateMessage? InstanceState { get; private set; }
    public List<RaidProgressDto> RaidProgress { get; private set; } = [];
    public DeathStateDto? PendingDeath { get; private set; }
    public List<WaystoneDto> DiscoveredWaystones { get; private set; } = [];
    public bool NearWaystone { get; private set; }
    public int WaystoneOpenVersion { get; private set; }
    public AwakeningProgressMessage? LatestAwakening { get; private set; }
    public GrimoireInspectMessage? InspectedGrimoire { get; private set; }
    public FieldEffectEventMessage? LatestFieldEffect { get; private set; }
    public WorldMapStateMessage? WorldMap { get; private set; }
    public DepotStateMessage? DepotState { get; private set; }
    public ForgeStateMessage? ForgeState { get; private set; }
    public JournalAndBountiesMessage? JournalState { get; private set; }
    public BestiaryStateMessage? BestiaryState { get; private set; }
    public GuildStateMessage? GuildState { get; private set; }
    public RankingStateMessage? RankingState { get; private set; }
    public string? NpcStreamingNpcId { get; private set; }
    public string? NpcStreamingText { get; private set; }

    public void DismissAwakening() { lock (_stateLock) LatestAwakening = null; }
    public void ClearInspectedGrimoire() { lock (_stateLock) InspectedGrimoire = null; }

    public void Connect(string serverUrl, string playerName, string password, string? specializedClassId = null, CharacterAppearanceDto? appearance = null)
    {
        if (IsConnecting || IsConnected)
            return;

        var normalizedUrl = ServerHistoryStore.NormalizeServerUrl(serverUrl);
        _activeServerUrl = normalizedUrl;
        _activeUsername = playerName.Trim();
        _outbound = Channel.CreateUnbounded<ClientMessage>();
        IsConnecting = true;
        StatusText = $"Conectando a {normalizedUrl}...";
        _cts = new CancellationTokenSource();
        _networkTask = Task.Run(() => RunNetworkLoopAsync(normalizedUrl, _activeUsername, password, specializedClassId, appearance, _cts.Token));
    }

    /// <summary>
    /// Desconecta de forma limpa do servidor e limpa o estado local para permitir trocar de personagem!
    /// </summary>
    public void Disconnect(string? statusTextOverride = null)
    {
        var cts = _cts;
        _cts = null;
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // Ignorar erro de cancelamento
            }
        }

        IsConnecting = false;
        IsConnected = false;
        StatusText = statusTextOverride ?? "Desconectado — escolha ou crie outro personagem.";

        lock (_stateLock)
        {
            Welcome = null;
            LatestWorld = null;
            CharacterSheet = null;
            ActiveBattle = null;
            Party = null;
            PendingPartyInvite = null;
            ActiveTrade = null;
            PendingTradeFromId = null;
            PendingTradeFromName = null;
            PendingDuelInvite = null;
            ActiveNpcDialog = null;
            ActiveWorldEvent = null;
            InstanceState = null;
            RaidProgress = [];
            PendingDeath = null;
            DiscoveredWaystones = [];
            NearWaystone = false;
            LatestAwakening = null;
            InspectedGrimoire = null;
            LatestFieldEffect = null;
        }

        while (_logs.TryDequeue(out _)) { }
        while (_speechBubbles.TryDequeue(out _)) { }
    }

    public void EnqueueSend(ClientMessage message)
    {
        if (!IsConnected)
            return;

        _outbound.Writer.TryWrite(message);
    }

    public List<UiLogEntry> DrainNewLogs()
    {
        var list = new List<UiLogEntry>();
        while (_logs.TryDequeue(out var entry))
        {
            list.Add(entry);
        }
        return list;
    }

    public List<SpeechBubbleMessage> DrainSpeechBubbles()
    {
        var list = new List<SpeechBubbleMessage>();
        while (_speechBubbles.TryDequeue(out var b))
        {
            list.Add(b);
        }
        return list;
    }

    public (WelcomeMessage? Welcome, WorldSnapshotMessage? World, CharacterSheetMessage? Sheet, BattleStateMessage? Battle) GetStateSnapshot()
    {
        lock (_stateLock)
        {
            return (Welcome, LatestWorld, CharacterSheet, ActiveBattle);
        }
    }

    public ClientStateSnapshot GetFullStateSnapshot()
    {
        lock (_stateLock)
        {
            return new ClientStateSnapshot(
                Welcome,
                LatestWorld,
                CharacterSheet,
                ActiveBattle,
                Party,
                PendingPartyInvite,
                ActiveTrade,
                PendingTradeFromId,
                PendingTradeFromName,
                PendingDuelInvite,
                ActiveNpcDialog,
                NpcDialogVersion,
                ActiveWorldEvent,
                InstanceState,
                RaidProgress,
                PendingDeath,
                DiscoveredWaystones,
                NearWaystone,
                WaystoneOpenVersion,
                LatestAwakening,
                InspectedGrimoire,
                LatestFieldEffect,
                WorldMap,
                DepotState,
                ForgeState,
                JournalState,
                BestiaryState,
                GuildState,
                RankingState,
                NpcStreamingNpcId,
                NpcStreamingText);
        }
    }

    public void ClearNpcDialog()
    {
        lock (_stateLock)
        {
            ActiveNpcDialog = null;
        }
    }

    public void ClearPendingDuelInvite()
    {
        lock (_stateLock)
        {
            PendingDuelInvite = null;
        }
    }

    private async Task RunNetworkLoopAsync(string serverUrl, string playerName, string password, string? specializedClassId, CharacterAppearanceDto? appearance, CancellationToken ct)
    {
        try
        {
            _socket = new ClientWebSocket();
            using var connectTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectTimeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

            try
            {
                await _socket.ConnectAsync(new Uri(serverUrl), connectTimeoutCts.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                StatusText = $"Tempo esgotado (10s) ao conectar em {serverUrl}. Verifique IP/porta 5050 e firewall.";
                _logs.Enqueue(new UiLogEntry("error", StatusText));
                return;
            }

            IsConnecting = false;
            IsConnected = true;
            StatusText = "Autenticando...";

            await SendRawAsync(_socket, ProtocolSerializer.SerializeClient(new LoginIntent(playerName, specializedClassId, password, appearance)), ct);

            var sendLoop = Task.Run(() => SendLoopAsync(_socket, ct), ct);
            var receiveLoop = Task.Run(() => ReceiveLoopAsync(_socket, ct), ct);

            await Task.WhenAny(sendLoop, receiveLoop);
        }
        catch (OperationCanceledException)
        {
            if (string.IsNullOrWhiteSpace(StatusText) || StatusText.StartsWith("Conectando", StringComparison.Ordinal) || StatusText.StartsWith("Autenticando", StringComparison.Ordinal))
                StatusText = "Desconectado";
        }
        catch (Exception ex)
        {
            StatusText = $"Erro de conexao: {ex.Message}";
            _logs.Enqueue(new UiLogEntry("error", $"Falha ao conectar em {serverUrl}: {ex.Message}"));
        }
        finally
        {
            IsConnecting = false;
            IsConnected = false;
            if (_socket is not null)
            {
                try
                {
                    if (_socket.State == WebSocketState.Open)
                    {
                        await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Cliente fechado", CancellationToken.None);
                    }
                }
                catch
                {
                    // Ignorar erro de fechamento
                }
                _socket.Dispose();
                _socket = null;
            }
        }
    }

    private async Task SendLoopAsync(ClientWebSocket socket, CancellationToken ct)
    {
        await foreach (var message in _outbound.Reader.ReadAllAsync(ct))
        {
            if (socket.State != WebSocketState.Open)
                break;

            var json = ProtocolSerializer.SerializeClient(message);
            await SendRawAsync(socket, json, ct);
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[16384];
        while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            using var ms = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    StatusText = "Servidor encerrou a conexão.";
                    return;
                }
                ms.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            var json = Encoding.UTF8.GetString(ms.ToArray());
            var msg = ProtocolSerializer.DeserializeServer(json);
            if (msg is null)
                continue;

            HandleServerMessage(msg);
        }
    }

    private void HandleServerMessage(ServerMessage msg)
    {
        lock (_stateLock)
        {
            switch (msg)
            {
                case WelcomeMessage welcome:
                    Welcome = welcome;
                    StatusText = "Conectado";
                    try { OnAuthenticated?.Invoke(_activeServerUrl, welcome.PlayerName); } catch { }
                    break;

                case WorldSnapshotMessage world:
                    if (world.ViewportTileRows is { Length: > 0 })
                    {
                        _cachedVpOriginX = world.ViewportOriginX;
                        _cachedVpOriginY = world.ViewportOriginY;
                        _cachedVpZ = world.CurrentZ;
                        _cachedVpTileRows = world.ViewportTileRows;
                        _cachedVpBiomeRows = world.ViewportBiomeRows;
                        _cachedVpBelowTileRows = world.ViewportBelowTileRows;
                        LatestWorld = world;
                    }
                    else if (world.ViewportDeltaUnchanged && _cachedVpTileRows is { Length: > 0 } && _cachedVpZ == world.CurrentZ)
                    {
                        LatestWorld = world with
                        {
                            ViewportOriginX = _cachedVpOriginX,
                            ViewportOriginY = _cachedVpOriginY,
                            ViewportTileRows = _cachedVpTileRows,
                            ViewportBiomeRows = _cachedVpBiomeRows,
                            ViewportBelowTileRows = _cachedVpBelowTileRows
                        };
                    }
                    else
                    {
                        LatestWorld = world;
                    }
                    ActiveWorldEvent = LatestWorld.ActiveEvent;
                    if (world.Self.InBattleId is null)
                    {
                        ActiveBattle = null;
                    }
                    if (world.DiscoveredWaystones is not null)
                    {
                        DiscoveredWaystones = world.DiscoveredWaystones;
                    }
                    NearWaystone = world.NearWaystone;
                    if (world.PendingDeath is not null)
                    {
                        PendingDeath = world.PendingDeath;
                    }
                    else if (world.Self.IsAlive)
                    {
                        PendingDeath = null;
                    }
                    break;

                case CharacterSheetMessage sheet:
                    CharacterSheet = sheet;
                    break;

                case BattleStateMessage battle:
                    ActiveBattle = battle;
                    PendingDuelInvite = null;
                    break;

                case BattleEndedMessage ended:
                    ActiveBattle = null;
                    _logs.Enqueue(new UiLogEntry("combat", ended.Summary));
                    break;

                case PartyUpdateMessage partyMsg:
                    Party = partyMsg.Party;
                    PendingPartyInvite = partyMsg.PendingInvite;
                    break;

                case TradeUpdateMessage tradeMsg:
                    ActiveTrade = tradeMsg.Trade;
                    PendingTradeFromId = tradeMsg.PendingFromPlayerId;
                    PendingTradeFromName = tradeMsg.PendingFromPlayerName;
                    break;

                case DuelInviteMessage duelMsg:
                    PendingDuelInvite = duelMsg;
                    break;

                case NpcDialogMessage npcMsg:
                    ActiveNpcDialog = npcMsg.Dialog;
                    NpcStreamingNpcId = null;
                    NpcStreamingText = null;
                    NpcDialogVersion++;
                    break;

                case WorldEventBannerMessage evMsg:
                    ActiveWorldEvent = evMsg.ActiveEvent;
                    break;

                case InstanceStateMessage instMsg:
                    InstanceState = instMsg.Instance is not null ? instMsg : null;
                    if (instMsg.RaidProgress is not null)
                        RaidProgress = instMsg.RaidProgress;
                    break;

                case CharacterDeletedMessage deleted:
                    Disconnect(deleted.Message);
                    break;

                case PlayerDiedMessage died:
                    ActiveBattle = null;
                    PendingDeath = died.Death;
                    break;

                case WaystonesStateMessage wsMsg:
                    DiscoveredWaystones = wsMsg.DiscoveredWaystones;
                    NearWaystone = wsMsg.NearWaystone;
                    if (wsMsg.OpenOverlay)
                        WaystoneOpenVersion++;
                    break;

                case SpeechBubbleMessage bubble:
                    _speechBubbles.Enqueue(bubble);
                    break;

                case AwakeningProgressMessage awaken:
                    LatestAwakening = awaken;
                    break;

                case GrimoireInspectMessage grimoire:
                    InspectedGrimoire = grimoire;
                    break;

                case WorldMapStateMessage mapMsg:
                    WorldMap = mapMsg;
                    break;

                case DepotStateMessage depotMsg:
                    DepotState = depotMsg;
                    break;

                case ForgeStateMessage forgeMsg:
                    ForgeState = forgeMsg;
                    break;

                case JournalAndBountiesMessage journalMsg:
                    JournalState = journalMsg;
                    break;

                case BestiaryStateMessage bestiaryMsg:
                    BestiaryState = bestiaryMsg;
                    break;

                case GuildStateMessage guildMsg:
                    GuildState = guildMsg;
                    break;

                case RankingStateMessage rankMsg:
                    RankingState = rankMsg;
                    break;

                case NpcDialogStreamChunkMessage streamChunk:
                    if (!string.Equals(NpcStreamingNpcId, streamChunk.NpcId, StringComparison.Ordinal))
                    {
                        NpcStreamingNpcId = streamChunk.NpcId;
                        NpcStreamingText = string.Empty;
                    }
                    if (!string.IsNullOrEmpty(streamChunk.DeltaText))
                        NpcStreamingText += streamChunk.DeltaText;
                    if (streamChunk.IsComplete)
                        NpcDialogVersion++;
                    break;

                case FieldEffectEventMessage fieldEvt:
                    LatestFieldEffect = fieldEvt;
                    break;

                case LogMessage log:
                    _logs.Enqueue(new UiLogEntry(log.Category, log.Text));
                    break;

                case ErrorMessage err:
                    _logs.Enqueue(new UiLogEntry("error", $"[Erro] {err.Text}"));
                    if (Welcome is null)
                    {
                        StatusText = err.Text;
                        try { _cts?.Cancel(); } catch { }
                    }
                    else if (err.Text.Contains("outro cliente", StringComparison.OrdinalIgnoreCase))
                    {
                        Disconnect(err.Text);
                    }
                    break;
            }
        }
    }

    private static async Task SendRawAsync(ClientWebSocket socket, string json, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync();
            _cts.Dispose();
        }

        if (_networkTask is not null)
        {
            try
            {
                await _networkTask.WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch
            {
                // Ignorar timeout no desligamento
            }
        }
    }
}
