using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Combat.ClassMechanics.Engines;

/// <summary>
/// 1. Guerreiro — Espadachim da Respiração:
/// M1: Cadência de Formas (I->V sem repetir skill libera Forma Final a 0 MP).
/// M2: Aparar & Marca Carmesim (contra-corte ao sofrer golpe em postura + execução ignora escudo).
/// </summary>
public sealed class GuerreiroMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "guerreiro";
    public string ResourceName => "Fôlego Total";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.Stage = 1; // Forma I
        state.Mode = "Forma I";
        state.FlagA = false; // Marca Carmesim ativa
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) =>
        state.FlagA ? 1.15 : 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.FlagA && owner.Hp > 0)
        {
            state.SecondaryCounter = Math.Max(0, state.SecondaryCounter - 1);
            if (state.SecondaryCounter == 0) state.FlagA = false;
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (skill is null)
            return;

        if (!string.Equals(state.LastSkillId, skill.Id, StringComparison.OrdinalIgnoreCase))
        {
            state.Stage = Math.Min(5, state.Stage + 1);
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
            state.Mode = $"Forma {state.Stage}";
        }
        else
        {
            state.Stage = 1;
            state.Mode = "Forma I";
        }
        state.LastSkillId = skill.Id;

        // Ao completar Forma V -> libera Forma Final com custo 0 MP e penetração de escudo!
        if (state.Stage >= 5 && state.Resource >= 5)
        {
            ctx.MpCostMultiplier = 0.0;
            ctx.IgnoreShields = true;
            ctx.DamageMultiplier *= 1.35;
            state.Resource = 0;
            state.Stage = 1;
            state.FlagA = true;
            state.SecondaryCounter = 2;
            state.Mode = "Marca Carmesim";
            log.Add($"[RESPIRAÇÃO TOTAL!] {owner.Name} encadeou a 5ª Forma (0 MP, ignora escudo) e despertou a Marca Carmesim!");
        }
        else if (state.FlagA)
        {
            ctx.BonusCritChance += 0.20;
            ctx.IgnoreShields = true;
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (wasCrit)
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (owner.IsDefending || state.Resource >= 2)
        {
            if (owner.IsDefending)
            {
                ctx.IncomingDamageMultiplier *= 0.65;
                ctx.CounterDamage = Math.Max(10, (int)Math.Round(owner.Derived.Atk * 0.75));
                ctx.CounterElement = ElementType.Fire;
                ctx.CounterLabel = "APARAR CARMESIM";
                state.Resource = Math.Min(MaxResource, state.Resource + 1);
            }
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.FlagA = true;
        state.SecondaryCounter = 2;
        owner.Atb = Math.Min(StatsCalculator.AtbMax, owner.Atb + 200);
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Marca Carmesim ATIVA" : $"Cadência {state.Stage}/5");
}

/// <summary>
/// 2. Ladino — Devorador de Técnicas:
/// M1: Predação Real (rouba habilidades ativas reais de monstros/inimigos para seu slot de técnica absorvida).
/// M2: Análise de Pontos Fracos & Fios Negros (acumula análise no alvo travando BTA e detonando venenos).
/// </summary>
public sealed class LadinoMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "ladino";
    public string ResourceName => "Essência Absorvida";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 0;
        state.Mode = "Análise Ativa";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (target is not null && state.TargetMeters.TryGetValue(target.Id, out var scan) && scan >= 2)
        {
            ctx.BonusCritChance += 0.25;
            ctx.IgnoreShields = true;
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;

        var scan = state.TargetMeters.GetValueOrDefault(target.Id) + 1;
        state.TargetMeters[target.Id] = scan;
        state.TrackedTargetId = target.Id;

        // Ao atingir 2 leituras de Análise -> Fios Negros atrasam o alvo e permitem Predação!
        if (scan == 2)
        {
            target.Atb = Math.Max(0, target.Atb - 180);
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
            log.Add($"[ANÁLISE DO SÁBIO] {owner.Name} mapeou {target.Name} (Fios Negros -180 BTA, defesas expostas)!");

            // Predação automática: absorve 1 skill ativa do alvo se ainda não possuir
            var stealable = target.Skills.FirstOrDefault(s => s.Kind == SkillKind.Active && !owner.Skills.Any(os => os.Id == $"pred_{s.Id}"));
            if (stealable is not null)
            {
                owner.Skills.Add(new SkillDefinition
                {
                    Id = $"pred_{stealable.Id}",
                    Name = $"[Predação] {stealable.Name}",
                    Description = $"Técnica absorvida de {target.Name}.",
                    Kind = SkillKind.Active,
                    Target = stealable.Target,
                    Element = stealable.Element,
                    MpCost = Math.Max(4, stealable.MpCost / 2),
                    Effects = [.. stealable.Effects],
                    Tags = ["predacao", .. stealable.Tags]
                });
                state.ActiveEntities.Add(stealable.Name);
                state.Mode = $"Absorvido: {stealable.Name}";
                log.Add($"[PREDAÇÃO!] {owner.Name} absorveu a técnica [{stealable.Name}] de {target.Name}!");
            }
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 2);
        owner.Mp = Math.Min(owner.MaxMp, owner.Mp + 15);
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, $"Técnicas roubadas: {state.ActiveEntities.Count}");
}

/// <summary>
/// 3. Mago Arcano — Arquimago das Eras:
/// M1: Supressão & Compressão de Mana (turnos econômicos comprimem Mana até 5 níveis para Super-Patamar perfurante).
/// M2: Selo Hexagonal (barreira reativa que absorve magia recebida e converte em MP + dissipa escudo inimigo).
/// </summary>
public sealed class MagoMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "mago";
    public string ResourceName => "Mana Comprimida";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.FlagA = true; // Selo Hexagonal pronto
        state.Mode = "Supressão";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        state.Mode = state.Resource >= 4 ? "Super-Patamar Pronto" : "Supressão";
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (skill is null) return;

        if (state.Resource >= 4 && skill.MpCost >= 10)
        {
            ctx.IgnoreShields = true;
            ctx.DamageMultiplier *= 1.40;
            state.Resource = 0;
            state.FlagA = true; // recarrega Selo Hexagonal
            state.Mode = "Super-Patamar";
            if (target is not null && target.ShieldHp > 0)
            {
                target.ShieldHp = 0;
                log.Add($"[FEITIÇO PERFURANTE!] {owner.Name} descarregou Mana Comprimida estilhaçando a barreira de {target.Name}!");
            }
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA && element != ElementType.Physical)
        {
            state.FlagA = false;
            ctx.IncomingDamageMultiplier *= 0.45;
            ctx.RestoreSelfMp = Math.Max(8, incomingDamage / 4);
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
            log.Add($"[SELO HEXAGONAL] {owner.Name} absorveu o feitiço de {attacker.Name} convertendo em +{ctx.RestoreSelfMp} MP!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.FlagA = true;
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Selo Hexagonal ATIVO" : "Recarregando Selo");
}

/// <summary>
/// 4. Clérigo — Arauto do Panteão:
/// M1: Roda do Panteão (acumula Devoção e alterna a divindade ativa: Sol -> Misericórdia -> Tempestade -> Égide -> Eclipse).
/// M2: Milagre da Misericórdia (ao atingir 4 Devoção, pode erguer 1 aliado caído ou purificar+curar o grupo).
/// </summary>
public sealed class ClerigoMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] PantheonOrder = ["Sol Invicto", "Misericórdia", "Tempestade", "Titã da Égide", "Juiz do Eclipse"];
    public string ClassId => "clerigo";
    public string ResourceName => "Devoção";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.Stage = 0;
        state.Mode = PantheonOrder[0];
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        if (state.Resource >= 4)
        {
            var fallenAlly = battle.Combatants.FirstOrDefault(c => c.Side == owner.Side && c.Id != owner.Id && !c.IsAlive && !c.IsSummon);
            if (fallenAlly is not null)
            {
                state.Resource = 0;
                fallenAlly.Hp = Math.Max(20, (int)Math.Round(fallenAlly.MaxHp * 0.35));
                fallenAlly.Atb = 400;
                log.Add($"[MILAGRE DA MISERICÓRDIA!] {owner.Name} consumiu Devoção e RESSUSCITOU {fallenAlly.Name} ({fallenAlly.Hp} HP)!");
            }
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (skill is null) return;
        state.Stage = (state.Stage + 1) % PantheonOrder.Length;
        state.Mode = PantheonOrder[state.Stage];
        state.Resource = Math.Min(MaxResource, state.Resource + 1);

        // Efeito passivo do Deus atual da Roda do Panteão
        switch (state.Stage)
        {
            case 0: // Sol
                ctx.DamageMultiplier *= 1.15;
                break;
            case 1: // Misericórdia
                var lowest = battle.Combatants.Where(c => c.Side == owner.Side && c.IsAlive).OrderBy(c => (double)c.Hp / Math.Max(1, c.MaxHp)).FirstOrDefault();
                if (lowest is not null) lowest.Hp = Math.Min(lowest.MaxHp, lowest.Hp + Math.Max(8, owner.Stats.Spr));
                break;
            case 2: // Tempestade
                ctx.BonusAtbAfterAction += 140;
                break;
            case 3: // Égide
                owner.ShieldHp += Math.Max(12, owner.Stats.Spr * 2);
                break;
            case 4: // Eclipse
                ctx.IgnoreShields = true;
                break;
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }
    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) { }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, $"Deus: {state.Mode}", state.Resource >= 4 ? "Milagre PRONTO" : "Roda do Panteão");
}

