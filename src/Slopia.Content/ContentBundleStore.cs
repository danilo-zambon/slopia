using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Slopia.Contracts;

namespace Slopia.Content;

/// <summary>
/// Snapshot completo, validado e 100% imutável de todo o conteúdo carregado no mundo.
/// Pode ser trocado atomicamente entre dois ticks sem bloquear nem corromper a simulação.
/// </summary>
public sealed class ImmutableWorldContent
{
    public string ContentHash { get; }
    public int Revision { get; }
    public GlossaryCatalog Glossary { get; }
    public IReadOnlyDictionary<PowerGrade, GradePowerBandDefinition> GradeBands { get; }
    public IReadOnlyDictionary<string, ExhaustGroupDefinition> ExhaustGroups { get; }
    public IReadOnlyDictionary<string, TileMaskDefinition> TileMasks { get; }
    public IReadOnlyDictionary<string, PowerSourceDefinition> PowerSources { get; }
    public IReadOnlyDictionary<string, SpatialSkillDefinition> Skills { get; }
    public IReadOnlyDictionary<string, MonsterTemplateDefinition> Monsters { get; }
    public IReadOnlyDictionary<string, InnateFragmentDefinition> InnateFragments { get; }
    public IReadOnlyDictionary<string, ConstellationNodeDefinition> ConstellationNodes { get; }
    public IReadOnlyList<PhenomenonResonanceRuleDefinition> PhenomenonResonances { get; }
    public IReadOnlyDictionary<string, ItemTemplateDefinition> Items { get; }
    public IReadOnlyDictionary<string, HuntZoneDefinition> HuntZones { get; }
    public IReadOnlyDictionary<TerrainTileKind, TerrainMovementRuleDefinition> TerrainMovementRules { get; }
    public CombatRulesDefinition CombatRules { get; }
    public PvpRulesDefinition PvpRules { get; }
    public ResolutionPriorityTableDefinition ResolutionPriorities { get; }
    public SafetyLimitsDefinition SafetyLimits { get; }
    public ContextPoliciesCatalogDefinition ContextPolicies { get; }
    public IReadOnlyList<TerrainElementalReactionRuleDefinition> TerrainReactions { get; }
    public IReadOnlyDictionary<RegionEmotionKind, RegionEmotionDefinition> RegionEmotions { get; }
    public IReadOnlyDictionary<string, NpcDefinition> Npcs { get; }
    public IReadOnlyDictionary<string, OpenWorldDungeonDefinition> OpenWorldDungeons { get; }
    public IReadOnlyDictionary<string, InstancedRaidDefinition> InstancedRaids { get; }
    public WorldGenerationConfig WorldGenConfig { get; }
    public IReadOnlyDictionary<string, VocationDefinition> Vocations { get; }
    public IReadOnlyDictionary<string, IndividualityDefinition> Individualities { get; }
    public IReadOnlyDictionary<string, TreeVariantDefinition> TreeVariants { get; }
    public CharacterTreeRulesDefinition TreeRules { get; }
    public ItemSkillRulesDefinition ItemSkillRules { get; }
    public EnergyCombatSystemsDefinition EnergyCombatSystems { get; }
    public DomainAndVowsCatalogDefinition DomainAndVows { get; }
    public OriginsAndClansCatalogDefinition OriginsAndClans { get; }
    public GradesAndMissionsCatalogDefinition GradesAndMissions { get; }
    public CursesAndBestiaryCatalogDefinition CursesAndBestiary { get; }
    public WorldGenV2CatalogDefinition WorldGenV2 { get; }
    public WorldGenV3RulesDefinition WorldGenV3 { get; }
    public IReadOnlyList<DungeonRoomLayoutDefinition> DungeonRoomLayouts { get; }
    public AttributeScalingRulesDefinition AttributeRules { get; }
    public IReadOnlyDictionary<string, PoraoRelicDefinition> PoraoRelics { get; }
    public IReadOnlyList<PoraoRelicDefinition> PoraoRelicCatalog { get; }
    public IReadOnlyDictionary<string, ArchonCreationCreatureDefinition> ArchonCreationCreatures { get; }
    public IReadOnlyList<ArchonCreationCreatureDefinition> ArchonCreationCreatureCatalog { get; }
    public IReadOnlyDictionary<PowerGrade, IndividualityGradeRarityRule> IndividualityGradeRarities { get; }

