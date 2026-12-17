using System.Text;
using Slopia.Core.Models;

namespace Slopia.Core.Effects;

/// <summary>
/// Descreve detalhadamente o que cada habilidade faz (incluindo evolução de rank e sub-efeitos
/// de passivas) e explica cada mecânica/recurso/status que ela utiliza no motor BTA.
/// </summary>
public static class SkillMechanicsDescriber
{
    public static string NormalizeResourceName(string? resourceName) =>
        string.IsNullOrWhiteSpace(resourceName) ? "Carga de Classe" : resourceName.Trim();

    public static string ExplainClassResource(string? resourceName)
    {
        var res = NormalizeResourceName(resourceName);
        return $"{res} (Cargas): acumula ate {CombatantState.MaxClassCharges} cargas em combate. " +
               "Skills que consomem cargas ganham +32% de dano/cura por carga gasta (ate +160% com 5); " +
               "Troca Equivalente ganha +8% de dano por carga acumulada.";
    }

    public static string ExplainStatus(StatusEffectKind status) => status switch
    {
        StatusEffectKind.Burn => "Queimadura: causa dano continuo por turno (% da Vida max.) e pode ser detonada.",
        StatusEffectKind.Poison => "Veneno: causa dano continuo por turno (% da Vida max.) e pode ser detonado.",
        StatusEffectKind.Regen => "Regeneracao: restaura % da Vida max. automaticamente no inicio de cada turno.",
        StatusEffectKind.Haste => "Aceleracao: barra BTA enche +50% mais rapido.",
        StatusEffectKind.Slow => "Lentidao: barra BTA enche -40% mais devagar.",
        StatusEffectKind.Stop => "Paralisia Temporal: congela o avanco da barra BTA do alvo.",
        StatusEffectKind.Stun => "Atordoamento: alvo perde o proximo turno e tem conjuracoes interrompidas.",
        StatusEffectKind.Silence => "Silencio: bloqueia habilidades magicas e interrompe conjuracoes.",
        StatusEffectKind.Blind => "Cegueira: aumenta em +30% a chance dos ataques do alvo errarem.",
        StatusEffectKind.Barrier => "Barreira Fisica: reduz em -35% todo dano fisico recebido.",
        StatusEffectKind.MBarrier => "Barreira Magica: reduz em -35% todo dano magico recebido.",
        _ => "Efeito de status temporario em combate."
    };

    public static string FormatEffectLine(
        EffectOperation cur,
        string? resourceName,
        EffectOperation? next = null,
        bool showUpgrade = false)
    {
        var res = NormalizeResourceName(resourceName);
        var statPt = PtBrLabels.FormatStat(cur.ScalingStat);
        var elemPt = PtBrLabels.FormatElement(cur.Element);
        var dmgPt = PtBrLabels.FormatDamageType(cur.DamageType);
        var hasUp = showUpgrade && next is not null;

        switch (cur.Op)
        {
            case EffectOp.Damage:
                return hasUp
                    ? $"Dano {dmgPt} ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x, {elemPt})"
                    : $"Dano {dmgPt} ({statPt} {cur.Multiplier:F2}x, {elemPt})";

            case EffectOp.Execute:
            {
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.30, 0.15, 0.55) * 100);
                return hasUp
                    ? $"Execucao ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x; DOBRA se alvo <= {pct}% Vida)"
                    : $"Execucao ({statPt} {cur.Multiplier:F2}x; DOBRA para {cur.Multiplier * 2.0:F2}x se alvo <= {pct}% Vida)";
            }

            case EffectOp.Heal:
                return hasUp
                    ? $"Cura ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x)"
                    : $"Cura ({statPt} {cur.Multiplier:F2}x + Nivel)";

            case EffectOp.RestoreMp:
            {
                if (cur.Amount > 0)
                    return hasUp ? $"Restaura +{cur.Amount}->+{next!.Amount} Mana" : $"Restaura +{cur.Amount} Mana";
                var pct = (int)Math.Round(cur.Percent * 100);
                return hasUp
                    ? $"Restaura +{pct}%->+{(int)Math.Round(next!.Percent * 100)}% Mana max."
                    : $"Restaura +{pct}% Mana max.";
            }

