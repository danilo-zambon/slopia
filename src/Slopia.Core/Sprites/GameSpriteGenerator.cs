using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Sprites;

/// <summary>
/// Gerador unificado de sprites para Itens, NPCs, Inimigos, Elementos do Mundo e Habilidades.
/// TODA sprite nova gerada passa automaticamente pelo pipeline de análise de coerência de sprites
/// (SpriteCoherencePipeline) e, caso haja qualquer incoerência, é regenerada e reanalisada!
/// </summary>
public static class GameSpriteGenerator
{
    public static int ComputeSeed(SpriteDomain domain, string key, int attempt = 1)
    {
        var payload = $"{(int)domain}|{key}|v{attempt}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return BitConverter.ToInt32(bytes, 0) & 0x7FFFFFFF;
    }

    // =========================================================================
    // 1. ITENS (ARMAS, ARMADURAS, ANÉIS, AMULETOS, POÇÕES E RELÍQUIAS IA)
    // =========================================================================
    public static SpriteAuditSubject BuildItemSubject(ItemInstance item)
    {
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["slot"] = item.Slot.ToString(),
            ["slotLabel"] = EquipmentLoadout.GetSlotLabelPtBr(item.Slot),
            ["handRule"] = item.HandRule.ToString(),
            ["rarity"] = item.Rarity.ToString(),
            ["requiredLevel"] = item.RequiredLevel.ToString(CultureInfo.InvariantCulture),
            ["isConsumable"] = item.IsConsumable ? "true" : "false",
            ["restoreHp"] = item.RestoreHp.ToString(CultureInfo.InvariantCulture),
            ["restoreMp"] = item.RestoreMp.ToString(CultureInfo.InvariantCulture),
            ["protectsOnPvpDeath"] = item.ProtectsEquipmentOnPvpDeath ? "true" : "false",
            ["isIdentified"] = item.IsIdentified ? "true" : "false",
            ["bonusAtk"] = item.BonusAtk.ToString(CultureInfo.InvariantCulture),
            ["bonusDef"] = item.BonusDef.ToString(CultureInfo.InvariantCulture),
            ["bonusMatk"] = item.BonusMatk.ToString(CultureInfo.InvariantCulture),
            ["bonusMdef"] = item.BonusMdef.ToString(CultureInfo.InvariantCulture)
        };

        if (item.GrantedSkill is not null)
        {
            meta["grantedSkillName"] = item.GrantedSkill.Name;
            meta["grantedSkillElement"] = item.GrantedSkill.Element.ToString();
            meta["grantedSkillDescription"] = item.GrantedSkill.Description;
        }

