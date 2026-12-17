using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Combat.ClassMechanics.Engines;

/// <summary>10. Paladino — Templário da Aurora: Selos de Luz (3 selos -> Veredito) + Imposição de Mãos emergencial.</summary>
public sealed class PaladinoMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "paladino";
    public string ResourceName => "Selo de Luz";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.FlagA = true; // Imposição de Mãos disponível 1x por batalha
        state.Mode = "Selo Templário";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            var criticalAlly = battle.Combatants.FirstOrDefault(c => c.Side == owner.Side && c.IsAlive && (double)c.Hp / Math.Max(1, c.MaxHp) <= 0.30);
            if (criticalAlly is not null)
            {
                state.FlagA = false;
                var heal = Math.Max(30, (int)Math.Round(criticalAlly.MaxHp * 0.45));
                criticalAlly.Hp = Math.Min(criticalAlly.MaxHp, criticalAlly.Hp + heal);
                criticalAlly.Statuses.RemoveAll(s => s.Kind is StatusEffectKind.Poison or StatusEffectKind.Burn or StatusEffectKind.Slow or StatusEffectKind.Blind or StatusEffectKind.Silence);
                log.Add($"[IMPOSIÇÃO DE MÃOS!] {owner.Name} salvou {criticalAlly.Name} (+{heal} HP e purificação total)!");
            }
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng) { }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        var seals = state.TargetMeters.GetValueOrDefault(target.Id) + 1;
        state.TargetMeters[target.Id] = seals;
        state.Resource = Math.Min(MaxResource, state.Resource + 1);

        if (seals >= 3 && target.IsAlive)
        {
            state.TargetMeters[target.Id] = 0;
            var burst = Math.Max(18, (int)Math.Round((owner.Derived.Atk + owner.Stats.Spr) * 0.75));
            target.Hp = Math.Max(0, target.Hp - burst);
            foreach (var ally in battle.Combatants.Where(c => c.Side == owner.Side && c.IsAlive))
                ally.Hp = Math.Min(ally.MaxHp, ally.Hp + Math.Max(8, burst / 3));
            state.Mode = "Veredito Detonado!";
            log.Add($"[VEREDITO TEMPLÁRIO!] 3 Selos de Luz explodiram em {target.Name} (-{burst} HP) curando o grupo!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) { }
    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Imposição PRONTA" : "Imposição usada");
}

/// <summary>11. Monge — Mestre de Aura: Votos de Combate (troca HP por burst) + Aura Elástica (absorve e revida impacto).</summary>
public sealed class MongeMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "monge";
    public string ResourceName => "Fluxo de Aura";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2;
        state.FlagA = true; // Aura Elástica armada
        state.Mode = "Aura Elástica";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0 + (state.Resource * 0.04);
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) => state.FlagA = true;

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.Resource >= 4 && owner.Hp > owner.MaxHp * 0.25)
        {
            var sac = Math.Max(8, (int)Math.Round(owner.MaxHp * 0.08));
            owner.Hp = Math.Max(1, owner.Hp - sac);
            state.Resource = 0;
            ctx.DamageMultiplier *= 1.48;
            ctx.GuaranteedCrit = true;
            state.Mode = "Restrição Máxima!";
            log.Add($"[RESTRIÇÃO DE AURA!] {owner.Name} sacrificou {sac} HP para liberar impacto crítico absoluto!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt > 0) state.Resource = Math.Min(MaxResource, state.Resource + 1);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA && element == ElementType.Physical)
        {
            state.FlagA = false;
            ctx.IncomingDamageMultiplier *= 0.65;
            ctx.CounterDamage = Math.Max(10, (int)Math.Round(incomingDamage * 0.45));
            ctx.CounterElement = ElementType.Lightning;
            ctx.CounterLabel = "AURA ELÁSTICA";
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 2);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Elástica PRONTA" : "Fluxo Ativo");
}

/// <summary>12. Feiticeiro — Mestre de Domínios: Zona do Fulgor Negro (críticos entram em Zona) + Energia Reversa (cura quando ferido).</summary>
public sealed class FeiticeiroMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "feiticeiro";
    public string ResourceName => "Energia Maldita";
    public int MaxResource => 6;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2;
        state.Mode = "Fluxo Amaldiçoado";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => state.FlagA ? 1.12 : 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        // Energia Reversa automática: se HP < 55% e tem >=3 Energia Maldita, converte em cura + purificação
        if (state.Resource >= 3 && (double)owner.Hp / Math.Max(1, owner.MaxHp) < 0.55)
        {
            state.Resource -= 3;
            var heal = Math.Max(20, (int)Math.Round(owner.MaxHp * 0.22));
            owner.Hp = Math.Min(owner.MaxHp, owner.Hp + heal);
            owner.Statuses.RemoveAll(s => s.Kind is StatusEffectKind.Poison or StatusEffectKind.Burn);
            state.Mode = "Energia Reversa";
            log.Add($"[ENERGIA REVERSA!] {owner.Name} inverteu Energia Maldita em +{heal} HP!");
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            ctx.MpCostMultiplier *= 0.65;
            ctx.DamageMultiplier *= 1.22;
            ctx.BonusCritChance += 0.15;
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (wasCrit)
        {
            state.FlagA = true;
            state.SecondaryCounter++;
            state.Resource = Math.Min(MaxResource, state.Resource + 2);
            owner.Mp = Math.Min(owner.MaxMp, owner.Mp + 12);
            state.Mode = $"Zona Fulgor x{state.SecondaryCounter}";
            log.Add($"[FULGOR NEGRO!] {owner.Name} entrou em Zona (-35% MP, +2 Energia Maldita)!");
        }
        else if (damageDealt > 0)
        {
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) { }
    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Em ZONA" : "Energia Reversa (3+)");
}

/// <summary>13. Bardo — Maestro das Sinfonias: Compasso (Acorde -> Ponte -> Clímax) + Passe de Ritmo (transfere BTA ao grupo).</summary>
public sealed class BardoMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] Beats = ["Acorde", "Ponte", "Clímax"];
    public string ClassId => "bardo";
    public string ResourceName => "Ressonância";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.Stage = 0;
        state.Mode = Beats[0];
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        state.Stage = (state.Stage + 1) % 3;
        state.Mode = Beats[state.Stage];

        if (state.Stage == 2) // Clímax da Sinfonia!
        {
            foreach (var ally in battle.Combatants.Where(c => c.Side == owner.Side && c.IsAlive))
            {
                ally.Atb = Math.Min(StatsCalculator.AtbMax, ally.Atb + 180);
                ally.Hp = Math.Min(ally.MaxHp, ally.Hp + Math.Max(8, owner.Stats.Spr));
            }
            log.Add($"[CLÍMAX DA SINFONIA!] {owner.Name} acelerou toda a equipe (+180 BTA e cura harmônica)!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }
    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) { }
    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, $"Compasso: {state.Mode}", "Clímax +180 BTA Grupo");
}