            case EffectOp.ApplyStatus:
            {
                var stPt = PtBrLabels.FormatStatus(cur.Status);
                var ch = (int)Math.Round(cur.Chance * 100);
                var dur = Math.Max(1, cur.DurationTurns);
                return hasUp
                    ? $"Aplica {stPt} ({ch}%->{(int)Math.Round(next!.Chance * 100)}%, {dur}t)"
                    : $"Aplica {stPt} ({ch}%, {dur}t)";
            }

            case EffectOp.Dispel:
                return $"Remove ate {Math.Max(1, cur.Count)} {PtBrLabels.FormatDispelKind(cur.DispelKind)}";

            case EffectOp.Lifesteal:
            {
                var pct = (int)Math.Round(cur.Percent * 100);
                return hasUp
                    ? $"Roubo de Vida: cura {pct}%->{(int)Math.Round(next!.Percent * 100)}% do dano causado"
                    : $"Roubo de Vida: cura {pct}% do dano causado";
            }

            case EffectOp.AtbShift:
            {
                var delta = Math.Clamp(cur.Delta, -500, 500);
                var dir = delta >= 0 ? "adianta turno" : (delta <= -150 ? "atrasa alvo e interrompe" : "atrasa alvo");
                return hasUp
                    ? $"Ritmo BTA: {delta:+#;-#}->{Math.Clamp(next!.Delta, -500, 500):+#;-#} ({dir})"
                    : $"Ritmo BTA: {delta:+#;-#} ({dir})";
            }

            case EffectOp.Shield:
                return hasUp
                    ? $"Escudo ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x)"
                    : $"Escudo ({statPt} {cur.Multiplier:F2}x; absorve dano antes da Vida)";

            case EffectOp.StatMod:
            {
                var pct = (int)Math.Round(cur.Percent * 100);
                var dur = Math.Max(1, cur.DurationTurns);
                return hasUp
                    ? $"{statPt}: {pct:+#;-#}%->{(int)Math.Round(next!.Percent * 100):+#;-#}% ({dur}t)"
                    : $"{statPt} {pct:+#;-#}% por {dur}t";
            }

            case EffectOp.ThreatMod:
                return "Provoca inimigos (aumenta Ameaca para atrair ataques)";

            case EffectOp.PassiveTrigger:
            {
                var trigPt = PtBrLabels.FormatTrigger(cur.TriggerEvent);
                var ch = (int)Math.Round(cur.Chance * 100);
                var header = hasUp
                    ? $"{trigPt} ({ch}%->{(int)Math.Round(next!.Chance * 100)}%)"
                    : $"{trigPt} ({ch}%)";
                if (cur.TriggeredEffects is { Count: > 0 })
                {
                    var parts = new List<string>(cur.TriggeredEffects.Count);
                    for (var i = 0; i < cur.TriggeredEffects.Count; i++)
                    {
                        var subCur = cur.TriggeredEffects[i];
                        var subNxt = (hasUp && next!.TriggeredEffects is not null && i < next.TriggeredEffects.Count)
                            ? next.TriggeredEffects[i]
                            : null;
                        parts.Add(FormatEffectLine(subCur, res, subNxt, hasUp));
                    }
                    return $"{header}: {string.Join(" + ", parts)}";
                }
                return header;
            }

            case EffectOp.StealSkill:
            {
                var ch = (int)Math.Round(Math.Clamp(cur.Chance, 0.15, 1.0) * 100);
                return hasUp
                    ? $"Rouba 1 tecnica ativa do alvo ({ch}%->{(int)Math.Round(Math.Clamp(next!.Chance, 0.15, 1.0) * 100)}%; ou +15% Mana)"
                    : $"Rouba 1 tecnica ativa do alvo ({ch}%) para esta batalha (ou absorve +15% Mana)";
            }