        return new SpriteAuditSubject(
            SubjectKey: $"item:{item.Id}",
            Domain: SpriteDomain.Item,
            Name: item.Name,
            Description: item.Description,
            Metadata: meta);
    }

    public static GameSpriteBlueprint GenerateAndVerifyItemSprite(ItemInstance item)
    {
        var subject = BuildItemSubject(item);
        var initial = BuildItemBlueprint(item, attempt: 1, feedback: null);
        var result = SpriteCoherencePipeline.EnsureCoherentSprite(
            subject,
            initial,
            (attempt, verdict) => BuildItemBlueprint(item, attempt, verdict));
        return result.FinalBlueprint;
    }

    public static GameSpriteBlueprint BuildItemBlueprint(ItemInstance item, int attempt = 1, SpriteCoherenceVerdict? feedback = null)
    {
        var seed = ComputeSeed(SpriteDomain.Item, $"{item.Id}|{item.Name}|{item.Slot}|{item.Rarity}", attempt);
        var archetype = ResolveExpectedItemArchetype(item);

        if (!string.IsNullOrWhiteSpace(feedback?.SuggestedArchetype) &&
            Enum.TryParse<ItemSpriteArchetype>(feedback.SuggestedArchetype, ignoreCase: true, out var suggested))
        {
            archetype = suggested;
        }

        var (pri, sec, acc, outl, styleTag) = ResolveItemPalette(item, archetype, seed);
        if (IsValidHex(feedback?.SuggestedPrimaryColorHex)) pri = feedback!.SuggestedPrimaryColorHex!;
        if (IsValidHex(feedback?.SuggestedSecondaryColorHex)) sec = feedback!.SuggestedSecondaryColorHex!;
        if (IsValidHex(feedback?.SuggestedAccentColorHex)) acc = feedback!.SuggestedAccentColorHex!;
        if (!string.IsNullOrWhiteSpace(feedback?.SuggestedStyleTag)) styleTag = feedback!.SuggestedStyleTag!;

        var hasAura = item.Rarity >= ItemRarity.Epico || item.ProtectsEquipmentOnPvpDeath || !item.IsIdentified;
        var scale = item.Rarity switch
        {
            ItemRarity.Mitico => 1.18,
            ItemRarity.Lendario => 1.12,
            ItemRarity.Epico => 1.06,
            _ => 1.0
        };

        return new GameSpriteBlueprint(
            VisualSeed: seed,
            Domain: SpriteDomain.Item,
            Archetype: archetype.ToString(),
            PrimaryColorHex: pri,
            SecondaryColorHex: sec,
            AccentColorHex: acc,
            OutlineColorHex: outl,
            StyleTag: styleTag,
            Scale: scale,
            FrameCount: 4,
            HasAura: hasAura,
            GenerationAttempt: attempt);
    }

    public static ItemSpriteArchetype ResolveExpectedItemArchetype(ItemInstance item)
    {
        var norm = SkillVisualBlueprintGenerator.NormalizeText($"{item.Name} {item.Description}");

        if (item.ProtectsEquipmentOnPvpDeath)
            return ItemSpriteArchetype.ProtectionAmulet;

        if (item.IsConsumable)
        {
            if (item.RestoreHp > 0 && item.RestoreMp > 0) return ItemSpriteArchetype.Elixir;
            if (item.RestoreMp > item.RestoreHp || norm.Contains("mana") || norm.Contains("eter")) return ItemSpriteArchetype.PotionMp;
            return ItemSpriteArchetype.PotionHp;
        }

        return item.Slot switch
        {
            EquipmentSlot.Helmet => ItemSpriteArchetype.Helmet,
            EquipmentSlot.Armor => ItemSpriteArchetype.Armor,
            EquipmentSlot.Pants => ItemSpriteArchetype.Pants,
            EquipmentSlot.Boots => ItemSpriteArchetype.Boots,
            EquipmentSlot.Ring1 or EquipmentSlot.Ring2 => ItemSpriteArchetype.Ring,
            EquipmentSlot.Amulet => ItemSpriteArchetype.Amulet,
            EquipmentSlot.OffHand => ResolveOffHandArchetype(item, norm),
            EquipmentSlot.MainHand => ResolveMainHandArchetype(item, norm),
            _ => ItemSpriteArchetype.Sword
        };
    }

    private static ItemSpriteArchetype ResolveOffHandArchetype(ItemInstance item, string norm)
    {
        if (item.HandRule == HandRule.OffHandOnly || norm.Contains("escudo") || norm.Contains("broquel") || norm.Contains("egide"))
            return ItemSpriteArchetype.Shield;
        if (norm.Contains("adaga") || norm.Contains("punhal") || norm.Contains("kunai"))
            return ItemSpriteArchetype.Dagger;
        if (norm.Contains("grimorio") || norm.Contains("tomo") || norm.Contains("livro"))
            return ItemSpriteArchetype.Grimoire;
        if (norm.Contains("orbe") || norm.Contains("sino") || norm.Contains("totem") || norm.Contains("ampulheta") || norm.Contains("foco"))
            return ItemSpriteArchetype.OffhandFocus;
        if (norm.Contains("espada") || norm.Contains("sabre") || norm.Contains("lamina"))
            return ItemSpriteArchetype.Sword;
        return item.BonusDef >= item.BonusAtk ? ItemSpriteArchetype.Shield : ItemSpriteArchetype.OffhandFocus;
    }

    private static ItemSpriteArchetype ResolveMainHandArchetype(ItemInstance item, string norm)
    {
        if (norm.Contains("katana")) return ItemSpriteArchetype.Katana;
        if (norm.Contains("foice")) return ItemSpriteArchetype.Scythe;
        if (norm.Contains("grimorio") || norm.Contains("tomo") || norm.Contains("livro")) return ItemSpriteArchetype.Grimoire;
        if (norm.Contains("manopla") || norm.Contains("luva") || norm.Contains("garra")) return ItemSpriteArchetype.Gauntlets;
        if (norm.Contains("alaude") || norm.Contains("harpa") || norm.Contains("lira") || norm.Contains("flauta") || norm.Contains("sino")) return ItemSpriteArchetype.Instrument;
        if (norm.Contains("arco") || norm.Contains("besta")) return ItemSpriteArchetype.Bow;
        if (norm.Contains("cajado") || norm.Contains("bastao") || norm.Contains("varinha") || norm.Contains("totem") || norm.Contains("orbe") || norm.Contains("ampulheta")) return ItemSpriteArchetype.Staff;
        if (norm.Contains("adaga") || norm.Contains("punhal") || norm.Contains("kunai")) return ItemSpriteArchetype.Dagger;
        if (norm.Contains("machado")) return ItemSpriteArchetype.Axe;
        if (norm.Contains("lanca") || norm.Contains("alabarda") || norm.Contains("tridente")) return ItemSpriteArchetype.Spear;
        if (norm.Contains("maca") || norm.Contains("martelo") || norm.Contains("clava")) return ItemSpriteArchetype.Mace;
        if (item.HandRule == HandRule.TwoHanded || norm.Contains("montante") || norm.Contains("espadao"))
            return ItemSpriteArchetype.Greatsword;
        if (item.BonusMatk > item.BonusAtk + 2)
            return ItemSpriteArchetype.Staff;
        return ItemSpriteArchetype.Sword;
    }

    private static (string Pri, string Sec, string Acc, string Outl, string StyleTag) ResolveItemPalette(
        ItemInstance item,
        ItemSpriteArchetype archetype,
        int seed)
    {
        if (archetype == ItemSpriteArchetype.PotionHp)
            return ("#E63946", "#FF758F", "#FFD6E0", "#3D0C11", "pocao_vida");
        if (archetype == ItemSpriteArchetype.PotionMp)
            return ("#2B7FFF", "#72B8FF", "#D8EEFF", "#0E2244", "pocao_mana");
        if (archetype == ItemSpriteArchetype.Elixir)
            return ("#A855F7", "#F472B6", "#FEF08A", "#2E1065", "elixir");
        if (archetype == ItemSpriteArchetype.ProtectionAmulet)
            return ("#F5C542", "#FFF1A8", "#7CE8FF", "#422A08", "protecao_sagrada");

        var elem = InferItemElement(item);
        if (elem is not null)
        {
            return elem.Value switch
            {
                ElementType.Fire => ("#E85D24", "#FF9F43", "#FFF0B3", "#3B1408", "fogo"),
                ElementType.Ice => ("#38BDF8", "#93E5FF", "#EFFBFF", "#0E2D45", "gelo"),
                ElementType.Lightning => ("#FACC15", "#FEF08A", "#FFFFFF", "#3B2F06", "relampago"),
                ElementType.Poison => ("#4ADE80", "#86EFAC", "#DCFCE7", "#11331C", "veneno"),
                ElementType.Shadow => ("#8B5CF6", "#C084FC", "#F3E8FF", "#1E1033", "sombra"),
                ElementType.Holy => ("#F5C542", "#FDE68A", "#FFFFFF", "#3D2B08", "sagrado"),
                ElementType.Arcane => ("#6366F1", "#A5B4FC", "#E0E7FF", "#1A1B4B", "arcano"),
                _ => PaletteByRarity(item.Rarity, seed)
            };
        }

        return PaletteByRarity(item.Rarity, seed);
    }

    public static ElementType? InferItemElement(ItemInstance item)
    {
        if (item.GrantedSkill is not null && item.GrantedSkill.Element != ElementType.Physical)
            return item.GrantedSkill.Element;

        var text = SkillVisualBlueprintGenerator.NormalizeText($"{item.Name} {item.Description}");
        if (ContainsAny(text, "fogo", "chama", "flamej", "brasa", "magma", "lava", "solar", "inferno", "fenix", "cinza")) return ElementType.Fire;
        if (ContainsAny(text, "gelo", "geada", "glacial", "neve", "congel", "inverno")) return ElementType.Ice;
        if (ContainsAny(text, "raio", "relampago", "trovao", "tempest", "eletric")) return ElementType.Lightning;
        if (ContainsAny(text, "veneno", "toxico", "acido", "peconh", "esporo")) return ElementType.Poison;
        if (ContainsAny(text, "sombra", "sombri", "eclipse", "abism", "vazio", "necro", "vampir", "carmesim", "maldic")) return ElementType.Shadow;
        if (ContainsAny(text, "sagrado", "divin", "celest", "luz", "templari", "devot", "bencao", "aurora")) return ElementType.Holy;
        if (ContainsAny(text, "arcano", "runic", "astral", "etere", "crono", "espelho", "cristal", "mistico")) return ElementType.Arcane;
        return null;
    }

    private static (string Pri, string Sec, string Acc, string Outl, string StyleTag) PaletteByRarity(ItemRarity rarity, int seed) => rarity switch
    {
        ItemRarity.Mitico => ("#F43F5E", "#FDA4AF", "#FEF08A", "#3B0A1A", "mitico"),
        ItemRarity.Lendario => ("#F59E0B", "#FDE68A", "#FFFFFF", "#3F2206", "lendario"),
        ItemRarity.Epico => ("#A855F7", "#D8B4FE", "#FAF5FF", "#2B1045", "epico"),
        ItemRarity.Raro => ("#3B82F6", "#93C5FD", "#EFF6FF", "#10254A", "raro"),
        ItemRarity.Incomum => ("#22C55E", "#86EFAC", "#ECFDF5", "#0E331D", "incomum"),
        _ => (seed % 2 == 0 ? "#94A3B8" : "#A89984", "#CBD5E1", "#F8FAFC", "#1E293B", "forjado")
    };

    // =========================================================================
    // 2. NPCs (MERCADOR, FERREIRO, CAPITÃ DA GUARDA, GUIA, VIAJANTE)
    // =========================================================================
    public static SpriteAuditSubject BuildNpcSubject(
        string id,
        string name,
        NpcRole role,
        string roleLabel,
        string personality,
        bool isHostile)
    {
        return new SpriteAuditSubject(
            SubjectKey: $"npc:{id}",
            Domain: SpriteDomain.Npc,
            Name: name,
            Description: $"{roleLabel}. {personality}",
            Metadata: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["role"] = role.ToString(),
                ["roleLabel"] = roleLabel,
                ["isHostile"] = isHostile ? "true" : "false"
            });
    }

    public static GameSpriteBlueprint GenerateAndVerifyNpcSprite(
        string id,
        string name,
        NpcRole role,
        string roleLabel,
        string personality,
        bool isHostile = false)
    {
        var subject = BuildNpcSubject(id, name, role, roleLabel, personality, isHostile);
        var initial = BuildNpcBlueprint(id, name, role, roleLabel, isHostile, attempt: 1, feedback: null);
        var result = SpriteCoherencePipeline.EnsureCoherentSprite(
            subject,
            initial,
            (attempt, verdict) => BuildNpcBlueprint(id, name, role, roleLabel, isHostile, attempt, verdict));
        return result.FinalBlueprint;
    }

    public static GameSpriteBlueprint BuildNpcBlueprint(
        string id,
        string name,
        NpcRole role,
        string roleLabel,
        bool isHostile,
        int attempt = 1,
        SpriteCoherenceVerdict? feedback = null)
    {
        var seed = ComputeSeed(SpriteDomain.Npc, $"{id}|{name}|{role}", attempt);
        var archetype = ResolveExpectedNpcArchetype(role, name, roleLabel);

        if (!string.IsNullOrWhiteSpace(feedback?.SuggestedArchetype) &&
            Enum.TryParse<NpcSpriteArchetype>(feedback.SuggestedArchetype, ignoreCase: true, out var suggested))
        {
            archetype = suggested;
        }

        var (pri, sec, acc, outl, styleTag) = archetype switch
        {
            NpcSpriteArchetype.Merchant => ("#2E8B57", "#F5C542", "#FFF2B2", "#132E1E", "mercador"),
            NpcSpriteArchetype.Blacksmith => ("#B45309", "#FB923C", "#FDE68A", "#2C1606", "ferreiro"),
            NpcSpriteArchetype.GuardCaptain => ("#3B6EA5", "#CBD5E1", "#F5C542", "#101E33", "guarda"),
            NpcSpriteArchetype.QuestGuide => ("#6D28D9", "#C4B5FD", "#7CE8FF", "#1E103B", "guia_arcano"),
            _ => ("#8B6B4A", "#D4B48C", "#F1E3D3", "#261B12", "viajante")
        };

        if (isHostile)
        {
            acc = "#EF4444";
            styleTag = $"{styleTag}_hostil";
        }

        if (IsValidHex(feedback?.SuggestedPrimaryColorHex)) pri = feedback!.SuggestedPrimaryColorHex!;
        if (IsValidHex(feedback?.SuggestedSecondaryColorHex)) sec = feedback!.SuggestedSecondaryColorHex!;
        if (IsValidHex(feedback?.SuggestedAccentColorHex)) acc = feedback!.SuggestedAccentColorHex!;

        return new GameSpriteBlueprint(
            VisualSeed: seed,
            Domain: SpriteDomain.Npc,
            Archetype: archetype.ToString(),
            PrimaryColorHex: pri,
            SecondaryColorHex: sec,
            AccentColorHex: acc,
            OutlineColorHex: outl,
            StyleTag: styleTag,
            Scale: 1.0,
            FrameCount: 4,
            HasAura: archetype == NpcSpriteArchetype.QuestGuide || isHostile,
            GenerationAttempt: attempt);
    }

    public static NpcSpriteArchetype ResolveExpectedNpcArchetype(NpcRole role, string name, string roleLabel) => role switch
    {
        NpcRole.Merchant => NpcSpriteArchetype.Merchant,
        NpcRole.Blacksmith => NpcSpriteArchetype.Blacksmith,
        NpcRole.GuardCaptain => NpcSpriteArchetype.GuardCaptain,
        NpcRole.QuestGuide => NpcSpriteArchetype.QuestGuide,
        NpcRole.DistressedTraveler => NpcSpriteArchetype.DistressedTraveler,
        _ => NpcSpriteArchetype.Merchant
    };

    // =========================================================================
    // 3. INIMIGOS (102 ESPÉCIES DO BESTIÁRIO, CHEFES DE MASMORRA, ALDEIA & RAIDE)
    // =========================================================================
    public static SpriteAuditSubject BuildEnemySubject(
        string name,
        char glyph,
        BiomeType biome,
        int level,
        int tileFootprint,
        bool isDungeonBoss,
        bool isRaidBoss,
        bool isAggressive,
        ElementType? primaryElement = null,
        string? skillSummary = null)
    {
        var key = $"enemy:{SkillVisualBlueprintGenerator.NormalizeText(name)}:{biome}:fp{tileFootprint}:{(isRaidBoss ? "raid" : isDungeonBoss ? "boss" : "mob")}";
        return new SpriteAuditSubject(
            SubjectKey: key,
            Domain: SpriteDomain.Enemy,
            Name: name,
            Description: string.IsNullOrWhiteSpace(skillSummary)
                ? $"Criatura de {biome} (Nv.{level}, porte {tileFootprint}x{tileFootprint})."
                : $"Criatura de {biome} (Nv.{level}, porte {tileFootprint}x{tileFootprint}). Habilidades: {skillSummary}",
            Metadata: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["glyph"] = glyph.ToString(),
                ["biome"] = biome.ToString(),
                ["level"] = level.ToString(CultureInfo.InvariantCulture),
                ["tileFootprint"] = tileFootprint.ToString(CultureInfo.InvariantCulture),
                ["isDungeonBoss"] = isDungeonBoss ? "true" : "false",
                ["isRaidBoss"] = isRaidBoss ? "true" : "false",
                ["isAggressive"] = isAggressive ? "true" : "false",
                ["element"] = (primaryElement ?? ElementType.Physical).ToString()
            });
    }

    public static GameSpriteBlueprint GenerateAndVerifyEnemySprite(
        string name,
        char glyph,
        BiomeType biome,
        int level,
        int tileFootprint,
        bool isDungeonBoss,
        bool isRaidBoss,
        bool isAggressive = true,
        ElementType? primaryElement = null,
        string? skillSummary = null)
    {
        var subject = BuildEnemySubject(name, glyph, biome, level, tileFootprint, isDungeonBoss, isRaidBoss, isAggressive, primaryElement, skillSummary);
        var initial = BuildEnemyBlueprint(name, glyph, biome, level, tileFootprint, isDungeonBoss, isRaidBoss, primaryElement, attempt: 1, feedback: null);
        var result = SpriteCoherencePipeline.EnsureCoherentSprite(
            subject,
            initial,
            (attempt, verdict) => BuildEnemyBlueprint(name, glyph, biome, level, tileFootprint, isDungeonBoss, isRaidBoss, primaryElement, attempt, verdict));
        return result.FinalBlueprint;
    }

    public static GameSpriteBlueprint BuildEnemyBlueprint(
        string name,
        char glyph,
        BiomeType biome,
        int level,
        int tileFootprint,
        bool isDungeonBoss,
        bool isRaidBoss,
        ElementType? primaryElement = null,
        int attempt = 1,
        SpriteCoherenceVerdict? feedback = null)
    {
        var seed = ComputeSeed(SpriteDomain.Enemy, $"{name}|{glyph}|{biome}|{tileFootprint}|{isRaidBoss}", attempt);
        var archetype = ResolveExpectedEnemyArchetype(name, glyph, biome, isDungeonBoss, isRaidBoss);

        if (!string.IsNullOrWhiteSpace(feedback?.SuggestedArchetype) &&
            Enum.TryParse<EnemySpriteArchetype>(feedback.SuggestedArchetype, ignoreCase: true, out var suggested))
        {
            archetype = suggested;
        }

        var (pri, sec, acc, outl, styleTag) = ResolveEnemyPalette(name, archetype, biome, primaryElement, isRaidBoss);
        if (IsValidHex(feedback?.SuggestedPrimaryColorHex)) pri = feedback!.SuggestedPrimaryColorHex!;
        if (IsValidHex(feedback?.SuggestedSecondaryColorHex)) sec = feedback!.SuggestedSecondaryColorHex!;
        if (IsValidHex(feedback?.SuggestedAccentColorHex)) acc = feedback!.SuggestedAccentColorHex!;
        if (!string.IsNullOrWhiteSpace(feedback?.SuggestedStyleTag)) styleTag = feedback!.SuggestedStyleTag!;

        var scale = tileFootprint >= 3 || isRaidBoss ? 1.55 : (tileFootprint == 2 || isDungeonBoss ? 1.25 : 1.0);
        var hasAura = isRaidBoss || isDungeonBoss || tileFootprint >= 3 || archetype is EnemySpriteArchetype.Cosmic or EnemySpriteArchetype.Phoenix or EnemySpriteArchetype.Elemental;

        return new GameSpriteBlueprint(
            VisualSeed: seed,
            Domain: SpriteDomain.Enemy,
            Archetype: archetype.ToString(),
            PrimaryColorHex: pri,
            SecondaryColorHex: sec,
            AccentColorHex: acc,
            OutlineColorHex: outl,
            StyleTag: styleTag,
            Scale: scale,
            FrameCount: 4,
            HasAura: hasAura,
            GenerationAttempt: attempt);
    }

    public static EnemySpriteArchetype ResolveExpectedEnemyArchetype(
        string name,
        char glyph,
        BiomeType biome = BiomeType.Plains,
        bool isDungeonBoss = false,
        bool isRaidBoss = false,
        bool isSummon = false)
    {
        if (isSummon) return EnemySpriteArchetype.SummonAlly;
        if (isRaidBoss || glyph == 'Ω') return EnemySpriteArchetype.RaidBoss;

        var n = SkillVisualBlueprintGenerator.NormalizeText(name);
        if (isDungeonBoss && ContainsAny(n, "chefe", "soberano", "rei ", "senhor", "arquivista", "guardiao"))
            return EnemySpriteArchetype.DungeonBoss;

        if (n.Contains("slime"))
        {
            if (ContainsAny(n, "neve", "gelo", "nevasca", "glacial") || biome is BiomeType.Tundra or BiomeType.FrozenPeaks) return EnemySpriteArchetype.SlimeSnow;
            if (ContainsAny(n, "magma", "lava", "fogo", "cinza") || biome is BiomeType.Volcano or BiomeType.Ashlands) return EnemySpriteArchetype.SlimeMagma;
            if (ContainsAny(n, "cogumelo", "esporo", "fungic") || biome == BiomeType.MushroomGrove) return EnemySpriteArchetype.SlimeMushroom;
            if (ContainsAny(n, "cristal", "arcano", "prismat") || biome == BiomeType.CrystalCavern) return EnemySpriteArchetype.SlimeCrystal;
            if (ContainsAny(n, "sakura", "cerejeira", "petala") || biome == BiomeType.CherryBlossom) return EnemySpriteArchetype.SlimeSakura;
            return EnemySpriteArchetype.SlimeGreen;
        }

        if (ContainsAny(n, "serpente", "cobra", "basilisco", "naja", "sanguessuga", "verme")) return EnemySpriteArchetype.Serpent;
        if (ContainsAny(n, "dragao", "wyvern", "serpe", "dracon") || glyph == 'Q') return EnemySpriteArchetype.Dragon;
        if (ContainsAny(n, "fenix")) return EnemySpriteArchetype.Phoenix;
        if (ContainsAny(n, "vampiro", "nosferatu")) return EnemySpriteArchetype.Vampire;
        if (ContainsAny(n, "demonio", "diabo", "lorde", "abissal", "infernal") && !ContainsAny(n, "sanguessuga", "serpente", "aranha", "slime", "lobo", "vampiro"))
            return EnemySpriteArchetype.Demon;
        if (n.Contains("hidra") || glyph == 'H') return EnemySpriteArchetype.Hydra;
        if (ContainsAny(n, "aranha", "tarantula", "aracnid") || glyph == 'a')
        {
            if (ContainsAny(n, "lava", "fogo", "magma", "cinza")) return EnemySpriteArchetype.SpiderLava;
            if (ContainsAny(n, "gelo", "geada", "neve", "cristal")) return EnemySpriteArchetype.SpiderIce;
            return EnemySpriteArchetype.Spider;
        }
        if (ContainsAny(n, "lobo", "cao", "warg", "coyote") || glyph == 'w')
            return ContainsAny(n, "gelo", "geada", "neve", "glacial") ? EnemySpriteArchetype.WolfFrost : EnemySpriteArchetype.Wolf;
        if (ContainsAny(n, "kitsune", "raposa")) return EnemySpriteArchetype.Kitsune;
        if (ContainsAny(n, "leao", "tigre", "pantera", "jaguar", "hiena")) return EnemySpriteArchetype.Lion;
        if (ContainsAny(n, "urso", "yeti", "wendigo", "mamute", "elefante") || glyph == 'Y') return EnemySpriteArchetype.Yeti;
        if (ContainsAny(n, "morcego", "coruja", "vaga-lume", "vagalume", "falcao", "corvo", "harpia")) return EnemySpriteArchetype.Bat;
        if (ContainsAny(n, "esqueleto", "lich", "ceifador", "zumbi", "mumia", "ossada") || glyph == 'k') return EnemySpriteArchetype.Skeleton;
        if (ContainsAny(n, "gargula")) return EnemySpriteArchetype.Gargoyle;
        if (ContainsAny(n, "samurai", "ronin")) return EnemySpriteArchetype.Samurai;
        if (ContainsAny(n, "cavaleiro", "guarda", "soldado", "jarl", "comandante", "valquiria", "paladino") || glyph == 'D') return EnemySpriteArchetype.Knight;
        if (ContainsAny(n, "saqueador", "bandido", "corsario", "mercenario", "renegado", "ladrao") || glyph == 'r') return EnemySpriteArchetype.Bandit;
        if (ContainsAny(n, "golem", "troll", "colosso", "bruto", "titan", "tita") || glyph == 'O') return EnemySpriteArchetype.Golem;
        if (ContainsAny(n, "coelho", "cervo", "ovelha", "javali", "tatu", "esquilo", "tartaruga", "sapo")) return EnemySpriteArchetype.Peaceful;
        if (ContainsAny(n, "cogumelo", "esporo", "micelio", "miconide")) return EnemySpriteArchetype.Mushroom;
        if (ContainsAny(n, "planta", "flor", "cipo", "carnivora")) return EnemySpriteArchetype.Plant;
        if (ContainsAny(n, "ent ", "ent-", "arvore", "tronco") || n == "ent" || n.StartsWith("ent ", StringComparison.Ordinal) || glyph == 'E') return EnemySpriteArchetype.Ent;
        if (ContainsAny(n, "elemental", "automato", "sentinela", "arquimago", "construto") || glyph is 'L' or 'R' or 'W') return EnemySpriteArchetype.Elemental;
        if (ContainsAny(n, "espectro", "fantasma", "alma", "sombra", "cultista", "espirito", "miragem", "wraith") || glyph == 'S') return EnemySpriteArchetype.Specter;
        if (ContainsAny(n, "vazio", "cosmico", "devorador", "eclipse", "astral") || glyph == 'Z') return EnemySpriteArchetype.Cosmic;
        if (ContainsAny(n, "fogo", "magma", "salamandra", "cinzas", "escorpiao", "ignis", "piro")) return EnemySpriteArchetype.FireBeast;
        if (isDungeonBoss || ContainsAny(n, "chefe", "rei ", "soberano", "arquivista") || glyph is 'B' or 'G' or 'K')
            return EnemySpriteArchetype.DungeonBoss;
        if (glyph == 'M') return EnemySpriteArchetype.Demon;

        return EnemySpriteArchetype.Goblin;
    }

    private static (string Pri, string Sec, string Acc, string Outl, string StyleTag) ResolveEnemyPalette(
        string name,
        EnemySpriteArchetype archetype,
        BiomeType biome,
        ElementType? elem,
        bool isRaidBoss)
    {
        if (isRaidBoss || archetype == EnemySpriteArchetype.RaidBoss)
            return ("#C026D3", "#F59E0B", "#FEF08A", "#24062E", "chefe_raide");

        var n = SkillVisualBlueprintGenerator.NormalizeText(name);
        if (elem == ElementType.Fire || ContainsAny(n, "fogo", "magma", "lava", "fenix", "chama", "escarlate", "cinzas") || archetype is EnemySpriteArchetype.SlimeMagma or EnemySpriteArchetype.SpiderLava or EnemySpriteArchetype.Phoenix or EnemySpriteArchetype.FireBeast)
            return ("#EA580C", "#FB923C", "#FEF08A", "#3A1205", "fogo");
        if (elem == ElementType.Ice || ContainsAny(n, "gelo", "geada", "neve", "glacial", "yeti") || archetype is EnemySpriteArchetype.SlimeSnow or EnemySpriteArchetype.SpiderIce or EnemySpriteArchetype.WolfFrost or EnemySpriteArchetype.Yeti)
            return ("#38BDF8", "#BAE6FD", "#FFFFFF", "#0C2D48", "gelo");
        if (elem == ElementType.Poison || ContainsAny(n, "acido", "venen", "toxico", "lodo", "esporo", "fungic", "musgo") || archetype is EnemySpriteArchetype.SlimeGreen or EnemySpriteArchetype.SlimeMushroom or EnemySpriteArchetype.Hydra or EnemySpriteArchetype.Mushroom or EnemySpriteArchetype.Plant)
            return ("#22C55E", "#86EFAC", "#ECFCCB", "#0D2B18", "veneno");
        if (archetype == EnemySpriteArchetype.SlimeSakura || biome == BiomeType.CherryBlossom || ContainsAny(n, "sakura", "petala", "rosad"))
            return ("#F472B6", "#FBCFE8", "#FFF1F2", "#4A1230", "cerejeira");
        if (archetype == EnemySpriteArchetype.SlimeCrystal || biome == BiomeType.CrystalCavern || ContainsAny(n, "cristal", "prismat"))
            return ("#22D3EE", "#A5F3FC", "#FFFFFF", "#0C3542", "cristal");
        if (elem == ElementType.Shadow || archetype is EnemySpriteArchetype.Vampire or EnemySpriteArchetype.Demon or EnemySpriteArchetype.Specter or EnemySpriteArchetype.Cosmic)
            return ("#7C3AED", "#C084FC", "#F43F5E", "#1A0B2E", "sombra");
        if (elem == ElementType.Holy || ContainsAny(n, "luminoso", "dourado", "solar"))
            return ("#EAB308", "#FEF08A", "#FFFFFF", "#3B2806", "luminoso");

        return ("#B45309", "#D6B084", "#F8FAFC", "#24180F", biome.ToString().ToLowerInvariant());
    }

    // =========================================================================
    // 4. ELEMENTOS DO JOGO EM GERAL (TERRENOS, PROPS, ESTRUTURAS & OUTFITS DE CLASSE)
    // =========================================================================
    public static SpriteAuditSubject BuildWorldElementSubject(
        string elementKey,
        string displayName,
        string description,
        TileType? tile,
        BiomeType biome,
        string? heroClassId = null)
    {
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["biome"] = biome.ToString()
        };
        if (tile.HasValue) meta["tileType"] = tile.Value.ToString();
        if (!string.IsNullOrWhiteSpace(heroClassId)) meta["heroClassId"] = heroClassId;

        return new SpriteAuditSubject(
            SubjectKey: $"element:{elementKey}",
            Domain: SpriteDomain.WorldElement,
            Name: displayName,
            Description: description,
            Metadata: meta);
    }

    public static GameSpriteBlueprint GenerateAndVerifyWorldElementSprite(
        string elementKey,
        string displayName,
        string description,
        TileType? tile,
        BiomeType biome,
        string? heroClassId = null)
    {
        var subject = BuildWorldElementSubject(elementKey, displayName, description, tile, biome, heroClassId);
        var initial = BuildWorldElementBlueprint(elementKey, tile, biome, heroClassId, attempt: 1, feedback: null);
        var result = SpriteCoherencePipeline.EnsureCoherentSprite(
            subject,
            initial,
            (attempt, verdict) => BuildWorldElementBlueprint(elementKey, tile, biome, heroClassId, attempt, verdict));
        return result.FinalBlueprint;
    }

    public static GameSpriteBlueprint BuildWorldElementBlueprint(
        string elementKey,
        TileType? tile,
        BiomeType biome,
        string? heroClassId,
        int attempt = 1,
        SpriteCoherenceVerdict? feedback = null)
    {
        var seed = ComputeSeed(SpriteDomain.WorldElement, $"{elementKey}|{tile}|{biome}|{heroClassId}", attempt);
        var archetype = ResolveExpectedWorldElementArchetype(tile, biome, heroClassId);

        if (!string.IsNullOrWhiteSpace(feedback?.SuggestedArchetype) &&
            Enum.TryParse<WorldElementSpriteArchetype>(feedback.SuggestedArchetype, ignoreCase: true, out var suggested))
        {
            archetype = suggested;
        }

        var (pri, sec, acc, outl, styleTag, hasAura) = ResolveWorldElementPalette(archetype, biome);
        if (IsValidHex(feedback?.SuggestedPrimaryColorHex)) pri = feedback!.SuggestedPrimaryColorHex!;
        if (IsValidHex(feedback?.SuggestedSecondaryColorHex)) sec = feedback!.SuggestedSecondaryColorHex!;
        if (IsValidHex(feedback?.SuggestedAccentColorHex)) acc = feedback!.SuggestedAccentColorHex!;

        return new GameSpriteBlueprint(
            VisualSeed: seed,
            Domain: SpriteDomain.WorldElement,
            Archetype: archetype.ToString(),
            PrimaryColorHex: pri,
            SecondaryColorHex: sec,
            AccentColorHex: acc,
            OutlineColorHex: outl,
            StyleTag: styleTag,
            Scale: 1.0,
            FrameCount: 4,
            HasAura: hasAura,
            GenerationAttempt: attempt);
    }

    public static WorldElementSpriteArchetype ResolveExpectedWorldElementArchetype(
        TileType? tile,
        BiomeType biome,
        string? heroClassId = null)
    {
        if (!string.IsNullOrWhiteSpace(heroClassId))
        {
            var s = SkillVisualBlueprintGenerator.NormalizeText(heroClassId);
            if (ContainsAny(s, "paladin", "clerig", "templ", "sacerd")) return WorldElementSpriteArchetype.HeroPaladin;
            if (ContainsAny(s, "samurai", "espadach", "ronin")) return WorldElementSpriteArchetype.HeroSamurai;
            if (ContainsAny(s, "necro", "sombr", "monarca", "brux", "ceif", "mestre_almas", "maldic")) return WorldElementSpriteArchetype.HeroNecromancer;
            if (ContainsAny(s, "mago", "arcan", "feitic", "crono", "alquim", "psiqu", "psion", "esper", "element", "invocador", "engenheiro")) return WorldElementSpriteArchetype.HeroMage;
            if (ContainsAny(s, "arqueir", "cacad", "atirad", "patrulh", "lanca_aerea")) return WorldElementSpriteArchetype.HeroRanger;
            if (ContainsAny(s, "ladin", "assass", "ninja", "pirat", "duelist", "andarilho")) return WorldElementSpriteArchetype.HeroRogue;
            if (ContainsAny(s, "bard", "menest", "ilusion")) return WorldElementSpriteArchetype.HeroBard;
            if (ContainsAny(s, "druid", "besta", "treinad", "xama", "nature")) return WorldElementSpriteArchetype.HeroDruid;
            if (ContainsAny(s, "monge", "lutad", "barbar", "berserk", "pugil", "ki")) return WorldElementSpriteArchetype.HeroMonk;
            return WorldElementSpriteArchetype.HeroKnight;
        }

        if (!tile.HasValue)
            return WorldElementSpriteArchetype.GroundTile;

        return tile.Value switch
        {
            TileType.StoneWall => WorldElementSpriteArchetype.StoneWall,
            TileType.WoodWall => WorldElementSpriteArchetype.WoodWall,
            TileType.CaveWall => WorldElementSpriteArchetype.CaveWall,
            TileType.Cliff => WorldElementSpriteArchetype.Cliff,
            TileType.Mountain => WorldElementSpriteArchetype.Mountain,
            TileType.Palisade => WorldElementSpriteArchetype.Palisade,
            TileType.Door => WorldElementSpriteArchetype.Door,
            TileType.Tree => biome switch
            {
                BiomeType.CherryBlossom => WorldElementSpriteArchetype.TreeCherry,
                BiomeType.Tundra or BiomeType.FrozenPeaks => WorldElementSpriteArchetype.TreePine,
                BiomeType.Desert or BiomeType.Savanna => WorldElementSpriteArchetype.TreePalm,
                BiomeType.MushroomGrove => WorldElementSpriteArchetype.TreeMushroom,
                BiomeType.CursedGraveyard or BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss => WorldElementSpriteArchetype.TreeDead,
                _ => WorldElementSpriteArchetype.TreeOak
            },
            TileType.Campfire => WorldElementSpriteArchetype.Campfire,
            TileType.Fountain => WorldElementSpriteArchetype.Fountain,
            TileType.Waystone => WorldElementSpriteArchetype.Waystone,
            TileType.TreasureChest => WorldElementSpriteArchetype.TreasureChest,
            TileType.Crystal => WorldElementSpriteArchetype.Crystal,
            TileType.Monument => WorldElementSpriteArchetype.Monument,
            TileType.Altar => WorldElementSpriteArchetype.Altar,
            TileType.EnemyBanner => WorldElementSpriteArchetype.EnemyBanner,
            TileType.DungeonPortal => WorldElementSpriteArchetype.DungeonPortal,
            _ => WorldElementSpriteArchetype.GroundTile
        };
    }

    private static (string Pri, string Sec, string Acc, string Outl, string StyleTag, bool HasAura) ResolveWorldElementPalette(
        WorldElementSpriteArchetype archetype,
        BiomeType biome) => archetype switch
    {
        WorldElementSpriteArchetype.Campfire => ("#EA580C", "#FACC15", "#FFF7ED", "#3B1306", "fogueira", true),
        WorldElementSpriteArchetype.Waystone => ("#06B6D4", "#67E8F9", "#ECFEFF", "#0A2B36", "waystone", true),
        WorldElementSpriteArchetype.DungeonPortal => ("#9333EA", "#D8B4FE", "#FAF5FF", "#230A3B", "portal_masmorra", true),
        WorldElementSpriteArchetype.Crystal => ("#38BDF8", "#A5F3FC", "#FFFFFF", "#0B2942", "cristal", true),
        WorldElementSpriteArchetype.Altar => ("#D97706", "#FDE68A", "#FFFFFF", "#362008", "altar_sagrado", true),
        WorldElementSpriteArchetype.TreasureChest => ("#B45309", "#F5C542", "#FEF08A", "#2E1706", "bau_tesouro", true),
        WorldElementSpriteArchetype.Fountain => ("#3B82F6", "#93C5FD", "#E0F2FE", "#122645", "fonte_agua", false),
        WorldElementSpriteArchetype.TreeCherry => ("#F472B6", "#FBCFE8", "#FFF1F2", "#47142C", "arvore_cerejeira", false),
        WorldElementSpriteArchetype.TreePine => ("#1E6B52", "#93C5FD", "#F0F9FF", "#0B2920", "pinheiro_neve", false),
        WorldElementSpriteArchetype.TreePalm => ("#65A30D", "#D97706", "#FEF08A", "#243308", "palmeira", false),
        WorldElementSpriteArchetype.TreeMushroom => ("#9333EA", "#E9D5FF", "#86EFAC", "#2A0E42", "cogumelo_gigante", true),
        WorldElementSpriteArchetype.TreeDead => ("#57534E", "#78716C", "#EF4444", "#1C1917", "arvore_seca", false),
        WorldElementSpriteArchetype.TreeOak => ("#2E7D32", "#66BB6A", "#A5D6A7", "#112E14", "carvalho", false),
        WorldElementSpriteArchetype.EnemyBanner => ("#DC2626", "#FCA5A5", "#FACC15", "#360A0A", "estandarte_inimigo", false),
        WorldElementSpriteArchetype.EventBeacon => ("#F59E0B", "#FDE68A", "#FFFFFF", "#3B2206", "farol_evento", true),
        _ => ("#64748B", "#94A3B8", "#E2E8F0", "#1E293B", biome.ToString().ToLowerInvariant(), false)
    };

    // =========================================================================
    // 5. REGENERAÇÃO DE HABILIDADE A PARTIR DO VEREDITO DA IA
    // =========================================================================
    public static SkillVisualBlueprint RegenerateSkillVisual(
        SkillDefinition skill,
        SkillVisualBlueprint? previous,
        SpriteCoherenceVerdict feedback,
        int attempt,
        SkillRarity rarity = SkillRarity.Comum,
        bool isSignature = false,
        bool isAnomaly = false,
        int extraSeed = 0)
    {
        var baseSeed = ComputeSeed(SpriteDomain.Skill, $"{skill.Id}|{skill.Name}|{extraSeed}", attempt + 1);
        var rng = new Random(baseSeed);
        var ctx = SkillVisualVerifier.AnalyzeContext(skill);

        var archetype = SkillVisualBlueprintGenerator.PickContextAwareArchetype(skill, ctx, rng);
        if (!string.IsNullOrWhiteSpace(feedback.SuggestedArchetype) &&
            Enum.TryParse<SkillVisualArchetype>(feedback.SuggestedArchetype, ignoreCase: true, out var sugArch))
        {
            archetype = sugArch;
        }

        var motion = SkillVisualBlueprintGenerator.PickContextAwareMotion(archetype, skill.Target, ctx, rng);
        if (!string.IsNullOrWhiteSpace(feedback.SuggestedMotion) &&
            Enum.TryParse<SkillVisualMotion>(feedback.SuggestedMotion, ignoreCase: true, out var sugMot))
        {
            motion = sugMot;
        }

        var particle = SkillVisualBlueprintGenerator.PickContextAwareParticleStyle(skill.Element, archetype, ctx, rng);
        if (!string.IsNullOrWhiteSpace(feedback.SuggestedParticleStyle) &&
            Enum.TryParse<SkillVisualParticleStyle>(feedback.SuggestedParticleStyle, ignoreCase: true, out var sugPart))
        {
            particle = sugPart;
        }

        var (pri, sec, acc, outl) = SkillVisualBlueprintGenerator.BuildHarmonizedPalette(skill.Element, isAnomaly, isSignature, rarity, rng);
        if (IsValidHex(feedback.SuggestedPrimaryColorHex)) pri = feedback.SuggestedPrimaryColorHex!;
        if (IsValidHex(feedback.SuggestedSecondaryColorHex)) sec = feedback.SuggestedSecondaryColorHex!;
        if (IsValidHex(feedback.SuggestedAccentColorHex)) acc = feedback.SuggestedAccentColorHex!;

        var scale = previous is not null ? Math.Clamp(previous.Scale, 0.9, 1.7) : (rarity >= SkillRarity.Lendaria || isAnomaly ? 1.38 : 1.08);
        var hasGroundSigil = ctx.HasDomain || ctx.HasSummon || ctx.HasChrono || isAnomaly || rarity >= SkillRarity.Epica;
        var hasTrail = motion is SkillVisualMotion.Projectile or SkillVisualMotion.FallingFromSky or SkillVisualMotion.OrbitingSwarm or SkillVisualMotion.BeamConnect;

        var candidate = new SkillVisualBlueprint(
            VisualSeed: baseSeed,
            Archetype: archetype,
            Motion: motion,
            ParticleStyle: particle,
            CoreShape: rng.Next(0, 12),
            PrimaryColorHex: pri,
            SecondaryColorHex: sec,
            AccentColorHex: acc,
            OutlineColorHex: outl,
            FrameCount: Math.Max(6, previous?.FrameCount ?? 6),
            Scale: Math.Round(scale, 2),
            HasGroundSigil: hasGroundSigil,
            HasTrail: hasTrail,
            HasImpactBurst: !ctx.IsPureSupport);

        // Na última tentativa, aplica garantia determinística caso sugestões externas tenham introduzido conflito
        if (attempt >= 3)
        {
            var (repaired, _) = SkillVisualVerifier.VerifyAndRepair(skill, candidate, rarity, isSignature, isAnomaly, baseSeed);
            return repaired ?? candidate;
        }

        return candidate;
    }

    internal static bool IsValidHex(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) &&
        hex.Length == 7 &&
        hex[0] == '#' &&
        int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);

    internal static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (var n in needles)
        {
            if (haystack.Contains(n, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
