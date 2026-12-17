using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Combat.ClassMechanics.Engines;

/// <summary>28. Duelista de Arcanos — Mestre do Baralho: Compra real de Cartas na Mão + Tributo de Invocação & Carta Armadilha Oculta.</summary>
public sealed class DuelistaArcanosMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] DeckCards = ["Força Espelho", "Cilindro Mágico", "Dragão Branco", "Mago das Trevas", "Pote da Ganância", "Colosso do Obelisco"];
    public string ClassId => "duelista_arcanos";
    public string ResourceName => "Cartas na Mão";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.CardOrSealQueue.Clear();
        DrawCard(state, rng);
        DrawCard(state, rng);
        state.FlagA = true; // Carta virada para baixo armada
        state.Mode = $"Mão: {string.Join(", ", state.CardOrSealQueue)}";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        var card = DrawCard(state, rng);
        if (card is not null)
            log.Add($"[COMPRA DE CARTA!] {owner.Name} sacou [{card}] ({state.Resource}/{MaxResource} cartas).");
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.CardOrSealQueue.Count >= 3)
        {
            // Paga Tributo de 2 cartas para Invocação/Combo Lendário!
            var t1 = state.CardOrSealQueue.Dequeue();
            var t2 = state.CardOrSealQueue.Dequeue();
            state.Resource = state.CardOrSealQueue.Count;
            ctx.DamageMultiplier *= 1.48;
            ctx.IgnoreShields = true;
            state.FlagA = true; // Planta nova Carta Armadilha virada para baixo
            state.Mode = $"Tributo ({t1}+{t2})!";
            log.Add($"[INVOCAÇÃO POR TRIBUTO!] {owner.Name} sacrificou [{t1}] e [{t2}] liberando golpe lendário e armando carta oculta!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            state.FlagA = false;
            ctx.IncomingDamageMultiplier *= 0.45;
            ctx.CounterDamage = Math.Max(14, (int)Math.Round(incomingDamage * 0.60));
            ctx.CounterElement = ElementType.Arcane;
            ctx.CounterLabel = "CARTA ARMADILHA!";
            log.Add($"[VOCÊ ATIVOU MINHA CARTA ARMADILHA!] {owner.Name} revelou Cilindro Mágico devolvendo dano em {attacker.Name}!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        DrawCard(state, rng);

    private string? DrawCard(ClassRuntimeState state, Random rng)
    {
        if (state.CardOrSealQueue.Count >= MaxResource) return null;
        var card = DeckCards[rng.Next(DeckCards.Length)];
        state.CardOrSealQueue.Enqueue(card);
        state.Resource = state.CardOrSealQueue.Count;
        state.Mode = $"Topo: {card}";
        return card;
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Armadilha Oculta ATIVA" : "Comprando cartas");
}

/// <summary>29. Bruxo Caçador — Caçador dos Sinais: Rotação dos 5 Sinais Rúnicos (Quen/Igni/Aard/Yrden/Axii) + Toxicidade de Elixires.</summary>
public sealed class BruxoRunicoMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] Signs = ["Quen", "Igni", "Aard", "Yrden", "Axii"];
    public string ClassId => "bruxo_runico";
    public string ResourceName => "Vigor Rúnico";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 3;
        state.Stage = 0; // Quen inicial!
        state.SecondaryCounter = 20; // Toxicidade (0..100)
        owner.ShieldHp += Math.Max(20, owner.MaxHp / 7);
        state.Mode = "Sinal: Quen | Tox 20%";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        state.SecondaryCounter = Math.Max(0, state.SecondaryCounter - 10);
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        state.Stage = (state.Stage + 1) % Signs.Length;
        state.SecondaryCounter = Math.Min(100, state.SecondaryCounter + 15);
        ctx.DamageMultiplier *= 1.0 + (state.SecondaryCounter * 0.003); // Elixir amplifica dano com toxicidade!
        var sign = Signs[state.Stage];
        state.Mode = $"Sinal: {sign} | Tox {state.SecondaryCounter}%";

        if (target is not null && target.IsAlive)
        {
            switch (state.Stage)
            {
                case 0: // Quen
                    owner.ShieldHp += Math.Max(18, owner.Stats.Spr * 2);
                    break;
                case 1: // Igni
                    target.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Burn, RemainingTurns = 2, Potency = 0.12 });
                    break;
                case 2: // Aard
                    target.Atb = Math.Max(0, target.Atb - 180);
                    break;
                case 3: // Yrden
                    target.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Slow, RemainingTurns = 2, Potency = 0.40 });
                    break;
                case 4: // Axii
                    target.ArmorBrokenTurns = Math.Max(target.ArmorBrokenTurns, 2);
                    target.ArmorBreakPercent = Math.Max(target.ArmorBreakPercent, 0.25);
                    break;
            }
            log.Add($"[SINAL {sign.ToUpperInvariant()}!] {owner.Name} teceu sinal rúnico em {target.Name}!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.Stage == 0 && owner.ShieldHp > 0) // Quen explode ao quebrar!
        {
            ctx.CounterDamage = Math.Max(10, owner.Stats.Mag);
            ctx.CounterElement = ElementType.Lightning;
            ctx.CounterLabel = "QUEN EXPLOSIVO";
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.SecondaryCounter = Math.Max(0, state.SecondaryCounter - 25);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, $"Toxicidade {state.SecondaryCounter}%");
}

