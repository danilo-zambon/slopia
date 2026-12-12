using SadConsole;
using SadRogue.Primitives;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Client.UI;

internal sealed class CombatUnitAnimState
{
    public double LungeTimer;
    public double LungeDuration = 0.36;
    public int LungeDirection; // +1 (esquerda->direita) ou -1 (direita->esquerda)
    public double HitFlashTimer;
    public double DefendPulseTimer;
    public double TransformPulseTimer;
}

internal sealed class CombatFxSprite
{
    public required QudGlyph Glyph { get; init; }
    public Color Color { get; init; }
    public Color? Background { get; init; }
    public double StartX { get; init; }
    public double StartY { get; init; }
    public double EndX { get; init; }
    public double EndY { get; init; }
    public double Delay { get; init; }
    public double Elapsed { get; set; }
    public double Duration { get; init; } = 0.35;
}

internal sealed class FloatingCombatPopup
{
    public required string Text { get; init; }
    public Color Color { get; init; }
    public int UiX { get; init; }
    public int BaseUiY { get; init; }
    public double Elapsed { get; set; }
    public double Duration { get; init; } = 1.15;
}

/// <summary>
/// Motor de animação de combate BTA com palco lateral 32×11 em sprites 32×32 de alta definição:
/// - Seleção de inimigo alinhada SOBRE o sprite do alvo (com moldura lateral > <)
/// - Animações próprias para cada mecânica: Corte, Fogo, Gelo, Raio, Meteoro, Expansão de Domínio,
///   Invocação, Transformação, Dreno/Roubo, Cura, Escudo, Contra-Postura, Marca, Cargas, Maldição,
///   Cronomancia e Anomalia!
/// </summary>
public sealed class BattleStageAnimator
{
    public const int StageCols = 32;
    public const int StageRows = 11;

    private readonly Dictionary<string, CombatUnitAnimState> _unitStates = new(StringComparer.Ordinal);
    private readonly List<CombatFxSprite> _activeFx = [];
    private readonly List<FloatingCombatPopup> _popups = [];

    private string? _lastBattleId;
    private long _lastProcessedVisualSeq;
    private double _shakeTimer;
    private double _domainFlashTimer;
    private Color _domainFlashColor = new(34, 14, 52);
    private double _elapsed;

    public Action<BattleVisualEventDto>? OnVisualEvent { get; set; }

    // 6 posições aliadas (4 jogadores + até 2 invocações) e 4 posições inimigas
    private static readonly (int X, int Y)[] AllySlots = [(6, 5), (4, 3), (4, 8), (8, 7), (10, 4), (10, 8)];
    private static readonly (int X, int Y)[] EnemySlots = [(24, 5), (26, 3), (26, 8), (22, 7)];

    public void Reset()
    {
        _unitStates.Clear();
        _activeFx.Clear();
        _popups.Clear();
        _lastBattleId = null;
        _lastProcessedVisualSeq = 0;
        _shakeTimer = 0;
        _domainFlashTimer = 0;
    }

    public void Update(double deltaSeconds, BattleSnapshotDto battle, string selfId)
    {
        _elapsed += deltaSeconds;

        if (_lastBattleId != battle.BattleId)
        {
            Reset();
            _lastBattleId = battle.BattleId;
        }

        if (_shakeTimer > 0)
            _shakeTimer = Math.Max(0, _shakeTimer - deltaSeconds);
        if (_domainFlashTimer > 0)
            _domainFlashTimer = Math.Max(0, _domainFlashTimer - deltaSeconds);

        foreach (var st in _unitStates.Values)
        {
            if (st.LungeTimer > 0) st.LungeTimer = Math.Max(0, st.LungeTimer - deltaSeconds);
            if (st.HitFlashTimer > 0) st.HitFlashTimer = Math.Max(0, st.HitFlashTimer - deltaSeconds);
            if (st.DefendPulseTimer > 0) st.DefendPulseTimer = Math.Max(0, st.DefendPulseTimer - deltaSeconds);
            if (st.TransformPulseTimer > 0) st.TransformPulseTimer = Math.Max(0, st.TransformPulseTimer - deltaSeconds);
        }

        for (var i = _activeFx.Count - 1; i >= 0; i--)
        {
            _activeFx[i].Elapsed += deltaSeconds;
            if (_activeFx[i].Elapsed >= _activeFx[i].Delay + _activeFx[i].Duration)
                _activeFx.RemoveAt(i);
        }

        for (var i = _popups.Count - 1; i >= 0; i--)
        {
            _popups[i].Elapsed += deltaSeconds;
            if (_popups[i].Elapsed >= _popups[i].Duration)
                _popups.RemoveAt(i);
        }

        if (battle.RecentVisualEvents is { Count: > 0 })
        {
            var slotPositions = ComputeSlotPositions(battle, selfId);
            foreach (var ev in battle.RecentVisualEvents.Where(e => e.Seq > _lastProcessedVisualSeq).OrderBy(e => e.Seq))
            {
                _lastProcessedVisualSeq = ev.Seq;
                TriggerVisualEvent(ev, slotPositions);
                OnVisualEvent?.Invoke(ev);
            }
        }
    }

