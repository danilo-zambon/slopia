using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

/// <summary>
/// Servidor TCP concorrente em tempo real com TCP_NODELAY:
/// Gerencia autenticação de Contas (1:N Personagens), seleção/criação de personagem,
/// enfileiramento de intenções no loop de 20 Hz e despacho assíncrono não-bloqueante dos deltas AOI.
/// </summary>
public sealed class TcpRealtimeServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly AuthoritativeWorldLoop _worldLoop;
    private readonly RelationalAccountStore? _accountStore;
    private readonly ServerSecurityAndAntiBotGuard _securityGuard;
    private readonly ConcurrentDictionary<ulong, ClientSession> _activeActorSessions = new();
    private readonly ConcurrentDictionary<string, ulong> _onlineCharacterIds = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoopTask;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public TcpRealtimeServer(
        IPAddress bindAddress,
        int port,
        AuthoritativeWorldLoop worldLoop,
        RelationalAccountStore? accountStore = null,
        ServerSecurityAndAntiBotGuard? securityGuard = null)
    {
        _worldLoop = worldLoop;
        _accountStore = accountStore;
        _securityGuard = securityGuard ?? new ServerSecurityAndAntiBotGuard(maxIntentsPerSecond: 60, maxInvalidPackets: 20);
        _listener = new TcpListener(bindAddress, port);
        _listener.Server.NoDelay = true;
    }

    public void Start() => _listener.Start();

    public void StartAcceptLoop()
    {
        _listener.Start();
        _acceptLoopTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    /// <summary>
    /// Enfileira pacotes no canal assíncrono de cada sessão sem bloquear o loop de 20 Hz.
    /// Clientes travados cuja fila de saída exceder o limite são desconectados sem afetar os demais.
    /// </summary>
    public Task DispatchTickOutboxAsync(IReadOnlyList<OutboundEnvelope> outbox, CancellationToken ct = default)
    {
        for (var i = 0; i < outbox.Count; i++)
        {
            var env = outbox[i];
            if (_activeActorSessions.TryGetValue(env.TargetEntityId, out var session))
                session.TryEnqueuePacket(env.Packet);
        }
        return Task.CompletedTask;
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
        var session = new ClientSession(tcpClient, _cts.Token);
        var sessionKey = $"sess_{Guid.NewGuid():N}";
        string? authenticatedAccountId = null;
        ulong boundEntityId = 0;
        string? boundCharacterId = null;

        try
        {
            const int maxFrameBytes = PacketCodec.HeaderSize + PacketCodec.MaxPayloadBytes;
            var buffer = new byte[16 * 1024];
            var filled = 0;

            while (!ct.IsCancellationRequested && tcpClient.Connected)
            {
                while (TryPeekOrGrow(ref buffer, filled, maxFrameBytes, out var frameBytes))
                {
                    IWirePacket packet;
                    try
                    {
                        packet = PacketCodec.DecodeFrame(buffer.AsSpan(0, frameBytes));
                    }
                    catch (InvalidDataException)
                    {
                        _securityGuard.RecordInvalidPacket(sessionKey);
                        throw;
                    }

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

                        case DeleteCharacterIntentPacket deleteChar when authenticatedAccountId is not null && boundEntityId == 0:
                            await HandleDeleteCharacterAsync(session, authenticatedAccountId, deleteChar.CharacterId, ct);
                            break;

                        case SelectCharacterPacket selectChar when authenticatedAccountId is not null && boundEntityId == 0:
                            (boundEntityId, boundCharacterId) = await HandleSelectCharacterAsync(session, authenticatedAccountId, selectChar.CharacterId, ct);
                            break;

                        case UpdateCharacterSettingsIntentPacket settings when boundEntityId != 0:
                            var safeMode = (byte)Math.Clamp((int)settings.DisplayMode, 0, 2);
                            var safeFont = (byte)Math.Clamp((int)settings.FontSize, 0, 2);
                            _worldLoop.EnqueueIntent(boundEntityId, new UpdateCharacterSettingsIntentPacket(safeMode, safeFont));
                            if (_accountStore is not null && boundCharacterId is not null)
                                await _accountStore.SaveCharacterSettingsAsync(boundCharacterId, safeMode, safeFont, ct);
                            break;

                        case UpdateHotbarIntentPacket hotbarUpd when boundEntityId != 0:
                            _worldLoop.EnqueueIntent(boundEntityId, hotbarUpd);
                            if (_accountStore is not null && boundCharacterId is not null)
                                await _accountStore.SaveCharacterHotbarAsync(boundCharacterId, hotbarUpd.Slots, ct);
                            break;

                        case UpdateAutoCombatConfigIntentPacket autoCfgUpd when boundEntityId != 0:
                            _worldLoop.EnqueueIntent(boundEntityId, autoCfgUpd);
                            if (_accountStore is not null && boundCharacterId is not null)
                                await _accountStore.SaveCharacterAutoCombatAsync(boundCharacterId, autoCfgUpd.Config, ct);
                            break;

                        default:
                            if (boundEntityId != 0)
                                _worldLoop.EnqueueIntent(boundEntityId, packet);
                            break;
                    }
                }

                if (filled == buffer.Length)
                {
                    if (buffer.Length >= maxFrameBytes)
                    {
                        _securityGuard.RecordInvalidPacket(sessionKey);
                        break;
                    }
                    Array.Resize(ref buffer, Math.Min(maxFrameBytes, buffer.Length * 2));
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
            _securityGuard.RemoveSession(sessionKey);

            if (boundEntityId != 0)
            {
                _activeActorSessions.TryRemove(boundEntityId, out _);
                if (_accountStore is not null)
                {
                    var snapshot = _worldLoop.CaptureCharacterPersistenceSnapshot(boundEntityId);
                    if (snapshot is not null)
                    {
                        try
                        {
                            await _accountStore.PersistFullCharacterCheckpointAsync(snapshot, CancellationToken.None);
                        }
                        catch
                        {
                            _accountStore.EnqueueFullCharacterCheckpoint(snapshot);
                        }
                    }
                }

                if (_worldLoop.CanLogoutSafely(boundEntityId))
                {
                    if (boundCharacterId is not null)
                        _onlineCharacterIds.TryRemove(boundCharacterId, out _);

                    var despawnOutbox = new List<OutboundEnvelope>();
                    _worldLoop.DespawnActor(boundEntityId, despawnOutbox);
                    await DispatchTickOutboxAsync(despawnOutbox, CancellationToken.None);
                }
                else
                {
                    // Em Combat Lock ou com marca de Agressor: personagem permanece no mundo até expirar o bloqueio!
                    _worldLoop.ScheduleCombatLogout(boundEntityId);
                }
            }

            await session.DisposeAsync();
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

    private async Task<string?> HandleAuthPacketAsync(ClientSession session, AuthenticateAccountPacket auth, CancellationToken ct)
    {
        var rawLogin = auth.Login.Trim();
        if (_accountStore is null)
        {
            session.AuthenticatedLogin = rawLogin;
            session.IsAdminAccount = string.Equals(rawLogin, "Darkaivos", StringComparison.OrdinalIgnoreCase);
            var guestChar = new AccountCharacterEntry("chr_guest", auth.Login, 1, "breath_cadence", "umbral_vessel");
            await session.SendPacketAsync(new AuthResultPacket(true, string.Empty, "acc_guest", [guestChar]), ct);
            return "acc_guest";
        }

        var normalizedLogin = rawLogin;
        if (normalizedLogin.Length < 3 || auth.Password.Length < 3)
        {
            await session.SendPacketAsync(new AuthResultPacket(false, "auth.invalid_credentials", string.Empty, []), ct);
            return null;
        }

        string? accId;
        if (auth.RegisterIfMissing)
        {
            accId = await _accountStore.TryAuthenticateAsync(normalizedLogin, auth.Password, ct);
            if (accId is null)
            {
                try
                {
                    accId = await _accountStore.RegisterAccountAsync(normalizedLogin, auth.Password, ct);
                }
                catch (Microsoft.Data.Sqlite.SqliteException)
                {
                    await session.SendPacketAsync(new AuthResultPacket(false, "auth.login_already_exists", string.Empty, []), ct);
                    return null;
                }
                catch
                {
                    accId = null;
                }
            }
        }
        else
        {
            accId = await _accountStore.TryAuthenticateAsync(normalizedLogin, auth.Password, ct);
        }

        if (accId is null)
        {
            await session.SendPacketAsync(new AuthResultPacket(false, "auth.invalid_credentials", string.Empty, []), ct);
            return null;
        }

        session.AuthenticatedLogin = normalizedLogin;
        session.IsAdminAccount = string.Equals(normalizedLogin, "Darkaivos", StringComparison.OrdinalIgnoreCase);

        var chars = await _accountStore.ListAccountCharactersAsync(accId, ct);
        var entries = chars.Select(c => new AccountCharacterEntry(
            c.CharacterId,
            c.Name,
            session.IsAdminAccount ? Math.Max(100, c.Level) : c.Level,
            c.PrimarySourceId,
            c.SecondarySourceId,
            c.VocationId)).ToList();
        await session.SendPacketAsync(new AuthResultPacket(true, string.Empty, accId, entries), ct);
        return accId;
    }

    private async Task HandleCreateCharacterAsync(ClientSession session, string accountId, CreateCharacterIntentPacket req, CancellationToken ct)
    {
        if (_accountStore is null)
            return;

        var trimmedName = req.Name.Trim();
        if (trimmedName.Length < 3 || trimmedName.Length > 20)
        {
            var existing = await _accountStore.ListAccountCharactersAsync(accountId, ct);
            var existingEntries = existing.Select(c => new AccountCharacterEntry(c.CharacterId, c.Name, c.Level, c.PrimarySourceId, c.SecondarySourceId, c.VocationId)).ToList();
            await session.SendPacketAsync(new AuthResultPacket(false, "auth.invalid_character_name", accountId, existingEntries), ct);
            return;
        }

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
            var baseSeed = SixPathTreeEngine.DeriveDeterministicTreeSeed(trimmedName, vocId, [src1, src2], (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var rng = new DeterministicRng(baseSeed);
            var pool = content.Individualities.Values.OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
            var indCount = Math.Min(content.TreeRules.MaxIndividualities, pool.Count);
            for (var i = 0; i < indCount && pool.Count > 0; i++)
            {
                var idx = rng.NextInt(0, pool.Count);
                rolledInds.Add(pool[idx].Id);
                pool.RemoveAt(idx);
            }
            treeSeed = SixPathTreeEngine.DeriveDeterministicTreeSeed(trimmedName, vocId, rolledInds, baseSeed);
        }

        CharacterRecord created;
        try
        {
            created = await _accountStore.CreateCharacterAsync(
                accountId, trimmedName, src1, src2, StarterRegionMapBuilder.TempleSpawn,
                ct: ct, vocationId: vocId, treeSeed: treeSeed, individualityIds: rolledInds);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            var existing = await _accountStore.ListAccountCharactersAsync(accountId, ct);
            var existingEntries = existing.Select(c => new AccountCharacterEntry(c.CharacterId, c.Name, c.Level, c.PrimarySourceId, c.SecondarySourceId, c.VocationId)).ToList();
            await session.SendPacketAsync(new AuthResultPacket(false, "auth.character_name_taken", accountId, existingEntries), ct);
            return;
        }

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
        var entries = chars.Select(c => new AccountCharacterEntry(
            c.CharacterId,
            c.Name,
            session.IsAdminAccount ? Math.Max(100, c.Level) : c.Level,
            c.PrimarySourceId,
            c.SecondarySourceId,
            c.VocationId)).ToList();
        await session.SendPacketAsync(new AuthResultPacket(true, string.Empty, accountId, entries), ct);
    }

    private async Task HandleDeleteCharacterAsync(ClientSession session, string accountId, string characterId, CancellationToken ct)
    {
        if (_accountStore is null)
            return;

        if (_onlineCharacterIds.TryGetValue(characterId, out var existingEid) && _worldLoop.GetActor(existingEid) is not null)
        {
            var cur = await _accountStore.ListAccountCharactersAsync(accountId, ct);
            var curEntries = cur.Select(c => new AccountCharacterEntry(c.CharacterId, c.Name, c.Level, c.PrimarySourceId, c.SecondarySourceId, c.VocationId)).ToList();
            await session.SendPacketAsync(new AuthResultPacket(false, "auth.character_already_online", accountId, curEntries), ct);
            return;
        }

        _onlineCharacterIds.TryRemove(characterId, out _);
        var deleted = await _accountStore.DeleteCharacterAsync(accountId, characterId, ct);
        var chars = await _accountStore.ListAccountCharactersAsync(accountId, ct);
        var entries = chars.Select(c => new AccountCharacterEntry(
            c.CharacterId,
            c.Name,
            session.IsAdminAccount ? Math.Max(100, c.Level) : c.Level,
            c.PrimarySourceId,
            c.SecondarySourceId,
            c.VocationId)).ToList();
        await session.SendPacketAsync(
            new AuthResultPacket(deleted, deleted ? string.Empty : "auth.character_not_found", accountId, entries),
            ct);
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

        // Limpa eventual registro órfão de um combat-logout que já foi despawnado pelo tick loop
        if (_onlineCharacterIds.TryGetValue(chosen.CharacterId, out var existingEid) &&
            _worldLoop.GetActor(existingEid) is null)
        {
            _onlineCharacterIds.TryRemove(chosen.CharacterId, out _);
        }

        // Impede login simultâneo duplicado no mesmo personagem (previne duplicação de itens e corrupção de estado)
        var entityId = _worldLoop.AllocateEntityId();
        if (!_onlineCharacterIds.TryAdd(chosen.CharacterId, entityId))
        {
            await session.SendPacketAsync(new AuthResultPacket(false, "auth.character_already_online", accountId, []), ct);
            return (0UL, null);
        }

        var actor = new LiveActorState
        {
            EntityId = entityId,
            CharacterId = chosen.CharacterId,
            Name = chosen.Name,
            Level = session.IsAdminAccount ? Math.Max(100, chosen.Level) : chosen.Level,
            HighestLevelReached = session.IsAdminAccount ? Math.Max(100, chosen.HighestLevelReached) : Math.Max(chosen.Level, Math.Max(1, chosen.HighestLevelReached)),
            Xp = chosen.Xp,
            Gold = session.IsAdminAccount ? AuthoritativeWorldLoop.AdminInfiniteGoldAmount : chosen.Gold,
            Hp = Math.Max(1, chosen.Hp),
            MaxHp = Math.Max(100, chosen.MaxHp),
            PrimaryResource = Math.Clamp(chosen.PrimaryResource, 0, Math.Max(100, chosen.MaxPrimaryResource)),
            MaxPrimaryResource = Math.Max(100, chosen.MaxPrimaryResource),
            OutfitId = chosen.OutfitId == 0 ? (ushort)128 : chosen.OutfitId,
            Stance = Enum.IsDefined(chosen.Stance) ? chosen.Stance : FightStance.Balanced,
            Chase = Enum.IsDefined(chosen.Chase) ? chosen.Chase : ChaseMode.Stand,
            DisplayMode = (byte)Math.Clamp((int)chosen.DisplayMode, 0, 2),
            FontSize = (byte)Math.Clamp((int)chosen.FontSize, 0, 2),
            AllocatedAttributes = chosen.AllocatedAttributes ?? new CharacterAttributeAllocation(),
            IsAdminAccount = session.IsAdminAccount
        };

        if (chosen.HotbarSlots is { Count: > 0 })
            actor.SavedHotbarSlots.AddRange(chosen.HotbarSlots);
        if (chosen.AutoCombatConfig is not null)
            actor.AutoCombatConfig = chosen.AutoCombatConfig;
        if (chosen.CapturedSpirits is { Count: > 0 })
            actor.CapturedSpirits.AddRange(chosen.CapturedSpirits);
        if (chosen.CopiedSkillIds is { Count: > 0 })
        {
            foreach (var csid in chosen.CopiedSkillIds)
            {
                if (!string.IsNullOrWhiteSpace(csid))
                    actor.AddCopiedSkill(csid);
            }
        }
        if (chosen.PoraoRelics is { Count: > 0 })
        {
            foreach (var pr in chosen.PoraoRelics.Take(LiveActorState.MaxPoraoRelics))
            {
                if (!string.IsNullOrWhiteSpace(pr.RelicId))
                    actor.PoraoRelics.Add(pr);
            }
            actor.PoraoFifoCursor = actor.PoraoRelics.Count % LiveActorState.MaxPoraoRelics;
        }
        if (chosen.UnlockedWaystones is { Count: > 0 })
        {
            foreach (var ws in chosen.UnlockedWaystones)
            {
                if (!string.IsNullOrWhiteSpace(ws.WaystoneId))
                    actor.UnlockedWaystones[ws.WaystoneId] = ws;
            }
        }
        if (chosen.ClaimedChestCooldowns is { Count: > 0 })
        {
            foreach (var (cid, nextUtc) in chosen.ClaimedChestCooldowns)
            {
                if (!string.IsNullOrWhiteSpace(cid))
                    actor.ClaimedChestNextEligibleUnixSec[cid] = nextUtc;
            }
        }

        if (_accountStore is not null)
        {
            var storedItems = await _accountStore.ListCharacterItemsAsync(chosen.CharacterId, ct);
            foreach (var si in storedItems.Where(i => i.StorageLocation is "inventory" or "equipped"))
                actor.CarriedItems.Add(new Simulation.OwnedItemStack(si.InstanceId, si.TemplateId, si.Quantity, si.EquippedSlot, si.RolledSkillIds));
        }

        var content = _worldLoop.CurrentContent;
        var resolvedVocationId = content.Vocations.ContainsKey(chosen.VocationId)
            ? chosen.VocationId
            : content.Vocations.Keys.FirstOrDefault() ?? "guerreiro";

        var hasValidSavedIndividualities = chosen.IndividualityIds is { Count: > 0 } &&
            chosen.IndividualityIds.Count >= content.TreeRules.MinIndividualities &&
            chosen.IndividualityIds.All(id => content.Individualities.ContainsKey(id));

        IReadOnlyList<string> resolvedIndividualities = hasValidSavedIndividualities
            ? chosen.IndividualityIds!
            : RollFallbackIndividualities(chosen.CharacterId, resolvedVocationId, content);

        var resolvedTreeSeed = (hasValidSavedIndividualities && chosen.TreeSeed != 0)
            ? chosen.TreeSeed
            : SixPathTreeEngine.DeriveDeterministicTreeSeed(chosen.CharacterId, resolvedVocationId, resolvedIndividualities);

        var resolvedAllocatedNodes = hasValidSavedIndividualities ? chosen.AllocatedNodeIds : [];

        if (resolvedIndividualities.Count >= Math.Min(2, content.TreeRules.MinIndividualities))
        {
            _worldLoop.InitializeCharacterVocationAndTree(
                actor,
                resolvedVocationId,
                resolvedIndividualities,
                resolvedTreeSeed,
                resolvedAllocatedNodes,
                hasValidSavedIndividualities ? chosen.RespecCount : 0);
        }

        // Remove qualquer skill legada da hotbar salva de contas antigas para migração 100% limpa
        if (actor.SavedHotbarSlots.Count > 0)
        {
            for (var hi = 0; hi < actor.SavedHotbarSlots.Count; hi++)
            {
                var slot = actor.SavedHotbarSlots[hi];
                if (slot.Kind == 0 && !string.IsNullOrEmpty(slot.TargetId) &&
                    (!content.Skills.TryGetValue(slot.TargetId, out var sk) || sk.Scope == SkillScope.Monster))
                {
                    actor.SavedHotbarSlots[hi] = slot with { Kind = 2, TargetId = string.Empty };
                }
            }
        }

        _activeActorSessions[entityId] = session;

        var initialOutbox = new List<OutboundEnvelope>();
        _worldLoop.TrySpawnActor(actor, chosen.Position, baseStepTicks: 4, initialOutbox);
        var actualPos = _worldLoop.GetActorPosition(entityId) ?? chosen.Position;

        await session.SendPacketAsync(
            new EnterWorldPacket(entityId, _worldLoop.CurrentTick, 20, actualPos, _worldLoop.CurrentContent.ContentHash),
            ct);
        await session.SendPacketAsync(new CharacterSettingsSyncPacket(actor.DisplayMode, actor.FontSize), ct);
        await session.SendPacketAsync(_worldLoop.BuildAttributesSyncPacket(actor), ct);
        await session.SendPacketAsync(new CharacterHotbarSyncPacket(actor.SavedHotbarSlots.ToList()), ct);
        await session.SendPacketAsync(new AutoCombatConfigSyncPacket(actor.AutoCombatConfig), ct);

        await DispatchTickOutboxAsync(initialOutbox, ct);
        return (entityId, chosen.CharacterId);
    }

    private static IReadOnlyList<string> RollFallbackIndividualities(
        string characterId,
        string vocationId,
        Content.ImmutableWorldContent content)
    {
        if (content.Individualities.Count < content.TreeRules.MinIndividualities)
            return [];

        var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed(characterId, vocationId, ["fallback"]);
        var rng = new DeterministicRng(seed);
        var pool = content.Individualities.Values.OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
        var indCount = Math.Min(content.TreeRules.MaxIndividualities, pool.Count);
        var rolled = new List<string>(indCount);
        for (var i = 0; i < indCount && pool.Count > 0; i++)
        {
            var idx = rng.NextInt(0, pool.Count);
            rolled.Add(pool[idx].Id);
            pool.RemoveAt(idx);
        }
        return rolled;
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

    private sealed class ClientSession : IAsyncDisposable
    {
        private readonly TcpClient _client;
        private readonly Channel<byte[]> _outbound;
        private readonly CancellationTokenSource _sessionCts;
        private readonly Task _writerTask;

        public NetworkStream Stream { get; }
        public string? AuthenticatedLogin { get; set; }
        public bool IsAdminAccount { get; set; }

        public ClientSession(TcpClient client, CancellationToken serverCt)
        {
            _client = client;
            _client.SendTimeout = 5000;
            Stream = client.GetStream();
            _sessionCts = CancellationTokenSource.CreateLinkedTokenSource(serverCt);
            _outbound = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(1024)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            });
            _writerTask = Task.Run(() => DrainOutboundAsync(_sessionCts.Token));
        }

        public void TryEnqueuePacket(IWirePacket packet)
        {
            if (!_client.Connected || _sessionCts.IsCancellationRequested)
                return;

            var bytes = PacketCodec.Encode(packet);
            if (!_outbound.Writer.TryWrite(bytes))
            {
                // Cliente lento/travado: cancela sessão sem bloquear o loop autoritativo de 20 Hz
                try { _sessionCts.Cancel(); } catch { }
                try { _client.Close(); } catch { }
            }
        }

        public async Task SendPacketAsync(IWirePacket packet, CancellationToken ct)
        {
            if (!_client.Connected || _sessionCts.IsCancellationRequested)
                return;

            var bytes = PacketCodec.Encode(packet);
            try
            {
                await _outbound.Writer.WriteAsync(bytes, ct);
            }
            catch
            {
            }
        }

        private async Task DrainOutboundAsync(CancellationToken ct)
        {
            try
            {
                await foreach (var bytes in _outbound.Reader.ReadAllAsync(ct))
                {
                    if (!_client.Connected)
                        break;
                    await Stream.WriteAsync(bytes, ct);
                }
            }
            catch
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            _outbound.Writer.TryComplete();
            try { await _sessionCts.CancelAsync(); } catch { }
            try { await _writerTask.WaitAsync(TimeSpan.FromMilliseconds(250)); } catch { }
            _sessionCts.Dispose();
            Stream.Dispose();
            _client.Dispose();
        }
    }
}
