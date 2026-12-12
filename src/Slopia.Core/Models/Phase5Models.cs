using System.Text.Json.Serialization;
using Slopia.Core.Effects;

namespace Slopia.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum InstanceKind : byte
{
    Overworld = 0,
    Dungeon = 1,
    Raid = 2
}

public sealed record DungeonTierDefinition(
    int BracketMin,
    int BracketMax,
    string Id,
    string Name,
    BiomeType ThemeBiome,
    string BossName,
    char BossGlyph,
    string Lore);

public sealed record BossPhaseScript(
    int PhaseNumber,
    double HpThresholdFraction,
    string PhaseName,
    string TransitionNarration,
    string TelegraphSkillName,
    ElementType TelegraphElement,
    double TelegraphMultiplier,
    bool TelegraphInterruptible,
    SkillDefinition PhaseSignatureSkill);

public sealed class ActiveBossTelegraph
{
    public required string CasterId { get; init; }
    public required string CasterName { get; init; }
    public required string SkillName { get; init; }
    public ElementType Element { get; init; } = ElementType.Fire;
    public double DamageMultiplier { get; init; } = 2.4;
    public bool Interruptible { get; init; } = true;
    public int ChargeTicks { get; set; }
    public int MaxChargeTicks { get; init; } = 80; // 4.0s a 20 Hz
}

public sealed record ActiveTelegraphDto(
    string CasterId,
    string CasterName,
    string SkillName,
    ElementType Element,
    int ChargeTicks,
    int MaxChargeTicks,
    bool Interruptible);

public sealed record BossPhaseDto(
    string BossId,
    string BossName,
    int CurrentPhase,
    int TotalPhases,
    string PhaseName,
    string? TopThreatTargetId,
    string? TopThreatTargetName);

public sealed record InstanceSummaryDto(
    string InstanceId,
    InstanceKind Kind,
    string Name,
    int RecommendedLevelMin,
    int RecommendedLevelMax,
    int RemainingMonsters,
    bool BossDefeated,
    int PlayerCount,
    double DifficultyScale,
    string? RaidId = null);

public sealed record RaidProgressDto(
    string RaidId,
    string RaidName,
    int RecommendedLevel,
    int ClearsCount,
    int BestClearSeconds,
    string LastClearedUtc);

public sealed record RaidDefinition(
    string Id,
    string Name,
    int RecommendedLevel,
    int MinPlayersRecommended,
    int MaxPlayersRecommended,
    string BossName,
    char BossGlyph,
    string Lore,
    string MythicTheme,
    List<BossPhaseScript> Phases);

/// <summary>
/// Catálogo oficial das 10 faixas de Masmorras Temáticas (Lv 1-100) e das 4 Raids Endgame (Lv 40, 60, 80, 100).
/// </summary>
public static class EndgameCatalog
{
    public static readonly IReadOnlyList<DungeonTierDefinition> DungeonTiers =
    [
        new(1, 10, "dg_01_10", "Cripta da Floresta Musgosa", BiomeType.Forest, "Guardiao de Raizes", 'R', "Catacumbas tomadas por raizes ancestrais."),
        new(11, 20, "dg_11_20", "Fosso do Pantano Putrido", BiomeType.Swamp, "Matriarca do Lodo", 'M', "Galerias submersas de acido e nevoa toxica."),
        new(21, 30, "dg_21_30", "Templo das Dunas Calcinadas", BiomeType.Desert, "Colosso Solar", 'C', "Ruinas solares vigiadas por golens de obsidiana."),
        new(31, 40, "dg_31_40", "Cidadela da Geada Eterna", BiomeType.Tundra, "Soberano do Gelo", 'F', "Fortaleza congelada sob tempestades de neve."),
        new(41, 50, "dg_41_50", "Forja dos Ecos Vulcanicos", BiomeType.Volcano, "Ferreiro de Cinzas", 'L', "Forjas vulcanicas onde armas antigas ganharam vida."),
        new(51, 60, "dg_51_60", "Observatorio do Tempo Fraturado", BiomeType.ArcaneRuins, "Sentinela Cronica", 'T', "Torres arcanas onde os relogios giram ao contrario."),
        new(61, 70, "dg_61_70", "Cavernas do Abismo Carmesim", BiomeType.Volcano, "Draco de Magma", 'D', "Fendas vulcanicas profundas de calor extremo."),
        new(71, 80, "dg_71_80", "Catedral do Eclipse Silencioso", BiomeType.CorruptedAbyss, "Arcebispo do Veu", 'A', "Nave gotica envolta em escuridao primordial."),
        new(81, 90, "dg_81_90", "Pinaculo da Tempestade Arcana", BiomeType.ArcaneRuins, "Arquimago Estelar", 'W', "Espiral flutuante varrida por raios arcanos."),
        new(91, 100, "dg_91_100", "Camara do Genesis de Slopia", BiomeType.CorruptedAbyss, "Avatar do Caos Antigo", 'Z', "O coracao primordial onde o continente foi forjado.")
    ];