/// <summary>
/// 5. Guardião — Herói do Escudo:
/// M1: 4 Formas do Escudo (Aéreo -> Prisão -> Espelho -> Escudo da Ira) mudando a reação real ao ser atacado.
/// M2: Provocação Absoluta & Retaliação de Ira (atrai ameaça + ativa chamas negras abaixo de 45% HP).
/// </summary>
public sealed class GuardiaoMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] ShieldForms = ["Escudo Aéreo", "Prisão de Escudos", "Escudo Espelho", "Escudo da Ira"];
    public string ClassId => "guardiao";
    public string ResourceName => "Determinação";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2;
        state.Stage = 0;
        state.Mode = ShieldForms[0];
        owner.Threat += 120;
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (owner.MaxHp > 0 && (double)owner.Hp / owner.MaxHp <= 0.45)
        {
            state.Stage = 3;
            state.Mode = ShieldForms[3];
            state.FlagA = true;
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        state.Stage = (state.Stage + 1) % ShieldForms.Length;
        state.Mode = ShieldForms[state.Stage];
        owner.Threat += 50;
        if (state.Stage == 3)
            ctx.DamageMultiplier *= 1.30;
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        switch (state.Stage)
        {
            case 0: // Aéreo
                ctx.GrantSelfShield = Math.Max(14, owner.Stats.Vit * 2);
                break;
            case 1: // Prisão
                attacker.Atb = Math.Max(0, attacker.Atb - 200);
                log.Add($"[PRISÃO DE ESCUDOS] {owner.Name} aprisionou {attacker.Name} (-200 BTA)!");
                break;
            case 2: // Espelho
                ctx.CounterDamage = Math.Max(8, (int)Math.Round(incomingDamage * 0.40));
                ctx.CounterElement = ElementType.Arcane;
                ctx.CounterLabel = "ESCUDO ESPELHO";
                break;
            case 3: // Ira
                ctx.CounterDamage = Math.Max(14, (int)Math.Round(incomingDamage * 0.65));
                ctx.CounterElement = ElementType.Fire;
                ctx.CounterLabel = "CHAMAS DA IRA";
                break;
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) { }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Ira Desperta" : "Provocação Ativa");
}

