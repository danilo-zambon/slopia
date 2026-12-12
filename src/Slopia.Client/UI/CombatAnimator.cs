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
}

internal sealed class CombatFxSprite
{
    public required QudGlyph Glyph { get; init; }
    public Color Color { get; init; }
    public double StartX { get; init; }
    public double StartY { get; init; }
    public double EndX { get; init; }
    public double EndY { get; init; }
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
/// Motor de animação estilo Loop Hero para a arena de combate BTA:
/// - Diorama lateral 32×11 em sprites Caves of Qud 16×16 (escalados 2x/3x para 4K!)
/// - Respiração idle, investida (lunge) ao atacar, projéteis/cortes elementais,
///   hit-flash com recuo, screen-shake em críticos e números flutuantes!
/// </summary>
public sealed class LoopHeroCombatAnimator
{
    public const int StageCols = 32;
    public const int StageRows = 11;

    private readonly Dictionary<string, CombatUnitAnimState> _unitStates = new(StringComparer.Ordinal);
    private readonly List<CombatFxSprite> _activeFx = [];
    private readonly List<FloatingCombatPopup> _popups = [];

    private string? _lastBattleId;
    private long _lastProcessedVisualSeq;
    private double _shakeTimer;
    private double _elapsed;

    // Coordenadas fixas da formação estilo Loop Hero (Esquerda: Aliados, Direita: Inimigos)
    private static readonly (int X, int Y)[] AllySlots = [(6, 5), (4, 3), (4, 8), (8, 7)];
    private static readonly (int X, int Y)[] EnemySlots = [(24, 5), (26, 3), (26, 8), (22, 7)];