    public ImmutableWorldContent(
        string contentHash,
        int revision,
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
        IReadOnlyList<RegionEmotionDefinition>? regionEmotions = null,
        IReadOnlyList<NpcDefinition>? npcs = null,
        IReadOnlyList<OpenWorldDungeonDefinition>? openWorldDungeons = null,
        IReadOnlyList<InstancedRaidDefinition>? instancedRaids = null,
        WorldGenerationConfig? worldGenConfig = null,
        IReadOnlyList<VocationDefinition>? vocations = null,
        IReadOnlyList<IndividualityDefinition>? individualities = null,
        IReadOnlyList<TreeVariantDefinition>? treeVariants = null,
        CharacterTreeRulesDefinition? treeRules = null,
        ItemSkillRulesDefinition? itemSkillRules = null,
        EnergyCombatSystemsDefinition? energyCombatSystems = null,
        DomainAndVowsCatalogDefinition? domainAndVows = null,
        OriginsAndClansCatalogDefinition? originsAndClans = null,
        GradesAndMissionsCatalogDefinition? gradesAndMissions = null,
        CursesAndBestiaryCatalogDefinition? cursesAndBestiary = null,
        WorldGenV2CatalogDefinition? worldGenV2 = null,
        AttributeScalingRulesDefinition? attributeRules = null,
        IReadOnlyList<PoraoRelicDefinition>? poraoRelics = null,
        WorldGenV3RulesDefinition? worldGenV3 = null,
        IReadOnlyList<DungeonRoomLayoutDefinition>? dungeonRoomLayouts = null,
        IReadOnlyList<ArchonCreationCreatureDefinition>? archonCreationCreatures = null,
        IReadOnlyList<IndividualityGradeRarityRule>? individualityGradeRarities = null)
    {
        ContentHash = contentHash;
        Revision = revision;
        Glossary = glossary;
        GradeBands = gradeBands.ToDictionary(b => b.Grade);
        ExhaustGroups = exhaustGroups.ToDictionary(e => e.Id, StringComparer.Ordinal);
        TileMasks = tileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        PowerSources = powerSources.ToDictionary(p => p.Id, StringComparer.Ordinal);
        Skills = skills.ToDictionary(s => s.Id, StringComparer.Ordinal);
        Monsters = monsters.ToDictionary(m => m.Id, StringComparer.Ordinal);
        InnateFragments = (innateFragments ?? []).ToDictionary(f => f.Id, StringComparer.Ordinal);
        ConstellationNodes = (constellationNodes ?? []).ToDictionary(n => n.NodeId, StringComparer.Ordinal);
        PhenomenonResonances = phenomenonResonances ?? [];
        Items = (items ?? []).ToDictionary(i => i.Id, StringComparer.Ordinal);
        HuntZones = (huntZones ?? []).ToDictionary(h => h.Id, StringComparer.Ordinal);
        TerrainMovementRules = (terrainMovementRules ?? []).ToDictionary(t => t.Terrain);
        CombatRules = combatRules ?? new CombatRulesDefinition();
        PvpRules = pvpRules ?? new PvpRulesDefinition();
        ResolutionPriorities = resolutionPriorities ?? new ResolutionPriorityTableDefinition();
        SafetyLimits = safetyLimits ?? new SafetyLimitsDefinition();
        ContextPolicies = contextPolicies ?? new ContextPoliciesCatalogDefinition();
        TerrainReactions = terrainReactions ?? [];
        RegionEmotions = (regionEmotions ?? []).ToDictionary(e => e.Emotion);
        Npcs = (npcs ?? []).ToDictionary(n => n.Id, StringComparer.Ordinal);
        OpenWorldDungeons = (openWorldDungeons ?? []).ToDictionary(d => d.Id, StringComparer.Ordinal);
        InstancedRaids = (instancedRaids ?? []).ToDictionary(r => r.Id, StringComparer.Ordinal);
        WorldGenConfig = worldGenConfig ?? new WorldGenerationConfig();
        Vocations = (vocations ?? []).ToDictionary(v => v.Id, StringComparer.Ordinal);
        Individualities = (individualities ?? []).ToDictionary(i => i.Id, StringComparer.Ordinal);
        TreeVariants = (treeVariants ?? []).ToDictionary(v => v.VariantId, StringComparer.Ordinal);
        TreeRules = treeRules ?? new CharacterTreeRulesDefinition();
        ItemSkillRules = itemSkillRules ?? new ItemSkillRulesDefinition();
        EnergyCombatSystems = energyCombatSystems ?? EnergyCombatSystemsDefinition.CreateDefault();
        DomainAndVows = domainAndVows ?? DomainAndVowsCatalogDefinition.CreateDefault();
        OriginsAndClans = originsAndClans ?? OriginsAndClansCatalogDefinition.CreateDefault();
        GradesAndMissions = gradesAndMissions ?? GradesAndMissionsCatalogDefinition.CreateDefault();
        CursesAndBestiary = cursesAndBestiary ?? CursesAndBestiaryCatalogDefinition.CreateDefault();
        WorldGenV2 = worldGenV2 ?? WorldGenV2CatalogDefinition.CreateDefault();
        WorldGenV3 = worldGenV3 ?? WorldGenV3RulesDefinition.CreateDefault();
        DungeonRoomLayouts = dungeonRoomLayouts ?? [];
        AttributeRules = attributeRules ?? new AttributeScalingRulesDefinition();
        PoraoRelicCatalog = poraoRelics ?? [];
        PoraoRelics = PoraoRelicCatalog.ToDictionary(r => r.Id, StringComparer.Ordinal);
        ArchonCreationCreatureCatalog = archonCreationCreatures ?? [];
        ArchonCreationCreatures = ArchonCreationCreatureCatalog.ToDictionary(c => c.Id, StringComparer.Ordinal);
        IndividualityGradeRarities = (individualityGradeRarities is { Count: > 0 }
            ? individualityGradeRarities
            : CreateDefaultIndividualityGradeRarities()).ToDictionary(r => r.Grade);
    }