/// <summary>
/// 6. Caçador — Caçador de Monstros:
/// M1: Quebra de Partes (acumula dano em partes do alvo até estilhaçar carapaça permanentemente).
/// M2: Companheiro de Caça & Armadilha Tática (falcão/felino flanqueia automaticamente ao completar 3 Foco).
/// </summary>
public sealed class CacadorMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "cacador";
    public string ResourceName => "Foco de Caça";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.Mode = "Rastreando Presa";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (target is not null && target.MarkedRemainingTurns > 0)
            ctx.BonusCritChance += 0.22;
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;

        var partHits = state.TargetMeters.GetValueOrDefault(target.Id) + (wasCrit ? 2 : 1);
        state.TargetMeters[target.Id] = partHits;
        state.Resource = Math.Min(MaxResource, state.Resource + 1);

        if (partHits >= 3 && target.ArmorBrokenTurns <= 0)
        {
            state.TargetMeters[target.Id] = 0;
            target.ArmorBrokenTurns = 4;
            target.ArmorBreakPercent = 0.35;
            target.MarkedRemainingTurns = Math.Max(target.MarkedRemainingTurns, 3);
            target.MarkedBonusDamage = Math.Max(target.MarkedBonusDamage, 0.22);
            state.Mode = "Carapaça Quebrada!";
            log.Add($"[QUEBRA DE PARTES!] {owner.Name} estilhaçou a carapaça de {target.Name} (-35% DEF e Marcado)!");
        }

        if (state.Resource >= 3 && target.IsAlive)
        {
            state.Resource -= 3;
            var petDmg = Math.Max(10, (int)Math.Round(owner.Derived.Atk * 0.60));
            target.Hp = Math.Max(0, target.Hp - petDmg);
            log.Add($"[COMPANHEIRO FIEL] O falcão de {owner.Name} mergulhou em {target.Name} (-{petDmg} HP)!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 2);
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Flanqueio a 3 Foco");
}

/// <summary>
/// 7. Necromante — Monarca das Sombras:
/// M1: Essência Sombria & Ergam-se! (marca inimigos feridos para extração e invoca soldado sombrio automático ao abater).
/// M2: Autoridade do Monarca (comanda sombras/invocações em ataque coordenado a cada turno).
/// </summary>
public sealed class NecromanteMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "necromante";
    public string ResourceName => "Essência Sombria";
    public int MaxResource => 6;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = Math.Min(MaxResource, 1 + owner.CapturedCompanions.Count(c => c.Mode == CaptureMode.Shadow));
        state.Mode = $"Exército: {owner.CapturedCompanions.Count(c => c.Mode == CaptureMode.Shadow)}";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        var summons = battle.Combatants.Where(c => c.Side == owner.Side && c.IsSummon && c.IsAlive).ToList();
        if (summons.Count > 0)
        {
            foreach (var s in summons)
                s.Atb = Math.Min(StatsCalculator.AtbMax, s.Atb + 120);
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (target is not null && !target.IsPlayer && !target.IsRaidBoss && target.CaptureMarkMode == CaptureMode.None)
        {
            target.CaptureMarkMode = CaptureMode.Shadow;
            target.CaptureMarkOwnerId = owner.Id;
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt > 0 && element == ElementType.Shadow)
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 2);
        state.SecondaryCounter++;
        state.Mode = $"Ergam-se! ({state.SecondaryCounter})";
        var existingSummons = battle.Combatants.Count(c => c.Side == owner.Side && c.OwnerId == owner.Id && c.IsSummon && c.IsAlive);
        if (existingSummons < 2)
        {
            var shadowStats = new PrimaryStats(
                Math.Max(8, owner.Stats.Mag),
                Math.Max(8, owner.Stats.Vit),
                Math.Max(8, owner.Stats.Mag),
                Math.Max(8, owner.Stats.Spr),
                Math.Max(10, owner.Stats.Dex),
                8);
            var derived = StatsCalculator.CalculateDerived(owner.Level, shadowStats);
            var hp = Math.Max(45, owner.MaxHp / 3);
            battle.Combatants.Add(new CombatantState
            {
                Id = $"shadow_{owner.Id}_{battle.Tick}_{state.SecondaryCounter}",
                Name = $"Sombra de {victim.Name}",
                Glyph = '&',
                IsSummon = true,
                OwnerId = owner.Id,
                SummonRemainingTurns = 4,
                Side = owner.Side,
                Level = owner.Level,
                Stats = shadowStats,
                Derived = derived,
                Hp = hp,
                MaxHp = hp,
                Mp = 30,
                MaxMp = 30,
                Atb = 500
            });
            log.Add($"[ERGAM-SE!] {owner.Name} ergueu a Sombra de {victim.Name} para lutar ao seu lado!");
        }
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, $"Sombras erguidas: {state.SecondaryCounter}");
}