/// <summary>14. Arqueiro — Forjador de Lâminas: Projeção de Arsenal (forja réplicas elementais) + Saraivada de Lâminas Automática.</summary>
public sealed class ArqueiroMechanicEngine : IClassMechanicEngine
{
    private static readonly ElementType[] ArsenalElements = [ElementType.Physical, ElementType.Fire, ElementType.Lightning, ElementType.Ice, ElementType.Holy];
    public string ClassId => "arqueiro";
    public string ResourceName => "Projeção";
    public int MaxResource => 6;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2;
        state.Stage = 0;
        state.Mode = "Lâmina Projetada";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 1);

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        state.Stage = (state.Stage + 1) % ArsenalElements.Length;
        state.Mode = $"Forja: {ArsenalElements[state.Stage]}";
        if (state.Resource >= 3)
            ctx.IgnoreShields = true;
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0 || !target.IsAlive) return;
        if (state.Resource >= 2)
        {
            state.Resource -= 2;
            var bladeDmg = Math.Max(8, (int)Math.Round(damageDealt * 0.30));
            target.Hp = Math.Max(0, target.Hp - bladeDmg);
            log.Add($"[FORJA DE LÂMINAS!] Espada projetada ({ArsenalElements[state.Stage]}) perfurou {target.Name} (-{bladeDmg} HP)!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 2);
    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Disparo extra a 2+ Projeção");
}

/// <summary>15. Assassino — Lâmina Maldita: Selo Letal (5 selos -> Execução) + Ocultação Sombria (evasão + reset BTA no abate).</summary>
public sealed class AssassinoMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "assassino";
    public string ResourceName => "Selo Letal";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.FlagA = true; // Ocultação inicial
        state.Mode = "Oculto nas Sombras";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => state.FlagA ? 1.15 : 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            state.FlagA = false;
            ctx.GuaranteedCrit = true;
            ctx.DamageMultiplier *= 1.25;
            state.Mode = "Emboscada!";
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        var marks = state.TargetMeters.GetValueOrDefault(target.Id) + (wasCrit ? 2 : 1);
        state.TargetMeters[target.Id] = marks;
        state.Resource = Math.Min(MaxResource, state.Resource + 1);

        if (marks >= 5 && target.IsAlive)
        {
            state.TargetMeters[target.Id] = 0;
            var exec = Math.Max(24, (int)Math.Round(target.MaxHp * (target.IsRaidBoss ? 0.05 : 0.16)));
            target.Hp = Math.Max(0, target.Hp - exec);
            log.Add($"[SELO DA MORTE!] 5 Selos Letais detonaram em {target.Name} causando -{exec} HP de execução!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            state.FlagA = false;
            ctx.NegateHitCompletely = true;
            log.Add($"[OCULTAÇÃO!] {owner.Name} desvaneceu nas sombras evitando completamente o golpe de {attacker.Name}!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.FlagA = true;
        owner.Atb = StatsCalculator.AtbMax;
        state.Mode = "Reset Sombrio!";
        log.Add($"[EXECUÇÃO DE UM CORTE!] {owner.Name} resetou 100% da barra BTA e reentrou em Ocultação!");
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "OCULTO (Crít. 100%)" : "Acumulando Selos");
}

/// <summary>16. Xamã — Voz dos Espíritos: 3 Totens Elementais (Trovão/Vida/Magma agem todo turno) + Fusão Oversoul.</summary>
public sealed class XamaMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] TotemPool = ["Totem de Trovão", "Totem da Vida", "Totem de Magma"];
    public string ClassId => "xama";
    public string ResourceName => "Espírito Ancestral";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.ActiveEntities.Add(TotemPool[0]);
        state.Mode = "1/3 Totens";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        var foe = battle.Combatants.FirstOrDefault(c => c.Side != owner.Side && c.IsAlive);
        foreach (var totem in state.ActiveEntities)
        {
            if (totem == "Totem da Vida")
            {
                foreach (var ally in battle.Combatants.Where(c => c.Side == owner.Side && c.IsAlive))
                    ally.Hp = Math.Min(ally.MaxHp, ally.Hp + Math.Max(8, owner.Stats.Spr));
            }
            else if (foe is not null && foe.IsAlive)
            {
                var td = Math.Max(8, owner.Stats.Mag);
                foe.Hp = Math.Max(0, foe.Hp - td);
            }
        }
        if (state.ActiveEntities.Count > 0)
            log.Add($"[TOTENS ELEMENTAIS] {state.ActiveEntities.Count} totem(ns) de {owner.Name} pulsar(am) na arena!");
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        if (state.ActiveEntities.Count < 3)
        {
            var nextTotem = TotemPool[state.ActiveEntities.Count];
            state.ActiveEntities.Add(nextTotem);
            state.Mode = $"{state.ActiveEntities.Count}/3 Totens";
            log.Add($"[TOTEM INVOCADO] {owner.Name} ergueu [{nextTotem}]!");
        }
        else if (state.Resource >= 4)
        {
            // Fusão Oversoul: consome os 3 totens para burst elemental massivo!
            state.ActiveEntities.Clear();
            state.Resource = 0;
            ctx.DamageMultiplier *= 1.50;
            state.Mode = "Fusão Oversoul!";
            log.Add($"[OVERSOUL!] {owner.Name} fundiu os 3 Totens Elementais em explosão ancestral!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }
    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) { }
    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, string.Join(", ", state.ActiveEntities));
}

