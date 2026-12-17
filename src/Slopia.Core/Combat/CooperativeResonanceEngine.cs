using Slopia.Core.Effects;

namespace Slopia.Core.Combat;

public sealed record CooperativeResonanceReaction(
    string Name,
    string Description,
    ElementType Element,
    double BonusDamageMultiplier,
    int PartyHealPercent,
    int PartyShieldPercent,
    int EnemyAtbPenalty,
    int AllyAtbBonus,
    StatusEffectKind? InflictStatus,
    bool BreakEnemyArmor,
    string BannerFx);

/// <summary>
/// Matriz O(1) de Reações de Fenômeno para Ressonância Cooperativa Multiplayer (Double Tech).
/// Dispara automaticamente quando a Individualidade de um jogador interage com um fenômeno plantado por outro jogador.
/// </summary>
public static class CooperativeResonanceEngine
{
    private const int TagCount = 12;
    private static readonly CooperativeResonanceReaction[,] Matrix = BuildMatrix();

    public static CooperativeResonanceReaction Lookup(PhenomenonTag first, PhenomenonTag second)
    {
        var a = (int)first;
        var b = (int)second;
        if (a < 0 || a >= TagCount) a = 0;
        if (b < 0 || b >= TagCount) b = 0;
        return Matrix[a, b];
    }

