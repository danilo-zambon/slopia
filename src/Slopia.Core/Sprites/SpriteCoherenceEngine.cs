using System.Collections.Concurrent;
using System.Globalization;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Sprites;

/// <summary>
/// Interface da IA Auditora de Coerência de Sprites.
/// Implementada tanto pelo avaliador semântico local (fallback instantâneo) quanto pelo
/// auditor apoiado por LLM local (Ollama / llama.cpp via Slopia.AI).
/// </summary>
public interface ISpriteCoherenceEvaluator
{
    Task<SpriteCoherenceVerdict> EvaluateAsync(
        SpriteAuditSubject subject,
        GameSpriteBlueprint blueprint,
        CancellationToken ct = default);

    Task<SpriteCoherenceVerdict> EvaluateSkillAsync(
        SkillDefinition skill,
        SkillVisualBlueprint visual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isAnomaly = false,
        CancellationToken ct = default);
}

/// <summary>
/// Avaliador semântico determinístico de coerência visual de sprites para TODOS os 5 domínios do jogo:
/// Habilidades, Itens, NPCs, Inimigos e Elementos do Mundo em geral.
/// Serve como guardrail inviolável do auditor LLM e como motor completo em modo offline.
/// </summary>
public sealed class SemanticSpriteCoherenceEvaluator : ISpriteCoherenceEvaluator
{
    public static SemanticSpriteCoherenceEvaluator Default { get; } = new();

    public Task<SpriteCoherenceVerdict> EvaluateAsync(
        SpriteAuditSubject subject,
        GameSpriteBlueprint blueprint,
        CancellationToken ct = default)
        => Task.FromResult(EvaluateSync(subject, blueprint));

    public Task<SpriteCoherenceVerdict> EvaluateSkillAsync(
        SkillDefinition skill,
        SkillVisualBlueprint visual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isAnomaly = false,
        CancellationToken ct = default)
        => Task.FromResult(EvaluateSkillSync(skill, visual, rarity, isAnomaly));

    public SpriteCoherenceVerdict EvaluateSkillSync(
        SkillDefinition skill,
        SkillVisualBlueprint visual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isAnomaly = false)
    {
        var issues = SkillVisualVerifier.Evaluate(skill, visual, rarity, isAnomaly);
        if (issues.Count == 0)
        {
            return new SpriteCoherenceVerdict(
                IsCoherent: true,
                Score: 1.0,
                Issues: [],
                Reasoning: $"Sprite da habilidade '{skill.Name}' coerente com efeitos, alvo ({skill.Target}) e elemento ({skill.Element}).",
                EvaluatedByLlm: false);
        }

        var (repaired, _) = SkillVisualVerifier.VerifyAndRepair(skill, visual, rarity, isSignature: false, isAnomaly: isAnomaly, extraSeed: visual.VisualSeed);
        var score = Math.Max(0.0, 1.0 - (issues.Count * 0.25));
        return new SpriteCoherenceVerdict(
            IsCoherent: false,
            Score: Math.Round(score, 2),
            Issues: issues.Select(i => $"[{i.Rule}] {i.Reason}").ToList(),
            SuggestedArchetype: repaired?.Archetype.ToString(),
            SuggestedMotion: repaired?.Motion.ToString(),
            SuggestedParticleStyle: repaired?.ParticleStyle.ToString(),
            SuggestedPrimaryColorHex: repaired?.PrimaryColorHex,
            SuggestedSecondaryColorHex: repaired?.SecondaryColorHex,
            SuggestedAccentColorHex: repaired?.AccentColorHex,
            Reasoning: $"Detectadas {issues.Count} incoerência(s) na sprite da habilidade '{skill.Name}'; regeneração recomendada.",
            EvaluatedByLlm: false);
    }