    public static IReadOnlyList<IndividualityGradeRarityRule> CreateDefaultIndividualityGradeRarities() =>
    [
        new(PowerGrade.Grade4,       55.0, null,  "#CBD5E1"),
        new(PowerGrade.Grade3,       32.0, null,  "#4ADE80"),
        new(PowerGrade.Grade2,       18.0, null,  "#60A5FA"),
        new(PowerGrade.Grade1,        9.0, null,  "#C084FC"),
        new(PowerGrade.SemiSpecial,   4.0, null,  "#FB923C"),
        new(PowerGrade.SpecialGrade,  1.5, null,  "#F43F5E"),
        new(PowerGrade.Anomaly,       0.0001, 0.0001, "#FACC15")
    ];
}

public sealed record PackedBundlePayload(
    string Locale,
    Dictionary<string, string> Glossary,
    List<GradePowerBandDefinition> GradeBands,
    List<ExhaustGroupDefinition> ExhaustGroups,
    List<TileMaskDefinition> TileMasks,
    List<PowerSourceDefinition> PowerSources,
    List<SpatialSkillDefinition> Skills,
    List<MonsterTemplateDefinition> Monsters,
    List<InnateFragmentDefinition>? InnateFragments = null,
    List<ConstellationNodeDefinition>? ConstellationNodes = null,
    List<PhenomenonResonanceRuleDefinition>? PhenomenonResonances = null,
    List<ItemTemplateDefinition>? Items = null,
    List<HuntZoneDefinition>? HuntZones = null,
    List<TerrainMovementRuleDefinition>? TerrainMovementRules = null,
    CombatRulesDefinition? CombatRules = null,
    PvpRulesDefinition? PvpRules = null,
    ResolutionPriorityTableDefinition? ResolutionPriorities = null,
    SafetyLimitsDefinition? SafetyLimits = null,
    ContextPoliciesCatalogDefinition? ContextPolicies = null,
    List<TerrainElementalReactionRuleDefinition>? TerrainReactions = null,
    List<RegionEmotionDefinition>? RegionEmotions = null,
    List<NpcDefinition>? Npcs = null,
    List<OpenWorldDungeonDefinition>? OpenWorldDungeons = null,
    List<InstancedRaidDefinition>? InstancedRaids = null,
    WorldGenerationConfig? WorldGenConfig = null,
    List<VocationDefinition>? Vocations = null,
    List<IndividualityDefinition>? Individualities = null,
    List<TreeVariantDefinition>? TreeVariants = null,
    CharacterTreeRulesDefinition? TreeRules = null,
    ItemSkillRulesDefinition? ItemSkillRules = null,
    EnergyCombatSystemsDefinition? EnergyCombatSystems = null,
    DomainAndVowsCatalogDefinition? DomainAndVows = null,
    OriginsAndClansCatalogDefinition? OriginsAndClans = null,
    GradesAndMissionsCatalogDefinition? GradesAndMissions = null,
    CursesAndBestiaryCatalogDefinition? CursesAndBestiary = null,
    WorldGenV2CatalogDefinition? WorldGenV2 = null,
    AttributeScalingRulesDefinition? AttributeRules = null,
    List<PoraoRelicDefinition>? PoraoRelics = null,
    WorldGenV3RulesDefinition? WorldGenV3 = null,
    List<DungeonRoomLayoutDefinition>? DungeonRoomLayouts = null,
    List<ArchonCreationCreatureDefinition>? ArchonCreationCreatures = null,
    List<IndividualityGradeRarityRule>? IndividualityGradeRarities = null);

