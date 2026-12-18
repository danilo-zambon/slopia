using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Server.AI;

namespace Slopia.Server.World;

/// <summary>
/// Bestiário expandido de Slopia com 102 espécies distintas (6 por bioma × 17 biomas selvagens/PvP),
/// incluindo variantes temáticas com sprites e cores próprias (Slime Ácido, Slime da Neve, Slime de Magma,
/// Slime Fúngico, Slime Prismático, Slime de Pétalas, Lobo Glacial, Aranha de Cristal/Magma, etc.).
/// </summary>
public sealed partial class WorldSimulation
{
    private readonly record struct BestiaryEntry(
        string Name,
        char Glyph,
        string ColorHex,
        double StrM,
        double VitM,
        double MagM,
        double SprM,
        double DexM,
        double LckM,
        string SkillId,
        string SkillName,
        string SkillDesc,
        SkillTarget Target,
        ElementType Element,
        EffectOp PrimaryOp,
        double Mult,
        StatusEffectKind? BonusStatus = null,
        bool IsAggressive = true,
        int AggroRadius = 5);

    private static readonly Dictionary<BiomeType, BestiaryEntry[]> BiomeBestiary = new()
    {
        [BiomeType.Plains] =
        [
            new("Goblin Errante", 'g', "#FF6655", 1.0, 0.9, 0.5, 0.5, 1.1, 0.8, "mon_golpe_sujo", "Golpe Sujo", "Corte oportunista que atrasa BTA.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.Damage, 1.20),
            new("Slime Acido", 's', "#66FF88", 0.8, 1.1, 0.9, 0.8, 0.8, 0.6, "mon_gosma_toxica", "Gosma Toxica", "Dispara gosma acida venenosa.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.12, StatusEffectKind.Poison),
            new("Cervo Luminoso", 'c', "#88EEFF", 0.85, 0.95, 0.8, 1.0, 1.2, 1.2, "mon_investida_luz", "Chifre Luminoso", "Investida defensiva de luz.", SkillTarget.SingleEnemy, ElementType.Holy, EffectOp.Damage, 1.15, IsAggressive: false, AggroRadius: 0),
            new("Javali das Planicies", 'j', "#CC8855", 1.15, 1.15, 0.4, 0.5, 0.95, 0.7, "mon_investida_javali", "Investida Brutal", "Arremetida que racha a armadura.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.ArmorBreak, 1.15),
            new("Morcego das Colinas", 'b', "#AA77CC", 0.85, 0.80, 0.8, 0.7, 1.30, 0.9, "mon_mordida_morcego", "Presas Vampiras", "Mordida veloz que drena Vida.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.Lifesteal, 1.14),
            new("Bandido das Estradas", 'B', "#DD8855", 1.05, 0.95, 0.5, 0.6, 1.20, 1.0, "mon_saque_rapido", "Corte de Estrada", "Golpe rapido com chance de sangramento.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.Damage, 1.22)
        ],

        [BiomeType.CherryBlossom] =
        [
            new("Slime de Petalas", 's', "#FF99CC", 0.75, 1.1, 1.0, 1.05, 0.9, 1.1, "mon_nevoa_petalas", "Brisa de Petalas", "Cura leve e rajada de petalas.", SkillTarget.SingleEnemy, ElementType.Arcane, EffectOp.Damage, 1.14, IsAggressive: false, AggroRadius: 0),
            new("Kitsune das Flores", 'r', "#FFB0DD", 0.85, 0.9, 1.35, 1.2, 1.3, 1.25, "mon_chama_kitsune", "Fogo-Fatuo Rosa", "Ilusao flamejante que queima Mana.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.ManaBurn, 1.20, StatusEffectKind.Burn),
            new("Samurai Espectral", 'D', "#FF77AA", 1.3, 1.05, 0.8, 0.9, 1.35, 1.0, "mon_iaijutsu_sakura", "Corte Sakura", "Corte fulminante com contra-postura.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.CounterStance, 1.25),
            new("Coruja das Cerejeiras", 'o', "#FFD0EE", 0.7, 0.85, 1.25, 1.15, 1.25, 1.1, "mon_pio_floral", "Canto Hipnotico", "Onda sonica que retarda inimigos.", SkillTarget.SingleEnemy, ElementType.Arcane, EffectOp.Damage, 1.16, StatusEffectKind.Slow, IsAggressive: false, AggroRadius: 0),
            new("Cervo Sakura", 'c', "#FFCCE5", 0.9, 1.0, 0.9, 1.1, 1.2, 1.2, "mon_bencao_flor", "Galope Floral", "Ergue escudo protetor natural.", SkillTarget.Self, ElementType.Holy, EffectOp.Shield, 1.45, IsAggressive: false, AggroRadius: 0),
            new("Serpente Rosada", 'n', "#EE6699", 1.0, 0.9, 1.05, 0.85, 1.35, 0.95, "mon_bote_sakura", "Bote Perfumado", "Golpe venenoso veloz.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.20, StatusEffectKind.Poison)
        ],

        [BiomeType.Forest] =
        [
            new("Lobo da Floresta", 'w', "#CCCCCC", 1.1, 0.9, 0.5, 0.6, 1.3, 0.9, "mon_mordida_veloz", "Mordida Veloz", "Ataque rapido que atrasa BTA.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.Damage, 1.25),
            new("Ent Jovem", 'E', "#55CC55", 1.05, 1.35, 0.7, 0.9, 0.6, 0.6, "mon_casca_dura", "Casca Reforcada", "Cria escudo natural e Barreira.", SkillTarget.Self, ElementType.Physical, EffectOp.Shield, 1.70, StatusEffectKind.Barrier, IsAggressive: false, AggroRadius: 0),
            new("Aranha das Copas", 'a', "#BB77FF", 0.95, 0.85, 1.0, 0.8, 1.25, 0.8, "mon_teia_veneno", "Teia Peconhenta", "Envenena e retarda o alvo.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.18, StatusEffectKind.Slow),
            new("Coruja Espectral", 'o', "#99EEFF", 0.65, 0.85, 1.25, 1.15, 1.2, 1.1, "mon_pio_arcano", "Pio Drenante", "Onda mistica que queima Mana.", SkillTarget.SingleEnemy, ElementType.Arcane, EffectOp.ManaBurn, 1.12, IsAggressive: false, AggroRadius: 0),
            new("Serpente Esmeralda", 'n', "#44DD66", 1.0, 0.85, 1.05, 0.8, 1.35, 0.9, "mon_bote_esmeralda", "Bote Esmeralda", "Injeta veneno e detona toxinas.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.StatusDetonate, 1.15, StatusEffectKind.Poison),
            new("Urso Pardo Alfa", 'U', "#B57A48", 1.35, 1.35, 0.4, 0.7, 0.85, 0.7, "mon_patada_urso", "Postura do Urso", "Golpe pesado com Contra-Postura.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.CounterStance, 1.28)
        ],

        [BiomeType.MushroomGrove] =
        [
            new("Slime Fungico", 's', "#CC66FF", 0.8, 1.2, 1.15, 1.0, 0.8, 0.85, "mon_esporo_slime", "Nuvem de Esporos", "Explosao fungica venenosa.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.20, StatusEffectKind.Poison),
            new("Miconide Guardiao", 'E', "#99EE77", 1.15, 1.4, 0.95, 1.0, 0.7, 0.75, "mon_esporo_sono", "Esporo Paralisante", "Golpe pesado que retarda o alvo.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.24, StatusEffectKind.Slow),
            new("Sapo de Esporos", 'f', "#AA77EE", 1.0, 1.15, 1.15, 0.95, 1.0, 0.85, "mon_detona_esporo", "Estouro Micelial", "Detona toxinas fungicas.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.StatusDetonate, 1.22, StatusEffectKind.Poison),
            new("Aranha Luminescente", 'a', "#55FFCC", 0.95, 0.9, 1.1, 0.95, 1.3, 0.95, "mon_teia_neon", "Teia Bioluminescente", "Cega e envenena o alvo.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.18, StatusEffectKind.Blind),
            new("Ent Fungico", 'E', "#88CC99", 1.1, 1.45, 0.85, 1.1, 0.65, 0.8, "mon_manto_micelio", "Manto de Micelio", "Ergue escudo refletor.", SkillTarget.Self, ElementType.Poison, EffectOp.ReflectShield, 1.20, IsAggressive: false, AggroRadius: 0),
            new("Vaga-Lume Gigante", 'b', "#CCFF66", 0.7, 0.85, 1.25, 1.15, 1.35, 1.2, "mon_claridade_esporo", "Clarao Esporal", "Raio luminoso defensivo.", SkillTarget.SingleEnemy, ElementType.Holy, EffectOp.Damage, 1.15, IsAggressive: false, AggroRadius: 0)
        ],

        [BiomeType.Swamp] =
        [
            new("Espectro do Pantano", 'S', "#AA77FF", 0.75, 0.9, 1.35, 1.1, 1.05, 0.8, "mon_toque_pantano", "Nevoa Toxica", "Envenena e corroe o alvo.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.22, StatusEffectKind.Poison),
            new("Hidra do Lodo", 'H', "#66DD77", 1.2, 1.3, 0.9, 0.9, 0.8, 0.7, "mon_cuspe_acido", "Cuspe Acido", "Acido corrosivo em area.", SkillTarget.AllEnemies, ElementType.Poison, EffectOp.Damage, 1.04, StatusEffectKind.Poison),
            new("Tartaruga de Musgo", 't', "#66CC88", 0.85, 1.45, 0.6, 1.1, 0.5, 0.9, "mon_carapaca", "Carapaca Antiga", "Ergue escudo refletor natural.", SkillTarget.Self, ElementType.Physical, EffectOp.ReflectShield, 1.25, IsAggressive: false, AggroRadius: 0),
            new("Sapo Gigante Venenoso", 'f', "#55EE66", 1.05, 1.20, 1.10, 0.9, 0.95, 0.8, "mon_lingua_toxica", "Detonacao Pantanosa", "Estoura toxinas acumuladas.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.StatusDetonate, 1.24, StatusEffectKind.Poison),
            new("Esqueleto Afogado", 'k', "#C8D8D8", 1.25, 0.95, 0.7, 0.7, 1.15, 0.8, "mon_lamina_ferrugem", "Corte Enferrujado", "Estilhaca a defesa inimiga.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.ArmorBreak, 1.22),
            new("Sanguessuga Abissal", 'n', "#993377", 0.9, 1.15, 1.15, 1.0, 0.95, 0.7, "mon_sifao_lodo", "Sifao Pantanoso", "Drena Vida e queima Mana.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.ManaBurn, 1.16)
        ],

        [BiomeType.Savanna] =
        [
            new("Leao Dourado Alfa", 'U', "#FFCC55", 1.35, 1.15, 0.6, 0.75, 1.3, 1.0, "mon_rugido_savana", "Garras do Rei", "Golpe multiplo veloz.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.CloneStrike, 1.26),
            new("Hiena Cacadora", 'w', "#DDAA66", 1.15, 0.95, 0.5, 0.6, 1.35, 1.1, "mon_mordida_matilha", "Marca da Matilha", "Marca a presa para amplificar dano.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.MarkTarget, 1.22),
            new("Cobra Real da Savana", 'n', "#EEBB33", 1.05, 0.9, 1.0, 0.85, 1.35, 0.95, "mon_veneno_real", "Bote da Naja", "Veneno potente de acao rapida.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.24, StatusEffectKind.Poison),
            new("Elefante Ancestral", 'G', "#C8B48C", 1.35, 1.55, 0.5, 0.9, 0.6, 0.8, "mon_pisao_savana", "Pisao Trovejante", "Racha armaduras.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.ArmorBreak, 1.28, IsAggressive: false, AggroRadius: 0),
            new("Lobo das Estepes", 'w', "#D4A05A", 1.2, 1.0, 0.6, 0.7, 1.35, 0.95, "mon_salto_estepe", "Salto das Estepes", "Ataque rapido de flanco.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.Damage, 1.24),
            new("Bandido Nomade", 'B', "#E59844", 1.15, 1.0, 0.7, 0.8, 1.3, 1.05, "mon_lanca_nomade", "Lanca Nomade", "Ataque perfurante certeiro.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.Execute, 1.25)
        ],

        [BiomeType.Jungle] =
        [
            new("Planta Carnivora Gigante", 'E', "#33EE66", 1.2, 1.35, 1.05, 0.95, 0.8, 0.75, "mon_mordida_cipo", "Devorar Cipo", "Mordida drenante venenosa.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Lifesteal, 1.24, StatusEffectKind.Poison),
            new("Jaguar Sombrio", 'U', "#55AA88", 1.3, 1.0, 0.7, 0.8, 1.45, 1.1, "mon_bote_jaguar", "Bote Silencioso", "Tres cortes fulminantes.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.CloneStrike, 1.28),
            new("Naja Esmeralda", 'n', "#22FF88", 1.05, 0.95, 1.15, 0.9, 1.35, 0.95, "mon_cuspe_naja", "Veneno Cegante", "Cega e envenena o alvo.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.22, StatusEffectKind.Blind),
            new("Aranha da Selva", 'a', "#66CC44", 1.1, 0.95, 1.0, 0.85, 1.35, 0.9, "mon_emboscada_teia", "Teia da Selva", "Prende e atrasa a barra BTA.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.22, StatusEffectKind.Slow),
            new("Ent da Selva", 'E', "#22BB55", 1.25, 1.45, 0.9, 1.05, 0.7, 0.75, "mon_raiz_esmagadora", "Raizes Ancestrais", "Golpe em area com lentidao.", SkillTarget.AllEnemies, ElementType.Poison, EffectOp.Damage, 1.12, StatusEffectKind.Slow),
            new("Slime Tropical", 's', "#44FFAA", 0.85, 1.2, 1.1, 1.0, 0.95, 0.9, "mon_gel_selva", "Gel Tropical", "Regenera escudo e aplica veneno.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.18, StatusEffectKind.Poison, IsAggressive: false, AggroRadius: 0)
        ],

        [BiomeType.Desert] =
        [
            new("Golem de Areia", 'G', "#EEBB66", 1.25, 1.35, 0.65, 0.9, 0.7, 0.6, "mon_tempestade_areia", "Tempestade de Areia", "Cega os inimigos com areia escaldante.", SkillTarget.AllEnemies, ElementType.Fire, EffectOp.Damage, 1.15, StatusEffectKind.Blind),
            new("Escorpiao Escarlate", 'e', "#FF7744", 1.2, 0.95, 0.8, 0.8, 1.25, 1.0, "mon_ferrao_solar", "Ferrao Solar", "Golpe rapido com veneno.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.28, StatusEffectKind.Poison),
            new("Espirito da Miragem", 'm', "#FFEE88", 0.7, 0.9, 1.3, 1.2, 1.1, 1.1, "mon_miragem_calor", "Vento das Dunas", "Vento arcano defensivo.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.Damage, 1.18, IsAggressive: false, AggroRadius: 0),
            new("Basilisco das Dunas", 'n', "#DDAA33", 1.20, 1.15, 1.0, 0.9, 1.15, 0.9, "mon_olhar_basilisco", "Olhar Petrificante", "Atordoa com veneno escaldante.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.Damage, 1.22, StatusEffectKind.Stun),
            new("Mumia do Farao", 'k', "#EEDDAA", 1.0, 1.25, 1.3, 1.15, 0.85, 0.85, "mon_maldicao_farao", "Maldicao das Dunas", "Queima Mana e ergue Escudo Refletor.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.ManaBurn, 1.20),
            new("Serpe da Tempestade", 'Q', "#FFCC44", 1.1, 1.0, 1.25, 1.0, 1.3, 1.0, "mon_raio_duna", "Relampago das Dunas", "Descarga eletrica que salta entre alvos.", SkillTarget.SingleEnemy, ElementType.Lightning, EffectOp.ChainBounce, 1.24)
        ],

        [BiomeType.CursedGraveyard] =
        [
            new("Vampiro Aristocrata", 'M', "#CC2255", 1.2, 1.1, 1.35, 1.15, 1.3, 1.05, "mon_mordida_carmesim", "Banquete Carmesim", "Drena grande quantidade de Vida.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.Lifesteal, 1.30),
            new("Esqueleto da Cripta", 'k', "#DDDDEE", 1.3, 1.0, 0.7, 0.75, 1.2, 0.85, "mon_lamina_ossea", "Lamina Ossea", "Quebra armadura do alvo.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.ArmorBreak, 1.26),
            new("Espectro da Lapide", 'S', "#9966FF", 0.8, 0.95, 1.4, 1.25, 1.15, 0.95, "mon_lamento_tumba", "Lamento da Tumba", "Silencia e queima Mana.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.ManaBurn, 1.22, StatusEffectKind.Silence),
            new("Morcego Sanguinario", 'b', "#DD3366", 1.0, 0.85, 1.0, 0.85, 1.45, 1.05, "mon_enxame_sangue", "Enxame Vampiro", "Golpes multiplos drenantes.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.CloneStrike, 1.22),
            new("Gargula da Tumba", 'y', "#8888AA", 1.2, 1.4, 0.9, 1.1, 0.95, 0.8, "mon_pele_marmore", "Marmore Amaldicoado", "Reflete dano recebido.", SkillTarget.Self, ElementType.Shadow, EffectOp.ReflectShield, 1.26),
            new("Lich Errante", 'k', "#AA44EE", 0.8, 1.05, 1.5, 1.3, 1.1, 1.0, "mon_chama_necrotica", "Chama Necrotica", "Dano sombrio em area.", SkillTarget.AllEnemies, ElementType.Shadow, EffectOp.Damage, 1.18, StatusEffectKind.Poison)
        ],

        [BiomeType.Tundra] =
        [
            new("Slime da Neve", 's', "#A8F0FF", 0.85, 1.25, 1.15, 1.1, 0.9, 0.9, "mon_gel_glacial", "Gosma Congelante", "Congela e retarda o alvo.", SkillTarget.SingleEnemy, ElementType.Ice, EffectOp.Damage, 1.20, StatusEffectKind.Slow),
            new("Lobo Glacial", 'w', "#CCE8FF", 1.25, 1.0, 0.75, 0.8, 1.4, 1.0, "mon_furia_matilha", "Bote da Matilha", "Tres golpes velozes congelantes.", SkillTarget.SingleEnemy, ElementType.Ice, EffectOp.CloneStrike, 1.26),
            new("Yeti Glacial", 'Y', "#AADDFF", 1.35, 1.3, 0.7, 0.9, 0.8, 0.7, "mon_avalanche", "Avalanche Branca", "Esmaga inimigos com gelo e Lentidao.", SkillTarget.AllEnemies, ElementType.Ice, EffectOp.Damage, 1.18, StatusEffectKind.Slow),
            new("Valquiria da Nevasca", 'V', "#88CCFF", 1.15, 1.0, 1.2, 1.1, 1.2, 0.95, "mon_lanca_gelo", "Lanca Glacial", "Golpe gelido perfurante em cadeia.", SkillTarget.SingleEnemy, ElementType.Ice, EffectOp.ChainBounce, 1.26),
            new("Raposa das Neves", 'r', "#E8F6FF", 0.85, 0.9, 1.1, 1.1, 1.35, 1.2, "mon_sopro_gelo", "Sopro Invernal", "Rajada fria defensiva.", SkillTarget.SingleEnemy, ElementType.Ice, EffectOp.Damage, 1.20, IsAggressive: false, AggroRadius: 0),
            new("Elemental de Geada", 'L', "#66EEFF", 0.8, 1.15, 1.4, 1.2, 1.0, 0.9, "mon_espelho_gelo", "Espelho de Geada", "Reflete dano e retarda atacantes.", SkillTarget.Self, ElementType.Ice, EffectOp.ReflectShield, 1.28)
        ],

        [BiomeType.FrozenPeaks] =
        [
            new("Slime da Nevasca", 's', "#66DDFF", 0.9, 1.3, 1.25, 1.15, 0.9, 0.95, "mon_cristal_neve", "Nucleo Gelado", "Explosao glacial em area.", SkillTarget.AllEnemies, ElementType.Ice, EffectOp.Damage, 1.16, StatusEffectKind.Slow),
            new("Aranha de Geada", 'a', "#99EEFF", 1.15, 1.0, 1.15, 0.95, 1.35, 1.0, "mon_teia_gelo", "Teia Congelante", "Atordoa com fios de gelo.", SkillTarget.SingleEnemy, ElementType.Ice, EffectOp.Damage, 1.26, StatusEffectKind.Stun),
            new("Dragao de Gelo", 'Q', "#77CCFF", 1.4, 1.35, 1.4, 1.15, 1.15, 1.0, "mon_sopro_boreal", "Sopro Boreal", "Tempestade glacial em area.", SkillTarget.AllEnemies, ElementType.Ice, EffectOp.Damage, 1.24, StatusEffectKind.Slow, AggroRadius: 6),
            new("Golem de Gelo", 'G', "#BBEEFF", 1.4, 1.55, 0.8, 1.05, 0.7, 0.75, "mon_muralha_gelo", "Impacto Permafrost", "Racha armadura e ergue escudo.", SkillTarget.SingleEnemy, ElementType.Ice, EffectOp.ArmorBreak, 1.30),
            new("Mamute Congelado", 'G', "#BBDDEE", 1.4, 1.55, 0.5, 0.9, 0.65, 0.7, "mon_pisao_mamute", "Pisao Glacial", "Esmaga o solo congelado.", SkillTarget.SingleEnemy, ElementType.Ice, EffectOp.ArmorBreak, 1.28, IsAggressive: false, AggroRadius: 0),
            new("Urso Polar Alfa", 'U', "#EEFAFF", 1.45, 1.35, 0.6, 0.85, 1.05, 0.9, "mon_furia_polar", "Patada Polar", "Golpe brutal com Contra-Postura.", SkillTarget.SingleEnemy, ElementType.Ice, EffectOp.CounterStance, 1.32)
        ],

        [BiomeType.CrystalCavern] =
        [
            new("Slime Prismatico", 's', "#66FFFF", 0.85, 1.25, 1.35, 1.2, 0.95, 1.15, "mon_pulso_prisma", "Pulso Prismatico", "Reflete dano e dispara raios.", SkillTarget.Self, ElementType.Arcane, EffectOp.ReflectShield, 1.28, IsAggressive: false, AggroRadius: 0),
            new("Aranha de Cristal", 'a', "#CC88FF", 1.15, 1.05, 1.25, 1.05, 1.4, 1.05, "mon_agulha_quartzo", "Agulhas de Quartzo", "Tres perfuracoes cristalinas.", SkillTarget.SingleEnemy, ElementType.Arcane, EffectOp.CloneStrike, 1.28),
            new("Golem de Quartzo", 'G', "#EE99FF", 1.35, 1.5, 1.1, 1.15, 0.75, 0.85, "mon_estilhaco_cristal", "Estilhaco de Quartzo", "Quebra armadura em area.", SkillTarget.AllEnemies, ElementType.Arcane, EffectOp.ArmorBreak, 1.22),
            new("Elemental de Cristal", 'L', "#77FFEE", 0.85, 1.15, 1.48, 1.3, 1.1, 1.0, "mon_feixe_prisma", "Raio Prismatico", "Descarga em cadeia entre alvos.", SkillTarget.SingleEnemy, ElementType.Lightning, EffectOp.ChainBounce, 1.30),
            new("Serpe Cristalina", 'Q', "#AA99FF", 1.25, 1.2, 1.35, 1.15, 1.25, 1.05, "mon_canto_cristal", "Ressonancia Arcana", "Queima Mana e silencia.", SkillTarget.SingleEnemy, ElementType.Arcane, EffectOp.ManaBurn, 1.28, StatusEffectKind.Silence),
            new("Sentinela de Ametista", 'R', "#DD66FF", 1.2, 1.3, 1.35, 1.2, 1.1, 1.0, "mon_escudo_ametista", "Egide de Ametista", "Reflete magia e contra-ataca.", SkillTarget.SingleEnemy, ElementType.Arcane, EffectOp.CounterStance, 1.28)
        ],

        [BiomeType.Volcano] =
        [
            new("Slime de Magma", 's', "#FF5522", 0.95, 1.3, 1.3, 1.0, 0.9, 0.85, "mon_bolha_magma", "Erupcao de Magma", "Incendeia e detona queimaduras.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.StatusDetonate, 1.28, StatusEffectKind.Burn, AggroRadius: 6),
            new("Aranha de Magma", 'a', "#FF6611", 1.2, 1.05, 1.25, 0.95, 1.35, 0.95, "mon_teia_brasa", "Teia Incandescente", "Queima e retarda o alvo.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.Damage, 1.28, StatusEffectKind.Burn, AggroRadius: 6),
            new("Salamandra de Magma", 'F', "#FF4422", 1.25, 1.15, 1.25, 1.0, 1.05, 0.85, "mon_jato_lava", "Jato de Magma", "Incendeia toda a equipe com lava.", SkillTarget.AllEnemies, ElementType.Fire, EffectOp.Damage, 1.22, StatusEffectKind.Burn, AggroRadius: 6),
            new("Colosso de Obsidiana", 'O', "#CC4422", 1.4, 1.45, 0.8, 1.0, 0.75, 0.75, "mon_martelo_vulcao", "Impacto Vulcanico", "Esmaga o alvo com chance de atordoamento.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.Damage, 1.38, StatusEffectKind.Stun),
            new("Dragao Jovem Igneo", 'Q', "#FF3311", 1.35, 1.3, 1.35, 1.05, 1.15, 1.0, "mon_sopro_draconico", "Sopro Incandescente", "Queima e detona chamas no alvo.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.StatusDetonate, 1.32, StatusEffectKind.Burn, AggroRadius: 6),
            new("Gargula Vulcanica", 'y', "#AA5544", 1.2, 1.35, 1.0, 1.1, 1.05, 0.85, "mon_asa_pedra", "Estilhacar Magma", "Quebra armadura e ergue escudo refletor.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.ArmorBreak, 1.26)
        ],

        [BiomeType.Ashlands] =
        [
            new("Fenix das Cinzas", 'b', "#FF8822", 1.05, 1.15, 1.48, 1.3, 1.35, 1.15, "mon_renascer_cinzas", "Tempestade da Fenix", "Chamas em area com Sobrecarga.", SkillTarget.AllEnemies, ElementType.Fire, EffectOp.Overdrive, 1.26, StatusEffectKind.Burn, AggroRadius: 6),
            new("Lobo das Cinzas", 'w', "#FF7744", 1.35, 1.05, 1.0, 0.9, 1.45, 1.05, "mon_mordida_cinzas", "Presas de Brasa", "Tres mordidas flamejantes.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.CloneStrike, 1.30, StatusEffectKind.Burn, AggroRadius: 6),
            new("Demonio das Cinzas", 'M', "#EE3344", 1.35, 1.1, 1.25, 0.95, 1.25, 0.9, "mon_pacto_cinzas", "Furia das Cinzas", "Pacto sangrento flamejante.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.BloodPact, 1.42, AggroRadius: 6),
            new("Cavaleiro das Cinzas", 'D', "#DD5533", 1.4, 1.3, 1.0, 1.05, 1.15, 0.95, "mon_corte_cinzas", "Lamina Incineradora", "Executa alvos feridos.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.Execute, 1.34, AggroRadius: 6),
            new("Esqueleto Carbonizado", 'k', "#CC7755", 1.25, 1.05, 1.15, 0.9, 1.2, 0.9, "mon_ossos_brasa", "Explosao de Cinzas", "Cega e queima inimigos.", SkillTarget.AllEnemies, ElementType.Fire, EffectOp.Damage, 1.20, StatusEffectKind.Blind),
            new("Elemental de Fogo", 'L', "#FF6600", 0.9, 1.15, 1.5, 1.25, 1.15, 0.95, "mon_nucleo_solar", "Supernova Local", "Detona queimaduras no alvo.", SkillTarget.SingleEnemy, ElementType.Fire, EffectOp.StatusDetonate, 1.32, StatusEffectKind.Burn, AggroRadius: 6)
        ],

        [BiomeType.ArcaneRuins] =
        [
            new("Sentinela Runica", 'R', "#CC88FF", 1.1, 1.2, 1.4, 1.25, 1.15, 0.95, "mon_feixe_runico", "Feixe Runico", "Descarga arcana que silencia.", SkillTarget.SingleEnemy, ElementType.Arcane, EffectOp.Damage, 1.35, StatusEffectKind.Silence, AggroRadius: 6),
            new("Arquimago Esquecido", 'W', "#AA66FF", 0.85, 1.0, 1.5, 1.3, 1.2, 1.0, "mon_espiral_astral", "Espiral Astral", "Relampagos arcanos em cadeia.", SkillTarget.SingleEnemy, ElementType.Lightning, EffectOp.ChainBounce, 1.34, AggroRadius: 6),
            new("Gargula Arcana", 'y', "#BB88EE", 1.15, 1.35, 1.25, 1.25, 1.1, 0.9, "mon_prisma_gargula", "Prisma Refletor", "Reflete 38% do dano recebido.", SkillTarget.Self, ElementType.Arcane, EffectOp.ReflectShield, 1.34),
            new("Lich das Reliquias", 'k', "#9955FF", 0.8, 1.1, 1.55, 1.35, 1.15, 1.05, "mon_colapso_lich", "Colapso de Mana", "Queima Mana e esmaga por Gravidade.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.ManaBurn, 1.32, AggroRadius: 6),
            new("Automato Estelar", 'L', "#77CCFF", 1.3, 1.35, 1.3, 1.15, 1.2, 0.95, "mon_sobrecarga_estelar", "Sobrecarga Estelar", "Entra em Sobrecarga e dispara raios.", SkillTarget.SingleEnemy, ElementType.Lightning, EffectOp.Overdrive, 1.32, AggroRadius: 6),
            new("Slime Arcano", 's', "#DD77FF", 0.9, 1.3, 1.45, 1.3, 1.0, 1.1, "mon_slime_runico", "Absorcao Runica", "Drena Mana e reflete feiticos.", SkillTarget.SingleEnemy, ElementType.Arcane, EffectOp.ManaBurn, 1.28)
        ],

        [BiomeType.CorruptedAbyss] =
        [
            new("Cavaleiro do Abismo", 'D', "#FF2266", 1.45, 1.3, 1.2, 1.15, 1.25, 1.0, "mon_corte_abissal", "Corte Abissal", "Lamina sombria que executa alvos feridos.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.Execute, 1.38, AggroRadius: 6),
            new("Devorador do Vazio", 'Z', "#DD33FF", 1.2, 1.25, 1.5, 1.35, 1.25, 1.05, "mon_fenda_vazio", "Fenda do Vazio", "Expansao sombria em area.", SkillTarget.AllEnemies, ElementType.Shadow, EffectOp.Damage, 1.32, AggroRadius: 6),
            new("Dragao do Eclipse", 'Q', "#CC1155", 1.45, 1.4, 1.45, 1.2, 1.2, 1.05, "mon_gravidade_eclipse", "Sopro do Eclipse", "Colapso Gravitacional em area.", SkillTarget.AllEnemies, ElementType.Shadow, EffectOp.GravityCrush, 1.36, StatusEffectKind.Burn, AggroRadius: 6),
            new("Lorde Demonio Menor", 'M', "#FF1144", 1.5, 1.25, 1.35, 1.15, 1.3, 1.0, "mon_sentenca_demonio", "Sentenca Demoniaca", "Pacto Sangrento que estilhaca defesas.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.BloodPact, 1.48, AggroRadius: 6),
            new("Aranha do Vazio", 'a', "#BB22EE", 1.25, 1.1, 1.35, 1.15, 1.45, 1.1, "mon_marca_vazio", "Teia do Vazio", "Marca a presa e detona maldicoes.", SkillTarget.SingleEnemy, ElementType.Poison, EffectOp.StatusDetonate, 1.34, StatusEffectKind.Poison, AggroRadius: 6),
            new("Vampiro Abissal", 'M', "#EE1177", 1.35, 1.2, 1.45, 1.25, 1.4, 1.1, "mon_eclipse_sangue", "Sifao do Eclipse", "Drena Vida e aplica sobrecarga sombria.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.Lifesteal, 1.38, AggroRadius: 6)
        ],

        [BiomeType.PvpFrontier] =
        [
            new("Corsario da Fronteira", 'B', "#FF4444", 1.3, 1.2, 1.0, 1.0, 1.25, 1.0, "mon_emboscada_pvp", "Corte da Fronteira", "Golpe feroz de corsario veterano.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.Damage, 1.35, AggroRadius: 6),
            new("Mercenario das Cinzas", 'B', "#EE6633", 1.35, 1.15, 0.85, 0.9, 1.3, 1.0, "mon_quebra_merc", "Golpe Mercenario", "Quebra armadura e prepara execucao.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.ArmorBreak, 1.32, AggroRadius: 6),
            new("Cacador Renegado", 'B', "#DD5566", 1.2, 1.05, 0.9, 0.95, 1.45, 1.1, "mon_marca_renegado", "Tiro Marcado", "Marca o alvo e dispara rajada dupla.", SkillTarget.SingleEnemy, ElementType.Physical, EffectOp.CloneStrike, 1.32, AggroRadius: 6),
            new("Cavaleiro Renegado", 'D', "#CC3344", 1.35, 1.35, 0.95, 1.05, 1.1, 0.95, "mon_postura_renegado", "Contra-Guarda Negra", "Ativa Contra-Postura e Escudo Refletor.", SkillTarget.Self, ElementType.Shadow, EffectOp.CounterStance, 1.25, AggroRadius: 6),
            new("Samurai Renegado", 'D', "#FF3355", 1.4, 1.15, 0.9, 0.95, 1.45, 1.1, "mon_lamina_renegada", "Corte Relampago", "Executa inimigos feridos.", SkillTarget.SingleEnemy, ElementType.Lightning, EffectOp.Execute, 1.36, AggroRadius: 6),
            new("Lobo Sombrio de Guerra", 'w', "#BB3344", 1.35, 1.15, 0.8, 0.85, 1.45, 1.05, "mon_presa_guerra", "Presas da Fronteira", "Tres mordidas implacaveis.", SkillTarget.SingleEnemy, ElementType.Shadow, EffectOp.CloneStrike, 1.30, AggroRadius: 6)
        ]
    };

    public static IReadOnlyDictionary<BiomeType, int> GetBestiarySpeciesCountByBiome() =>
        BiomeBestiary.ToDictionary(kv => kv.Key, kv => kv.Value.Length);

    public static int GetTotalBestiarySpeciesCount() =>
        BiomeBestiary.Values.SelectMany(list => list).Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();

    public static IReadOnlyList<(string Name, char Glyph, BiomeType Biome)> GetAllBestiarySpeciesForValidation() =>
        BiomeBestiary.SelectMany(kv => kv.Value.Select(e => (e.Name, e.Glyph, kv.Key))).ToList();

    private (string Name, char Glyph, string Color, int Level, PrimaryStats Stats, List<SkillDefinition> Skills, bool IsAggressive, int AggroRadius)
        RollMonsterForBiome(BiomeType biome, int? worldX = null, int? worldY = null, int z = 0)
    {
        var table = BiomeBestiary.TryGetValue(biome, out var found) ? found : BiomeBestiary[BiomeType.Plains];
        BestiaryEntry entry;

        if (worldX.HasValue && worldY.HasValue)
        {
            var hunt = Map.GetHuntZoneAt(worldX.Value, worldY.Value, z);
            if (hunt is { SpeciesNames.Count: > 0 })
            {
                var huntEntries = new List<BestiaryEntry>(hunt.SpeciesNames.Count);
                foreach (var spName in hunt.SpeciesNames)
                {
                    var matchIdx = Array.FindIndex(table, e => e.Name.Equals(spName, StringComparison.OrdinalIgnoreCase));
                    if (matchIdx >= 0)
                        huntEntries.Add(table[matchIdx]);
                }

                if (huntEntries.Count > 0)
                {
                    // Peso estilo Tibia por Hunt: criatura principal mais frequente, secundária intermediária, terceira mais rara!
                    var roll = _rng.NextDouble();
                    var pickedIdx = huntEntries.Count switch
                    {
                        1 => 0,
                        2 => roll < 0.62 ? 0 : 1,
                        _ => roll < 0.50 ? 0 : (roll < 0.82 ? 1 : 2)
                    };
                    entry = huntEntries[pickedIdx];
                }
                else
                {
                    entry = table[_rng.Next(table.Length)];
                }
            }
            else
            {
                entry = table[_rng.Next(table.Length)];
            }
        }
        else
        {
            entry = table[_rng.Next(table.Length)];
        }

        var (minLv, maxLv) = worldX.HasValue && worldY.HasValue
            ? Map.GetRecommendedLevelRange(worldX.Value, worldY.Value, biome, z)
            : Map.GetRecommendedLevelRange(Map.TownSpawn.X + 60, Map.TownSpawn.Y, biome, z);

        var lvl = _rng.Next(minLv, Math.Max(minLv + 1, maxLv + 1));
        // Balanceamento suave para criaturas iniciantes (Nv. 1..8) para jogadores recém-criados conseguirem derrotá-las!
        var earlyFactor = lvl <= 8 ? 0.56 + ((lvl - 1) * 0.06) : 1.0;
        var b = (3.5 + (lvl * 0.72)) * earlyFactor;
        var stats = new PrimaryStats(
            Math.Max(3, (int)Math.Round(b * entry.StrM)),
            Math.Max(3, (int)Math.Round(b * entry.VitM)),
            Math.Max(2, (int)Math.Round(b * entry.MagM)),
            Math.Max(2, (int)Math.Round(b * entry.SprM)),
            Math.Max(3, (int)Math.Round(b * entry.DexM)),
            Math.Max(2, (int)Math.Round(b * entry.LckM)));

        var skill = BuildMonsterSkill(entry, lvl);
        return (entry.Name, entry.Glyph, entry.ColorHex, lvl, stats, [skill], entry.IsAggressive, entry.AggroRadius);
    }

    private static SkillDefinition BuildMonsterSkill(BestiaryEntry entry, int lvl)
    {
        var isMagical = entry.Element is ElementType.Fire or ElementType.Ice or ElementType.Lightning or ElementType.Arcane or ElementType.Holy or ElementType.Shadow
                        && entry.MagM >= entry.StrM;
        var scaleStat = isMagical ? StatKind.Mag : (entry.DexM > entry.StrM ? StatKind.Dex : StatKind.Str);
        var dmgType = isMagical ? DamageType.Magical : DamageType.Physical;
        var mpCost = Math.Clamp(6 + (lvl / 4), 6, 26);

        var effects = new List<EffectOperation>();
        switch (entry.PrimaryOp)
        {
            case EffectOp.ArmorBreak:
                effects.Add(new EffectOperation { Op = EffectOp.ArmorBreak, ScalingStat = scaleStat, Multiplier = entry.Mult, Percent = 0.28, DurationTurns = 3, Element = entry.Element });
                break;
            case EffectOp.Lifesteal:
                effects.Add(new EffectOperation { Op = EffectOp.Damage, ScalingStat = scaleStat, Multiplier = entry.Mult, DamageType = dmgType, Element = entry.Element });
                effects.Add(new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.35 });
                break;
            case EffectOp.ManaBurn:
                effects.Add(new EffectOperation { Op = EffectOp.ManaBurn, ScalingStat = StatKind.Mag, Multiplier = entry.Mult, Amount = 14 + (lvl / 4), Element = entry.Element });
                break;
            case EffectOp.Shield:
                effects.Add(new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = entry.Mult, DurationTurns = 2, Element = entry.Element });
                break;
            case EffectOp.ReflectShield:
                effects.Add(new EffectOperation { Op = EffectOp.ReflectShield, ScalingStat = StatKind.Vit, Percent = 0.30, DurationTurns = 2, Element = entry.Element });
                break;
            case EffectOp.CounterStance:
                effects.Add(new EffectOperation { Op = EffectOp.Damage, ScalingStat = scaleStat, Multiplier = entry.Mult, DamageType = dmgType, Element = entry.Element });
                effects.Add(new EffectOperation { Op = EffectOp.CounterStance, ScalingStat = scaleStat, Multiplier = 0.95, DurationTurns = 2, Element = entry.Element });
                break;
            case EffectOp.StatusDetonate:
                effects.Add(new EffectOperation { Op = EffectOp.ApplyStatus, Status = entry.BonusStatus ?? StatusEffectKind.Poison, Chance = 0.70, DurationTurns = 3, Potency = 0.10 });
                effects.Add(new EffectOperation { Op = EffectOp.StatusDetonate, ScalingStat = scaleStat, Multiplier = entry.Mult, Element = entry.Element });
                break;
            case EffectOp.CloneStrike:
                effects.Add(new EffectOperation { Op = EffectOp.CloneStrike, ScalingStat = scaleStat, Multiplier = Math.Max(0.48, entry.Mult * 0.45), Count = 3, Element = entry.Element });
                break;
            case EffectOp.ChainBounce:
                effects.Add(new EffectOperation { Op = EffectOp.ChainBounce, ScalingStat = StatKind.Mag, Multiplier = Math.Max(0.55, entry.Mult * 0.52), Count = 3, DamageType = DamageType.Magical, Element = entry.Element });
                break;
            case EffectOp.MarkTarget:
                effects.Add(new EffectOperation { Op = EffectOp.MarkTarget, Potency = 0.28, DurationTurns = 3 });
                effects.Add(new EffectOperation { Op = EffectOp.Damage, ScalingStat = scaleStat, Multiplier = entry.Mult, DamageType = dmgType, Element = entry.Element });
                break;
            case EffectOp.Execute:
                effects.Add(new EffectOperation { Op = EffectOp.Execute, ScalingStat = scaleStat, Multiplier = entry.Mult, Percent = 0.35, Element = entry.Element });
                break;
            case EffectOp.BloodPact:
                effects.Add(new EffectOperation { Op = EffectOp.BloodPact, ScalingStat = scaleStat, Multiplier = entry.Mult, Percent = 0.10, Element = entry.Element });
                break;
            case EffectOp.Overdrive:
                effects.Add(new EffectOperation { Op = EffectOp.Damage, ScalingStat = scaleStat, Multiplier = entry.Mult, DamageType = dmgType, Element = entry.Element });
                effects.Add(new EffectOperation { Op = EffectOp.Overdrive, ScalingStat = scaleStat, Percent = 0.22, DurationTurns = 2 });
                break;
            case EffectOp.GravityCrush:
                effects.Add(new EffectOperation { Op = EffectOp.GravityCrush, Percent = 0.15 });
                break;
            default:
                effects.Add(new EffectOperation { Op = EffectOp.Damage, ScalingStat = scaleStat, Multiplier = entry.Mult, DamageType = dmgType, Element = entry.Element });
                break;
        }

        if (entry.BonusStatus is { } bonusStatus && entry.PrimaryOp != EffectOp.StatusDetonate)
        {
            effects.Add(new EffectOperation
            {
                Op = EffectOp.ApplyStatus,
                Status = bonusStatus,
                Chance = bonusStatus == StatusEffectKind.Stun ? 0.35 : 0.65,
                DurationTurns = bonusStatus == StatusEffectKind.Stun ? 1 : 2,
                Potency = 0.10
            });
        }

        return new SkillDefinition
        {
            Id = entry.SkillId,
            Name = entry.SkillName,
            Description = entry.SkillDesc,
            Kind = SkillKind.Active,
            Target = entry.Target,
            Element = entry.Element,
            MpCost = mpCost,
            Effects = effects
        };
    }

    private void SpawnMonsterAtPosLocked(GridPos pos, int z = 0)
    {
        var biome = Map.GetBiome(pos.X, pos.Y, z);
        if (biome == BiomeType.Town)
            return;

        var (name, glyph, color, level, stats, skills, isAggressive, aggroRadius) = RollMonsterForBiome(biome, pos.X, pos.Y, z);
        var levelBracket = Math.Max(1, ((level - 1) / 5) * 5 + 1);
        var templateKey = $"{biome}:{name}:lv{levelBracket}".ToLowerInvariant();
        var cachedSkills = _database.TryGetBestiarySkills(templateKey);
        if (cachedSkills is { Count: > 0 })
        {
            skills = [.. skills, .. cachedSkills];
        }
        else
        {
            _aiDispatcher?.TryEnqueue(
                new EnrichBestiaryJob(templateKey, name, biome, levelBracket),
                $"bestiary:{templateKey}");
        }

        var baseWeapon = level <= 6 ? Math.Max(1, level) : 3 + (int)(level * 0.95);
        var baseArmor = level <= 6 ? Math.Max(0, level / 2) : 1 + (int)(level * 0.55);
        var derived = StatsCalculator.CalculateDerived(level, stats, weaponAtk: baseWeapon, armorDef: baseArmor);
        if (level <= 8)
        {
            var hpScale = 0.52 + ((level - 1) * 0.065);
            derived = derived with { MaxHp = Math.Max(36, (int)Math.Round(derived.MaxHp * hpScale)) };
        }

        var fpRng = new Random(HashCode.Combine(pos.X, pos.Y, z, _monsterSeq, name));
        var (fpW, fpH) = DetermineMonsterFootprint(name, glyph, level, isDungeonBoss: false, isRaidBoss: false, isVillageChieftain: false, fpRng);

        var monster = new WorldMonster
        {
            Id = $"mon_{++_monsterSeq}",
            Name = name,
            Glyph = glyph,
            ColorHex = color,
            Level = level,
            Stats = stats,
            Derived = derived,
            Skills = skills,
            Hp = derived.MaxHp,
            Mp = derived.MaxMp,
            X = pos.X,
            Y = pos.Y,
            Z = z,
            HomeX = pos.X,
            HomeY = pos.Y,
            IsAggressive = isAggressive,
            AggroRadius = aggroRadius,
            TileFootprint = Math.Max(fpW, fpH),
            TileFootprintW = fpW,
            TileFootprintH = fpH
        };

        EnsureMonsterSpriteLocked(monster, biome);
        _monsters[monster.Id] = monster;
    }

    public static int DetermineMonsterTileFootprint(
        string name,
        char glyph,
        int level,
        bool isDungeonBoss,
        bool isRaidBoss,
        bool isVillageChieftain)
    {
        var (w, h) = DetermineMonsterFootprint(name, glyph, level, isDungeonBoss, isRaidBoss, isVillageChieftain, rng: null);
        return Math.Max(w, h);
    }

    /// <summary>
    /// Determina o porte em tiles (W×H, mínimo 1×1 e máximo 3×3: 1×1, 2×1, 1×2, 2×2, 3×2, 2×3, 3×3).
    /// Monstros maiores que 1×1 são mais raros (porém ainda encontrados regularmente em hunts e biomas!).
    /// </summary>
    public static (int W, int H) DetermineMonsterFootprint(
        string name,
        char glyph,
        int level,
        bool isDungeonBoss,
        bool isRaidBoss,
        bool isVillageChieftain,
        Random? rng = null)
    {
        var n = name.ToLowerInvariant();
        if (isRaidBoss && (!isDungeonBoss || glyph == 'Ω'))
            return n.Contains("serpente") || n.Contains("serpe") || n.Contains("dragao") || n.Contains("dragão") ? (3, 2) : (3, 3);
        if (isDungeonBoss || isVillageChieftain)
            return n.Contains("dragao") || n.Contains("dragão") || n.Contains("hidra") ? (3, 2) : (2, 2);

        var isColossal = glyph is 'Q' or 'H' or 'G' or 'O' or 'Y' or 'Z' ||
            n.Contains("dragao") || n.Contains("dragão") || n.Contains("hidra") ||
            n.Contains("golem") || n.Contains("colosso") || n.Contains("yeti") ||
            n.Contains("demonio") || n.Contains("demônio") || n.Contains("lorde") ||
            n.Contains("elefante") || n.Contains("mamute") || n.Contains("devorador") ||
            n.Contains("fenix") || n.Contains("fênix") || n.Contains("ent ") ||
            n.Contains("planta carnivora gigante") || n.Contains("urso polar alfa") ||
            n.Contains("leao dourado alfa") || n.Contains("urso pardo alfa");

        var isWideBeast = n.Contains("lobo") || n.Contains("leao") || n.Contains("leão") ||
            n.Contains("jaguar") || n.Contains("urso") || n.Contains("javali") ||
            n.Contains("serpente") || n.Contains("cobra") || n.Contains("basilisco") ||
            n.Contains("naja") || n.Contains("escorpiao") || n.Contains("salamandra") ||
            n.Contains("hiena") || n.Contains("serpe") || n.Contains("dragao") || n.Contains("dragão");

        var isTallCreature = n.Contains("ent") || n.Contains("golem") || n.Contains("colosso") ||
            n.Contains("yeti") || n.Contains("demonio") || n.Contains("demônio") ||
            n.Contains("gargula") || n.Contains("miconide") || n.Contains("planta") ||
            n.Contains("elemental") || n.Contains("lich") || n.Contains("valquiria");

        // Chamada determinística (sem rng, ex. testes/pré-cálculo de porte canônico)
        if (rng is null)
        {
            if (isColossal)
                return isWideBeast && !isTallCreature ? (2, 2) : (2, 2);
            return (1, 1);
        }

        var roll = rng.NextDouble();

        // Espécies colossais naturais: maioria 2×2, com variantes raras 3×2 / 2×3 / 3×3 (e raras jovens 2×1 / 1×2)
        if (isColossal)
        {
            if (roll < 0.08 && level >= 35) return (3, 3);
            if (roll < 0.22 && level >= 20) return isWideBeast ? (3, 2) : (2, 3);
            if (roll < 0.82) return (2, 2);
            return isWideBeast ? (2, 1) : (1, 2);
        }

        // Predadores/quadrúpedes alongados: ~74% 1×1, ~18% 2×1, ~6% 2×2, ~2% 3×2
        if (isWideBeast)
        {
            if (roll < 0.74) return (1, 1);
            if (roll < 0.92) return (2, 1);
            if (roll < 0.98) return (2, 2);
            return level >= 25 ? (3, 2) : (2, 1);
        }

        // Criaturas altas: ~76% 1×1, ~17% 1×2, ~5% 2×2, ~2% 2×3
        if (isTallCreature)
        {
            if (roll < 0.76) return (1, 1);
            if (roll < 0.93) return (1, 2);
            if (roll < 0.98) return (2, 2);
            return level >= 25 ? (2, 3) : (1, 2);
        }

        // Criaturas compactas: ~86% 1×1, com ~14% de espécimes maiores (2×1, 1×2 ou 2×2)
        if (roll < 0.86) return (1, 1);
        if (roll < 0.92) return (2, 1);
        if (roll < 0.97) return (1, 2);
        return (2, 2);
    }

    /// <summary>
    /// Spawn/despawn dinâmico estilo Minecraft ao redor dos jogadores explorando o mundo infinito:
    /// garante que qualquer bioma desbravado (inclusive em coordenadas negativas ou muito distantes)
    /// receba inimigos nativos daquele bioma!
    /// </summary>
    private void EnsureDynamicMonstersNearPlayersLocked()
    {
        foreach (var player in _players.Values)
        {
            if (player.IsDisconnected || player.InstanceId is not null)
                continue;

            var px = player.Record.X;
            var py = player.Record.Y;
            var pz = player.Record.Z;
            var searchRadius = pz == 0 ? 34 : 20;
            var nearbyCount = 0;
            foreach (var m in _monsters.Values)
            {
                if (m.InstanceId is null && m.Z == pz && m.Hp > 0 &&
                    Math.Abs(m.X - px) <= searchRadius && Math.Abs(m.Y - py) <= searchRadius)
                {
                    nearbyCount++;
                }
            }

            var targetLocalMonsters = pz == 0 ? 14 : 8;
            var toSpawn = Math.Min(4, targetLocalMonsters - nearbyCount);
            var minDist = pz == 0 ? 7 : 4;
            var maxDist = pz == 0 ? 32 : 16;
            for (var i = 0; i < toSpawn; i++)
            {
                var pos = Map.FindRandomWalkableNear(px, py, minDist: minDist, maxDist: maxDist, _rng, pz);
                if (pos.HasValue)
                {
                    SpawnMonsterAtPosLocked(pos.Value, pz);
                }
            }
        }

        // Mantém a memória sob controle limpando monstros ociosos muito distantes de todos os jogadores e fora do continente central
        var overworldCount = _monsters.Values.Count(m => m.InstanceId is null);
        if (overworldCount > 280 && _players.Count > 0)
        {
            var toRemove = new List<string>();
            foreach (var m in _monsters.Values)
            {
                if (m.InstanceId is not null || m.InBattleId is not null || m.WorldEventId is not null ||
                    m.WorldBossKey is not null || m.EnemyVillageId is not null || m.GuardedChestPos.HasValue)
                    continue;
                if (m.X >= 0 && m.X < Map.Width && m.Y >= 0 && m.Y < Map.Height)
                    continue;

                var nearAnyPlayer = _players.Values.Any(p =>
                    p.InstanceId is null &&
                    Math.Abs(p.Record.X - m.X) <= 85 &&
                    Math.Abs(p.Record.Y - m.Y) <= 85);

                if (!nearAnyPlayer)
                    toRemove.Add(m.Id);
            }

            foreach (var id in toRemove)
                _monsters.Remove(id);
        }
    }
}