/// <summary>30. Andarilho do Vazio — Cavaleiro das Almas: Receptáculo de Alma (0-100 -> Focar Cura OU Feitiço do Abismo).</summary>
public sealed class AndarilhoVazioMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "andarilho_vazio";
    public string ResourceName => "Alma";
    public int MaxResource => 99;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 33;
        state.Mode = "Receptáculo 33/99";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        // Focar Alma: se HP < 50% e tem >= 33 Alma, consome 33 Alma para curar 25% HP!
        if (state.Resource >= 33 && (double)owner.Hp / Math.Max(1, owner.MaxHp) < 0.50)
        {
            state.Resource -= 33;
            var heal = Math.Max(22, (int)Math.Round(owner.MaxHp * 0.25));
            owner.Hp = Math.Min(owner.MaxHp, owner.Hp + heal);
            state.Mode = "Focar Alma!";
            log.Add($"[FOCAR ALMA!] {owner.Name} consumiu 33 Alma para restaurar +{heal} HP!");
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        // Se tem >= 66 Alma e vida saudável -> explode Feitiço do Abismo grátis de MP!
        if (state.Resource >= 66 && (double)owner.Hp / Math.Max(1, owner.MaxHp) >= 0.50)
        {
            state.Resource -= 33;
            ctx.MpCostMultiplier = 0.0;
            ctx.DamageMultiplier *= 1.42;
            state.FlagA = true; // Mergulho Sombrio: invulnerabilidade breve no próximo hit!
            state.Mode = "Mergulho Sombrio!";
            log.Add($"[FEITIÇO DO ABISMO!] {owner.Name} gastou 33 Alma em descarga sombria (+42% dano e invulnerabilidade)!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt > 0)
        {
            state.Resource = Math.Min(MaxResource, state.Resource + 22);
            state.Mode = $"Receptáculo {state.Resource}/99";
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            state.FlagA = false;
            ctx.NegateHitCompletely = true;
            log.Add($"[MERGULHO SOMBRIO!] {owner.Name} atravessou o ataque de {attacker.Name} sem sofrer dano!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 33);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Mergulho ATIVO" : "33 Alma = Foco/Abismo");
}

/// <summary>31. Juramentado das Cinzas — Cavaleiro das Cinzas: Barra de Quebra de Postura (Stagger -> Visceral) + Frasco Carmesim (3 cargas).</summary>
public sealed class CacadorCinzasMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "cacador_cinzas";
    public string ResourceName => "Frasco Carmesim";
    public int MaxResource => 3;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 3; // 3 Frascos Carmesim por batalha
        state.Mode = "Postura Pronta";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.Resource > 0 && (double)owner.Hp / Math.Max(1, owner.MaxHp) <= 0.40)
        {
            state.Resource--;
            var heal = Math.Max(30, (int)Math.Round(owner.MaxHp * 0.38));
            owner.Hp = Math.Min(owner.MaxHp, owner.Hp + heal);
            log.Add($"[FRASCO CARMESIM!] {owner.Name} bebeu um Frasco restaurando +{heal} HP ({state.Resource}/3 restantes)!");
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (target is not null && state.TargetMeters.TryGetValue(target.Id, out var posture) && posture >= 100)
        {
            state.TargetMeters[target.Id] = 0;
            ctx.GuaranteedCrit = true;
            ctx.IgnoreShields = true;
            ctx.DamageMultiplier *= 1.75;
            state.Mode = "GOLPE VISCERAL!";
            log.Add($"[GOLPE VISCERAL!] {owner.Name} executou ataque crítico devastador em {target.Name} com postura quebrada!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0 || !target.IsAlive) return;
        var posture = Math.Min(100, state.TargetMeters.GetValueOrDefault(target.Id) + (wasCrit ? 45 : 30));
        state.TargetMeters[target.Id] = posture;
        state.Mode = $"Postura Alvo {posture}%";
        if (posture >= 100)
        {
            target.Statuses.Add(new ActiveStatusEffect { Kind = StatusEffectKind.Stun, RemainingTurns = 1, Potency = 1.0 });
            target.ArmorBrokenTurns = Math.Max(target.ArmorBrokenTurns, 2);
            target.ArmorBreakPercent = Math.Max(target.ArmorBreakPercent, 0.35);
            log.Add($"[QUEBRA DE POSTURA!] {target.Name} cambaleou — janela de Golpe Visceral aberta!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (owner.IsDefending)
        {
            state.TargetMeters[attacker.Id] = 100;
            ctx.IncomingDamageMultiplier *= 0.40;
            log.Add($"[APARAR PERFEITO!] {owner.Name} quebrou instantaneamente a postura de {attacker.Name}!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 1);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Stagger 100% -> Visceral");
}

/// <summary>32. Lâmina Aérea — Vanguarda de Gancho: Pressão de Gás (loops acrobáticos de BTA + recarga) + Corte na Nuca (anti-gigantes).</summary>
public sealed class LancaAereaMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "lanca_aerea";
    public string ResourceName => "Pressão de Gás";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 100;
        state.Mode = "Gás 100% (Voo)";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) =>
        state.Resource >= 25 ? 1.28 : 0.85;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.Resource < 25)
        {
            state.Resource = 100;
            state.Mode = "Cilindro Recarregado!";
            log.Add($"[RECARGA DE GÁS] {owner.Name} trocou os cilindros de pressão (100% Gás)!");
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.Resource >= 25)
        {
            state.Resource -= 25;
            ctx.BonusAtbAfterAction += 220;
            state.Mode = $"Manobra ({state.Resource}% Gás)";
        }

        if (target is not null && (target.IsRaidBoss || target.MaxHp >= owner.MaxHp * 2))
        {
            ctx.DamageMultiplier *= 1.38;
            ctx.IgnoreShields = true;
            log.Add($"[CORTE NA NUCA!] {owner.Name} mirou o ponto vital do gigante {target.Name} (+38% dano perfurante)!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }
    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = 100;

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "+38% vs Gigantes/Boss");
}

/// <summary>33. Artífice Tecnomágico — Engenheiro Hextec: Até 2 Torres Automatizadas (Canhão/Choque disparam todo turno) + Sobrecarga.</summary>
public sealed class EngenheiroArcanoMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "engenheiro_arcano";
    public string ResourceName => "Carga Hextec";
    public int MaxResource => 6;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2;
        state.ActiveEntities.Add("Torre Canhão");
        state.Mode = "1/2 Torres";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        var foe = battle.Combatants.FirstOrDefault(c => c.Side != owner.Side && c.IsAlive);
        if (foe is null || state.ActiveEntities.Count == 0) return;

        var totalTurretDmg = 0;
        foreach (var turret in state.ActiveEntities)
        {
            var shot = Math.Max(10, (int)Math.Round(owner.Derived.Matk * 0.42));
            foe.Hp = Math.Max(0, foe.Hp - shot);
            totalTurretDmg += shot;
            if (turret == "Torre de Choque")
                foe.Atb = Math.Max(0, foe.Atb - 90);
        }
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        log.Add($"[TORRES HEXTEC] {state.ActiveEntities.Count} torre(s) dispararam em {foe.Name} (-{totalTurretDmg} HP)!");
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.ActiveEntities.Count < 2)
        {
            state.ActiveEntities.Add("Torre de Choque");
            state.Mode = "2/2 Torres Ativas";
            log.Add($"[IMPLANTAÇÃO!] {owner.Name} instalou uma [Torre de Choque] automatizada!");
        }
        else if (state.Resource >= 4)
        {
            state.Resource -= 4;
            ctx.DamageMultiplier *= 1.45;
            owner.ShieldHp += Math.Max(20, owner.Stats.Mag * 2);
            state.Mode = "Sobrecarga Orbital!";
            log.Add($"[SOBRECARGA HEXTEC!] As torres de {owner.Name} dispararam Canhão Orbital (+45% dano e Escudo Magnético)!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }
    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 2);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, string.Join(" + ", state.ActiveEntities));
}

/// <summary>34. Campeão da Guerra — Semideus das Lâminas: Alternância Fogo <-> Gelo (Choque Térmico) + Ira Espartana.</summary>
public sealed class CampeaoOlimpoMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "campeao_olimpo";
    public string ResourceName => "Ira Espartana";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 20;
        state.LastElement = ElementType.Fire;
        state.Mode = "Lâminas do Caos (Fogo)";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => state.FlagA ? 1.18 : 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            state.Resource = Math.Max(0, state.Resource - 35);
            if (state.Resource == 0)
            {
                state.FlagA = false;
                state.Mode = "Ira Encerrada";
            }
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        // Alterna automaticamente entre Fogo e Gelo disparando Choque Térmico!
        var nextElem = state.LastElement == ElementType.Fire ? ElementType.Ice : ElementType.Fire;
        state.LastElement = nextElem;
        state.Resource = Math.Min(MaxResource, state.Resource + 25);
        state.Mode = nextElem == ElementType.Fire ? "Choque: Fogo!" : "Choque: Gelo!";

        if (target is not null && target.IsAlive)
        {
            target.ArmorBrokenTurns = Math.Max(target.ArmorBrokenTurns, 2);
            target.ArmorBreakPercent = Math.Max(target.ArmorBreakPercent, 0.25);
            ctx.DamageMultiplier *= 1.20;
            log.Add($"[CHOQUE TÉRMICO!] {owner.Name} alternou para {nextElem} rachando a defesa de {target.Name}!");
        }

        if (state.Resource >= 100 && !state.FlagA)
        {
            state.FlagA = true;
            owner.ShieldHp += Math.Max(25, owner.MaxHp / 5);
            ctx.DamageMultiplier *= 1.45;
            state.Mode = "IRA ESPARTANA!";
            log.Add($"[IRA ESPARTANA!] {owner.Name} despertou fúria divina (+45% dano, roubo de vida e escudo)!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.FlagA && damageDealt > 0)
            owner.Hp = Math.Min(owner.MaxHp, owner.Hp + Math.Max(10, damageDealt / 3));
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 15);

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 30);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "IRA ESPARTANA ATIVA" : "Alternando Fogo/Gelo");
}

/// <summary>35. Esper Psíquico — Telecinético 100%: Medidor 0%->100% (Transbordamento em Poder Absoluto) + Barreira Telecinética.</summary>
public sealed class PsionicoEsperMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "psionico_esper";
    public string ResourceName => "Pressão 100%";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 25;
        state.Mode = "25% Contido";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => state.FlagA ? 1.25 : 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            state.SecondaryCounter--;
            if (state.SecondaryCounter <= 0)
            {
                state.FlagA = false;
                state.Resource = 15;
                state.Mode = "15% Contido";
            }
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            ctx.DamageMultiplier *= 1.55;
            ctx.IgnoreShields = true;
            ctx.MpCostMultiplier = 0.0;
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        ElevatePressure(battle, owner, state, 25, log);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        ctx.GrantSelfShield = Math.Max(8, owner.Stats.Mag);
        ElevatePressure(battle, owner, state, 30, log);
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) { }

    private static void ElevatePressure(BattleState battle, CombatantState owner, ClassRuntimeState state, int delta, List<string> log)
    {
        if (state.FlagA) return;
        state.Resource = Math.Min(100, state.Resource + delta);
        state.Mode = $"{state.Resource}% Pressão";
        if (state.Resource >= 100)
        {
            state.FlagA = true;
            state.SecondaryCounter = 2;
            state.Mode = "100% TRANSBORDAMENTO!";
            foreach (var ally in battle.Combatants.Where(c => c.Side == owner.Side && c.IsAlive))
                ally.ShieldHp += Math.Max(20, owner.MaxHp / 6);
            foreach (var foe in battle.Combatants.Where(c => c.Side != owner.Side && c.IsAlive))
            {
                var crush = Math.Max(14, (int)Math.Round(foe.Hp * (foe.IsRaidBoss ? 0.04 : 0.12)));
                foe.Hp = Math.Max(1, foe.Hp - crush);
            }
            log.Add($"[100% TRANSBORDAMENTO PSÍQUICO!] {owner.Name} explodiu em Poder Absoluto (2t, 0 MP, esmagamento telecinético + escudo grupal)!");
        }
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "PODER ABSOLUTO!" : "Rumo aos 100%");
}

