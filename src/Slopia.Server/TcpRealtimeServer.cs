using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

/// <summary>
/// Servidor TCP concorrente em tempo real com TCP_NODELAY:
/// Gerencia autenticação de Contas (1:N Personagens), seleção/criação de personagem,
/// enfileiramento de intenções no loop de 20 Hz e despacho assíncrono dos deltas AOI.
/// </summary>
public sealed class TcpRealtimeServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly AuthoritativeWorldLoop _worldLoop;
    private readonly RelationalAccountStore? _accountStore;
    private readonly ConcurrentDictionary<ulong, ClientSession> _activeActorSessions = new();
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoopTask;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public TcpRealtimeServer(IPAddress bindAddress, int port, AuthoritativeWorldLoop worldLoop, RelationalAccountStore? accountStore = null)
    {
        _worldLoop = worldLoop;
        _accountStore = accountStore;
        _listener = new TcpListener(bindAddress, port);
        _listener.Server.NoDelay = true;
    }

    public void Start() => _listener.Start();

    public void StartAcceptLoop()
    {
        _listener.Start();
        _acceptLoopTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public async Task DispatchTickOutboxAsync(IReadOnlyList<OutboundEnvelope> outbox, CancellationToken ct = default)
    {
        for (var i = 0; i < outbox.Count; i++)
        {
            var env = outbox[i];
            if (_activeActorSessions.TryGetValue(env.TargetEntityId, out var session))
                await session.SendPacketAsync(env.Packet, ct);
        }
    }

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

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var tcpClient = await _listener.AcceptTcpClientAsync(ct);
                tcpClient.NoDelay = true;
                _ = Task.Run(() => HandleClientLifecycleAsync(tcpClient, ct), ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (SocketException)
        {
        }
    }

    private async Task HandleClientLifecycleAsync(TcpClient tcpClient, CancellationToken ct)
    {
        var session = new ClientSession(tcpClient);
        string? authenticatedAccountId = null;
        ulong boundEntityId = 0;
        string? boundCharacterId = null;

        try
        {
            var buffer = new byte[16 * 1024];
            var filled = 0;

            while (!ct.IsCancellationRequested && tcpClient.Connected)
            {
                while (PacketCodec.TryPeekFrameLength(buffer.AsSpan(0, filled), out var frameBytes))
                {
                    var packet = PacketCodec.DecodeFrame(buffer.AsSpan(0, frameBytes));
                    var remaining = filled - frameBytes;
                    if (remaining > 0)
                        buffer.AsSpan(frameBytes, remaining).CopyTo(buffer);
                    filled = remaining;

                    switch (packet)
                    {
                        case PingPacket ping:
                            await session.SendPacketAsync(new PongPacket(ping.ClientTimestampMs, _worldLoop.CurrentTick), ct);
                            break;

                        case AuthenticateAccountPacket auth:
                            authenticatedAccountId = await HandleAuthPacketAsync(session, auth, ct);
                            break;

                        case CreateCharacterIntentPacket createChar when authenticatedAccountId is not null:
                            await HandleCreateCharacterAsync(session, authenticatedAccountId, createChar, ct);
                            break;

                        case SelectCharacterPacket selectChar when authenticatedAccountId is not null && boundEntityId == 0:
                            (boundEntityId, boundCharacterId) = await HandleSelectCharacterAsync(session, authenticatedAccountId, selectChar.CharacterId, ct);
                            break;

                        default:
                            if (boundEntityId != 0)
                                _worldLoop.EnqueueIntent(boundEntityId, packet);
                            break;
                    }
                }

                var read = await session.Stream.ReadAsync(buffer.AsMemory(filled, buffer.Length - filled), ct);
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
            if (boundEntityId != 0)
            {
                _activeActorSessions.TryRemove(boundEntityId, out _);
                if (_accountStore is not null && boundCharacterId is not null)
                {
                    var actor = _worldLoop.GetActor(boundEntityId);
                    var pos = _worldLoop.Grid.GetEntity(boundEntityId)?.Position ?? StarterRegionMapBuilder.TempleSpawn;
                    if (actor is not null)
                        _accountStore.EnqueueCheckpoint(boundCharacterId, pos, actor.Hp, actor.Xp);
                }

                var despawnOutbox = new List<OutboundEnvelope>();
                _worldLoop.DespawnActor(boundEntityId, despawnOutbox);
                await DispatchTickOutboxAsync(despawnOutbox, CancellationToken.None);
            }

            await session.DisposeAsync();
        }
    }

    private async Task<string?> HandleAuthPacketAsync(ClientSession session, AuthenticateAccountPacket auth, CancellationToken ct)
    {
        if (_accountStore is null)
        {
            var guestChar = new AccountCharacterEntry("chr_guest", auth.Login, 1, "breath_cadence", "umbral_vessel");
            await session.SendPacketAsync(new AuthResultPacket(true, string.Empty, "acc_guest", [guestChar]), ct);
            return "acc_guest";
        }

        var accId = await _accountStore.TryAuthenticateAsync(auth.Login, auth.Password, ct);
        if (accId is null && auth.RegisterIfMissing)
        {
            try
            {
                accId = await _accountStore.RegisterAccountAsync(auth.Login, auth.Password, ct);
            }
            catch
            {
                accId = null;
            }
        }

        if (accId is null)
        {
            await session.SendPacketAsync(new AuthResultPacket(false, "auth.invalid_credentials", string.Empty, []), ct);
            return null;
        }

        var chars = await _accountStore.ListAccountCharactersAsync(accId, ct);
        var entries = chars.Select(c => new AccountCharacterEntry(c.CharacterId, c.Name, c.Level, c.PrimarySourceId, c.SecondarySourceId, c.VocationId)).ToList();
        await session.SendPacketAsync(new AuthResultPacket(true, string.Empty, accId, entries), ct);
        return accId;
    }

    private async Task HandleCreateCharacterAsync(ClientSession session, string accountId, CreateCharacterIntentPacket req, CancellationToken ct)
    {
        if (_accountStore is null)
            return;

        var content = _worldLoop.CurrentContent;
        var vocId = content.Vocations.ContainsKey(req.VocationId)
            ? req.VocationId
            : content.Vocations.Keys.FirstOrDefault() ?? "guerreiro";
        var src1 = content.PowerSources.ContainsKey(req.PrimarySourceId)
            ? req.PrimarySourceId
            : (content.Vocations.TryGetValue(vocId, out var vocDef) ? vocDef.DefaultPowerSourceId : content.PowerSources.Keys.First());
        var src2 = content.PowerSources.ContainsKey(req.SecondarySourceId) && req.SecondarySourceId != src1
            ? req.SecondarySourceId
            : content.PowerSources.Keys.First(k => k != src1);

        // Sorteia deterministicamente de 2 a 6 individualidades aprovadas para o novo personagem
        var rolledInds = new List<string>();
        ulong treeSeed = 0;
        if (content.Individualities.Count >= content.TreeRules.MinIndividualities)
        {
            var baseSeed = SixPathTreeEngine.DeriveDeterministicTreeSeed(req.Name, vocId, [src1, src2], (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var rng = new DeterministicRng(baseSeed);
            var indCount = rng.NextInt(content.TreeRules.MinIndividualities, Math.Min(content.TreeRules.MaxIndividualities, content.Individualities.Count) + 1);
            var pool = content.Individualities.Values.OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
            for (var i = 0; i < indCount && pool.Count > 0; i++)
            {
                var idx = rng.NextInt(0, pool.Count);
                rolledInds.Add(pool[idx].Id);
                pool.RemoveAt(idx);
            }
            treeSeed = SixPathTreeEngine.DeriveDeterministicTreeSeed(req.Name, vocId, rolledInds, baseSeed);
        }

        var created = await _accountStore.CreateCharacterAsync(
            accountId, req.Name, src1, src2, StarterRegionMapBuilder.TempleSpawn,
            ct: ct, vocationId: vocId, treeSeed: treeSeed, individualityIds: rolledInds);

        // Concede kit inicial estilo Tibia (arma básica, poções e runas) caso presentes no catálogo declarativo
        if (content.Items.ContainsKey("crimson_katana_1h"))
            await _accountStore.GrantItemAsync(created.CharacterId, "crimson_katana_1h", 1, "equipped", EquipmentSlotKind.MainHand, ct);
        if (content.Items.ContainsKey("vital_elixir_flask"))
            await _accountStore.GrantItemAsync(created.CharacterId, "vital_elixir_flask", 5, "inventory", null, ct);
        if (content.Items.ContainsKey("ether_draught_flask"))
            await _accountStore.GrantItemAsync(created.CharacterId, "ether_draught_flask", 5, "inventory", null, ct);
        if (content.Items.ContainsKey("frostfire_field_rune"))
            await _accountStore.GrantItemAsync(created.CharacterId, "frostfire_field_rune", 4, "inventory", null, ct);
        if (content.Items.ContainsKey("umbral_bolt_rune"))
            await _accountStore.GrantItemAsync(created.CharacterId, "umbral_bolt_rune", 4, "inventory", null, ct);

        var chars = await _accountStore.ListAccountCharactersAsync(accountId, ct);
        var entries = chars.Select(c => new AccountCharacterEntry(c.CharacterId, c.Name, c.Level, c.PrimarySourceId, c.SecondarySourceId, c.VocationId)).ToList();
        await session.SendPacketAsync(new AuthResultPacket(true, string.Empty, accountId, entries), ct);
    }

    private async Task<(ulong EntityId, string? CharacterId)> HandleSelectCharacterAsync(
        ClientSession session,
        string accountId,
        string characterId,
        CancellationToken ct)
    {
        CharacterRecord? chosen = null;
        if (_accountStore is not null)
        {
            var chars = await _accountStore.ListAccountCharactersAsync(accountId, ct);
            chosen = chars.FirstOrDefault(c => c.CharacterId == characterId) ?? chars.FirstOrDefault();
        }

        chosen ??= new CharacterRecord(characterId, accountId, $"Hero_{_worldLoop.CurrentTick % 999}", 1, 0, "breath_cadence", "umbral_vessel", StarterRegionMapBuilder.TempleSpawn, 150, 150);

        var entityId = _worldLoop.AllocateEntityId();
        var actor = new LiveActorState
        {
            EntityId = entityId,
            CharacterId = chosen.CharacterId,
            Name = chosen.Name,
            Level = chosen.Level,
            Xp = chosen.Xp,
            Gold = chosen.Gold,
            Hp = Math.Max(1, chosen.Hp),
            MaxHp = Math.Max(100, chosen.MaxHp),
            PrimaryResource = 100,
            MaxPrimaryResource = 100,
            OutfitId = 128
        };

        if (_accountStore is not null)
        {
            var storedItems = await _accountStore.ListCharacterItemsAsync(chosen.CharacterId, ct);
            foreach (var si in storedItems.Where(i => i.StorageLocation is "inventory" or "equipped"))
                actor.CarriedItems.Add(new Simulation.OwnedItemStack(si.InstanceId, si.TemplateId, si.Quantity, si.EquippedSlot, si.RolledSkillIds));
        }

        if (chosen.IndividualityIds is { Count: >= 2 })
        {
            _worldLoop.InitializeCharacterVocationAndTree(
                actor,
                chosen.VocationId,
                chosen.IndividualityIds,
                chosen.TreeSeed,
                chosen.AllocatedNodeIds,
                chosen.RespecCount);
        }

        _activeActorSessions[entityId] = session;

        var initialOutbox = new List<OutboundEnvelope>();
        _worldLoop.TrySpawnActor(actor, chosen.Position, baseStepTicks: 4, initialOutbox);
        var actualPos = _worldLoop.Grid.GetEntity(entityId)?.Position ?? chosen.Position;

        await session.SendPacketAsync(
            new EnterWorldPacket(entityId, _worldLoop.CurrentTick, 20, actualPos, _worldLoop.CurrentContent.ContentHash),
            ct);

        await DispatchTickOutboxAsync(initialOutbox, ct);
        return (entityId, chosen.CharacterId);
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        if (_acceptLoopTask is not null)
        {
            try { await _acceptLoopTask; } catch { }
        }
        foreach (var s in _activeActorSessions.Values)
            await s.DisposeAsync();
        _activeActorSessions.Clear();
        _cts.Dispose();
    }

    private sealed class ClientSession(TcpClient client) : IAsyncDisposable
    {
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        public NetworkStream Stream { get; } = client.GetStream();

        public async Task SendPacketAsync(IWirePacket packet, CancellationToken ct)
        {
            if (!client.Connected)
                return;

            var bytes = PacketCodec.Encode(packet);
            await _writeLock.WaitAsync(ct);
            try
            {
                await Stream.WriteAsync(bytes, ct);
            }
            catch
            {
            }
            finally
            {
                _writeLock.Release();
            }
        }

        public ValueTask DisposeAsync()
        {
            _writeLock.Dispose();
            Stream.Dispose();
            client.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