    public (Dictionary<string, (int X, int Y)> Positions, string? HoveredEnemyId) RenderStage(
        ICellSurface stageSurface,
        ICellSurface popupSurface,
        BattleSnapshotDto battle,
        string selfId,
        string? selectedEnemyId,
        BiomeType biome,
        Point? hoveredStageCell)
    {
        stageSurface.Clear();

        var shakeX = _shakeTimer > 0 ? (((int)(_elapsed * 60) % 2 == 0) ? 1 : -1) : 0;
        DrawStageBackdrop(stageSurface, biome, battle.PvpMode == PvpMode.OpenWorldPvp, battle.ActiveTelegraph is not null, battle.ActiveDomain);

        var positions = ComputeSlotPositions(battle, selfId);
        var self = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = self?.Side ?? CombatantSide.Allies;

        string? hoveredEnemyId = null;

        for (var idx = 0; idx < battle.Combatants.Count; idx++)
        {
            var c = battle.Combatants[idx];
            if (!positions.TryGetValue(c.Id, out var basePos))
                continue;

            var anim = GetOrCreateState(c.Id);
            var isAllyVisual = c.Side == selfSide;

            var offsetX = 0;
            if (anim.LungeTimer > 0)
            {
                var progress = 1.0 - (anim.LungeTimer / anim.LungeDuration);
                var curve = Math.Sin(progress * Math.PI);
                offsetX += (int)Math.Round(curve * 6.0) * anim.LungeDirection;
            }
            if (anim.HitFlashTimer > 0)
            {
                offsetX += isAllyVisual ? -1 : 1;
            }

            // Respiração sutil sem deslocar o inimigo selecionado para outra linha (evita desalinhamento!)
            var isSelectedEnemy = !isAllyVisual && c.Id == selectedEnemyId && c.IsAlive;
            var breathPhase = Math.Sin((_elapsed * 3.8) + (idx * 1.4));
            var breathY = (c.IsAlive && !isSelectedEnemy && anim.LungeTimer <= 0 && breathPhase > 0.80) ? -1 : 0;

            var drawX = Math.Clamp(basePos.X + offsetX + shakeX, 1, StageCols - 2);
            var drawY = Math.Clamp(basePos.Y + breathY, 1, StageRows - 2);

            // Clique/hover diretamente sobre o sprite do inimigo (e sua margem imediata horizontal)
            if (!isAllyVisual && c.IsAlive && hoveredStageCell.HasValue)
            {
                var dx = Math.Abs(hoveredStageCell.Value.X - drawX);
                var dy = Math.Abs(hoveredStageCell.Value.Y - drawY);
                if (dx <= 1 && dy == 0)
                    hoveredEnemyId = c.Id;
            }

            // Sombra no chão abaixo da unidade
            if (basePos.Y + 1 < StageRows)
            {
                stageSurface.SetGlyph(drawX, basePos.Y + 1, (int)QudGlyph.FxGroundShadow, QudTheme.TextDim, stageSurface.GetBackground(drawX, basePos.Y + 1));
            }

            // Aura de Transformação ativa ao redor da unidade transformada!
            if (c.IsAlive && (!string.IsNullOrWhiteSpace(c.ActiveFormName) || anim.TransformPulseTimer > 0))
            {
                var formPulse = ((int)(_elapsed * 6) % 2 == 0) ? QudTheme.AccentGold : QudTheme.AccentMagenta;
                if (drawX - 1 >= 0) stageSurface.SetGlyph(drawX - 1, drawY, (int)QudGlyph.FxAmbientMote, formPulse, stageSurface.GetBackground(drawX - 1, drawY));
                if (drawX + 1 < StageCols) stageSurface.SetGlyph(drawX + 1, drawY, (int)QudGlyph.FxAmbientMote, formPulse, stageSurface.GetBackground(drawX + 1, drawY));
            }

            // Aura de Conjuração (Telegraph) ao redor do Chefe
            if (battle.ActiveTelegraph is not null && battle.ActiveTelegraph.CasterId == c.Id)
            {
                var telePulse = ((int)(_elapsed * 8) % 2 == 0) ? QudTheme.AccentGold : QudTheme.AccentCrimson;
                if (drawX - 1 >= 0) stageSurface.SetGlyph(drawX - 1, drawY, (int)QudGlyph.EventBeacon, telePulse, QudTheme.DangerBg);
                if (drawX + 1 < StageCols) stageSurface.SetGlyph(drawX + 1, drawY, (int)QudGlyph.EventBeacon, telePulse, QudTheme.DangerBg);
            }

            var glyph = PickCombatantGlyph(c, selfId, isAllyVisual);
            Color fg;
            Color bg = stageSurface.GetBackground(drawX, drawY);
            if (!c.IsAlive)
            {
                glyph = QudGlyph.CorpseRibcage;
                fg = QudTheme.TextDim;
            }
            else if (anim.HitFlashTimer > 0)
            {
                fg = Color.White;
                bg = QudTheme.DangerBg;
            }
            else if (isSelectedEnemy)
            {
                // Destaque dourado diretamente NO slot do próprio sprite do inimigo selecionado!
                fg = glyph == QudGlyph.BossRaid ? QudTheme.AccentGold : Color.White;
                bg = ((int)(_elapsed * 4) % 2 == 0) ? new Color(76, 56, 16) : new Color(56, 40, 14);
            }
            else if (!string.IsNullOrWhiteSpace(c.ActiveFormName))
            {
                fg = QudTheme.AccentGold;
                bg = new Color(42, 24, 52);
            }
            else if (c.Id == selfId)
            {
                fg = QudTheme.AccentGold;
            }
            else if (c.IsSummon)
            {
                fg = QudTheme.AccentEmerald;
            }
            else if (isAllyVisual)
            {
                fg = c.IsPlayer ? QudTheme.AccentCyan : QudTheme.AccentCobalt;
            }
            else
            {
                fg = glyph switch
                {
                    QudGlyph.BossRaid or QudGlyph.MonsterDragon or QudGlyph.MonsterDemon or QudGlyph.MonsterFireBeast
                        or QudGlyph.MonsterSlimeMagma or QudGlyph.MonsterSpiderLava or QudGlyph.MonsterPhoenix
                        or QudGlyph.MonsterVampire => QudTheme.AccentCrimson,
                    QudGlyph.BossDungeon or QudGlyph.MonsterSpider or QudGlyph.MonsterSpecter or QudGlyph.MonsterCosmic
                        or QudGlyph.MonsterKnight or QudGlyph.MonsterBat or QudGlyph.MonsterSlimeMushroom
                        or QudGlyph.MonsterMushroom or QudGlyph.MonsterSlimeSakura or QudGlyph.MonsterKitsune => QudTheme.AccentMagenta,
                    QudGlyph.MonsterSlime or QudGlyph.MonsterEnt or QudGlyph.MonsterHydra or QudGlyph.MonsterSerpent
                        or QudGlyph.MonsterPlant or QudGlyph.MonsterCobra => QudTheme.AccentEmerald,
                    QudGlyph.MonsterElemental or QudGlyph.MonsterSlimeSnow or QudGlyph.MonsterSlimeCrystal
                        or QudGlyph.MonsterWolfFrost or QudGlyph.MonsterSpiderIce => QudTheme.AccentCyan,
                    QudGlyph.MonsterYeti or QudGlyph.MonsterSkeleton or QudGlyph.MonsterSamurai => Color.White,
                    _ => QudTheme.AccentAmber
                };
            }

            // Animação 2-quadros viva em batalha para herói, aliados, invocações, inimigos e chefes!
            var unitAnimFrameB = c.IsAlive && (((int)((_elapsed * 3.5) + idx) % 2) == 1);
            var animatedGlyphIdx = QudTilesetFactory.GetAnimatedGlyph(glyph, unitAnimFrameB);
            stageSurface.SetGlyph(drawX, drawY, animatedGlyphIdx, fg, bg);

            // Colchetes de mira diretamente nos lados esquerdo e direito DO PRÓPRIO SPRITE (mesma linha drawY!)
            if (isSelectedEnemy)
            {
                var bracketCol = ((int)(_elapsed * 5) % 2 == 0) ? QudTheme.AccentGold : Color.White;
                var leftUiX = Math.Clamp((drawX * 2) - 1, 0, popupSurface.Width - 1);
                var rightUiX = Math.Clamp((drawX * 2) + 2, 0, popupSurface.Width - 1);
                popupSurface.Print(leftUiX, drawY, ">", bracketCol, Color.Transparent);
                popupSurface.Print(rightUiX, drawY, "<", bracketCol, Color.Transparent);
            }
            else if (!isAllyVisual && c.Id == hoveredEnemyId && c.IsAlive)
            {
                var leftUiX = Math.Clamp((drawX * 2) - 1, 0, popupSurface.Width - 1);
                var rightUiX = Math.Clamp((drawX * 2) + 2, 0, popupSurface.Width - 1);
                popupSurface.Print(leftUiX, drawY, "[", QudTheme.AccentCyan, Color.Transparent);
                popupSurface.Print(rightUiX, drawY, "]", QudTheme.AccentCyan, Color.Transparent);
            }

            // Escudo / Escudo Refletor / Contra-Postura / Marca / Armadura Quebrada ao redor da unidade
            if (c.IsAlive && c.HasCounterStance)
            {
                var ringX = Math.Clamp(drawX + (isAllyVisual ? 1 : -1), 0, StageCols - 1);
                stageSurface.SetGlyph(ringX, drawY, (int)QudGlyph.FxCounterRing, QudTheme.AccentGold, stageSurface.GetBackground(ringX, drawY));
            }
            else if (c.IsAlive && c.HasReflectShield)
            {
                var shieldX = Math.Clamp(drawX + (isAllyVisual ? 1 : -1), 0, StageCols - 1);
                stageSurface.SetGlyph(shieldX, drawY, (int)QudGlyph.FxShieldAura, ((int)(_elapsed * 6) % 2 == 0) ? QudTheme.AccentMagenta : Color.White, stageSurface.GetBackground(shieldX, drawY));
            }
            else if (c.IsAlive && (c.IsDefending || c.ShieldHp > 0 || anim.DefendPulseTimer > 0))
            {
                var shieldX = Math.Clamp(drawX + (isAllyVisual ? 1 : -1), 0, StageCols - 1);
                stageSurface.SetGlyph(shieldX, drawY, (int)QudGlyph.FxShieldAura, QudTheme.AccentCyan, stageSurface.GetBackground(shieldX, drawY));
            }

            if (c.IsAlive && (c.IsMarked || c.IsArmorBroken) && drawY - 1 >= 0)
            {
                var topCol = c.IsMarked
                    ? (((int)(_elapsed * 6) % 2 == 0) ? QudTheme.AccentCrimson : QudTheme.AccentGold)
                    : QudTheme.AccentAmber;
                stageSurface.SetGlyph(drawX, drawY - 1, (int)QudGlyph.FxMarkReticle, topCol, stageSurface.GetBackground(drawX, drawY - 1));
            }
            else if (c.IsAlive && c.HasActiveTrap && drawY - 1 >= 0)
            {
                var trapCol = ((int)(_elapsed * 5) % 2 == 0) ? QudTheme.AccentMagenta : QudTheme.AccentGold;
                stageSurface.SetGlyph(drawX, drawY - 1, (int)QudGlyph.TrapTile, trapCol, stageSurface.GetBackground(drawX, drawY - 1));
            }
            else if (c.IsAlive && c.HasDelayedSeal && drawY - 1 >= 0)
            {
                var sealCol = ((int)(_elapsed * 7) % 2 == 0) ? QudTheme.AccentCrimson : QudTheme.AccentMagenta;
                stageSurface.SetGlyph(drawX, drawY - 1, (int)QudGlyph.FxChronoClock, sealCol, stageSurface.GetBackground(drawX, drawY - 1));
            }
            else if (c.IsAlive && (c.HasAdaptiveWheel || c.HasBindingVow || c.HasEchoLoop) && drawY - 1 >= 0)
            {
                var complexGlyph = c.HasAdaptiveWheel ? QudGlyph.FxDomainRing : (c.HasEchoLoop ? QudGlyph.FxChronoClock : QudGlyph.FxAnomalyStar);
                var complexCol = c.HasAdaptiveWheel ? QudTheme.AccentGold : (c.HasEchoLoop ? QudTheme.AccentCyan : QudTheme.AccentCrimson);
                stageSurface.SetGlyph(drawX, drawY - 1, (int)complexGlyph, complexCol, stageSurface.GetBackground(drawX, drawY - 1));
            }
        }

        // Desenha todas as animações próprias das habilidades (projéteis, raios, meteoros, domínios, invocações, transformações!)
        foreach (var fx in _activeFx)
        {
            if (fx.Elapsed < fx.Delay)
                continue;

            var localTime = fx.Elapsed - fx.Delay;
            var t = Math.Clamp(localTime / Math.Max(0.01, fx.Duration), 0.0, 1.0);
            var fxX = Math.Clamp((int)Math.Round(fx.StartX + (fx.EndX - fx.StartX) * t), 0, StageCols - 1);
            var fxY = Math.Clamp((int)Math.Round(fx.StartY + (fx.EndY - fx.StartY) * t), 0, StageRows - 1);
            var fxBg = fx.Background ?? stageSurface.GetBackground(fxX, fxY);
            stageSurface.SetGlyph(fxX, fxY, (int)fx.Glyph, fx.Color, fxBg);
        }

        stageSurface.IsDirty = true;

        // Números e textos flutuantes nítidos (dano, CRÍT, cura, escudo, invocação, transformação, roubo!)
        foreach (var p in _popups)
        {
            var rise = (int)Math.Floor((p.Elapsed / p.Duration) * 2.5);
            var py = Math.Clamp(p.BaseUiY - rise, 0, StageRows - 1);
            var px = Math.Clamp(p.UiX, 0, Math.Max(0, popupSurface.Width - 18));
            popupSurface.Print(px, py, $" {AsciiUiHelpers.ToSafeAscii(p.Text)} ", p.Color, QudTheme.VoidBg);
        }

        return (positions, hoveredEnemyId);
    }