    public SpriteCoherenceVerdict EvaluateSync(SpriteAuditSubject subject, GameSpriteBlueprint bp)
    {
        var issues = new List<string>();
        string? suggestedArchetype = null;
        string? suggestedPrimary = null;
        string? suggestedSecondary = null;
        string? suggestedAccent = null;
        string? suggestedStyle = null;

        // 1. Validação estrutural comum
        if (bp.Domain != subject.Domain)
            issues.Add($"Domínio da sprite ({bp.Domain}) não corresponde ao domínio do elemento ({subject.Domain}).");

        if (!SpriteArchetypeCatalog.IsValidArchetype(subject.Domain, bp.Archetype))
            issues.Add($"Arquétipo '{bp.Archetype}' é inválido para o domínio {subject.Domain}.");

        if (!GameSpriteGenerator.IsValidHex(bp.PrimaryColorHex) ||
            !GameSpriteGenerator.IsValidHex(bp.SecondaryColorHex) ||
            !GameSpriteGenerator.IsValidHex(bp.AccentColorHex) ||
            !GameSpriteGenerator.IsValidHex(bp.OutlineColorHex))
        {
            issues.Add("Uma ou mais cores hexadecimais da sprite são inválidas.");
        }

        if (bp.FrameCount < 1 || bp.Scale is < 0.6 or > 2.2)
            issues.Add($"FrameCount ({bp.FrameCount}) ou escala ({bp.Scale}) fora dos limites saudáveis.");

        // 2. Regras semânticas por domínio
        switch (subject.Domain)
        {
            case SpriteDomain.Item:
                EvaluateItemCoherence(subject, bp, issues, ref suggestedArchetype, ref suggestedPrimary, ref suggestedSecondary, ref suggestedAccent, ref suggestedStyle);
                break;

            case SpriteDomain.Npc:
                EvaluateNpcCoherence(subject, bp, issues, ref suggestedArchetype, ref suggestedPrimary, ref suggestedSecondary, ref suggestedAccent, ref suggestedStyle);
                break;

            case SpriteDomain.Enemy:
                EvaluateEnemyCoherence(subject, bp, issues, ref suggestedArchetype, ref suggestedPrimary, ref suggestedSecondary, ref suggestedAccent, ref suggestedStyle);
                break;

            case SpriteDomain.WorldElement:
                EvaluateWorldElementCoherence(subject, bp, issues, ref suggestedArchetype, ref suggestedPrimary, ref suggestedSecondary, ref suggestedAccent, ref suggestedStyle);
                break;
        }

        var isCoherent = issues.Count == 0;
        var score = isCoherent ? 1.0 : Math.Max(0.05, Math.Round(1.0 - (issues.Count * 0.28), 2));
        var reasoning = isCoherent
            ? $"Sprite '{bp.Archetype}' coerente com {subject.Domain} '{subject.Name}'."
            : $"Sprite '{bp.Archetype}' incoerente com {subject.Domain} '{subject.Name}': {string.Join(" | ", issues)}";

        return new SpriteCoherenceVerdict(
            IsCoherent: isCoherent,
            Score: score,
            Issues: issues,
            SuggestedArchetype: suggestedArchetype,
            SuggestedPrimaryColorHex: suggestedPrimary,
            SuggestedSecondaryColorHex: suggestedSecondary,
            SuggestedAccentColorHex: suggestedAccent,
            SuggestedStyleTag: suggestedStyle,
            Reasoning: reasoning,
            EvaluatedByLlm: false);
    }

