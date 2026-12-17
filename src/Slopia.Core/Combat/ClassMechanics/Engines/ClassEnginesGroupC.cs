using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Combat.ClassMechanics.Engines;

/// <summary>19. Bárbaro — Berserker do Eclipse: Limiar de Dor (Fúria cresce conforme perde HP + imune a Stun/Slow) + Armadura da Fúria (lifesteal).</summary>
public sealed class BarbaroMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "barbaro";
    public string ResourceName => "Fúria Sangrenta";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 20;
        state.Mode = "Fúria Latente";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0 + (state.Resource >= 70 ? 0.15 : 0.0);

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.Resource >= 60)
        {
            var removed = owner.Statuses.RemoveAll(s => s.Kind is StatusEffectKind.Stun or StatusEffectKind.Slow);
            if (removed > 0)
                log.Add($"[ARMADURA DA FÚRIA!] A fúria de {owner.Name} despedaçou controle de grupo!");
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        var missingPct = 1.0 - ((double)owner.Hp / Math.Max(1, owner.MaxHp));
        if (missingPct >= 0.30 || state.Resource >= 75)
        {
            ctx.IgnoreShields = true;
            ctx.DamageMultiplier *= 1.0 + Math.Min(0.45, missingPct * 0.70);
            state.Mode = "Armadura da Fúria!";
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        state.Resource = Math.Min(MaxResource, state.Resource + 15);
        if (state.Resource >= 70)
        {
            var heal = Math.Max(8, (int)Math.Round(damageDealt * 0.22));
            owner.Hp = Math.Min(owner.MaxHp, owner.Hp + heal);
            log.Add($"[FÚRIA SANGRENTA] {owner.Name} converteu a dor em +{heal} HP de roubo de vida!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 25);
        if (state.Resource >= 80)
        {
            ctx.CounterDamage = Math.Max(12, (int)Math.Round(owner.Derived.Atk * 0.65));
            ctx.CounterElement = ElementType.Physical;
            ctx.CounterLabel = "REVIDE BERSERKER";
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 30);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.Resource >= 60 ? "Imune Stun/Slow" : "Crescendo com dor");
}

/// <summary>20. Pirata — Corsário dos Mares: Três Haki (Observação/Armamento/Conquistador) + Marchas de Liberdade (I->III).</summary>
public sealed class PirataMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] HakiModes = ["Observação", "Armamento", "Conquistador"];
    public string ClassId => "pirata";
    public string ResourceName => "Vontade";
    public int MaxResource => 6;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2;
        state.Stage = 0; // Haki index
        state.SecondaryCounter = 1; // Marcha I..III
        state.Mode = "Haki: Observação | Marcha I";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) =>
        1.0 + ((state.SecondaryCounter - 1) * 0.12);

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        state.Stage = (state.Stage + 1) % 3;

        if (state.Resource >= 5 && state.SecondaryCounter < 3)
        {
            state.SecondaryCounter++;
            state.Resource -= 3;
            log.Add($"[MARCHA {state.SecondaryCounter}!] {owner.Name} elevou seu corpo a uma nova Marcha (+{state.SecondaryCounter * 12}% BTA)!");
        }

        state.Mode = $"Haki: {HakiModes[state.Stage]} | Marcha {state.SecondaryCounter}";
        if (state.Stage == 1) // Armamento
            ctx.IgnoreShields = true;
        else if (state.Stage == 2 && target is not null) // Conquistador
        {
            target.Atb = Math.Max(0, target.Atb - 160);
            log.Add($"[VONTADE DO CONQUISTADOR!] {owner.Name} intimidou {target.Name} (-160 BTA)!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng) { }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.Stage == 0) // Observação prevê o golpe!
        {
            ctx.IncomingDamageMultiplier *= 0.55;
            ctx.CounterDamage = Math.Max(10, (int)Math.Round(owner.Derived.Atk * 0.55));
            ctx.CounterLabel = "OBSERVAÇÃO";
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 2);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, $"Marcha {state.SecondaryCounter}/3");
}