public static class ContentBundleCompiler
{
    private static readonly byte[] MagicHeader = "SLPK1"u8.ToArray();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    public static PackedBundlePayload ReadDirectoryPayload(string dataRootDir, string locale = "pt-BR")
    {
        var glossaryPath = Path.Combine(dataRootDir, "i18n", $"{locale}.json");
        var gradeBandsPath = Path.Combine(dataRootDir, "balance", "grade_bands.json");
        var exhaustPath = Path.Combine(dataRootDir, "balance", "exhaust_groups.json");
        var masksPath = Path.Combine(dataRootDir, "combat", "tile_masks.json");
        var sourcesPath = Path.Combine(dataRootDir, "power-sources", "sources.json");

        var glossaryDict = ReadJsonRequired<Dictionary<string, string>>(glossaryPath);
        var gradeBands = ReadJsonRequired<List<GradePowerBandDefinition>>(gradeBandsPath);
        var exhaustGroups = ReadJsonRequired<List<ExhaustGroupDefinition>>(exhaustPath);
        var tileMasks = ReadJsonRequired<List<TileMaskDefinition>>(masksPath);
        var powerSources = ReadJsonRequired<List<PowerSourceDefinition>>(sourcesPath);

        var skills = ReadAllJsonListsInFolder<SpatialSkillDefinition>(Path.Combine(dataRootDir, "skills"));
        var monsters = ReadAllJsonListsInFolder<MonsterTemplateDefinition>(Path.Combine(dataRootDir, "monsters"));

        var custDir = Path.Combine(dataRootDir, "customization");
        var fragments = ReadOptionalJsonList<InnateFragmentDefinition>(Path.Combine(custDir, "innate_fragments.json"));
        var constellation = ReadOptionalJsonList<ConstellationNodeDefinition>(Path.Combine(custDir, "constellation_nodes.json"));
        var resonances = ReadOptionalJsonList<PhenomenonResonanceRuleDefinition>(Path.Combine(custDir, "phenomenon_resonances.json"));
        var items = ReadAllJsonListsInFolder<ItemTemplateDefinition>(Path.Combine(dataRootDir, "items"));
        var hunts = ReadOptionalJsonList<HuntZoneDefinition>(Path.Combine(dataRootDir, "world", "hunts.json"));
        var terrainRules = ReadOptionalJsonList<TerrainMovementRuleDefinition>(Path.Combine(dataRootDir, "balance", "terrain_movement.json"));
        var combatRulesPath = Path.Combine(dataRootDir, "balance", "combat_rules.json");
        var combatRules = File.Exists(combatRulesPath)
            ? ReadJsonRequired<CombatRulesDefinition>(combatRulesPath)
            : new CombatRulesDefinition();
        var pvpRulesPath = Path.Combine(dataRootDir, "balance", "pvp_rules.json");
        var pvpRules = File.Exists(pvpRulesPath)
            ? ReadJsonRequired<PvpRulesDefinition>(pvpRulesPath)
            : new PvpRulesDefinition();
        var prioritiesPath = Path.Combine(dataRootDir, "balance", "resolution_priorities.json");
        var resolutionPriorities = File.Exists(prioritiesPath)
            ? ReadJsonRequired<ResolutionPriorityTableDefinition>(prioritiesPath)
            : new ResolutionPriorityTableDefinition();
        var safetyPath = Path.Combine(dataRootDir, "balance", "safety_limits.json");
        var safetyLimits = File.Exists(safetyPath)
            ? ReadJsonRequired<SafetyLimitsDefinition>(safetyPath)
            : new SafetyLimitsDefinition();
        var contextPath = Path.Combine(dataRootDir, "combat", "context_policies.json");
        var contextPolicies = File.Exists(contextPath)
            ? ReadJsonRequired<ContextPoliciesCatalogDefinition>(contextPath)
            : new ContextPoliciesCatalogDefinition();
        var terrainReactions = ReadOptionalJsonList<TerrainElementalReactionRuleDefinition>(
            Path.Combine(dataRootDir, "combat", "terrain_reactions.json"));
        var regionEmotions = ReadOptionalJsonList<RegionEmotionDefinition>(
            Path.Combine(dataRootDir, "world", "emotions.json"));
        var npcs = ReadOptionalJsonList<NpcDefinition>(
            Path.Combine(dataRootDir, "world", "npcs.json"));
        var dungeons = ReadOptionalJsonList<OpenWorldDungeonDefinition>(
            Path.Combine(dataRootDir, "world", "dungeons.json"));
        var raids = ReadOptionalJsonList<InstancedRaidDefinition>(
            Path.Combine(dataRootDir, "world", "raids.json"));
        var worldGenPath = Path.Combine(dataRootDir, "world", "world_gen.json");
        var worldGenConfig = File.Exists(worldGenPath)
            ? ReadJsonRequired<WorldGenerationConfig>(worldGenPath)
            : new WorldGenerationConfig();
        var vocations = ReadOptionalJsonList<VocationDefinition>(
            Path.Combine(dataRootDir, "vocations", "vocations.json"));
        var individualities = ReadOptionalJsonList<IndividualityDefinition>(
            Path.Combine(custDir, "individualities", "catalog.json"));
        var treeVariants = ReadAllJsonListsInFolder<TreeVariantDefinition>(
            Path.Combine(custDir, "individualities", "variants"));
        var treeRulesPath = Path.Combine(dataRootDir, "balance", "tree_rules.json");
        var treeRules = File.Exists(treeRulesPath)
            ? ReadJsonRequired<CharacterTreeRulesDefinition>(treeRulesPath)
            : new CharacterTreeRulesDefinition();
        var attributeRulesPath = Path.Combine(dataRootDir, "balance", "attribute_rules.json");
        var attributeRules = File.Exists(attributeRulesPath)
            ? ReadJsonRequired<AttributeScalingRulesDefinition>(attributeRulesPath)
            : new AttributeScalingRulesDefinition();
        var poraoRelics = ReadOptionalJsonList<PoraoRelicDefinition>(Path.Combine(dataRootDir, "balance", "porao_relics.json"));
        var itemSkillRulesPath = Path.Combine(dataRootDir, "balance", "item_skill_rules.json");
        var itemSkillRules = File.Exists(itemSkillRulesPath)
            ? ReadJsonRequired<ItemSkillRulesDefinition>(itemSkillRulesPath)
            : new ItemSkillRulesDefinition();
        var energyCombatPath = Path.Combine(dataRootDir, "balance", "energy_combat_systems.json");
        var energyCombatSystems = File.Exists(energyCombatPath)
            ? ReadJsonRequired<EnergyCombatSystemsDefinition>(energyCombatPath)
            : EnergyCombatSystemsDefinition.CreateDefault();
        var domainAndVowsPath = Path.Combine(dataRootDir, "balance", "domain_and_vows.json");
        var domainAndVows = File.Exists(domainAndVowsPath)
            ? ReadJsonRequired<DomainAndVowsCatalogDefinition>(domainAndVowsPath)
            : DomainAndVowsCatalogDefinition.CreateDefault();
        var originsAndClansPath = Path.Combine(dataRootDir, "world", "origins_and_clans.json");
        var originsAndClans = File.Exists(originsAndClansPath)
            ? ReadJsonRequired<OriginsAndClansCatalogDefinition>(originsAndClansPath)
            : OriginsAndClansCatalogDefinition.CreateDefault();
        var gradesAndMissionsPath = Path.Combine(dataRootDir, "world", "grades_and_missions.json");
        var gradesAndMissions = File.Exists(gradesAndMissionsPath)
            ? ReadJsonRequired<GradesAndMissionsCatalogDefinition>(gradesAndMissionsPath)
            : GradesAndMissionsCatalogDefinition.CreateDefault();
        var cursesAndBestiaryPath = Path.Combine(dataRootDir, "world", "curses_and_bestiary.json");
        var cursesAndBestiary = File.Exists(cursesAndBestiaryPath)
            ? ReadJsonRequired<CursesAndBestiaryCatalogDefinition>(cursesAndBestiaryPath)
            : CursesAndBestiaryCatalogDefinition.CreateDefault();

        var wg2RulesPath = Path.Combine(dataRootDir, "world", "worldgen_v2_rules.json");
        var wg2Rules = File.Exists(wg2RulesPath)
            ? ReadJsonRequired<WorldGenV2RulesDefinition>(wg2RulesPath)
            : WorldGenV2RulesDefinition.CreateDefault();
        var wg2BiomesPath = Path.Combine(dataRootDir, "world", "biomes.json");
        var wg2Biomes = File.Exists(wg2BiomesPath)
            ? ReadJsonRequired<List<BiomeSpecDefinition>>(wg2BiomesPath)
            : WorldGenV2CatalogDefinition.CreateDefaultBiomes().ToList();
        var wg2Prefabs = ReadAllJsonListsInFolder<WorldPrefabPieceDefinition>(Path.Combine(dataRootDir, "world", "prefabs"));
        if (wg2Prefabs.Count == 0)
            wg2Prefabs = WorldGenV2CatalogDefinition.CreateDefaultPrefabs().ToList();
        var worldGenV2 = new WorldGenV2CatalogDefinition(wg2Rules, wg2Biomes, wg2Prefabs);
        var wg3RulesPath = Path.Combine(dataRootDir, "world", "worldgen_v3_rules.json");
        var wg3Rules = File.Exists(wg3RulesPath)
            ? ReadJsonRequired<WorldGenV3RulesDefinition>(wg3RulesPath)
            : WorldGenV3RulesDefinition.CreateDefault();
        var dungeonRoomLayouts = ReadOptionalJsonList<DungeonRoomLayoutDefinition>(
            Path.Combine(dataRootDir, "world", "dungeon_room_layouts.json"));
        var archonCreationCreatures = ReadOptionalJsonList<ArchonCreationCreatureDefinition>(
            Path.Combine(dataRootDir, "balance", "archon_creation_creatures.json"));
        var individualityGradeRarities = ReadOptionalJsonList<IndividualityGradeRarityRule>(
            Path.Combine(dataRootDir, "balance", "individuality_grade_weights.json"));

        return new PackedBundlePayload(
            locale,
            glossaryDict,
            gradeBands,
            exhaustGroups,
            tileMasks,
            powerSources,
            skills,
            monsters,
            fragments,
            constellation,
            resonances,
            items,
            hunts,
            terrainRules,
            combatRules,
            pvpRules,
            resolutionPriorities,
            safetyLimits,
            contextPolicies,
            terrainReactions,
            regionEmotions,
            npcs,
            dungeons,
            raids,
            worldGenConfig,
            vocations,
            individualities,
            treeVariants,
            treeRules,
            itemSkillRules,
            energyCombatSystems,
            domainAndVows,
            originsAndClans,
            gradesAndMissions,
            cursesAndBestiary,
            worldGenV2,
            attributeRules,
            poraoRelics,
            wg3Rules,
            dungeonRoomLayouts,
            archonCreationCreatures,
            individualityGradeRarities);
    }

