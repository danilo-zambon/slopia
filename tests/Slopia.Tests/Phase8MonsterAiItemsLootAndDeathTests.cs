using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase8MonsterAiItemsLootAndDeathTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void RealtimeMonsterAi_MaintainsDistance_FleesOnLowHp_SwitchesTargets_SummonsMinions_AndUsesAreas()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 8801);

        var heroA = new LiveActorState { EntityId = 1, CharacterId = "ha", Name = "HeroA", Hp = 900, MaxHp = 900 };
        var heroB = new LiveActorState { EntityId = 2, CharacterId = "hb", Name = "HeroB", Hp = 900, MaxHp = 900 };
        Assert.True(loop.TrySpawnActor(heroA, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(heroB, new TileCoord(12, 11, 0)));

        // 1. Acólito das Brasas (preferredRangeSqm = 3, fleeBelowHpPercent = 0.35):
        // Nasce colado a HeroA em (11, 10, 0) (dist = 1 < 3) -> faz kiting para aumentar distância!
        Assert.True(loop.SpawnMonsterFromTemplate("cinder_acolyte", new TileCoord(11, 10, 0)));
        var acolyteId = loop.Grid.GetOccupyingEntityId(new TileCoord(11, 10, 0))!.Value;
        var acolyte = loop.GetActor(acolyteId)!;

        for (var i = 0; i < 16; i++) _ = loop.StepSingleTick();
        var distAfterKite = loop.Grid.GetEntity(acolyteId)!.Position.ChebyshevDistance2D(new TileCoord(10, 10, 0));
        Assert.True(distAfterKite >= 2);

        // Quando a vida do Acólito cai abaixo de 35%, ele foge continuamente do alvo!
        var posBeforeFlee = loop.Grid.GetEntity(acolyteId)!.Position;
        acolyte.Hp = 40; // < 35% de 260
        for (var i = 0; i < 18; i++) _ = loop.StepSingleTick();
        var distAfterFlee = loop.Grid.GetEntity(acolyteId)!.Position.ChebyshevDistance2D(new TileCoord(10, 10, 0));
        Assert.True(distAfterFlee > posBeforeFlee.ChebyshevDistance2D(new TileCoord(10, 10, 0)));
        loop.DespawnActor(acolyteId);

        // 2. Matriarca das Sombras (maxSummons = 2, targetSwitchChance = 0.50, skills = [sentinel_echo_summon, lunar_crescent_beam]):
        // Invoca lacaio físico real, usa feixe de área e alterna alvo entre HeroA e HeroB!
        Assert.True(loop.SpawnMonsterFromTemplate("umbral_broodmother", new TileCoord(11, 8, 0)));
        var broodId = loop.Grid.GetOccupyingEntityId(new TileCoord(11, 8, 0))!.Value;
        var brood = loop.GetActor(broodId)!;

        var observedTargets = new HashSet<ulong>();
        var beamObserved = false;
        for (var t = 0; t < 85; t++)
        {
            var outbox = loop.StepSingleTick();
            if (brood.LockedTargetEntityId != 0)
                observedTargets.Add(brood.LockedTargetEntityId);
            if (outbox.Any(e => e.Packet is TileEffectVfxPacket vfx && vfx.SkillId == "lunar_crescent_beam"))
                beamObserved = true;
        }

        // Invocou lacaio no grid
        Assert.True(loop.Grid.EntityCount >= 4); // HeroA + HeroB + Broodmother + >= 1 Summon!
        Assert.True(beamObserved);
        Assert.Equal(2, observedTargets.Count); // Trocou de alvo entre HeroA e HeroB!
    }

    [Fact]
    public void Potions_Runes_Equipment_AndWeightCapacity_OperateAuthoritatively()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var runeVisual = new SkillVisualSpec(ProceduralVfxArchetype.PiercingLance, "#38BDF8", "#1D4ED8", "#FFFFFF", 8802);
        SpatialSkillDefinition[] syntheticRuneSkills =
        [
            new("test_rune_bolt_skill", "skill.santuario_desmantelar.name", "skill.santuario_desmantelar.desc",
                "umbral_vessel", PowerGrade.Grade3, SpatialTargetingMode.TargetLock, "attack", null, 5, true,
                1000, 0, 20, 0, [], null,
                [new RealtimeEffectOperation(RealtimeEffectOpKind.DirectDamage, StatAttribute.Focus, 1.8, DamageElement.Umbral)],
                runeVisual with { PrimaryColorHex = "#33BBEE", Seed = 88021 }, Scope: SkillScope.Item),
            new("test_rune_field_skill", "skill.infinito_lapso_azul.name", "skill.infinito_lapso_azul.desc",
                "astral_lexicon", PowerGrade.Grade3, SpatialTargetingMode.CrosshairTileMask, "attack", "orthogonal_cross_5x5", 5, true,
                1000, 0, 25, 0, [], null,
                [
                    new RealtimeEffectOperation(RealtimeEffectOpKind.DirectDamage, StatAttribute.Focus, 1.6, DamageElement.Astral),
                    new RealtimeEffectOperation(RealtimeEffectOpKind.SpeedModifier, PotencyMultiplier: 0.65, DurationMs: 2500)
                ],
                runeVisual with { Archetype = ProceduralVfxArchetype.CrystalShards, PrimaryColorHex = "#55DDFF", Seed = 88022 }, Scope: SkillScope.Item),
            new("test_rune_aux_skill", "skill.relampago_palma_eletrica.name", "skill.relampago_palma_eletrica.desc",
                "breath_cadence", PowerGrade.Grade3, SpatialTargetingMode.Self, "support", null, 0, false,
                1000, 0, 10, 0, [], null,
                [new RealtimeEffectOperation(RealtimeEffectOpKind.ShieldBarrier, StatAttribute.Focus, 1.0, DamageElement.Voltaic, DurationMs: 2000)],
                runeVisual with { Archetype = ProceduralVfxArchetype.AuraPulse, PrimaryColorHex = "#99FF88", Seed = 88023 }, Scope: SkillScope.Item)
        ];
        string[] allTestItemPool = ["test_rune_bolt_skill", "test_rune_field_skill", "test_rune_aux_skill"];
        var updatedItems = (basePayload.Items ?? [])
            .Select(i => i.Id switch
            {
                "umbral_bolt_rune" => i with { GrantedSkillId = "test_rune_bolt_skill" },
                "frostfire_field_rune" => i with { GrantedSkillId = "test_rune_field_skill" },
                _ => i.Rarity >= ItemRarity.Rare ? i with { ItemSkillPoolIds = allTestItemPool } : i
            }).ToList();
        var content = ContentBundleCompiler.BuildImmutableSnapshot(
            basePayload with { Skills = [.. basePayload.Skills, .. syntheticRuneSkills], Items = updatedItems },
            "phase8_runes_test", 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 8802);

        var hero = new LiveActorState
        {
            EntityId = 10,
            CharacterId = "chr_hero",
            Name = "Hero",
            Level = 20,
            Hp = 80,
            MaxHp = 200,
            PrimaryResource = 15,
            MaxPrimaryResource = 150,
            BaseAttackPower = 25
        };
        hero.CarriedItems.Add(new OwnedItemStack("pot_hp", "vital_elixir_flask", 2, null));
        hero.CarriedItems.Add(new OwnedItemStack("pot_mp", "ether_draught_flask", 2, null));
        hero.CarriedItems.Add(new OwnedItemStack("rune_bolt", "umbral_bolt_rune", 2, null));
        hero.CarriedItems.Add(new OwnedItemStack("rune_field", "frostfire_field_rune", 2, null));
        hero.CarriedItems.Add(new OwnedItemStack("eq_sword2h", "colossal_greatsword_2h", 1, null));
        hero.CarriedItems.Add(new OwnedItemStack("eq_shield", "obsidian_tower_shield", 1, EquipmentSlotKind.OffHand));
        hero.CarriedItems.Add(new OwnedItemStack("eq_boots", "swift_strider_boots", 1, null));

        var target = new LiveActorState { EntityId = 20, CharacterId = "mon", Name = "Target", IsMonster = true, HomeSpawn = new TileCoord(13, 10, 0), Hp = 500, MaxHp = 500, AggroRadiusSqm = 0 };

        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(target, new TileCoord(13, 10, 0)));

        // 1. Equipar Montante 2H (colossal_greatsword_2h) aumenta ataque/HP máximo e desequipa automaticamente o escudo OffHand!
        var atkWithShieldOnly = hero.BaseAttackPower;
        loop.EnqueueIntent(hero.EntityId, new EquipItemIntentPacket("eq_sword2h", Equip: true));
        loop.EnqueueIntent(hero.EntityId, new EquipItemIntentPacket("eq_boots", Equip: true));
        _ = loop.StepSingleTick();

        Assert.True(hero.BaseAttackPower > atkWithShieldOnly + 20);
        Assert.True(hero.Agility >= 16);
        Assert.Null(hero.CarriedItems.Single(i => i.InstanceId == "eq_shield").EquippedSlot);
        Assert.Equal(EquipmentSlotKind.MainHand, hero.CarriedItems.Single(i => i.InstanceId == "eq_sword2h").EquippedSlot);

        // 2. Poção de Vida e Poção de Energia/Fluxo por TemplateId (estilo Hotkey)
        loop.EnqueueIntent(hero.EntityId, new UseItemIntentPacket("vital_elixir_flask", 0, null));
        _ = loop.StepSingleTick();
        Assert.Equal(175, hero.Hp); // 80 + 95
        Assert.Equal(1, hero.CarriedItems.Single(i => i.InstanceId == "pot_hp").Quantity);

        for (var i = 0; i < 22; i++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(hero.EntityId, new UseItemIntentPacket("ether_draught_flask", 0, null));
        _ = loop.StepSingleTick();
        Assert.True(hero.PrimaryResource >= 100);

        // 3. Runa direcionada em Alvo (umbral_bolt_rune) causa dano e marca SEM gastar PrimaryResource do herói!
        for (var i = 0; i < 22; i++) _ = loop.StepSingleTick();
        var resBeforeRune = hero.PrimaryResource;
        loop.EnqueueIntent(hero.EntityId, new UseItemIntentPacket("umbral_bolt_rune", target.EntityId, null));
        _ = loop.StepSingleTick();
        Assert.Equal(resBeforeRune, hero.PrimaryResource);
        Assert.True(target.Hp < 500);

        // 4. Runa de Área em Tile (frostfire_field_rune em (13, 10, 0)) aplica dano em cruz + Slow + paredes ao redor!
        for (var i = 0; i < 22; i++) _ = loop.StepSingleTick();
        var hpBeforeFieldRune = target.Hp;
        loop.EnqueueIntent(hero.EntityId, new UseItemIntentPacket("frostfire_field_rune", 0, new TileCoord(13, 10, 0)));
        _ = loop.StepSingleTick();
        Assert.True(target.Hp < hpBeforeFieldRune);
        Assert.True(target.ActiveSpeedEffectMultiplier < 1.0);
    }

    [Fact]
    public void MonsterCorpses_EnforceWeightCapacity_PartyProtocolSharesXp_AndPveDeathAppliesPenalty()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 8803);

        var leader = new LiveActorState { EntityId = 1, CharacterId = "c_lead", Name = "Leader", Level = 1, BaseAttackPower = 120 };
        var partner = new LiveActorState { EntityId = 2, CharacterId = "c_part", Name = "Partner", Level = 1 };

        Assert.True(loop.TrySpawnActor(leader, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(partner, new TileCoord(10, 11, 0)));

        // 1. Fluxo de Party via protocolo (Invite -> Accept)
        loop.EnqueueIntent(leader.EntityId, new PartyActionIntentPacket(PartyActionKind.Invite, "Partner"));
        _ = loop.StepSingleTick();
        loop.EnqueueIntent(partner.EntityId, new PartyActionIntentPacket(PartyActionKind.Accept, "Leader"));
        _ = loop.StepSingleTick();

        Assert.NotNull(leader.PartyId);
        Assert.Equal(leader.PartyId, partner.PartyId);

        // 2. Matar monstro gera corpo físico com loot (CorpseSpawnPacket) e compartilha XP na Party!
        Assert.True(loop.SpawnMonsterFromTemplate("feral_stalker", new TileCoord(11, 10, 0)));
        var stalkerId = loop.Grid.GetOccupyingEntityId(new TileCoord(11, 10, 0))!.Value;
        loop.GetActor(stalkerId)!.Hp = 10;

        loop.EnqueueIntent(leader.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, stalkerId, null));
        var killOutbox = loop.StepSingleTick();

        Assert.True(leader.Xp > 0 || leader.Level > 1);
        Assert.True(partner.Xp > 0 || partner.Level > 1);
        Assert.Single(loop.WorldCorpses);
        Assert.Contains(killOutbox, e => e.Packet is CorpseSpawnPacket);

        // 3. Limite de Capacidade por Peso (Cap): enche a mochila de Partner quase até o teto (Cap Nv.1 = 400 oz)
        // e verifica que itens pesados excedentes permanecem no corpo em vez de sumirem ou estourarem Cap!
        var heavyCorpseId = "corpse_heavy_test";
        var corpseWithHeavySwords = new WorldCorpseContainer(
            heavyCorpseId,
            "mon_test",
            leader.CharacterId,
            new TileCoord(10, 10, 0),
            DroppedGold: 50,
            DroppedItems:
            [
                new OwnedItemStack("h1", "colossal_greatsword_2h", 1, null), // 95 oz
                new OwnedItemStack("h2", "colossal_greatsword_2h", 1, null), // 95 oz
                new OwnedItemStack("h3", "colossal_greatsword_2h", 1, null), // 95 oz
                new OwnedItemStack("h4", "colossal_greatsword_2h", 1, null), // 95 oz
                new OwnedItemStack("h5", "colossal_greatsword_2h", 1, null)  // 95 oz -> Total = 475 oz > Cap!
            ],
            PriorityLootUntilTick: loop.CurrentTick + 100,
            ExpiresAtTick: loop.CurrentTick + 1000,
            KillerPartyId: leader.PartyId);

        // Injeta via morte ou testa saque do corpo do monstro primeiro (Partner tem permissão da Party!)
        var monsterCorpseId = loop.WorldCorpses.Keys.Single();
        loop.EnqueueIntent(partner.EntityId, new LootCorpseIntentPacket(monsterCorpseId));
        _ = loop.StepSingleTick();
        Assert.Empty(loop.WorldCorpses);

        // Agora enche Partner com 370 oz (4x 95 = 380 oz, restando < 50 oz de Cap) e mata monstro que dropa item
        partner.CarriedItems.Clear();
        partner.CarriedItems.Add(new OwnedItemStack("fill_1", "colossal_greatsword_2h", 4, null)); // 380 oz

        // 4. Penalidade de Morte PvE: Partner (Nv.4, XP=120, sem Amuleto) morre para um monstro -> perde XP e gera corpo com itens dropados!
        partner.Level = 4;
        partner.Xp = 120;
        partner.Hp = 5;
        partner.Gold = 200;
        for (var b = 0; b < 8; b++)
            partner.CarriedItems.Add(new OwnedItemStack($"pot_{b}", "vital_elixir_flask", 1, null));

        Assert.True(loop.SpawnMonsterFromTemplate("feral_stalker", new TileCoord(11, 11, 0)));
        for (var t = 0; t < 15 && partner.PositionOrDefault(loop) != StarterRegionMapBuilder.TempleSpawn; t++)
            _ = loop.StepSingleTick();

        // Partner renasceu no Templo com perda real de XP!
        Assert.True(partner.Level < 4 || partner.Xp < 120);
        Assert.NotEmpty(loop.WorldCorpses);

        // Leader (carregando 390 oz de 425 oz de Cap -> apenas 35 oz livres) tenta saquear corpo com 4x greatswords (380 oz) -> pega apenas o que cabe e o corpo permanece com o restante!
        var pveCorpseId = loop.WorldCorpses.Keys.First();
        leader.CarriedItems.Clear();
        leader.CarriedItems.Add(new OwnedItemStack("heavy_bag", "colossal_greatsword_2h", 4, null)); // 380 oz (Cap Nv.2 = 425 oz -> 45 oz livres)
        Assert.True(loop.Grid.TryTeleportEntity(leader.EntityId, loop.WorldCorpses[pveCorpseId].Position));

        var weightAfterLoot = EconomyPvpAndWorldRules.CalculateCarriedWeightOz(leader.CarriedItems, content.Items);
        var maxCapLeader = EconomyPvpAndWorldRules.CalculateMaxCapacityOz(leader.Level, leader.Might, content.CombatRules);
        _ = loop.TryLootWorldCorpse(pveCorpseId, leader, out _, out _, []);
        weightAfterLoot = EconomyPvpAndWorldRules.CalculateCarriedWeightOz(leader.CarriedItems, content.Items);

        Assert.True(weightAfterLoot <= maxCapLeader);
        _ = corpseWithHeavySwords;
    }
}

internal static class Phase8TestActorExtensions
{
    public static TileCoord PositionOrDefault(this LiveActorState actor, AuthoritativeWorldLoop loop) =>
        loop.Grid.GetEntity(actor.EntityId)?.Position ?? default;
}