    private static void EvaluateItemCoherence(
        SpriteAuditSubject subject,
        GameSpriteBlueprint bp,
        List<string> issues,
        ref string? suggestedArchetype,
        ref string? suggestedPrimary,
        ref string? suggestedSecondary,
        ref string? suggestedAccent,
        ref string? suggestedStyle)
    {
        var meta = subject.Metadata;
        var isConsumable = string.Equals(meta.GetValueOrDefault("isConsumable"), "true", StringComparison.OrdinalIgnoreCase);
        var protectsPvp = string.Equals(meta.GetValueOrDefault("protectsOnPvpDeath"), "true", StringComparison.OrdinalIgnoreCase);
        var slotParsed = Enum.TryParse<EquipmentSlot>(meta.GetValueOrDefault("slot"), ignoreCase: true, out var slot) ? slot : EquipmentSlot.MainHand;
        var handRule = Enum.TryParse<HandRule>(meta.GetValueOrDefault("handRule"), ignoreCase: true, out var hr) ? hr : HandRule.None;
        var rarity = Enum.TryParse<ItemRarity>(meta.GetValueOrDefault("rarity"), ignoreCase: true, out var rar) ? rar : ItemRarity.Comum;
        var restoreHp = int.TryParse(meta.GetValueOrDefault("restoreHp"), out var rhp) ? rhp : 0;
        var restoreMp = int.TryParse(meta.GetValueOrDefault("restoreMp"), out var rmp) ? rmp : 0;
        var bonusAtk = int.TryParse(meta.GetValueOrDefault("bonusAtk"), out var ba) ? ba : 0;
        var bonusDef = int.TryParse(meta.GetValueOrDefault("bonusDef"), out var bd) ? bd : 0;
        var bonusMatk = int.TryParse(meta.GetValueOrDefault("bonusMatk"), out var bm) ? bm : 0;

        var tempItem = new ItemInstance
        {
            Id = subject.SubjectKey,
            Name = subject.Name,
            Description = subject.Description,
            Slot = slotParsed,
            HandRule = handRule,
            Rarity = rarity,
            IsConsumable = isConsumable,
            RestoreHp = restoreHp,
            RestoreMp = restoreMp,
            ProtectsEquipmentOnPvpDeath = protectsPvp,
            BonusAtk = bonusAtk,
            BonusDef = bonusDef,
            BonusMatk = bonusMatk
        };

        var expectedArch = GameSpriteGenerator.ResolveExpectedItemArchetype(tempItem);
        var expectedBp = GameSpriteGenerator.BuildItemBlueprint(tempItem, attempt: bp.GenerationAttempt + 1);

        if (!Enum.TryParse<ItemSpriteArchetype>(bp.Archetype, ignoreCase: true, out var actualArch))
        {
            suggestedArchetype = expectedArch.ToString();
            suggestedPrimary = expectedBp.PrimaryColorHex;
            suggestedSecondary = expectedBp.SecondaryColorHex;
            suggestedAccent = expectedBp.AccentColorHex;
            suggestedStyle = expectedBp.StyleTag;
            return;
        }

        if (actualArch != expectedArch)
        {
            // Para armas MainHand genéricas sem palavra-chave específica, permite Sword vs Greatsword se coerente com HandRule
            var compatibleWeapon = slotParsed == EquipmentSlot.MainHand && !isConsumable && !protectsPvp &&
                                   ((expectedArch == ItemSpriteArchetype.Sword && actualArch == ItemSpriteArchetype.Greatsword && handRule == HandRule.TwoHanded) ||
                                    (expectedArch == ItemSpriteArchetype.Greatsword && actualArch == ItemSpriteArchetype.Sword && handRule == HandRule.OneHanded));
            if (!compatibleWeapon)
            {
                issues.Add($"Arquétipo de item '{actualArch}' incoerente com '{subject.Name}' (slot={slotParsed}, consumível={isConsumable}, esperado '{expectedArch}').");
                suggestedArchetype = expectedArch.ToString();
            }
        }

        if (isConsumable && actualArch is not (ItemSpriteArchetype.PotionHp or ItemSpriteArchetype.PotionMp or ItemSpriteArchetype.Elixir))
        {
            issues.Add($"Item consumível '{subject.Name}' deve usar sprite de poção/elixir, não '{actualArch}'.");
            suggestedArchetype = expectedArch.ToString();
        }

        if (handRule == HandRule.TwoHanded && actualArch == ItemSpriteArchetype.Dagger)
        {
            issues.Add($"Arma de duas mãos '{subject.Name}' não pode ter sprite de adaga pequena.");
            suggestedArchetype = expectedArch.ToString();
        }

        if (rarity >= ItemRarity.Lendario && !bp.HasAura)
        {
            issues.Add($"Item {rarity} '{subject.Name}' deve possuir aura de destaque.");
        }

        // Coerência cromática para poções e elementos explícitos
        if (actualArch == ItemSpriteArchetype.PotionHp && TryGetHue(bp.PrimaryColorHex, out var hpHue, out _) && hpHue is > 45 and < 310)
        {
            issues.Add($"Poção de Vida '{subject.Name}' está com cor incoerente {bp.PrimaryColorHex} (deveria ser vermelha/carmesim).");
            suggestedPrimary = expectedBp.PrimaryColorHex;
            suggestedSecondary = expectedBp.SecondaryColorHex;
            suggestedAccent = expectedBp.AccentColorHex;
        }
        else if (actualArch == ItemSpriteArchetype.PotionMp && TryGetHue(bp.PrimaryColorHex, out var mpHue, out _) && mpHue is < 170 or > 275)
        {
            issues.Add($"Poção de Mana '{subject.Name}' está com cor incoerente {bp.PrimaryColorHex} (deveria ser azul/ciano).");
            suggestedPrimary = expectedBp.PrimaryColorHex;
            suggestedSecondary = expectedBp.SecondaryColorHex;
            suggestedAccent = expectedBp.AccentColorHex;
        }
        else
        {
            var elem = GameSpriteGenerator.InferItemElement(tempItem);
            if (elem.HasValue && TryGetHue(bp.PrimaryColorHex, out var itemHue, out var itemSat) && !IsHueCoherentWithElement(elem.Value, itemHue, itemSat))
            {
                issues.Add($"Cor primária {bp.PrimaryColorHex} do item '{subject.Name}' não condiz com o elemento {elem.Value}.");
                suggestedPrimary = expectedBp.PrimaryColorHex;
                suggestedSecondary = expectedBp.SecondaryColorHex;
                suggestedAccent = expectedBp.AccentColorHex;
                suggestedStyle = expectedBp.StyleTag;
            }
        }
    }