    private static CooperativeResonanceReaction[,] BuildMatrix()
    {
        var m = new CooperativeResonanceReaction[TagCount, TagCount];

        // Preenche pares default determinísticos primeiro para garantir O(1) total sem nulos
        for (var i = 0; i < TagCount; i++)
        {
            for (var j = 0; j < TagCount; j++)
            {
                var ti = (PhenomenonTag)i;
                var tj = (PhenomenonTag)j;
                m[i, j] = ti == tj
                    ? new CooperativeResonanceReaction(
                        $"Sobrecarga de {ti}",
                        $"Dupla manifestação de {ti} amplifica o impacto e acelera ambos os aliados!",
                        MapTagElement(ti),
                        BonusDamageMultiplier: 1.15,
                        PartyHealPercent: 6,
                        PartyShieldPercent: 8,
                        EnemyAtbPenalty: 160,
                        AllyAtbBonus: 160,
                        InflictStatus: null,
                        BreakEnemyArmor: false,
                        BannerFx: "coop_resonance")
                    : new CooperativeResonanceReaction(
                        $"Convergência {ti}-{tj}",
                        $"Fusão cooperativa de {ti} com {tj} explode em onda sincronizada!",
                        MapTagElement(ti),
                        BonusDamageMultiplier: 1.25,
                        PartyHealPercent: 5,
                        PartyShieldPercent: 10,
                        EnemyAtbPenalty: 180,
                        AllyAtbBonus: 140,
                        InflictStatus: null,
                        BreakEnemyArmor: true,
                        BannerFx: "coop_resonance");
            }
        }

        // Reações assinatura simétricas memoráveis
        SetSymmetric(m, PhenomenonTag.Gravidade, PhenomenonTag.Corte, new(
            "Fenda Dimensional",
            "Gravidade dobra o espaço enquanto o Corte rasga a realidade ignorando armaduras!",
            ElementType.Arcane, 1.65, 0, 10, 220, 150, null, true, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Sangue, PhenomenonTag.Chama, new(
            "Combustão Hemática",
            "Chamas incendeiam o sangue marcado, detonando explosão ígnea e drenando vitalidade!",
            ElementType.Fire, 1.60, 14, 0, 120, 120, StatusEffectKind.Burn, false, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Tempo, PhenomenonTag.Espelho, new(
            "Paradoxo Infinito",
            "Reflexos temporais travam o inimigo no relógio enquanto aceleram toda a equipe!",
            ElementType.Arcane, 1.35, 0, 12, 340, 260, StatusEffectKind.Slow, false, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Sombra, PhenomenonTag.Trovao, new(
            "Eclipse Fulminante",
            "Relâmpagos cortam o véu sombrio atordoando o alvo e estilhaçando barreiras!",
            ElementType.Lightning, 1.58, 0, 0, 240, 180, StatusEffectKind.Stun, true, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Cristal, PhenomenonTag.Som, new(
            "Estilhaço Harmônico",
            "Ondas sonoras fazem os cristais vibrarem em ressonância, erguendo escudo coletivo e silenciando o inimigo!",
            ElementType.Ice, 1.42, 10, 18, 150, 140, StatusEffectKind.Silence, false, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Vazio, PhenomenonTag.Gravidade, new(
            "Singularidade Absoluta",
            "O Vazio colapsa sob gravidade extrema esmagando defesas e drenando ritmo inimigo!",
            ElementType.Shadow, 1.72, 0, 12, 280, 120, StatusEffectKind.Slow, true, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Veneno, PhenomenonTag.Chama, new(
            "Detonação Miasmática",
            "Nuvem tóxica entra em ignição violenta multiplicando queimadura e veneno!",
            ElementType.Poison, 1.62, 0, 0, 140, 130, StatusEffectKind.Burn, true, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Som, PhenomenonTag.Tempo, new(
            "Sinfonia Cronológica",
            "Compasso perfeito regenera toda a equipe e dispara avanço imediato de BTA!",
            ElementType.Holy, 1.25, 16, 14, 180, 280, StatusEffectKind.Haste, false, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Corte, PhenomenonTag.Sangue, new(
            "Dança Carmesim",
            "Cortes sincronizados abrem hemorragia profunda, curando aliados e quebrando a guarda!",
            ElementType.Physical, 1.55, 12, 0, 120, 180, null, true, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Espelho, PhenomenonTag.Cristal, new(
            "Prisma Refratado",
            "Luz aprisionada entre espelhos e cristais cega inimigos e protege toda a equipe!",
            ElementType.Ice, 1.38, 8, 22, 150, 140, StatusEffectKind.Blind, false, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Sombra, PhenomenonTag.Vazio, new(
            "Abismo Silencioso",
            "Sombras fundidas ao Vazio silenciam feitiços e corroem a armadura adversária!",
            ElementType.Shadow, 1.56, 0, 10, 220, 140, StatusEffectKind.Silence, true, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Trovao, PhenomenonTag.Corte, new(
            "Relâmpago Cortante",
            "Lâmina magnetizada dispara corte supersônico que quebra defesa e avança BTA!",
            ElementType.Lightning, 1.60, 0, 0, 200, 220, null, true, "coop_resonance"));

        SetSymmetric(m, PhenomenonTag.Veneno, PhenomenonTag.Sombra, new(
            "Praga do Eclipse",
            "Toxina espectral envenena profundamente e cega o inimigo sob o véu sombrio!",
            ElementType.Poison, 1.48, 8, 0, 160, 140, StatusEffectKind.Poison, false, "coop_resonance"));

        return m;
    }

    private static void SetSymmetric(
        CooperativeResonanceReaction[,] matrix,
        PhenomenonTag a,
        PhenomenonTag b,
        CooperativeResonanceReaction reaction)
    {
        matrix[(int)a, (int)b] = reaction;
        matrix[(int)b, (int)a] = reaction;
    }

    private static ElementType MapTagElement(PhenomenonTag tag) => tag switch
    {
        PhenomenonTag.Chama => ElementType.Fire,
        PhenomenonTag.Trovao => ElementType.Lightning,
        PhenomenonTag.Cristal or PhenomenonTag.Espelho => ElementType.Ice,
        PhenomenonTag.Sombra or PhenomenonTag.Sangue => ElementType.Shadow,
        PhenomenonTag.Veneno => ElementType.Poison,
        PhenomenonTag.Som => ElementType.Holy,
        PhenomenonTag.Corte => ElementType.Physical,
        _ => ElementType.Arcane
    };
}