/// <summary>21. Alquimista — Transmutador da Pedra: Troca Equivalente (converte debuffs/sobras em burst+cura) + Círculo de Reciclagem.</summary>
public sealed class AlquimistaMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "alquimista";
    public string ResourceName => "Cargas Alquímicas";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2;
        state.Mode = "Círculo Armado";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        var debuff = owner.Statuses.FirstOrDefault(s => s.Kind is StatusEffectKind.Poison or StatusEffectKind.Burn or StatusEffectKind.Slow or StatusEffectKind.Blind);
        if (debuff is not null)
        {
            owner.Statuses.Remove(debuff);
            state.Resource = Math.Min(MaxResource, state.Resource + 2);
            state.Mode = "Debuff Transmutado!";
            log.Add($"[TROCA EQUIVALENTE!] {owner.Name} transmutou [{debuff.Kind}] em +2 Cargas Alquímicas!");
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.Resource >= 3)
        {
            state.Resource -= 3;
            ctx.DamageMultiplier *= 1.30;
            state.FlagA = true; // Próximo dano recicla em cura/MP para o grupo
            state.Mode = "Transmutação Ativa";
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        state.Resource = Math.Min(MaxResource, state.Resource + 1);
        if (state.FlagA)
        {
            state.FlagA = false;
            var recHeal = Math.Max(10, (int)Math.Round(damageDealt * 0.20));
            var recMp = Math.Max(5, recHeal / 3);
            owner.Hp = Math.Min(owner.MaxHp, owner.Hp + recHeal);
            owner.Mp = Math.Min(owner.MaxMp, owner.Mp + recMp);
            log.Add($"[CÍRCULO DE TRANSMUTAÇÃO] {owner.Name} reciclou o impacto em +{recHeal} HP e +{recMp} MP!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng) { }
    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = MaxResource;

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Troca a 3+ Cargas");
}

/// <summary>22. Espadachim Espiritual — Lâmina da Alma: Liberação em 2 Estágios (Inicial -> Final) + Iaijutsu Contra-Corte Prioritário.</summary>
public sealed class EspadachimEspiritualMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "espadachim_espiritual";
    public string ResourceName => "Pressão Espiritual";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 25;
        state.Stage = 0; // 0=Selada, 1=Liberação Inicial, 2=Liberação Final
        state.FlagA = true; // Iaijutsu pronto
        state.Mode = "Lâmina Selada";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) =>
        state.Stage == 2 ? 1.25 : (state.Stage == 1 ? 1.12 : 1.0);

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 15);
        CheckReleaseStage(owner, state, log);
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.Stage == 1)
            ctx.DamageMultiplier *= 1.18;
        else if (state.Stage == 2)
        {
            ctx.DamageMultiplier *= 1.38;
            ctx.IgnoreShields = true;
            ctx.BonusCritChance += 0.20;
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        state.Resource = Math.Min(MaxResource, state.Resource + 20);
        CheckReleaseStage(owner, state, log);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.FlagA)
        {
            state.FlagA = false;
            ctx.IncomingDamageMultiplier *= 0.65;
            ctx.CounterDamage = Math.Max(14, (int)Math.Round(owner.Derived.Atk * 0.85));
            ctx.CounterElement = ElementType.Arcane;
            ctx.CounterLabel = "IAIJUTSU ESPIRITUAL";
            log.Add($"[IAIJUTSU!] {owner.Name} sacou a lâmina antes do impacto de {attacker.Name}!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.FlagA = true;

    private static void CheckReleaseStage(CombatantState owner, ClassRuntimeState state, List<string> log)
    {
        if (state.Stage == 0 && state.Resource >= 50)
        {
            state.Stage = 1;
            state.Mode = "Liberação Inicial";
            log.Add($"[LIBERAÇÃO INICIAL!] {owner.Name} despertou o verdadeiro nome da lâmina!");
        }
        else if (state.Stage == 1 && state.Resource >= 100)
        {
            state.Stage = 2;
            state.Mode = "Liberação Final!";
            state.FlagA = true;
            log.Add($"[LIBERAÇÃO FINAL!] A Pressão Espiritual de {owner.Name} atingiu o ápice (+25% BTA, ignora escudos)!");
        }
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, state.FlagA ? "Iaijutsu PRONTO" : $"Estágio {state.Stage}/2");
}

/// <summary>23. Cavaleiro Dracônico — Matador de Dragões: Devorar Elemento (absorve dano elemental -> HP/MP/Chama) + Força do Dragão.</summary>
public sealed class CavaleiroDraconicoMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "cavaleiro_draconico";
    public string ResourceName => "Chama Dracônica";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 1;
        state.Mode = "Escamas Dracônicas";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.Resource >= 4)
        {
            state.Resource = 0;
            state.FlagA = true; // Força do Dragão
            ctx.DamageMultiplier *= 1.45;
            owner.ShieldHp += Math.Max(20, owner.MaxHp / 5);
            state.Mode = "Força do Dragão!";
            log.Add($"[FORÇA DO DRAGÃO!] {owner.Name} liberou o Sopro Dracônico erguendo escamas impenetráveis!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt > 0 && element is ElementType.Fire or ElementType.Lightning or ElementType.Ice)
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (element is ElementType.Fire or ElementType.Lightning or ElementType.Ice)
        {
            ctx.IncomingDamageMultiplier *= 0.35;
            ctx.HealSelf = Math.Max(12, incomingDamage / 3);
            ctx.RestoreSelfMp = Math.Max(8, incomingDamage / 4);
            state.Resource = Math.Min(MaxResource, state.Resource + 2);
            state.Mode = $"Devorou {element}!";
            log.Add($"[DEVORAR ELEMENTO!] {owner.Name} devorou o ataque de {element} recuperando +{ctx.HealSelf} HP, +{ctx.RestoreSelfMp} MP e +2 Chama Dracônica!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 2);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Absorve Fogo/Gelo/Raio");
}

/// <summary>24. Invocador de Espíritos — Condutor de Avatares: Sincronia Astral (Avatar coordena ataque duplo) + Arcanos em marcos.</summary>
public sealed class InvocadorEspiritosMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "invocador_espiritos";
    public string ResourceName => "Sincronia Astral";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 30;
        state.Mode = "Avatar Manifestado";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 15);
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.Resource >= 100)
        {
            state.Resource = 0;
            state.SecondaryCounter++;
            ctx.DamageMultiplier *= 1.40;
            ctx.BonusAtbAfterAction += 250;
            foreach (var foe in battle.Combatants.Where(c => c.Side != owner.Side && c.IsAlive))
                foe.Atb = Math.Max(0, foe.Atb - 200);
            state.Mode = "Réquiem Arcano!";
            log.Add($"[ARCANO SUPREMO!] Avatar de {owner.Name} atingiu 100% Sincronia congelando inimigos e desferindo Rajada Estelar!");
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0 || !target.IsAlive) return;
        state.Resource = Math.Min(MaxResource, state.Resource + 25);
        // Avatar executa ataque coordenado automático!
        var avatarHit = Math.Max(8, (int)Math.Round(damageDealt * 0.25));
        target.Hp = Math.Max(0, target.Hp - avatarHit);
        log.Add($"[AVATAR SINCRONIZADO] O Espírito Guardião de {owner.Name} desferiu golpe extra (-{avatarHit} HP)!");
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.Resource >= 50)
        {
            ctx.IncomingDamageMultiplier *= 0.80;
            ctx.GrantSelfShield = Math.Max(10, owner.Stats.Spr);
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.Resource = Math.Min(MaxResource, state.Resource + 30);

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Ataque duplo do Avatar");
}

