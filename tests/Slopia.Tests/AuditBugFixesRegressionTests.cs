using System.Buffers.Binary;
using System.Net;
using Microsoft.Data.Sqlite;
using Slopia.Client.Network;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class AuditBugFixesRegressionTests
{
    private static ImmutableWorldContent LoadWorldContent()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "i18n", "pt-BR.json")))
                return ContentBundleCompiler.LoadFromDirectory(candidate);
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Diretório data/ não encontrado.");
    }

    [Fact]
    public void TreeAllocation_ShouldPreserveEquippedAttackAndDefenseBonuses()
    {
        var content = LoadWorldContent();
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var actor = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_tree_eq",
            Name = "EquipGuard",
            Level = 20,
            Gold = 1000,
            Hp = 200,
            MaxHp = 200
        };

        var inds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(2).ToList();
        var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed(actor.Name, "guerreiro", inds, 42UL);
        Assert.True(loop.InitializeCharacterVocationAndTree(actor, "guerreiro", inds, seed));

        var weapon = content.Items.Values.First(i => i.Slot == EquipmentSlotKind.MainHand && i.BonusAttack > 0 && i.RequiredLevel <= actor.Level);
        actor.CarriedItems.Add(new OwnedItemStack("itm_w1", weapon.Id, 1, EquipmentSlotKind.MainHand));
        Assert.True(loop.TrySpawnActor(actor, new TileCoord(0, 0, 0)));

        var atkWithWeapon = actor.BaseAttackPower;
        var rootNode = actor.AssembledTree!.NodesById.Values.First(n => n.ParentNodeIds.Count == 0 && n.RequiredLevel <= actor.Level);

        loop.EnqueueIntent(actor.EntityId, new AllocateTreeNodeIntentPacket(rootNode.NodeId));
        var outbox = loop.StepSingleTick();

        Assert.Contains(rootNode.NodeId, actor.AllocatedTreeNodes);
        var atkAfterAlloc = actor.BaseAttackPower;
        Assert.True(atkAfterAlloc >= atkWithWeapon,
            $"Ataque após alocar nó ({atkAfterAlloc}) não pode perder o bônus da arma ({atkWithWeapon}).");
        Assert.Contains(outbox, e => e.TargetEntityId == actor.EntityId && e.Packet is VitalsAndCooldownDeltaPacket);

        // Ao desequipar a arma depois de alocar nó, o ataque cai apenas pelo bônus da arma (nunca abaixo do base)
        loop.EnqueueIntent(actor.EntityId, new EquipItemIntentPacket("itm_w1", Equip: false));
        loop.StepSingleTick();
        Assert.Equal(atkAfterAlloc - weapon.BonusAttack, actor.BaseAttackPower);
    }

    [Fact]
    public void DomainSureHitPulse_ShouldBeNegatedBySimpleDomainCountermeasure()
    {
        var content = LoadWorldContent();
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content))
        {
            PvpFeatureFlagOverride = true
        };
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var domainSkill = content.Skills.Values.First(s =>
            s.Targeting == SpatialTargetingMode.SpatialDomain &&
            s.Effects.Any(e => e.Op == RealtimeEffectOpKind.ExpandSpatialDomain && e.SureHitInsideDomain));

        var caster = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_dom_caster",
            Name = "Caster",
            Level = 30,
            Hp = 500,
            MaxHp = 500,
            PrimaryResource = 500,
            MaxPrimaryResource = 500
        };
        var defender = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_dom_def",
            Name = "Defender",
            Level = 30,
            Hp = 500,
            MaxHp = 500,
            PrimaryResource = 500,
            MaxPrimaryResource = 500
        };

        Assert.True(loop.TrySpawnActor(caster, new TileCoord(10, 0, 0)));
        Assert.True(loop.TrySpawnActor(defender, new TileCoord(11, 0, 0)));

        Assert.True(loop.TryActivateDomainCountermeasure(defender, DomainCountermeasureKind.SimpleDomain, content));
        var hpBefore = defender.Hp;

        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket(domainSkill.Id, GridDirection.East, defender.EntityId, new TileCoord(11, 0, 0)));
        for (var i = 0; i < 25; i++)
            loop.StepSingleTick();

        Assert.Equal(hpBefore, defender.Hp);
    }

    [Fact]
    public void ReverseHeal_ShouldRespectForbidSelfHealFromVow()
    {
        var content = LoadWorldContent();
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var actor = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_vow_heal",
            Name = "VowHealer",
            Level = 20,
            Hp = 100,
            MaxHp = 300,
            PrimaryResource = 300,
            MaxPrimaryResource = 300,
            EnergyControl = 80,
            ForbidSelfHealFromVow = true
        };
        Assert.True(loop.TrySpawnActor(actor, new TileCoord(0, 0, 0)));

        Assert.False(loop.TryCastReverseHeal(actor, actor.EntityId, content));
        Assert.Equal(100, actor.Hp);
    }

    [Fact]
    public void PacketCodec_ShouldRejectOversizedCountsInCharacterTreeSync()
    {
        // Monta frame malformado de CharacterTreeSync com vCount = int.MaxValue
        var payload = new List<byte>();
        void AddU16(ushort v) { payload.Add((byte)(v & 0xFF)); payload.Add((byte)(v >> 8)); }
        void AddI32(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); payload.AddRange(b); }
        void AddU64(ulong v) { var b = new byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(b, v); payload.AddRange(b); }

        AddU16(0); // VocationId = ""
        AddU64(1); // TreeSeed
        AddI32(0); // Spent
        AddI32(150); // MaxPts
        AddI32(0); // Respecs
        AddI32(100); // NextCost
        AddI32(int.MaxValue); // vCount abusivo!

        var frame = new byte[PacketCodec.HeaderSize + payload.Count];
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(0, 4), payload.Count);
        frame[4] = (byte)PacketOpcode.CharacterTreeSync;
        payload.CopyTo(frame, PacketCodec.HeaderSize);

        Assert.Throws<InvalidDataException>(() => PacketCodec.DecodeFrame(frame));
    }

    [Fact]
    public async Task FullCharacterCheckpoint_ShouldPersistInventoryGoldLevelAndPreserveDepot()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_full_ckpt_{Guid.NewGuid():N}.db");
        try
        {
            await using var store = new RelationalAccountStore(dbPath);
            var accId = await store.RegisterAccountAsync("persist_user", "Secret#123");
            var created = await store.CreateCharacterAsync(accId, "PersistHero", "breath_cadence", "umbral_vessel", new TileCoord(0, 0, 0));

            // Item no Depot deve ser preservado intacto pelo checkpoint de inventário/equipamentos
            var depotItem = await store.GrantItemAsync(created.CharacterId, "vital_elixir_flask", 10, "depot");
            await store.GrantItemAsync(created.CharacterId, "ether_draught_flask", 2, "inventory");

            var snapshot = new CharacterPersistenceSnapshot(
                created.CharacterId,
                new TileCoord(12, -4, -1),
                Level: 7,
                Xp: 345,
                Hp: 210,
                MaxHp: 260,
                Gold: 987,
                VocationId: "guerreiro",
                TreeSeed: 999UL,
                IndividualityIds: ["ind_a", "ind_b"],
                AllocatedNodeIds: ["node_1", "node_2"],
                RespecCount: 1,
                CarriedItems:
                [
                    new OwnedItemStack("itm_loot_1", "crimson_katana_1h", 1, EquipmentSlotKind.MainHand),
                    new OwnedItemStack("itm_loot_2", "vital_elixir_flask", 4, null)
                ]);

            store.EnqueueFullCharacterCheckpoint(snapshot);
            await store.FlushPendingWritesAsync();

            var reloaded = (await store.ListAccountCharactersAsync(accId)).Single();
            Assert.Equal(7, reloaded.Level);
            Assert.Equal(345, reloaded.Xp);
            Assert.Equal(987, reloaded.Gold);
            Assert.Equal(new TileCoord(12, -4, -1), reloaded.Position);
            Assert.Equal(["node_1", "node_2"], reloaded.AllocatedNodeIds);

            var items = await store.ListCharacterItemsAsync(created.CharacterId);
            Assert.Contains(items, i => i.InstanceId == depotItem.InstanceId && i.StorageLocation == "depot" && i.Quantity == 10);
            Assert.Contains(items, i => i.InstanceId == "itm_loot_1" && i.StorageLocation == "equipped" && i.EquippedSlot == EquipmentSlotKind.MainHand);
            Assert.Contains(items, i => i.InstanceId == "itm_loot_2" && i.StorageLocation == "inventory" && i.Quantity == 4);
            Assert.DoesNotContain(items, i => i.TemplateId == "ether_draught_flask");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }

    [Fact]
    public async Task TcpRealtimeServer_ShouldBlockDuplicateLoginOnSameCharacter()
    {
        var content = LoadWorldContent();
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_dup_login_{Guid.NewGuid():N}.db");
        try
        {
            await using var store = new RelationalAccountStore(dbPath);
            var accId = await store.RegisterAccountAsync("dup_user", "Secret#123");
            var created = await store.CreateCharacterAsync(accId, "SoloHero", "breath_cadence", "umbral_vessel", new TileCoord(0, 0, 0));

            await using var server = new TcpRealtimeServer(IPAddress.Loopback, 0, loop, store);
            server.StartAcceptLoop();

            await using var c1 = new TcpGameClient();
            await using var c2 = new TcpGameClient();
            await c1.ConnectAsync("127.0.0.1", server.Port);
            await c2.ConnectAsync("127.0.0.1", server.Port);

            await c1.SendAsync(new AuthenticateAccountPacket("dup_user", "Secret#123", content.ContentHash));
            await c2.SendAsync(new AuthenticateAccountPacket("dup_user", "Secret#123", content.ContentHash));

            Assert.IsType<AuthResultPacket>(await WaitForPacketAsync<AuthResultPacket>(c1));
            Assert.IsType<AuthResultPacket>(await WaitForPacketAsync<AuthResultPacket>(c2));

            await c1.SendAsync(new SelectCharacterPacket(created.CharacterId));
            var entered = await WaitForPacketAsync<EnterWorldPacket>(c1);
            Assert.NotNull(entered);

            // Segundo cliente tenta entrar no mesmo personagem já online -> deve ser rejeitado
            await c2.SendAsync(new SelectCharacterPacket(created.CharacterId));
            var rejected = await WaitForPacketAsync<AuthResultPacket>(c2);
            Assert.NotNull(rejected);
            Assert.False(rejected!.Success);
            Assert.Equal("auth.character_already_online", rejected.ErrorCodeI18nKey);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }

    private static async Task<T?> WaitForPacketAsync<T>(TcpGameClient client, int timeoutMs = 3000) where T : class, IWirePacket
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            while (client.TryDequeuePacket(out var pkt))
            {
                if (pkt is T match)
                    return match;
            }
            await Task.Delay(15);
        }
        return null;
    }
}