/// <summary>36. Mestre Espiral — Condutor da Espiral: Escalada Infinita de Energia Espiral + Equalização de Almas & Broca Quebra-Barreiras.</summary>
public sealed class MestreAlmasMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "mestre_almas";
    public string ResourceName => "Energia Espiral";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 15;
        state.Mode = "Espiral Nv.1";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) =>
        1.0 + (state.Resource * 0.0025);

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        var allies = battle.Combatants.Where(c => c.Side == owner.Side && c.IsAlive).ToList();
        // Escalada sem decaimento baseada em turnos + aliados vivos!
        state.Resource = Math.Min(MaxResource, state.Resource + 12 + (allies.Count * 4));
        state.Stage = 1 + (state.Resource / 25);
        state.Mode = $"Espiral Nv.{state.Stage} ({state.Resource}%)";

        // Ressonância de Almas: se algum aliado estiver crítico (<30% HP) e há outro saudável (>65%), equaliza % de HP salvando o aliado!
        if (allies.Count >= 2 && allies.Any(a => (double)a.Hp / Math.Max(1, a.MaxHp) < 0.30) && allies.Any(a => (double)a.Hp / Math.Max(1, a.MaxHp) > 0.65))
        {
            var avgPct = allies.Average(a => (double)a.Hp / Math.Max(1, a.MaxHp));
            foreach (var a in allies)
            {
                var targetHp = Math.Max(a.Hp, (int)Math.Round(a.MaxHp * Math.Min(1.0, avgPct + 0.06)));
                a.Hp = Math.Min(a.MaxHp, targetHp);
            }
            log.Add($"[RESSONÂNCIA DE ALMAS!] {owner.Name} equalizou a força vital de toda a equipe!");
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        // Broca Quebra-Barreiras: ignora escudos e destrói ShieldHp do alvo!
        ctx.DamageMultiplier *= 1.0 + (state.Resource * 0.0045);
        if (target is not null && target.ShieldHp > 0)
        {
            target.ShieldHp = 0;
            ctx.IgnoreShields = true;
            log.Add($"[BROCA QUEBRA-BARREIRAS!] {owner.Name} perfurou completamente a barreira de {target.Name}!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt > 0)
            state.Resource = Math.Min(MaxResource, state.Resource + 10);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 10);

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 20);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Escala infinita + Broca");
}