/// <summary>25. Lutador de Ki — Guerreiro Cósmico: Estágios de Ki (Base -> Dourado -> Instinto Puro com esquiva+revide) + Esfera Coletiva.</summary>
public sealed class GuerreiroKiMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] Stages = ["Ki Base", "Despertar Dourado", "Instinto Puro"];
    public string ClassId => "guerreiro_ki";
    public string ResourceName => "Ki Vital";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 25;
        state.Stage = 0;
        state.Mode = Stages[0];
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) =>
        1.0 + (state.Stage * 0.14);

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        var alliesAlive = battle.Combatants.Count(c => c.Side == owner.Side && c.IsAlive);
        state.Resource = Math.Min(MaxResource, state.Resource + 15 + (alliesAlive * 5));
        UpdateKiStage(owner, state, log);
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        if (state.Stage == 1)
            ctx.DamageMultiplier *= 1.22;
        else if (state.Stage == 2)
        {
            ctx.DamageMultiplier *= 1.40;
            ctx.BonusCritChance += 0.25;
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        state.Resource = Math.Min(MaxResource, state.Resource + 20);
        UpdateKiStage(owner, state, log);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        state.Resource = Math.Min(MaxResource, state.Resource + 15);
        if (state.Stage >= 2 && !state.FlagA)
        {
            state.FlagA = true;
            ctx.NegateHitCompletely = true;
            ctx.CounterDamage = Math.Max(16, (int)Math.Round(owner.Derived.Atk * 0.90));
            ctx.CounterElement = ElementType.Lightning;
            ctx.CounterLabel = "INSTINTO PURO!";
            log.Add($"[INSTINTO PURO!] {owner.Name} esquivou reflexivamente do golpe de {attacker.Name} e contra-atacou!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) =>
        state.FlagA = false;

    private static void UpdateKiStage(CombatantState owner, ClassRuntimeState state, List<string> log)
    {
        if (state.Stage == 0 && state.Resource >= 55)
        {
            state.Stage = 1;
            state.Mode = Stages[1];
            log.Add($"[DESPERTAR DOURADO!] {owner.Name} elevou seu Ki (+14% BTA, +22% poder)!");
        }
        else if (state.Stage == 1 && state.Resource >= 100)
        {
            state.Stage = 2;
            state.FlagA = false;
            state.Mode = Stages[2];
            log.Add($"[INSTINTO PURO!] {owner.Name} alcançou o ápice do Ki (esquiva reflexiva automática)!");
        }
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, $"Estágio {state.Stage}/2");
}

/// <summary>26. Cavaleiro Antimagia — Anulador de Feitiços: Dreno de Mana -> Antimagia + Ruptura de Domínio + Rebater Magia.</summary>
public sealed class CavaleiroAntimagiaMechanicEngine : IClassMechanicEngine
{
    public string ClassId => "cavaleiro_antimagia";
    public string ResourceName => "Antimagia";
    public int MaxResource => 5;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 2;
        state.Mode = "Lâmina Nula";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) => 1.0;
    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng) { }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        // Ruptura automática de Domínio inimigo com dano massivo bônus!
        if (battle.ActiveDomain is { RemainingTurns: > 0 } dom && dom.OwnerSide != owner.Side)
        {
            var brokenName = dom.Name;
            battle.ActiveDomain = null;
            ctx.DamageMultiplier *= 1.55;
            ctx.IgnoreShields = true;
            state.Resource = MaxResource;
            state.Mode = "Domínio Estilhaçado!";
            log.Add($"[RUPTURA DE DOMÍNIO!] A lâmina antimagia de {owner.Name} partiu [{brokenName}] ao meio (+55% dano)!");
        }
        if (state.Resource >= 3)
            ctx.MpCostMultiplier = 0.0; // Usa Antimagia no lugar de MP!
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        var drain = Math.Min(target.Mp, 14);
        if (drain > 0)
        {
            target.Mp -= drain;
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
            log.Add($"[ANTIMAGIA] {owner.Name} drenou {drain} MP de {target.Name}!");
        }
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (element != ElementType.Physical)
        {
            ctx.IncomingDamageMultiplier *= 0.55; // Zona Antimagia natural (-45% dano mágico)
            ctx.CounterDamage = Math.Max(10, (int)Math.Round(incomingDamage * 0.45));
            ctx.CounterElement = ElementType.Shadow;
            ctx.CounterLabel = "FEITIÇO REBATIDO";
            state.Resource = Math.Min(MaxResource, state.Resource + 1);
            log.Add($"[REBATER FEITIÇO!] {owner.Name} devolveu a magia de {attacker.Name} com a espada negra!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng) { }
    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "-45% dano mágico + Rebate");
}

/// <summary>27. Ceifador de Pactos — Demônio da Serra: Motor de Sangue (consome HP, acelera BTA + drena vida) + Contratos Demoníacos.</summary>
public sealed class CeifadorSerraMechanicEngine : IClassMechanicEngine
{
    private static readonly string[] Contracts = ["Contrato: Raposa", "Contrato: Futuro", "Contrato: Maldição"];
    public string ClassId => "ceifador_serra";
    public string ResourceName => "Sangue do Motor";
    public int MaxResource => 100;

    public void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng)
    {
        state.Resource = 30;
        state.FlagA = true; // Motor ligado
        state.Stage = 0;
        state.Mode = $"Motor Ligado | {Contracts[0]}";
    }

    public double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state) =>
        state.FlagA ? 1.0 + (state.Resource * 0.0035) : 1.0; // Até +35% BTA acelerado!

    public void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (state.FlagA && owner.Hp > owner.MaxHp * 0.15)
        {
            var revCost = Math.Max(5, (int)Math.Round(owner.MaxHp * 0.05));
            owner.Hp = Math.Max(1, owner.Hp - revCost);
            state.Resource = Math.Min(MaxResource, state.Resource + 20);
        }
    }

    public void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng)
    {
        state.Stage = (state.Stage + 1) % 3;
        state.Mode = $"Motor {state.Resource}% | {Contracts[state.Stage]}";
        if (state.Stage == 2 && target is not null) // Contrato Maldição
        {
            var hits = state.TargetMeters.GetValueOrDefault(target.Id) + 1;
            state.TargetMeters[target.Id] = hits;
            if (hits >= 3)
            {
                state.TargetMeters[target.Id] = 0;
                ctx.DamageMultiplier *= 1.60;
                log.Add($"[CONTRATO DA MALDIÇÃO!] Terceira estocada selada em {target.Name} (+60% dano)!");
            }
        }
    }

    public void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng)
    {
        if (damageDealt <= 0) return;
        var bloodHeal = Math.Max(8, (int)Math.Round(damageDealt * 0.25));
        owner.Hp = Math.Min(owner.MaxHp, owner.Hp + bloodHeal);
        state.Resource = Math.Min(MaxResource, state.Resource + 15);
    }

    public void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng)
    {
        if (state.Stage == 1 && !state.FlagB) // Contrato do Futuro: prevê 1 ataque!
        {
            state.FlagB = true;
            ctx.NegateHitCompletely = true;
            log.Add($"[CONTRATO DO FUTURO!] {owner.Name} previu e anulou o golpe de {attacker.Name}!");
        }
    }

    public void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng)
    {
        state.FlagB = false;
        owner.Hp = Math.Min(owner.MaxHp, owner.Hp + owner.MaxHp / 5);
    }

    public ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state) =>
        new(ClassId, ResourceName, state.Resource, MaxResource, state.Mode, "Drena 25% sangue + BTA");
}
