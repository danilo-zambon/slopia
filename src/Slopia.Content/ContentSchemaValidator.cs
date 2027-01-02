using System.Text.RegularExpressions;
using Slopia.Contracts;

namespace Slopia.Content;

public sealed record ContentValidationError(string Category, string ItemId, string Message);

/// <summary>
/// Validador determinístico de integridade estrutural, referencial e de i18n para todos os dados do jogo.
/// </summary>
public static partial class ContentSchemaValidator
{
    [GeneratedRegex(@"^[a-z][a-z0-9_]{1,63}$", RegexOptions.Compiled)]
    private static partial Regex SlugRegex();

    [GeneratedRegex(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled)]
    private static partial Regex HexColorRegex();

    public static IReadOnlyList<ContentValidationError> ValidateAll(
        GlossaryCatalog glossary,
        IReadOnlyList<GradePowerBandDefinition> gradeBands,
        IReadOnlyList<ExhaustGroupDefinition> exhaustGroups,
        IReadOnlyList<TileMaskDefinition> tileMasks,
        IReadOnlyList<PowerSourceDefinition> powerSources,
        IReadOnlyList<SpatialSkillDefinition> skills,
        IReadOnlyList<MonsterTemplateDefinition> monsters,
        IReadOnlyList<InnateFragmentDefinition>? innateFragments = null,
        IReadOnlyList<ConstellationNodeDefinition>? constellationNodes = null,
        IReadOnlyList<PhenomenonResonanceRuleDefinition>? phenomenonResonances = null,
        IReadOnlyList<ItemTemplateDefinition>? items = null,
        IReadOnlyList<HuntZoneDefinition>? huntZones = null,
        IReadOnlyList<TerrainMovementRuleDefinition>? terrainMovementRules = null,
        CombatRulesDefinition? combatRules = null,
        PvpRulesDefinition? pvpRules = null,
        ResolutionPriorityTableDefinition? resolutionPriorities = null,
        SafetyLimitsDefinition? safetyLimits = null,
        ContextPoliciesCatalogDefinition? contextPolicies = null,
        IReadOnlyList<TerrainElementalReactionRuleDefinition>? terrainReactions = null,
        IReadOnlyList<VocationDefinition>? vocations = null,
        IReadOnlyList<IndividualityDefinition>? individualities = null,
        IReadOnlyList<TreeVariantDefinition>? treeVariants = null,
        CharacterTreeRulesDefinition? treeRules = null,
        ItemSkillRulesDefinition? itemSkillRules = null,
        IReadOnlyList<InstancedRaidDefinition>? instancedRaids = null,
        EnergyCombatSystemsDefinition? energyCombatSystems = null,
        DomainAndVowsCatalogDefinition? domainAndVows = null,
        OriginsAndClansCatalogDefinition? originsAndClans = null,
        GradesAndMissionsCatalogDefinition? gradesAndMissions = null,
        CursesAndBestiaryCatalogDefinition? cursesAndBestiary = null)
    {
        var errors = new List<ContentValidationError>();

        // 1. Validar tokens internos do glossário
        foreach (var (key, _) in glossary.Entries)
        {
            var resolved = glossary.Resolve(key);
            if (resolved.Contains("[[missing:", StringComparison.Ordinal))
                errors.Add(new("i18n", key, $"Token de glossário não resolvido em '{key}': {resolved}"));
        }

        // 2. Validar Faixas de Grau (GradePowerBandDefinition)
        var gradeSet = new HashSet<PowerGrade>();
        foreach (var band in gradeBands)
        {
            if (!gradeSet.Add(band.Grade))
                errors.Add(new("grade_bands", band.Grade.ToString(), "Grau duplicado em grade_bands."));
            RequireI18n(glossary, band.NameKey, "grade_bands", band.Grade.ToString(), errors);
            if (band.MinPowerIndex <= 0 || band.MaxPowerIndex < band.MinPowerIndex)
                errors.Add(new("grade_bands", band.Grade.ToString(), "Faixa MinPowerIndex..MaxPowerIndex inválida."));
            if (band.MaxCrowdControlDutyCycle is <= 0 or > 0.85)
                errors.Add(new("grade_bands", band.Grade.ToString(), "MaxCrowdControlDutyCycle deve estar em (0, 0.85] para impedir stun-lock infinito."));
        }

        // 3. Validar Grupos de Exaustão
        var exhaustIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ex in exhaustGroups)
        {
            RequireSlug(ex.Id, "exhaust_groups", errors);
            if (!exhaustIds.Add(ex.Id))
                errors.Add(new("exhaust_groups", ex.Id, "ExhaustGroupId duplicado."));
            RequireI18n(glossary, ex.NameKey, "exhaust_groups", ex.Id, errors);
            if (ex.DefaultCooldownMs < 100)
                errors.Add(new("exhaust_groups", ex.Id, "DefaultCooldownMs deve ser >= 100ms (2 ticks a 20 Hz)."));
        }