    public static (byte[] PakBytes, string Sha256Hex) CompileBundleBytes(PackedBundlePayload payload)
    {
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);
        var errors = ContentSchemaValidator.ValidateAll(
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            payload.Skills,
            payload.Monsters,
            payload.InnateFragments,
            payload.ConstellationNodes,
            payload.PhenomenonResonances,
            payload.Items,
            payload.HuntZones,
            payload.TerrainMovementRules,
            payload.CombatRules,
            payload.PvpRules,
            payload.ResolutionPriorities,
            payload.SafetyLimits,
            payload.ContextPolicies,
            payload.TerrainReactions,
            payload.Vocations,
            payload.Individualities,
            payload.TreeVariants,
            payload.TreeRules,
            payload.ItemSkillRules,
            payload.InstancedRaids,
            payload.EnergyCombatSystems,
            payload.DomainAndVows,
            payload.OriginsAndClans,
            payload.GradesAndMissions,
            payload.CursesAndBestiary);

        if (errors.Count > 0)
        {
            var msg = string.Join("; ", errors.Take(8).Select(e => $"[{e.Category}:{e.ItemId}] {e.Message}"));
            throw new InvalidDataException($"Falha na validação de schema do Content Bundle ({errors.Count} erro(s)): {msg}");
        }

        var canonicalJsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var hashBytes = SHA256.HashData(canonicalJsonBytes);
        var sha256Hex = Convert.ToHexStringLower(hashBytes);