/// <summary>
/// 8. Cronomante — Senhor do Tempo:
/// M1: Gravação Temporal (salva snapshot real de HP/MP a cada 2 turnos e rebobina automaticamente em dano letal/crítico!).
/// M2: Paradoxo de Eco (ao atingir 4 Areia Temporal, acelera o grupo e atrasa todos os inimigos).
/// </summary>
public sealed class CronomanteMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "cronomante";
    public string ResourceName => "Areia Temporal";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.SnapshotHp = owner.Hp;
        state.SnapshotMp = owner.Mp;
        state.FlagA = true; // Rebobinar emergencial disponível
        state.Mode = $"Âncora {owner.Hp} HP";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) =>
        1.0 + (state.Resource * 0.04);

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.SecondaryCounter++;
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        if (state.SecondaryCounter % 2 == 0)
        {
            state.SnapshotHp = Math.Max(state.SnapshotHp, owner.Hp);
            state.SnapshotMp = Math.Max(state.SnapshotMp, owner.Mp);
            state.Mode = $"Âncora {state.SnapshotHp} HP";
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.Resource >= 4)
        {
            state.Resource -= 4;
            ctx.BonusAtbAfterAction += 260;
            foreach (var foe in battle.Combatants.Where(c => c.Side != owner.Side && c.IsAlive))
                foe.Atb = Math.Max(0, foe.Atb - 180);
            log.Add($"[PARADOXO TEMPORAL] {owner.Name} distorceu o relógio (+260 BTA próprio, -180 BTA inimigo)!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA && owner.Hp - incomingDamage <= owner.MaxHp * 0.25 && state.SnapshotHp > owner.Hp)
        {
            state.FlagA = false;
            ctx.NegateHitCompletely = true;
            ctx.HealSelf = Math.Max(15, state.SnapshotHp - owner.Hp);
            state.Mode = "Tempo Rebobinado!";
            log.Add($"[REBOBINAR TEMPO!] {owner.Name} anulou o impacto voltando ao instante anterior (+{ctx.HealSelf} HP)!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.FlagA = true;
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Rebobinar PRONTO" : "Rebobinar usado");
}

/// <summary>
/// 9. Treinador de Bestas — Mestre Capturador:
/// M1: Vínculo Bestial & Rotação de Equipe (traz automaticamente sua besta líder capturada e alterna ataques sincronizados).
/// M2: Forma Alfa / Mega Evolução (ao acumular 4 Vínculo, desperta Forma Alfa fortalecendo dono e invocações).
/// </summary>
public sealed class TreinadorBestasMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "treinador_bestas";
    public string ResourceName => "Vínculo Bestial";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        var lead = owner.CapturedCompanions.FirstOrDefault(c => c.Mode == CaptureMode.Beast);
        state.Mode = lead is not null ? $"Parceiro: {lead.Name}" : "Orbe Pronto";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (target is not null && !target.IsPlayer && !target.IsRaidBoss && target.CaptureMarkMode == CaptureMode.None)
        {
            target.CaptureMarkMode = CaptureMode.Beast;
            target.CaptureMarkOwnerId = owner.Id;
        }
        if (state.FlagA)
            ctx.DamageMultiplier *= 1.25;
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        if (state.Resource >= 4 && !state.FlagA)
        {
            state.FlagA = true;
            state.Resource = 0;
            state.Mode = "Forma Alfa!";
            owner.ShieldHp += Math.Max(20, owner.MaxHp / 6);
            foreach (var ally in battle.Combatants.Where(c => c.Side == owner.Side && c.IsSummon && c.IsAlive))
            {
                ally.Hp = Math.Min(ally.MaxHp, ally.Hp + ally.MaxHp / 4);
                ally.Atb = Math.Min(StatsCalculator.AtbMax, ally.Atb + 250);
            }
            log.Add($"[MEGA VÍNCULO!] {owner.Name} atingiu a Forma Alfa, energizando toda a equipe bestial!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 2);
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Forma Alfa ATIVA" : $"Equipe: {owner.CapturedCompanions.Count}/6");
}