    public static readonly IReadOnlyList<RaidDefinition> Raids =
    [
        new(
            Id: "raid_cinzas_40",
            Name: "Cidadela das Cinzas",
            RecommendedLevel: 40,
            MinPlayersRecommended: 4,
            MaxPlayersRecommended: 8,
            BossName: "Ignis, o Soberano das Brasas",
            BossGlyph: 'I',
            Lore: "Fortaleza vulcanica onde o Soberano das Brasas incinera exercitos inteiros.",
            MythicTheme: "das Brasas Eternas",
            Phases:
            [
                new(1, 1.00, "Despertar Igneo", "Ignis ergue sua lamina flamejante! Mantenham o Aggro firme!", "Chuva de Cinzas", ElementType.Fire, 2.1, true,
                    new SkillDefinition
                    {
                        Id = "raid_ignis_p1", Name = "Chicote de Magma", Description = "Atinge o alvo de maior Aggro com queimadura.",
                        Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Fire, MpCost = 12,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.45, DamageType = DamageType.Physical, Element = ElementType.Fire },
                            new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.70, DurationTurns = 3, Potency = 0.08 }
                        ]
                    }),
                new(2, 0.65, "Furia da Fornalha", "FASE 2! As paredes da Cidadela derretem em chamas — preparem interrupcoes!", "CATACLISMO IGNEO", ElementType.Fire, 2.5, true,
                    new SkillDefinition
                    {
                        Id = "raid_ignis_p2", Name = "Erupcao Radial", Description = "Onda de calor em todo o grupo.",
                        Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Fire, MpCost = 18,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.20, DamageType = DamageType.Magical, Element = ElementType.Fire },
                            new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.55, DurationTurns = 2, Potency = 0.08 }
                        ]
                    }),
                new(3, 0.32, "Nucleo Supernova", "FASE FINAL! Ignis libera o nucleo solar — interrompam ou levantem Barreiras!", "SUPERNOVA DE CINZAS", ElementType.Fire, 2.9, true,
                    new SkillDefinition
                    {
                        Id = "raid_ignis_p3", Name = "Fenda Incandescente", Description = "Dano devastador com atraso de BTA.",
                        Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Fire, MpCost = 22,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.35, DamageType = DamageType.Magical, Element = ElementType.Fire },
                            new EffectOperation { Op = EffectOp.AtbShift, Delta = -180 }
                        ]
                    })
            ]),
        new(
            Id: "raid_crono_60",
            Name: "Abismo do Crono-Arquivista",
            RecommendedLevel: 60,
            MinPlayersRecommended: 4,
            MaxPlayersRecommended: 8,
            BossName: "Kronos-V, o Arquivista do Tempo",
            BossGlyph: 'K',
            Lore: "Biblioteca fora do tempo que manipula BTA e congela herois descuidados.",
            MythicTheme: "do Tempo Absoluto",
            Phases:
            [
                new(1, 1.00, "Engrenagens Arcanas", "Kronos-V acelera o fluxo temporal da sala!", "Colapso de Segundos", ElementType.Arcane, 2.2, true,
                    new SkillDefinition
                    {
                        Id = "raid_kronos_p1", Name = "Pulso Temporal", Description = "Aplica Lentidao e atrasa BTA.",
                        Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Arcane, MpCost = 14,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.45, DamageType = DamageType.Magical, Element = ElementType.Arcane },
                            new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.75, DurationTurns = 3, Potency = 0.40 }
                        ]
                    }),
                new(2, 0.65, "Paradoxo Coletivo", "FASE 2! O tempo se parte em dois — cuidado com o Stop em area!", "PARADOXO ETERNO", ElementType.Arcane, 2.6, true,
                    new SkillDefinition
                    {
                        Id = "raid_kronos_p2", Name = "Distorsao de BTA", Description = "Retarda todos os herois.",
                        Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Arcane, MpCost = 20,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.25, DamageType = DamageType.Magical, Element = ElementType.Arcane },
                            new EffectOperation { Op = EffectOp.AtbShift, Delta = -220 }
                        ]
                    }),
                new(3, 0.32, "Fim das Eras", "FASE FINAL! Kronos-V invoca o Fim das Eras — interrompam o Telegraph!", "APAGAO TEMPORAL", ElementType.Arcane, 3.0, true,
                    new SkillDefinition
                    {
                        Id = "raid_kronos_p3", Name = "Ruptura Cronica", Description = "Explosao arcana com silencio.",
                        Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Arcane, MpCost = 24,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.40, DamageType = DamageType.Magical, Element = ElementType.Arcane },
                            new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Silence, Chance = 0.50, DurationTurns = 2, Potency = 1.0 }
                        ]
                    })
            ]),
        new(
            Id: "raid_eclipse_80",
            Name: "Santuario do Eclipse Eterno",
            RecommendedLevel: 80,
            MinPlayersRecommended: 4,
            MaxPlayersRecommended: 8,
            BossName: "Nyxara, Rainha do Eclipse",
            BossGlyph: 'N',
            Lore: "Santuario onde luz e sombra colidem em maldicoes letais.",
            MythicTheme: "do Eclipse Soberano",
            Phases:
            [
                new(1, 1.00, "Crepusculo Profano", "Nyxara envolve o santuario em sombras drenantes!", "Lamento Sombrio", ElementType.Shadow, 2.3, true,
                    new SkillDefinition
                    {
                        Id = "raid_nyx_p1", Name = "Sifao do Eclipse", Description = "Drena vida do alvo principal.",
                        Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Shadow, MpCost = 16,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.50, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                            new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.35 }
                        ]
                    }),
                new(2, 0.65, "Eclipse Total", "FASE 2! O sol desaparece — Nyxara cega os invasores!", "NOITE ABSOLUTA", ElementType.Shadow, 2.7, true,
                    new SkillDefinition
                    {
                        Id = "raid_nyx_p2", Name = "Manto de Cegueira", Description = "Dano sombrio + Cegueira em area.",
                        Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Shadow, MpCost = 22,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.30, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                            new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Blind, Chance = 0.65, DurationTurns = 2, Potency = 0.35 }
                        ]
                    }),
                new(3, 0.32, "Colapso Astral", "FASE FINAL! Nyxara canaliza o Colapso Astral!", "EXTINCAO LUNAR", ElementType.Shadow, 3.1, true,
                    new SkillDefinition
                    {
                        Id = "raid_nyx_p3", Name = "Sentenca Sombria", Description = "Dano sombrio severo + veneno.",
                        Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Shadow, MpCost = 26,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.45, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                            new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Poison, Chance = 0.60, DurationTurns = 3, Potency = 0.08 }
                        ]
                    })
            ]),
        new(
            Id: "raid_devorador_100",
            Name: "Trono do Devorador de Mundos",
            RecommendedLevel: 100,
            MinPlayersRecommended: 4,
            MaxPlayersRecommended: 8,
            BossName: "Aetherion, o Devorador de Mundos",
            BossGlyph: 'Ω',
            Lore: "O desafio supremo de Slopia no Nivel 100 — apenas grupos coordenados sobrevivem.",
            MythicTheme: "da Convergencia Mitica",
            Phases:
            [
                new(1, 1.00, "Presenca Cosmica", "Aetherion desperta no Trono Primordial! Tanques, segurem o Aggro!", "Fenda Dimensional", ElementType.Arcane, 2.4, true,
                    new SkillDefinition
                    {
                        Id = "raid_aeth_p1", Name = "Impacto Cosmico", Description = "Golpe fisico devastador no lider de Aggro.",
                        Kind = SkillKind.Active, Target = SkillTarget.SingleEnemy, Element = ElementType.Arcane, MpCost = 18,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.60, DamageType = DamageType.Physical, Element = ElementType.Arcane },
                            new EffectOperation { Op = EffectOp.AtbShift, Delta = -200 }
                        ]
                    }),
                new(2, 0.65, "Tormenta Primordial", "FASE 2! O Trono racha em energia pura — interrompam o Cataclismo!", "CATACLISMO PRIMORDIAL", ElementType.Lightning, 2.8, true,
                    new SkillDefinition
                    {
                        Id = "raid_aeth_p2", Name = "Tempestade de Aether", Description = "Raios primordiais atingem toda a Raid.",
                        Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Lightning, MpCost = 24,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.35, DamageType = DamageType.Magical, Element = ElementType.Lightning },
                            new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Slow, Chance = 0.60, DurationTurns = 2, Potency = 0.40 }
                        ]
                    }),
                new(3, 0.32, "Juizo Final de Slopia", "FASE FINAL! Aetherion conjura o FIM DOS MUNDOS! Coordenem Interrupcoes e Escudos!", "FIM DOS MUNDOS", ElementType.Arcane, 3.2, true,
                    new SkillDefinition
                    {
                        Id = "raid_aeth_p3", Name = "Aniquilacao Estelar", Description = "Poder supremo em toda a Raid.",
                        Kind = SkillKind.Active, Target = SkillTarget.AllEnemies, Element = ElementType.Arcane, MpCost = 28,
                        Effects = [
                            new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.50, DamageType = DamageType.Magical, Element = ElementType.Arcane },
                            new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 0.65, DurationTurns = 3, Potency = 0.08 }
                        ]
                    })
            ])
    ];

    public static DungeonTierDefinition GetDungeonTierForLevel(int level)
    {
        var clamped = Math.Clamp(level, 1, 100);
        var idx = Math.Clamp((clamped - 1) / 10, 0, DungeonTiers.Count - 1);
        return DungeonTiers[idx];
    }

    public static RaidDefinition GetRaidRequired(string raidId) =>
        Raids.FirstOrDefault(r => r.Id.Equals(raidId, StringComparison.OrdinalIgnoreCase)) ?? Raids[0];
}
