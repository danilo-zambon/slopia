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
        IReadOnlyList<TerrainElementalReactionRuleDefinition>? terrainReactions = null)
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
        var seenVisualFingerprints = new Dictionary<string, string>(StringComparer.Ordinal);
        var maxRangeLimit = safetyLimits?.MaxSkillRangeSqm ?? 18;
        var maxRecursionLimit = safetyLimits?.MaxTriggerRecursionDepth ?? 3;

        foreach (var sk in skills)
        {
            RequireSlug(sk.Id, "skills", errors);
            if (!skillIds.Add(sk.Id))
                errors.Add(new("skills", sk.Id, "SkillId duplicado."));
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

            if (sk.CooldownMs < 100)
                errors.Add(new("skills", sk.Id, "CooldownMs deve ser >= 100ms."));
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
                if (node.GrantedSkillId is not null && !skillIds.Contains(node.GrantedSkillId))
                    errors.Add(new("constellation_nodes", node.NodeId, $"GrantedSkillId '{node.GrantedSkillId}' inexistente."));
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

        // 11. Validar Itens (9 slots + consumíveis + peso + runas) e Tabelas de Loot de Monstros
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
                if (item.GrantedSkillId is not null && !skillIds.Contains(item.GrantedSkillId))
                    errors.Add(new("items", item.Id, $"GrantedSkillId '{item.GrantedSkillId}' inexistente."));
                if (item.RuneRangeSqm is < 0 or > 12)
                    errors.Add(new("items", item.Id, "RuneRangeSqm deve estar entre 0 e 12 sqm."));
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