/// <summary>17. Ilusionista — Tecelão de Miragens: Espelhos Duplos (absorvem golpes diretos estilhaçando) + Hipnose.</summary>
public sealed class IlusionistaMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "ilusionista";
    public string ResourceName => "Espelhos";
    public int MaxResource => 3;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2; // Começa com 2 Espelhos ilusórios
        state.Mode = "2 Espelhos Ativos";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.Resource < MaxResource)
        {
            state.Resource++;
            state.Mode = $"{state.Resource} Espelhos Ativos";
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng) { }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt > 0 && state.Resource >= 2 && !target.HasStatus(StatusEffectKind.Blind))
        {
            target.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Blind, RemainingTurns = 2, Potency = 0.35 });
            log.Add($"[HIPNOSE COMPLETA] Os espelhos de {owner.Name} cegaram {target.Name}!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.Resource > 0)
        {
            state.Resource--;
            ctx.NegateHitCompletely = true;
            ctx.CounterDamage = Math.Max(10, (int)Math.Round(incomingDamage * 0.45));
            ctx.CounterElement = ElementType.Arcane;
            ctx.CounterLabel = "ESPELHO ESTILHAÇADO";
            state.Mode = $"{state.Resource} Espelhos Ativos";
            log.Add($"[LABIRINTO DE ESPELHOS!] Um duplo ilusório de {owner.Name} absorveu o golpe e estilhaçou em {attacker.Name}!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = MaxResource;

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Espelho anula 1 golpe");
}

/// <summary>18. Ninja — Shinobi dos Selos: Combinação Mudra (2 selos -> Jutsu composto) + Técnica da Substituição (anula golpe letal).</summary>
public sealed class NinjaMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "ninja";
    public string ResourceName => "Selos de Chakra";
    public int MaxResource => 4;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.FlagA = true; // Substituição (Tronco) pronta
        state.Mode = "Substituição PRONTA";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.05;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (skill is null) return;
        var mudra = skill.Element.ToString();
        state.CardOrSealQueue.Enqueue(mudra);
        state.Resource = Math.Min(MaxResource, state.Resource + 1);

        if (state.CardOrSealQueue.Count >= 2)
        {
            var s1 = state.CardOrSealQueue.Dequeue();
            var s2 = state.CardOrSealQueue.Dequeue();
            ctx.DamageMultiplier *= 1.32;
            ctx.BonusAtbAfterAction += 180;
            state.Mode = $"Jutsu {s1}+{s2}!";
            log.Add($"[COMBINAÇÃO MUDRA!] {owner.Name} fundiu selos [{s1} + {s2}] disparando Jutsu Composto (+32% dano, +180 BTA)!");
        }
        else
        {
            state.Mode = $"Selo armado: {mudra}";
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA && incomingDamage >= owner.MaxHp * 0.15)
        {
            state.FlagA = false;
            ctx.NegateHitCompletely = true;
            ctx.CounterDamage = Math.Max(12, (int)Math.Round(owner.Derived.Atk * 0.70));
            ctx.CounterElement = ElementType.Shadow;
            ctx.CounterLabel = "SUBSTITUIÇÃO!";
            owner.Atb = Math.Min(StatsCalculator.AtbMax, owner.Atb + 250);
            state.Mode = "Substituição usada";
            log.Add($"[TÉCNICA DA SUBSTITUIÇÃO!] {owner.Name} virou tronco/fumaça anulando o ataque e contra-atacando (+250 BTA)!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.FlagA = true;

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Substituição ATIVA" : "Combinando Selos");
}