    private void TriggerVisualEvent(BattleVisualEventDto ev, Dictionary<string, (int X, int Y)> positions)
    {
        var hasActor = positions.TryGetValue(ev.ActorId, out var aPos);
        var hasTarget = positions.TryGetValue(ev.TargetId, out var tPos);
        if (!hasTarget && hasActor)
        {
            tPos = aPos;
            hasTarget = true;
        }
        if (!hasTarget)
            return;

        if (!hasActor)
            aPos = tPos;

        var actorAnim = GetOrCreateState(ev.ActorId);
        var targetAnim = GetOrCreateState(ev.TargetId);
        var fxColor = GetElementColor(ev.Element, ev.Kind);

        switch (ev.Kind)
        {
            case "meteor":
                actorAnim.LungeDuration = 0.28;
                actorAnim.LungeTimer = 0.28;
                actorAnim.LungeDirection = tPos.X < aPos.X ? -1 : 1;
                targetAnim.HitFlashTimer = 0.32;
                _shakeTimer = 0.26;
                _domainFlashColor = new Color(48, 18, 12);
                _domainFlashTimer = 0.35;
                // Meteoro caindo na diagonal do céu até o inimigo + explosão em cruz!
                AddFx(QudGlyph.FxMeteor, QudTheme.AccentAmber, Math.Max(1, tPos.X - 6), 0, tPos.X, tPos.Y, 0.30, 0.0, new Color(56, 20, 10));
                AddFx(QudGlyph.FxFireball, QudTheme.AccentCrimson, tPos.X, tPos.Y, tPos.X - 2, tPos.Y, 0.24, 0.24);
                AddFx(QudGlyph.FxFireball, QudTheme.AccentGold, tPos.X, tPos.Y, tPos.X + 2, tPos.Y, 0.24, 0.24);
                AddFx(QudGlyph.FxFireball, QudTheme.AccentAmber, tPos.X, tPos.Y, tPos.X, Math.Max(1, tPos.Y - 2), 0.24, 0.24);
                break;

            case "lightning":
                actorAnim.LungeDuration = 0.24;
                actorAnim.LungeTimer = 0.24;
                actorAnim.LungeDirection = tPos.X < aPos.X ? -1 : 1;
                targetAnim.HitFlashTimer = 0.26;
                _shakeTimer = 0.16;
                // Raio em cascata descendo do topo da tela sobre o alvo!
                for (var ry = 0; ry <= tPos.Y; ry++)
                {
                    var jitter = (ry % 2 == 0) ? 0 : (tPos.X > 16 ? -1 : 1);
                    AddFx(QudGlyph.FxLightning, ry == tPos.Y ? Color.White : QudTheme.AccentGold, tPos.X + jitter, ry, tPos.X, ry, 0.22, ry * 0.025, new Color(30, 34, 62));
                }
                AddFx(QudGlyph.FxArcaneBolt, QudTheme.AccentCyan, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.24, 0.14);
                break;

            case "domain":
                targetAnim.HitFlashTimer = 0.30;
                _shakeTimer = 0.22;
                _domainFlashColor = new Color(36, 14, 58);
                _domainFlashTimer = 0.65;
                // Anéis rúnicos de expansão de domínio pulsando ao redor do alvo!
                AddFx(QudGlyph.FxDomainRing, QudTheme.AccentMagenta, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.45, 0.0, new Color(46, 16, 68));
                AddFx(QudGlyph.FxDomainRing, QudTheme.AccentGold, tPos.X, tPos.Y, tPos.X - 2, tPos.Y, 0.36, 0.08);
                AddFx(QudGlyph.FxDomainRing, QudTheme.AccentMagenta, tPos.X, tPos.Y, tPos.X + 2, tPos.Y, 0.36, 0.08);
                AddFx(QudGlyph.FxDomainRing, QudTheme.AccentCyan, tPos.X, tPos.Y, tPos.X, Math.Max(1, tPos.Y - 2), 0.36, 0.12);
                break;

            case "summon":
                _domainFlashColor = new Color(12, 36, 42);
                _domainFlashTimer = 0.45;
                // Círculo de invocação + faíscas ascendentes no local da criatura invocada!
                AddFx(QudGlyph.FxSummonCircle, QudTheme.AccentCyan, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.50, 0.0, new Color(14, 44, 52));
                AddFx(QudGlyph.FxHealSparkle, QudTheme.AccentEmerald, tPos.X - 1, Math.Min(StageRows - 1, tPos.Y + 1), tPos.X - 1, Math.Max(1, tPos.Y - 2), 0.42, 0.06);
                AddFx(QudGlyph.FxHealSparkle, QudTheme.AccentGold, tPos.X + 1, Math.Min(StageRows - 1, tPos.Y + 1), tPos.X + 1, Math.Max(1, tPos.Y - 2), 0.42, 0.10);
                break;

            case "transform":
                actorAnim.TransformPulseTimer = 0.75;
                _shakeTimer = 0.18;
                _domainFlashColor = new Color(48, 34, 12);
                _domainFlashTimer = 0.55;
                // Explosão radiante de ascensão em 4 direções ao redor do conjurador!
                AddFx(QudGlyph.FxTransformBurst, QudTheme.AccentGold, aPos.X, aPos.Y, aPos.X, aPos.Y, 0.50, 0.0, new Color(62, 42, 12));
                AddFx(QudGlyph.FxTransformBurst, QudTheme.AccentMagenta, aPos.X, aPos.Y, aPos.X - 2, aPos.Y - 1, 0.38, 0.05);
                AddFx(QudGlyph.FxTransformBurst, QudTheme.AccentGold, aPos.X, aPos.Y, aPos.X + 2, aPos.Y - 1, 0.38, 0.05);
                AddFx(QudGlyph.FxTransformBurst, Color.White, aPos.X, aPos.Y, aPos.X, Math.Max(1, aPos.Y - 2), 0.38, 0.08);
                break;

            case "devour":
                targetAnim.HitFlashTimer = 0.24;
                // Vórtice sugando energia DO INIMIGO DE VOLTA PARA O CONJURADOR!
                AddFx(QudGlyph.FxDevourVortex, QudTheme.AccentMagenta, tPos.X, tPos.Y, aPos.X, aPos.Y, 0.42, 0.0);
                AddFx(QudGlyph.FxDevourVortex, QudTheme.AccentEmerald, tPos.X, tPos.Y, aPos.X, aPos.Y, 0.42, 0.10);
                AddFx(QudGlyph.FxHealSparkle, QudTheme.AccentEmerald, aPos.X, aPos.Y, aPos.X, Math.Max(1, aPos.Y - 1), 0.32, 0.28);
                break;

            case "chrono":
                // Ampulheta temporal pulsando ao redor do alvo!
                AddFx(QudGlyph.FxChronoClock, QudTheme.AccentCyan, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.44, 0.0, new Color(14, 34, 56));
                AddFx(QudGlyph.FxAmbientMote, Color.White, tPos.X - 2, tPos.Y, tPos.X + 2, tPos.Y, 0.34, 0.05);
                break;

            case "curse":
                targetAnim.HitFlashTimer = 0.20;
                // Crânio espectral de maldição descendo sobre o inimigo!
                AddFx(QudGlyph.FxCurseSkull, ev.Element == ElementType.Poison ? QudTheme.AccentEmerald : QudTheme.AccentMagenta, tPos.X, Math.Max(0, tPos.Y - 2), tPos.X, tPos.Y, 0.40, 0.0);
                break;

            case "heal":
                // Três brilhos de cura subindo suavemente sobre o aliado!
                AddFx(QudGlyph.FxHealSparkle, QudTheme.AccentEmerald, tPos.X, tPos.Y, tPos.X, Math.Max(1, tPos.Y - 2), 0.42, 0.0);
                AddFx(QudGlyph.FxHealSparkle, QudTheme.AccentGold, Math.Max(0, tPos.X - 1), tPos.Y, Math.Max(0, tPos.X - 1), Math.Max(1, tPos.Y - 2), 0.38, 0.08);
                AddFx(QudGlyph.FxHealSparkle, QudTheme.AccentEmerald, Math.Min(StageCols - 1, tPos.X + 1), tPos.Y, Math.Min(StageCols - 1, tPos.X + 1), Math.Max(1, tPos.Y - 2), 0.38, 0.14);
                break;

            case "counter":
                actorAnim.DefendPulseTimer = 0.65;
                _shakeTimer = 0.14;
                AddFx(QudGlyph.FxCounterRing, QudTheme.AccentGold, aPos.X, aPos.Y, aPos.X, aPos.Y, 0.45, 0.0, new Color(46, 36, 12));
                AddFx(QudGlyph.FxSlash2, Color.White, aPos.X, aPos.Y, tPos.X, tPos.Y, 0.28, 0.08);
                break;

            case "mark":
                AddFx(QudGlyph.FxMarkReticle, QudTheme.AccentCrimson, tPos.X, Math.Max(0, tPos.Y - 2), tPos.X, tPos.Y, 0.45, 0.0);
                AddFx(QudGlyph.FxMarkReticle, QudTheme.AccentGold, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.35, 0.16);
                break;

            case "charge":
                AddFx(QudGlyph.FxChargeOrb, QudTheme.AccentGold, aPos.X, Math.Min(StageRows - 1, aPos.Y + 1), aPos.X, Math.Max(0, aPos.Y - 2), 0.45, 0.0);
                AddFx(QudGlyph.FxAmbientMote, QudTheme.AccentCyan, aPos.X - 1, aPos.Y, aPos.X + 1, aPos.Y, 0.35, 0.08);
                break;

            case "shield":
            case "defend":
                actorAnim.DefendPulseTimer = 0.55;
                AddFx(QudGlyph.FxShieldAura, QudTheme.AccentCyan, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.42, 0.0);
                AddFx(QudGlyph.FxShieldAura, Color.White, tPos.X, tPos.Y, tPos.X + (tPos.X < 16 ? 1 : -1), tPos.Y, 0.34, 0.06);
                break;

            case "fire":
                actorAnim.LungeDuration = 0.30;
                actorAnim.LungeTimer = 0.30;
                actorAnim.LungeDirection = tPos.X < aPos.X ? -1 : 1;
                targetAnim.HitFlashTimer = 0.24;
                AddFx(QudGlyph.FxFireball, QudTheme.AccentAmber, aPos.X, aPos.Y, tPos.X, tPos.Y, 0.30, 0.0);
                AddFx(QudGlyph.FxFireball, QudTheme.AccentCrimson, tPos.X, tPos.Y, tPos.X, Math.Max(1, tPos.Y - 1), 0.22, 0.22);
                break;

            case "ice":
                actorAnim.LungeDuration = 0.28;
                actorAnim.LungeTimer = 0.28;
                actorAnim.LungeDirection = tPos.X < aPos.X ? -1 : 1;
                targetAnim.HitFlashTimer = 0.24;
                AddFx(QudGlyph.FxArcaneBolt, QudTheme.AccentCobalt, aPos.X, aPos.Y, tPos.X, tPos.Y, 0.30, 0.0);
                AddFx(QudGlyph.FxShieldAura, Color.White, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.26, 0.22);
                break;

            case "slash":
                actorAnim.LungeDuration = 0.34;
                actorAnim.LungeTimer = 0.34;
                actorAnim.LungeDirection = tPos.X < aPos.X ? -1 : 1;
                targetAnim.HitFlashTimer = ev.IsCrit ? 0.30 : 0.22;
                if (ev.IsCrit) _shakeTimer = 0.20;
                // Corte duplo cruzado no alvo!
                AddFx(QudGlyph.FxSlash1, fxColor, tPos.X - 1, tPos.Y, tPos.X, tPos.Y, 0.20, 0.0);
                AddFx(QudGlyph.FxSlash2, ev.IsCrit ? QudTheme.AccentGold : Color.White, tPos.X + 1, tPos.Y, tPos.X, tPos.Y, 0.22, 0.09);
                break;

            case "divine":
                _shakeTimer = 0.28;
                _domainFlashColor = new Color(54, 44, 14);
                _domainFlashTimer = 0.65;
                AddFx(QudGlyph.FxLightning, QudTheme.AccentGold, tPos.X, 0, tPos.X, tPos.Y, 0.34, 0.0, new Color(56, 46, 12));
                AddFx(QudGlyph.FxHealSparkle, Color.White, Math.Max(1, tPos.X - 2), 0, Math.Max(1, tPos.X - 2), tPos.Y, 0.38, 0.06);
                AddFx(QudGlyph.FxHealSparkle, QudTheme.AccentGold, Math.Min(StageCols - 2, tPos.X + 2), 0, Math.Min(StageCols - 2, tPos.X + 2), tPos.Y, 0.38, 0.10);
                AddFx(QudGlyph.FxAnomalyStar, QudTheme.AccentGold, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.44, 0.14);
                break;

            case "trap":
                _shakeTimer = 0.16;
                AddFx(QudGlyph.TrapTile, QudTheme.AccentMagenta, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.45, 0.0, new Color(42, 14, 44));
                AddFx(QudGlyph.FxDomainRing, QudTheme.AccentGold, tPos.X, tPos.Y, tPos.X, Math.Max(1, tPos.Y - 1), 0.38, 0.08);
                break;

            case "capture":
                AddFx(QudGlyph.FxChargeOrb, QudTheme.AccentCyan, aPos.X, aPos.Y, tPos.X, tPos.Y, 0.34, 0.0);
                AddFx(QudGlyph.FxDomainRing, QudTheme.AccentGold, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.46, 0.22, new Color(24, 38, 52));
                break;

            case "anomaly":
                actorAnim.LungeDuration = 0.36;
                actorAnim.LungeTimer = 0.36;
                actorAnim.LungeDirection = tPos.X < aPos.X ? -1 : 1;
                targetAnim.HitFlashTimer = 0.36;
                _shakeTimer = 0.34;
                _domainFlashColor = new Color(58, 12, 34);
                _domainFlashTimer = 0.70;
                // Sequência mítica de Anomalia Proibida!
                AddFx(QudGlyph.FxAnomalyStar, QudTheme.AccentGold, tPos.X, tPos.Y, tPos.X, tPos.Y, 0.46, 0.0, new Color(72, 14, 32));
                AddFx(QudGlyph.FxDomainRing, QudTheme.AccentCrimson, tPos.X, tPos.Y, tPos.X - 2, tPos.Y, 0.38, 0.08);
                AddFx(QudGlyph.FxDomainRing, QudTheme.AccentMagenta, tPos.X, tPos.Y, tPos.X + 2, tPos.Y, 0.38, 0.08);
                AddFx(QudGlyph.FxLightning, Color.White, tPos.X, 0, tPos.X, tPos.Y, 0.28, 0.12);
                break;

            case "miss":
                actorAnim.LungeDuration = 0.28;
                actorAnim.LungeTimer = 0.28;
                actorAnim.LungeDirection = tPos.X < aPos.X ? -1 : 1;
                break;

            default:
                actorAnim.LungeDuration = 0.34;
                actorAnim.LungeTimer = 0.34;
                actorAnim.LungeDirection = tPos.X < aPos.X ? -1 : 1;
                if (ev.Kind is "attack" or "magic" or "interrupt")
                {
                    targetAnim.HitFlashTimer = ev.IsCrit ? 0.30 : 0.20;
                    if (ev.IsCrit) _shakeTimer = 0.20;
                }
                var defaultGlyph = ev.Kind == "magic"
                    ? (ev.Element == ElementType.Fire ? QudGlyph.FxFireball : QudGlyph.FxArcaneBolt)
                    : (ev.Kind == "interrupt" ? QudGlyph.FxLightning : (ev.IsCrit ? QudGlyph.FxSlash2 : QudGlyph.FxSlash1));
                var startX = ev.Kind == "magic" ? aPos.X : tPos.X;
                var startY = ev.Kind == "magic" ? aPos.Y : tPos.Y;
                AddFx(defaultGlyph, fxColor, startX, startY, tPos.X, tPos.Y, ev.Kind == "magic" ? 0.32 : 0.26, 0.0);
                break;
        }

        var popupColor = ev.Kind switch
        {
            "heal" or "summon" => QudTheme.AccentEmerald,
            "shield" or "defend" or "chrono" or "capture" => QudTheme.AccentCyan,
            "transform" or "interrupt" or "anomaly" or "counter" or "charge" or "divine" => QudTheme.AccentGold,
            "devour" or "domain" or "curse" or "mark" or "trap" => QudTheme.AccentMagenta,
            "miss" => QudTheme.TextMuted,
            _ => ev.IsCrit ? QudTheme.AccentGold : QudTheme.AccentCrimson
        };

        _popups.Add(new FloatingCombatPopup
        {
            Text = ev.Label,
            Color = popupColor,
            UiX = Math.Clamp((tPos.X * 2) - 4, 1, 46),
            BaseUiY = Math.Clamp(tPos.Y - 1, 1, StageRows - 2),
            Duration = ev.IsCrit || ev.Kind is "anomaly" or "transform" or "summon" or "divine" or "capture" ? 1.50 : 1.05
        });
    }

