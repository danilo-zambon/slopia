using System.Text;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed partial class LiveActorState
{
    public Dictionary<string, uint> ActiveEffectTotalDurationMs { get; } = new(StringComparer.Ordinal);
    public string? LastSyncedActiveEffectsSignature { get; set; }
    public ulong LastSyncedActiveEffectsTick { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    /// <summary>
    /// Monta o snapshot autoritativo de todos os buffs temporários, passivas puras e passivas ativas (toggles)
    /// do jogador para exibição em quadradinhos com barra perimetral decrescente no canto superior esquerdo do HUD.
    /// </summary>
    public ActorActiveEffectsSyncPacket BuildActiveEffectsSyncPacket(LiveActorState actor, ImmutableWorldContent content)
    {
        var entries = new List<ActiveEffectWireEntry>();
        var activeTimedIds = new HashSet<string>(StringComparer.Ordinal);

        uint ResolveTrackedTotalMs(string effectKey, uint remMs, uint defaultTotalMs)
        {
            activeTimedIds.Add(effectKey);
            if (!actor.ActiveEffectTotalDurationMs.TryGetValue(effectKey, out var tracked) || remMs > tracked)
            {
                tracked = Math.Max(remMs, defaultTotalMs);
                actor.ActiveEffectTotalDurationMs[effectKey] = tracked;
            }
            return Math.Max(remMs, tracked);
        }

        uint TicksRemainingToMs(ulong untilTick)
        {
            if (untilTick <= CurrentTick)
                return 0;
            var remTicks = untilTick - CurrentTick;
            return (uint)Math.Min(uint.MaxValue, remTicks * SimClock.TickDurationMs);
        }

        // 1. Passivas Puras / Reativas Permanentes (ex.: Rika do Yuta e passivas de árvore/item)
        foreach (var sid in actor.EquippedReactiveSkillIds)
        {
            if (!content.Skills.TryGetValue(sid, out var sk))
                continue;
            var title = content.Glossary.Resolve(sk.NameKey);
            if (string.Equals(sid, "espelho_manifestacao_guardia", StringComparison.Ordinal))
            {
                var activeRika = _actors.Values.FirstOrDefault(a =>
                    a.IsSummon && a.OwnerEntityId == actor.EntityId && a.IsRikaToggleGuardian && a.Hp > 0);
                if (activeRika is not null && activeRika.SummonExpiresAtTick > CurrentTick && activeRika.SummonExpiresAtTick != ulong.MaxValue)
                {
                    var remMs = TicksRemainingToMs(activeRika.SummonExpiresAtTick);
                    var totMs = ResolveTrackedTotalMs("passive_rika_active", remMs, 15_000);
                    entries.Add(new ActiveEffectWireEntry(
                        "passive_rika_active",
                        Category: 1,
                        title,
                        "ATIVA: -20% de dano recebido | Guardia atacando ate 5 inimigos simultaneamente!",
                        sid,
                        "#E879F9",
                        remMs,
                        totMs));
                }
                else
                {
                    entries.Add(new ActiveEffectWireEntry(
                        $"passive_{sid}",
                        Category: 1,
                        title,
                        "Passiva Permanente (0 Mana): manifesta a Guardia automaticamente ao sofrer ataque (-20% dano recebido).",
                        sid,
                        "#C084FC",
                        0,
                        0));
                }
            }
            else
            {
                var desc = content.Glossary.Resolve(sk.DescriptionKey);
                entries.Add(new ActiveEffectWireEntry(
                    $"passive_{sid}",
                    Category: 1,
                    title,
                    desc,
                    sid,
                    "#A78BFA",
                    0,
                    0));
            }
        }

        // 2. Passivas Ativas / Toggles Ligados (Ligar/Desligar)
        foreach (var kv in actor.ActiveSustainedToggles.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var st = kv.Value;
            var title = content.Skills.TryGetValue(st.SkillId, out var sk)
                ? content.Glossary.Resolve(sk.NameKey)
                : st.SkillId;
            var elapsedSec = Math.Max(0.0, (CurrentTick - st.ActivatedAtTick) / (double)SimClock.TickRateHz);
            var upkeepParts = new List<string>();
            if (st.Spec.ResourceDrainPerSecond > 0 || st.Spec.ResourceDrainRampPerSecond > 0)
            {
                var mp = st.Spec.ResourceDrainPerSecond + (st.Spec.ResourceDrainRampPerSecond * elapsedSec);
                if (st.Spec.MaxResourceDrainPerSecond > 0) mp = Math.Min(mp, st.Spec.MaxResourceDrainPerSecond);
                upkeepParts.Add($"{Math.Max(1, (int)Math.Round(mp))} MP/s");
            }
            if (st.Spec.HpDrainPerSecond > 0 || st.Spec.HpDrainRampPerSecond > 0)
            {
                var hp = st.Spec.HpDrainPerSecond + (st.Spec.HpDrainRampPerSecond * elapsedSec);
                if (st.Spec.MaxHpDrainPerSecond > 0) hp = Math.Min(hp, st.Spec.MaxHpDrainPerSecond);
                upkeepParts.Add($"{Math.Max(1, (int)Math.Round(hp))} HP/s");
            }
            if (st.ReservedMaxHpApplied > 0) upkeepParts.Add($"-{st.ReservedMaxHpApplied} HP Max");
            if (st.ReservedMaxResourceApplied > 0) upkeepParts.Add($"-{st.ReservedMaxResourceApplied} MP Max");

            var effectSummary = st.SkillId switch
            {
                "infinito_barreira_assintotica" => "Barreira Assintotica: imunidade a ataques nao-dominio",
                "relampago_velocidade_divina" => "+85% Vel. Ataque, +20% Esquiva e contra-ataque automatico",
                "escarlate_tempo_imperador" => "+45% Correntes, +25% Dano, +35% Tempo/Efeito Buff-Debuff, +25% Arm./RM/Tenacidade",
                "sombras_roda_adaptacao" => $"Roda Dourada ativa ({actor.WheelAdaptationBySignature.Count} adaptacao(oes) registrada(s), +12% HP por giro)",
                "abissal_massa_devoradora" => "Miasma em area drenando HP e Mana dos inimigos proximos",
                "porao_sala_tesouro" => $"Gerador automatico de reliquias ligado (0 Mana | {actor.PoraoRelics.Count}/{LiveActorState.MaxPoraoRelics} no Porao)",
                _ => sk is not null ? content.Glossary.Resolve(sk.DescriptionKey) : "Habilidade sustentada ligada"
            };
            var details = upkeepParts.Count > 0
                ? $"{effectSummary} | Custo: {string.Join(", ", upkeepParts)}"
                : effectSummary;

            entries.Add(new ActiveEffectWireEntry(
                $"toggle_{st.SkillId}",
                Category: 2,
                title,
                details,
                st.SkillId,
                "#2DD4BF",
                0,
                0));
        }

        // 2B. Toggles Absolutos do Arconte da Origem (Skills 1, 2, 3, 9, 10, 12, 16) + Bênção dos Panteões (Skill 17)
        if (actor.ArchonInfiniteStatsActive)
            entries.Add(new ActiveEffectWireEntry("archon_t1", 2, "Fonte Inesgotavel", "Todos os 24 atributos travados no infinito (∞) | Imune a reducoes.", "arconte_fonte_inesgotavel", "#FFFBEB", 0, 0));
        if (actor.ArchonSubmissionAuraActive)
            entries.Add(new ActiveEffectWireEntry("archon_t2", 2, "Decreto de Submissao", "Aura absoluta: todos os hostis e chefes na tela ajoelhados + projeteis anulados.", "arconte_decreto_submissao", "#FDE047", 0, 0));
        if (actor.ArchonSixPathsActive)
            entries.Add(new ActiveEffectWireEntry("archon_t3", 2, "Heranca dos Seis Caminhos", "Sol + Lua ativos (9 Esferas, Voo, Percepcao Absoluta, Barra Alt+1..9).", "arconte_heranca_seis_caminhos", "#FB923C", 0, 0));
        if (actor.ArchonInviolableActive)
            entries.Add(new ActiveEffectWireEntry("archon_t9", 2, "Existencia Inviolavel", "Prioridade Maxima: IMORTAL a todo dano/CC/OHKO + Retaliacao x7!", "arconte_existencia_inviolavel", "#FEF08A", 0, 0));
        if (actor.ArchonDragonDiveActive)
            entries.Add(new ActiveEffectWireEntry("archon_t10", 2, "Chuva de Dragoes Celestiais", "Dragoes dourados chovem sem parar ignorando defesas e imunidades.", "arconte_chuva_dragoes", "#FACC15", 0, 0));
        if (actor.ArchonTrueInvisibilityActive)
            entries.Add(new ActiveEffectWireEntry("archon_t12", 2, "Veu do Inexistente", "Invisibilidade REAL server-side: ninguem te ve ou detecta; atacar nao quebra.", "arconte_veu_inexistente", "#E2E8F0", 0, 0));
        if (actor.ArchonEternalFlameAuraActive)
            entries.Add(new ActiveEffectWireEntry("archon_t16", 2, "Chama Eterna", "Aura de calor: inimigos pegam fogo inextinguivel (+15%/s sem teto).", "arconte_chama_eterna", "#F97316", 0, 0));
        if (CurrentTick < actor.ArchonPantheonBlessingUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.ArchonPantheonBlessingUntilTick);
            var totMs = ResolveTrackedTotalMs("archon_bencao_panteoes", remMs, 300_000);
            entries.Add(new ActiveEffectWireEntry("archon_bencao_panteoes", 0, "Bencao de Todos os Panteoes", "Todos os buffs do jogo no maximo em voce e todas as suas invocacoes (5:00).", "arconte_bencao_panteoes", "#FEF08A", remMs, totMs));
        }

        // 3. Buffs Temporários (com barra perimetral decrescente de 100% -> 0%)

        // 3A. Domínio Espacial próprio ativo
        var ownAnimeDom = _animeDomains.FirstOrDefault(d => d.OwnerEntityId == actor.EntityId && CurrentTick < d.ExpiresAtTick);
        if (ownAnimeDom is not null)
        {
            var remMs = TicksRemainingToMs(ownAnimeDom.ExpiresAtTick);
            var totMs = (uint)Math.Max(remMs, ownAnimeDom.TotalDurationTicks * SimClock.TickDurationMs);
            activeTimedIds.Add("buff_own_domain");
            var title = content.Skills.TryGetValue(ownAnimeDom.SkillId, out var dSk)
                ? content.Glossary.Resolve(dSk.NameKey)
                : "Expansao de Dominio";
            var barrierTxt = ownAnimeDom.IsOpenBarrier
                ? "Barreira Aberta (entrada/saida livre)"
                : "Barreira Fechada (prende inimigos dentro)";
            entries.Add(new ActiveEffectWireEntry(
                "buff_own_domain",
                Category: 0,
                title,
                $"Dominio ativo (Raio {ownAnimeDom.EffectiveRadiusSqm} SQMs) | {barrierTxt}.",
                ownAnimeDom.SkillId,
                ownAnimeDom.IsOpenBarrier ? "#F87171" : "#818CF8",
                remMs,
                totMs));
        }

        // 3B. Estado Zona (Black Flash)
        if (CurrentTick < actor.AnimeZoneUntilTick && !actor.ActiveSustainedToggles.Values.Any(t => t.GrantsZoneState))
        {
            var remMs = TicksRemainingToMs(actor.AnimeZoneUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_zone", remMs, 8000);
            entries.Add(new ActiveEffectWireEntry(
                "buff_zone",
                Category: 0,
                "Zona (Faisca Negra)",
                "+20% Chance Critica, +25% Vel. Ataque, +20% Regen. Energia, +15% Sorte e +15% Reset de Skill!",
                "divergente_faisca_negra",
                "#FB7185",
                remMs,
                totMs));
        }

        // 3C. Forma Adulta / Aura de Dano Persistente (ex.: Voto Absoluto do Gon)
        if (CurrentTick < actor.AnimeOutputDamageMultiplierUntilTick && actor.AnimeOutputDamageMultiplier > 1.05)
        {
            var remMs = TicksRemainingToMs(actor.AnimeOutputDamageMultiplierUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_vow_form", remMs, 10_000);
            var pctDmg = (int)Math.Round((actor.AnimeOutputDamageMultiplier - 1.0) * 100);
            var details = actor.AnimeOutputDamageMultiplier >= 1.5
                ? $"+{pctDmg}% Dano, +70% Vel. Ataque, +35% Penetracao de Defesa e +40% Dano Critico!"
                : $"+{pctDmg}% Dano de habilidades e ataques.";
            entries.Add(new ActiveEffectWireEntry(
                "buff_vow_form",
                Category: 0,
                "Voto de Poder Absoluto",
                details,
                "triade_voto_absoluto",
                "#F59E0B",
                remMs,
                totMs));
        }

        // 3D. Status Absorvidos (Uzumaki do Geto)
        if (CurrentTick < actor.UzumakiStatsBuffUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.UzumakiStatsBuffUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_uzumaki_stats", remMs, 20_000);
            var critPct = (int)Math.Round(actor.UzumakiAbsorbedCritBonus * 100);
            entries.Add(new ActiveEffectWireEntry(
                "buff_uzumaki_stats",
                Category: 0,
                "Poder Absorvido (Espiral)",
                $"Atributos absorvidos das invocacoes sacrificadas: +{actor.UzumakiAbsorbedMaxHpBonus} HP, +{actor.UzumakiAbsorbedAttackBonus} ATQ, +{actor.UzumakiAbsorbedDefenseBonus} DEF, +{critPct}% Crit e todos os status secundarios!",
                "acervo_espiral_maxima",
                "#C084FC",
                remMs,
                totMs));
        }

        // 3E. Barreira Reflexiva (Decreto: Retorne! do Zagred)
        if (CurrentTick < actor.ReflectiveWordBarrierUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.ReflectiveWordBarrierUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_word_reflect", remMs, 3000);
            entries.Add(new ActiveEffectWireEntry(
                "buff_word_reflect",
                Category: 0,
                "Decreto: Retorne!",
                "Barreira reflexiva ativa: reflete 115% dos golpes recebidos de volta ao atacante!",
                "abissal_decreto_retorne",
                "#A855F7",
                remMs,
                totMs));
        }

        // 3F. Furtividade Verdadeira (Textura Enganosa / Coelhos)
        if (CurrentTick < actor.TrueStealthUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.TrueStealthUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_true_stealth", remMs, 2500);
            entries.Add(new ActiveEffectWireEntry(
                "buff_true_stealth",
                Category: 0,
                "Furtividade Verdadeira",
                "Invisivel para inimigos e +20% Chance de Esquiva enquanto oculto.",
                "elastico_textura_enganosa",
                "#EC4899",
                remMs,
                totMs));
        }

        // 3G. Skill Copiada Carregada (Mímica do Yuta)
        if (!string.IsNullOrWhiteSpace(actor.ActiveMimicCopiedSkillId) &&
            CurrentTick < actor.ActiveMimicCopiedSkillUntilTick &&
            content.Skills.TryGetValue(actor.ActiveMimicCopiedSkillId, out var mimicSk))
        {
            var remMs = TicksRemainingToMs(actor.ActiveMimicCopiedSkillUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_yuta_mimic", remMs, 20_000);
            var mimicName = content.Glossary.Resolve(mimicSk.NameKey);
            entries.Add(new ActiveEffectWireEntry(
                "buff_yuta_mimic",
                Category: 0,
                $"Copia: {mimicName}",
                $"Proxima ativacao da Mimica disparara [{mimicName}]!",
                mimicSk.Id,
                "#38BDF8",
                remMs,
                totMs));
        }

        // 3H. Escudo / Barreira ativa
        if (actor.ShieldHp > 0 && CurrentTick < actor.ShieldUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.ShieldUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_shield", remMs, 4000);
            entries.Add(new ActiveEffectWireEntry(
                "buff_shield",
                Category: 0,
                "Escudo Protetor",
                $"Absorve ate {actor.ShieldHp} pontos de dano recebido.",
                null,
                "#60A5FA",
                remMs,
                totMs));
        }

        // 3I. Aceleração / Haste
        if (actor.ActiveSpeedEffectMultiplier > 1.01 && CurrentTick < actor.ActiveSpeedEffectUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.ActiveSpeedEffectUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_haste", remMs, 4000);
            var pct = (int)Math.Round((actor.ActiveSpeedEffectMultiplier - 1.0) * 100);
            entries.Add(new ActiveEffectWireEntry(
                "buff_haste",
                Category: 0,
                "Aceleracao (Haste)",
                $"+{pct}% Velocidade de Movimento temporaria.",
                null,
                "#FACC15",
                remMs,
                totMs));
        }

        // 3J. Contramedida de Domínio (ex.: Domínio Simples)
        if (actor.ActiveDomainCountermeasure != DomainCountermeasureKind.None && CurrentTick < actor.DomainCountermeasureUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.DomainCountermeasureUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_domain_counter", remMs, 6000);
            entries.Add(new ActiveEffectWireEntry(
                "buff_domain_counter",
                Category: 0,
                "Contramedida de Dominio",
                "Anula o acerto garantido de Expansoes de Dominio inimigas enquanto ativa.",
                null,
                "#22D3EE",
                remMs,
                totMs));
        }

        // 3K. Postura de Parry / Jackpot Imortal
        if (CurrentTick < actor.ParryUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.ParryUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_parry", remMs, 1500);
            entries.Add(new ActiveEffectWireEntry(
                "buff_parry",
                Category: 0,
                "Postura de Parry",
                "Bloqueia e contra-ataca o proximo golpe recebido.",
                null,
                "#FBBF24",
                remMs,
                totMs));
        }
        if (CurrentTick < actor.JackpotImmortalUntilTick)
        {
            var remMs = TicksRemainingToMs(actor.JackpotImmortalUntilTick);
            var totMs = ResolveTrackedTotalMs("buff_jackpot", remMs, 8000);
            entries.Add(new ActiveEffectWireEntry(
                "buff_jackpot",
                Category: 0,
                "Jackpot Imortal",
                "Imortalidade temporaria contra golpes nao-atomicos e energia maxima!",
                null,
                "#4ADE80",
                remMs,
                totMs));
        }

        // Limpa registros de duração máxima de buffs já encerrados (para a próxima ativação recomeçar 100% cheia!)
        if (actor.ActiveEffectTotalDurationMs.Count > 0)
        {
            foreach (var oldKey in actor.ActiveEffectTotalDurationMs.Keys.Where(k => !activeTimedIds.Contains(k)).ToList())
                actor.ActiveEffectTotalDurationMs.Remove(oldKey);
        }

        var liveStats = BuildLiveStatsSnapshot(actor, content);
        return new ActorActiveEffectsSyncPacket(entries, liveStats);
    }

    public List<LiveStatSnapshotWireEntry> BuildLiveStatsSnapshot(LiveActorState actor, ImmutableWorldContent content)
    {
        var rules = content.AttributeRules;
        var bonuses = AttributeScalingEngine.Compute(actor.AllocatedAttributes, rules);
        var hasUzu = CurrentTick < actor.UzumakiStatsBuffUntilTick;

        var uzuHp = hasUzu ? actor.UzumakiAbsorbedMaxHpBonus : 0;
        var uzuMp = hasUzu ? actor.UzumakiAbsorbedMaxResourceBonus : 0;
        var uzuAtk = hasUzu ? actor.UzumakiAbsorbedAttackBonus : 0;
        var uzuDef = hasUzu ? actor.UzumakiAbsorbedDefenseBonus : 0;
        var uzuMagicDef = hasUzu ? actor.UzumakiAbsorbedMagicDefenseBonus : 0;
        var uzuAgi = hasUzu ? actor.UzumakiAbsorbedAgilityBonus : 0;

        var reservedHp = 0;
        var reservedMp = 0;
        foreach (var st in actor.ActiveSustainedToggles.Values)
        {
            reservedHp += st.ReservedMaxHpApplied;
            reservedMp += st.ReservedMaxResourceApplied;
        }

        static int PctTenth(double ratio) => (int)Math.Round(ratio * 1000.0);
        static LiveStatSnapshotWireEntry MakeRow(StatAttribute attr, int baseVal, int totVal, byte unitKind)
        {
            var delta = totVal - baseVal;
            return new((byte)attr, baseVal, delta, baseVal + delta, unitKind);
        }

        var list = new List<LiveStatSnapshotWireEntry>(24);

        // 0. Ataque (Might)
        var baseAtk = Math.Max(0, actor.BaseAttackPower - uzuAtk);
        var totAtk = Math.Max(0, actor.BaseAttackPower + actor.EnergyArmorCoAttackBonus);
        list.Add(MakeRow(StatAttribute.Might, baseAtk, totAtk, 0));

        // 1. Vida Máxima (Fortitude)
        var baseHp = Math.Max(1, actor.MaxHp - uzuHp + reservedHp);
        var totHp = actor.MaxHp;
        list.Add(MakeRow(StatAttribute.Fortitude, baseHp, totHp, 0));

        // 10. Regen. de Vida (VitalRegen)
        var baseHpRegen = 2 + Math.Max(0, bonuses.HpRegenPerSecBonus);
        var totHpRegen = 2 + Math.Max(0, actor.AttributeHpRegenBonus);
        list.Add(MakeRow(StatAttribute.VitalRegen, baseHpRegen, totHpRegen, 2));

        // 7. Energia Máxima (MaxEnergy)
        var baseMp = Math.Max(1, actor.MaxPrimaryResource - uzuMp + reservedMp);
        var totMp = actor.MaxPrimaryResource;
        list.Add(MakeRow(StatAttribute.MaxEnergy, baseMp, totMp, 0));

        // 3. Regen. de Energia (Willpower)
        var baseMpRegen = Math.Max(5, actor.TreeEnergyRegenPerSecond) + Math.Max(0, bonuses.EnergyRegenPerSecBonus);
        var totMpRegen = Math.Max(5, actor.TreeEnergyRegenPerSecond) + Math.Max(0, actor.AttributeEnergyRegenBonus);
        if (CurrentTick < actor.AnimeZoneUntilTick)
            totMpRegen = (int)Math.Round(totMpRegen * 1.20);
        list.Add(MakeRow(StatAttribute.Willpower, baseMpRegen, totMpRegen, 2));

        // 2. Poder de Skill (Focus)
        var baseSkillPow = PctTenth(bonuses.SkillPowerBonus);
        var extraFormDmg = (CurrentTick < actor.AnimeOutputDamageMultiplierUntilTick && actor.AnimeOutputDamageMultiplier > 1.0)
            ? (actor.AnimeOutputDamageMultiplier - 1.0)
            : 0.0;
        var empDmg = HasEmperorTimeActive(actor) ? 0.25 : 0.0;
        var totSkillPow = PctTenth(actor.AttributeDamageMultiplierBonus + extraFormDmg + empDmg);
        list.Add(MakeRow(StatAttribute.Focus, baseSkillPow, totSkillPow, 1));

        // 9. Vel. de Ataque (AttackSpeed)
        var baseAs = PctTenth(bonuses.AttackSpeedBonus);
        var totAs = PctTenth(GetEffectiveAttackSpeedBonus(actor));
        list.Add(MakeRow(StatAttribute.AttackSpeed, baseAs, totAs, 1));

        // 6. Armadura Física (Defense)
        var defMult = GetEffectiveDefenseMultiplier(actor);
        var baseArm = Math.Max(0, actor.BaseDefense - uzuDef);
        var totArm = (int)Math.Round(actor.BaseDefense * defMult);
        list.Add(MakeRow(StatAttribute.Defense, baseArm, totArm, 0));

        // 12. Resistência Mágica (MagicResist)
        var rawMr = actor.BaseMagicDefense > 0 ? actor.BaseMagicDefense : actor.BaseDefense;
        var baseMr = Math.Max(0, rawMr - uzuMagicDef);
        var totMr = (int)Math.Round(rawMr * defMult);
        list.Add(MakeRow(StatAttribute.MagicResist, baseMr, totMr, 0));

        // 5. Chance Crítica (Precision — inclui a Sorte permanente no valor base, deixando apenas buffs/debuffs temporários no delta!)
        var baseCritRaw = 0.10 + bonuses.CritChanceBonus + actor.TreeEffects.CritChanceBonus;
        if (bonuses.LuckBonus > 0.0)
            baseCritRaw = (baseCritRaw * (1.0 + (bonuses.LuckBonus * 0.25))) + (bonuses.LuckBonus * 0.12);
        var baseCrit = PctTenth(Math.Clamp(baseCritRaw, 0.05, 0.90));
        var totCrit = PctTenth(GetEffectiveCritChance(actor));
        list.Add(MakeRow(StatAttribute.Precision, baseCrit, totCrit, 1));

        // 11. Dano Crítico (CritDamage)
        var baseCritDmg = PctTenth(1.50 + bonuses.CritDamageBonus);
        var totCritDmg = PctTenth(1.50 + GetEffectiveCritDamageBonus(actor));
        list.Add(MakeRow(StatAttribute.CritDamage, baseCritDmg, totCritDmg, 1));

        // 8. Redução de Recarga (CooldownHaste)
        var baseCdr = PctTenth(Math.Clamp(bonuses.CooldownReductionRatio + actor.ItemSynergyCooldownReductionRatio, 0.0, 0.78));
        var totCdr = PctTenth(Math.Clamp(actor.AttributeCooldownReductionRatio + actor.ItemSynergyCooldownReductionRatio, 0.0, 0.78));
        list.Add(MakeRow(StatAttribute.CooldownHaste, baseCdr, totCdr, 1));

        // 4. Vel. de Movimento (Agility — inclui buffs Haste (+) e debuffs Slow (-)!)
        var baseAgiRaw = Math.Max(0, actor.Agility - uzuAgi) * rules.MoveSpeedRawPerPoint;
        var baseMoveBonus = AttributeScalingEngine.ComputeHyperbolicRate(baseAgiRaw, rules.MoveSpeedMaxBonus, rules.MoveSpeedHalfPointK);
        var curAgiRaw = Math.Max(0, actor.Agility) * rules.MoveSpeedRawPerPoint;
        var curMoveBonus = AttributeScalingEngine.ComputeHyperbolicRate(curAgiRaw, rules.MoveSpeedMaxBonus, rules.MoveSpeedHalfPointK);
        var speedMultEffect = (CurrentTick < actor.ActiveSpeedEffectUntilTick && Math.Abs(actor.ActiveSpeedEffectMultiplier - 1.0) > 0.005)
            ? (actor.ActiveSpeedEffectMultiplier - 1.0)
            : 0.0;
        var empSpeed = HasEmperorTimeActive(actor) ? 0.20 : 0.0;
        var baseMoveTenth = PctTenth(baseMoveBonus);
        var totMoveTenth = PctTenth(curMoveBonus + speedMultEffect + empSpeed);
        list.Add(MakeRow(StatAttribute.Agility, baseMoveTenth, totMoveTenth, 1));

        // 13. Roubo de Vida (Lifesteal)
        var baseLs = PctTenth(Math.Clamp(bonuses.LifestealRatio + actor.TreeEffects.LifestealRatio, 0.0, 0.50));
        var totLs = PctTenth(Math.Clamp(actor.AttributeLifestealRatio + actor.TreeEffects.LifestealRatio, 0.0, 0.50));
        list.Add(MakeRow(StatAttribute.Lifesteal, baseLs, totLs, 1));

        // 14. Tenacidade (Tenacity)
        var baseTen = PctTenth(bonuses.TenacityRatio);
        var totTen = PctTenth(GetEffectiveTenacityRatio(actor));
        list.Add(MakeRow(StatAttribute.Tenacity, baseTen, totTen, 1));

        // 15. Penetração de Defesa (DefensePenetration)
        var basePen = PctTenth(bonuses.DefensePenetrationRatio);
        var totPen = PctTenth(GetEffectiveDefensePenetration(actor));
        list.Add(MakeRow(StatAttribute.DefensePenetration, basePen, totPen, 1));

        // 16. Poder de Invocação (SummonPower)
        var baseSumPow = PctTenth(bonuses.SummonPowerBonus);
        var totSumPow = PctTenth(actor.AttributeSummonPowerBonus);
        list.Add(MakeRow(StatAttribute.SummonPower, baseSumPow, totSumPow, 1));

        // 20. Tempo de Invocação (SummonDuration)
        var baseSumDur = PctTenth(bonuses.SummonDurationBonus);
        var totSumDur = PctTenth(actor.AttributeSummonDurationBonus);
        list.Add(MakeRow(StatAttribute.SummonDuration, baseSumDur, totSumDur, 1));

        // 17. Esquiva (Evasion — inclui Sorte permanente no base!)
        var baseEvaRaw = Math.Max(0.0, bonuses.EvasionChance);
        if (bonuses.LuckBonus > 0.0)
            baseEvaRaw = (baseEvaRaw * (1.0 + (bonuses.LuckBonus * 0.20))) + (bonuses.LuckBonus * 0.10);
        var baseEva = PctTenth(Math.Clamp(baseEvaRaw, 0.0, 0.65));
        var totEva = PctTenth(GetEffectiveEvasionChance(actor));
        list.Add(MakeRow(StatAttribute.Evasion, baseEva, totEva, 1));

        // 18. Tempo Buff/Debuff (StatusDuration)
        var baseStDur = PctTenth(bonuses.StatusDurationBonus);
        var totStDur = PctTenth(GetEffectiveStatusDurationBonus(actor));
        list.Add(MakeRow(StatAttribute.StatusDuration, baseStDur, totStDur, 1));

        // 19. Efeito Buff/Debuff (StatusPotency)
        var baseStPot = PctTenth(bonuses.StatusPotencyBonus);
        var totStPot = PctTenth(GetEffectiveStatusPotencyBonus(actor));
        list.Add(MakeRow(StatAttribute.StatusPotency, baseStPot, totStPot, 1));

        // 21. Área de Efeito (AreaSize)
        var baseArea = PctTenth(bonuses.AreaSizeBonus);
        var totArea = PctTenth(GetEffectiveAreaSizeBonus(actor));
        list.Add(MakeRow(StatAttribute.AreaSize, baseArea, totArea, 1));

        // 22. Reset de Skill (SkillResetChance — inclui Sorte permanente no base!)
        var baseResetRaw = Math.Max(0.0, bonuses.SkillResetChance);
        if (bonuses.LuckBonus > 0.0)
            baseResetRaw = (baseResetRaw * (1.0 + (bonuses.LuckBonus * 0.35))) + (bonuses.LuckBonus * 0.08);
        var baseReset = PctTenth(Math.Clamp(baseResetRaw, 0.0, 0.35));
        var totReset = PctTenth(GetEffectiveSkillResetChance(actor));
        list.Add(MakeRow(StatAttribute.SkillResetChance, baseReset, totReset, 1));

        // 23. Sorte (Luck)
        var baseLuck = PctTenth(bonuses.LuckBonus);
        var totLuck = PctTenth(GetEffectiveLuckBonus(actor));
        list.Add(MakeRow(StatAttribute.Luck, baseLuck, totLuck, 1));

        return list;
    }

    public ActorSpecialKitSyncPacket BuildSpecialKitSyncPacket(LiveActorState actor, ImmutableWorldContent? content = null)
    {
        var copiedIds = actor.GetOrderedCopiedSkillIds();
        var deployedBySpiritId = new Dictionary<string, LiveActorState>(StringComparer.Ordinal);
        foreach (var sum in _actors.Values)
        {
            if (sum.IsSummon && sum.OwnerEntityId == actor.EntityId && sum.Hp > 0 && !string.IsNullOrEmpty(sum.CapturedSpiritId))
                deployedBySpiritId[sum.CapturedSpiritId] = sum;
        }

        var spirits = new List<CapturedSpiritWireEntry>(actor.CapturedSpirits.Count);
        foreach (var sp in actor.CapturedSpirits)
        {
            var isDeployed = deployedBySpiritId.TryGetValue(sp.SpiritId, out var liveSum);
            var curHp = isDeployed && liveSum is not null ? Math.Clamp(liveSum.Hp, 0, Math.Max(1, liveSum.MaxHp)) : sp.CurrentHp;
            var maxHp = isDeployed && liveSum is not null ? Math.Max(1, liveSum.MaxHp) : Math.Max(1, sp.MaxHp);
            spirits.Add(new CapturedSpiritWireEntry(
                sp.SpiritId,
                sp.DisplayName,
                sp.Level,
                sp.OutfitId,
                curHp,
                maxHp,
                isDeployed,
                sp.SkillIds?.Count ?? 0));
        }

        var poraoList = new List<PoraoRelicWireEntry>(actor.PoraoRelics.Count);
        foreach (var r in actor.PoraoRelics)
            poraoList.Add(new PoraoRelicWireEntry(r.RelicId, r.GlitchSeed));

        var genActive = actor.ActiveSustainedToggles.ContainsKey("porao_sala_tesouro");
        uint nextGenMs = 0;
        if (genActive && actor.NextPoraoRelicGenTick > CurrentTick)
            nextGenMs = (uint)Math.Min(uint.MaxValue, (actor.NextPoraoRelicGenTick - CurrentTick) * SimClock.TickDurationMs);

        var effContent = content ?? _contentStore.Current;
        var prof = ComputePoraoSynergyProfile(actor, effContent);
        var activeFamiliars = ComputeActivePoraoFamiliars(actor, effContent);
        var nextRep = (sbyte)(actor.PoraoRelics.Count < LiveActorState.MaxPoraoRelics
            ? actor.PoraoRelics.Count
            : Math.Clamp(actor.PoraoFifoCursor, 0, LiveActorState.MaxPoraoRelics - 1));

        return new ActorSpecialKitSyncPacket(
            copiedIds,
            actor.SelectedTenShadowIndex,
            spirits,
            poraoList,
            actor.SelectedPoraoSlotIndex,
            nextRep,
            nextGenMs,
            genActive,
            string.IsNullOrEmpty(prof.ActiveTransformationsText) ? null : prof.ActiveTransformationsText,
            activeFamiliars,
            prof.HasHolyMantle && actor.HolyMantleShieldUp);
    }

    private void StepSyncPlayerActiveEffectsHud(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        for (var pi = 0; pi < _humanPlayerActors.Count; pi++)
        {
            var actor = _humanPlayerActors[pi];

            var pkt = BuildActiveEffectsSyncPacket(actor, content);
            var sb = new StringBuilder(128);
            var hasTimed = false;
            for (var i = 0; i < pkt.Effects.Count; i++)
            {
                var e = pkt.Effects[i];
                sb.Append(e.EffectId).Append('|').Append(e.Category).Append('|').Append(e.Title).Append('|').Append(e.Details).Append('|').Append(e.TotalDurationMs).Append(';');
                if (e.TotalDurationMs > 0)
                    hasTimed = true;
            }
            if (pkt.LiveStats is not null)
            {
                sb.Append('#');
                for (var i = 0; i < pkt.LiveStats.Count; i++)
                {
                    var s = pkt.LiveStats[i];
                    sb.Append(s.StatCode).Append(':').Append(s.BaseValue).Append('/').Append(s.BuffDelta).Append('/').Append(s.TotalValue).Append(',');
                }
            }
            var sig = sb.ToString();
            var changed = !string.Equals(sig, actor.LastSyncedActiveEffectsSignature, StringComparison.Ordinal);
            var periodicTimedRefresh = hasTimed && (CurrentTick - actor.LastSyncedActiveEffectsTick >= 10);

            if (changed || periodicTimedRefresh)
            {
                actor.LastSyncedActiveEffectsSignature = sig;
                actor.LastSyncedActiveEffectsTick = CurrentTick;
                outbox.Add(new OutboundEnvelope(actor.EntityId, pkt));
            }

            // Sincroniza também os subsistemas especiais de kit (Skills Copiadas do Yuta, Sombra Selecionada do Megumi, Acervo do Geto e Relíquias do Porão)
            var kitPkt = BuildSpecialKitSyncPacket(actor, content);
            var ksb = new StringBuilder(128);
            ksb.Append(kitPkt.SelectedTenShadowIndex).Append('|')
               .Append(kitPkt.SelectedPoraoSlotIndex).Append('|')
               .Append(kitPkt.PoraoNextReplaceSlotIndex).Append('|')
               .Append(kitPkt.PoraoGeneratorActive ? '1' : '0').Append('|')
               .Append(kitPkt.NextPoraoRelicMs / 1000u).Append('|')
               .Append(kitPkt.PoraoActiveTransformations ?? string.Empty).Append('|');
            for (var i = 0; i < kitPkt.CopiedSkillIds.Count; i++)
                ksb.Append(kitPkt.CopiedSkillIds[i]).Append(',');
            ksb.Append('|');
            for (var i = 0; i < kitPkt.CapturedSpirits.Count; i++)
            {
                var sp = kitPkt.CapturedSpirits[i];
                ksb.Append(sp.SpiritId).Append(':').Append(sp.CurrentHp).Append('/').Append(sp.MaxHp).Append(':').Append(sp.IsDeployed ? '1' : '0').Append(';');
            }
            ksb.Append('|');
            if (kitPkt.PoraoRelics is not null)
            {
                for (var i = 0; i < kitPkt.PoraoRelics.Count; i++)
                    ksb.Append(kitPkt.PoraoRelics[i].RelicId).Append('#').Append(kitPkt.PoraoRelics[i].GlitchSeed).Append(',');
            }
            ksb.Append('|').Append(kitPkt.HolyMantleShieldUp ? '1' : '0').Append('|');
            if (kitPkt.ActivePoraoFamiliars is not null)
            {
                for (var i = 0; i < kitPkt.ActivePoraoFamiliars.Count; i++)
                    ksb.Append(kitPkt.ActivePoraoFamiliars[i].RelicId).Append(':').Append(kitPkt.ActivePoraoFamiliars[i].FamiliarKind).Append(',');
            }
            var kitSig = ksb.ToString();
            if (!string.Equals(kitSig, actor.LastSyncedSpecialKitSignature, StringComparison.Ordinal))
            {
                actor.LastSyncedSpecialKitSignature = kitSig;
                outbox.Add(new OutboundEnvelope(actor.EntityId, kitPkt));
            }
        }
    }
}