    public void Reset()
    {
        _unitStates.Clear();
        _activeFx.Clear();
        _popups.Clear();
        _lastBattleId = null;
        _lastProcessedVisualSeq = 0;
        _shakeTimer = 0;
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

        foreach (var st in _unitStates.Values)
        {
            if (st.LungeTimer > 0) st.LungeTimer = Math.Max(0, st.LungeTimer - deltaSeconds);
            if (st.HitFlashTimer > 0) st.HitFlashTimer = Math.Max(0, st.HitFlashTimer - deltaSeconds);
            if (st.DefendPulseTimer > 0) st.DefendPulseTimer = Math.Max(0, st.DefendPulseTimer - deltaSeconds);
        }

        for (var i = _activeFx.Count - 1; i >= 0; i--)
        {
            _activeFx[i].Elapsed += deltaSeconds;
            if (_activeFx[i].Elapsed >= _activeFx[i].Duration)
                _activeFx.RemoveAt(i);
        }

        for (var i = _popups.Count - 1; i >= 0; i--)
        {
            _popups[i].Elapsed += deltaSeconds;
            if (_popups[i].Elapsed >= _popups[i].Duration)
                _popups.RemoveAt(i);
        }

        // Consome novos eventos visuais emitidos pelo BtaEngine autoritativo
        if (battle.RecentVisualEvents is { Count: > 0 })
        {
            var slotPositions = ComputeSlotPositions(battle, selfId);
            foreach (var ev in battle.RecentVisualEvents.Where(e => e.Seq > _lastProcessedVisualSeq).OrderBy(e => e.Seq))
            {
                _lastProcessedVisualSeq = ev.Seq;
                TriggerVisualEvent(ev, slotPositions);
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
        DrawStageBackdrop(stageSurface, biome, battle.PvpMode == PvpMode.OpenWorldPvp, battle.ActiveTelegraph is not null);

        var positions = ComputeSlotPositions(battle, selfId);
        var self = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = self?.Side ?? CombatantSide.Allies;

        string? hoveredEnemyId = null;

        // Desenha todos os combatentes com respiração idle, sombra no chão, lunge de ataque e hit-flash!
        for (var idx = 0; idx < battle.Combatants.Count; idx++)
        {
            var c = battle.Combatants[idx];
            if (!positions.TryGetValue(c.Id, out var basePos))
                continue;

            var anim = GetOrCreateState(c.Id);
            var isAllyVisual = c.Side == selfSide;

            // Calcula deslocamento de investida (Loop Hero lunge) e recuo ao levar golpe
            var offsetX = 0;
            if (anim.LungeTimer > 0)
            {
                var progress = 1.0 - (anim.LungeTimer / anim.LungeDuration);
                var curve = Math.Sin(progress * Math.PI); // avança suave e retorna
                offsetX += (int)Math.Round(curve * 6.0) * anim.LungeDirection;
            }
            if (anim.HitFlashTimer > 0)
            {
                offsetX += isAllyVisual ? -1 : 1;
            }

            // Respiração idle sutil (alterna leve pulso de brilho/posição a cada 0.65s)
            var breathPhase = Math.Sin((_elapsed * 3.8) + (idx * 1.4));
            var breathY = (c.IsAlive && anim.LungeTimer <= 0 && breathPhase > 0.75) ? -1 : 0;

            var drawX = Math.Clamp(basePos.X + offsetX + shakeX, 1, StageCols - 2);
            var drawY = Math.Clamp(basePos.Y + breathY, 1, StageRows - 2);

            // Verifica clique/hover direto no sprite do inimigo!
            if (!isAllyVisual && c.IsAlive && hoveredStageCell.HasValue)
            {
                var dx = Math.Abs(hoveredStageCell.Value.X - drawX);
                var dy = Math.Abs(hoveredStageCell.Value.Y - drawY);
                if (dx <= 1 && dy <= 1)
                    hoveredEnemyId = c.Id;
            }

            // Sombra no chão abaixo da unidade
            if (basePos.Y + 1 < StageRows)
            {
                stageSurface.SetGlyph(drawX, basePos.Y + 1, (int)QudGlyph.FxGroundShadow, QudTheme.TextDim, stageSurface.GetBackground(drawX, basePos.Y + 1));
            }

            // Aura de Telegraph ao redor do Boss conjurando
            if (battle.ActiveTelegraph is not null && battle.ActiveTelegraph.CasterId == c.Id)
            {
                var telePulse = ((int)(_elapsed * 8) % 2 == 0) ? QudTheme.AccentGold : QudTheme.AccentCrimson;
                if (drawX - 1 >= 0) stageSurface.SetGlyph(drawX - 1, drawY, (int)QudGlyph.EventBeacon, telePulse, QudTheme.DangerBg);
                if (drawX + 1 < StageCols) stageSurface.SetGlyph(drawX + 1, drawY, (int)QudGlyph.EventBeacon, telePulse, QudTheme.DangerBg);
            }

            // Retícula de mira no inimigo selecionado
            if (!isAllyVisual && c.Id == selectedEnemyId && c.IsAlive)
            {
                stageSurface.SetBackground(drawX, drawY, QudTheme.HoverBg);
                if (drawY - 1 >= 0)
                    stageSurface.SetGlyph(drawX, drawY - 1, (int)QudGlyph.HoverReticle, QudTheme.AccentGold, stageSurface.GetBackground(drawX, drawY - 1));
            }

            // Escolhe sprite 16×16 e cor com suporte a hit-flash e derrota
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
            else if (c.Id == selfId)
            {
                fg = QudTheme.AccentGold;
            }
            else if (isAllyVisual)
            {
                fg = c.IsPlayer ? QudTheme.AccentCyan : QudTheme.AccentCobalt;
            }
            else
            {
                fg = glyph == QudGlyph.BossRaid ? QudTheme.AccentCrimson : (glyph == QudGlyph.BossDungeon ? QudTheme.AccentMagenta : QudTheme.AccentAmber);
            }

            stageSurface.SetGlyph(drawX, drawY, (int)glyph, fg, bg);

            // Escudo / Defesa visual ao lado da unidade
            if (c.IsAlive && (c.IsDefending || c.ShieldHp > 0 || anim.DefendPulseTimer > 0))
            {
                var shieldX = Math.Clamp(drawX + (isAllyVisual ? 1 : -1), 0, StageCols - 1);
                stageSurface.SetGlyph(shieldX, drawY, (int)QudGlyph.FxShieldAura, QudTheme.AccentCyan, stageSurface.GetBackground(shieldX, drawY));
            }
        }

        // Desenha projéteis, cortes de espada, explosões mágicas e curas!
        foreach (var fx in _activeFx)
        {
            var t = Math.Clamp(fx.Elapsed / Math.Max(0.01, fx.Duration), 0.0, 1.0);
            var fxX = Math.Clamp((int)Math.Round(fx.StartX + (fx.EndX - fx.StartX) * t), 0, StageCols - 1);
            var fxY = Math.Clamp((int)Math.Round(fx.StartY + (fx.EndY - fx.StartY) * t), 0, StageRows - 1);
            stageSurface.SetGlyph(fxX, fxY, (int)fx.Glyph, fx.Color, stageSurface.GetBackground(fxX, fxY));
        }

        stageSurface.IsDirty = true;

        // Números flutuantes (dano, CRIT, cura, escudo, esquiva) desenhados nítidos sobre o palco Loop Hero!
        foreach (var p in _popups)
        {
            var rise = (int)Math.Floor((p.Elapsed / p.Duration) * 2.5);
            var py = Math.Clamp(p.BaseUiY - rise, 0, StageRows - 1);
            var px = Math.Clamp(p.UiX, 0, Math.Max(0, popupSurface.Width - 14));
            popupSurface.Print(px, py, $" {AsciiUiHelpers.ToSafeAscii(p.Text)} ", p.Color, QudTheme.VoidBg);
        }

        return (positions, hoveredEnemyId);
    }

    private void TriggerVisualEvent(BattleVisualEventDto ev, Dictionary<string, (int X, int Y)> positions)
    {
        var hasActor = positions.TryGetValue(ev.ActorId, out var aPos);
        var hasTarget = positions.TryGetValue(ev.TargetId, out var tPos);

        if (hasActor)
        {
            var actorAnim = GetOrCreateState(ev.ActorId);
            if (ev.Kind is "attack" or "magic" or "miss" or "interrupt")
            {
                actorAnim.LungeDuration = 0.34;
                actorAnim.LungeTimer = 0.34;
                actorAnim.LungeDirection = (hasTarget && tPos.X < aPos.X) ? -1 : 1;
            }
            else if (ev.Kind is "defend" or "shield")
            {
                actorAnim.DefendPulseTimer = 0.55;
            }
        }

        if (hasTarget)
        {
            var targetAnim = GetOrCreateState(ev.TargetId);
            if (ev.Kind is "attack" or "magic" or "interrupt")
            {
                targetAnim.HitFlashTimer = ev.IsCrit ? 0.30 : 0.20;
                if (ev.IsCrit)
                    _shakeTimer = 0.20;
            }

            // Spawna FX sprite animado (corte, bola de fogo, raio arcano, cura, escudo)
            var fxColor = GetElementColor(ev.Element, ev.Kind);
            var (fxGlyph, fromX, fromY) = ev.Kind switch
            {
                "magic" => (ev.Element == ElementType.Fire ? QudGlyph.FxFireball : QudGlyph.FxArcaneBolt, hasActor ? aPos.X : tPos.X, hasActor ? aPos.Y : tPos.Y),
                "heal" => (QudGlyph.FxHealSparkle, tPos.X, tPos.Y),
                "shield" or "defend" => (QudGlyph.FxShieldAura, tPos.X, tPos.Y),
                "interrupt" => (QudGlyph.FxArcaneBolt, tPos.X, tPos.Y),
                _ => (ev.IsCrit ? QudGlyph.FxSlash2 : QudGlyph.FxSlash1, tPos.X, tPos.Y)
            };

            if (ev.Kind != "miss")
            {
                _activeFx.Add(new CombatFxSprite
                {
                    Glyph = fxGlyph,
                    Color = fxColor,
                    StartX = fromX,
                    StartY = fromY,
                    EndX = tPos.X,
                    EndY = tPos.Y,
                    Duration = ev.Kind == "magic" ? 0.32 : 0.28
                });
            }

            // Popup flutuante acima da unidade atingida (converte StageCol -> UI Col = 1 + x*2)
            var popupColor = ev.Kind switch
            {
                "heal" => QudTheme.AccentEmerald,
                "shield" or "defend" => QudTheme.AccentCyan,
                "miss" => QudTheme.TextMuted,
                "interrupt" => QudTheme.AccentGold,
                _ => ev.IsCrit ? QudTheme.AccentGold : QudTheme.AccentCrimson
            };

            _popups.Add(new FloatingCombatPopup
            {
                Text = ev.Label,
                Color = popupColor,
                UiX = Math.Clamp((tPos.X * 2) - 3, 1, 50),
                BaseUiY = Math.Clamp(tPos.Y - 1, 1, StageRows - 2),
                Duration = ev.IsCrit ? 1.35 : 1.05
            });
        }
    }

    private void DrawStageBackdrop(ICellSurface surf, BiomeType biome, bool isOpenPvp, bool telegraphActive)
    {
        var skyBg = isOpenPvp ? new Color(24, 10, 14) : (telegraphActive ? new Color(34, 12, 18) : new Color(11, 18, 28));
        var groundBg = biome switch
        {
            BiomeType.Forest => new Color(14, 28, 20),
            BiomeType.Swamp => new Color(18, 25, 14),
            BiomeType.Desert => new Color(32, 24, 14),
            BiomeType.PvpFrontier => new Color(30, 12, 15),
            _ => new Color(15, 23, 30)
        };
        var groundGlyph = biome switch
        {
            BiomeType.Forest or BiomeType.Plains => QudGlyph.Grass1,
            BiomeType.Swamp => QudGlyph.Swamp,
            BiomeType.Desert => QudGlyph.Sand1,
            BiomeType.PvpFrontier => QudGlyph.PvpGround,
            _ => QudGlyph.DungeonFloor
        };
        var groundFg = biome switch
        {
            BiomeType.Forest or BiomeType.Plains => new Color(46, 94, 62),
            BiomeType.Swamp => new Color(84, 108, 46),
            BiomeType.Desert => new Color(148, 118, 66),
            BiomeType.PvpFrontier => new Color(128, 46, 48),
            _ => new Color(56, 74, 88)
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
                    var showTex = ((x * 7 + y * 13) % 5) == 0;
                    surf.SetGlyph(x, y, showTex ? (int)groundGlyph : (int)QudGlyph.Empty, groundFg, groundBg);
                }
            }
        }

        // Partículas ambientes flutuantes (brasas / vaga-lumes / faíscas místicas)
        for (var p = 0; p < 6; p++)
        {
            var px = (int)(((_elapsed * (2.5 + p * 0.6)) + (p * 7)) % StageCols);
            var py = (int)(Math.Abs(Math.Sin(_elapsed * 1.4 + p)) * (StageRows - 2)) + 1;
            var pCol = (isOpenPvp || telegraphActive) ? QudTheme.AccentCrimson : (biome == BiomeType.Desert ? QudTheme.AccentGold : QudTheme.AccentCyan);
            surf.SetGlyph(px, py, (int)QudGlyph.FxAmbientMote, pCol, surf.GetBackground(px, py));
        }
    }

    private static Dictionary<string, (int X, int Y)> ComputeSlotPositions(BattleSnapshotDto battle, string selfId)
    {
        var map = new Dictionary<string, (int X, int Y)>(StringComparer.Ordinal);
        var self = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = self?.Side ?? CombatantSide.Allies;

        var allies = battle.Combatants.Where(c => c.Side == selfSide).OrderByDescending(c => c.Id == selfId).ToList();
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
        if (c.IsPlayer) return isAllyVisual ? QudGlyph.PartyAlly : QudGlyph.OtherPlayer;
        if (isAllyVisual) return QudGlyph.NpcGuard;

        var dummy = new MonsterSummaryDto(c.Id, c.Name, c.Glyph, "#FFF", 0, 0, c.Level, c.Hp, c.MaxHp, null);
        return QudTilesetFactory.PickMonsterGlyph(dummy);
    }

    private static Color GetElementColor(ElementType element, string kind)
    {
        if (kind == "heal") return QudTheme.AccentEmerald;
        if (kind is "shield" or "defend") return QudTheme.AccentCyan;
        if (kind == "interrupt") return QudTheme.AccentGold;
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