        using var ms = new MemoryStream();
        ms.Write(MagicHeader);
        ms.Write(hashBytes);

        using (var brotli = new BrotliStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            brotli.Write(canonicalJsonBytes);
        }

        return (ms.ToArray(), sha256Hex);
    }

    public static ImmutableWorldContent LoadFromBundleBytes(ReadOnlySpan<byte> pakBytes, int revision = 1)
    {
        if (pakBytes.Length < MagicHeader.Length + 32)
            throw new InvalidDataException("Arquivo .pak corrompido ou truncado.");

        if (!pakBytes[..MagicHeader.Length].SequenceEqual(MagicHeader))
            throw new InvalidDataException("Assinatura mágica inválida no Content Bundle (.pak).");

        var expectedHash = pakBytes.Slice(MagicHeader.Length, 32).ToArray();
        var compressedSlice = pakBytes[(MagicHeader.Length + 32)..].ToArray();

        using var input = new MemoryStream(compressedSlice);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var decompressed = new MemoryStream();
        brotli.CopyTo(decompressed);

        var jsonBytes = decompressed.ToArray();
        var actualHash = SHA256.HashData(jsonBytes);
        if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
            throw new InvalidDataException("Falha na verificação de integridade SHA-256 do Content Bundle (.pak).");

        var payload = JsonSerializer.Deserialize<PackedBundlePayload>(jsonBytes, JsonOptions)
            ?? throw new InvalidDataException("Payload JSON nulo dentro do Content Bundle.");

        return BuildImmutableSnapshot(payload, Convert.ToHexStringLower(actualHash), revision);
    }

    public static ImmutableWorldContent LoadFromDirectory(string dataRootDir, string locale = "pt-BR", int revision = 1)
    {
        var payload = ReadDirectoryPayload(dataRootDir, locale);
        var (pakBytes, _) = CompileBundleBytes(payload);
        return LoadFromBundleBytes(pakBytes, revision);
    }

    public static ImmutableWorldContent BuildImmutableSnapshot(PackedBundlePayload payload, string hashHex, int revision)
    {
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);
        var errors = ContentSchemaValidator.ValidateAll(
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            payload.Skills,
            payload.Monsters,
            payload.InnateFragments,
            payload.ConstellationNodes,
            payload.PhenomenonResonances,
            payload.Items,
            payload.HuntZones,
            payload.TerrainMovementRules,
            payload.CombatRules,
            payload.PvpRules,
            payload.ResolutionPriorities,
            payload.SafetyLimits,
            payload.ContextPolicies,
            payload.TerrainReactions,
            payload.Vocations,
            payload.Individualities,
            payload.TreeVariants,
            payload.TreeRules,
            payload.ItemSkillRules,
            payload.InstancedRaids,
            payload.EnergyCombatSystems,
            payload.DomainAndVows,
            payload.OriginsAndClans,
            payload.GradesAndMissions,
            payload.CursesAndBestiary);

        if (errors.Count > 0)
        {
            var msg = string.Join("; ", errors.Take(8).Select(e => $"[{e.Category}:{e.ItemId}] {e.Message}"));
            throw new InvalidDataException($"Conteúdo inválido ao montar ImmutableWorldContent: {msg}");
        }

        return new ImmutableWorldContent(
            hashHex,
            revision,
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            payload.Skills,
            payload.Monsters,
            payload.InnateFragments,
            payload.ConstellationNodes,
            payload.PhenomenonResonances,
            payload.Items,
            payload.HuntZones,
            payload.TerrainMovementRules,
            payload.CombatRules,
            payload.PvpRules,
            payload.ResolutionPriorities,
            payload.SafetyLimits,
            payload.ContextPolicies,
            payload.TerrainReactions,
            payload.RegionEmotions,
            payload.Npcs,
            payload.OpenWorldDungeons,
            payload.InstancedRaids,
            payload.WorldGenConfig,
            payload.Vocations,
            payload.Individualities,
            payload.TreeVariants,
            payload.TreeRules,
            payload.ItemSkillRules,
            payload.EnergyCombatSystems,
            payload.DomainAndVows,
            payload.OriginsAndClans,
            payload.GradesAndMissions,
            payload.CursesAndBestiary,
            payload.WorldGenV2,
            payload.AttributeRules,
            payload.PoraoRelics,
            payload.WorldGenV3,
            payload.DungeonRoomLayouts,
            payload.ArchonCreationCreatures,
            payload.IndividualityGradeRarities);
    }

    private static T ReadJsonRequired<T>(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Arquivo obrigatório de dados não encontrado: {path}", path);

        var json = File.ReadAllText(path, Encoding.UTF8);
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new InvalidDataException($"Desserialização retornou nulo para: {path}");
    }

    private static List<T> ReadOptionalJsonList<T>(string path) =>
        File.Exists(path) ? ReadJsonRequired<List<T>>(path) : [];

    private static List<T> ReadAllJsonListsInFolder<T>(string folderPath)
    {
        if (!Directory.Exists(folderPath))
            return [];

        var combined = new List<T>();
        foreach (var file in Directory.EnumerateFiles(folderPath, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            var list = ReadJsonRequired<List<T>>(file);
            combined.AddRange(list);
        }
        return combined;
    }
}

