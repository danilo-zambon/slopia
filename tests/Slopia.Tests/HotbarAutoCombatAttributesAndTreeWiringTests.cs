using Microsoft.Xna.Framework.Input;
using Slopia.Client.UI;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class HotbarAutoCombatAttributesAndTreeWiringTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void PacketCodec_RoundTripsAllNewAttributeHotbarAndAutoCombatPackets()
    {
        IWirePacket[] packets =
        [
            new AllocateAttributePointIntentPacket((byte)StatAttribute.Focus, 2),
            new RespecAttributesIntentPacket(),
            new UpdateHotbarIntentPacket([
                new HotbarSlotWireEntry(0, (byte)HotbarSlotKind.Skill, "ratio_mark_incision", (int)Keys.R),
                new HotbarSlotWireEntry(1, (byte)HotbarSlotKind.ItemTemplate, "vital_elixir_flask", (int)Keys.T),
                new HotbarSlotWireEntry(2, (byte)HotbarSlotKind.Empty, string.Empty, (int)Keys.F3)
            ]),
            new CharacterHotbarSyncPacket([
                new HotbarSlotWireEntry(0, (byte)HotbarSlotKind.Skill, "ratio_mark_incision", (int)Keys.R)
            ]),
            new UpdateAutoCombatConfigIntentPacket(new AutoCombatConfigWireData(true, ["ratio_mark_incision", "ratio_seven_three_rupture"], true, 70, false, 45)),
            new AutoCombatConfigSyncPacket(new AutoCombatConfigWireData(false, ["ratio_mark_incision"], false, 60, true, 55)),
            new CharacterAttributesSyncPacket(12, 8, 12, 2, 2, 1, 1, 1, 1, 42, 18, 135, 120, 9)
        ];

        foreach (var pkt in packets)
        {
            var encoded = PacketCodec.Encode(pkt);
            var decoded = PacketCodec.DecodeFrame(encoded);
            Assert.Equal(pkt.Opcode, decoded.Opcode);
        }
    }

    [Fact]
    public void SeparateAttributes_GrantOnePointPerLevel_ApplyStatsAuthoritatively_AndSupportRespec()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        var indIds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(2).ToList();
        var hero = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "char_attr_1",
            Name = "AttrHero",
            Level = 5,
            Gold = 500
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", indIds, 12345UL));
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));

        var baseMaxHp = hero.MaxHp;
        var baseAtk = hero.BaseAttackPower;
        var baseMaxRes = hero.MaxPrimaryResource;

        // Nível 5 = exatamente 5 pontos de atributo e 5 pontos de skill!
        Assert.Equal(5, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(hero.Level, content.TreeRules));
        Assert.Equal(5, SixPathTreeEngine.ComputeMaxSkillPointsForLevel(hero.Level, content.TreeRules));

        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Fortitude, 2));
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Might, 2));
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Focus, 1));
        var outbox = loop.StepSingleTick();

        Assert.Equal(baseMaxHp + 50, hero.MaxHp);
        Assert.Equal(baseAtk + 8, hero.BaseAttackPower);
        Assert.Equal(baseMaxRes + 15, hero.MaxPrimaryResource);
        Assert.Equal(5, hero.AllocatedAttributes.TotalSpent);
        Assert.Contains(outbox, e => e.Packet is CharacterAttributesSyncPacket s && s.SpentPoints == 5 && s.MaxAttributePoints == 5);

        // Tentar gastar 6º ponto no nível 5 deve ser bloqueado pelo servidor
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Agility, 1));
        _ = loop.StepSingleTick();
        Assert.Equal(5, hero.AllocatedAttributes.TotalSpent);

        // Respec de atributos devolve todos os pontos e cobra 100g
        loop.EnqueueIntent(hero.EntityId, new RespecAttributesIntentPacket());
        _ = loop.StepSingleTick();
        Assert.Equal(0, hero.AllocatedAttributes.TotalSpent);
        Assert.Equal(400, hero.Gold);
        Assert.Equal(baseMaxHp, hero.MaxHp);
    }

    [Fact]
    public void TreeSkillUnlockValidation_BlocksUnownedTreeSkill_AndAppliesTreeEffectsAndAutoCombatPriorityAndAutoPotions()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        var indIds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(2).ToList();
        var hero = new LiveActorState
        {
            EntityId = 10,
            CharacterId = "char_auto_1",
            Name = "AutoHero",
            Level = 20,
            Gold = 1000
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", indIds, 99999UL));
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));

        // Adiciona poções de vida e mana no inventário
        hero.CarriedItems.Add(new OwnedItemStack("pot_hp_1", "vital_elixir_flask", 2, null));
        hero.CarriedItems.Add(new OwnedItemStack("pot_mp_1", "ether_draught_flask", 2, null));

        // Monstro adjacente como alvo
        var target = new LiveActorState
        {
            EntityId = 20,
            CharacterId = "mon_dummy",
            Name = "Dummy",
            IsMonster = true,
            Hp = 2000,
            MaxHp = 2000
        };
        Assert.True(loop.TrySpawnActor(target, new TileCoord(11, 10, 0)));

        // Escolhe 2 nós raiz ativos da árvore do personagem
        var rootIds = hero.AssembledTree!.CenterRootNodeIds.Take(2).ToList();
        var skill1 = hero.AssembledTree.NodesById[rootIds[0]].GrantedSkillId!;
        var skill2 = hero.AssembledTree.NodesById[rootIds[1]].GrantedSkillId!;

        // 1. Antes de alocar na árvore, conjurar skill1 é bloqueado autoritativamente!
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(target.EntityId));
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket(skill1, GridDirection.East, target.EntityId, new TileCoord(11, 10, 0)));
        var blockedOut = loop.StepSingleTick();
        Assert.Contains(blockedOut, e => e.Packet is SystemLogMessagePacket s && s.Message.Contains("desbloquear", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(blockedOut, e => e.Packet is VitalsAndCooldownDeltaPacket v && v.TriggeredSkillId == skill1);

        // 2. Aloca os dois nós na árvore -> agora ambas as skills ficam desbloqueadas!
        loop.EnqueueIntent(hero.EntityId, new AllocateTreeNodeIntentPacket(rootIds[0]));
        loop.EnqueueIntent(hero.EntityId, new AllocateTreeNodeIntentPacket(rootIds[1]));
        _ = loop.StepSingleTick();
        Assert.Contains(skill1, hero.UnlockedTreeSkillIds);
        Assert.Contains(skill2, hero.UnlockedTreeSkillIds);

        // 3. Configura Combate Automático na ordem [skill2, skill1] (skill2 tem prioridade #1!) + SOMENTE Auto-HP ligado (Auto-MP desligado!)
        hero.Hp = (int)(hero.MaxHp * 0.40);
        hero.PrimaryResource = (int)(hero.MaxPrimaryResource * 0.30);
        var mpBefore = hero.PrimaryResource;
        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(
                AutoCombatEnabled: true,
                SkillPriorityOrder: [skill2, skill1],
                AutoHpPotionEnabled: true,
                HpPotionThresholdPercent: 65,
                AutoMpPotionEnabled: false,
                MpPotionThresholdPercent: 50)));

        var autoOut = loop.StepSingleTick();

        // Auto-HP bebeu poção de vida, mas Auto-MP (desligado!) NÃO consumiu poção de mana!
        Assert.True(hero.Hp > (int)(hero.MaxHp * 0.40));
        Assert.Equal(1, hero.CarriedItems.Single(i => i.InstanceId == "pot_hp_1").Quantity);
        Assert.Equal(2, hero.CarriedItems.Single(i => i.InstanceId == "pot_mp_1").Quantity);

        // Combate automático disparou skill2 (prioridade #1) primeiro!
        Assert.Contains(autoOut, e => e.Packet is VitalsAndCooldownDeltaPacket v && v.TriggeredSkillId == skill2);

        // Agora liga SOMENTE Auto-MP e avança cooldown de item -> deve beber poção de mana!
        hero.PrimaryResource = Math.Min(mpBefore, (int)(hero.MaxPrimaryResource * 0.25));
        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(
                AutoCombatEnabled: false,
                SkillPriorityOrder: [skill2, skill1],
                AutoHpPotionEnabled: false,
                HpPotionThresholdPercent: 65,
                AutoMpPotionEnabled: true,
                MpPotionThresholdPercent: 50)));
        for (var t = 0; t < 25; t++)
            _ = loop.StepSingleTick();

        Assert.Equal(1, hero.CarriedItems.Single(i => i.InstanceId == "pot_mp_1").Quantity);
    }

    [Fact]
    public async Task SqlitePersistence_RoundTripsAllocatedAttributes_CustomHotbarAndKeybinds_AndAutoCombatConfig()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"slopia_v7_persist_{Guid.NewGuid():N}.db");
        try
        {
            await using (var store = new RelationalAccountStore(tempDb))
            {
                var accId = await store.RegisterAccountAsync("v7_tester", "Senha#2026");
                var created = await store.CreateCharacterAsync(accId, "PersistHero", "breath_cadence", "umbral_vessel", new TileCoord(0, 0, 0));

                var attrs = new CharacterAttributeAllocation(Might: 3, Fortitude: 2, Focus: 1, Willpower: 1, Agility: 2, Precision: 1);
                var hotbar = new List<HotbarSlotWireEntry>
                {
                    new(0, (byte)HotbarSlotKind.Skill, "ratio_mark_incision", (int)Keys.R),
                    new(1, (byte)HotbarSlotKind.ItemTemplate, "vital_elixir_flask", (int)Keys.T)
                };
                var autoCfg = new AutoCombatConfigWireData(true, ["ratio_mark_incision"], true, 70, true, 40);

                await store.PersistFullCharacterCheckpointAsync(new CharacterPersistenceSnapshot(
                    created.CharacterId,
                    new TileCoord(5, 5, 0),
                    10,
                    120,
                    250,
                    250,
                    500,
                    "guerreiro",
                    42UL,
                    ["ind_proporcao_corte"],
                    [],
                    0,
                    [],
                    FightStance.Offensive,
                    ChaseMode.Chase,
                    120,
                    120,
                    128,
                    1,
                    attrs,
                    hotbar,
                    autoCfg));

                var reloaded = (await store.ListAccountCharactersAsync(accId)).Single();
                Assert.Equal(attrs, reloaded.AllocatedAttributes);
                Assert.Equal(2, reloaded.HotbarSlots!.Count);
                Assert.Equal((int)Keys.R, reloaded.HotbarSlots[0].KeyCode);
                Assert.Equal("ratio_mark_incision", reloaded.HotbarSlots[0].TargetId);
                Assert.True(reloaded.AutoCombatConfig!.AutoCombatEnabled);
                Assert.True(reloaded.AutoCombatConfig.AutoHpPotionEnabled);
                Assert.Equal(70, reloaded.AutoCombatConfig.HpPotionThresholdPercent);
                Assert.True(reloaded.AutoCombatConfig.AutoMpPotionEnabled);
                Assert.Equal(40, reloaded.AutoCombatConfig.MpPotionThresholdPercent);
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(tempDb)) File.Delete(tempDb);
            if (File.Exists(tempDb + "-wal")) File.Delete(tempDb + "-wal");
            if (File.Exists(tempDb + "-shm")) File.Delete(tempDb + "-shm");
        }
    }

    [Fact]
    public void ClientHud_TabTargetsNearestNonPlayerEnemy_AndCustomHotbarSurvivesOverrideAndTreeSync()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var hud = new TibiaClientHudState(content);
        hud.ApplyServerPacket(new EnterWorldPacket(1, 1, 20, new TileCoord(10, 10, 0), content.ContentHash), 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(1, "SelfHero", false, new TileCoord(10, 10, 0), GridDirection.South, 128, 1, 1, 150, 150), 0.0);
        // Outro jogador muito próximo (dist 1) — TAB deve IGNORAR jogadores!
        hud.ApplyServerPacket(new EntitySpawnPacket(2, "OtherPlayer", false, new TileCoord(11, 10, 0), GridDirection.South, 128, 1, 1, 150, 150), 0.0);
        // Monstro distante (dist 5)
        hud.ApplyServerPacket(new EntitySpawnPacket(3, "FarMonster", true, new TileCoord(15, 10, 0), GridDirection.West, 27, 1, 1, 140, 140), 0.0);
        // Monstro mais próximo no mesmo andar (dist 2)
        hud.ApplyServerPacket(new EntitySpawnPacket(4, "NearMonster", true, new TileCoord(12, 10, 0), GridDirection.West, 27, 1, 1, 140, 140), 0.0);
        // Monstro no andar de baixo (dist 1 mas Z = -1) — TAB deve ignorar!
        hud.ApplyServerPacket(new EntitySpawnPacket(5, "BelowMonster", true, new TileCoord(10, 11, -1), GridDirection.West, 27, 1, 1, 140, 140), 0.0);

        var tabTarget = hud.SelectNearestNonPlayerEnemyTarget();
        Assert.Equal(4UL, tabTarget);
        Assert.Equal(4UL, hud.LockedTargetId);

        // Sincroniza árvore com 1 nó ativo alocado -> entra automaticamente na hotbar!
        var variant = content.TreeVariants.Values.First();
        var activeNode = variant.Nodes.First(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId));
        var unlockedSkillId = activeNode.GrantedSkillId!;
        hud.ApplyServerPacket(new CharacterTreeSyncPacket(
            "guerreiro", 1UL, 1, 10, 0, 250,
            [variant.VariantId], [activeNode.NodeId], []), 0.1);

        Assert.Contains(hud.Hotbar, h => h.Kind == HotbarSlotKind.Skill && h.TargetId == unlockedSkillId);

        // Personaliza atalho do slot 0 para tecla R e skill desbloqueada
        hud.SetHotbarSlotBinding(0, HotbarSlotKind.Skill, unlockedSkillId);
        hud.SetHotbarSlotKey(0, Keys.R);
        Assert.Equal(Keys.R, hud.Hotbar[0].BoundKey);

        // Ativa override temporário de barra (transformação) e depois desativa -> deve RESTAURAR a hotbar personalizada (tecla R + skill)!
        hud.ApplyServerPacket(new SkillBarOverrideDeltaPacket(1, "form_test", true, [content.Skills.Keys.First()]), 0.2);
        Assert.Equal(Keys.F1, hud.Hotbar[0].BoundKey);
        hud.ApplyServerPacket(new SkillBarOverrideDeltaPacket(1, string.Empty, false, []), 0.3);
        Assert.Equal(Keys.R, hud.Hotbar[0].BoundKey);
        Assert.Equal(unlockedSkillId, hud.Hotbar[0].TargetId);
    }
}
