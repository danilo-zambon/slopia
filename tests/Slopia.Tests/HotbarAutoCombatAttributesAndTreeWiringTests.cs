using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Client.Sprites;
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
            new CharacterAttributesSyncPacket(
                12, 18, 24, 2, 2, 1, 1, 1, 1, 42, 18, 135, 120, 9,
                DefensePoints: 2, MaxEnergyPoints: 1, CooldownHastePoints: 1, AttackSpeedPoints: 2,
                VitalRegenPoints: 1, CritDamagePoints: 1, MagicResistPoints: 1, LifestealPoints: 1,
                TenacityPoints: 1, DefensePenetrationPoints: 1, SummonPowerPoints: 1, EvasionPoints: 1,
                PhysicalMitigationPermille: 152, MagicDefense: 21, MagicMitigationPermille: 174,
                CritDamagePercent: 152, CooldownReductionPermille: 24, HpRegenPerSec: 4,
                AttackSpeedBonusPermille: 83, EffectiveAutoAttackMs: 1450, MoveSpeedBonusPermille: 22,
                SkillPowerBonusPermille: 10, LifestealPermille: 4, TenacityPermille: 10,
                DefensePenetrationPermille: 8, SummonPowerBonusPermille: 12, EvasionPermille: 4,
                StatusDurationPoints: 2, StatusDurationBonusPermille: 39,
                StatusPotencyPoints: 2, StatusPotencyBonusPermille: 39,
                SummonDurationPoints: 2, SummonDurationBonusPermille: 52)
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

        // Nível 5 = 10 pontos de atributo (2/nível até o nível 100!) e 5 pontos de árvore de habilidades!
        Assert.Equal(10, SixPathTreeEngine.ComputeMaxAttributePointsForLevel(hero.Level, content.TreeRules));
        Assert.Equal(5, SixPathTreeEngine.ComputeMaxSkillPointsForLevel(hero.Level, content.TreeRules));

        var baseDef = hero.BaseDefense;
        var baseMr = hero.BaseMagicDefense;
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Fortitude, 4));
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Might, 4));
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.MaxEnergy, 2));
        var outbox = loop.StepSingleTick();

        var expectedBonuses = AttributeScalingEngine.Compute(
            new CharacterAttributeAllocation(Might: 4, Fortitude: 4, MaxEnergy: 2),
            content.AttributeRules);
        Assert.Equal(baseMaxHp + expectedBonuses.MaxHpBonus, hero.MaxHp);
        Assert.Equal(baseAtk + expectedBonuses.AttackBonus, hero.BaseAttackPower);
        Assert.Equal(baseMaxRes + expectedBonuses.MaxEnergyBonus, hero.MaxPrimaryResource);
        // Isolamento estrito 1-para-1: Fortitude/Might/MaxEnergy NÃO alteram Defesa nem Resistência Mágica!
        Assert.Equal(baseDef, hero.BaseDefense);
        Assert.Equal(baseMr, hero.BaseMagicDefense);
        Assert.Equal(10, hero.AllocatedAttributes.TotalSpent);
        Assert.Contains(outbox, e => e.Packet is CharacterAttributesSyncPacket s && s.SpentPoints == 10 && s.MaxAttributePoints == 10);

        // Tentar gastar 11º ponto no nível 5 deve ser bloqueado pelo servidor
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Agility, 1));
        _ = loop.StepSingleTick();
        Assert.Equal(10, hero.AllocatedAttributes.TotalSpent);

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
        var indIds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(content.TreeRules.MaxIndividualities).ToList();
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

        // Escolhe 2 nós raiz ativos instantâneos da árvore do personagem
        var rootIds = hero.AssembledTree!.CenterRootNodeIds
            .Where(nid =>
            {
                var sid = hero.AssembledTree.NodesById[nid].GrantedSkillId;
                return !string.IsNullOrWhiteSpace(sid) && content.Skills[sid!].CastTimeMs == 0;
            })
            .Take(2)
            .ToList();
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

        // Apertar TAB novamente deve ciclar para o próximo inimigo mais próximo (3UL), ignorando o player (2UL) e o andar Z=-1 (5UL)
        var tabTarget2 = hud.SelectNearestNonPlayerEnemyTarget();
        Assert.Equal(3UL, tabTarget2);
        Assert.Equal(3UL, hud.LockedTargetId);

        // Apertar TAB mais uma vez volta ao início da lista (4UL)
        var tabTarget3 = hud.SelectNearestNonPlayerEnemyTarget();
        Assert.Equal(4UL, tabTarget3);

        // Sincroniza árvore com 1 nó ativo alocado (não-passivo) -> entra automaticamente na hotbar!
        var variant = content.TreeVariants.Values.First(v =>
            v.Nodes.Any(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId) &&
                             content.Skills.TryGetValue(n.GrantedSkillId, out var s) &&
                             !s.IsPassiveActivation));
        var activeNode = variant.Nodes.First(n =>
            !string.IsNullOrWhiteSpace(n.GrantedSkillId) &&
            content.Skills.TryGetValue(n.GrantedSkillId, out var s) &&
            !s.IsPassiveActivation);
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

    [Fact]
    public void AutoPotions_WorkOutOfCombatInPz_WorkWhileMovementLocked_PreferSelfPotion_AndAlternateHpAndMpWithoutStarvation()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var hero = new LiveActorState
        {
            EntityId = 77,
            CharacterId = "char_autopot_edge",
            Name = "AutoPotHero",
            Level = 10,
            Hp = 80,
            MaxHp = 200,
            PrimaryResource = 30,
            MaxPrimaryResource = 150
        };
        // Spawna DENTRO do Templo PZ (0,0,0), fora de combate e sem alvo travado!
        Assert.True(loop.TrySpawnActor(hero, StarterRegionMapBuilder.TempleSpawn));
        Assert.True(loop.Grid.IsProtectionZone(loop.GetActorPosition(hero.EntityId)!.Value));

        // Coloca mending_sigil_rune (TargetActor, 135 HP) + vital_elixir_flask (Self, 95 HP) + ether_draught_flask (Self, 85 MP)
        hero.CarriedItems.Add(new OwnedItemStack("rune_mend_1", "mending_sigil_rune", 2, null));
        hero.CarriedItems.Add(new OwnedItemStack("pot_hp_self", "vital_elixir_flask", 3, null));
        hero.CarriedItems.Add(new OwnedItemStack("pot_mp_self", "ether_draught_flask", 3, null));

        // 1. Fora de combate dentro da PZ, somente Auto-HP ligado (Auto-Combat OFF) -> deve beber vital_elixir_flask (Self) imediatamente!
        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(false, [], true, 65, false, 50)));
        _ = loop.StepSingleTick();

        Assert.True(hero.Hp > 80, "Auto-HP deve curar mesmo fora de combate e dentro de Protection Zone.");
        Assert.Equal(2, hero.CarriedItems.Single(i => i.InstanceId == "pot_hp_self").Quantity);
        Assert.Equal(2, hero.CarriedItems.Single(i => i.InstanceId == "rune_mend_1").Quantity);

        // 2. Em combate + sob controle de movimento (stun/root MovementLockedUntilTick) + ambos HP e MP baixos ->
        // deve beber poção MESMO stunado e alternar HP -> MP sem deixar MP morrer de fome!
        for (var t = 0; t < 25; t++) _ = loop.StepSingleTick(); // zera cooldown de item (1000ms)
        hero.Hp = 90; // 45% (abaixo de 65%, mas acima do crítico 25%)
        hero.PrimaryResource = 30; // 20% (abaixo de 50%)
        hero.MovementLockedUntilTick = loop.CurrentTick + 60; // 3s de root/stun!
        hero.LastAutoPotionWasHp = false;

        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(false, [], true, 65, true, 50)));

        // Primeiro disparo (sob stun!): bebe HP (1/3 -> 1 restante)
        _ = loop.StepSingleTick();
        Assert.Equal(1, hero.CarriedItems.Single(i => i.InstanceId == "pot_hp_self").Quantity);

        // Reduz HP novamente para 45% (simulando dano contínuo) e avança 1s de cooldown ainda sob stun:
        // como o último foi HP e HP não está crítico (<=25%), deve alternar para poção de MP!
        hero.Hp = 90;
        for (var t = 0; t < 22; t++) _ = loop.StepSingleTick();
        Assert.Equal(2, hero.CarriedItems.Single(i => i.InstanceId == "pot_mp_self").Quantity);
    }

    [Fact]
    public async Task DeathLevelLoss_PreservesEarnedPoints_DoesNotGrantDuplicatePointsOnRelevel_AndGrantsOnlyOnNewHighestLevel()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var indIds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(content.TreeRules.MaxIndividualities).ToList();
        var hero = new LiveActorState
        {
            EntityId = 88,
            CharacterId = "char_watermark",
            Name = "WatermarkHero",
            Level = 6,
            HighestLevelReached = 6,
            Xp = 0,
            Gold = 500
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", indIds, 54321UL));
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(12, 0, 0)));

        // Gasta 5 pontos de skill e 5 pontos de atributo no nível 6
        var allocRoots = hero.AssembledTree!.CenterRootNodeIds.Take(5).ToList();
        foreach (var nid in allocRoots)
            loop.EnqueueIntent(hero.EntityId, new AllocateTreeNodeIntentPacket(nid));
        loop.EnqueueIntent(hero.EntityId, new AllocateAttributePointIntentPacket((byte)StatAttribute.Might, 5));
        _ = loop.StepSingleTick();

        Assert.Equal(5, hero.AllocatedTreeNodes.Count);
        Assert.Equal(5, hero.AllocatedAttributes.TotalSpent);

        // Morre para um monstro forte e cai do nível 6 para o nível 5
        var killer = new LiveActorState
        {
            EntityId = 89,
            CharacterId = "mon_killer",
            Name = "KillerMon",
            IsMonster = true,
            Hp = 500,
            MaxHp = 500,
            BaseAttackPower = 9999
        };
        Assert.True(loop.TrySpawnActor(killer, new TileCoord(13, 0, 0)));
        hero.Hp = 1;
        hero.Xp = 0; // com 0 XP no nível 6, perda de 8% derruba para o nível 5!
        var deathOut = new List<OutboundEnvelope>();
        for (var t = 0; t < 40 && hero.Level == 6; t++)
            deathOut.AddRange(loop.StepSingleTick());

        Assert.Equal(5, hero.Level);
        Assert.Equal(6, hero.HighestLevelReached);
        // Remove o monstro matador (9999 ATQ) antes da etapa de re-up controlado para não interferir na morte/posicionamento
        loop.DespawnActor(killer.EntityId, []);
        // Pontos de skill e atributo NÃO foram perdidos na morte!
        Assert.Equal(5, hero.AllocatedTreeNodes.Count);
        Assert.Equal(5, hero.AllocatedAttributes.TotalSpent);
        var attrSyncAfterDeath = loop.BuildAttributesSyncPacket(hero);
        Assert.Equal(12, attrSyncAfterDeath.MaxAttributePoints);

        // Mata monstro fraco para upar de volta 5 -> 6 (nível já alcançado antes!)
        var xpToReach6 = AuthoritativeWorldLoop.XpForNextLevel(5);
        hero.Xp = xpToReach6 - 1;
        var weakMon = new LiveActorState
        {
            EntityId = 90,
            CharacterId = "mon_weak_1",
            Name = "Weak1",
            IsMonster = true,
            Hp = 1,
            MaxHp = 10,
            BaseDefense = 0
        };
        Assert.True(loop.TrySpawnActor(weakMon, new TileCoord(10, 0, 0)));
        Assert.True(loop.Grid.TryTeleportEntity(hero.EntityId, new TileCoord(9, 0, 0)));
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(weakMon.EntityId));
        for (var t = 0; t < 40 && hero.Level < 6; t++)
            _ = loop.StepSingleTick();

        Assert.Equal(6, hero.Level);
        Assert.Equal(6, hero.HighestLevelReached);
        // Ao voltar ao nível 6, NÃO ganha pontos extras (orçamento continua exatamente 12)!
        Assert.Equal(12, loop.BuildAttributesSyncPacket(hero).MaxAttributePoints);
        Assert.Equal(6, SixPathTreeEngine.ComputeMaxSkillPointsForLevel(Math.Max(hero.Level, hero.HighestLevelReached), content.TreeRules));

        // Agora upa 6 -> 7 (nível inédito até Nv.100!) -> DEVE ganhar +1 ponto de árvore e +2 pontos de atributo (total 14)!
        hero.Xp = AuthoritativeWorldLoop.XpForNextLevel(6) - 1;
        var weakMon2 = new LiveActorState
        {
            EntityId = 91,
            CharacterId = "mon_weak_2",
            Name = "Weak2",
            IsMonster = true,
            Hp = 1,
            MaxHp = 10,
            BaseDefense = 0
        };
        Assert.True(loop.TrySpawnActor(weakMon2, new TileCoord(10, 0, 0)));
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(weakMon2.EntityId));
        for (var t = 0; t < 40 && hero.Level < 7; t++)
            _ = loop.StepSingleTick();

        Assert.Equal(7, hero.Level);
        Assert.Equal(7, hero.HighestLevelReached);
        Assert.Equal(14, loop.BuildAttributesSyncPacket(hero).MaxAttributePoints);

        // Valida persistência SQLite v8 de highest_level_reached!
        var tempDb = Path.Combine(Path.GetTempPath(), $"slopia_v8_watermark_{Guid.NewGuid():N}.db");
        try
        {
            await using (var store = new RelationalAccountStore(tempDb))
            {
                var accId = await store.RegisterAccountAsync("v8_wm", "Senha#2026");
                var created = await store.CreateCharacterAsync(accId, "WmHero", "breath_cadence", "umbral_vessel", new TileCoord(0, 0, 0));
                await store.PersistFullCharacterCheckpointAsync(new CharacterPersistenceSnapshot(
                    created.CharacterId, new TileCoord(0, 0, 0), Level: 5, Xp: 10, Hp: 150, MaxHp: 150, Gold: 100,
                    "guerreiro", 1UL, indIds, [], 0, [], HighestLevelReached: 7));

                var reloaded = (await store.ListAccountCharactersAsync(accId)).Single();
                Assert.Equal(5, reloaded.Level);
                Assert.Equal(7, reloaded.HighestLevelReached);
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
    public void TibiaMiniFont_SupportsSmallMediumDefaultAndLargePresets_AndSettingsPacketRoundTripsFontSize()
    {
        Assert.Equal((byte)1, Slopia.Client.Graphics.TibiaMiniFont.FontSizePreset);

        var small1 = Slopia.Client.Graphics.TibiaMiniFont.GetEffectiveMetrics(1, presetOverride: 0);
        var med1 = Slopia.Client.Graphics.TibiaMiniFont.GetEffectiveMetrics(1, presetOverride: 1);
        var large1 = Slopia.Client.Graphics.TibiaMiniFont.GetEffectiveMetrics(1, presetOverride: 2);

        Assert.True(small1.DrawH < med1.DrawH && med1.DrawH < large1.DrawH);
        Assert.True(small1.DrawW < med1.DrawW && med1.DrawW < large1.DrawW);

        var intent = new UpdateCharacterSettingsIntentPacket(DisplayMode: 2, FontSize: 2);
        var decIntent = Assert.IsType<UpdateCharacterSettingsIntentPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(intent)));
        Assert.Equal((byte)2, decIntent.DisplayMode);
        Assert.Equal((byte)2, decIntent.FontSize);

        var sync = new CharacterSettingsSyncPacket(DisplayMode: 1, FontSize: 0);
        var decSync = Assert.IsType<CharacterSettingsSyncPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(sync)));
        Assert.Equal((byte)1, decSync.DisplayMode);
        Assert.Equal((byte)0, decSync.FontSize);
    }

    [Fact]
    public void AutoCombat_CastsTemporaryOverrideSkills_OnlyWhenTriggeringSkillIsInAutoCombatQueue()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var tempSkillA = basePayload.Skills.First(s => s.Scope == SkillScope.Tree && s.CastTimeMs == 0 && s.RangeSqm >= 1 && s.ResourceCost <= 30 && s.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectDamage));
        var tempSkillB = basePayload.Skills.First(s => s.Scope == SkillScope.Tree && s.CastTimeMs == 0 && s.Id != tempSkillA.Id && s.RangeSqm >= 1 && s.ResourceCost <= 30 && s.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectDamage));
        var fillerSkill = basePayload.Skills.First(s => s.Scope == SkillScope.Tree && s.CastTimeMs == 0 && s.Id != tempSkillA.Id && s.Id != tempSkillB.Id && s.RangeSqm >= 1 && s.ResourceCost <= 30);

        var overrideTriggerSkill = tempSkillA with
        {
            Id = "test_temp_form_override",
            Targeting = SpatialTargetingMode.Self,
            ExhaustGroupId = "special",
            TileMaskId = null,
            RangeSqm = 1,
            ResourceCost = 5,
            CastTimeMs = 0,
            CooldownMs = 8000,
            RequiresLineOfSight = false,
            Conditions = [],
            BindingVow = null,
            Choreography = null,
            Visual = tempSkillA.Visual with
            {
                PrimaryColorHex = "#12AB34",
                SecondaryColorHex = "#3456EF",
                AccentColorHex = "#FFEE11",
                Seed = 999881
            },
            ComposablePieces =
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P07_LoadoutFormAndBodyOverride,
                    LoadoutOverride: new LoadoutFormOverrideSpec(
                        FormOrLoadoutId: "test_form_bar",
                        TargetScope: OverrideTargetScope.Self,
                        DurationMs: 6000,
                        ReplacementSkillIds: [tempSkillA.Id, tempSkillB.Id],
                        MinCastsBeforeUnlock: 1))
            ]
        };

        var payloadWithTest = basePayload with { Skills = [.. basePayload.Skills, overrideTriggerSkill] };
        var content = ContentBundleCompiler.BuildImmutableSnapshot(payloadWithTest, "test_override_hash", revision: 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content))
        {
            EnforceTreeSkillUnlock = false
        };

        var hero = new LiveActorState
        {
            EntityId = 200,
            CharacterId = "char_override_auto",
            Name = "OverrideHero",
            Level = 20,
            Hp = 500,
            MaxHp = 500,
            PrimaryResource = 300,
            MaxPrimaryResource = 300
        };
        var target = new LiveActorState
        {
            EntityId = 201,
            CharacterId = "mon_override_dummy",
            Name = "Dummy",
            IsMonster = true,
            Hp = 5000,
            MaxHp = 5000
        };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(target, new TileCoord(11, 10, 0)));

        // CASO 1: overrideTriggerSkill ESTA na fila do Combate Automático ->
        // Combate Automático lança overrideTriggerSkill e em seguida lança automaticamente tempSkillA (da barra substituta)!
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(target.EntityId));
        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(true, [overrideTriggerSkill.Id, fillerSkill.Id], false, 65, false, 50)));

        var triggeredOverride = false;
        var autoCastTempSkill = false;
        for (var t = 0; t < 45; t++)
        {
            var outbox = loop.StepSingleTick();
            if (outbox.Any(e => e.Packet is VitalsAndCooldownDeltaPacket v && v.TriggeredSkillId == overrideTriggerSkill.Id))
                triggeredOverride = true;
            if (outbox.Any(e => e.Packet is VitalsAndCooldownDeltaPacket v && v.TriggeredSkillId == tempSkillA.Id))
                autoCastTempSkill = true;
        }

        Assert.True(triggeredOverride, "Combate automático deve conjurar a skill de transformação configurada na fila.");
        Assert.True(autoCastTempSkill, "Combate automático deve lançar automaticamente as skills temporárias substitutas quando a skill de origem está na fila.");

        // CASO 2: overrideTriggerSkill NAO está na fila do Combate Automático (só fillerSkill está na fila).
        // Jogador conjura overrideTriggerSkill manualmente -> barra fica temporariamente substituída, mas Combate Automático NÃO deve lançar tempSkillA nem tempSkillB!
        var hero2 = new LiveActorState
        {
            EntityId = 210,
            CharacterId = "char_override_manual",
            Name = "ManualOverrideHero",
            Level = 20,
            Hp = 500,
            MaxHp = 500,
            PrimaryResource = 300,
            MaxPrimaryResource = 300
        };
        Assert.True(loop.TrySpawnActor(hero2, new TileCoord(12, 10, 0)));
        loop.EnqueueIntent(hero2.EntityId, new SetTargetIntentPacket(target.EntityId));
        loop.EnqueueIntent(hero2.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(true, [fillerSkill.Id], false, 65, false, 50)));
        // Conjura a skill de substituição manualmente
        loop.EnqueueIntent(hero2.EntityId, new UseSkillIntentPacket(overrideTriggerSkill.Id, GridDirection.West, target.EntityId, null));
        _ = loop.StepSingleTick();

        Assert.Contains(tempSkillA.Id, hero2.ActiveOverrideSkillIds);
        Assert.Equal(overrideTriggerSkill.Id, hero2.ActiveOverrideSourceSkillId);

        var castTempWhenNotInAuto = false;
        for (var t = 0; t < 40; t++)
        {
            var outbox = loop.StepSingleTick();
            if (outbox.Any(e => e.TargetEntityId == hero2.EntityId && e.Packet is VitalsAndCooldownDeltaPacket v &&
                                (v.TriggeredSkillId == tempSkillA.Id || v.TriggeredSkillId == tempSkillB.Id)))
            {
                castTempWhenNotInAuto = true;
            }
        }

        Assert.False(castTempWhenNotInAuto, "Combate automático NÃO deve lançar skills substitutas se a skill que causou o efeito não estiver configurada no combate automático.");
    }

    [Fact]
    public void CrossFloorCombat_MonstersNeverAttackOrAggroAcrossDifferentFloors_AndStairsSyncPlayerZ()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var grid = new WorldGrid3D();
        StarterRegionMapBuilder.PopulateStarterRegion(grid);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), grid, rngSeed: 777);

        var hero = new LiveActorState
        {
            EntityId = 300,
            CharacterId = "char_floor_test",
            Name = "FloorHero",
            Level = 15,
            Hp = 500,
            MaxHp = 500,
            PrimaryResource = 200,
            MaxPrimaryResource = 200
        };
        var undergroundMob = new LiveActorState
        {
            EntityId = 301,
            CharacterId = "mon_z_minus_1",
            Name = "UndergroundMob",
            IsMonster = true,
            MonsterTemplateId = "ruin_sentinel",
            HomeSpawn = new TileCoord(21, 0, -1),
            Hp = 600,
            MaxHp = 600,
            BaseAttackPower = 55,
            AutoAttackRangeSqm = 4,
            AutoAttackIntervalTicks = 10,
            PreferredAiRangeSqm = 4,
            AggroRadiusSqm = 8
        };

        var spawnOutbox = new List<OutboundEnvelope>();
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(21, 0, 0), outbox: spawnOutbox));
        Assert.True(loop.TrySpawnActor(undergroundMob, new TileCoord(21, 0, -1), outbox: spawnOutbox));
        loop.SyncObserverAoi(hero, spawnOutbox);

        var hud = new TibiaClientHudState(content);
        hud.ApplyServerPacket(new EnterWorldPacket(hero.EntityId, 1, 20, new TileCoord(21, 0, 0), content.ContentHash), 0.0);
        foreach (var env in spawnOutbox.Where(e => e.TargetEntityId == hero.EntityId))
            hud.ApplyServerPacket(env.Packet, 0.0);

        Assert.Equal((sbyte)0, hud.Entities[hero.EntityId].LogicalPos.Z);
        Assert.DoesNotContain(undergroundMob.EntityId, hud.Entities.Keys);

        // Mesmo exatamente nas mesmas coordenadas (21, 0), em andares diferentes (Z=0 vs Z=-1),
        // o monstro nunca pode dar aggro nem causar dano, e travar alvo entre andares deve ser recusado.
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(undergroundMob.EntityId));
        for (var t = 0; t < 40; t++)
        {
            var ob = loop.StepSingleTick();
            foreach (var env in ob.Where(e => e.TargetEntityId == hero.EntityId))
                hud.ApplyServerPacket(env.Packet, t * 0.05);
        }

        Assert.Equal(0UL, hero.LockedTargetEntityId);
        Assert.Equal(0UL, undergroundMob.LockedTargetEntityId);
        Assert.Equal(500, hero.Hp);

        // Agora o jogador pisa em StairsDown em (22, 0, 0) -> deve descer para Z=-1 e sincronizar seu próprio LogicalPos.Z no cliente!
        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        var stairsOutbox = loop.StepSingleTick();

        var newPos = loop.GetActorPosition(hero.EntityId);
        Assert.NotNull(newPos);
        Assert.Equal((sbyte)-1, newPos!.Value.Z);
        Assert.Contains(stairsOutbox, e => e.TargetEntityId == hero.EntityId && e.Packet is EntitySpawnPacket sp && sp.EntityId == hero.EntityId && sp.Position.Z == -1);

        foreach (var env in stairsOutbox.Where(e => e.TargetEntityId == hero.EntityId))
            hud.ApplyServerPacket(env.Packet, 2.5);

        Assert.Equal((sbyte)-1, hud.Entities[hero.EntityId].LogicalPos.Z);
        Assert.Contains(undergroundMob.EntityId, hud.Entities.Keys);
    }

    [Fact]
    public void Monsters_NeverUseStairs_NeverVanishOnGentleLeash_AndKeepAoiVisibilityConsistent()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var grid = new WorldGrid3D();
        StarterRegionMapBuilder.PopulateStarterRegion(grid);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), grid, rngSeed: 888);

        // 1. Monstro próximo de StairsDown (22, 0, 0) perseguindo jogador no lado oposto NÃO pode pisar na escada nem mudar de andar!
        var hero = new LiveActorState { EntityId = 320, CharacterId = "chr_stairs_bait", Name = "BaitHero", Hp = 1500, MaxHp = 1500 };
        var stalker = new LiveActorState
        {
            EntityId = 321,
            CharacterId = "mon_near_stairs",
            Name = "NearStairsMob",
            IsMonster = true,
            MonsterTemplateId = "feral_stalker",
            HomeSpawn = new TileCoord(21, 0, 0),
            LeashRadiusSqm = 8,
            Hp = 300,
            MaxHp = 300,
            AggroRadiusSqm = 8,
            PreferredAiRangeSqm = 1
        };

        Assert.True(loop.TrySpawnActor(hero, new TileCoord(23, 0, 0)));
        Assert.True(loop.TrySpawnActor(stalker, new TileCoord(21, 0, 0)));
        loop.SyncObserverAoi(hero, []);

        for (var t = 0; t < 35; t++)
            _ = loop.StepSingleTick();

        var stalkerPos = loop.GetActorPosition(stalker.EntityId);
        Assert.NotNull(stalkerPos);
        Assert.Equal((sbyte)0, stalkerPos!.Value.Z);
        Assert.NotEqual(new TileCoord(22, 0, 0), stalkerPos.Value);

        // 2. Monstro comum que passa 2 sqm além de LeashRadiusSqm NÃO desaparece com EntityDespawnPacket: ele caminha de volta!
        Assert.True(loop.Grid.TryTeleportEntity(stalker.EntityId, new TileCoord(31, 0, 0))); // 10 sqm de HomeSpawn (Leash=8)
        var outboxAfterLeash = loop.StepSingleTick();
        Assert.DoesNotContain(outboxAfterLeash, e => e.Packet is EntityDespawnPacket d && d.EntityId == stalker.EntityId);
        Assert.Equal(0UL, stalker.LockedTargetEntityId);

        // 3. Ao mudar de andar e voltar, KnownAoiEntities de observadores permanece consistente (sem entidades invisíveis!)
        var watcher = new LiveActorState { EntityId = 322, CharacterId = "chr_watcher", Name = "Watcher", Hp = 500, MaxHp = 500 };
        Assert.True(loop.TrySpawnActor(watcher, new TileCoord(21, 1, 0)));
        var initWatchOut = new List<OutboundEnvelope>();
        loop.SyncObserverAoi(watcher, initWatchOut);
        Assert.Contains(hero.EntityId, watcher.KnownAoiEntities);

        // Hero desce a escada em (22, 0, 0) -> watcher deve receber despawn E remover hero de KnownAoiEntities
        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.West, 1));
        var downOut = loop.StepSingleTick();
        Assert.Equal((sbyte)-1, loop.GetActorPosition(hero.EntityId)!.Value.Z);
        Assert.Contains(downOut, e => e.TargetEntityId == watcher.EntityId && e.Packet is EntityDespawnPacket d && d.EntityId == hero.EntityId);
        Assert.DoesNotContain(hero.EntityId, watcher.KnownAoiEntities);

        // Hero volta para Z=0 pela escada em (22, 0, -1) -> watcher DEVE receber novo EntitySpawnPacket do hero!
        for (var wait = 0; wait < 8; wait++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.North, 2));
        var upOut = loop.StepSingleTick();
        Assert.Equal((sbyte)0, loop.GetActorPosition(hero.EntityId)!.Value.Z);
        Assert.Contains(upOut, e => e.TargetEntityId == watcher.EntityId && e.Packet is EntitySpawnPacket s && s.EntityId == hero.EntityId && s.Position.Z == 0);
        Assert.Contains(hero.EntityId, watcher.KnownAoiEntities);
    }

    [Fact]
    public void ClassicTibiaStairs_ResolveValidNativeSpritesInBothPacks()
    {
        Assert.Equal(StairsVisualPiece.StoneDown, GpuSpriteCache.ResolveStairsPiece(TerrainTileKind.StairsDown, 0, TerrainTileKind.Road));
        Assert.Equal(StairsVisualPiece.WoodDown, GpuSpriteCache.ResolveStairsPiece(TerrainTileKind.StairsDown, 1, TerrainTileKind.WoodFloor));
        Assert.Equal(StairsVisualPiece.StoneUp, GpuSpriteCache.ResolveStairsPiece(TerrainTileKind.StairsUp, -1, TerrainTileKind.DungeonFloor));
        Assert.Equal(StairsVisualPiece.WoodUp, GpuSpriteCache.ResolveStairsPiece(TerrainTileKind.StairsUp, 1, TerrainTileKind.WoodFloor));

        // Garante que nunca voltamos aos IDs bugados (4836 = vestido verde, 1385 = folha no otsp)
        foreach (var piece in Enum.GetValues<StairsVisualPiece>())
        {
            Assert.DoesNotContain(4836, GpuSpriteCache.GetStairsItemIdCandidates(piece, isFullPack: true));
            Assert.DoesNotContain(1385, GpuSpriteCache.GetStairsItemIdCandidates(piece, isFullPack: false));
            Assert.DoesNotContain(429, GpuSpriteCache.GetStairsItemIdCandidates(piece, isFullPack: false));
        }

        // Valida sprites reais no pacote OTSP (sempre presente no repositório)
        var otsp = SpritePackLoader.FallbackOtsp;
        Assert.NotNull(otsp);
        foreach (var piece in Enum.GetValues<StairsVisualPiece>())
        {
            var resolved = GpuSpriteCache.GetStairsItemIdCandidates(piece, isFullPack: false)
                .Any(id => otsp!.TryComposeItem(id, out var w, out var h, out var rgba) && w >= 32 && h >= 32 && rgba.Length == w * h * 4);
            Assert.True(resolved, $"OTSP deve resolver sprite válida para escada {piece}.");
        }

        // Valida sprites clássicas reais no pacote completo do Tibia (PixelArt/tibia1000) quando disponível
        var full = SpritePackLoader.LocalPixelArt;
        if (full is not null)
        {
            Assert.True(full.TryComposeItem(GpuSpriteCache.GetStairsItemIdCandidates(StairsVisualPiece.StoneDown, true)[0], out var dw, out var dh, out _));
            Assert.Equal(32, dw);
            Assert.Equal(32, dh);

            Assert.True(full.TryComposeItem(GpuSpriteCache.GetStairsItemIdCandidates(StairsVisualPiece.StoneUp, true)[0], out var uw, out var uh, out _));
            Assert.Equal(64, uw);
            Assert.Equal(64, uh);
        }
    }

    [Fact]
    public void MovementInput_SingleTapNeverWalksTwoSqms_WhileHoldingStillWalksSmoothly()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var hud = new TibiaClientHudState(content);
        hud.ApplyServerPacket(new EnterWorldPacket(1, 1, 20, new TileCoord(10, 10, 0), content.ContentHash), 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(1, "Hero", false, new TileCoord(10, 10, 0), GridDirection.South, 128, 1, 1, 100, 100), 0.0);

        // 1. Toque simples de 120ms na tecla D (60 FPS): 1 frame fresh + 7 frames ainda segurando + solta
        var sentCount = 0;
        var first = hud.RequestOrPumpBufferedMove(GridDirection.East, nowSec: 0.000, isFreshKeyPress: true);
        Assert.NotNull(first);
        sentCount++;

        // Servidor confirma passo #1 em 25ms (localhost)
        hud.ApplyServerPacket(new EntityStepPacket(1, new TileCoord(10, 10, 0), new TileCoord(11, 10, 0), GridDirection.East, 4), nowSec: 0.025);

        // Finger ainda sobre a tecla até 120ms (isFreshKeyPress = false)
        for (var ms = 16; ms <= 120; ms += 16)
        {
            if (hud.RequestOrPumpBufferedMove(GridDirection.East, nowSec: ms / 1000.0, isFreshKeyPress: false) is not null)
                sentCount++;
        }

        // Jogador solta a tecla em 125ms e espera até 400ms -> NUNCA pode disparar um 2º passo fantasma!
        for (var ms = 136; ms <= 400; ms += 16)
        {
            if (hud.RequestOrPumpBufferedMove(null, nowSec: ms / 1000.0, isFreshKeyPress: false) is not null)
                sentCount++;
        }
        Assert.Equal(1, sentCount);

        // 2. Segurar a tecla continuamente (0.500s -> 1.000s) deve continuar andando de forma fluida e parar sem passo extra ao soltar!
        var continuousCount = 0;
        var s1 = hud.RequestOrPumpBufferedMove(GridDirection.South, nowSec: 0.500, isFreshKeyPress: true);
        Assert.NotNull(s1);
        continuousCount++;
        hud.ApplyServerPacket(new EntityStepPacket(1, new TileCoord(11, 10, 0), new TileCoord(11, 11, 0), GridDirection.South, 4), nowSec: 0.520);

        for (var ms = 516; ms <= 950; ms += 16)
        {
            var pkt = hud.RequestOrPumpBufferedMove(GridDirection.South, nowSec: ms / 1000.0, isFreshKeyPress: false);
            if (pkt is not null)
            {
                continuousCount++;
                hud.ApplyServerPacket(new EntityStepPacket(1, new TileCoord(11, 10 + continuousCount - 1, 0), new TileCoord(11, 10 + continuousCount, 0), GridDirection.South, 4), nowSec: (ms + 20) / 1000.0);
            }
        }
        Assert.True(continuousCount >= 3, $"Segurar a tecla deve caminhar continuamente (enviados={continuousCount}).");

        // Solta a tecla -> nenhum passo extra depois de soltar!
        var countAtRelease = continuousCount;
        for (var ms = 966; ms <= 1400; ms += 16)
        {
            if (hud.RequestOrPumpBufferedMove(null, nowSec: ms / 1000.0, isFreshKeyPress: false) is not null)
                continuousCount++;
        }
        Assert.Equal(countAtRelease, continuousCount);
    }

    [Fact]
    public void CapacityBackpackSlots_GroundDropPickup_AndTwoHourCleanupWithFiveMinuteRedWarning()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        // 1. Capacidade (Cap) aumentada e 60 slots de mochila (10x6)
        Assert.Equal(3000, content.CombatRules.BaseCapacityOz);
        Assert.Equal(120, content.CombatRules.CapacityPerLevelOz);
        Assert.Equal(60, content.CombatRules.CapacityPerMightOz);
        Assert.Equal(60, EconomyPvpAndWorldRules.MaxBackpackSlots);
        Assert.Equal(3000, EconomyPvpAndWorldRules.CalculateMaxCapacityOz(1, 0, content.CombatRules));
        Assert.Equal(4380, EconomyPvpAndWorldRules.CalculateMaxCapacityOz(10, 5, content.CombatRules));

        // 1B. Quatro tamanhos de poção de Vida e de Mana (Pequena, Média, Grande e Extra Grande), todas mais leves e disponíveis no NPC Alquimista!
        string[] hpPotionIds = ["vital_elixir_flask", "vital_elixir_medium", "vital_elixir_large", "vital_elixir_extra_large"];
        string[] mpPotionIds = ["ether_draught_flask", "ether_draught_medium", "ether_draught_large", "ether_draught_extra_large"];
        var prevHpHeal = 0;
        var prevMpHeal = 0;
        var potionsStall = WorldZonesAndTradeLayout.FindStallByNpcId("npc_shop_potions")!;
        var stallCatalogIds = WorldZonesAndTradeLayout.GetStallItems(potionsStall, content).Select(i => i.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var id in hpPotionIds)
        {
            Assert.True(content.Items.TryGetValue(id, out var p), $"Poção de Vida '{id}' ausente no catálogo.");
            Assert.Contains(id, stallCatalogIds);
            Assert.True(p.RestoreHpAmount > prevHpHeal, $"Poção '{id}' deveria curar mais que o tamanho anterior ({p.RestoreHpAmount} <= {prevHpHeal}).");
            Assert.InRange(p.WeightOz, 1, 10);
            Assert.NotEqual(p.NameKey, content.Glossary.Resolve(p.NameKey));
            prevHpHeal = p.RestoreHpAmount;
        }
        foreach (var id in mpPotionIds)
        {
            Assert.True(content.Items.TryGetValue(id, out var p), $"Poção de Mana '{id}' ausente no catálogo.");
            Assert.Contains(id, stallCatalogIds);
            Assert.True(p.RestoreResourceAmount > prevMpHeal, $"Poção '{id}' deveria restaurar mais mana que o tamanho anterior ({p.RestoreResourceAmount} <= {prevMpHeal}).");
            Assert.InRange(p.WeightOz, 1, 10);
            Assert.NotEqual(p.NameKey, content.Glossary.Resolve(p.NameKey));
            prevMpHeal = p.RestoreResourceAmount;
        }
        Assert.Equal(3, content.Items["vital_elixir_flask"].WeightOz);
        Assert.Equal(3, content.Items["ether_draught_flask"].WeightOz);
        Assert.Equal(850, content.Items["vital_elixir_extra_large"].RestoreHpAmount);
        Assert.Equal(720, content.Items["ether_draught_extra_large"].RestoreResourceAmount);

        // 2. Codec round-trip dos novos pacotes de item no chão
        IWirePacket[] groundPackets =
        [
            new DropItemToGroundIntentPacket("inst_1", new TileCoord(11, 10, 0)),
            new PickupGroundItemIntentPacket("gitem_1"),
            new GroundItemSpawnPacket("gitem_1", new TileCoord(11, 10, 0), "vital_elixir_flask", 2874, 3),
            new GroundItemDespawnPacket("gitem_1")
        ];
        foreach (var pkt in groundPackets)
        {
            var decoded = PacketCodec.DecodeFrame(PacketCodec.Encode(pkt));
            Assert.Equal(pkt, decoded);
        }

        // 3. Constantes exatas: limpeza de 2 em 2h (144.000 ticks) e aviso 5 min antes (6.000 ticks)
        Assert.Equal(144_000UL, AuthoritativeWorldLoop.DefaultGroundCleanIntervalTicks);
        Assert.Equal(6_000UL, AuthoritativeWorldLoop.DefaultGroundCleanWarningLeadTicks);

        var grid = new WorldGrid3D();
        grid.SetTerrain(new TileCoord(12, 10, 0), TerrainTileKind.StoneWall);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), grid, rngSeed: 909)
        {
            GroundCleanIntervalTicks = 20,
            GroundCleanWarningLeadTicks = 5
        };

        var heroA = new LiveActorState { EntityId = 400, CharacterId = "chr_drop_a", Name = "Dropper", Level = 5, Hp = 300, MaxHp = 300 };
        var heroB = new LiveActorState { EntityId = 401, CharacterId = "chr_drop_b", Name = "Watcher", Level = 5, Hp = 300, MaxHp = 300 };
        heroA.CarriedItems.Add(new OwnedItemStack("pot_drop_1", "vital_elixir_flask", 3, null));
        heroA.CarriedItems.Add(new OwnedItemStack("helm_drop_1", "iron_vanguard_helm", 1, null));

        Assert.True(loop.TrySpawnActor(heroA, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(heroB, new TileCoord(11, 11, 0)));
        loop.SyncObserverAoi(heroA, []);
        loop.SyncObserverAoi(heroB, []);

        var hudA = new TibiaClientHudState(content);
        var hudB = new TibiaClientHudState(content);
        hudA.ApplyServerPacket(new EnterWorldPacket(heroA.EntityId, 1, 20, new TileCoord(10, 10, 0), content.ContentHash), 0.0);
        hudB.ApplyServerPacket(new EnterWorldPacket(heroB.EntityId, 1, 20, new TileCoord(11, 11, 0), content.ContentHash), 0.0);

        // Jogar item em parede sólida é bloqueado autoritativamente
        loop.EnqueueIntent(heroA.EntityId, new DropItemToGroundIntentPacket("pot_drop_1", new TileCoord(12, 10, 0)));
        _ = loop.StepSingleTick(); // tick 1
        Assert.Empty(loop.WorldGroundItems);
        Assert.Contains(heroA.CarriedItems, i => i.InstanceId == "pot_drop_1");

        // Arrastar item do inventário para tile livre (11, 10, 0) -> aparece no chão e replica via AOI!
        loop.EnqueueIntent(heroA.EntityId, new DropItemToGroundIntentPacket("pot_drop_1", new TileCoord(11, 10, 0)));
        var dropOut = loop.StepSingleTick(); // tick 2
        Assert.Single(loop.WorldGroundItems);
        Assert.DoesNotContain(heroA.CarriedItems, i => i.InstanceId == "pot_drop_1");
        foreach (var e in dropOut)
        {
            if (e.TargetEntityId == heroA.EntityId) hudA.ApplyServerPacket(e.Packet, 0.1);
            if (e.TargetEntityId == heroB.EntityId) hudB.ApplyServerPacket(e.Packet, 0.1);
        }
        Assert.Single(hudA.GroundItems);
        Assert.Single(hudB.GroundItems);
        var droppedId = loop.WorldGroundItems.Keys.Single();

        // Arrastar item do chão de volta para a mochila -> remove do chão e devolve ao inventário!
        loop.EnqueueIntent(heroA.EntityId, new PickupGroundItemIntentPacket(droppedId));
        var pickupOut = loop.StepSingleTick(); // tick 3
        Assert.Empty(loop.WorldGroundItems);
        Assert.Contains(heroA.CarriedItems, i => i.TemplateId == "vital_elixir_flask" && i.Quantity == 3);
        foreach (var e in pickupOut)
        {
            if (e.TargetEntityId == heroA.EntityId) hudA.ApplyServerPacket(e.Packet, 0.15);
            if (e.TargetEntityId == heroB.EntityId) hudB.ApplyServerPacket(e.Packet, 0.15);
        }
        Assert.Empty(hudA.GroundItems);
        Assert.Empty(hudB.GroundItems);

        // Joga o elmo no chão para testar aviso vermelho 5 min antes e limpeza automática no fim do ciclo!
        loop.EnqueueIntent(heroA.EntityId, new DropItemToGroundIntentPacket("helm_drop_1", new TileCoord(11, 10, 0)));
        var dropHelmOut = loop.StepSingleTick(); // tick 4
        foreach (var e in dropHelmOut)
        {
            if (e.TargetEntityId == heroA.EntityId) hudA.ApplyServerPacket(e.Packet, 0.2);
            if (e.TargetEntityId == heroB.EntityId) hudB.ApplyServerPacket(e.Packet, 0.2);
        }
        Assert.Single(loop.WorldGroundItems);

        // Avança até o tick do aviso (tick 15 = 20 - 5): ambos jogadores recebem aviso em vermelho na tela (Category == 3) e item ainda permanece no chão!
        var gotWarningA = false;
        var gotWarningB = false;
        while (loop.CurrentTick < 19)
        {
            var ob = loop.StepSingleTick();
            foreach (var e in ob)
            {
                if (e.TargetEntityId == heroA.EntityId)
                {
                    hudA.ApplyServerPacket(e.Packet, loop.CurrentTick * 0.05);
                    if (e.Packet is SystemLogMessagePacket s && s.Category == 3 && s.Message.Contains("5 minutos"))
                        gotWarningA = true;
                }
                if (e.TargetEntityId == heroB.EntityId)
                {
                    hudB.ApplyServerPacket(e.Packet, loop.CurrentTick * 0.05);
                    if (e.Packet is SystemLogMessagePacket s && s.Category == 3 && s.Message.Contains("5 minutos"))
                        gotWarningB = true;
                }
            }
        }
        Assert.True(gotWarningA && gotWarningB, "Todos os jogadores online devem receber o aviso em vermelho 5 minutos antes da limpeza.");
        Assert.NotNull(hudA.RedScreenAlertText);
        Assert.Contains("5 minutos", hudA.RedScreenAlertText!);
        Assert.Single(loop.WorldGroundItems);

        // Tick 20: limpeza executa e remove todos os itens do chão!
        var cleanOut = loop.StepSingleTick();
        foreach (var e in cleanOut)
        {
            if (e.TargetEntityId == heroA.EntityId) hudA.ApplyServerPacket(e.Packet, 1.0);
            if (e.TargetEntityId == heroB.EntityId) hudB.ApplyServerPacket(e.Packet, 1.0);
        }
        Assert.Empty(loop.WorldGroundItems);
        Assert.Empty(hudA.GroundItems);
        Assert.Empty(hudB.GroundItems);
    }

    [Fact]
    public void SkillTreeOrganization_ExclusiveUpgradesSubUpgrades_ColorLegend_AndOneSecondOutsideTooltip()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        // 1. Valida em TODAS as variantes curadas (Wave 1 + Wave 2 + Porão = 13 variantes) a hierarquia estrita:
        //    - Skills (Active/Keystone/Supreme) só têm pais Skills (ou raiz)
        //    - Melhorias Tier-1 só ficam ligadas à sua Skill dona
        //    - Sub-melhorias Tier-2 ("melhoria de uma melhoria") só ficam ligadas à sua Melhoria pai
        Assert.True(content.TreeVariants.Count >= 13, $"Esperava >= 13 variantes curadas na árvore, obteve {content.TreeVariants.Count}.");
        var totalTier1 = 0;
        var totalTier2 = 0;
        var observedCategories = new HashSet<SkillFocusCategory>();

        foreach (var variant in content.TreeVariants.Values)
        {
            var byId = variant.Nodes.ToDictionary(n => n.NodeId, StringComparer.Ordinal);
            var variantTier2 = 0;

            foreach (var node in variant.Nodes)
            {
                observedCategories.Add(SkillTreePresentationHelper.ClassifyNode(node, content));

                var isSkillNode = !string.IsNullOrWhiteSpace(node.GrantedSkillId);
                if (isSkillNode)
                {
                    Assert.False(string.IsNullOrWhiteSpace(node.GrantedSkillId));
                    foreach (var pid in node.ParentNodeIds)
                    {
                        var parent = byId[pid];
                        Assert.True(!string.IsNullOrWhiteSpace(parent.GrantedSkillId),
                            $"Skill '{node.NodeId}' não deve depender de melhoria '{pid}'.");
                    }
                }
                else
                {
                    var bind = SkillTreePresentationHelper.ParseUpgradeBinding(node.TargetModifierTag);
                    Assert.True(bind.HasOwnerSkill, $"Melhoria '{node.NodeId}' deve referenciar skill dona.");
                    Assert.Single(node.ParentNodeIds);
                    var parent = byId[node.ParentNodeIds[0]];

                    if (bind.IsSubUpgrade)
                    {
                        variantTier2++;
                        totalTier2++;
                        Assert.Equal(parent.NodeId, bind.ParentUpgradeNodeId);
                        Assert.True(string.IsNullOrWhiteSpace(parent.GrantedSkillId));
                        var parentBind = SkillTreePresentationHelper.ParseUpgradeBinding(parent.TargetModifierTag);
                        Assert.Equal(bind.OwnerSkillId, parentBind.OwnerSkillId);
                    }
                    else
                    {
                        totalTier1++;
                        Assert.True(!string.IsNullOrWhiteSpace(parent.GrantedSkillId),
                            $"Melhoria '{node.NodeId}' deve estar ligada somente à sua skill dona (pai atual: {parent.Kind}).");
                        Assert.Equal(parent.GrantedSkillId, bind.OwnerSkillId);
                    }
                }
            }

            if (!variant.IsPureSkillsOnlyTree)
                Assert.True(variantTier2 > 0, $"Variante '{variant.VariantId}' deve possuir nós de melhoria de melhoria.");
        }

        Assert.True(totalTier1 >= 53, $"Esperava >= 53 melhorias Tier-1 (obteve {totalTier1}).");
        Assert.True(totalTier2 >= 53, $"Esperava >= 53 sub-melhorias Tier-2 (obteve {totalTier2}).");

        // 2. Legenda de cores com 6 categorias distintas e explicação rica em português
        Assert.Equal(6, SkillTreePresentationHelper.LegendItems.Length);
        Assert.Equal(6, SkillTreePresentationHelper.LegendItems.Select(l => l.Color).Distinct().Count());
        Assert.True(observedCategories.Count >= 5, $"Esperava múltiplas categorias de cor na árvore (encontradas={observedCategories.Count}).");

        var sampleSkill = content.Skills.Values.First(s => s.Scope == SkillScope.Tree);
        var richExplain = SkillTreePresentationHelper.BuildRichSkillExplanation(sampleSkill, content);
        Assert.False(string.IsNullOrWhiteSpace(richExplain));
        Assert.Contains("SQM", SkillTreePresentationHelper.BuildSkillTacticalStatsLine(sampleSkill) + " SQM");

        // 3. Tooltip fora da Skill Tree só ativa após 1.0 segundo contínuo sobre a mesma skill
        var hud = new TibiaClientHudState(content);
        Assert.Null(hud.UpdateOutsideSkillHover(sampleSkill.Id, 10.00));
        Assert.Null(hud.UpdateOutsideSkillHover(sampleSkill.Id, 10.50));
        Assert.Null(hud.UpdateOutsideSkillHover(sampleSkill.Id, 10.99));
        Assert.Equal(sampleSkill.Id, hud.UpdateOutsideSkillHover(sampleSkill.Id, 11.00));
        Assert.Equal(sampleSkill.Id, hud.ActiveOutsideSkillTooltipId);

        // Trocar para outra skill reinicia o contador de 1s; sair limpa imediatamente
        var otherSkill = content.Skills.Values.First(s => s.Id != sampleSkill.Id);
        Assert.Null(hud.UpdateOutsideSkillHover(otherSkill.Id, 11.10));
        Assert.Null(hud.ActiveOutsideSkillTooltipId);
        Assert.Equal(otherSkill.Id, hud.UpdateOutsideSkillHover(otherSkill.Id, 12.15));
        Assert.Null(hud.UpdateOutsideSkillHover(null, 12.20));
        Assert.Null(hud.ActiveOutsideSkillTooltipId);
    }

    [Fact]
    public void TrainingArenaAndTradeHall_Teleports_ImmortalDummy_AndCategoryMerchantsWorkAuthoritatively()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        // 1. Round-trip do protocolo de loja de NPC
        var intentPkt = new NpcShopActionIntentPacket("npc_shop_potions", 1, "vital_elixir_flask", 5);
        Assert.Equal(intentPkt, PacketCodec.DecodeFrame(PacketCodec.Encode(intentPkt)));

        var catalogPkt = new NpcShopCatalogSyncPacket("npc_shop_potions", "POCOES & RUNAS - Alquimista Lira", "POCOES & RUNAS",
            [new NpcShopOfferWireEntry("vital_elixir_flask", 45, 20)]);
        var decodedCat = Assert.IsType<NpcShopCatalogSyncPacket>(PacketCodec.DecodeFrame(PacketCodec.Encode(catalogPkt)));
        Assert.Equal(catalogPkt.NpcId, decodedCat.NpcId);
        Assert.Equal(catalogPkt.ShopTitle, decodedCat.ShopTitle);
        Assert.Equal(catalogPkt.CategoryTag, decodedCat.CategoryTag);
        Assert.Equal(catalogPkt.Offers, decodedCat.Offers);

        var grid = new WorldGrid3D();
        StarterRegionMapBuilder.PopulateStarterRegion(grid);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), grid, rngSeed: 1234);
        loop.PopulateTrainingAndTradeWorldEntities();

        Assert.Equal(TerrainTileKind.TeleportPortal, grid.GetTerrain(WorldZonesAndTradeLayout.TempleToTrainingPortal));
        Assert.Equal(TerrainTileKind.TeleportPortal, grid.GetTerrain(WorldZonesAndTradeLayout.TempleToTradePortal));

        var hero = new LiveActorState
        {
            EntityId = 500,
            CharacterId = "chr_tp_tester",
            Name = "PortalTester",
            Level = 10,
            Gold = 5000,
            Hp = 400,
            MaxHp = 400,
            BaseAttackPower = 80
        };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(-3, -1, 0)));
        loop.SyncObserverAoi(hero, []);

        // 2. Pisa no teleporte TREINO (-3, -2, 0) -> chega na Arena de Treino perto do Boneco de Treino!
        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.North, 1));
        var tpTrainOut = loop.StepSingleTick();
        var trainPos = loop.GetActorPosition(hero.EntityId)!.Value;
        Assert.True(trainPos.ChebyshevDistance2D(WorldZonesAndTradeLayout.TrainingArrivalTile) <= 1);
        Assert.Contains(tpTrainOut, e => e.TargetEntityId == hero.EntityId && e.Packet is EntitySpawnPacket sp && sp.EntityId == hero.EntityId && sp.Position == trainPos);

        // Boneco de treino existe, recebe dano real, não ataca de volta e não morre!
        var dummyId = grid.GetOccupyingEntityId(WorldZonesAndTradeLayout.TrainingDummyPrimaryTile);
        Assert.NotNull(dummyId);
        var dummy = loop.GetActor(dummyId!.Value)!;
        Assert.True(dummy.IsTrainingDummy);
        Assert.True(loop.Grid.TryTeleportEntity(hero.EntityId, new TileCoord(60, 0, 0)));
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(dummy.EntityId));
        for (var t = 0; t < 25; t++)
            _ = loop.StepSingleTick();

        Assert.True(dummy.Hp < dummy.MaxHp, "Boneco de treino deve registrar dano dos ataques do jogador.");
        Assert.Equal(400, hero.Hp); // Boneco nunca revida!
        Assert.Equal(WorldZonesAndTradeLayout.TrainingDummyPrimaryTile, loop.GetActorPosition(dummy.EntityId));

        // 3. Retorna ao Templo e entra no teleporte COMERCIO (3, -2, 0)
        Assert.True(loop.Grid.TryTeleportEntity(hero.EntityId, new TileCoord(3, -1, 0)));
        for (var w = 0; w < 6; w++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(hero.EntityId, new MoveStepIntentPacket(GridDirection.North, 2));
        _ = loop.StepSingleTick();
        var tradePos = loop.GetActorPosition(hero.EntityId)!.Value;
        Assert.True(tradePos.ChebyshevDistance2D(WorldZonesAndTradeLayout.TradeArrivalTile) <= 1);
        Assert.True(grid.IsProtectionZone(tradePos));

        // 4. Todas as 5 bancadas possuem NPC atrás de ShopCounter com vitrines visíveis e categorias distintas
        Assert.Equal(5, WorldZonesAndTradeLayout.MerchantStalls.Count);
        foreach (var stall in WorldZonesAndTradeLayout.MerchantStalls)
        {
            Assert.All(stall.CounterTiles, ct => Assert.Equal(TerrainTileKind.ShopCounter, grid.GetTerrain(ct)));
            Assert.Equal(3, stall.CounterShowcaseSpriteIds.Count);
            var npcOcc = grid.GetOccupyingEntityId(stall.NpcPosition);
            Assert.NotNull(npcOcc);
            var npcActor = loop.GetActor(npcOcc!.Value)!;
            Assert.True(npcActor.IsNpc);
            // NPC não pode ser travado como alvo de combate!
            loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(npcActor.EntityId));
            _ = loop.StepSingleTick();
            Assert.Equal(0UL, hero.LockedTargetEntityId);
        }

        // 5. Abre loja de Poções e compra + vende autoritativamente respeitando anti-arbitragem (venda < compra)
        var potionStall = WorldZonesAndTradeLayout.FindStallByNpcId("npc_shop_potions")!;
        Assert.True(loop.Grid.TryTeleportEntity(hero.EntityId, new TileCoord(potionStall.NpcPosition.X, potionStall.NpcPosition.Y + 2, 0)));
        loop.EnqueueIntent(hero.EntityId, new NpcShopActionIntentPacket(potionStall.NpcId, 0, string.Empty, 0));
        var openOut = loop.StepSingleTick();
        var catalog = openOut.Select(e => e.Packet).OfType<NpcShopCatalogSyncPacket>().Single();
        Assert.Equal("POCOES & RUNAS", catalog.CategoryTag);
        Assert.NotEmpty(catalog.Offers);
        Assert.All(catalog.Offers, o => Assert.Equal(EquipmentSlotKind.Consumable, content.Items[o.ItemTemplateId].Slot));

        var offer = catalog.Offers.First(o => o.ItemTemplateId == "vital_elixir_flask");
        Assert.True(offer.SellPriceGold < offer.BuyPriceGold);

        var goldBeforeBuy = hero.Gold;
        loop.EnqueueIntent(hero.EntityId, new NpcShopActionIntentPacket(potionStall.NpcId, 1, offer.ItemTemplateId, 3));
        _ = loop.StepSingleTick();
        Assert.Equal(goldBeforeBuy - (offer.BuyPriceGold * 3), hero.Gold);
        var boughtStack = hero.CarriedItems.First(i => i.TemplateId == offer.ItemTemplateId);
        Assert.Equal(3, boughtStack.Quantity);

        var goldBeforeSell = hero.Gold;
        loop.EnqueueIntent(hero.EntityId, new NpcShopActionIntentPacket(potionStall.NpcId, 2, boughtStack.InstanceId, 1));
        _ = loop.StepSingleTick();
        Assert.Equal(goldBeforeSell + offer.SellPriceGold, hero.Gold);
        Assert.Equal(2, hero.CarriedItems.First(i => i.TemplateId == offer.ItemTemplateId).Quantity);
    }

    [Fact]
    public void PotionsHotkeyAndAutoPotion_WorkEvenAfterBindingVowSkill_AndTooltipTextNeverOverflows()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 4545)
        {
            EnforceTreeSkillUnlock = false
        };

        var hero = new LiveActorState
        {
            EntityId = 600,
            CharacterId = "chr_potion_fix",
            Name = "PotionHero",
            Level = 20,
            Hp = 100,
            MaxHp = 500,
            PrimaryResource = 20,
            MaxPrimaryResource = 200
        };
        hero.CarriedItems.Add(new OwnedItemStack("hp_stack", "vital_elixir_flask", 5, null));
        hero.CarriedItems.Add(new OwnedItemStack("mp_stack", "ether_draught_flask", 5, null));
        hero.CarriedItems.Add(new OwnedItemStack("mend_stack", "mending_sigil_rune", 2, null));

        var mob = new LiveActorState { EntityId = 601, CharacterId = "mon_dummy", Name = "Dummy", IsMonster = true, Hp = 500, MaxHp = 500 };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(mob, new TileCoord(11, 10, 0)));

        // Simula o jogador tendo conjurado uma skill com Voto Vinculativo que seta ForbidSelfHealFromVow = true!
        hero.ForbidSelfHealFromVow = true;
        hero.ForbidSelfHealFromVowUntilTick = loop.CurrentTick + 120;

        var hud = new TibiaClientHudState(content);
        hud.ApplyServerPacket(new EnterWorldPacket(hero.EntityId, 1, 20, new TileCoord(10, 10, 0), content.ContentHash), 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(hero.EntityId, hero.Name, false, new TileCoord(10, 10, 0), GridDirection.East, 128, 1, 1, hero.Hp, hero.MaxHp), 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(mob.EntityId, mob.Name, true, new TileCoord(11, 10, 0), GridDirection.West, 27, 1, 1, mob.Hp, mob.MaxHp), 0.0);
        hud.LockedTargetId = mob.EntityId;

        // 1. Hotkey de Poção de Vida (slot 5 = vital_elixir_flask) DEVE curar mesmo com ForbidSelfHealFromVow ativo!
        var hpHotPkt = hud.TriggerHotbarSlot(5, preferCrosshairOnTileItems: false);
        Assert.IsType<UseItemIntentPacket>(hpHotPkt);
        loop.EnqueueIntent(hero.EntityId, hpHotPkt!);
        _ = loop.StepSingleTick();
        Assert.True(hero.Hp > 100, "Hotkey de pocao de vida deve curar mesmo apos skill com Voto Vinculativo.");
        Assert.Equal(4, hero.CarriedItems.First(i => i.TemplateId == "vital_elixir_flask").Quantity);

        // Avança 21 ticks (1.05s > ItemUseCooldownMs) e testa Hotkey de Poção de Mana + splat "+85 MP"!
        for (var t = 0; t < 21; t++) _ = loop.StepSingleTick();
        var mpHotPkt = hud.TriggerHotbarSlot(6, preferCrosshairOnTileItems: false);
        Assert.IsType<UseItemIntentPacket>(mpHotPkt);
        loop.EnqueueIntent(hero.EntityId, mpHotPkt!);
        var mpOut = loop.StepSingleTick();
        Assert.True(hero.PrimaryResource > 20, "Hotkey de pocao de mana deve restaurar energia.");
        foreach (var e in mpOut.Where(x => x.TargetEntityId == hero.EntityId))
            hud.ApplyServerPacket(e.Packet, 1.5);
        Assert.Contains(hud.Splats, s => s.Text.Contains("MP"));

        // 2. Auto-Poção de Vida DEVE funcionar automaticamente mesmo com ForbidSelfHealFromVow ativo!
        for (var t = 0; t < 21; t++) _ = loop.StepSingleTick();
        hero.Hp = 80;
        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(false, [], AutoHpPotionEnabled: true, HpPotionThresholdPercent: 65, AutoMpPotionEnabled: true, MpPotionThresholdPercent: 65)));
        for (var t = 0; t < 5; t++) _ = loop.StepSingleTick();
        Assert.True(hero.Hp > 80, "Auto-pocao de vida deve curar automaticamente mesmo com ForbidSelfHealFromVow ativo.");

        // 3. Runa de cura (mending_sigil_rune) com monstro travado como alvo deve curar o JOGADOR, nunca o monstro!
        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(false, [], AutoHpPotionEnabled: false, HpPotionThresholdPercent: 65, AutoMpPotionEnabled: false, MpPotionThresholdPercent: 65)));
        for (var t = 0; t < 25; t++) _ = loop.StepSingleTick();
        hero.Hp = 100;
        mob.Hp = 200;
        loop.EnqueueIntent(hero.EntityId, new UseItemIntentPacket("mending_sigil_rune", mob.EntityId, new TileCoord(11, 10, 0)));
        _ = loop.StepSingleTick();
        Assert.True(hero.Hp > 100, "Runa de cura pura deve curar o jogador e nao o monstro alvo.");
        Assert.Equal(200, mob.Hp);

        // 4. ForbidSelfHealFromVow temporário de skill expira automaticamente após 120 ticks (6s)
        for (var t = 0; t < 125; t++) _ = loop.StepSingleTick();
        Assert.False(hero.ForbidSelfHealFromVow);

        // 5. Quebra de texto de explicação/tooltip JAMAIS ultrapassa maxW em nenhum tamanho de fonte (Pequeno, Médio, Grande)
        foreach (byte preset in new byte[] { 0, 1, 2 })
        {
            var stepX = TibiaMiniFont.GetEffectiveMetrics(scale: 1, presetOverride: preset).StepX;
            const int maxW = 300;
            foreach (var sk in content.Skills.Values.Take(40))
            {
                var desc = SkillTreePresentationHelper.BuildRichSkillExplanation(sk, content);
                var lines = SkillTreePresentationHelper.WrapLinesByCharWidth(desc + " PalavraGiganteSemEspacosParaTestarQuebraRigida1234567890", maxW, stepX);
                Assert.NotEmpty(lines);
                Assert.All(lines, ln => Assert.True(ln.Length * stepX <= maxW, $"Linha excedeu largura ({ln.Length * stepX} > {maxW}): '{ln}'"));
            }
        }
    }

    [Fact]
    public void AutoLoot_ToggleableOnOff_LootsOnKillAndProximity_RespectsPriority_AndPersists()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        // 1. Round-trip binário e persistência JSON (incluindo retrocompatibilidade com JSON antigo sem AutoLootEnabled)
        var wireCfg = new AutoCombatConfigWireData(false, ["sk_a"], true, 70, false, 45, AutoLootEnabled: true);
        var encoded = PacketCodec.Encode(new UpdateAutoCombatConfigIntentPacket(wireCfg));
        var decoded = PacketCodec.DecodeFrame(encoded);
        var decIntent = Assert.IsType<UpdateAutoCombatConfigIntentPacket>(decoded);
        Assert.True(decIntent.Config.AutoLootEnabled);

        var parsedNew = RelationalAccountStore.ParseAutoCombatJson(System.Text.Json.JsonSerializer.Serialize(wireCfg));
        Assert.True(parsedNew.AutoLootEnabled);
        var parsedLegacy = RelationalAccountStore.ParseAutoCombatJson("{\"AutoCombatEnabled\":true,\"SkillPriorityOrder\":[],\"AutoHpPotionEnabled\":false,\"HpPotionThresholdPercent\":65,\"AutoMpPotionEnabled\":false,\"MpPotionThresholdPercent\":50}");
        Assert.False(parsedLegacy.AutoLootEnabled);

        // 2. Toggle no HUD do cliente (OFF -> ON -> OFF)
        var hud = new TibiaClientHudState(content);
        Assert.False(hud.AutoCombatConfig.AutoLootEnabled);
        var onPkt = hud.ToggleAutoLoot();
        Assert.True(onPkt.Config.AutoLootEnabled);
        var offPkt = hud.ToggleAutoLoot();
        Assert.False(offPkt.Config.AutoLootEnabled);

        // 3. Ambiente de mundo real 20 Hz: Auto-Loot DESLIGADO não saqueia corpo
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 1337)
        {
            EnforceTreeSkillUnlock = false
        };

        var monsterTmpl = content.Monsters.Values.First(m => m.MaxGoldDrop > 0 && m.MinGoldDrop > 0);
        var hero = new LiveActorState
        {
            EntityId = 700,
            CharacterId = "chr_autoloot_hero",
            Name = "LootHero",
            Level = 30,
            Might = 30,
            Hp = 500,
            MaxHp = 500,
            PrimaryResource = 200,
            MaxPrimaryResource = 200,
            Gold = 0
        };
        var otherPlayer = new LiveActorState
        {
            EntityId = 701,
            CharacterId = "chr_other_player",
            Name = "OtherHero",
            Level = 30,
            Hp = 500,
            MaxHp = 500
        };
        var mob1 = new LiveActorState
        {
            EntityId = 710,
            CharacterId = "mob_loot_1",
            Name = "Slime1",
            IsMonster = true,
            MonsterTemplateId = monsterTmpl.Id,
            HomeSpawn = new TileCoord(11, 10, 0),
            Hp = 1,
            MaxHp = 100
        };
        var mobOther = new LiveActorState
        {
            EntityId = 711,
            CharacterId = "mob_loot_other",
            Name = "SlimeOther",
            IsMonster = true,
            MonsterTemplateId = monsterTmpl.Id,
            HomeSpawn = new TileCoord(10, 11, 0),
            Hp = 1,
            MaxHp = 100
        };

        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(otherPlayer, new TileCoord(9, 11, 0)));
        Assert.True(loop.TrySpawnActor(mob1, new TileCoord(11, 10, 0)));
        Assert.True(loop.TrySpawnActor(mobOther, new TileCoord(10, 11, 0)));

        // Hero mata mob1 com Auto-Loot DESLIGADO: corpo fica no chão, ouro continua 0
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(mob1.EntityId));
        loop.EnqueueIntent(otherPlayer.EntityId, new SetTargetIntentPacket(mobOther.EntityId));
        for (var t = 0; t < 25; t++) _ = loop.StepSingleTick();

        Assert.True(loop.WorldCorpses.Count >= 1, "Com Auto-Loot desligado o corpo do monstro deve permanecer no chao.");
        var goldBeforeEnable = hero.Gold;
        var itemsBeforeEnable = hero.CarriedItems.Count;

        // 4. Liga Auto-Loot: saqueia automaticamente o corpo do próprio herói (adjacente), mas NÃO saqueia corpo com prioridade de outro jogador!
        loop.EnqueueIntent(hero.EntityId, hud.ToggleAutoLoot());
        var outOn = new List<OutboundEnvelope>();
        for (var t = 0; t < 3; t++) outOn.AddRange(loop.StepSingleTick());

        Assert.True(hero.Gold > goldBeforeEnable || hero.CarriedItems.Count > itemsBeforeEnable, "Ao ligar Auto-Loot, deve saquear automaticamente corpo adjacente proprio.");
        Assert.Contains(outOn, e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket log && log.Message.Contains("Auto-Loot:", StringComparison.Ordinal));
        Assert.Contains(loop.WorldCorpses.Values, c => c.KillerCharacterId == otherPlayer.CharacterId);

        // 5. Abate à distância (4 SQMs) com Auto-Loot LIGADO: saqueia instantaneamente na morte!
        var mobRanged = new LiveActorState
        {
            EntityId = 712,
            CharacterId = "mob_loot_ranged",
            Name = "SlimeRanged",
            IsMonster = true,
            MonsterTemplateId = monsterTmpl.Id,
            HomeSpawn = new TileCoord(14, 10, 0),
            Hp = 1,
            MaxHp = 100
        };
        Assert.True(loop.TrySpawnActor(mobRanged, new TileCoord(14, 10, 0)));

        var rangedSkill = content.Skills.Values.First(s =>
            s.Effects.Any(e => e.Op == RealtimeEffectOpKind.DirectDamage && e.PotencyMultiplier > 0) &&
            s.RangeSqm >= 4 &&
            s.CastTimeMs == 0 &&
            s.ResourceCost <= hero.PrimaryResource &&
            (s.Targeting == SpatialTargetingMode.TargetLock || s.Targeting == SpatialTargetingMode.LinearProjectile));

        var goldBeforeRanged = hero.Gold;
        var itemsBeforeRanged = hero.CarriedItems.Sum(i => i.Quantity);
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket(rangedSkill.Id, GridDirection.East, mobRanged.EntityId, new TileCoord(14, 10, 0)));
        var rangedOut = new List<OutboundEnvelope>();
        for (var t = 0; t < 30; t++) rangedOut.AddRange(loop.StepSingleTick());

        Assert.True(
            hero.Gold > goldBeforeRanged || hero.CarriedItems.Sum(i => i.Quantity) > itemsBeforeRanged,
            "Com Auto-Loot ligado, abater monstro a distancia deve saquear automaticamente no momento da morte.");
        Assert.DoesNotContain(loop.WorldCorpses.Values, c => c.VictimCharacterId == mobRanged.CharacterId);
    }

    [Fact]
    public void FourPotionSizes_HealExactAmounts_LightweightCarry_ShopBuy20_AndAutoPotionPrioritizesLargest()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var grid = new WorldGrid3D();
        StarterRegionMapBuilder.PopulateStarterRegion(grid);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), grid, rngSeed: 8821);
        loop.PopulateTrainingAndTradeWorldEntities();

        var hero = new LiveActorState
        {
            EntityId = 801,
            CharacterId = "hero_potions_4tier",
            Name = "AlquimistaTeste",
            Level = 10,
            HighestLevelReached = 10,
            Gold = 25000,
            Hp = 200,
            MaxHp = 2000,
            PrimaryResource = 100,
            MaxPrimaryResource = 1500
        };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(-69, -3, 0)));

        // 1. Compra x20 Poções de Vida Extra Grandes (9 oz cada = 180 oz) no NPC Alquimista Lira
        loop.EnqueueIntent(hero.EntityId, new NpcShopActionIntentPacket("npc_shop_potions", 1, "vital_elixir_extra_large", 20));
        loop.StepSingleTick();
        var xlHpStack = hero.CarriedItems.FirstOrDefault(i => i.TemplateId == "vital_elixir_extra_large");
        Assert.NotNull(xlHpStack);
        Assert.Equal(20, xlHpStack!.Quantity);
        Assert.Equal(180, EconomyPvpAndWorldRules.CalculateCarriedWeightOz(hero.CarriedItems, content.Items));

        // 2. Testa cura exata dos 4 tamanhos de Poção de Vida (95, 240, 480, 850 HP)
        (string Id, int ExpectedHeal)[] hpTiers =
        [
            ("vital_elixir_flask", 95),
            ("vital_elixir_medium", 240),
            ("vital_elixir_large", 480),
            ("vital_elixir_extra_large", 850)
        ];
        foreach (var (id, expectedHeal) in hpTiers)
        {
            hero.CarriedItems.Clear();
            hero.CarriedItems.Add(new OwnedItemStack($"hp_{id}", id, 1, null));
            hero.Hp = 100;
            hero.NextItemUseAllowedTick = 0;
            loop.EnqueueIntent(hero.EntityId, new UseItemIntentPacket(id, hero.EntityId, null));
            loop.StepSingleTick();
            Assert.Equal(100 + expectedHeal, hero.Hp);
        }

        // 3. Testa restauração exata dos 4 tamanhos de Poção de Mana (85, 200, 400, 720 MP)
        (string Id, int ExpectedMp)[] mpTiers =
        [
            ("ether_draught_flask", 85),
            ("ether_draught_medium", 200),
            ("ether_draught_large", 400),
            ("ether_draught_extra_large", 720)
        ];
        foreach (var (id, expectedMp) in mpTiers)
        {
            hero.CarriedItems.Clear();
            hero.CarriedItems.Add(new OwnedItemStack($"mp_{id}", id, 1, null));
            hero.PrimaryResource = 50;
            hero.NextItemUseAllowedTick = 0;
            loop.EnqueueIntent(hero.EntityId, new UseItemIntentPacket(id, hero.EntityId, null));
            loop.StepSingleTick();
            Assert.Equal(50 + expectedMp, hero.PrimaryResource);
        }

        // 4. Auto-Poção com vários tamanhos na mochila escolhe primeiro a Extra Grande (+850 HP / +720 MP)!
        hero.CarriedItems.Clear();
        hero.CarriedItems.Add(new OwnedItemStack("hp_s", "vital_elixir_flask", 2, null));
        hero.CarriedItems.Add(new OwnedItemStack("hp_xl", "vital_elixir_extra_large", 1, null));
        hero.CarriedItems.Add(new OwnedItemStack("mp_s", "ether_draught_flask", 2, null));
        hero.CarriedItems.Add(new OwnedItemStack("mp_xl", "ether_draught_extra_large", 1, null));
        hero.Hp = 300;
        hero.PrimaryResource = 100;
        hero.NextItemUseAllowedTick = 0;
        hero.LastAutoPotionWasHp = false;

        loop.EnqueueIntent(hero.EntityId, new UpdateAutoCombatConfigIntentPacket(
            new AutoCombatConfigWireData(false, [], true, 70, true, 70, false)));
        loop.StepSingleTick();

        Assert.Equal(1150, hero.Hp); // 300 + 850 (Extra Grande!)
        Assert.DoesNotContain(hero.CarriedItems, i => i.TemplateId == "vital_elixir_extra_large");
        Assert.Contains(hero.CarriedItems, i => i.TemplateId == "vital_elixir_flask" && i.Quantity == 2);

        // Avança cooldown e consome a Poção de Mana Extra Grande (+720 MP, mais eventual regen passivo de PZ)!
        for (var t = 0; t < 25; t++)
            loop.StepSingleTick();
        Assert.InRange(hero.PrimaryResource, 820, 860); // 100 + 720 (+ regen passivo)
        Assert.DoesNotContain(hero.CarriedItems, i => i.TemplateId == "ether_draught_extra_large");
    }
}