    private void AddFx(QudGlyph glyph, Color color, double sx, double sy, double ex, double ey, double duration, double delay = 0.0, Color? bg = null)
    {
        _activeFx.Add(new CombatFxSprite
        {
            Glyph = glyph,
            Color = color,
            Background = bg,
            StartX = sx,
            StartY = sy,
            EndX = ex,
            EndY = ey,
            Duration = duration,
            Delay = delay
        });
    }

    private void DrawStageBackdrop(ICellSurface surf, BiomeType biome, bool isOpenPvp, bool telegraphActive, ActiveDomainDto? activeDomain)
    {
        // Quando uma EXPANSÃO DE DOMÍNIO está ativa, transforma COMPLETAMENTE a arena (céu, chão, objetos e partículas)!
        if (activeDomain is not null)
        {
            DrawDomainTransformedArena(surf, activeDomain);
            return;
        }

        var skyBg = _domainFlashTimer > 0
            ? _domainFlashColor
            : (isOpenPvp ? new Color(24, 10, 14) : (telegraphActive ? new Color(34, 12, 18) : new Color(11, 18, 28)));

        var groundBg = biome switch
        {
            BiomeType.Forest => new Color(14, 28, 20),
            BiomeType.Swamp => new Color(18, 25, 14),
            BiomeType.Desert => new Color(34, 26, 14),
            BiomeType.Tundra or BiomeType.FrozenPeaks => new Color(20, 34, 48),
            BiomeType.Volcano => new Color(40, 16, 12),
            BiomeType.ArcaneRuins => new Color(22, 18, 38),
            BiomeType.CorruptedAbyss => new Color(26, 11, 28),
            BiomeType.PvpFrontier => new Color(32, 13, 16),
            BiomeType.CherryBlossom => new Color(34, 18, 28),
            BiomeType.MushroomGrove => new Color(24, 14, 34),
            BiomeType.CrystalCavern => new Color(16, 28, 44),
            BiomeType.Savanna => new Color(36, 28, 14),
            BiomeType.CursedGraveyard => new Color(18, 20, 26),
            BiomeType.Jungle => new Color(10, 30, 18),
            BiomeType.Ashlands => new Color(28, 20, 20),
            _ => new Color(15, 24, 31)
        };
        var groundGlyph = biome switch
        {
            BiomeType.Forest or BiomeType.Plains => QudGlyph.Grass1,
            BiomeType.Swamp => QudGlyph.Swamp,
            BiomeType.Desert => QudGlyph.Sand1,
            BiomeType.Tundra or BiomeType.FrozenPeaks => QudGlyph.Snow,
            BiomeType.Volcano => QudGlyph.Lava1,
            BiomeType.ArcaneRuins => QudGlyph.RuinsFloor,
            BiomeType.CorruptedAbyss => QudGlyph.AbyssGround,
            BiomeType.PvpFrontier => QudGlyph.PvpGround,
            BiomeType.CherryBlossom => QudGlyph.CherryGround,
            BiomeType.MushroomGrove => QudGlyph.MushroomFloor,
            BiomeType.CrystalCavern => QudGlyph.Crystal,
            BiomeType.Savanna => QudGlyph.SavannaGrass,
            BiomeType.CursedGraveyard => QudGlyph.GraveyardSoil,
            BiomeType.Jungle => QudGlyph.JungleFloor,
            BiomeType.Ashlands => QudGlyph.AshGround,
            _ => QudGlyph.DungeonFloor
        };
        var groundFg = biome switch
        {
            BiomeType.Forest or BiomeType.Plains => new Color(52, 104, 68),
            BiomeType.Swamp => new Color(92, 118, 52),
            BiomeType.Desert => new Color(162, 128, 72),
            BiomeType.Tundra or BiomeType.FrozenPeaks => new Color(142, 178, 208),
            BiomeType.Volcano => new Color(188, 78, 38),
            BiomeType.ArcaneRuins => new Color(118, 96, 174),
            BiomeType.CorruptedAbyss => new Color(136, 56, 122),
            BiomeType.PvpFrontier => new Color(138, 52, 54),
            BiomeType.CherryBlossom => new Color(196, 118, 162),
            BiomeType.MushroomGrove => new Color(148, 86, 198),
            BiomeType.CrystalCavern => new Color(102, 194, 214),
            BiomeType.Savanna => new Color(172, 140, 62),
            BiomeType.CursedGraveyard => new Color(98, 116, 122),
            BiomeType.Jungle => new Color(56, 164, 92),
            BiomeType.Ashlands => new Color(132, 118, 114),
            _ => new Color(62, 82, 96)
        };

        for (var y = 0; y < StageRows; y++)
        {
            for (var x = 0; x < StageCols; x++)
            {
                if (y <= 1)
                {
                    surf.SetGlyph(x, y, (int)QudGlyph.Empty, skyBg, skyBg);
                }
                else
                {
                    var showTex = ((x * 7 + y * 13) % 4) == 0;
                    var cellBg = groundBg;
                    var texGlyph = groundGlyph == QudGlyph.Lava1 && (((int)(_elapsed * 2.5) + x + y) % 2 == 1)
                        ? (int)QudGlyph.Lava2
                        : (int)groundGlyph;
                    surf.SetGlyph(x, y, showTex ? texGlyph : (int)QudGlyph.Empty, groundFg, cellBg);
                }
            }
        }

        // Objetos cênicos animados no horizonte da arena (árvores ao vento, cristais pulsantes, pilares/faróis)
        var propFrameB = ((int)(_elapsed * 2.5) % 2) == 1;
        var (propGlyph, propCol) = biome switch
        {
            BiomeType.Forest or BiomeType.Plains or BiomeType.Swamp or BiomeType.Jungle or BiomeType.Savanna => (QudGlyph.Tree1, QudTheme.Tree.Fg),
            BiomeType.CherryBlossom => (QudGlyph.Tree1, QudTheme.CherryGround.Fg),
            BiomeType.MushroomGrove => (QudGlyph.MushroomFloor, QudTheme.MushroomFloor.Fg),
            BiomeType.Tundra or BiomeType.FrozenPeaks or BiomeType.CrystalCavern or BiomeType.ArcaneRuins or BiomeType.CorruptedAbyss => (QudGlyph.Crystal, QudTheme.Crystal.Fg),
            BiomeType.Volcano or BiomeType.Ashlands or BiomeType.PvpFrontier => (QudGlyph.EventBeacon, QudTheme.AccentCrimson),
            BiomeType.CursedGraveyard => (QudGlyph.GraveyardSoil, QudTheme.GraveyardSoil.Fg),
            _ => (QudGlyph.Crystal, QudTheme.AccentGold)
        };
        int[] propCols = [2, 11, 20, 29];
        for (var i = 0; i < propCols.Length; i++)
        {
            var px = propCols[i];
            var fB = (i % 2 == 0) ? propFrameB : !propFrameB;
            surf.SetGlyph(px, 1, QudTilesetFactory.GetAnimatedGlyph(propGlyph, fB), propCol, skyBg);
        }

        // Partículas ambientes leves do bioma
        for (var p = 0; p < 6; p++)
        {
            var px = (int)(((_elapsed * (2.5 + p * 0.5)) + (p * 7)) % StageCols);
            var py = (int)(Math.Abs(Math.Sin(_elapsed * 1.4 + p)) * (StageRows - 2)) + 1;
            var pCol = (isOpenPvp || telegraphActive || biome == BiomeType.Volcano) ? QudTheme.AccentCrimson : (biome == BiomeType.Desert ? QudTheme.AccentGold : QudTheme.AccentCyan);
            surf.SetGlyph(px, py, (int)QudGlyph.FxAmbientMote, pCol, surf.GetBackground(px, py));
        }
    }