public sealed class HotReloadContentStore
{
    private ImmutableWorldContent _current;
    private ImmutableWorldContent? _stagedNext;
    private int _revisionCounter;

    public HotReloadContentStore(ImmutableWorldContent initial)
    {
        _current = initial ?? throw new ArgumentNullException(nameof(initial));
        _revisionCounter = initial.Revision;
    }

    public ImmutableWorldContent Current => Volatile.Read(ref _current);
    public bool HasStagedUpdate => Volatile.Read(ref _stagedNext) is not null;

    public ImmutableWorldContent StageBundleBytes(ReadOnlySpan<byte> pakBytes)
    {
        var nextRev = Interlocked.Increment(ref _revisionCounter);
        var loaded = ContentBundleCompiler.LoadFromBundleBytes(pakBytes, nextRev);
        Interlocked.Exchange(ref _stagedNext, loaded);
        return loaded;
    }

    public bool TryCommitStagedAtTickBoundary(out ImmutableWorldContent? activated)
    {
        var candidate = Interlocked.Exchange(ref _stagedNext, null);
        if (candidate is null)
        {
            activated = null;
            return false;
        }

        if (string.Equals(candidate.ContentHash, _current.ContentHash, StringComparison.Ordinal))
        {
            activated = null;
            return false;
        }

        Interlocked.Exchange(ref _current, candidate);
        activated = candidate;
        return true;
    }
}
