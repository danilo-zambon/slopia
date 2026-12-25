using ApprovalStudio;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Services;
using ApprovalStudio.Web.Storage;
using Microsoft.Data.Sqlite;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class ItemSkillsRarityAndExclusivityTests
{
    private static string ResolveDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "balance", "item_skill_rules.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Diretório 'data/' não encontrado.");
    }

    private static string ResolvePrivateRefsDir()
    {
        var dataDir = ResolveDataDir();
        return Path.Combine(Directory.GetParent(dataDir)!.FullName, "tools", "ApprovalStudio", "private-references");
    }

    [Fact]
    public void OfficialCatalog_PassesAll4Gates_With39ExclusiveItemSkills_AndZeroIpLeaks()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(ResolveDataDir());
        var report = ApprovalPipeline.AuditPayload(payload);

        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);
        Assert.True(report.IsApproved);

        var itemSkills = payload.Skills.Where(s => s.Scope == SkillScope.Item).ToList();
        var treeSkills = payload.Skills.Where(s => s.Scope == SkillScope.Tree).ToList();
        Assert.True(itemSkills.Count >= 39, $"Esperado >= 39 skills exclusivas de item, encontrado {itemSkills.Count}.");
        Assert.True(treeSkills.Count >= 111);

        // Nenhuma skill de item aparece em árvores/constelação e nenhuma skill de árvore aparece em itens
        var itemSkillIdSet = itemSkills.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var treeSkillIdSet = treeSkills.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var node in payload.ConstellationNodes ?? [])
            if (node.GrantedSkillId is not null)
                Assert.DoesNotContain(node.GrantedSkillId, itemSkillIdSet);

        foreach (var tv in payload.TreeVariants ?? [])
        {
            foreach (var n in tv.Nodes)
                if (n.GrantedSkillId is not null)
                    Assert.DoesNotContain(n.GrantedSkillId, itemSkillIdSet);
            foreach (var b in tv.Bridges)
                if (b.TriggeredSkillId is not null)
                    Assert.DoesNotContain(b.TriggeredSkillId, itemSkillIdSet);
        }

        foreach (var item in payload.Items ?? [])
        {
            if (item.GrantedSkillId is not null)
                Assert.DoesNotContain(item.GrantedSkillId, treeSkillIdSet);
            foreach (var sid in item.ItemSkillPoolIds ?? [])
                Assert.DoesNotContain(sid, treeSkillIdSet);
        }

        // Itens SpecialGrade são raros e exclusivos de Bosses/Raids
        var specialItems = (payload.Items ?? []).Where(i => i.Grade == PowerGrade.SpecialGrade).ToList();
        Assert.True(specialItems.Count >= 4);
        Assert.All(specialItems, it =>
        {
            Assert.True(it.BossExclusive);
            Assert.True(it.Rarity is ItemRarity.Epic or ItemRarity.Legendary);
        });
    }

    [Fact]
    public void SchemaValidator_RejectsTreeSkillOnItem_AndItemSkillOnTree_AndInvalidSpecialGrade()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(ResolveDataDir());
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);

        // 1. Tentar colocar skill de árvore em um item
        var badItem = payload.Items!.First(i => i.Id == "relic_inverted_null_spear") with
        {
            ItemSkillPoolIds = ["crimson_wave_slash", "itm_soul_sunder_arc", "itm_chain_whip_flurry"]
        };
        var itemsWithBad = payload.Items!.Select(i => i.Id == badItem.Id ? badItem : i).ToList();
        var errs1 = ContentSchemaValidator.ValidateAll(
            glossary, payload.GradeBands, payload.ExhaustGroups, payload.TileMasks, payload.PowerSources,
            payload.Skills, payload.Monsters, payload.InnateFragments, payload.ConstellationNodes,
            payload.PhenomenonResonances, itemsWithBad, payload.HuntZones, payload.TerrainMovementRules,
            payload.CombatRules, payload.PvpRules, payload.ResolutionPriorities, payload.SafetyLimits,
            payload.ContextPolicies, payload.TerrainReactions, payload.Vocations, payload.Individualities,
            payload.TreeVariants, payload.TreeRules, payload.ItemSkillRules, payload.InstancedRaids);
        Assert.Contains(errs1, e => e.Category == "item_tree_exclusivity" && e.ItemId == badItem.Id);

        // 2. Tentar colocar skill de item em um nó de constelação
        var firstNode = payload.ConstellationNodes!.First();
        var badNode = firstNode with { GrantedSkillId = "itm_null_edge_pierce" };
        var nodesWithBad = payload.ConstellationNodes!.Select(n => n.NodeId == badNode.NodeId ? badNode : n).ToList();
        var errs2 = ContentSchemaValidator.ValidateAll(
            glossary, payload.GradeBands, payload.ExhaustGroups, payload.TileMasks, payload.PowerSources,
            payload.Skills, payload.Monsters, payload.InnateFragments, nodesWithBad,
            payload.PhenomenonResonances, payload.Items, payload.HuntZones, payload.TerrainMovementRules,
            payload.CombatRules, payload.PvpRules, payload.ResolutionPriorities, payload.SafetyLimits,
            payload.ContextPolicies, payload.TerrainReactions, payload.Vocations, payload.Individualities,
            payload.TreeVariants, payload.TreeRules, payload.ItemSkillRules, payload.InstancedRaids);
        Assert.Contains(errs2, e => e.Category == "item_tree_exclusivity" && e.ItemId == badNode.NodeId);

        // 3. Tentar marcar item SpecialGrade sem BossExclusive
        var nonBossSpecial = payload.Items!.First(i => i.Id == "relic_inverted_null_spear") with { BossExclusive = false };
        var itemsNonBoss = payload.Items!.Select(i => i.Id == nonBossSpecial.Id ? nonBossSpecial : i).ToList();
        var errs3 = ContentSchemaValidator.ValidateAll(
            glossary, payload.GradeBands, payload.ExhaustGroups, payload.TileMasks, payload.PowerSources,
            payload.Skills, payload.Monsters, payload.InnateFragments, payload.ConstellationNodes,
            payload.PhenomenonResonances, itemsNonBoss, payload.HuntZones, payload.TerrainMovementRules,
            payload.CombatRules, payload.PvpRules, payload.ResolutionPriorities, payload.SafetyLimits,
            payload.ContextPolicies, payload.TerrainReactions, payload.Vocations, payload.Individualities,
            payload.TreeVariants, payload.TreeRules, payload.ItemSkillRules, payload.InstancedRaids);
        Assert.Contains(errs3, e => e.Category == "items" && e.Message.Contains("BossExclusive"));
    }

    [Fact]
    public void DeterministicRarityRoll_FollowsExactUserTable_Common0_Uncommon0_Rare0to1_Epic1to2_Legendary1to3()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
        var rng = new DeterministicRng(20261224UL);

        var common = content.Items["crimson_katana_1h"];
        var rare = content.Items["gear_spiral_seal_kunai"];
        var epic = content.Items["artifact_modulo_prism_ring"];
        var legendary = content.Items["relic_inverted_null_spear"];

        var rareCounts = new HashSet<int>();
        var epicCounts = new HashSet<int>();
        var legCounts = new HashSet<int>();

        for (var i = 0; i < 120; i++)
        {
            var rCommon = EconomyPvpAndWorldRules.RollItemInstanceSkills(common, content.ItemSkillRules, rng);
            Assert.Empty(rCommon);

            var rRare = EconomyPvpAndWorldRules.RollItemInstanceSkills(rare, content.ItemSkillRules, rng);
            Assert.InRange(rRare.Count, 0, 1);
            rareCounts.Add(rRare.Count);

            var rEpic = EconomyPvpAndWorldRules.RollItemInstanceSkills(epic, content.ItemSkillRules, rng);
            Assert.InRange(rEpic.Count, 1, 2);
            Assert.Equal(rEpic.Count, rEpic.Distinct().Count());
            epicCounts.Add(rEpic.Count);

            var rLeg = EconomyPvpAndWorldRules.RollItemInstanceSkills(legendary, content.ItemSkillRules, rng);
            Assert.InRange(rLeg.Count, 1, 3);
            Assert.Equal(rLeg.Count, rLeg.Distinct().Count());
            legCounts.Add(rLeg.Count);
        }

        // Confirma que todas as quantidades da tabela realmente ocorrem no sorteio
        Assert.Equal([0, 1], rareCounts.OrderBy(x => x).ToArray());
        Assert.Equal([1, 2], epicCounts.OrderBy(x => x).ToArray());
        Assert.Equal([1, 2, 3], legCounts.OrderBy(x => x).ToArray());
    }

    [Fact]
    public void RuntimeWorldLoop_ItemSkillsWorkOnlyWhenEquipped_NoSimultaneousCap_AndGradeSynergiesApply()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 4242UL);
        var hero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_item_hero",
            Name = "RelicHero",
            Level = 45,
            Hp = 500,
            MaxHp = 500,
            PrimaryResource = 200,
            MaxPrimaryResource = 200,
            BaseAttackPower = 35
        };

        // Equipa 3 itens com 6 skills de item simultâneas (SEM limite simultâneo!)
        hero.CarriedItems.Add(new OwnedItemStack("inst_spear", "relic_inverted_null_spear", 1, null,
            ["itm_null_edge_pierce", "itm_soul_sunder_arc", "itm_chain_whip_flurry"]));
        hero.CarriedItems.Add(new OwnedItemStack("inst_gaunt", "relic_oath_chain_gauntlets", 1, null,
            ["itm_judgment_bind_chain", "itm_dowsing_ward_pulse", "itm_vow_shackle_drain"]));
        hero.CarriedItems.Add(new OwnedItemStack("inst_ring", "artifact_modulo_prism_ring", 1, null,
            ["itm_modulo_phase_shift", "itm_prism_rebound_lance"]));

        var dummy = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "mob_dummy",
            Name = "Dummy",
            IsMonster = true,
            Hp = 2000,
            MaxHp = 2000,
            BaseAttackPower = 5
        };

        loop.TrySpawnActor(hero, new TileCoord(12, 10, 0));
        loop.TrySpawnActor(dummy, new TileCoord(14, 10, 0));

        // 1. Sem equipar, tentar conjurar skill de item deve ser bloqueado pelo servidor
        var hpBefore = dummy.Hp;
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("itm_null_edge_pierce", GridDirection.East, dummy.EntityId, null));
        _ = loop.StepSingleTick();
        Assert.Equal(hpBefore, dummy.Hp);

        // 2. Equipar os 3 itens habilita TODAS as 8 skills simultaneamente (sem teto) + Sinergia SpecialGrade!
        loop.EnqueueIntent(hero.EntityId, new EquipItemIntentPacket("inst_spear", Equip: true));
        loop.EnqueueIntent(hero.EntityId, new EquipItemIntentPacket("inst_gaunt", Equip: true));
        loop.EnqueueIntent(hero.EntityId, new EquipItemIntentPacket("inst_ring", Equip: true));
        _ = loop.StepSingleTick();

        Assert.Equal(8, hero.ActiveEquippedItemSkillIds.Count);
        Assert.Contains(PowerGrade.SpecialGrade, hero.ActiveItemSynergyGrades);
        Assert.True(hero.ItemSynergySkillPotencyMultiplier > 1.0);
        Assert.True(hero.ItemSynergyCooldownReductionRatio > 0.0);

        // 3. Com o item equipado, a skill de item executa e causa dano
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("itm_null_edge_pierce", GridDirection.East, dummy.EntityId, null));
        for (var t = 0; t < 6; t++) _ = loop.StepSingleTick();
        Assert.True(dummy.Hp < hpBefore);

        // 4. Ao desequipar o item, suas skills de item são revogadas imediatamente
        loop.EnqueueIntent(hero.EntityId, new EquipItemIntentPacket("inst_spear", Equip: false));
        _ = loop.StepSingleTick();
        Assert.DoesNotContain("itm_null_edge_pierce", hero.ActiveEquippedItemSkillIds);
        Assert.Equal(5, hero.ActiveEquippedItemSkillIds.Count);
    }

    [Fact]
    public async Task SqliteDatabaseTriggers_EnforceStrictTreeVsItemSkillExclusivity()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_itemskills_{Guid.NewGuid():N}.db");
        try
        {
            var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
            await using var store = new RelationalAccountStore(dbPath);
            await store.SyncSkillScopeRegistryAsync(content.Skills.Values.ToList());

            var accId = await store.RegisterAccountAsync("item_tester", "secret123");
            var chr = await store.CreateCharacterAsync(accId, "RelicTester", "umbral_vessel", "vow_weaver", new TileCoord(0, 0, 0));

            // Inserir skill exclusiva de item funciona e persiste na instância
            var okItem = await store.GrantItemAsync(
                chr.CharacterId,
                "relic_inverted_null_spear",
                1,
                "inventory",
                null,
                rolledSkillIds: ["itm_null_edge_pierce", "itm_soul_sunder_arc"]);
            var loaded = await store.ListCharacterItemsAsync(chr.CharacterId);
            Assert.Single(loaded);
            Assert.Equal(2, loaded[0].RolledSkillIds!.Count);

            // Tentar vincular skill de árvore ('crimson_wave_slash') a um item falha no trigger do SQLite!
            await Assert.ThrowsAsync<SqliteException>(async () =>
                await store.GrantItemAsync(
                    chr.CharacterId,
                    "relic_inverted_null_spear",
                    1,
                    "inventory",
                    null,
                    rolledSkillIds: ["crimson_wave_slash"]));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }

    [Fact]
    public void ApprovalStudioWeb_ShowsItemRarity_EnforcesOneByOneReview_AndPrivateRefs()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"studio_itemskills_{Guid.NewGuid():N}.db");
        var tempRefsDir = Path.Combine(Path.GetTempPath(), $"studio_itemrefs_{Guid.NewGuid():N}");
        try
        {
            var payload = ContentBundleCompiler.ReadDirectoryPayload(ResolveDataDir());
            var refsDir = ResolvePrivateRefsDir();
            if (!File.Exists(Path.Combine(refsDir, "item_skills_references.json")))
            {
                Directory.CreateDirectory(tempRefsDir);
                File.WriteAllText(
                    Path.Combine(tempRefsDir, "item_skills_references.json"),
                    """[{"skillId":"itm_null_edge_pierce","workCode":"jjk","animeTitle":"RefCI","characterName":"RefChar","characterRole":"Secundario","techniqueName":"RefRelic","notes":"Synthetic CI ref"}]""");
                refsDir = tempRefsDir;
            }

            var studioStore = new StudioStateStore(tempDb);
            studioStore.SyncInitialContent(payload, refsDir);

            var inspector = new SkillInspectionService(studioStore, payload);
            var legendaryItems = inspector.ListSkills(new SkillFilterQuery(Origin: "Item", ItemRarityTier: ItemRarity.Legendary));

            Assert.True(legendaryItems.Count >= 15);
            Assert.All(legendaryItems, s =>
            {
                Assert.Equal("Item", s.OriginKind);
                Assert.Equal(ApprovalCategory.ItemSkill, s.ApprovalCategory);
                Assert.True(s.RequiresIndividualApproval);
                Assert.Equal(ItemRarity.Legendary, s.ItemRarityTier);
                Assert.Equal("Lendário", s.ItemRarityLabel);
            });

            var detail = inspector.InspectSkill("itm_null_edge_pierce");
            Assert.NotNull(detail);
            Assert.Equal("Item", detail!.Origin.Kind);
            Assert.Equal(ItemRarity.Legendary, detail.Origin.ItemRarityTier);
            Assert.Equal("Lendário", detail.Origin.ItemRarityLabel);
            Assert.True(detail.Origin.ItemBossExclusive);
            Assert.NotNull(detail.PrivateReference);
            Assert.Equal("jjk", detail.PrivateReference!.WorkCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
            try { if (Directory.Exists(tempRefsDir)) Directory.Delete(tempRefsDir, recursive: true); } catch { }
        }
    }
}