    /// <summary>
    /// Transformação visual completa da arena quando um Domínio (ex: Vazio Ilimitado, Santuário Malevolente,
    /// Forja de Lâminas Infinitas, Domínio do Monarca, Catedral do Panteão, Círculo de Transmutação, etc.) está ativo!
    /// </summary>
    private void DrawDomainTransformedArena(ICellSurface surf, ActiveDomainDto dom)
    {
        var (skyBg, floorA, floorB, floorGlyph, floorFg, propGlyph, propFg, particleGlyph, particleFg) = dom.ArenaTheme switch
        {
            DomainArenaTheme.CosmicVoid => (
                new Color(8, 8, 28), new Color(12, 10, 36), new Color(24, 14, 54),
                QudGlyph.FxAmbientMote, new Color(150, 130, 255),
                QudGlyph.FxDomainRing, QudTheme.AccentCyan,
                QudGlyph.FxAnomalyStar, Color.White),

            DomainArenaTheme.CrimsonShrine => (
                new Color(42, 8, 12), new Color(34, 10, 14), new Color(56, 14, 18),
                QudGlyph.PvpGround, new Color(196, 48, 56),
                QudGlyph.EventBeacon, QudTheme.AccentCrimson,
                QudGlyph.FxSlash1, QudTheme.AccentCrimson),

            DomainArenaTheme.BladeField => (
                new Color(44, 22, 14), new Color(34, 20, 16), new Color(50, 28, 18),
                QudGlyph.AshGround, new Color(188, 122, 74),
                QudGlyph.BattleSwords, QudTheme.AccentGold,
                QudGlyph.FxSlash2, QudTheme.AccentAmber),

            DomainArenaTheme.ShadowThrone => (
                new Color(14, 8, 30), new Color(18, 12, 38), new Color(30, 16, 56),
                QudGlyph.AbyssGround, new Color(138, 86, 232),
                QudGlyph.Crystal, QudTheme.AccentMagenta,
                QudGlyph.FxCurseSkull, QudTheme.AccentCyan),

            DomainArenaTheme.GoldenSanctuary => (
                new Color(42, 34, 12), new Color(36, 28, 12), new Color(52, 42, 16),
                QudGlyph.RuinsFloor, new Color(224, 192, 92),
                QudGlyph.Crystal, QudTheme.AccentGold,
                QudGlyph.FxHealSparkle, QudTheme.AccentGold),

            DomainArenaTheme.AlchemyCircle => (
                new Color(38, 16, 14), new Color(30, 18, 24), new Color(48, 24, 28),
                QudGlyph.FxDomainRing, new Color(230, 152, 68),
                QudGlyph.FxDomainRing, QudTheme.AccentCrimson,
                QudGlyph.FxFireball, QudTheme.AccentGold),

            DomainArenaTheme.FrozenClock => (
                new Color(16, 28, 42), new Color(18, 30, 44), new Color(26, 42, 60),
                QudGlyph.Snow, new Color(156, 214, 242),
                QudGlyph.FxChronoClock, Color.White,
                QudGlyph.FxAmbientMote, QudTheme.AccentCyan),

            DomainArenaTheme.ConquerorStorm => (
                new Color(28, 8, 18), new Color(22, 10, 22), new Color(46, 12, 24),
                QudGlyph.AbyssGround, new Color(214, 62, 82),
                QudGlyph.FxLightning, QudTheme.AccentCrimson,
                QudGlyph.FxLightning, QudTheme.AccentGold),

            DomainArenaTheme.AntiMagicAbyss => (
                new Color(10, 6, 14), new Color(14, 8, 18), new Color(28, 10, 24),
                QudGlyph.AbyssGround, new Color(168, 42, 74),
                QudGlyph.BattleSwords, QudTheme.AccentCrimson,
                QudGlyph.FxSlash1, QudTheme.AccentMagenta),

            DomainArenaTheme.PsychicVortex => (
                new Color(10, 30, 26), new Color(12, 34, 30), new Color(26, 18, 44),
                QudGlyph.FxDomainRing, new Color(84, 232, 178),
                QudGlyph.FxDomainRing, QudTheme.AccentEmerald,
                QudGlyph.FxAmbientMote, QudTheme.AccentMagenta),

            DomainArenaTheme.MoonlightGarden => (
                new Color(24, 14, 34), new Color(28, 16, 36), new Color(44, 20, 42),
                QudGlyph.CherryGround, new Color(238, 156, 204),
                QudGlyph.Tree1, QudTheme.CherryGround.Fg,
                QudGlyph.FxSlash2, Color.White),

            _ => (
                new Color(22, 12, 42), new Color(24, 14, 44), new Color(36, 18, 60),
                QudGlyph.RuinsFloor, new Color(158, 110, 224),
                QudGlyph.Crystal, QudTheme.AccentMagenta,
                QudGlyph.FxDomainRing, QudTheme.AccentMagenta)
        };

        var pulseSky = _domainFlashTimer > 0 ? _domainFlashColor : skyBg;
        var phase = (int)(_elapsed * 3.0);

        for (var y = 0; y < StageRows; y++)
        {
            for (var x = 0; x < StageCols; x++)
            {
                if (y <= 1)
                {
                    var isStar = dom.ArenaTheme == DomainArenaTheme.CosmicVoid && ((x * 11 + y * 23 + phase) % 9 == 0);
                    surf.SetGlyph(x, y, isStar ? (int)QudGlyph.FxAmbientMote : (int)QudGlyph.Empty, Color.White, pulseSky);
                }
                else
                {
                    var checker = ((x + y + (dom.ArenaTheme == DomainArenaTheme.PsychicVortex ? phase : 0)) % 3) == 0;
                    var bg = checker ? floorB : floorA;
                    var showGlyph = ((x * 5 + y * 11) % 3) == 0;
                    surf.SetGlyph(x, y, showGlyph ? (int)floorGlyph : (int)QudGlyph.Empty, floorFg, bg);
                }
            }
        }

        // Objetos cênicos temáticos do Domínio no horizonte (espadas cravadas, anéis cósmicos, pilares!)
        int[] propCols = [2, 8, 14, 20, 26, 30];
        var propFrameB = ((int)(_elapsed * 3.0) % 2) == 1;
        for (var i = 0; i < propCols.Length; i++)
        {
            var px = Math.Clamp(propCols[i], 0, StageCols - 1);
            var fB = (i % 2 == 0) ? propFrameB : !propFrameB;
            surf.SetGlyph(px, 1, QudTilesetFactory.GetAnimatedGlyph(propGlyph, fB), propFg, pulseSky);
        }

        // Partículas e runas densas animadas refletindo a regra ativa do Domínio!
        var speedMult = dom.ArenaTheme == DomainArenaTheme.FrozenClock ? 0.35 : 3.2;
        for (var p = 0; p < 14; p++)
        {
            var px = (int)(((_elapsed * (speedMult + p * 0.45)) + (p * 5)) % StageCols);
            var py = (int)(Math.Abs(Math.Sin(_elapsed * 1.6 + p)) * (StageRows - 2)) + 1;
            var g = (p % 3 == 0) ? QudGlyph.FxDomainRing : particleGlyph;
            surf.SetGlyph(px, py, (int)g, particleFg, surf.GetBackground(px, py));
        }
    }