        // 4. Validar Matrizes Espaciais (TileMasks)
        var maskIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mask in tileMasks)
        {
            RequireSlug(mask.Id, "tile_masks", errors);
            if (!maskIds.Add(mask.Id))
                errors.Add(new("tile_masks", mask.Id, "TileMaskId duplicado."));
            ValidateTileMask(mask, errors);
        }

        // 5. Validar Fontes de Poder
        var sourceIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var src in powerSources)
        {
            RequireSlug(src.Id, "power_sources", errors);
            if (!sourceIds.Add(src.Id))
                errors.Add(new("power_sources", src.Id, "PowerSourceId duplicado."));
            RequireI18n(glossary, src.NameKey, "power_sources", src.Id, errors);
            RequireI18n(glossary, src.SummaryKey, "power_sources", src.Id, errors);
            RequireI18n(glossary, src.ResourceNameKey, "power_sources", src.Id, errors);
            if (src.BaseMaxResource <= 0)
                errors.Add(new("power_sources", src.Id, "BaseMaxResource deve ser > 0."));
            if (src.PreferredElements.Count == 0)
                errors.Add(new("power_sources", src.Id, "PreferredElements não pode ser vazio."));
        }

        // 6. Validar Skills em Tempo Real (incluindo Peças Combináveis, Unicidade Visual e Diagnóstico "missing_mechanic")
        var skillIds = new HashSet<string>(StringComparer.Ordinal);
        var skillsById = new Dictionary<string, SpatialSkillDefinition>(StringComparer.Ordinal);
        var seenVisualFingerprints = new Dictionary<string, string>(StringComparer.Ordinal);
        var maxRangeLimit = safetyLimits?.MaxSkillRangeSqm ?? 18;
        var maxRecursionLimit = safetyLimits?.MaxTriggerRecursionDepth ?? 3;

        foreach (var sk in skills)
        {
            RequireSlug(sk.Id, "skills", errors);
            if (!skillIds.Add(sk.Id))
                errors.Add(new("skills", sk.Id, "SkillId duplicado."));
            else
                skillsById[sk.Id] = sk;
            RequireI18n(glossary, sk.NameKey, "skills", sk.Id, errors);
            RequireI18n(glossary, sk.DescriptionKey, "skills", sk.Id, errors);

            if (!sourceIds.Contains(sk.PowerSourceId))
                errors.Add(new("skills", sk.Id, $"PowerSourceId inexistente: '{sk.PowerSourceId}'."));
            if (!exhaustIds.Contains(sk.ExhaustGroupId))
                errors.Add(new("skills", sk.Id, $"ExhaustGroupId inexistente: '{sk.ExhaustGroupId}'."));
            if (!gradeSet.Contains(sk.Grade))
                errors.Add(new("skills", sk.Id, $"Grau '{sk.Grade}' não configurado em grade_bands."));

            var needsMask = sk.Targeting is SpatialTargetingMode.DirectionalMask
                or SpatialTargetingMode.CenteredMask
                or SpatialTargetingMode.CrosshairTileMask;

            if (needsMask && (string.IsNullOrWhiteSpace(sk.TileMaskId) || !maskIds.Contains(sk.TileMaskId)))
                errors.Add(new("skills", sk.Id, $"Modo {sk.Targeting} exige TileMaskId válido."));

            if (sk.CooldownMs < 0 || (!sk.IsUnrestrictedZeroCooldown && sk.CooldownMs < 100))
                errors.Add(new("skills", sk.Id, "CooldownMs deve ser >= 100ms (ou 0 em skills IsUnrestrictedZeroCooldown)."));
            if (sk.CastTimeMs < 0 || sk.ImpactDelayMs is < 0 or > 10000 || sk.ResourceCost < 0 || sk.HpPercentCost is < 0 or >= 1.0)
                errors.Add(new("skills", sk.Id, "Custos, CastTimeMs ou ImpactDelayMs fora dos limites físicos."));
            if (sk.RangeSqm < 0 || sk.RangeSqm > maxRangeLimit)
                errors.Add(new("skills", sk.Id, $"RangeSqm deve estar entre 0 e {maxRangeLimit} sqm."));
            if (sk.Effects.Count == 0 && (sk.ComposablePieces is null || sk.ComposablePieces.Count == 0))
                errors.Add(new("skills", sk.Id, "Skill deve possuir ao menos 1 RealtimeEffectOperation ou ComposableSkillPiece."));

            if (sk.BindingVow is not null)
                RequireI18n(glossary, sk.BindingVow.DescriptionKey, "skills", sk.Id, errors);

            if (!HexColorRegex().IsMatch(sk.Visual.PrimaryColorHex) ||
                !HexColorRegex().IsMatch(sk.Visual.SecondaryColorHex) ||
                !HexColorRegex().IsMatch(sk.Visual.AccentColorHex) ||
                !HexColorRegex().IsMatch(sk.Visual.OutlineColorHex ?? "#14101C"))
            {
                errors.Add(new("skills", sk.Id, "Cores de SkillVisualSpec devem estar no formato #RRGGBB."));
            }

            if (sk.Visual.Layers is not null)
            {
                if (sk.Visual.Layers.Count > 4)
                    errors.Add(new("skills", sk.Id, "SkillVisualSpec suporta no máximo 4 camadas adicionais."));
                foreach (var layer in sk.Visual.Layers)
                {
                    if (!HexColorRegex().IsMatch(layer.ColorHex))
                        errors.Add(new("skills", sk.Id, $"Cor inválida '{layer.ColorHex}' em camada de VFX."));
                }
            }

            // Rejeição obrigatória de combinação visual idêntica à de outra skill!
            var visualFingerprint = VisualSignatureFingerprinter.ComputeCanonicalFingerprint(sk.Visual);
            if (seenVisualFingerprints.TryGetValue(visualFingerprint, out var otherSkillId))
            {
                errors.Add(new("duplicate_visual", sk.Id, $"Combinação visual idêntica à da skill '{otherSkillId}' não é permitida."));
            }
            else
            {
                seenVisualFingerprints[visualFingerprint] = sk.Id;
            }

            // Registro explícito de "missing_mechanic" sem simplificar em silêncio!
            if (sk.RequestedMechanics is not null)
            {
                foreach (var reqMech in sk.RequestedMechanics)
                {
                    if (!MissingMechanicRegistry.IsSupported(reqMech))
                    {
                        errors.Add(new("missing_mechanic", sk.Id, $"Mecânica solicitada inexistente no motor: '{reqMech}'."));
                    }
                }
            }

            if (sk.ComposablePieces is not null)
            {
                foreach (var piece in sk.ComposablePieces)
                {
                    if (!Enum.IsDefined(piece.Kind))
                    {
                        errors.Add(new("missing_mechanic", sk.Id, $"ComposablePieceKind desconhecido: '{piece.Kind}'."));
                        continue;
                    }

                    ValidateComposablePiece(sk.Id, piece, maxRecursionLimit, errors);
                }
            }
        }

        var hasAnyItemExclusiveSkills = skills.Any(s => s.Scope == SkillScope.Item);

        // 7. Validar Monstros
        var monsterIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mon in monsters)
        {
            RequireSlug(mon.Id, "monsters", errors);
            if (!monsterIds.Add(mon.Id))
                errors.Add(new("monsters", mon.Id, "MonsterId duplicado."));
            RequireI18n(glossary, mon.NameKey, "monsters", mon.Id, errors);
            if (mon.MaxHp <= 0 || mon.StepDurationMs < 50 || mon.AttackIntervalMs < 200)
                errors.Add(new("monsters", mon.Id, "Parâmetros vitais/cadência inválidos."));
            if (mon.FootprintW is < 1 or > 3 || mon.FootprintH is < 1 or > 3)
                errors.Add(new("monsters", mon.Id, "Footprint do monstro deve ser entre 1x1 e 3x3."));
            if (mon.FleeBelowHpPercent is < 0.0 or > 0.90 || mon.TargetSwitchChance is < 0.0 or > 1.0 || mon.MaxSummons is < 0 or > 6)
                errors.Add(new("monsters", mon.Id, "Parâmetros de IA (FleeBelowHpPercent, TargetSwitchChance ou MaxSummons) inválidos."));
            if (mon.MinGoldDrop < 0 || mon.MaxGoldDrop < mon.MinGoldDrop)
                errors.Add(new("monsters", mon.Id, "Faixa MinGoldDrop..MaxGoldDrop inválida."));
            foreach (var mSkill in mon.SkillIds)
            {
                if (!skillIds.Contains(mSkill))
                    errors.Add(new("monsters", mon.Id, $"SkillId '{mSkill}' referenciada pelo monstro não existe."));
            }
        }

        // 8. Validar Fragmentos de Individualidade
        if (innateFragments is not null)
        {
            var fragIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var frag in innateFragments)
            {
                RequireSlug(frag.Id, "innate_fragments", errors);
                if (!fragIds.Add(frag.Id))
                    errors.Add(new("innate_fragments", frag.Id, "FragmentId duplicado."));
                RequireI18n(glossary, frag.NameKey, "innate_fragments", frag.Id, errors);
                RequireI18n(glossary, frag.SummaryKey, "innate_fragments", frag.Id, errors);
                if (frag.RarityWeight <= 0)
                    errors.Add(new("innate_fragments", frag.Id, "RarityWeight deve ser > 0."));
            }
        }

        // 9. Validar Nós da Constelação Radial
        if (constellationNodes is not null && constellationNodes.Count > 0)
        {
            var nodeIds = constellationNodes.Select(n => n.NodeId).ToHashSet(StringComparer.Ordinal);
            var seenNodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in constellationNodes)
            {
                RequireSlug(node.NodeId, "constellation_nodes", errors);
                if (!seenNodes.Add(node.NodeId))
                    errors.Add(new("constellation_nodes", node.NodeId, "NodeId duplicado."));
                RequireI18n(glossary, node.NameKey, "constellation_nodes", node.NodeId, errors);
                RequireI18n(glossary, node.DescriptionKey, "constellation_nodes", node.NodeId, errors);

                if (node.PowerSourceId is not null && !sourceIds.Contains(node.PowerSourceId))
                    errors.Add(new("constellation_nodes", node.NodeId, $"PowerSourceId '{node.PowerSourceId}' inexistente."));
                if (node.GrantedSkillId is not null)
                {
                    if (!skillsById.TryGetValue(node.GrantedSkillId, out var grantedSk))
                        errors.Add(new("constellation_nodes", node.NodeId, $"GrantedSkillId '{node.GrantedSkillId}' inexistente."));
                    else if (grantedSk.Scope == SkillScope.Item)
                        errors.Add(new("item_tree_exclusivity", node.NodeId, $"Skill de item '{node.GrantedSkillId}' jamais pode aparecer em nó de árvore."));
                }
                if (node.Ring > 6 || node.RequiredLevel is < 1 or > 100 || node.PointCost > 3)
                    errors.Add(new("constellation_nodes", node.NodeId, "Ring (0..6), RequiredLevel (1..100) ou PointCost (0..3) fora de faixa."));

                foreach (var pid in node.ParentNodeIds)
                {
                    if (!nodeIds.Contains(pid) || pid == node.NodeId)
                        errors.Add(new("constellation_nodes", node.NodeId, $"ParentNodeId '{pid}' inválido ou auto-referente."));
                }
            }
        }

        // 10. Validar Regras de Ressonância Cooperativa
        if (phenomenonResonances is not null)
        {
            var resIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in phenomenonResonances)
            {
                RequireSlug(rule.Id, "phenomenon_resonances", errors);
                if (!resIds.Add(rule.Id))
                    errors.Add(new("phenomenon_resonances", rule.Id, "ResonanceId duplicado."));
                RequireI18n(glossary, rule.NameKey, "phenomenon_resonances", rule.Id, errors);
                RequireI18n(glossary, rule.DescriptionKey, "phenomenon_resonances", rule.Id, errors);
                if (rule.BonusDamageMultiplier < 1.0 || rule.RadiusSqm is < 1 or > 8)
                    errors.Add(new("phenomenon_resonances", rule.Id, "Multiplicador ou raio de ressonância inválido."));
            }
        }

        // 11. Validar Itens (9 slots + consumíveis + peso + runas + raridade/skills exclusivas + grau) e Tabelas de Loot de Monstros
        var rarityRulesByKind = (itemSkillRules?.RarityRules ?? [])
            .ToDictionary(r => r.Rarity);
        if (itemSkillRules?.RarityRules is not null)
        {
            foreach (var rr in itemSkillRules.RarityRules)
            {
                RequireI18n(glossary, rr.NameKey, "item_skill_rules", rr.Rarity.ToString(), errors);
                RequireI18n(glossary, rr.PowerTierLabelKey, "item_skill_rules", rr.Rarity.ToString(), errors);
                if (rr.MinRolledSkills < 0 || rr.MaxRolledSkills < rr.MinRolledSkills)
                    errors.Add(new("item_skill_rules", rr.Rarity.ToString(), "Faixa MinRolledSkills..MaxRolledSkills inválida."));
                if (rr.Rarity is ItemRarity.Common or ItemRarity.Uncommon && (rr.MinRolledSkills != 0 || rr.MaxRolledSkills != 0))
                    errors.Add(new("item_skill_rules", rr.Rarity.ToString(), "Itens Comuns e Incomuns devem possuir 0 skills."));
            }
        }
        if (itemSkillRules?.GradeSynergies is not null)
        {
            foreach (var gs in itemSkillRules.GradeSynergies)
            {
                RequireI18n(glossary, gs.NameKey, "item_skill_rules", gs.Grade.ToString(), errors);
                if (gs.Grade > PowerGrade.SpecialGrade)
                    errors.Add(new("item_skill_rules", gs.Grade.ToString(), "Sinergia de item suporta graus de Grade4 até SpecialGrade."));
                if (gs.MinEquippedPiecesForBonus < 1)
                    errors.Add(new("item_skill_rules", gs.Grade.ToString(), "MinEquippedPiecesForBonus deve ser >= 1."));
            }
        }

        var bossAndRaidRewardItemIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mon in monsters)
        {
            if (mon.IsBoss && mon.LootTable is not null)
            {
                foreach (var entry in mon.LootTable)
                    bossAndRaidRewardItemIds.Add(entry.ItemTemplateId);
            }
        }
        if (instancedRaids is not null)
        {
            foreach (var raid in instancedRaids)
            {
                foreach (var rewardId in raid.RewardItemTemplateIds)
                    bossAndRaidRewardItemIds.Add(rewardId);
            }
        }

        var itemIds = new HashSet<string>(StringComparer.Ordinal);
        if (items is not null)
        {
            foreach (var item in items)
            {
                RequireSlug(item.Id, "items", errors);
                if (!itemIds.Add(item.Id))
                    errors.Add(new("items", item.Id, "ItemId duplicado."));
                RequireI18n(glossary, item.NameKey, "items", item.Id, errors);
                RequireI18n(glossary, item.DescriptionKey, "items", item.Id, errors);
                if (item.BaseGoldValue <= 0 || item.RequiredLevel is < 1 or > 100 || item.WeightOz <= 0)
                    errors.Add(new("items", item.Id, "BaseGoldValue, RequiredLevel ou WeightOz inválido."));
                if (item.Grade > PowerGrade.SpecialGrade)
                    errors.Add(new("items", item.Id, $"Grau de item '{item.Grade}' inválido (permitido: Grade4 até SpecialGrade)."));
                if (item.GrantedSkillId is not null)
                {
                    if (!skillsById.TryGetValue(item.GrantedSkillId, out var gSk))
                        errors.Add(new("items", item.Id, $"GrantedSkillId '{item.GrantedSkillId}' inexistente."));
                    else if (gSk.Scope != SkillScope.Item)
                        errors.Add(new("item_tree_exclusivity", item.Id, $"Skill de árvore '{item.GrantedSkillId}' jamais pode aparecer em item."));
                }
                if (item.RuneRangeSqm is < 0 or > 12)
                    errors.Add(new("items", item.Id, "RuneRangeSqm deve estar entre 0 e 12 sqm."));

                // Validar pool de skills exclusivas do item conforme raridade
                var pool = item.ItemSkillPoolIds ?? [];
                var seenPool = new HashSet<string>(StringComparer.Ordinal);
                foreach (var sid in pool)
                {
                    if (!seenPool.Add(sid))
                        errors.Add(new("items", item.Id, $"SkillId '{sid}' duplicado no pool do item."));
                    if (!skillsById.TryGetValue(sid, out var pSk))
                        errors.Add(new("items", item.Id, $"ItemSkillPoolIds referencia skill inexistente '{sid}'."));
                    else if (pSk.Scope != SkillScope.Item)
                        errors.Add(new("item_tree_exclusivity", item.Id, $"Skill de árvore '{sid}' jamais pode aparecer em item."));
                }

                if (item.Slot != EquipmentSlotKind.Consumable)
                {
                    var expectedMax = rarityRulesByKind.TryGetValue(item.Rarity, out var rRule)
                        ? rRule.MaxRolledSkills
                        : item.Rarity switch
                        {
                            ItemRarity.Rare => 1,
                            ItemRarity.Epic => 2,
                            ItemRarity.Legendary => 3,
                            _ => 0
                        };

                    if (item.Rarity is ItemRarity.Common or ItemRarity.Uncommon)
                    {
                        if (pool.Count > 0 || !string.IsNullOrWhiteSpace(item.GrantedSkillId))
                            errors.Add(new("items", item.Id, $"Item {item.Rarity} não deve possuir skills de item."));
                    }
                    else if (hasAnyItemExclusiveSkills && pool.Count < expectedMax)
                    {
                        errors.Add(new("items", item.Id, $"Item {item.Rarity} deve possuir ao menos {expectedMax} skill(s) exclusiva(s) no pool (possui {pool.Count})."));
                    }
                }

                // Itens de Grau Especial são raros e ligados a Bosses/Raids
                if (item.Grade == PowerGrade.SpecialGrade)
                {
                    if (!item.BossExclusive)
                        errors.Add(new("items", item.Id, "Item de Grau Especial (SpecialGrade) deve ser marcado como BossExclusive=true."));
                    if (item.Rarity is not (ItemRarity.Epic or ItemRarity.Legendary))
                        errors.Add(new("items", item.Id, "Item de Grau Especial (SpecialGrade) deve possuir raridade Épico ou Lendário."));
                    if (monsters.Any(m => m.IsBoss) && !bossAndRaidRewardItemIds.Contains(item.Id))
                        errors.Add(new("items", item.Id, "Item de Grau Especial (SpecialGrade) deve estar vinculado ao loot de ao menos um Boss ou Raid."));
                }
            }

            foreach (var mon in monsters)
            {
                if (mon.LootTable is null)
                    continue;
                foreach (var entry in mon.LootTable)
                {
                    if (!itemIds.Contains(entry.ItemTemplateId))
                        errors.Add(new("monsters", mon.Id, $"LootTable referencia ItemTemplateId '{entry.ItemTemplateId}' inexistente."));
                    if (entry.DropChance is <= 0.0 or > 1.0 || entry.MinQuantity < 1 || entry.MaxQuantity < entry.MinQuantity)
                        errors.Add(new("monsters", mon.Id, $"LootTable possui chance ou quantidade inválida em '{entry.ItemTemplateId}'."));
                }
            }
        }

        // 12. Validar Zonas de Caça / Fronteira PvP
        if (huntZones is not null)
        {
            var huntIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var hz in huntZones)
            {
                RequireSlug(hz.Id, "hunt_zones", errors);
                if (!huntIds.Add(hz.Id))
                    errors.Add(new("hunt_zones", hz.Id, "HuntZoneId duplicado."));
                RequireI18n(glossary, hz.NameKey, "hunt_zones", hz.Id, errors);
                if (hz.Center.Z is < -3 or > 2 || hz.RadiusSqm < 2 || hz.LeashRadiusSqm < hz.RadiusSqm)
                    errors.Add(new("hunt_zones", hz.Id, "Coordenada Z (-3..+2), RadiusSqm ou LeashRadiusSqm inválido."));
                foreach (var mid in hz.MonsterTemplateIds)
                {
                    if (!monsterIds.Contains(mid))
                        errors.Add(new("hunt_zones", hz.Id, $"MonsterTemplateId '{mid}' inexistente."));
                }
            }
        }

        // 13. Validar Regras de Movimento por Terreno e Regras de Combate Global
        if (terrainMovementRules is not null)
        {
            var seenTerrains = new HashSet<TerrainTileKind>();
            foreach (var tr in terrainMovementRules)
            {
                if (!seenTerrains.Add(tr.Terrain))
                    errors.Add(new("terrain_movement", tr.Terrain.ToString(), "Terreno duplicado em terrain_movement."));
                if (tr.StepCostMultiplier is < 0.25 or > 4.0)
                    errors.Add(new("terrain_movement", tr.Terrain.ToString(), "StepCostMultiplier deve estar entre 0.25 e 4.0."));
            }
        }

        if (combatRules is not null)
        {
            if (combatRules.LegacyTurnBaseMs < 500 || combatRules.GlobalCooldownMs is < 50 or > 2000)
                errors.Add(new("combat_rules", "global", "LegacyTurnBaseMs (>= 500ms) ou GlobalCooldownMs (50..2000ms) inválido."));
            if (combatRules.OffensiveAttackMultiplier <= combatRules.BalancedAttackMultiplier ||
                combatRules.DefensiveDefenseMultiplier <= combatRules.BalancedDefenseMultiplier)
            {
                errors.Add(new("combat_rules", "stances", "Multiplicadores de postura Offensive/Balanced/Defensive incoerentes."));
            }
        }

        if (pvpRules is not null)
        {
            if (pvpRules.AggressorMarkDurationMs < 1000 ||
                pvpRules.SerialAggressorKillThreshold < 2 ||
                pvpRules.SerialAggressorDurationMs < pvpRules.AggressorMarkDurationMs)
            {
                errors.Add(new("pvp_rules", "marks", "Parâmetros de duração ou limiar de Marcação de Agressor inválidos."));
            }
            if (pvpRules.PvpDamageMultiplier is < 0.25 or > 1.50 ||
                pvpRules.PvpHealMultiplier is < 0.25 or > 1.50 ||
                pvpRules.PvpShieldMultiplier is < 0.25 or > 1.50 ||
                pvpRules.PvpCritDamageCapMultiplier is < 1.10 or > 3.00 ||
                pvpRules.PvpGradeGapCompressionRatio is < 0.0 or > 1.0 ||
                pvpRules.PvpItemSynergyMultiplier is < 0.0 or > 1.50)
            {
                errors.Add(new("pvp_rules", "normalization", "Parâmetros de normalização PvP fora das faixas seguras."));
            }
        }

        // 14. Validar Prioridades de Resolução, Políticas PvP/Boss/Raid, Limites de Segurança e Reações de Terreno
        if (resolutionPriorities is not null)
        {
            if (resolutionPriorities.CausalZeroTier <= resolutionPriorities.TimeStopTier ||
                resolutionPriorities.TimeStopTier <= resolutionPriorities.DomainAndAreaLawTier)
            {
                errors.Add(new("resolution_priorities", "tiers", "Hierarquia de prioridade CausalZero > TimeStop > DomainAndAreaLaw inválida."));
            }
        }

        if (safetyLimits is not null)
        {
            if (safetyLimits.MaxTriggerRecursionDepth is < 1 or > 5)
                errors.Add(new("safety_limits", "recursion", "MaxTriggerRecursionDepth deve estar entre 1 e 5."));
            if (safetyLimits.EnforceFixedActiveEntityCapPerPlayer)
                errors.Add(new("safety_limits", "active_entities", "EnforceFixedActiveEntityCapPerPlayer deve permanecer false (sem limite fixo por jogador)."));
            if (safetyLimits.WorldTickBudgetCircuitBreakerMs is < 5.0 or > 48.0)
                errors.Add(new("safety_limits", "tick_budget", "WorldTickBudgetCircuitBreakerMs deve estar entre 5.0ms e 48.0ms (tick 20 Hz = 50ms)."));
        }

        if (contextPolicies is not null)
        {
            if (contextPolicies.AllowPermanentSkillRemovalOnPlayers)
                errors.Add(new("context_policies", "skill_steal", "Roubo de skill jamais pode remover permanentemente uma skill de outro jogador."));
            if (contextPolicies.PvpSkillStealBlockMaxMs is < 1000 or > 30000)
                errors.Add(new("context_policies", "skill_steal", "PvpSkillStealBlockMaxMs fora da faixa segura (1000..30000ms)."));
            if (contextPolicies.PvpTimeBubbleMaxMs is < 250 or > 4000 || contextPolicies.PvpForcedControlOrTransformMaxMs is < 250 or > 6000)
                errors.Add(new("context_policies", "pvp_caps", "Tetos PvP de tempo ou controle forçado fora da faixa segura."));
        }

        if (terrainReactions is not null)
        {
            var reactionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tr in terrainReactions)
            {
                RequireSlug(tr.Id, "terrain_reactions", errors);
                if (!reactionIds.Add(tr.Id))
                    errors.Add(new("terrain_reactions", tr.Id, "TerrainReactionId duplicado."));
            }
        }

        // 13. Validar Vocações (26 classes base: atributos, armas e comportamento de energia)
        if (vocations is not null && vocations.Count > 0)
        {
            var vocIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var voc in vocations)
            {
                RequireSlug(voc.Id, "vocations", errors);
                if (!vocIds.Add(voc.Id))
                    errors.Add(new("vocations", voc.Id, "VocationId duplicado."));
                RequireI18n(glossary, voc.NameKey, "vocations", voc.Id, errors);
                RequireI18n(glossary, voc.ArchetypeKey, "vocations", voc.Id, errors);
                RequireI18n(glossary, voc.SummaryKey, "vocations", voc.Id, errors);
                RequireI18n(glossary, voc.ResourceNameKey, "vocations", voc.Id, errors);
                if (!sourceIds.Contains(voc.DefaultPowerSourceId))
                    errors.Add(new("vocations", voc.Id, $"DefaultPowerSourceId '{voc.DefaultPowerSourceId}' inexistente."));
                if (voc.BaseMaxHp <= 0 || voc.BaseMaxEnergy <= 0 || voc.BaseAttackPower <= 0 || voc.BaseDefense < 0)
                    errors.Add(new("vocations", voc.Id, "Atributos base da vocação inválidos."));
                if (voc.PreferredWeaponCategories.Count == 0 || voc.PreferredElements.Count == 0)
                    errors.Add(new("vocations", voc.Id, "Vocação deve declarar armas preferidas e elementos preferidos."));
            }
        }

        // 14. Validar Regras da Árvore Completa, Individualidades e Variantes de 75 nós + 6..10 pontes
        var rules = treeRules ?? new CharacterTreeRulesDefinition();
        if (rules.MinIndividualities < 2 || rules.MaxIndividualities < rules.MinIndividualities || rules.TotalPaths != 6)
            errors.Add(new("tree_rules", "paths", "Configuração inválida de MinIndividualities/MaxIndividualities/TotalPaths."));
        if (rules.MaxLevelSkillPoints <= 0 || rules.BaseRespecGoldCost <= 0)
            errors.Add(new("tree_rules", "points", "MaxLevelSkillPoints e BaseRespecGoldCost devem ser > 0."));

        var variantById = new Dictionary<string, TreeVariantDefinition>(StringComparer.Ordinal);
        if (treeVariants is not null && treeVariants.Count > 0)
        {
            var globalNodeIds = new HashSet<string>(StringComparer.Ordinal);
            var globalBridgeIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (var variant in treeVariants)
            {
                RequireSlug(variant.VariantId, "tree_variants", errors);
                if (!variantById.TryAdd(variant.VariantId, variant))
                    errors.Add(new("tree_variants", variant.VariantId, "VariantId duplicado."));

                RequireI18n(glossary, variant.NameKey, "tree_variants", variant.VariantId, errors);
                RequireI18n(glossary, variant.PlaystyleSummaryKey, "tree_variants", variant.VariantId, errors);
                RequireI18n(glossary, variant.EvolutionArcKey, "tree_variants", variant.VariantId, errors);

                if (string.IsNullOrWhiteSpace(variant.PlaystyleArchetype))
                    errors.Add(new("tree_variants", variant.VariantId, "PlaystyleArchetype obrigatório."));

                if (variant.SignatureMarkers.Count == 0)
                    errors.Add(new("tree_variants", variant.VariantId, "SignatureMarkers não pode ser vazio."));

                // Validar composição de nós (exata quando ExpectedNodesPerVariant > 0; flexível e curada quando == 0)
                if (rules.ExpectedNodesPerVariant > 0)
                {
                    if (variant.Nodes.Count != rules.ExpectedNodesPerVariant)
                        errors.Add(new("tree_variants", variant.VariantId, $"Variante possui {variant.Nodes.Count} nós; esperado {rules.ExpectedNodesPerVariant}."));

                    var actives = variant.Nodes.Count(n => n.Kind == SkillTreeNodeKind.Active);
                    var modifiers = variant.Nodes.Count(n => n.Kind == SkillTreeNodeKind.Modifier);
                    var passives = variant.Nodes.Count(n => n.Kind == SkillTreeNodeKind.Passive);
                    var keystones = variant.Nodes.Count(n => n.Kind == SkillTreeNodeKind.Keystone);
                    var supremes = variant.Nodes.Count(n => n.Kind == SkillTreeNodeKind.Supreme);

                    if (actives != rules.ExpectedActivesPerVariant ||
                        modifiers != rules.ExpectedModifiersPerVariant ||
                        passives != rules.ExpectedPassivesPerVariant ||
                        keystones != rules.ExpectedKeystonesPerVariant ||
                        supremes != rules.ExpectedSupremesPerVariant)
                    {
                        errors.Add(new("tree_variants", variant.VariantId,
                            $"Composição inválida ({actives}A/{modifiers}M/{passives}P/{keystones}K/{supremes}S); esperado {rules.ExpectedActivesPerVariant}A/{rules.ExpectedModifiersPerVariant}M/{rules.ExpectedPassivesPerVariant}P/{rules.ExpectedKeystonesPerVariant}K/{rules.ExpectedSupremesPerVariant}S."));
                    }
                }
                else if (variant.Nodes.Count < 3)
                {
                    errors.Add(new("tree_variants", variant.VariantId, "Variante curada deve possuir ao menos 3 nós."));
                }

                // Validar evolução começo/meio/fim presente
                if (!variant.Nodes.Any(n => n.Stage == TreeEvolutionStage.Early) ||
                    !variant.Nodes.Any(n => n.Stage == TreeEvolutionStage.Mid) ||
                    !variant.Nodes.Any(n => n.Stage == TreeEvolutionStage.Late))
                {
                    errors.Add(new("tree_variants", variant.VariantId, "Variante deve conter nós em todos os 3 estágios de evolução (Early, Mid, Late)."));
                }

                var localNodeMap = new Dictionary<string, VariantTreeNodeDefinition>(StringComparer.Ordinal);
                var variantGrantedSkills = new HashSet<string>(StringComparer.Ordinal);
                var variantPassiveActivationCount = 0;
                foreach (var node in variant.Nodes)
                {
                    RequireSlug(node.NodeId, "variant_nodes", errors);
                    if (!localNodeMap.TryAdd(node.NodeId, node))
                        errors.Add(new("variant_nodes", node.NodeId, $"NodeId duplicado na variante '{variant.VariantId}'."));
                    if (!globalNodeIds.Add(node.NodeId))
                        errors.Add(new("variant_nodes", node.NodeId, "NodeId duplicado globalmente entre variantes."));

                    RequireI18n(glossary, node.NameKey, "variant_nodes", node.NodeId, errors);
                    RequireI18n(glossary, node.DescriptionKey, "variant_nodes", node.NodeId, errors);

                    if (node.RequiredLevel is < 1 or > 100 || node.PointCost is < 1 or > 3)
                        errors.Add(new("variant_nodes", node.NodeId, "RequiredLevel (1..100) ou PointCost (1..3) fora de faixa."));
                    if (node.GrantedSkillId is not null)
                    {
                        if (!skillsById.TryGetValue(node.GrantedSkillId, out var vnSkill))
                        {
                            errors.Add(new("variant_nodes", node.NodeId, $"GrantedSkillId '{node.GrantedSkillId}' inexistente."));
                        }
                        else
                        {
                            if (vnSkill.Scope == SkillScope.Item)
                                errors.Add(new("item_tree_exclusivity", node.NodeId, $"Skill de item '{node.GrantedSkillId}' jamais pode aparecer em nó de árvore."));
                            if (vnSkill.Scope == SkillScope.Monster)
                                errors.Add(new("monster_tree_exclusivity", node.NodeId, $"Skill interna de monstro '{node.GrantedSkillId}' jamais pode aparecer em nó de árvore."));
                            if (!variantGrantedSkills.Add(node.GrantedSkillId))
                                errors.Add(new("tree_variants", variant.VariantId, $"Skill repetida '{node.GrantedSkillId}' dentro da mesma variante '{variant.VariantId}'."));
                            if (vnSkill.IsPassiveActivation)
                                variantPassiveActivationCount++;
                        }
                    }
                }

                if (rules.ExpectedNodesPerVariant > 0 && variantGrantedSkills.Count > 0 && variantPassiveActivationCount < 2)
                {
                    errors.Add(new("tree_variants", variant.VariantId,
                        $"Variante '{variant.VariantId}' possui apenas {variantPassiveActivationCount} skill(s) de ativação passiva; esperado ao menos 2."));
                }

                // Conectividade BFS interna: todos os 75 nós devem ser alcançáveis a partir dos nós raiz (ParentNodeIds vazio)
                var childrenByParent = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                var roots = new List<string>();
                foreach (var node in variant.Nodes)
                {
                    if (node.ParentNodeIds.Count == 0)
                    {
                        roots.Add(node.NodeId);
                    }
                    else
                    {
                        foreach (var pid in node.ParentNodeIds)
                        {
                            if (!localNodeMap.ContainsKey(pid) || pid == node.NodeId)
                            {
                                errors.Add(new("variant_nodes", node.NodeId, $"ParentNodeId '{pid}' inválido na variante '{variant.VariantId}'."));
                                continue;
                            }
                            if (!childrenByParent.TryGetValue(pid, out var list))
                            {
                                list = [];
                                childrenByParent[pid] = list;
                            }
                            list.Add(node.NodeId);
                        }
                    }
                }

                if (roots.Count == 0)
                {
                    errors.Add(new("tree_variants", variant.VariantId, "Variante não possui nó raiz conectado ao centro."));
                }
                else
                {
                    var visited = new HashSet<string>(roots, StringComparer.Ordinal);
                    var queue = new Queue<string>(roots);
                    while (queue.Count > 0)
                    {
                        var curr = queue.Dequeue();
                        if (!childrenByParent.TryGetValue(curr, out var kids))
                            continue;
                        foreach (var kid in kids)
                        {
                            if (visited.Add(kid))
                                queue.Enqueue(kid);
                        }
                    }

                    if (visited.Count != localNodeMap.Count)
                        errors.Add(new("tree_variants", variant.VariantId,
                            $"Variante possui {localNodeMap.Count - visited.Count} nó(s) inalcançáveis a partir da raiz."));
                }

                // Validar 6 a 10 pontes além dos 75 nós (ou 0 pontes quando IsPureSkillsOnlyTree = true)
                if (variant.IsPureSkillsOnlyTree)
                {
                    if (variant.Nodes.Any(n => string.IsNullOrWhiteSpace(n.GrantedSkillId)))
                        errors.Add(new("tree_variants", variant.VariantId,
                            "Variante IsPureSkillsOnlyTree deve conter apenas nós das próprias skills (sem nós de melhoria/passiva extra)."));
                }
                else if (variant.Bridges.Count < rules.MinBridgesPerVariant || variant.Bridges.Count > rules.MaxBridgesPerVariant)
                    errors.Add(new("tree_variants", variant.VariantId,
                        $"Variante possui {variant.Bridges.Count} pontes; esperado entre {rules.MinBridgesPerVariant} e {rules.MaxBridgesPerVariant}."));

                foreach (var bridge in variant.Bridges)
                {
                    RequireSlug(bridge.BridgeId, "bridge_nodes", errors);
                    if (!globalBridgeIds.Add(bridge.BridgeId))
                        errors.Add(new("bridge_nodes", bridge.BridgeId, "BridgeId duplicado globalmente."));

                    RequireI18n(glossary, bridge.NameKey, "bridge_nodes", bridge.BridgeId, errors);
                    RequireI18n(glossary, bridge.DescriptionKey, "bridge_nodes", bridge.BridgeId, errors);

                    if (!localNodeMap.ContainsKey(bridge.AnchorNodeId))
                        errors.Add(new("bridge_nodes", bridge.BridgeId, $"AnchorNodeId '{bridge.AnchorNodeId}' não existe na variante '{variant.VariantId}'."));
                    if (bridge.RequiredLeftMarkers.Count == 0 || bridge.RequiredRightMarkers.Count == 0)
                        errors.Add(new("bridge_nodes", bridge.BridgeId, "Ponte deve exigir marcadores em ambos os lados (Left e Right)."));
                    if (bridge.InternalCooldownMs < 500)
                        errors.Add(new("bridge_nodes", bridge.BridgeId, "InternalCooldownMs da ponte deve ser >= 500ms para evitar laços."));
                    if (bridge.MaxChainDepth < 1 || bridge.MaxChainDepth > rules.MaxBridgeChainDepth)
                        errors.Add(new("bridge_nodes", bridge.BridgeId, $"MaxChainDepth da ponte fora de [1..{rules.MaxBridgeChainDepth}]."));
                    if (bridge.TriggeredSkillId is not null)
                    {
                        if (!skillsById.TryGetValue(bridge.TriggeredSkillId, out var brSkill))
                            errors.Add(new("bridge_nodes", bridge.BridgeId, $"TriggeredSkillId '{bridge.TriggeredSkillId}' inexistente."));
                        else if (brSkill.Scope == SkillScope.Item)
                            errors.Add(new("item_tree_exclusivity", bridge.BridgeId, $"Skill de item '{bridge.TriggeredSkillId}' jamais pode aparecer em ponte de árvore."));
                    }

                    // Proibir auto-loop direto na própria ponte (emitir o mesmo marcador que consome)
                    var leftAndRight = new HashSet<string>(bridge.RequiredLeftMarkers, StringComparer.Ordinal);
                    foreach (var rm in bridge.RequiredRightMarkers) leftAndRight.Add(rm);
                    if (bridge.EmittedMarkers.Any(leftAndRight.Contains))
                        errors.Add(new("bridge_nodes", bridge.BridgeId, "Ponte não pode emitir o mesmo marcador que requer (auto-loop proibido)."));
                }
            }
        }

        if (individualities is not null && individualities.Count > 0)
        {
            var indIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ind in individualities)
            {
                RequireSlug(ind.Id, "individualities", errors);
                if (!indIds.Add(ind.Id))
                    errors.Add(new("individualities", ind.Id, "IndividualityId duplicado."));

                RequireI18n(glossary, ind.NameKey, "individualities", ind.Id, errors);
                RequireI18n(glossary, ind.FantasySummaryKey, "individualities", ind.Id, errors);
                if (!sourceIds.Contains(ind.PowerSourceId))
                    errors.Add(new("individualities", ind.Id, $"PowerSourceId '{ind.PowerSourceId}' inexistente."));
                if (ind.RollWeight <= 0)
                    errors.Add(new("individualities", ind.Id, "RollWeight deve ser > 0."));
                if (ind.VariantIds.Count is < 1 or > 3)
                    errors.Add(new("individualities", ind.Id, "Individualidade deve possuir entre 1 e 3 variantes."));

                var seenArchetypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var vid in ind.VariantIds)
                {
                    if (!variantById.TryGetValue(vid, out var variant))
                    {
                        errors.Add(new("individualities", ind.Id, $"VariantId '{vid}' não encontrado."));
                        continue;
                    }
                    if (!string.Equals(variant.IndividualityId, ind.Id, StringComparison.Ordinal))
                        errors.Add(new("individualities", ind.Id, $"Variante '{vid}' aponta para IndividualityId '{variant.IndividualityId}'."));
                    if (!seenArchetypes.Add(variant.PlaystyleArchetype))
                        errors.Add(new("individualities", ind.Id, $"PlaystyleArchetype '{variant.PlaystyleArchetype}' repetido entre variantes da mesma individualidade (variantes devem explorar estilos diferentes)."));
                }
            }
        }

        if (energyCombatSystems is not null)
        {
            var e = energyCombatSystems.Energy;
            RequireI18n(glossary, e.EnergyNameKey, "energy_systems", "energy", errors);
            RequireI18n(glossary, e.BodyReinforcementNameKey, "energy_systems", "body_reinforcement", errors);
            RequireI18n(glossary, e.ExhaustionNameKey, "energy_systems", "exhaustion", errors);
            if (e.BaseReserve <= 0 || e.BaseOutput <= 0 || e.BaseControl <= 0 || e.ExhaustionDurationSeconds <= 0)
                errors.Add(new("energy_systems", "energy", "Reserva, Saída, Controle e ExhaustionDurationSeconds devem ser > 0."));

            var rh = energyCombatSystems.ReverseHeal;
            RequireI18n(glossary, rh.NameKey, "energy_systems", "reverse_heal", errors);
            if (rh.AllowRevive)
                errors.Add(new("energy_systems", "reverse_heal", "Cura Reversa jamais pode reviver alvos mortos (AllowRevive deve ser false)."));
            if (rh.EnergyCost <= 0 || rh.MinimumControlRequired <= 0 || rh.CooldownSeconds <= 0)
                errors.Add(new("energy_systems", "reverse_heal", "Custo, Controle mínimo e recarga em segundos de Cura Reversa devem ser > 0."));

            var sc = energyCombatSystems.SpecialCrit;
            RequireI18n(glossary, sc.NameKey, "energy_systems", "special_crit", errors);
            RequireI18n(glossary, sc.ZoneStateNameKey, "energy_systems", "zone_state", errors);
            if (sc.BaseChanceMin < 0.01 || sc.BaseChanceMax > 0.03 || sc.BaseChanceMax < sc.BaseChanceMin)
                errors.Add(new("energy_systems", "special_crit", "Chance base do crítico especial deve estar entre 1% (0.01) e 3% (0.03)."));
            if (sc.MaxChanceCap <= sc.BaseChanceMax || sc.MaxChanceCap > 0.50)
                errors.Add(new("energy_systems", "special_crit", "MaxChanceCap do crítico especial inválido."));
            if (sc.ZoneDurationSeconds <= 0 || sc.ChainWindowSeconds <= 0)
                errors.Add(new("energy_systems", "special_crit", "Durações em segundos de Zona e janela de sequência devem ser > 0."));
        }

        if (domainAndVows is not null)
        {
            var dom = domainAndVows.Domain;
            RequireI18n(glossary, dom.NameKey, "domain_rules", "domain", errors);
            RequireI18n(glossary, dom.BurnoutNameKey, "domain_rules", "burnout", errors);
            if (dom.RequiredEvolutionStage < 3)
                errors.Add(new("domain_rules", "evolution", "Expansão de Domínio exige Evolução III (RequiredEvolutionStage >= 3)."));
            if (dom.DefaultDurationSeconds <= 0 || dom.IndividualityBurnoutSeconds <= 0 || dom.SimpleDomainDurationSeconds <= 0)
                errors.Add(new("domain_rules", "durations", "Durações em segundos de Domínio, Queima e Contramedidas devem ser > 0."));

            var vc = domainAndVows.Vows;
            if (vc.MaxVowSlots < 1 || vc.MaxVowBudget < 1 || vc.DefaultBreakPenaltySeconds <= 0)
                errors.Add(new("binding_vows", "limits", "MaxVowSlots, MaxVowBudget e DefaultBreakPenaltySeconds devem ser > 0."));

            if (vc.Vows is { Count: > 0 })
            {
                var vowIds = new HashSet<string>(StringComparer.Ordinal);
                var seenCats = new HashSet<BindingVowCategory>();
                foreach (var v in vc.Vows)
                {
                    RequireSlug(v.Id, "binding_vows", errors);
                    if (!vowIds.Add(v.Id))
                        errors.Add(new("binding_vows", v.Id, "BindingVow Id duplicado."));
                    RequireI18n(glossary, v.NameKey, "binding_vows", v.Id, errors);
                    RequireI18n(glossary, v.DescriptionKey, "binding_vows", v.Id, errors);
                    seenCats.Add(v.Category);
                    if (v.BudgetCost <= 0 || v.BudgetCost > vc.MaxVowBudget || v.BreakPenaltySeconds <= 0)
                        errors.Add(new("binding_vows", v.Id, "BudgetCost ou BreakPenaltySeconds do voto inválido."));
                }
                if (seenCats.Count < 5)
                    errors.Add(new("binding_vows", "categories", "Catálogo de Votos deve cobrir todas as 5 categorias (Action, Condition, Time, Information, Cost)."));
            }
        }

        if (originsAndClans is not null)
        {
            if (originsAndClans.Origins.Count > 0)
            {
                var sumWeight = originsAndClans.Origins.Sum(o => o.ProbabilityWeight);
                if (Math.Abs(sumWeight - 1.0) > 0.001)
                    errors.Add(new("origins", "weights", $"Soma dos pesos de Origens deve ser 1.00 (atual: {sumWeight:F3})."));

                foreach (var orig in originsAndClans.Origins)
                {
                    RequireI18n(glossary, orig.NameKey, "origins", orig.Origin.ToString(), errors);
                    RequireI18n(glossary, orig.DescriptionKey, "origins", orig.Origin.ToString(), errors);
                    if (orig.Origin == CharacterOriginKind.CelestialRestriction && (!orig.PhysicalOnlyIndividualities || orig.EnergyReserveMultiplier > 0.10))
                        errors.Add(new("origins", "CelestialRestriction", "Restrição Celeste deve ter pouca ou nenhuma energia (<= 0.10) e apenas individualidades físicas."));
                }
            }

            if (originsAndClans.Clans.Count > 0)
            {
                if (originsAndClans.Clans.Count is < 8 or > 12)
                    errors.Add(new("clans", "count", $"Clãs devem estar entre 8 e 12 (atual: {originsAndClans.Clans.Count})."));

                var clanIds = originsAndClans.Clans.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
                foreach (var clan in originsAndClans.Clans)
                {
                    RequireSlug(clan.Id, "clans", errors);
                    RequireI18n(glossary, clan.NameKey, "clans", clan.Id, errors);
                    RequireI18n(glossary, clan.TraitDescriptionKey, "clans", clan.Id, errors);
                    if (!skillsById.TryGetValue(clan.CommonTechniqueSkillId, out var cSk) || cSk.Scope != SkillScope.Tree)
                        errors.Add(new("clans", clan.Id, $"CommonTechniqueSkillId '{clan.CommonTechniqueSkillId}' deve existir como skill de árvore."));
                    foreach (var rival in clan.RivalClanIds)
                    {
                        if (!clanIds.Contains(rival) || rival == clan.Id)
                            errors.Add(new("clans", clan.Id, $"RivalClanId '{rival}' inválido."));
                    }
                }
            }
        }

        if (gradesAndMissions is not null)
        {
            foreach (var p in gradesAndMissions.Promotions)
            {
                if (p.ExamTimeLimitSeconds <= 0 || !monsterIds.Contains(p.ExamBossTemplateId))
                    errors.Add(new("grade_promotions", p.ExamVeilId, "ExamTimeLimitSeconds deve ser > 0 e ExamBossTemplateId deve existir."));
            }
            foreach (var m in gradesAndMissions.ZoneMissions)
            {
                RequireSlug(m.Id, "zone_missions", errors);
                RequireI18n(glossary, m.TitleKey, "zone_missions", m.Id, errors);
                RequireI18n(glossary, m.DescriptionKey, "zone_missions", m.Id, errors);
                if (!monsterIds.Contains(m.TargetMonsterTemplateId) || m.RequiredKills <= 0)
                    errors.Add(new("zone_missions", m.Id, "TargetMonsterTemplateId inválido ou RequiredKills <= 0."));
            }
        }

        if (cursesAndBestiary is not null)
        {
            var cr = cursesAndBestiary.CurseRules;
            if (!cr.PermanentLossOnAbsorbedCurseDeath || cr.MaxAbsorbedCursesBase <= 0)
                errors.Add(new("curse_rules", "absorption", "Absorção de Maldições deve ter limite > 0 e perda definitiva."));
            var ab = cursesAndBestiary.AdaptiveBossRules;
            if (ab.ResistanceStepPerRepeat <= 0 || ab.MaxAdaptiveResistanceCap is <= 0 or > 0.85 || ab.AdaptationDecayWindowSeconds <= 0)
                errors.Add(new("adaptive_boss", "rules", "Parâmetros de adaptação de Boss inválidos."));
            foreach (var be in cursesAndBestiary.Bestiary)
            {
                if (!monsterIds.Contains(be.MonsterTemplateId))
                    errors.Add(new("bestiary", be.MonsterTemplateId, "MonsterTemplateId inexistente no Bestiário."));
                RequireI18n(glossary, be.LoreKey, "bestiary", be.MonsterTemplateId, errors);
            }
        }

        return errors;
    }

    private static void ValidateComposablePiece(
        string skillId,
        ComposableSkillPiece piece,
        int maxRecursionLimit,
        List<ContentValidationError> errors)
    {
        switch (piece.Kind)
        {
            case ComposablePieceKind.P01_TriggerAndGate:
                if (piece.TriggerGate is null)
                    errors.Add(new("skills", skillId, "P01_TriggerAndGate exige bloco TriggerGate."));
                else if (piece.TriggerGate.MaxRecursionDepth < 1 || piece.TriggerGate.MaxRecursionDepth > maxRecursionLimit)
                    errors.Add(new("skills", skillId, $"MaxRecursionDepth de P01 deve estar em [1..{maxRecursionLimit}]."));
                break;

            case ComposablePieceKind.P02_KinematicsAndBodyGeometry:
                if (piece.Kinematics is null)
                    errors.Add(new("skills", skillId, "P02_KinematicsAndBodyGeometry exige bloco Kinematics."));
                else if (piece.Kinematics.BounceCount is < 0 or > 8 || piece.Kinematics.ChainCount is < 0 or > 8)
                    errors.Add(new("skills", skillId, "BounceCount e ChainCount devem estar entre 0 e 8."));
                break;

            case ComposablePieceKind.P03_VitalitySacrificeAndMeters:
                if (piece.Vitality is null)
                    errors.Add(new("skills", skillId, "P03_VitalitySacrificeAndMeters exige bloco Vitality."));
                break;

            case ComposablePieceKind.P04_MarkAccrualAndDelayedPayload:
                if (piece.MarkAccrual is null || string.IsNullOrWhiteSpace(piece.MarkAccrual.MarkTag))
                    errors.Add(new("skills", skillId, "P04_MarkAccrualAndDelayedPayload exige MarkAccrual com MarkTag válido."));
                break;

            case ComposablePieceKind.P05_ForceGravityAndTraversal:
                if (piece.ForceTraversal is null)
                    errors.Add(new("skills", skillId, "P05_ForceGravityAndTraversal exige bloco ForceTraversal."));
                break;

            case ComposablePieceKind.P06_InterceptorNullifierAndAdaptation:
                if (piece.Interceptor is null)
                    errors.Add(new("skills", skillId, "P06_InterceptorNullifierAndAdaptation exige bloco Interceptor."));
                break;

            case ComposablePieceKind.P07_LoadoutFormAndBodyOverride:
                if (piece.LoadoutOverride is null || string.IsNullOrWhiteSpace(piece.LoadoutOverride.FormOrLoadoutId))
                    errors.Add(new("skills", skillId, "P07_LoadoutFormAndBodyOverride exige LoadoutOverride com FormOrLoadoutId."));
                break;

            case ComposablePieceKind.P08_AutonomousEntityAndArmy:
                if (piece.AutonomousEntity is null)
                    errors.Add(new("skills", skillId, "P08_AutonomousEntityAndArmy exige bloco AutonomousEntity."));
                break;

            case ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion:
                if (piece.SlotMutation is null)
                    errors.Add(new("skills", skillId, "P09_SkillSlotMutatorAndComboFusion exige bloco SlotMutation."));
                break;

            case ComposablePieceKind.P10_ServerRollContractAndRuleDomain:
                if (piece.RollContractRule is null)
                    errors.Add(new("skills", skillId, "P10_ServerRollContractAndRuleDomain exige bloco RollContractRule."));
                break;

            case ComposablePieceKind.P11_ControllerOverrideAndFormChain:
                if (piece.ControllerChain is null)
                    errors.Add(new("skills", skillId, "P11_ControllerOverrideAndFormChain exige bloco ControllerChain."));
                break;

            case ComposablePieceKind.P12_ProgressionEvolutionAndCap:
                if (piece.Progression is null)
                    errors.Add(new("skills", skillId, "P12_ProgressionEvolutionAndCap exige bloco Progression."));
                else if (piece.Progression.HardBonusCap is <= 0.0 or > 0.65)
                    errors.Add(new("skills", skillId, "P12 exige HardBonusCap obrigatório em (0.0, 0.65] para não anular o teto de pontos."));
                break;

            case ComposablePieceKind.S01_TemporalClockAndRewind:
                if (piece.Temporal is null)
                    errors.Add(new("skills", skillId, "S01_TemporalClockAndRewind exige bloco Temporal."));
                break;

            case ComposablePieceKind.S02_TopologicalLinkAndPocket:
                if (piece.Topological is null)
                    errors.Add(new("skills", skillId, "S02_TopologicalLinkAndPocket exige bloco Topological."));
                break;

            case ComposablePieceKind.S03_PerObserverPerceptualFilter:
                if (piece.Perceptual is null)
                    errors.Add(new("skills", skillId, "S03_PerObserverPerceptualFilter exige bloco Perceptual."));
                break;

            case ComposablePieceKind.S04_ReactiveAndDestructibleTerrain:
                if (piece.ReactiveTerrain is null)
                    errors.Add(new("skills", skillId, "S04_ReactiveAndDestructibleTerrain exige bloco ReactiveTerrain."));
                break;
        }
    }

    private static void RequireSlug(string id, string category, List<ContentValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(id) || !SlugRegex().IsMatch(id))
            errors.Add(new(category, id ?? "<null>", $"Identificador '{id}' inválido (use snake_case [a-z0-9_])."));
    }

    private static void RequireI18n(GlossaryCatalog glossary, string key, string category, string itemId, List<ContentValidationError> errors)
    {
        if (!glossary.ContainsKey(key))
            errors.Add(new(category, itemId, $"Chave i18n ausente no glossário: '{key}'."));
    }

    private static void ValidateTileMask(TileMaskDefinition mask, List<ContentValidationError> errors)
    {
        if (mask.Rows.Count == 0 || mask.Rows.Count > 15)
        {
            errors.Add(new("tile_masks", mask.Id, "TileMask deve ter entre 1 e 15 linhas."));
            return;
        }

        var width = mask.Rows[0].Length;
        if (width == 0 || width > 15)
        {
            errors.Add(new("tile_masks", mask.Id, "Largura da TileMask deve estar entre 1 e 15 colunas."));
            return;
        }

        var centerCount = 0;
        var activeCount = 0;
        foreach (var row in mask.Rows)
        {
            if (row.Length != width)
            {
                errors.Add(new("tile_masks", mask.Id, "Todas as linhas da TileMask devem ter o mesmo comprimento."));
                return;
            }

            foreach (var ch in row)
            {
                if (ch == 'C')
                {
                    centerCount++;
                }
                else if (ch == '1' || ch == 'X')
                {
                    activeCount++;
                }
                else if (ch is not ('0' or '.'))
                {
                    errors.Add(new("tile_masks", mask.Id, $"Caractere inválido '{ch}' na TileMask (use C, X, 1, 0 ou .)."));
                    return;
                }
            }
        }

        if (centerCount + (mask.Rows.SelectMany(r => r).Count(c => c == 'X')) != 1)
            errors.Add(new("tile_masks", mask.Id, "TileMask deve conter exatamente 1 âncora 'C' (origem sem acerto) ou 'X' (origem também atingida)."));

        if (activeCount == 0 && !mask.Rows.Any(r => r.Contains('X')))
            errors.Add(new("tile_masks", mask.Id, "TileMask não possui nenhum tile ativo ('1' ou 'X')."));
    }
}