            case EffectOp.Summon:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 6);
                var sName = string.IsNullOrWhiteSpace(cur.SummonName) ? "Aliado Espiritual" : cur.SummonName;
                var role = cur.Element == ElementType.Holy ? "cura aliados" : "ataca inimigos";
                return hasUp
                    ? $"Invoca {sName} ({cur.Multiplier:F2}x->{next!.Multiplier:F2}x, {turns}t; {role})"
                    : $"Invoca {sName} ({cur.Multiplier:F2}x atributos, {turns}t; {role})";
            }

            case EffectOp.Transform:
            {
                var fName = string.IsNullOrWhiteSpace(cur.TransformName) ? "Forma Desperta" : cur.TransformName;
                var turns = Math.Clamp(cur.DurationTurns, 2, 6);
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.30, 0.15, 0.85) * 100);
                return hasUp
                    ? $"Forma {fName} (+{pct}%->+{(int)Math.Round(Math.Clamp(next!.Percent > 0 ? next.Percent : 0.30, 0.15, 0.85) * 100)}% poder, Escudo e Aceleracao, {turns}t)"
                    : $"Forma {fName} (+{pct}% dano/cura, Escudo e Aceleracao por {turns}t)";
            }

            case EffectOp.GainCharge:
            {
                var amt = Math.Clamp(cur.Amount > 0 ? cur.Amount : 1, 1, 3);
                return $"Gera +{amt} {res} (acumula ate {CombatantState.MaxClassCharges} cargas)";
            }

            case EffectOp.ConsumeCharge:
                return hasUp
                    ? $"Consome TODO {res}: {statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x (+32% por carga gasta, ate +160%)"
                    : $"Consome TODO {res}: {statPt} {cur.Multiplier:F2}x (+32% dano/cura por carga gasta, ate +160%)";

            case EffectOp.DomainExpand:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 6);
                var dName = string.IsNullOrWhiteSpace(cur.DomainName) ? "Dominio Arcano" : cur.DomainName;
                return $"Dominio '{dName}' ({turns}t): {PtBrLabels.FormatDomainRule(cur.DomainRule)}";
            }

            case EffectOp.DomainBreak:
                return hasUp
                    ? $"Quebra Dominio ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x; 1.5x se estilhacar Dominio)"
                    : $"Estilhaca Dominio ativo ({statPt} {cur.Multiplier:F2}x; 1.5x se quebrar Dominio ou remove 1 bonus)";

            case EffectOp.CounterStance:
            {
                var turns = Math.Clamp(cur.DurationTurns, 1, 4);
                var mult = Math.Clamp(cur.Multiplier > 0 ? cur.Multiplier : 1.25, 0.80, 2.80);
                return hasUp
                    ? $"Contra-Postura ({turns}t): -40% dano recebido e revida {statPt} {mult:F2}x->{next!.Multiplier:F2}x"
                    : $"Contra-Postura ({turns}t): -40% dano recebido e contra-ataca automaticamente ({statPt} {mult:F2}x)";
            }

            case EffectOp.MarkTarget:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 5);
                var pct = (int)Math.Round(Math.Clamp(cur.Potency > 0 ? cur.Potency : 0.30, 0.15, 0.50) * 100);
                return $"Marca alvo ({turns}t): +{pct}% dano recebido de todos e +12% Critico";
            }

            case EffectOp.CloneStrike:
            {
                var hits = Math.Clamp(cur.Count > 0 ? cur.Count : 3, 2, 4);
                return hasUp
                    ? $"Golpes Multiplos: {hits}x {statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x ({elemPt})"
                    : $"Golpes Multiplos: {hits} impactos de {statPt} {cur.Multiplier:F2}x ({elemPt})";
            }

            case EffectOp.BloodPact:
            {
                var sac = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.14, 0.08, 0.25) * 100);
                return hasUp
                    ? $"Pacto de Sangue (-{sac}% Vida max.): golpe +25% extra ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x)"
                    : $"Pacto de Sangue (sacrifica {sac}% Vida max.): golpe +25% extra ({statPt} {cur.Multiplier:F2}x)";
            }

            case EffectOp.EquivalentExchange:
                return hasUp
                    ? $"Troca Equivalente ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x): limpa ate 2 debuffs (+28% cada), +8%/{res} e cura 22% do dano"
                    : $"Troca Equivalente ({statPt} {cur.Multiplier:F2}x): purifica ate 2 debuffs (+28% cada), +8% por {res} e cura 22% do dano";

            case EffectOp.ChainBounce:
            {
                var bounces = Math.Clamp(cur.Count > 0 ? cur.Count : 3, 2, 4);
                return hasUp
                    ? $"Cadeia ({bounces} saltos): {statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x (-8% por salto)"
                    : $"Cadeia: salta por {bounces} inimigos ({statPt} {cur.Multiplier:F2}x, -8% por salto)";
            }

            case EffectOp.ManaBurn:
            {
                var burn = Math.Clamp(cur.Amount > 0 ? cur.Amount : 16, 6, 70);
                return hasUp
                    ? $"Queima -{burn} Mana ({cur.Multiplier:F2}x->{next!.Multiplier:F2}x, +1.5%/MP drenada; absorve metade)"
                    : $"Queima ate {burn} Mana do alvo ({cur.Multiplier:F2}x, +1.5% dano/MP; absorve 50% da Mana)";
            }

            case EffectOp.ReflectShield:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 5);
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.35, 0.15, 0.60) * 100);
                return $"Escudo Refletor ({turns}t): devolve {pct}% do dano ao agressor + Escudo bonus";
            }

            case EffectOp.ArmorBreak:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 5);
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.30, 0.15, 0.45) * 100);
                var extraDmg = cur.Multiplier > 0.35
                    ? (hasUp ? $" + dano {statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x" : $" + dano {statPt} {cur.Multiplier:F2}x")
                    : "";
                return $"Quebra-Armadura (-{pct}% DEF/MDEF, {turns}t){extraDmg}";
            }

            case EffectOp.StatusDetonate:
                return hasUp
                    ? $"Detona Queimadura/Veneno ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x; +35% por turno consumido)"
                    : $"Detona Queimadura e Veneno do alvo ({statPt} {cur.Multiplier:F2}x; +35% dano por turno restante)";

            case EffectOp.TimeRewind:
            {
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.35, 0.15, 0.55) * 100);
                return $"Rebobinar Tempo: cura {pct}% da Vida perdida, purifica 1 debuff e +160 BTA";
            }

            case EffectOp.SoulLink:
                return hasUp
                    ? $"Elo Espiritual ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x): equaliza % Vida da equipe, cura e da Escudo"
                    : $"Elo Espiritual ({statPt} {cur.Multiplier:F2}x): nivela % Vida do grupo para a media, cura todos e da Escudo";

            case EffectOp.GravityCrush:
            {
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.16, 0.08, 0.25) * 100);
                return $"Gravidade: remove {pct}% Vida atual (cap 6% em Raide), -180 BTA e interrompe conjuracao";
            }

            case EffectOp.Overdrive:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 4);
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.25, 0.12, 0.45) * 100);
                return $"Sobrecarga ({turns}t): +{pct}% {statPt}, Aceleracao (+50% BTA) e +260 BTA imediato";
            }

            case EffectOp.CaptureMonster:
            {
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.35, 0.15, 0.65) * 100);
                var ch = (int)Math.Round(Math.Clamp(cur.Chance > 0 ? cur.Chance : 0.80, 0.25, 1.0) * 100);
                var verb = cur.CaptureMode == CaptureMode.Shadow ? "Extrai Sombra" : "Captura Monstro";
                return $"{verb} (<={pct}% Vida: {ch}% imediato; senao marca para garantir ao derrotar)";
            }

            case EffectOp.SummonCaptured:
            {
                var turns = Math.Clamp(cur.DurationTurns, 3, 6);
                var tag = cur.CaptureMode == CaptureMode.Shadow ? "Sombra extraida" : "Companheiro capturado";
                return $"Invoca {tag} da sua equipe ({turns}t, +15% poder, max 2 ativos)";
            }

            case EffectOp.DivineIntervention:
            {
                var deity = string.IsNullOrWhiteSpace(cur.DeityName) ? "Divindade" : cur.DeityName;
                return $"Intervencao Divina [{deity}]: {PtBrLabels.FormatDeityAspect(cur.DeityAspect)}";
            }

            case EffectOp.SetTrap:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 5);
                var tName = string.IsNullOrWhiteSpace(cur.TrapName) ? "Armadilha Oculta" : cur.TrapName;
                return $"Armadilha '{tName}' ({turns}t): {PtBrLabels.FormatTrapKind(cur.TrapKind)}";
            }

            case EffectOp.DelayedJudgment:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 4);
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.65, 0.35, 1.0) * 100);
                return $"Sentenca ({turns}t): grava {pct}% de todo dano aliado (1.5x se Marcado) e detona ignorando Escudo";
            }

            case EffectOp.BindingVow:
            {
                var turns = Math.Clamp(cur.DurationTurns, 2, 5);
                return $"Voto Vinculativo ({turns}t): {PtBrLabels.FormatBindingVow(cur.VowKind)}";
            }

            case EffectOp.AdaptiveWheel:
            {
                var turns = Math.Clamp(cur.DurationTurns, 3, 6);
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.45, 0.25, 0.60) * 100);
                return $"Roda da Adaptacao ({turns}t): adapta a cada elemento (-{pct}% dano futuro, +12% HP, +30% revide)";
            }

            case EffectOp.FateSwap:
                return "Inversao Causal: envia seus debuffs ao alvo, rouba ate 2 buffs, drena diferenca de % Vida e troca BTA";

            case EffectOp.EchoLoop:
            {
                var stacks = Math.Clamp(cur.DurationTurns, 1, 3);
                var pct = (int)Math.Round(Math.Clamp(cur.Percent > 0 ? cur.Percent : 0.65, 0.45, 0.85) * 100);
                return $"Eco Recursivo ({stacks}x): repete proximas skills ativas com {pct}% poder e 0 Mana";
            }

            case EffectOp.PhaseShiftRule:
                return "Paradoxo 3 Ramos: rouba Dominio inimigo (+2t) | OU +1.65x dano + Paralisia em Dominio aliado | OU converte cargas em Escudo + Gravidade";

            case EffectOp.MultiHit:
                return hasUp
                    ? $"Sequencia de {Math.Clamp(cur.HitCount, 2, 4)} golpes ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x cada, {elemPt})"
                    : $"Sequencia de {Math.Clamp(cur.HitCount, 2, 4)} golpes ({statPt} {cur.Multiplier:F2}x cada, {elemPt})";

            case EffectOp.ComboTagApply:
                return $"Setup de Combo: aplica [{cur.ComboTag ?? "brecha_combo"}] por {Math.Clamp(cur.DurationTurns, 1, 5)}t";

            case EffectOp.ComboTagConsume:
                return hasUp
                    ? $"Finalizador de Combo: consome [{cur.ComboTag ?? "brecha_combo"}] ({cur.Multiplier:F2}x->{next!.Multiplier:F2}x, +65% se consumir)"
                    : $"Finalizador de Combo: consome [{cur.ComboTag ?? "brecha_combo"}] ({cur.Multiplier:F2}x, +65% se consumir)";

            case EffectOp.ConditionalBranch:
                return $"Condicional ({cur.Condition}): dispara efeito bonus quando a condicao for atendida";

            case EffectOp.ClassResourceOp:
                return $"Mecanica de {res}: {cur.ClassResourceAction} ({Math.Max(1, cur.Amount)})";

            case EffectOp.ClassModeShift:
                return $"Troca de Postura/Modo: entra em [{cur.ClassModeId ?? "avancado"}] por {Math.Clamp(cur.DurationTurns, 2, 5)}t";

            case EffectOp.ResourceConvert:
                return $"Conversao de Recurso: {cur.ConvertKind}";

            case EffectOp.DelayTrigger:
                return $"Eco Retardado ({Math.Clamp(cur.DelayTurns, 1, 3)}t): detona efeitos agendados ao expirar";

            case EffectOp.AllyLinkBuff:
                return $"Vinculo Aliado ({Math.Clamp(cur.DurationTurns, 2, 5)}t): escudo compartilhado e protecao mutua";

            case EffectOp.TargetDisplace:
                return $"Deslocamento: atrasa BTA em -{Math.Clamp(cur.Delta != 0 ? Math.Abs(cur.Delta) : 220, 80, 450)} e quebra conjuracoes";

            case EffectOp.StealBuff:
                return $"Usurpacao: rouba ate {Math.Clamp(cur.Count, 1, 2)} efeito(s) positivo(s) do alvo";

            case EffectOp.OverworldSkillMod:
                return $"Gameplay de Mundo ({cur.WorldModKind}): aprimora a mecanica fora de combate (+{cur.WorldModValue:0.##})";

            case EffectOp.PhenomenonSeed:
                return $"Semente de Fenomeno [{cur.Phenomenon}] ({Math.Clamp(cur.DurationTurns, 2, 5)}t): arma Ressonancia Cooperativa";

            case EffectOp.InnatePulse:
                return $"Pulso da Individualidade: gera +{Math.Max(1, cur.Amount)} pilha(s) e acelera sobrecarga pessoal";

            case EffectOp.KeystoneRuleMod:
                return $"Pedra Angular [{cur.KeystoneRule}]: altera regra estrutural do personagem";

            default:
                return "Efeito Especial";
        }
    }

    /// <summary>
    /// Retorna explicações claras e deduplicadas das mecânicas, recursos e status usados pela habilidade.
    /// </summary>
    public static List<string> GetMechanicExplanations(SkillDefinition skill, string? resourceName)
    {
        var res = NormalizeResourceName(resourceName);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var explanations = new List<string>();

        void AddUnique(string key, string text)
        {
            if (keys.Add(key))
                explanations.Add(text);
        }

        void InspectOp(EffectOperation op)
        {
            switch (op.Op)
            {
                case EffectOp.GainCharge:
                case EffectOp.ConsumeCharge:
                    AddUnique("charges", ExplainClassResource(res));
                    break;

                case EffectOp.EquivalentExchange:
                    AddUnique("eq_exchange", "Troca Equivalente: limpa ate 2 debuffs em voce (+28% dano cada), soma +8% por carga de classe e cura 22% do dano.");
                    AddUnique("charges", ExplainClassResource(res));
                    break;

                case EffectOp.ApplyStatus:
                    AddUnique($"status:{op.Status}", ExplainStatus(op.Status));
                    break;

                case EffectOp.AtbShift:
                    AddUnique("atb", "BTA (Barra de Turno): enche ate 1000 para agir. Valores positivos adiantam seu turno; <=-150 interrompem conjuracoes.");
                    break;

                case EffectOp.Execute:
                    AddUnique("execute", "Execucao: quando a Vida do alvo esta no limite ou abaixo, o multiplicador de dano DOBRA (2x).");
                    break;

                case EffectOp.Shield:
                    AddUnique("shield", "Escudo: absorve dano antes de reduzir sua Vida real.");
                    break;

                case EffectOp.ThreatMod:
                    AddUnique("threat", "Ameaca (Aggro): chefes e inimigos priorizam atacar o aliado com maior Ameaca.");
                    break;

                case EffectOp.CounterStance:
                    AddUnique("counter", "Contra-Postura: enquanto ativa, reduz o dano sofrido em -40% e contra-ataca automaticamente cada golpe.");
                    break;

                case EffectOp.MarkTarget:
                    AddUnique("mark", "Marca: alvo marcado recebe dano amplificado de toda a equipe, +12% chance de Critico e 1.5x dano gravado em Sentenca Retardada.");
                    break;

                case EffectOp.ArmorBreak:
                    AddUnique("armorbreak", "Quebra-Armadura: reduz DEF fisica e MDEF magica do alvo, amplificando o dano de todo o grupo.");
                    break;

                case EffectOp.ReflectShield:
                    AddUnique("reflect", "Escudo Refletor: devolve % do dano recebido (mesmo absorvido por escudo) ao atacante.");
                    break;

                case EffectOp.StatusDetonate:
                    AddUnique("detonate", "Detonacao: consome todos os turnos restantes de Queimadura e Veneno do alvo (+35% dano por turno consumido).");
                    break;

                case EffectOp.DomainExpand:
                    AddUnique("domain", $"Dominio: altera toda a arena com regra global ({PtBrLabels.FormatDomainRule(op.DomainRule)}), pulsos por turno e sobrepoe Dominio inimigo.");
                    break;

                case EffectOp.DomainBreak:
                    AddUnique("domain_break", "Quebra de Dominio: destroi o Dominio ativo na arena (1.5x dano se estilhacar; senao remove 1 bonus do alvo).");
                    break;

                case EffectOp.Transform:
                    AddUnique("transform", "Transformacao: aumenta dano e cura durante a forma, concede Escudo imediato e Aceleracao (+50% vel. BTA).");
                    break;

                case EffectOp.Summon:
                    AddUnique("summon", "Invocacao: cria aliado autonomo com barra BTA propria (max 2 por jogador; re-invocar cura e fortalece).");
                    break;

                case EffectOp.StealSkill:
                    AddUnique("steal", "Roubar Tecnica: copia uma skill ativa do alvo para usar nesta batalha (ou absorve +15% Mana se nao houver).");
                    break;

                case EffectOp.BloodPact:
                    AddUnique("bloodpact", "Pacto de Sangue: consome % da sua Vida max. (nunca te mata) em troca de +25% poder extra no golpe.");
                    break;

                case EffectOp.ManaBurn:
                    AddUnique("manaburn", "Queima de Mana: remove Mana do alvo (+1.5% dano por Mana drenada) e devolve metade para voce.");
                    break;

                case EffectOp.TimeRewind:
                    AddUnique("rewind", "Rebobinar Tempo: cura % da Vida perdida (quanto mais ferido, maior a cura), purifica 1 debuff e +160 BTA.");
                    break;

                case EffectOp.SoulLink:
                    AddUnique("soullink", "Elo Espiritual: nivela a % de Vida do grupo para a media, cura todos e concede Escudo.");
                    break;

                case EffectOp.GravityCrush:
                    AddUnique("gravity", "Gravidade: dano pela Vida atual do alvo (nunca letal, cap 6% em Chefe de Raide), -180 BTA e interrompe conjuracoes.");
                    break;

                case EffectOp.Overdrive:
                    AddUnique("overdrive", "Sobrecarga: concede bonus de atributo, Aceleracao (+50% vel. BTA) e +260 BTA imediato.");
                    break;

                case EffectOp.CaptureMonster:
                case EffectOp.SummonCaptured:
                    AddUnique("capture", "Captura/Sombras: monstros capturados/extraidos ficam salvos na equipe permanente (ate 6, visiveis em [C]) para invocar em batalhas.");
                    break;

                case EffectOp.DivineIntervention:
                    AddUnique("divine", $"Intervencao Divina: {ExplainDeityDetailed(op.DeityAspect)}");
                    break;

                case EffectOp.SetTrap:
                    AddUnique("trap", $"Armadilha Oculta (max 2): dispara ao ataque inimigo -> {ExplainTrapDetailed(op.TrapKind)}");
                    break;

                case EffectOp.DelayedJudgment:
                    AddUnique("delayed", "Sentenca Retardada: acumula % do dano aliado sofrido pelo alvo (1.5x se Marcado) e detona ao expirar ignorando Escudos.");
                    break;

                case EffectOp.BindingVow:
                    AddUnique("vow", $"Voto Vinculativo: {PtBrLabels.FormatBindingVow(op.VowKind)}.");
                    break;

                case EffectOp.AdaptiveWheel:
                    AddUnique("wheel", "Roda da Adaptacao: cada novo elemento sofrido cura +12% HP, reduz dano futuro daquele elemento e da +30% revide.");
                    break;

                case EffectOp.FateSwap:
                    AddUnique("fateswap", "Inversao Causal: envia seus debuffs ao alvo, rouba ate 2 buffs, drena diferenca de % HP se estiver atras e inverte BTA.");
                    break;

                case EffectOp.EchoLoop:
                    AddUnique("echo", "Eco Recursivo: suas proximas skills ativas disparam uma 2a vez automaticamente com 0 Mana.");
                    break;

                case EffectOp.PhaseShiftRule:
                    AddUnique("phaseshift", "Paradoxo 3 Ramos: muda o efeito conforme o Dominio (rouba inimigo, amplifica aliado 1.65x+Paralisia, ou converte cargas em Escudo+Gravidade).");
                    AddUnique("charges", ExplainClassResource(res));
                    break;

                case EffectOp.PassiveTrigger:
                    if (op.TriggeredEffects is not null)
                    {
                        foreach (var sub in op.TriggeredEffects)
                            InspectOp(sub);
                    }
                    break;
            }
        }

        foreach (var op in skill.Effects)
            InspectOp(op);

        // Se a descrição citar o recurso da classe mas não tiver GainCharge/ConsumeCharge explícito
        if (!keys.Contains("charges") &&
            !string.IsNullOrWhiteSpace(resourceName) &&
            skill.Description.Contains(resourceName, StringComparison.OrdinalIgnoreCase))
        {
            AddUnique("charges", ExplainClassResource(res));
        }

        return explanations;
    }

    public static string BuildFullSkillTooltip(
        SkillDefinition skill,
        string? resourceName,
        SkillRarity? rarity = null,
        int? rank = null,
        int? maxRank = null,
        int? requiredLevel = null,
        SkillDefinition? nextRankSkill = null,
        string? footerHint = null)
    {
        var sb = new StringBuilder();
        var res = NormalizeResourceName(resourceName);

        // Linha 1: Cabeçalho
        if (rarity.HasValue)
            sb.Append('[').Append(PtBrLabels.FormatSkillRarity(rarity.Value)).Append("] ");
        sb.Append(skill.Name);

        var meta = new List<string>();
        if (rank.HasValue && maxRank.HasValue)
            meta.Add($"Nv {rank.Value}/{maxRank.Value}");
        if (requiredLevel.HasValue)
            meta.Add($"Req.Nv.{requiredLevel.Value}");
        meta.Add(skill.Kind == SkillKind.Passive ? "Passiva" : $"Ativa {skill.MpCost}M");
        if (skill.Kind == SkillKind.Active)
            meta.Add(PtBrLabels.FormatTarget(skill.Target));
        meta.Add(PtBrLabels.FormatElement(skill.Element));
        sb.Append(" (").Append(string.Join(" | ", meta)).Append(')');

        // Linha 2: Descrição
        if (!string.IsNullOrWhiteSpace(skill.Description))
            sb.Append('\n').Append(skill.Description.Trim());

        // Linha 3+: Efeitos reais detalhados
        if (skill.Effects.Count > 0)
        {
            sb.Append("\nEFEITOS:");
            var showUp = rank is > 0 && nextRankSkill is not null;
            for (var i = 0; i < skill.Effects.Count; i++)
            {
                var curOp = skill.Effects[i];
                var nxtOp = (showUp && i < nextRankSkill!.Effects.Count) ? nextRankSkill.Effects[i] : null;
                sb.Append("\n- ").Append(FormatEffectLine(curOp, res, nxtOp, showUp));
            }
        }

        // Mecânicas explicadas
        var mechanics = GetMechanicExplanations(skill, res);
        if (mechanics.Count > 0)
        {
            sb.Append("\nMECANICAS:");
            foreach (var m in mechanics.Take(3))
            {
                sb.Append("\n* ").Append(m);
            }
        }

        if (!string.IsNullOrWhiteSpace(footerHint))
            sb.Append('\n').Append(footerHint.Trim());

        return sb.ToString();
    }

    public static string BuildCombatTooltip(SkillDefinition skill, string? resourceName) =>
        BuildFullSkillTooltip(skill, resourceName);

    private static string ExplainDeityDetailed(DeityAspect aspect) => aspect switch
    {
        DeityAspect.Sun => "Sol Invicto incinera todos inimigos (Luz + Queimadura 3t) e purifica 1 debuff de cada aliado.",
        DeityAspect.Mercy => "Deusa da Misericordia ressuscita 1 aliado caido (40% HP) e cura todos com Regeneracao (3t).",
        DeityAspect.Storm => "Senhor da Tempestade dispara 3 raios (40% Atordoar) e da Aceleracao + 160 BTA aos aliados.",
        DeityAspect.Aegis => "Tita da Egide concede Escudo, Reflexao (32%) e Barreiras Fisica e Magica a toda equipe.",
        DeityAspect.Eclipse => "Juiz do Eclipse remove 2 buffs, silencia (2t), quebra armadura (-32%) e aplica Gravidade.",
        DeityAspect.War => "Deus da Guerra da +28% FOR, Aceleracao e +200 BTA aos aliados e golpeia todos inimigos.",
        _ => "Aplica bencao divina global na arena."
    };

    private static string ExplainTrapDetailed(TrapKind kind) => kind switch
    {
        TrapKind.MirrorForce => "anula o golpe recebido e reflete dano magico em todos inimigos.",
        TrapKind.StunSnare => "contra-ataca, atordoa (1t) e atrasa a barra BTA do atacante.",
        TrapKind.CounterExplosion => "explode causando dano de Fogo, Queimadura (3t) e Quebra-Armadura (-28%).",
        TrapKind.DrainSeal => "drena Vida/Mana do atacante para voce e aplica Silencio (2t).",
        _ => "dispara efeito reativo contra o atacante."
    };
}