    private static Dictionary<string, (int X, int Y)> ComputeSlotPositions(BattleSnapshotDto battle, string selfId)
    {
        var map = new Dictionary<string, (int X, int Y)>(StringComparer.Ordinal);
        var self = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = self?.Side ?? CombatantSide.Allies;

        var allies = battle.Combatants
            .Where(c => c.Side == selfSide)
            .OrderByDescending(c => c.Id == selfId)
            .ThenBy(c => c.IsSummon)
            .ToList();
        var enemies = battle.Combatants.Where(c => c.Side != selfSide).ToList();

        for (var i = 0; i < allies.Count; i++)
            map[allies[i].Id] = AllySlots[i % AllySlots.Length];

        for (var i = 0; i < enemies.Count; i++)
            map[enemies[i].Id] = EnemySlots[i % EnemySlots.Length];

        return map;
    }

    private static QudGlyph PickCombatantGlyph(CombatantSnapshotDto c, string selfId, bool isAllyVisual)
    {
        if (c.Id == selfId) return QudGlyph.HeroSelf;
        if (c.IsSummon) return QudGlyph.SummonAlly;
        if (c.IsPlayer) return isAllyVisual ? QudGlyph.PartyAlly : QudGlyph.OtherPlayer;
        if (isAllyVisual) return QudGlyph.NpcGuard;

        var dummy = new MonsterSummaryDto(c.Id, c.Name, c.Glyph, "#FFF", 0, 0, c.Level, c.Hp, c.MaxHp, null);
        return QudTilesetFactory.PickMonsterGlyph(dummy);
    }

    private static Color GetElementColor(ElementType element, string kind)
    {
        if (kind is "heal" or "summon") return QudTheme.AccentEmerald;
        if (kind is "shield" or "defend" or "chrono") return QudTheme.AccentCyan;
        if (kind is "interrupt" or "transform" or "anomaly") return QudTheme.AccentGold;
        if (kind is "devour" or "domain" or "curse") return QudTheme.AccentMagenta;
        return element switch
        {
            ElementType.Fire => QudTheme.AccentAmber,
            ElementType.Ice => QudTheme.AccentCobalt,
            ElementType.Lightning => QudTheme.AccentGold,
            ElementType.Poison => QudTheme.AccentEmerald,
            ElementType.Holy => QudTheme.AccentGold,
            ElementType.Shadow or ElementType.Arcane => QudTheme.AccentMagenta,
            _ => Color.White
        };
    }

    private CombatUnitAnimState GetOrCreateState(string combatantId)
    {
        if (!_unitStates.TryGetValue(combatantId, out var st))
        {
            st = new CombatUnitAnimState();
            _unitStates[combatantId] = st;
        }
        return st;
    }
}