    private static void EvaluateNpcCoherence(
        SpriteAuditSubject subject,
        GameSpriteBlueprint bp,
        List<string> issues,
        ref string? suggestedArchetype,
        ref string? suggestedPrimary,
        ref string? suggestedSecondary,
        ref string? suggestedAccent,
        ref string? suggestedStyle)
    {
        var role = Enum.TryParse<NpcRole>(subject.Metadata.GetValueOrDefault("role"), ignoreCase: true, out var r) ? r : NpcRole.Merchant;
        var roleLabel = subject.Metadata.GetValueOrDefault("roleLabel") ?? string.Empty;
        var isHostile = string.Equals(subject.Metadata.GetValueOrDefault("isHostile"), "true", StringComparison.OrdinalIgnoreCase);

        var expectedArch = GameSpriteGenerator.ResolveExpectedNpcArchetype(role, subject.Name, roleLabel);
        var expectedBp = GameSpriteGenerator.BuildNpcBlueprint(subject.SubjectKey, subject.Name, role, roleLabel, isHostile, attempt: bp.GenerationAttempt + 1);

        if (!string.Equals(bp.Archetype, expectedArch.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            issues.Add($"NPC '{subject.Name}' ({role}) recebeu sprite '{bp.Archetype}', mas deveria usar '{expectedArch}'.");
            suggestedArchetype = expectedArch.ToString();
            suggestedPrimary = expectedBp.PrimaryColorHex;
            suggestedSecondary = expectedBp.SecondaryColorHex;
            suggestedAccent = expectedBp.AccentColorHex;
            suggestedStyle = expectedBp.StyleTag;
        }

        if (isHostile && !bp.HasAura)
        {
            issues.Add($"NPC hostil '{subject.Name}' deve exibir aura/indicador visual de hostilidade.");
        }
    }

    private static void EvaluateEnemyCoherence(
        SpriteAuditSubject subject,
        GameSpriteBlueprint bp,
        List<string> issues,
        ref string? suggestedArchetype,
        ref string? suggestedPrimary,
        ref string? suggestedSecondary,
        ref string? suggestedAccent,
        ref string? suggestedStyle)
    {
        var meta = subject.Metadata;
        var glyphStr = meta.GetValueOrDefault("glyph");
        var glyph = !string.IsNullOrEmpty(glyphStr) ? glyphStr[0] : 'g';
        var biome = Enum.TryParse<BiomeType>(meta.GetValueOrDefault("biome"), ignoreCase: true, out var b) ? b : BiomeType.Plains;
        var level = int.TryParse(meta.GetValueOrDefault("level"), out var lvl) ? lvl : 1;
        var footprint = int.TryParse(meta.GetValueOrDefault("tileFootprint"), out var fp) ? fp : 1;
        var isDungeonBoss = string.Equals(meta.GetValueOrDefault("isDungeonBoss"), "true", StringComparison.OrdinalIgnoreCase);
        var isRaidBoss = string.Equals(meta.GetValueOrDefault("isRaidBoss"), "true", StringComparison.OrdinalIgnoreCase);
        ElementType? elem = Enum.TryParse<ElementType>(meta.GetValueOrDefault("element"), ignoreCase: true, out var el) ? el : null;

        var expectedArch = GameSpriteGenerator.ResolveExpectedEnemyArchetype(subject.Name, glyph, biome, isDungeonBoss, isRaidBoss);
        var expectedBp = GameSpriteGenerator.BuildEnemyBlueprint(subject.Name, glyph, biome, level, footprint, isDungeonBoss, isRaidBoss, elem, attempt: bp.GenerationAttempt + 1);

        if (!string.Equals(bp.Archetype, expectedArch.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            issues.Add($"Inimigo '{subject.Name}' ({biome}, porte {footprint}x{footprint}) recebeu sprite '{bp.Archetype}', incoerente com a espécie esperada '{expectedArch}'.");
            suggestedArchetype = expectedArch.ToString();
            suggestedPrimary = expectedBp.PrimaryColorHex;
            suggestedSecondary = expectedBp.SecondaryColorHex;
            suggestedAccent = expectedBp.AccentColorHex;
            suggestedStyle = expectedBp.StyleTag;
        }

        if ((isRaidBoss || footprint >= 3) && (!bp.HasAura || bp.Scale < 1.35))
        {
            issues.Add($"Chefe de Raide '{subject.Name}' (3x3) deve possuir aura épica e escala >= 1.35.");
            suggestedArchetype ??= EnemySpriteArchetype.RaidBoss.ToString();
        }

        if (elem.HasValue && elem.Value != ElementType.Physical &&
            !isRaidBoss &&
            TryGetHue(bp.PrimaryColorHex, out var eHue, out var eSat) &&
            !IsHueCoherentWithElement(elem.Value, eHue, eSat))
        {
            // Só exige troca de cor se o nome também reforçar o elemento ou for variante elemental explícita
            var normName = SkillVisualBlueprintGenerator.NormalizeText(subject.Name);
            var hasExplicitElementName =
                GameSpriteGenerator.ContainsAny(normName, "fogo", "magma", "lava", "gelo", "geada", "neve", "glacial", "venen", "acido", "sombra", "sombri", "cristal");
            if (hasExplicitElementName)
            {
                issues.Add($"Paleta {bp.PrimaryColorHex} do inimigo '{subject.Name}' não condiz com seu elemento/variante {elem.Value}.");
                suggestedPrimary = expectedBp.PrimaryColorHex;
                suggestedSecondary = expectedBp.SecondaryColorHex;
                suggestedAccent = expectedBp.AccentColorHex;
                suggestedStyle = expectedBp.StyleTag;
            }
        }
    }

    private static void EvaluateWorldElementCoherence(
        SpriteAuditSubject subject,
        GameSpriteBlueprint bp,
        List<string> issues,
        ref string? suggestedArchetype,
        ref string? suggestedPrimary,
        ref string? suggestedSecondary,
        ref string? suggestedAccent,
        ref string? suggestedStyle)
    {
        var meta = subject.Metadata;
        var biome = Enum.TryParse<BiomeType>(meta.GetValueOrDefault("biome"), ignoreCase: true, out var b) ? b : BiomeType.Plains;
        TileType? tile = Enum.TryParse<TileType>(meta.GetValueOrDefault("tileType"), ignoreCase: true, out var t) ? t : null;
        var heroClassId = meta.GetValueOrDefault("heroClassId");

        var expectedArch = GameSpriteGenerator.ResolveExpectedWorldElementArchetype(tile, biome, heroClassId);
        var expectedBp = GameSpriteGenerator.BuildWorldElementBlueprint(subject.SubjectKey, tile, biome, heroClassId, attempt: bp.GenerationAttempt + 1);

        if (!string.Equals(bp.Archetype, expectedArch.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            issues.Add($"Elemento '{subject.Name}' ({(heroClassId ?? tile?.ToString() ?? "mundo")} em {biome}) recebeu sprite '{bp.Archetype}', mas deveria usar '{expectedArch}'.");
            suggestedArchetype = expectedArch.ToString();
            suggestedPrimary = expectedBp.PrimaryColorHex;
            suggestedSecondary = expectedBp.SecondaryColorHex;
            suggestedAccent = expectedBp.AccentColorHex;
            suggestedStyle = expectedBp.StyleTag;
        }

        if (tile is TileType.Campfire or TileType.Waystone or TileType.DungeonPortal or TileType.Crystal or TileType.Altar or TileType.TreasureChest && !bp.HasAura)
        {
            issues.Add($"Elemento luminoso/interativo '{subject.Name}' ({tile}) deve possuir aura visual ativa.");
        }
    }

    internal static bool IsHueCoherentWithElement(ElementType element, double hue, double sat) => element switch
    {
        ElementType.Fire => hue <= 62.0 || hue >= 335.0,
        ElementType.Ice => hue is >= 165.0 and <= 240.0 || sat < 0.25,
        ElementType.Lightning => (hue is >= 32.0 and <= 75.0) || (hue is >= 170.0 and <= 235.0),
        ElementType.Poison => (hue is >= 78.0 and <= 165.0) || (hue is >= 260.0 and <= 315.0),
        ElementType.Holy => (hue is >= 28.0 and <= 72.0) || sat < 0.22,
        ElementType.Shadow => (hue is >= 245.0 and <= 355.0) || sat < 0.25,
        ElementType.Arcane => (hue is >= 175.0 and <= 330.0),
        _ => true
    };

    internal static bool TryGetHue(string? hex, out double hue, out double sat)
    {
        hue = 0;
        sat = 0;
        if (!GameSpriteGenerator.IsValidHex(hex))
            return false;

        var r = int.Parse(hex!.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        var g = int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        var b = int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        var l = (max + min) * 0.5;
        sat = d <= 0.0001 ? 0.0 : d / (1.0 - Math.Abs(2.0 * l - 1.0));

        if (d <= 0.0001) hue = 0;
        else if (max == r) hue = 60.0 * (((g - b) / d) % 6.0);
        else if (max == g) hue = 60.0 * (((b - r) / d) + 2.0);
        else hue = 60.0 * (((r - g) / d) + 4.0);

        if (hue < 0) hue += 360.0;
        return true;
    }
}

/// <summary>
/// Pipeline central de Garantia de Coerência de Sprites:
/// SEMPRE que uma nova sprite é gerada (Habilidade, Item, NPC, Inimigo ou Elemento do Mundo),
/// ela é imediatamente analisada pela IA; se não houver coerência, a sprite é gerada novamente
/// e reanalisada pela IA até atingir coerência aprovada!
/// </summary>
public static class SpriteCoherencePipeline
{
    public const int DefaultMaxRegenerationAttempts = 3;

    private static long _totalSpritesAudited;
    private static long _totalAnalysesPerformed;
    private static long _totalRegenerations;
    private static readonly ConcurrentQueue<SpriteAuditLogEntry> RecentLogs = new();
    private const int MaxRecentLogs = 128;

    public static long TotalSpritesAudited => Interlocked.Read(ref _totalSpritesAudited);
    public static long TotalAnalysesPerformed => Interlocked.Read(ref _totalAnalysesPerformed);
    public static long TotalRegenerations => Interlocked.Read(ref _totalRegenerations);

    /// <summary>
    /// Evento disparado toda vez que a IA conclui a análise (e eventual regeneração) de uma sprite recém-gerada.
    /// </summary>
    public static event Action<SpriteAuditLogEntry>? OnSpriteAudited;

    public static IReadOnlyList<SpriteAuditLogEntry> GetRecentAuditLog() => RecentLogs.ToArray();

    public static SpriteAuditResult<GameSpriteBlueprint> EnsureCoherentSprite(
        SpriteAuditSubject subject,
        GameSpriteBlueprint initialBlueprint,
        Func<int, SpriteCoherenceVerdict, GameSpriteBlueprint> regenerateFn,
        int maxRegenerations = DefaultMaxRegenerationAttempts)
    {
        return EnsureCoherentSpriteAsync(
            subject,
            initialBlueprint,
            regenerateFn,
            SemanticSpriteCoherenceEvaluator.Default,
            maxRegenerations,
            CancellationToken.None).GetAwaiter().GetResult();
    }

    public static async Task<SpriteAuditResult<GameSpriteBlueprint>> EnsureCoherentSpriteAsync(
        SpriteAuditSubject subject,
        GameSpriteBlueprint initialBlueprint,
        Func<int, SpriteCoherenceVerdict, GameSpriteBlueprint> regenerateFn,
        ISpriteCoherenceEvaluator evaluator,
        int maxRegenerations = DefaultMaxRegenerationAttempts,
        CancellationToken ct = default)
    {
        var current = initialBlueprint;
        var history = new List<SpriteCoherenceVerdict>();
        var regenerations = 0;

        // 1. Análise obrigatória da sprite recém-gerada!
        var verdict = await evaluator.EvaluateAsync(subject, current, ct);
        history.Add(verdict);
        Interlocked.Increment(ref _totalAnalysesPerformed);

        // 2. Enquanto não houver coerência, regenera a sprite e reanalisa com a IA!
        while (!verdict.IsCoherent && regenerations < Math.Max(1, maxRegenerations))
        {
            regenerations++;
            Interlocked.Increment(ref _totalRegenerations);

            current = regenerateFn(regenerations + 1, verdict) with { GenerationAttempt = regenerations + 1 };

            // Toda nova sprite gerada DEVE ser analisada pela IA!
            verdict = await evaluator.EvaluateAsync(subject, current, ct);
            history.Add(verdict);
            Interlocked.Increment(ref _totalAnalysesPerformed);
        }

        var finalBp = current with
        {
            VerifiedByAi = verdict.IsCoherent,
            CoherenceScore = verdict.Score,
            AuditSummary = verdict.Reasoning,
            GenerationAttempt = regenerations + 1
        };

        RecordAudit(subject.SubjectKey, subject.Domain, subject.Name, regenerations == 0 && verdict.IsCoherent, regenerations, history.Count, verdict.Score, verdict.EvaluatedByLlm, finalBp.Archetype, verdict.Reasoning);

        return new SpriteAuditResult<GameSpriteBlueprint>(
            FinalBlueprint: finalBp,
            WasRegenerated: regenerations > 0,
            RegenerationCount: regenerations,
            TotalAnalysesPerformed: history.Count,
            FinalVerdict: verdict,
            AuditHistory: history);
    }

    public static SpriteAuditResult<SkillVisualBlueprint> EnsureCoherentSkillVisual(
        SkillDefinition skill,
        SkillVisualBlueprint initialVisual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isSignature = false,
        bool isAnomaly = false,
        int extraSeed = 0,
        int maxRegenerations = DefaultMaxRegenerationAttempts)
    {
        return EnsureCoherentSkillVisualAsync(
            skill,
            initialVisual,
            SemanticSpriteCoherenceEvaluator.Default,
            rarity,
            isSignature,
            isAnomaly,
            extraSeed,
            maxRegenerations,
            CancellationToken.None).GetAwaiter().GetResult();
    }

    public static async Task<SpriteAuditResult<SkillVisualBlueprint>> EnsureCoherentSkillVisualAsync(
        SkillDefinition skill,
        SkillVisualBlueprint initialVisual,
        ISpriteCoherenceEvaluator evaluator,
        SkillRarity rarity = SkillRarity.Comum,
        bool isSignature = false,
        bool isAnomaly = false,
        int extraSeed = 0,
        int maxRegenerations = DefaultMaxRegenerationAttempts,
        CancellationToken ct = default)
    {
        var current = initialVisual;
        var history = new List<SpriteCoherenceVerdict>();
        var regenerations = 0;

        // 1. Análise obrigatória da sprite recém-gerada para a habilidade!
        var verdict = await evaluator.EvaluateSkillAsync(skill, current, rarity, isAnomaly, ct);
        history.Add(verdict);
        Interlocked.Increment(ref _totalAnalysesPerformed);

        // 2. Se não houver coerência, regenera a sprite da habilidade e reanalisa com a IA!
        while (!verdict.IsCoherent && regenerations < Math.Max(1, maxRegenerations))
        {
            regenerations++;
            Interlocked.Increment(ref _totalRegenerations);

            current = GameSpriteGenerator.RegenerateSkillVisual(
                skill, current, verdict, regenerations, rarity, isSignature, isAnomaly, extraSeed);

            // Sempre que uma nova sprite é gerada, a IA analisa novamente!
            verdict = await evaluator.EvaluateSkillAsync(skill, current, rarity, isAnomaly, ct);
            history.Add(verdict);
            Interlocked.Increment(ref _totalAnalysesPerformed);
        }

        // Garantia final determinística se ainda restar qualquer falha residual
        if (!verdict.IsCoherent)
        {
            var (repaired, _) = SkillVisualVerifier.VerifyAndRepair(skill, current, rarity, isSignature, isAnomaly, extraSeed);
            if (repaired is not null)
            {
                regenerations++;
                Interlocked.Increment(ref _totalRegenerations);
                current = repaired;
                verdict = await evaluator.EvaluateSkillAsync(skill, current, rarity, isAnomaly, ct);
                history.Add(verdict);
                Interlocked.Increment(ref _totalAnalysesPerformed);
            }
        }

        RecordAudit($"skill:{skill.Id}", SpriteDomain.Skill, skill.Name, regenerations == 0 && verdict.IsCoherent, regenerations, history.Count, verdict.Score, verdict.EvaluatedByLlm, current.Archetype.ToString(), verdict.Reasoning);

        return new SpriteAuditResult<SkillVisualBlueprint>(
            FinalBlueprint: current,
            WasRegenerated: regenerations > 0,
            RegenerationCount: regenerations,
            TotalAnalysesPerformed: history.Count,
            FinalVerdict: verdict,
            AuditHistory: history);
    }

    private static void RecordAudit(
        string subjectKey,
        SpriteDomain domain,
        string entityName,
        bool passedFirstTry,
        int regenCount,
        int totalAnalyses,
        double score,
        bool evaluatedByLlm,
        string finalArchetype,
        string summary)
    {
        Interlocked.Increment(ref _totalSpritesAudited);
        var entry = new SpriteAuditLogEntry(
            DateTimeOffset.UtcNow,
            subjectKey,
            domain,
            entityName,
            passedFirstTry,
            regenCount,
            totalAnalyses,
            score,
            evaluatedByLlm,
            finalArchetype,
            summary);

        RecentLogs.Enqueue(entry);
        while (RecentLogs.Count > MaxRecentLogs)
            RecentLogs.TryDequeue(out _);

        OnSpriteAudited?.Invoke(entry);
    }
}
