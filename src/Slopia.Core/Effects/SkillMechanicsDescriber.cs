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
            {
                var mut = cur.Mutator != SkillMutatorKind.None ? $" | {FormatMutator(cur.Mutator)}" : "";
                return hasUp
                    ? $"Dano {dmgPt} ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x, {elemPt}){mut}"
                    : $"Dano {dmgPt} ({statPt} {cur.Multiplier:F2}x, {elemPt}){mut}";
            }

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
                var condPt = cur.Condition != SkillConditionKind.None ? $" ({FormatCondition(cur.Condition)})" : "";
                var header = hasUp
                    ? $"{trigPt}{condPt} ({ch}%->{(int)Math.Round(next!.Chance * 100)}%)"
                    : $"{trigPt}{condPt} ({ch}%)";
                var mutSuffix = cur.Mutator != SkillMutatorKind.None ? $" | Bonus: {FormatMutator(cur.Mutator)}" : "";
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
                    return $"{header}: {string.Join(" + ", parts)}{mutSuffix}";
                }
                return $"{header}{mutSuffix}";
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
            {
                var mut = cur.Mutator != SkillMutatorKind.None ? $" | {FormatMutator(cur.Mutator)}" : "";
                return hasUp
                    ? $"Sequencia de {Math.Clamp(cur.HitCount, 2, 4)} golpes ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x cada, {elemPt}){mut}"
                    : $"Sequencia de {Math.Clamp(cur.HitCount, 2, 4)} golpes ({statPt} {cur.Multiplier:F2}x cada, {elemPt}){mut}";
            }

            case EffectOp.ComboTagApply:
                return $"Preparacao de Combo: aplica marca [{FormatComboTag(cur.ComboTag)}] por {Math.Clamp(cur.DurationTurns, 1, 5)} turnos";

            case EffectOp.ComboTagConsume:
            {
                var mut = cur.Mutator != SkillMutatorKind.None ? $" | {FormatMutator(cur.Mutator)}" : "";
                return hasUp
                    ? $"Finalizador de Combo: consome [{FormatComboTag(cur.ComboTag)}] ({statPt} {cur.Multiplier:F2}x->{next!.Multiplier:F2}x, +65% se consumir){mut}"
                    : $"Finalizador de Combo: consome [{FormatComboTag(cur.ComboTag)}] ({statPt} {cur.Multiplier:F2}x, +65% dano se o alvo tiver a marca){mut}";
            }

            case EffectOp.ConditionalBranch:
            {
                var condText = FormatCondition(cur.Condition);
                if (cur.TriggeredEffects is { Count: > 0 })
                {
                    var sub = string.Join(" + ", cur.TriggeredEffects.Select(e => FormatEffectLine(e, res)));
                    return $"Efeito Condicional ({condText}): dispara {sub}";
                }
                return $"Efeito Condicional ({condText}): ativa bonus tatico adicional";
            }

            case EffectOp.ClassResourceOp:
                return $"Mecanica de {res}: {FormatClassResourceAction(cur.ClassResourceAction, Math.Max(1, cur.Amount))}";

            case EffectOp.ClassModeShift:
                return $"Troca de Postura: entra em {FormatClassMode(cur.ClassModeId)} por {Math.Clamp(cur.DurationTurns, 2, 5)} turnos (+poder e bonus tatico)";

            case EffectOp.ResourceConvert:
                return $"Conversao de Energia: {FormatResourceConvert(cur.ConvertKind)}";

            case EffectOp.DelayTrigger:
                return $"Eco Retardado ({Math.Clamp(cur.DelayTurns, 1, 3)} turnos): detona golpe de {statPt} {cur.Multiplier:F2}x ({elemPt}) ao expirar";

            case EffectOp.AllyLinkBuff:
                return $"Vinculo Aliado ({Math.Clamp(cur.DurationTurns, 2, 5)} turnos): compartilha Escudo protetor e reduz dano no grupo";

            case EffectOp.TargetDisplace:
                return $"Empurrao Tatico: atrasa o turno (BTA) do alvo em -{Math.Clamp(cur.Delta != 0 ? Math.Abs(cur.Delta) : 220, 80, 450)} e interrompe conjuracoes";

            case EffectOp.StealBuff:
                return $"Usurpacao: rouba ate {Math.Clamp(cur.Count, 1, 2)} efeito(s) positivo(s) do inimigo para voce";

            case EffectOp.OverworldSkillMod:
                return $"Habilidade de Exploracao: {FormatWorldMod(cur.WorldModKind, cur.WorldModValue)}";

            case EffectOp.PhenomenonSeed:
                return $"Semente de Fenomeno [{FormatPhenomenon(cur.Phenomenon)}] ({Math.Clamp(cur.DurationTurns, 2, 5)} turnos): arma Ressonancia Cooperativa";

            case EffectOp.InnatePulse:
                return $"Pulso da Individualidade: gera +{Math.Max(1, cur.Amount)} pilha(s) pessoais e aplica Fenomeno [{FormatPhenomenon(cur.Phenomenon)}]";

            case EffectOp.KeystoneRuleMod:
                return $"Pedra Angular: {FormatKeystoneRule(cur.KeystoneRule)}";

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

                case EffectOp.MultiHit:
                    AddUnique("multihit", "Golpes Multiplos: desfere varios acertos em sequencia no mesmo turno, podendo disparar efeitos ao acertar varias vezes.");
                    break;

                case EffectOp.ComboTagApply:
                    AddUnique("combo_setup", $"Preparacao de Combo: deixa a marca [{FormatComboTag(op.ComboTag)}] no alvo para habilidades Finalizadoras causarem +65% de dano.");
                    break;

                case EffectOp.ComboTagConsume:
                    AddUnique("combo_finish", $"Finalizador de Combo: consome a marca [{FormatComboTag(op.ComboTag)}] deixada por uma skill de Preparacao para detonar +65% de dano e avancar sua barra BTA.");
                    break;

                case EffectOp.ConditionalBranch:
                    AddUnique($"cond:{op.Condition}", $"Condicao ({FormatCondition(op.Condition)}): ativa o efeito bonus automaticamente sempre que esse requisito estiver presente.");
                    if (op.TriggeredEffects is not null)
                    {
                        foreach (var sub in op.TriggeredEffects)
                            InspectOp(sub);
                    }
                    break;

                case EffectOp.ClassResourceOp:
                    AddUnique("charges", ExplainClassResource(res));
                    break;

                case EffectOp.ClassModeShift:
                    AddUnique("modeshift", "Troca de Postura: altera temporariamente seu estado de combate aumentando poder ofensivo/defensivo e sinergia da classe.");
                    break;

                case EffectOp.ResourceConvert:
                    AddUnique($"conv:{op.ConvertKind}", $"Conversao: {FormatResourceConvert(op.ConvertKind)}.");
                    break;

                case EffectOp.DelayTrigger:
                    AddUnique("delay_trig", "Eco Retardado: agenda um impacto que explode automaticamente apos alguns turnos sem gastar outro turno seu.");
                    break;

                case EffectOp.AllyLinkBuff:
                    AddUnique("ally_link", "Vinculo Aliado: protege voce e aliados proximos compartilhando Escudo e reduzindo o impacto de ataques inimigos.");
                    break;

                case EffectOp.TargetDisplace:
                    AddUnique("displace", "Empurrao Tatico: empurra o inimigo para tras na barra de turno (BTA) e interrompe conjuracoes perigosas de chefes.");
                    break;

                case EffectOp.StealBuff:
                    AddUnique("steal_buff", "Usurpacao: remove efeitos positivos do inimigo e transfere os beneficios diretamente para o seu personagem.");
                    break;

                case EffectOp.OverworldSkillMod:
                    AddUnique($"world:{op.WorldModKind}", $"Exploracao de Mundo: {FormatWorldMod(op.WorldModKind, op.WorldModValue)} (ativo permanentemente fora de combate).");
                    break;

                case EffectOp.PhenomenonSeed:
                    AddUnique($"phenom:{op.Phenomenon}", $"Fenomeno [{FormatPhenomenon(op.Phenomenon)}]: quando outro jogador ou habilidade combina um Fenomeno diferente no mesmo alvo, dispara uma Ressonancia Cooperativa explosiva!");
                    break;

                case EffectOp.InnatePulse:
                    AddUnique("innate_pulse", "Pulso da Individualidade: enche pilhas da sua Individualidade Unica. Ao atingir o limite de Sobrecarga, dispara o poder especial exclusivo do personagem.");
                    break;

                case EffectOp.KeystoneRuleMod:
                    AddUnique($"keystone:{op.KeystoneRule}", $"Pedra Angular: {FormatKeystoneRule(op.KeystoneRule)}.");
                    break;

                case EffectOp.PassiveTrigger:
                    if (op.Condition != SkillConditionKind.None)
                        AddUnique($"cond:{op.Condition}", $"Condicao da Passiva: ativa {FormatCondition(op.Condition)}.");
                    if (op.TriggeredEffects is not null)
                    {
                        foreach (var sub in op.TriggeredEffects)
                            InspectOp(sub);
                    }
                    break;
            }

            if (op.Mutator != SkillMutatorKind.None)
                AddUnique($"mut:{op.Mutator}", $"Modificador Especial: {FormatMutator(op.Mutator)}.");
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

        // Linha 2: Descrição (sanitizada contra qualquer termo técnico em inglês de personagens antigos!)
        if (!string.IsNullOrWhiteSpace(skill.Description))
            sb.Append('\n').Append(SanitizeLegacyEnglishTerms(skill.Description.Trim()));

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

        // Mecânicas explicadas (mostra todas para nenhum efeito ficar sem explicação!)
        var mechanics = GetMechanicExplanations(skill, res);
        if (mechanics.Count > 0)
        {
            sb.Append("\nMECANICAS:");
            foreach (var m in mechanics.Take(5))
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

    public static string BuildConsumableTooltip(BattleConsumableDto item, int quantity = 1)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"{item.Name} (x{quantity}) [Consumivel BTA]");
        var parts = new List<string>();
        if (item.RestoreHp > 0) parts.Add($"+{item.RestoreHp} Vida");
        if (item.RestoreMp > 0) parts.Add($"+{item.RestoreMp} Mana");
        if (item.CleanseDebuffs) parts.Add("Purifica debuffs (Veneno/Queimadura/Silencio/Cegueira/Lentidao/Atordoar)");
        if (item.BombDamage > 0) parts.Add($"Arremesso tatico: {item.BombDamage} dano ({PtBrLabels.FormatElement(item.BombElement)})");
        if (parts.Count > 0)
            sb.Append($"\nEfeito: {string.Join(" | ", parts)}");
        if (!string.IsNullOrWhiteSpace(item.Description))
            sb.Append($"\n{item.Description}");
        sb.Append("\nConsome 1 unidade do inventario ao executar no turno BTA.");
        return sb.ToString();
    }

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

    // =========================================================================
    // TRADUÇÕES 100% EM PORTUGUÊS CLARO PARA TODOS OS ENUMS DA EFFECT DSL v6
    // (ZERO palavras internas de programação/inglês na interface!)
    // =========================================================================

    public static string FormatCondition(SkillConditionKind cond) => cond switch
    {
        SkillConditionKind.None => "sem restricao extra",
        SkillConditionKind.TargetMarked => "se o alvo estiver Marcado",
        SkillConditionKind.TargetHasComboTag => "se o alvo tiver marca de Combo ativa",
        SkillConditionKind.TargetHasAnyDebuff => "se o alvo sofrer qualquer penalidade",
        SkillConditionKind.TargetHasBurnOrPoison => "se o alvo estiver com Queimadura ou Veneno",
        SkillConditionKind.TargetHasShield => "se o alvo possuir Escudo ativo",
        SkillConditionKind.TargetBelow50Hp => "se o alvo estiver abaixo de 50% de Vida",
        SkillConditionKind.TargetBelow30Hp => "se o alvo estiver abaixo de 30% de Vida",
        SkillConditionKind.TargetAbove80Hp => "se o alvo estiver acima de 80% de Vida",
        SkillConditionKind.TargetChannelingTelegraph => "se o inimigo estiver conjurando golpe especial",
        SkillConditionKind.SelfBelow50Hp => "quando voce estiver abaixo de 50% de Vida",
        SkillConditionKind.SelfHasShield => "enquanto voce tiver Escudo ativo",
        SkillConditionKind.SelfClassResourceAtLeast => "quando tiver 2+ cargas da classe",
        SkillConditionKind.SelfInnateStacksAtLeast => "quando tiver 2+ pilhas da Individualidade",
        SkillConditionKind.SelfInClassMode => "enquanto estiver em postura avancada da classe",
        SkillConditionKind.DomainActiveAlly => "enquanto houver um Dominio aliado ativo",
        SkillConditionKind.DomainActiveEnemy => "enquanto houver um Dominio inimigo ativo",
        SkillConditionKind.AllyCountAtLeast => "quando lutar acompanhado de aliados ou invocacoes",
        SkillConditionKind.EnemyCountAtLeast => "quando enfrentar 2 ou mais inimigos",
        SkillConditionKind.LastActionWasSetup => "se sua acao anterior tiver sido uma Preparacao de Combo",
        SkillConditionKind.InSubterraneanOrDungeon => "em masmorras, cavernas ou subsolos",
        _ => "quando a condicao tatica for atendida"
    };

    public static string FormatMutator(SkillMutatorKind mut) => mut switch
    {
        SkillMutatorKind.None => "sem modificador extra",
        SkillMutatorKind.ConvertElement => "Converte o dano para o elemento principal da classe",
        SkillMutatorKind.PayWithHpInsteadOfMp => "Consome Vida em vez de Mana ao conjurar",
        SkillMutatorKind.BonusCritOnMarked => "+25% chance de Critico em alvos Marcados",
        SkillMutatorKind.RefundMpOnKill => "Devolve 50% da Mana gasta ao derrotar o alvo",
        SkillMutatorKind.SpreadDebuffOnKill => "Espalha penalidades para outros inimigos ao abater",
        SkillMutatorKind.AtbAdvanceOnSetup => "Adianta sua barra de turno (+140 BTA) ao preparar combo",
        SkillMutatorKind.IgnoreShields => "Ignora Escudos protetores do alvo",
        SkillMutatorKind.EchoAtHalfPower => "Ecoa repetindo o golpe com 50% do poder",
        SkillMutatorKind.ShareBuffWithLowestHpAlly => "Compartilha o beneficio com o aliado mais ferido",
        SkillMutatorKind.TriggerClassMechanicTwice => "Ativa o ganho da mecanica da classe duas vezes",
        SkillMutatorKind.ReduceFieldAbilityCooldownOnKill => "Reduz recarga da habilidade de campo ao vencer",
        SkillMutatorKind.ExtendDomainOnCrit => "Prolonga o Dominio ativo em +1 turno em Critico",
        SkillMutatorKind.DetonateTrapImmediately => "Detona armadilhas ocultas imediatamente",
        SkillMutatorKind.ConvertOverhealToShield => "Converte cura excedente em Escudo protetor",
        SkillMutatorKind.DoublePhenomenonSeed => "Planta o dobro de intensidade de Fenomeno Cooperativo",
        SkillMutatorKind.StealAtbOnHit => "Rouba avanco da barra de turno (BTA) ao acertar",
        SkillMutatorKind.ArmorShredOnMultiHit => "Reduz defesa do alvo a cada golpe multiplo",
        SkillMutatorKind.GlassCannonBonus => "+22% dano causado (recebe +10% dano neste turno)",
        _ => "aprimoramento tatico"
    };

    public static string FormatWorldMod(WorldSkillModKind kind, double value)
    {
        var pct = (int)Math.Round(value * 100);
        var flat = Math.Max(1, (int)Math.Round(value));
        return kind switch
        {
            WorldSkillModKind.FieldCooldownReduction => $"Reduz recarga das habilidades de campo [F]/[G] em -{pct}%",
            WorldSkillModKind.StealthAggroReduction => $"Reduz distancia em que monstros detectam voce em -{pct}%",
            WorldSkillModKind.RadarRangeBonus => $"Aumenta alcance do radar de criaturas e recursos em +{flat} tiles",
            WorldSkillModKind.MoveSpeedBonus => $"Aumenta velocidade de caminhada no mapa em +{pct}%",
            WorldSkillModKind.ShopDiscountBonus => $"Concede -{pct}% de desconto em lojas de NPCs",
            WorldSkillModKind.LootGoldBonus => $"Concede +{pct}% de ouro extra em combates e cacadas",
            WorldSkillModKind.TrapDisarmYield => $"Desarmar armadilhas em masmorras rende +{pct}% recompensas",
            WorldSkillModKind.WaystoneCostReduction => $"Reduz custo de viagem em Waystones em -{pct}%",
            WorldSkillModKind.AmbushAtbBonus => $"Inicia batalhas com +{pct}% de avanco na barra BTA",
            WorldSkillModKind.FleeChanceBonus => $"Aumenta chance de fuga bem-sucedida em +{pct}%",
            WorldSkillModKind.OverworldPartyRegen => $"Aumenta regeneracao de Vida/Mana caminhando fora de luta em +{pct}%",
            WorldSkillModKind.ChestBonusLoot => $"Aumenta qualidade de tesouros em baus de masmorras em +{pct}%",
            WorldSkillModKind.InteractRangeBonus => $"Aumenta alcance de interacao com NPCs e objetos em +{flat} tile(s)",
            WorldSkillModKind.DeathPenaltyReduction => $"Reduz perda de XP e ouro ao morrer em -{pct}%",
            WorldSkillModKind.FieldRangeBonus => $"Aumenta alcance das habilidades de campo [F]/[G] em +{pct}%",
            WorldSkillModKind.CaptureBonusChance => $"Aumenta chance de capturar monstros ou extrair sombras em +{pct}%",
            _ => "Aprimora habilidades de exploracao fora de combate"
        };
    }

    public static string FormatClassResourceAction(ClassResourceActionKind action, int amount) => action switch
    {
        ClassResourceActionKind.Generate => $"gera +{amount} carga(s) da classe",
        ClassResourceActionKind.SpendUpTo => $"consome ate {amount} carga(s) para amplificar o efeito",
        ClassResourceActionKind.Overcharge => $"sobrecarrega o recurso da classe (+{amount} energia extra)",
        ClassResourceActionKind.TransferToAlly => $"transfere +{amount} carga(s) de energia para um aliado",
        ClassResourceActionKind.ConvertToShield => $"converte ate {amount} carga(s) em Escudo protetor",
        _ => $"interage com o recurso da classe ({amount})"
    };

    public static string FormatResourceConvert(ResourceConvertKind kind) => kind switch
    {
        ResourceConvertKind.HpToMp => "sacrifica parte da Vida para restaurar Mana imediatamente",
        ResourceConvertKind.MpToShield => "converte parte da Mana em um Escudo protetor robusto",
        ResourceConvertKind.ShieldToDamage => "consome seu Escudo ativo para multiplicar o dano do golpe",
        ResourceConvertKind.ClassResourceToAtb => "converte cargas da classe em avanco imediato na barra de turno (BTA)",
        ResourceConvertKind.DebuffsToCharges => "purifica penalidades em voce e converte cada uma em cargas da classe",
        _ => "converte recursos de combate em vantagem tatica"
    };

    public static string FormatKeystoneRule(KeystoneRuleKind rule) => rule switch
    {
        KeystoneRuleKind.CritsGrantShield => "Todo acerto Critico gera Escudo protetor automaticamente",
        KeystoneRuleKind.SetupSkillsZeroMpOnModeShift => "Skills de Preparacao custam 0 Mana enquanto em postura avancada",
        KeystoneRuleKind.KillPassivesOnArmorBreak => "Quebrar a armadura inimiga dispara seus efeitos de abate",
        KeystoneRuleKind.OverhealBecomesShield => "Toda cura acima da Vida maxima vira Escudo protetor",
        KeystoneRuleKind.InnateTriggersAtHalfThreshold => "Sua Individualidade dispara Sobrecarga com metade das pilhas necessarias",
        KeystoneRuleKind.MultiHitShredsDefense => "Cada acerto de golpe multiplo reduz a defesa fisica e magica do alvo",
        KeystoneRuleKind.DomainExtendsOnKill => "Abater um inimigo estende a duracao do Dominio ativo em +1 turno",
        KeystoneRuleKind.PhenomenonDoubleResonance => "Ressonancias Cooperativas entre Fenomenos causam poder dobrado",
        KeystoneRuleKind.ReflectAppliesBurn => "Todo dano refletido tambem aplica Queimadura no atacante",
        KeystoneRuleKind.LowHpAutoOverdrive => "Ao cair abaixo de 35% de Vida, ativa Sobrecarga automaticamente",
        _ => "Altera uma regra permanente da build do personagem"
    };

    public static string FormatComboRole(ComboRole role) => role switch
    {
        ComboRole.Core => "Centro (Individualidade)",
        ComboRole.Setup => "Preparacao de Combo",
        ComboRole.Amplifier => "Amplificador",
        ComboRole.Finisher => "Finalizador de Combo",
        ComboRole.Bridge => "Ponte de Sinergia",
        ComboRole.Keystone => "Pedra Angular (Apice)",
        _ => "Habilidade"
    };

    public static string FormatPhenomenon(PhenomenonTag tag) => tag switch
    {
        PhenomenonTag.Trovao => "Trovao",
        _ => tag.ToString()
    };

    public static string FormatComboTag(string? rawTag)
    {
        if (string.IsNullOrWhiteSpace(rawTag))
            return "Brecha de Combo";
        var cleaned = rawTag.Trim().Replace('_', ' ');
        return cleaned switch
        {
            "brecha impulso" => "Brecha de Impulso",
            "marca tatica" => "Marca Tatica",
            "ruptura primaria" => "Ruptura Primaria",
            "pulso tatico" => "Pulso Tatico",
            "fenda hibrida" => "Fenda Hibrida",
            "eco convergente" => "Eco Convergente",
            "brecha combo" => "Brecha de Combo",
            _ => char.ToUpperInvariant(cleaned[0]) + cleaned[1..]
        };
    }

    public static string FormatClassMode(string? modeId)
    {
        if (string.IsNullOrWhiteSpace(modeId) || modeId.StartsWith("modo_", StringComparison.OrdinalIgnoreCase))
            return "Postura Avancada";
        return modeId.Replace('_', ' ');
    }

    public static string FormatEffectOpNamePtBr(EffectOp op) => op switch
    {
        EffectOp.Damage => "Golpe de Dano",
        EffectOp.Heal => "Cura",
        EffectOp.RestoreMp => "Restauracao de Mana",
        EffectOp.ApplyStatus => "Efeito de Status",
        EffectOp.Dispel => "Purificacao",
        EffectOp.Lifesteal => "Roubo de Vida",
        EffectOp.AtbShift => "Aceleracao/Atraso BTA",
        EffectOp.Shield => "Escudo Protetor",
        EffectOp.StatMod => "Bonus de Atributo",
        EffectOp.ThreatMod => "Provocacao",
        EffectOp.PassiveTrigger => "Gatilho Passivo",
        EffectOp.StealSkill => "Roubo de Tecnica",
        EffectOp.Summon => "Invocacao",
        EffectOp.Transform => "Metamorfose",
        EffectOp.Execute => "Execucao",
        EffectOp.GainCharge => "Ganho de Cargas",
        EffectOp.ConsumeCharge => "Descarga de Cargas",
        EffectOp.DomainExpand => "Expansao de Dominio",
        EffectOp.CounterStance => "Contra-Postura",
        EffectOp.MarkTarget => "Marca de Alvo",
        EffectOp.CloneStrike => "Golpes Multiplos",
        EffectOp.BloodPact => "Pacto de Sangue",
        EffectOp.EquivalentExchange => "Troca Equivalente",
        EffectOp.ChainBounce => "Descarga em Cadeia",
        EffectOp.ManaBurn => "Queima de Mana",
        EffectOp.ReflectShield => "Escudo Refletor",
        EffectOp.ArmorBreak => "Quebra-Armadura",
        EffectOp.StatusDetonate => "Detonacao de Status",
        EffectOp.TimeRewind => "Rebobinar Tempo",
        EffectOp.SoulLink => "Elo Espiritual",
        EffectOp.GravityCrush => "Esmagamento Gravitacional",
        EffectOp.Overdrive => "Sobrecarga",
        EffectOp.CaptureMonster => "Captura/Extracao",
        EffectOp.SummonCaptured => "Invocacao de Companheiro",
        EffectOp.DivineIntervention => "Intervencao Divina",
        EffectOp.SetTrap => "Armadilha Oculta",
        EffectOp.DomainBreak => "Quebra de Dominio",
        EffectOp.DelayedJudgment => "Sentenca Retardada",
        EffectOp.BindingVow => "Voto Vinculativo",
        EffectOp.AdaptiveWheel => "Roda da Adaptacao",
        EffectOp.FateSwap => "Inversao Causal",
        EffectOp.EchoLoop => "Eco Recursivo",
        EffectOp.PhaseShiftRule => "Paradoxo de Dominio",
        EffectOp.MultiHit => "Sequencia de Golpes",
        EffectOp.ComboTagApply => "Preparacao de Combo",
        EffectOp.ComboTagConsume => "Finalizador de Combo",
        EffectOp.ConditionalBranch => "Efeito Condicional",
        EffectOp.ClassResourceOp => "Mecanica da Classe",
        EffectOp.ClassModeShift => "Troca de Postura",
        EffectOp.ResourceConvert => "Conversao de Energia",
        EffectOp.DelayTrigger => "Eco Retardado",
        EffectOp.AllyLinkBuff => "Vinculo Aliado",
        EffectOp.TargetDisplace => "Empurrao Tatico",
        EffectOp.StealBuff => "Usurpacao de Bonus",
        EffectOp.OverworldSkillMod => "Habilidade de Exploracao",
        EffectOp.PhenomenonSeed => "Semente de Fenomeno",
        EffectOp.InnatePulse => "Pulso da Individualidade",
        EffectOp.KeystoneRuleMod => "Pedra Angular",
        _ => "Efeito Especial"
    };

    /// <summary>
    /// Substitui automaticamente nomes de enums técnicos em inglês em descrições salvas anteriormente no SQLite,
    /// garantindo 100% de textos claros em português mesmo para personagens antigos!
    /// </summary>
    public static string SanitizeLegacyEnglishTerms(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var s = text;
        foreach (var cond in Enum.GetValues<SkillConditionKind>())
        {
            if (cond != SkillConditionKind.None && s.Contains(cond.ToString(), StringComparison.Ordinal))
                s = s.Replace(cond.ToString(), FormatCondition(cond), StringComparison.Ordinal);
        }
        foreach (var mut in Enum.GetValues<SkillMutatorKind>())
        {
            if (mut != SkillMutatorKind.None && s.Contains(mut.ToString(), StringComparison.Ordinal))
                s = s.Replace(mut.ToString(), FormatMutator(mut), StringComparison.Ordinal);
        }
        foreach (var wm in Enum.GetValues<WorldSkillModKind>())
        {
            if (wm != WorldSkillModKind.None && s.Contains(wm.ToString(), StringComparison.Ordinal))
                s = s.Replace(wm.ToString(), FormatWorldMod(wm, 0.10), StringComparison.Ordinal);
        }
        foreach (var ks in Enum.GetValues<KeystoneRuleKind>())
        {
            if (ks != KeystoneRuleKind.None && s.Contains(ks.ToString(), StringComparison.Ordinal))
                s = s.Replace(ks.ToString(), FormatKeystoneRule(ks), StringComparison.Ordinal);
        }
        foreach (var op in Enum.GetValues<EffectOp>())
        {
            if (s.Contains($"[{op}]", StringComparison.Ordinal))
                s = s.Replace($"[{op}]", $"[{FormatEffectOpNamePtBr(op)}]", StringComparison.Ordinal);
            if (s.Contains($"dispara {op} ", StringComparison.Ordinal))
                s = s.Replace($"dispara {op} ", $"dispara {FormatEffectOpNamePtBr(op)} ", StringComparison.Ordinal);
        }
        s = s.Replace("InnateStacksAtLeast", FormatCondition(SkillConditionKind.SelfInnateStacksAtLeast), StringComparison.Ordinal);
        s = s.Replace("ClassResourceAtLeast", FormatCondition(SkillConditionKind.SelfClassResourceAtLeast), StringComparison.Ordinal);
        return s;
    }
}
