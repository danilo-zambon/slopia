using System.Reflection;
using ApprovalStudio;
using Slopia.Client;
using Slopia.Client.UI;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

/// <summary>
/// Suíte dedicada de regressão para garantir:
/// 1. Zero skills repetidas dentro de qualquer variante e em toda a árvore montada de 6 caminhos (102/102 únicas);
/// 2. Presença e execução real de skills de ativação passiva na árvore (devolver dano ao sofrer dano, dano em área ao abater inimigo, etc.);
/// 3. Centralização de todos os controles automáticos no botão/modal único [O];
/// 4. Tooltips detalhados de itens (raridade, grau, atributos, skills roladas/pool e timing de hover);
/// 5. Vídeos de demonstração fiéis à geometria/física real de todas as skills;
/// 6. Skills de Domínio abrindo área e perímetro genuinamente circulares.
/// </summary>
public sealed class SkillTreePassivesAutoUiTooltipAndDomainTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void SkillTree_HasZeroRepeatedSkills_InAllVariants_AndAcross200AssembledSixPathTrees()
    {
        var dataDir = LocateRepoDataDir();
        var payload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var audit = ApprovalPipeline.AuditPayload(payload);
        Assert.True(audit.IsApproved,
            $"ApprovalPipeline falhou: Schema={string.Join(" | ", audit.SchemaErrors.Select(e => $"{e.Category}:{e.ItemId}:{e.Message}"))}; IP={audit.IpLeaks.Count}");

        var content = ContentBundleCompiler.LoadFromDirectory(dataDir);
        Assert.True(content.TreeVariants.Count >= 237, $"Esperado >= 237 variantes (57 base + 180 HxH/JJK), encontrado {content.TreeVariants.Count}.");

        // 1. Nenhuma variante pode repetir GrantedSkillId internamente
        foreach (var variant in content.TreeVariants.Values)
        {
            var granted = variant.Nodes
                .Where(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId))
                .Select(n => n.GrantedSkillId!)
                .ToList();
            Assert.Equal(17, granted.Count);
            Assert.Equal(granted.Count, granted.Distinct(StringComparer.Ordinal).Count());
        }

        // 2. Nenhuma árvore montada de 6 caminhos (mesmo com apenas 2 individualidades -> 3 variantes da mesma!)
        //    pode repetir qualquer skill entre seus 6 caminhos (102/102 skills distintas)
        var inds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        var vocs = content.Vocations.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        var rng = new DeterministicRng(0xD3D0F10AUL);

        for (var i = 0; i < 200; i++)
        {
            var voc = vocs[rng.NextInt(0, vocs.Count)];
            var count = i < 40 ? 2 : rng.NextInt(2, 7); // força muitos casos difíceis com apenas 2 individualidades
            var pool = new List<string>(inds);
            var chosen = new List<string>(count);
            for (var k = 0; k < count; k++)
            {
                var idx = rng.NextInt(0, pool.Count);
                chosen.Add(pool[idx]);
                pool.RemoveAt(idx);
            }

            var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed($"no_dup_{i}", voc, chosen);
            var tree = SixPathTreeEngine.AssembleCharacterTree(voc, chosen, seed, content);
            Assert.True(tree.IsValid, $"Árvore {i} inválida: {string.Join("; ", tree.ValidationErrors)}");

            var allGranted = tree.NodesById.Values
                .Where(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId))
                .Select(n => n.GrantedSkillId!)
                .ToList();

            Assert.Equal(102, allGranted.Count);
            Assert.Equal(102, allGranted.Distinct(StringComparer.Ordinal).Count());

            // Cliente e servidor devem resolver exatamente as mesmas skills deduplicadas
            var clientVariants = SixPathTreeEngine.ResolveDeduplicatedVariantsForSync(
                tree.Paths.Select(p => p.VariantId).ToList(), seed, content);
            var clientGranted = clientVariants
                .SelectMany(v => v.Nodes)
                .Where(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId))
                .Select(n => n.GrantedSkillId!)
                .ToList();
            Assert.Equal(allGranted.OrderBy(s => s, StringComparer.Ordinal), clientGranted.OrderBy(s => s, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void ContentSchemaValidator_RejectsDuplicateSkillInVariant_AndVariantWithoutPassiveSkills()
    {
        var dataDir = LocateRepoDataDir();
        var payload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);

        var origVariant = payload.TreeVariants![0];
        var activeNodes = origVariant.Nodes.Where(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId)).ToList();
        var firstSkillId = activeNodes[0].GrantedSkillId!;

        // 1. Duplica a mesma skill em dois nós da mesma variante -> DEVE falhar validação!
        var dupNodes = origVariant.Nodes.Select(n =>
            n.NodeId == activeNodes[1].NodeId ? n with { GrantedSkillId = firstSkillId } : n).ToList();
        var dupVariant = origVariant with { Nodes = dupNodes };

        var dupErrors = ContentSchemaValidator.ValidateAll(
            glossary, payload.GradeBands, payload.ExhaustGroups, payload.TileMasks, payload.PowerSources,
            payload.Skills, payload.Monsters, vocations: payload.Vocations,
            individualities: [payload.Individualities!.First(i => i.Id == origVariant.IndividualityId) with { VariantIds = [dupVariant.VariantId] }],
            treeVariants: [dupVariant], treeRules: payload.TreeRules);

        Assert.Contains(dupErrors, e => e.Category == "tree_variants" && e.Message.Contains("Skill repetida", StringComparison.OrdinalIgnoreCase));

        // 2. Variante só com skills ativas (0 passivas de ativação automática) -> DEVE falhar validação!
        var activeOnlyPool = payload.Skills.Where(s => s.Scope == SkillScope.Tree && !s.IsPassiveActivation).Select(s => s.Id).ToList();
        var idx = 0;
        var noPassiveNodes = origVariant.Nodes.Select(n =>
            !string.IsNullOrWhiteSpace(n.GrantedSkillId) ? n with { GrantedSkillId = activeOnlyPool[idx++] } : n).ToList();
        var noPassiveVariant = origVariant with { Nodes = noPassiveNodes };

        var noPassiveErrors = ContentSchemaValidator.ValidateAll(
            glossary, payload.GradeBands, payload.ExhaustGroups, payload.TileMasks, payload.PowerSources,
            payload.Skills, payload.Monsters, vocations: payload.Vocations,
            individualities: [payload.Individualities!.First(i => i.Id == origVariant.IndividualityId) with { VariantIds = [noPassiveVariant.VariantId] }],
            treeVariants: [noPassiveVariant], treeRules: payload.TreeRules);

        Assert.Contains(noPassiveErrors, e => e.Category == "tree_variants" && e.Message.Contains("ativação passiva", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SkillTree_HasPassiveActivationSkills_AndExecutesDamageReflectAndOnKillAoeAuthoritatively()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        // 1. Todas as 57 variantes devem conter >= 4 skills de ativação passiva (incluindo OnDamageTaken e OnKill!)
        foreach (var variant in content.TreeVariants.Values)
        {
            var passives = variant.Nodes
                .Where(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId) &&
                    content.Skills.TryGetValue(n.GrantedSkillId!, out var sk) && sk.IsPassiveActivation)
                .Select(n => content.Skills[n.GrantedSkillId!])
                .ToList();

            Assert.True(passives.Count >= 4, $"Variante '{variant.VariantId}' possui apenas {passives.Count} skills passivas.");
            Assert.Contains(passives, p => p.GetPrimaryTriggerKind() == SkillTriggerKind.OnDamageTaken);
            Assert.Contains(passives, p => p.GetPrimaryTriggerKind() == SkillTriggerKind.OnKill);
        }

        // 2. Simulação 20 Hz no servidor: desbloquear skill passiva OnDamageTaken (devolve dano) e OnKill (dano em volta ao matar)
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 2026);
        var inds = content.Individualities.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(2).ToList();
        var hero = new LiveActorState
        {
            EntityId = 100,
            CharacterId = "chr_passive_tester",
            Name = "PassiveHero",
            Level = 60,
            HighestLevelReached = 60,
            Hp = 2000,
            MaxHp = 2000,
            PrimaryResource = 500,
            MaxPrimaryResource = 500,
            BaseAttackPower = 120
        };
        Assert.True(loop.InitializeCharacterVocationAndTree(hero, "guerreiro", inds, 55555UL));
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(20, 20, 0)));

        // Encontra na árvore montada do herói 1 nó OnDamageTaken e 1 nó OnKill + seus ancestrais para alocar!
        var tree = hero.AssembledTree!;
        var reflectNode = tree.NodesById.Values.First(n =>
            !string.IsNullOrWhiteSpace(n.GrantedSkillId) &&
            content.Skills[n.GrantedSkillId!].GetPrimaryTriggerKind() == SkillTriggerKind.OnDamageTaken);
        var onKillNode = tree.NodesById.Values.First(n =>
            !string.IsNullOrWhiteSpace(n.GrantedSkillId) &&
            content.Skills[n.GrantedSkillId!].GetPrimaryTriggerKind() == SkillTriggerKind.OnKill);

        void AllocateWithAncestors(string nodeId)
        {
            var chain = new Stack<string>();
            var cur = nodeId;
            while (!string.IsNullOrEmpty(cur) && !hero.AllocatedTreeNodes.Contains(cur))
            {
                chain.Push(cur);
                var p = tree.NodesById[cur].ParentNodeIds.FirstOrDefault();
                cur = p ?? string.Empty;
            }
            while (chain.Count > 0)
            {
                loop.EnqueueIntent(hero.EntityId, new AllocateTreeNodeIntentPacket(chain.Pop()));
                _ = loop.StepSingleTick();
            }
        }

        AllocateWithAncestors(reflectNode.NodeId);
        AllocateWithAncestors(onKillNode.NodeId);

        Assert.Contains(reflectNode.GrantedSkillId!, hero.EquippedReactiveSkillIds);
        Assert.Contains(onKillNode.GrantedSkillId!, hero.EquippedReactiveSkillIds);

        // Cliente não deve listar skills passivas na fila de conjuração manual (Hotbar / Auto-Combat)
        var hud = new TibiaClientHudState(content);
        hud.ApplyServerPacket(new CharacterTreeSyncPacket(
            hero.VocationId, tree.TreeSeed, hero.AllocatedTreeNodes.Count, 60, 0, 250,
            tree.Paths.Select(p => p.VariantId).ToList(),
            hero.AllocatedTreeNodes.ToList(),
            []), 0.1);
        Assert.DoesNotContain(reflectNode.GrantedSkillId!, hud.GetAllAvailableCastableSkillIds());
        Assert.DoesNotContain(onKillNode.GrantedSkillId!, hud.GetAllAvailableCastableSkillIds());

        // 2A. Testa OnDamageTaken: monstro bate no herói -> skill passiva devolve dano automaticamente ao monstro!
        var attackerMob = new LiveActorState
        {
            EntityId = 201,
            CharacterId = "mob_reflect_victim",
            Name = "AttackerMob",
            IsMonster = true,
            HomeSpawn = new TileCoord(21, 20, 0),
            Hp = 600,
            MaxHp = 600,
            BaseAttackPower = 90,
            AutoAttackIntervalTicks = 5
        };
        Assert.True(loop.TrySpawnActor(attackerMob, new TileCoord(21, 20, 0)));
        attackerMob.LockedTargetEntityId = hero.EntityId;

        var mobHpBefore = attackerMob.Hp;
        var reflectOut = new List<OutboundEnvelope>();
        for (var t = 0; t < 20; t++)
            reflectOut.AddRange(loop.StepSingleTick());

        Assert.True(attackerMob.Hp < mobHpBefore,
            $"Skill passiva OnDamageTaken '{reflectNode.GrantedSkillId}' deveria ter devolvido dano ao monstro atacante.");
        Assert.Contains(reflectOut, e => e.Packet is TileEffectVfxPacket vfx && vfx.SkillId == reflectNode.GrantedSkillId);

        // 2B. Testa OnKill AoE: herói mata mob fraco -> skill passiva explode e causa dano nos monstros em volta!
        var dyingMob = new LiveActorState
        {
            EntityId = 202,
            CharacterId = "mob_dying",
            Name = "DyingMob",
            IsMonster = true,
            HomeSpawn = new TileCoord(20, 21, 0),
            Hp = 1,
            MaxHp = 100,
            BaseAttackPower = 5
        };
        var bystanderMob = new LiveActorState
        {
            EntityId = 203,
            CharacterId = "mob_bystander",
            Name = "BystanderMob",
            IsMonster = true,
            HomeSpawn = new TileCoord(20, 22, 0), // adjacente ao dyingMob (20,21)
            Hp = 500,
            MaxHp = 500,
            BaseAttackPower = 5
        };
        Assert.True(loop.TrySpawnActor(dyingMob, new TileCoord(20, 21, 0)));
        Assert.True(loop.TrySpawnActor(bystanderMob, new TileCoord(20, 22, 0)));

        var heroHpBeforeKill = hero.Hp;
        var bystanderHpBefore = bystanderMob.Hp;
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(dyingMob.EntityId));
        var killOut = new List<OutboundEnvelope>();
        for (var t = 0; t < 25 && dyingMob.Hp > 0; t++)
            killOut.AddRange(loop.StepSingleTick());

        Assert.Equal(0, dyingMob.Hp);
        Assert.True(bystanderMob.Hp < bystanderHpBefore,
            $"Skill passiva OnKill '{onKillNode.GrantedSkillId}' deveria ter causado dano no monstro adjacente ao alvo abatido.");
        Assert.Contains(killOut, e => e.Packet is TileEffectVfxPacket vfx && vfx.SkillId == onKillNode.GrantedSkillId);
        Assert.True(hero.Hp <= heroHpBeforeKill + 200); // herói não se mata com o próprio OnKill!
    }

    [Fact]
    public void AutoControls_AreCentralizedInSingleOButton_AndModalCountsActiveAutomations()
    {
        var cfg0 = new AutoCombatConfigWireData(false, [], false, 65, false, 50, false);
        var cfg2 = new AutoCombatConfigWireData(true, ["crimson_wave_slash"], true, 70, false, 50, false);
        var cfg4 = new AutoCombatConfigWireData(true, ["crimson_wave_slash"], true, 70, true, 50, true);

        Assert.Equal(0, AutoCombatModalController.CountEnabledAutomations(cfg0));
        Assert.Equal(2, AutoCombatModalController.CountEnabledAutomations(cfg2));
        Assert.Equal(4, AutoCombatModalController.CountEnabledAutomations(cfg4));

        // Confirma via reflexão que a barra lateral do cliente NÃO possui mais os 4 botões separados fora do modal [O]
        var gameType = typeof(SlopiaRealtimeGame);
        var methods = gameType.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.Contains(methods, m => m.Name == "GetAutoConfigBtnRect");
        Assert.DoesNotContain(methods, m => m.Name == "GetAutoToggleBtnRect");
        Assert.DoesNotContain(methods, m => m.Name == "GetAutoHpBtnRect");
        Assert.DoesNotContain(methods, m => m.Name == "GetAutoMpBtnRect");
        Assert.DoesNotContain(methods, m => m.Name == "GetAutoLootBtnRect");
    }

    [Fact]
    public void ItemHoverTooltip_ShowsRarityAttributesRolledSkillsPoolAndHoverDelay()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        // 1. Item épico/lendário com atributos e skills roladas
        var rareEquip = content.Items.Values.First(i =>
            i.Slot != EquipmentSlotKind.Consumable &&
            i.Rarity >= ItemRarity.Rare &&
            i.ItemSkillPoolIds is { Count: > 0 } &&
            (i.BonusAttack > 0 || i.BonusDefense > 0 || i.BonusMaxHp > 0));

        var rolledSkillId = rareEquip.ItemSkillPoolIds![0];
        var equippedTarget = new HoveredItemTooltipTarget(
            rareEquip.Id,
            RolledSkillIds: [rolledSkillId],
            Quantity: 1,
            IsEquipped: true,
            IsShopOffer: false);

        var summary = ItemTooltipHelper.BuildSummary(equippedTarget, content);
        Assert.NotNull(summary);
        Assert.Equal(ItemTooltipHelper.TranslateRarity(rareEquip.Rarity), summary!.RarityLabel);
        Assert.Contains("EQUIPADO", summary.HeaderMetaLine);
        Assert.NotEmpty(summary.AttributeLines);
        Assert.Contains("SKILLS ATIVAS DESTE ITEM", summary.SkillsHeader);
        Assert.Single(summary.SkillEntries);
        Assert.Equal(content.Glossary.Resolve(content.Skills[rolledSkillId].NameKey), summary.SkillEntries[0].SkillName);

        // 2. Oferta de loja sem skills roladas ainda mostra o pool de skills possíveis pela raridade
        var shopTarget = new HoveredItemTooltipTarget(rareEquip.Id, RolledSkillIds: null, Quantity: 1, IsEquipped: false, IsShopOffer: true);
        var shopSummary = ItemTooltipHelper.BuildSummary(shopTarget, content);
        Assert.NotNull(shopSummary);
        Assert.Contains("SKILLS POSSIVEIS", shopSummary!.SkillsHeader);
        Assert.NotEmpty(shopSummary.SkillEntries);

        // 3. Rastreamento de hover no HUD ativa após ItemTooltipHoverDelaySec e limpa ao sair
        var hud = new TibiaClientHudState(content);
        Assert.Null(hud.UpdateItemHover(equippedTarget, 10.0));
        Assert.Null(hud.UpdateItemHover(equippedTarget, 10.2));
        Assert.Equal(equippedTarget, hud.UpdateItemHover(equippedTarget, 10.4));
        Assert.Equal(equippedTarget, hud.ActiveItemTooltipTarget);
        Assert.Null(hud.UpdateItemHover(null, 10.5));
        Assert.Null(hud.ActiveItemTooltipTarget);
    }

    [Fact]
    public void SkillDemoPreviews_MatchRealGeometryAndPhysics_AcrossAllCatalogSkills()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        Assert.True(content.Skills.Count >= 140);

        foreach (var skill in content.Skills.Values)
        {
            var plan = SkillTreePresentationHelper.BuildSkillPreviewPlan(skill, content);

            // Todas as coordenadas estritamente dentro da mini-arena 7×5
            Assert.InRange(plan.HeroStart.X, 0, plan.GridCols - 1);
            Assert.InRange(plan.HeroStart.Y, 0, plan.GridRows - 1);
            Assert.InRange(plan.HeroEnd.X, 0, plan.GridCols - 1);
            Assert.InRange(plan.HeroEnd.Y, 0, plan.GridRows - 1);
            Assert.All(plan.DummyPositions, d =>
            {
                Assert.InRange(d.X, 0, plan.GridCols - 1);
                Assert.InRange(d.Y, 0, plan.GridRows - 1);
            });
            Assert.All(plan.EffectTiles, t =>
            {
                Assert.InRange(t.X, 0, plan.GridCols - 1);
                Assert.InRange(t.Y, 0, plan.GridRows - 1);
            });
            Assert.NotEmpty(plan.EffectTiles);

            // Beam direcional (beam_north_5) deve ser linha reta horizontal (Y == 2), sem bonecos fora do feixe!
            if (skill.Targeting == SpatialTargetingMode.DirectionalMask && skill.TileMaskId == "beam_north_5" && !skill.IsPassiveActivation)
            {
                Assert.All(plan.EffectTiles, t => Assert.Equal(2, t.Y));
                Assert.All(plan.DummyPositions, d => Assert.Contains(d, plan.EffectTiles));
            }

            // CenteredMask deve posicionar o herói no centro (3,2) e todos os bonecos sobre tiles realmente atingidos!
            if (skill.Targeting == SpatialTargetingMode.CenteredMask && !skill.IsPassiveActivation)
            {
                Assert.Equal((3, 2), plan.HeroStart);
                Assert.All(plan.DummyPositions, d => Assert.Contains(d, plan.EffectTiles));
            }

            // SpatialDomain deve usar modo CircularDomain com área circular (sem os 4 cantos do quadrado!)
            if (skill.Targeting == SpatialTargetingMode.SpatialDomain && !skill.IsPassiveActivation)
            {
                Assert.Equal(SkillPreviewMode.CircularDomain, plan.Mode);
                Assert.NotEmpty(plan.PerimeterTiles);
                Assert.DoesNotContain((1, 0), plan.EffectTiles);
                Assert.DoesNotContain((5, 0), plan.EffectTiles);
                Assert.DoesNotContain((1, 4), plan.EffectTiles);
                Assert.DoesNotContain((5, 4), plan.EffectTiles);
            }

            // Knockback / Pull em skills NÃO-Self devem deslocar o ALVO, nunca fazer o herói deslizar!
            if (skill.Targeting is SpatialTargetingMode.LinearProjectile or SpatialTargetingMode.TargetLock && !skill.IsPassiveActivation)
            {
                var disp = skill.Effects.FirstOrDefault(e => e.Op == RealtimeEffectOpKind.Displacement);
                if (disp is not null && disp.DisplacementSqm != 0 &&
                    plan.Mode is SkillPreviewMode.MeleeStrike or SkillPreviewMode.RangedProjectile)
                {
                    Assert.Equal(plan.HeroStart, plan.HeroEnd);
                    Assert.Equal(Math.Sign(disp.DisplacementSqm), Math.Sign(plan.TargetDisplacementDeltaX));
                }
            }
        }
    }

    [Fact]
    public void SpatialDomain_UsesCircularAreaAndCircularPerimeter_NotSquare()
    {
        var center = new TileCoord(10, 10, 0);

        for (var r = 2; r <= 6; r++)
        {
            var area = ActiveSpatialDomain.GetCircularAreaTiles(center, r);
            var perim = ActiveSpatialDomain.GetCircularPerimeterTiles(center, r);

            // Bordas cardinais devem estar incluídas
            Assert.Contains(new TileCoord(10 + r, 10, 0), area);
            Assert.Contains(new TileCoord(10 - r, 10, 0), area);
            Assert.Contains(new TileCoord(10, 10 + r, 0), area);
            Assert.Contains(new TileCoord(10, 10 - r, 0), area);

            // Os 4 cantos do quadrado (±r, ±r) NÃO podem fazer parte do domínio circular!
            Assert.DoesNotContain(new TileCoord(10 + r, 10 + r, 0), area);
            Assert.DoesNotContain(new TileCoord(10 - r, 10 + r, 0), area);
            Assert.DoesNotContain(new TileCoord(10 + r, 10 - r, 0), area);
            Assert.DoesNotContain(new TileCoord(10 - r, 10 - r, 0), area);

            // Área circular deve ser estritamente menor que o quadrado (2r+1)^2
            Assert.True(area.Count < (2 * r + 1) * (2 * r + 1));
            Assert.All(perim, p => Assert.Contains(p, area));
            Assert.DoesNotContain(new TileCoord(10 + r, 10 + r, 0), perim);
        }

        // Valida em tempo real no AuthoritativeWorldLoop que abrir domínio emite VFX circular (sem cantos quadrados)
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 777);
        var caster = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "dom_circ",
            Name = "DomainCircleHero",
            Level = 30,
            Hp = 400, // <= 45% de 1000 para satisfazer condição de sovereign_abyss_horizon
            MaxHp = 1000,
            PrimaryResource = 400,
            MaxPrimaryResource = 400
        };
        Assert.True(loop.TrySpawnActor(caster, new TileCoord(10, 10, 0)));

        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("sovereign_abyss_horizon", GridDirection.South, 0, null));
        var castOut = loop.StepSingleTick();

        var dom = Assert.Single(loop.ActiveDomains);
        Assert.True(dom.Contains(new TileCoord(10 + dom.RadiusSqm, 10, 0)));
        Assert.False(dom.Contains(new TileCoord(10 + dom.RadiusSqm, 10 + dom.RadiusSqm, 0)));

        var castVfx = castOut.Select(e => e.Packet).OfType<TileEffectVfxPacket>().First(p => p.SkillId == "sovereign_abyss_horizon");
        Assert.DoesNotContain(new TileCoord(10 + dom.RadiusSqm, 10 + dom.RadiusSqm, 0), castVfx.AffectedTiles);
        Assert.Contains(new TileCoord(10 + dom.RadiusSqm, 10, 0), castVfx.AffectedTiles);
    }

    [Fact]
    public void AllSummonedWalls_UseMagicWallTerrainAndTibiaMagicWallSprite_NotStoneWall()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 4040)
        {
            EnforceTreeSkillUnlock = false
        };

        var hero = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "mw_hero",
            Name = "MagicWallHero",
            Level = 30,
            Hp = 800,
            MaxHp = 800,
            PrimaryResource = 500,
            MaxPrimaryResource = 500
        };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));

        // 1. Testa todas as skills que possuem SpawnTemporaryWall -> devem invocar TerrainTileKind.MagicWall (jamais StoneWall!)
        var wallTile = new TileCoord(12, 10, 0);
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("astral_prism_wall", GridDirection.East, 0, wallTile));
        _ = loop.StepSingleTick();

        Assert.Equal(TerrainTileKind.MagicWall, loop.Grid.GetTerrain(wallTile));
        Assert.False(loop.Grid.IsWalkableTerrain(wallTile));
        Assert.False(loop.Grid.HasLineOfSight(new TileCoord(10, 10, 0), new TileCoord(14, 10, 0)));

        // 2. Testa skill em área que invoca paredes em volta (phase_lattice_prison) -> todos os tiles invocados são MagicWall!
        for (var t = 0; t < 120; t++) _ = loop.StepSingleTick(); // zera cooldown + expira wall anterior
        Assert.Equal(TerrainTileKind.Grass, loop.Grid.GetTerrain(wallTile));

        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("phase_lattice_prison", GridDirection.East, 0, new TileCoord(13, 10, 0)));
        _ = loop.StepSingleTick();
        Assert.NotEmpty(loop.TemporaryWalls);
        Assert.All(loop.TemporaryWalls, w => Assert.Equal(TerrainTileKind.MagicWall, loop.Grid.GetTerrain(w.Coord)));

        // 3. Confirma o ID clássico da Magic Wall do Tibia no cache gráfico (2129)
        Assert.Equal(2129, Slopia.Client.Graphics.GpuSpriteCache.TibiaMagicWallClientItemId);
    }

    [Fact]
    public void AllWorldBridges_AreStrictlyStraight3SqmRectangles_AndValidatorRejectsCrookedBridges()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        // 1. Testes sintéticos negativos no WorldCoherenceValidator: ponte torta em L deve ser rejeitada!
        var baseGrid = new WorldGrid3D();
        var baseDoc = Slopia.Simulation.WorldGen.LayeredWorldGeneratorV2.GeneratePlayableSlice(baseGrid, content, seed: 0x510B1A2026UL);
        var cleanReport = Slopia.Simulation.WorldGen.WorldCoherenceValidator.ValidateWorld(baseGrid, baseDoc, content);
        Assert.DoesNotContain(cleanReport.Violations, v => v.RuleCode == "MALFORMED_BRIDGE_GEOMETRY");

        // Injeta ponte torta em L sobre água artificial -> DEVE gerar MALFORMED_BRIDGE_GEOMETRY
        for (var x = 40; x <= 46; x++)
            for (var y = 40; y <= 46; y++)
                baseGrid.SetRichCell(new TileCoord(x, y, 0), new RichTileCell(TerrainTileKind.Water, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.None));

        for (var x = 41; x <= 44; x++)
            for (var y = 42; y <= 44; y++)
                baseGrid.SetRichCell(new TileCoord(x, y, 0), new RichTileCell(TerrainTileKind.BridgeWood, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.BridgeSpan));
        baseGrid.SetRichCell(new TileCoord(44, 45, 0), new RichTileCell(TerrainTileKind.BridgeWood, BiomeKind.Fields, TilePropKind.None, 0, TileSemanticFlags.BridgeSpan));

        var badReport = Slopia.Simulation.WorldGen.WorldCoherenceValidator.ValidateWorld(baseGrid, baseDoc, content);
        Assert.Contains(badReport.Violations, v => v.RuleCode == "MALFORMED_BRIDGE_GEOMETRY");

        // 2. Auditoria real no mundo completo 512x512 (default seed + 2 seeds extras): ZERO pontes tortas ou fora de 3 SQMs!
        ulong[] seeds = [content.WorldGenConfig.DefaultSeed, 0x1001UL, 0x2002UL];
        foreach (var seed in seeds)
        {
            var grid = new WorldGrid3D();
            var doc = Slopia.Simulation.WorldGen.LayeredWorldGeneratorV2.GenerateFullWorld(grid, content, seed);
            var report = Slopia.Simulation.WorldGen.WorldCoherenceValidator.ValidateWorld(grid, doc, content);
            var bridgeViolations = report.Violations
                .Where(v => v.RuleCode is "MALFORMED_BRIDGE_GEOMETRY" or "DRY_BRIDGE_WITHOUT_LIQUID" or "ISOLATED_BRIDGE")
                .ToList();
            Assert.True(bridgeViolations.Count == 0,
                $"Seed 0x{seed:X} possui {bridgeViolations.Count} violação(ões) de ponte: {string.Join("; ", bridgeViolations.Take(5).Select(v => v.ToString()))}");
        }
    }

    [Fact]
    public void SwampWater_UsesAuthenticTibiaSwampSprite_AndTabShiftTabAndBattleListOnlySeeVisibleEntities()
    {
        // 1. SwampWater agora possui candidatos reais do Tibia (Venore swamp 4691..4694) ao invés de fallback plano verde
        var swampIds = Slopia.Client.Graphics.HeadlessWorldCaptureRenderer.GetGroundItemIdCandidates(TerrainTileKind.SwampWater, 0, true);
        Assert.NotEmpty(swampIds);
        Assert.Contains(4691, swampIds);

        // 2. TAB, Shift+TAB e Battle List veem APENAS entidades VISÍVEIS dentro da viewport do jogador!
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var hud = new TibiaClientHudState(content)
        {
            VisibleViewportHalfCols = 7,
            VisibleViewportHalfRows = 5
        };
        hud.ApplyServerPacket(new EnterWorldPacket(1, 1, 20, new TileCoord(10, 10, 0), content.ContentHash), 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(1, "SelfHero", false, new TileCoord(10, 10, 0), GridDirection.South, 128, 1, 1, 200, 200), 0.0);

        // 3 monstros VISÍVEIS na tela (distâncias 2, 4 e 6)
        hud.ApplyServerPacket(new EntitySpawnPacket(10, "MobA", true, new TileCoord(12, 10, 0), GridDirection.West, 27, 1, 1, 100, 100), 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(11, "MobB", true, new TileCoord(14, 10, 0), GridDirection.West, 27, 1, 1, 100, 100), 0.0);
        hud.ApplyServerPacket(new EntitySpawnPacket(12, "MobC", true, new TileCoord(16, 10, 0), GridDirection.West, 27, 1, 1, 100, 100), 0.0);
        // 1 monstro FORA da tela (dx = 9 > 7) — NÃO pode aparecer na Battle List nem no TAB!
        hud.ApplyServerPacket(new EntitySpawnPacket(13, "OffscreenMob", true, new TileCoord(19, 10, 0), GridDirection.West, 27, 1, 1, 100, 100), 0.0);

        var battleList = hud.GetBattleListEntities();
        Assert.Equal([10UL, 11UL, 12UL], battleList.Select(e => e.EntityId).ToArray());
        Assert.DoesNotContain(battleList, e => e.EntityId == 13UL);

        // TAB avança: 10 -> 11 -> 12 -> 10
        Assert.Equal(10UL, hud.SelectNearestNonPlayerEnemyTarget(reverse: false));
        Assert.Equal(11UL, hud.SelectNearestNonPlayerEnemyTarget(reverse: false));
        Assert.Equal(12UL, hud.SelectNearestNonPlayerEnemyTarget(reverse: false));

        // Shift+TAB volta para o alvo anterior: 12 -> 11 -> 10 -> 12!
        Assert.Equal(11UL, hud.SelectNearestNonPlayerEnemyTarget(reverse: true));
        Assert.Equal(10UL, hud.SelectNearestNonPlayerEnemyTarget(reverse: true));
        Assert.Equal(12UL, hud.SelectNearestNonPlayerEnemyTarget(reverse: true));
    }

    [Fact]
    public void WorldEdge_IsSealedByOceanCoastline_NeverLeaksIntoEmptyGrassVoid()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var grid = new WorldGrid3D();
        var doc = Slopia.Simulation.WorldGen.LayeredWorldGeneratorV2.GenerateFullWorld(grid, content, content.WorldGenConfig.DefaultSeed);

        var report = Slopia.Simulation.WorldGen.WorldCoherenceValidator.ValidateWorld(grid, doc, content);
        Assert.DoesNotContain(report.Violations, v => v.RuleCode == "OPEN_WORLD_EDGE_LEAK");

        var h = doc.HalfExtentSqm;
        Assert.Equal(h, grid.WorldBoundaryHalfExtent);

        // Qualquer coordenada além das 4 fronteiras retorna Water (oceano), jamais Grass vazia!
        Assert.Equal(TerrainTileKind.Water, grid.GetTerrain(new TileCoord(h + 1, 0, 0)));
        Assert.Equal(TerrainTileKind.Water, grid.GetTerrain(new TileCoord(-h - 1, 0, 0)));
        Assert.Equal(TerrainTileKind.Water, grid.GetTerrain(new TileCoord(0, h + 1, 0)));
        Assert.Equal(TerrainTileKind.Water, grid.GetTerrain(new TileCoord(0, -h - 1, 0)));

        // Jogador não consegue atravessar a borda do mundo para fora do continente gerado
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), grid, rngSeed: 123);
        var explorer = new LiveActorState { EntityId = 999, CharacterId = "edge_tester", Name = "Explorer", Hp = 500, MaxHp = 500 };
        // Mesmo forçando spawn próximo à borda, tentar cruzar para h+1 é bloqueado
        grid.SetTerrain(new TileCoord(h, 0, 0), TerrainTileKind.Grass);
        Assert.True(loop.TrySpawnActor(explorer, new TileCoord(h, 0, 0)));
        loop.EnqueueIntent(explorer.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        _ = loop.StepSingleTick();
        Assert.Equal(new TileCoord(h, 0, 0), loop.GetActorPosition(explorer.EntityId));
    }
}
