using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SadConsole;
using Slopia.Client.UI;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using SadColor = SadRogue.Primitives.Color;
using SadPoint = SadRogue.Primitives.Point;

namespace Slopia.Client.Graphics;

/// <summary>
/// Arena de Combate BTA 60 FPS em estilo gráfico Tibia 3/4:
/// - Cenário vivo 32×11 adaptado ao bioma atual (piso detalhado, árvores/pilares/cristais/fogueiras 3/4,
///   sombras suaves, iluminação dinâmica e transformação visual completa durante Expansões de Domínio!)
/// - Heróis animados com o Outfit real de sua Classe Especializada + Monstros e Chefes colossais com
///   avanço fluido (lunge), recuo de impacto, flash de dano, escudo de defesa e mira clicável
/// - Reproduz a SPRITE ÚNICA DE 6 QUADROS (Texture2D) gerada para cada habilidade via TibiaSkillSpriteSynthesizer
///   com trajetória personalizada, rastro e explosão de partículas 60 FPS!
/// </summary>
public sealed class TibiaBattleRenderer
{
    public const int StageCols = BattleStageAnimator.StageCols;
    public const int StageRows = BattleStageAnimator.StageRows;

    private sealed class UnitAnim
    {
        public float LungeTimer;
        public float LungeDuration = 0.36f;
        public int LungeDir;
        public float HitFlashTimer;
        public float RecoilTimer;
        public float DefendTimer;
        public float CastAuraTimer;
        public Color CastAuraColor = Color.Cyan;
    }

    private sealed class ActiveSkillSpriteFx
    {
        public required SkillVisualBlueprint Blueprint { get; init; }
        public Vector2 StartNorm { get; init; }
        public Vector2 EndNorm { get; init; }
        public float Elapsed { get; set; }
        public float Duration { get; init; } = 0.56f;
        public float Delay { get; init; }
        public bool ImpactSpawned { get; set; }
    }

    private sealed class BattleParticle
    {
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public float Life;
        public float MaxLife;
        public float Size;
        public Color Color;
    }

    private sealed class FloatingPopup
    {
        public required string Text { get; init; }
        public SadColor Color { get; init; }
        public float NormX { get; init; }
        public int OffsetCols { get; init; }
        public int BaseUiY { get; init; }
        public double Elapsed { get; set; }
        public double Duration { get; init; } = 1.2;
    }

    private readonly TibiaGraphicsEngine _gfx;
    private readonly Dictionary<string, UnitAnim> _units = new(StringComparer.Ordinal);
    private readonly List<ActiveSkillSpriteFx> _activeSkillFx = [];
    private readonly List<BattleParticle> _particles = [];
    private readonly List<FloatingPopup> _popups = [];
    private readonly Random _rng = new(4242);

    private string? _lastBattleId;
    private long _lastProcessedSeq;
    private double _elapsed;
    private float _shakeTimer;
    private float _domainFlashTimer;
    private float _cinematicBannerTimer;
    private string _cinematicBannerTitle = string.Empty;
    private Color _cinematicBannerColor = Color.Gold;
    private Color _domainFlashColor = new(92, 34, 148);

    // Snapshot atual da batalha para o callback GPU Composing()
    private BattleSnapshotDto? _currentBattle;
    private string _currentSelfId = string.Empty;
    private string? _currentSelectedEnemyId;
    private BiomeType _currentBiome = BiomeType.Plains;
    private Dictionary<string, (int X, int Y)> _currentSlotPositions = new(StringComparer.Ordinal);

    public Action<BattleVisualEventDto>? OnVisualEvent { get; set; }

    private static readonly (int X, int Y)[] AllySlots = [(6, 5), (4, 3), (4, 8), (8, 7), (10, 4), (10, 8)];
    private static readonly (int X, int Y)[] EnemySlots = [(24, 5), (26, 3), (26, 8), (22, 7)];

    public TibiaBattleRenderer(TibiaGraphicsEngine gfx)
    {
        _gfx = gfx;
    }

    public void Reset()
    {
        _units.Clear();
        _activeSkillFx.Clear();
        _particles.Clear();
        _popups.Clear();
        _lastBattleId = null;
        _lastProcessedSeq = 0;
        _shakeTimer = 0f;
        _domainFlashTimer = 0f;
        _currentBattle = null;
    }

    /// <summary>
    /// Pré-aquece as sprite-sheets únicas de todas as habilidades equipadas do personagem para
    /// renderização instantânea sem travamentos no primeiro uso.
    /// </summary>
    public void WarmupSkillSprites(IEnumerable<SkillVisualBlueprint?> blueprints)
    {
        foreach (var bp in blueprints)
        {
            if (bp is not null)
                _gfx.SkillSprites.GetOrSynthesize(bp);
        }
    }

    public void Update(double deltaSeconds, BattleSnapshotDto battle, string selfId)
    {
        _elapsed += deltaSeconds;
        var dt = (float)Math.Clamp(deltaSeconds, 0.001, 0.1);

        if (_lastBattleId != battle.BattleId)
        {
            Reset();
            _lastBattleId = battle.BattleId;
            // Pré-aquece sprites únicas das habilidades de todos os combatentes desta batalha!
            foreach (var c in battle.Combatants)
                WarmupSkillSprites(c.ActiveSkills.Select(s => s.Visual));
        }

        if (_shakeTimer > 0f) _shakeTimer = MathF.Max(0f, _shakeTimer - dt);
        if (_domainFlashTimer > 0f) _domainFlashTimer = MathF.Max(0f, _domainFlashTimer - dt);
        if (_cinematicBannerTimer > 0f) _cinematicBannerTimer = MathF.Max(0f, _cinematicBannerTimer - dt);

        foreach (var u in _units.Values)
        {
            if (u.LungeTimer > 0f) u.LungeTimer = MathF.Max(0f, u.LungeTimer - dt);
            if (u.HitFlashTimer > 0f) u.HitFlashTimer = MathF.Max(0f, u.HitFlashTimer - dt);
            if (u.RecoilTimer > 0f) u.RecoilTimer = MathF.Max(0f, u.RecoilTimer - dt);
            if (u.DefendTimer > 0f) u.DefendTimer = MathF.Max(0f, u.DefendTimer - dt);
            if (u.CastAuraTimer > 0f) u.CastAuraTimer = MathF.Max(0f, u.CastAuraTimer - dt);
        }

        // Atualiza efeitos de sprite única de habilidade + emite rastro e explosão de impacto!
        for (var i = _activeSkillFx.Count - 1; i >= 0; i--)
        {
            var fx = _activeSkillFx[i];
            fx.Elapsed += dt;
            var activeT = fx.Elapsed - fx.Delay;
            if (activeT >= 0f && activeT <= fx.Duration)
            {
                var frac = Math.Clamp(activeT / fx.Duration, 0f, 1f);
                var pos = EvaluateFxNormalizedPos(fx, frac);
                if (fx.Blueprint.HasTrail && _particles.Count < 220)
                {
                    SpawnTrailParticle(pos, fx.Blueprint);
                }
                if (frac >= 0.72f && !fx.ImpactSpawned && fx.Blueprint.HasImpactBurst)
                {
                    fx.ImpactSpawned = true;
                    SpawnImpactBurst(fx.EndNorm, fx.Blueprint);
                }
            }

            if (fx.Elapsed >= fx.Delay + fx.Duration)
                _activeSkillFx.RemoveAt(i);
        }

        // Atualiza partículas físicas 60 FPS
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Life += dt;
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;
            if (p.Life >= p.MaxLife)
                _particles.RemoveAt(i);
        }

        // Atualiza popups flutuantes de dano/cura/status
        for (var i = _popups.Count - 1; i >= 0; i--)
        {
            _popups[i].Elapsed += deltaSeconds;
            if (_popups[i].Elapsed >= _popups[i].Duration)
                _popups.RemoveAt(i);
        }

        // Processa novos eventos visuais vindos do servidor BTA
        if (battle.RecentVisualEvents is { Count: > 0 })
        {
            var slots = ComputeSlotPositions(battle, selfId);
            foreach (var ev in battle.RecentVisualEvents.Where(e => e.Seq > _lastProcessedSeq).OrderBy(e => e.Seq))
            {
                _lastProcessedSeq = ev.Seq;
                TriggerVisualEvent(ev, slots);
                OnVisualEvent?.Invoke(ev);
            }
        }
    }

    public (Dictionary<string, (int X, int Y)> Positions, string? HoveredEnemyId) PrepareFrameAndPopups(
        ICellSurface popupSurface,
        BattleSnapshotDto battle,
        string selfId,
        string? selectedEnemyId,
        BiomeType biome,
        SadPoint? hoveredStageCell)
    {
        _currentBattle = battle;
        _currentSelfId = selfId;
        _currentSelectedEnemyId = selectedEnemyId;
        _currentBiome = biome;
        _currentSlotPositions = ComputeSlotPositions(battle, selfId);

        var self = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = self?.Side ?? CombatantSide.Allies;
        string? hoveredEnemyId = null;

        if (hoveredStageCell is { } hc)
        {
            foreach (var c in battle.Combatants)
            {
                if (!c.IsAlive || c.Side == selfSide) continue;
                if (!_currentSlotPositions.TryGetValue(c.Id, out var pos)) continue;
                if (Math.Abs(hc.X - pos.X) <= 1 && Math.Abs(hc.Y - pos.Y) <= 1)
                {
                    hoveredEnemyId = c.Id;
                    break;
                }
            }
        }

        // Renderiza números flutuantes bonitos SEM FUNDO PRETO ou colorido — apenas texto nítido com subida suave!
        popupSurface.Clear();
        for (var i = 0; i < _popups.Count; i++)
        {
            var pop = _popups[i];
            var frac = Math.Clamp(pop.Elapsed / Math.Max(0.1, pop.Duration), 0.0, 1.0);
            // Curva ease-out suave: sobe rápido no impacto e desacelera no ar!
            var eased = 1.0 - Math.Pow(1.0 - frac, 2.4);
            var staggerY = (i % 3);
            var y = Math.Clamp((int)Math.Round(pop.BaseUiY - (eased * 3.0) - staggerY * 0.5), 0, StageRows - 1);
            var txt = AsciiUiHelpers.ToSafeAscii(pop.Text);
            var anchorX = (int)Math.Round(pop.NormX * popupSurface.Width) + pop.OffsetCols;
            var x = Math.Clamp(anchorX - (txt.Length / 2), 0, Math.Max(0, popupSurface.Width - txt.Length));
            var fadeAlpha = frac > 0.72 ? (byte)Math.Clamp((int)((1.0 - ((frac - 0.72) / 0.28)) * 255), 40, 255) : (byte)255;
            var fg = new SadColor(pop.Color.R, pop.Color.G, pop.Color.B, fadeAlpha);
            popupSurface.Print(x, y, txt, fg, SadColor.Transparent);
        }

        // Destaque cinematográfico curto (0.48s, sem pausar BTA!) para Míticas, Anomalias, Despertar e Ressonância Co-op
        if (_cinematicBannerTimer > 0f && !string.IsNullOrWhiteSpace(_cinematicBannerTitle))
        {
            var bannerTxt = AsciiUiHelpers.ToSafeAscii(_cinematicBannerTitle);
            var bx = Math.Max(0, (popupSurface.Width - bannerTxt.Length) / 2);
            var by = popupSurface.Height / 2;
            var bCol = new SadColor(_cinematicBannerColor.R, _cinematicBannerColor.G, _cinematicBannerColor.B, (byte)255);
            popupSurface.Print(bx, by, bannerTxt, bCol, SadColor.Transparent);
        }
        popupSurface.IsDirty = true;

        return (_currentSlotPositions, hoveredEnemyId);
    }

    public void Draw(SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        if (_currentBattle is null)
            return;

        var battle = _currentBattle;
        var tileH = pixelHeight / (float)StageRows;
        var renderCols = Math.Max(StageCols, (int)MathF.Round(pixelWidth / MathF.Max(1f, tileH)));
        var tileW = pixelWidth / (float)renderCols;
        var spriteUnit = tileH;
        var shakeX = _shakeTimer > 0f ? (int)(MathF.Sin((float)_elapsed * 85f) * 6f) : 0;

        // ===================== 1. CENÁRIO 3/4 DO BIOMA (TIBIA BATTLEGROUND!) =====================
        DrawBiomeArenaBackdrop(sb, pixelWidth, pixelHeight, renderCols, tileW, tileH, shakeX, battle);

        var self = battle.Combatants.FirstOrDefault(c => c.Id == _currentSelfId);
        var selfSide = self?.Side ?? CombatantSide.Allies;
        var idleFrame = (int)(_elapsed * 5.0);

        // ===================== 2. COMBATENTES ORDENADOS POR Y (HERÓIS + INVOCAÇÕES + MONSTROS/CHEFES) =====================
        var ordered = battle.Combatants
            .Where(c => _currentSlotPositions.ContainsKey(c.Id))
            .OrderBy(c => _currentSlotPositions[c.Id].Y)
            .ToList();

        foreach (var c in ordered)
        {
            var (sx, sy) = _currentSlotPositions[c.Id];
            var anim = GetOrCreate(c.Id);
            var isAlly = c.Side == selfSide;

            var lungePx = 0f;
            if (anim.LungeTimer > 0f)
            {
                var p = 1f - (anim.LungeTimer / MathF.Max(0.01f, anim.LungeDuration));
                lungePx = MathF.Sin(p * MathF.PI) * (spriteUnit * 2.8f) * anim.LungeDir;
            }
            var recoilPx = anim.RecoilTimer > 0f ? (isAlly ? -6f : 6f) * (anim.RecoilTimer / 0.22f) : 0f;

            var cx = ((sx + 0.5f) / StageCols) * pixelWidth + lungePx + recoilPx + shakeX;
            var bottomY = (sy + 0.95f) * tileH;

            // Sombra de contato compacta centrada diretamente sob os pés do combatente
            var shW = spriteUnit * (c.IsPlayer ? 1.48f : 1.78f);
            var shH = tileH * 0.36f;
            sb.Draw(_gfx.Terrain.ShadowEllipseTexture,
                new Rectangle((int)(cx - shW * 0.5f), (int)(bottomY - shH * 0.58f), (int)shW, (int)shH),
                Color.White);

            // Aura de conjuração ou transformação no pé do combatente
            if (anim.CastAuraTimer > 0f || !string.IsNullOrWhiteSpace(c.ActiveFormName))
            {
                var auraCol = anim.CastAuraTimer > 0f ? anim.CastAuraColor : new Color(255, 196, 72, 165);
                var r = (int)(spriteUnit * 1.45f);
                sb.Draw(_gfx.Terrain.LightHaloTexture, new Rectangle((int)(cx - r), (int)(bottomY - tileH * 0.7f - r * 0.5f), r * 2, r), auraCol);
            }

            // Alvo selecionado pelo jogador (moldura dourada pulsante!)
            if (!isAlly && c.IsAlive && c.Id == _currentSelectedEnemyId)
            {
                var pulse = (int)(MathF.Sin((float)_elapsed * 8f) * 3f);
                var selRect = new Rectangle((int)(cx - spriteUnit * 1.1f - pulse), (int)(bottomY - tileH * 2.15f - pulse), (int)(spriteUnit * 2.2f + pulse * 2), (int)(tileH * 2.25f + pulse * 2));
                DrawRectOutline(sb, selRect, new Color(255, 224, 72, 235), 2);
            }

            var tint = !c.IsAlive
                ? new Color(110, 96, 108, 120)
                : (anim.HitFlashTimer > 0f
                    ? new Color(255, 120, 120, 255)
                    : (anim.DefendTimer > 0f ? new Color(152, 224, 255, 255) : Color.White));

            var frame = anim.LungeTimer > 0f ? ((int)(_elapsed * 14.0) & 3) : ((idleFrame + sx) & 3);

            if (c.IsPlayer)
            {
                var outfit = TibiaCreatureAtlas.PickHeroOutfit(c.ClassId);
                var drawW = spriteUnit * 2.05f;
                var drawH = tileH * 2.05f;
                var battleDir = isAlly ? FacingDirection.East : FacingDirection.West;
                if (c.VisualSignature is { MaxEquippedRarity: >= ItemRarity.Lendario } rSig)
                {
                    var rCol = rSig.MaxEquippedRarity >= ItemRarity.Mitico
                        ? new Color(255, 78, 128, 105)
                        : new Color(255, 216, 72, 92);
                    var rr = (int)(drawW * 0.72f);
                    sb.Draw(_gfx.Terrain.LightHaloTexture, new Rectangle((int)(cx - rr), (int)(bottomY - drawH * 0.55f - rr), rr * 2, rr * 2), rCol);
                }
                var (tex, src, fx) = c.VisualSignature is not null
                    ? _gfx.Paperdoll.GetPaperdollSprite(c.VisualSignature, battleDir, frame)
                    : _gfx.Creatures.GetHeroDirectionalSprite(outfit, battleDir, frame);
                var dst = new Rectangle((int)(cx - drawW * 0.5f), (int)(bottomY + tileH * 0.04f - drawH), (int)drawW, (int)drawH);
                sb.Draw(tex, dst, src, tint, 0f, Vector2.Zero, fx, 0f);
            }
            else
            {
                // Usa EXATAMENTE o mesmo arquétipo e footprint resolvidos no mapa aberto!
                var mKind = TibiaCreatureAtlas.ResolveCombatantMonsterSprite(c);
                var fp = Math.Max(1, c.TileFootprint);
                var isBoss = c.IsRaidBoss || mKind is TibiaCreatureAtlas.MonsterSpriteKind.DungeonBoss or TibiaCreatureAtlas.MonsterSpriteKind.RaidBoss;
                var isGiant = isBoss || fp >= 2;
                var scale = fp >= 3 || c.IsRaidBoss ? 2.75f : (isGiant ? 2.40f : (c.IsSummon ? 1.85f : 2.05f));
                var drawW = spriteUnit * scale;
                var drawH = tileH * scale;
                var battleDir = isAlly ? FacingDirection.East : FacingDirection.West;
                var (tex, src, fx) = _gfx.Creatures.GetMonsterDirectionalSprite(mKind, battleDir, frame, fp);
                var dst = new Rectangle((int)(cx - drawW * 0.5f), (int)(bottomY + tileH * 0.04f - drawH), (int)drawW, (int)drawH);
                sb.Draw(tex, dst, src, tint, 0f, Vector2.Zero, fx, 0f);
            }

            // Barra de Vida aprimorada (moldura metálica chanfrada + gradiente 2 tons + marcas de 25% + Escudo + Mana!)
            if (c.IsAlive && c.MaxHp > 0)
            {
                var barW = (int)(spriteUnit * 1.95f);
                var barH = 8;
                var bx = (int)(cx - barW * 0.5f);
                var by = (int)(bottomY - tileH * (c.IsPlayer ? 2.18f : 2.34f));
                var ratio = Math.Clamp(c.Hp / (float)c.MaxHp, 0f, 1f);

                // Moldura externa escura + bisel metálico dourado/prateado + trilha funda
                sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx - 2, by - 2, barW + 4, barH + 4), new Color(12, 14, 20, 235));
                var rimCol = isAlly ? new Color(196, 174, 118, 220) : new Color(168, 92, 92, 220);
                DrawRectOutline(sb, new Rectangle(bx - 1, by - 1, barW + 2, barH + 2), rimCol, 1);
                sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx, by, barW, barH), new Color(30, 18, 22, 240));

                // Preenchimento em 3 faixas de luz (brilho superior + corpo + profundidade inferior!)
                var fillW = Math.Max(ratio > 0f ? 2 : 0, (int)MathF.Round(barW * ratio));
                var hpMid = ratio > 0.55f
                    ? new Color(56, 206, 86)
                    : (ratio > 0.28f ? new Color(246, 186, 46) : new Color(232, 48, 52));
                var hpLit = TibiaPixelCanvas.AdjustBrightness(hpMid, 44);
                var hpDark = TibiaPixelCanvas.AdjustBrightness(hpMid, -44);

                if (fillW > 0)
                {
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx, by, fillW, barH), hpMid);
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx, by, fillW, 2), hpLit);
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx, by + barH - 2, fillW, 2), hpDark);
                }

                // Marcações discretas de 25% / 50% / 75% para leitura tática imediata!
                for (var q = 1; q <= 3; q++)
                {
                    var qx = bx + (barW * q / 4);
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(qx, by + 1, 1, barH - 2), new Color(16, 16, 22, 110));
                }

                // Sobreposição luminosa de Escudo (ciano) acima da barra
                if (c.ShieldHp > 0)
                {
                    var shRatio = Math.Clamp(c.ShieldHp / (float)c.MaxHp, 0.10f, 1f);
                    var shieldBarW = (int)MathF.Round(barW * shRatio);
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx - 1, by - 5, barW + 2, 4), new Color(10, 18, 28, 210));
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx, by - 4, shieldBarW, 2), new Color(118, 238, 255));
                }

                // Mini barra de Mana integrada abaixo da vida para jogadores e chefes
                if (c.MaxMp > 0 && (c.IsPlayer || c.MaxHp > 400))
                {
                    var mpRatio = Math.Clamp(c.Mp / (float)c.MaxMp, 0f, 1f);
                    var mpW = (int)MathF.Round(barW * mpRatio);
                    sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx - 1, by + barH + 2, barW + 2, 4), new Color(10, 14, 24, 215));
                    if (mpW > 0)
                        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(bx, by + barH + 3, mpW, 2), new Color(76, 156, 255));
                }
            }
        }

        // ===================== 3. SPRITES ÚNICAS ANIMADAS DE CADA HABILIDADE (6 QUADROS!) =====================
        foreach (var fx in _activeSkillFx)
        {
            var activeT = fx.Elapsed - fx.Delay;
            if (activeT < 0f || activeT > fx.Duration)
                continue;

            var frac = Math.Clamp(activeT / fx.Duration, 0f, 1f);
            var normPos = EvaluateFxNormalizedPos(fx, frac);
            var px = (normPos.X * pixelWidth) + shakeX;
            var py = normPos.Y * pixelHeight;

            var sheet = _gfx.SkillSprites.GetOrSynthesize(fx.Blueprint);
            var frameIdx = Math.Clamp((int)(frac * TibiaSkillSpriteSynthesizer.FrameCount), 0, TibiaSkillSpriteSynthesizer.FrameCount - 1);
            var src = TibiaSkillSpriteSynthesizer.GetFrameSourceRect(frameIdx);

            var baseSize = spriteUnit * 2.5f * (float)fx.Blueprint.Scale;
            var dynamicScale = fx.Blueprint.Motion == SkillVisualMotion.ExpandingRing ? (0.55f + frac * 1.15f) : 1.0f;
            var drawSize = baseSize * dynamicScale;

            // Halo luminoso da cor primária da habilidade!
            var pCol = TibiaPixelCanvas.FromHex(fx.Blueprint.PrimaryColorHex, Color.Cyan);
            var haloR = (int)(drawSize * 0.72f);
            sb.Draw(_gfx.Terrain.LightHaloTexture,
                new Rectangle((int)(px - haloR), (int)(py - haloR), haloR * 2, haloR * 2),
                new Color(pCol.R, pCol.G, pCol.B, (byte)145));

            // Se a habilidade é um feixe conectando conjurador -> alvo, estica a sprite ao longo do eixo!
            if (fx.Blueprint.Motion == SkillVisualMotion.BeamConnect)
            {
                var sxPx = fx.StartNorm.X * pixelWidth + shakeX;
                var syPx = fx.StartNorm.Y * pixelHeight;
                var exPx = fx.EndNorm.X * pixelWidth + shakeX;
                var eyPx = fx.EndNorm.Y * pixelHeight;
                var dx = exPx - sxPx;
                var dy = eyPx - syPx;
                var len = MathF.Max(32f, MathF.Sqrt(dx * dx + dy * dy));
                var angle = MathF.Atan2(dy, dx);
                var beamDst = new Rectangle((int)sxPx, (int)syPx, (int)len, (int)(drawSize * 0.7f));
                sb.Draw(sheet, beamDst, src, Color.White, angle, new Vector2(0, TibiaSkillSpriteSynthesizer.FrameSize * 0.5f), SpriteEffects.None, 0f);
            }
            else
            {
                var flip = fx.EndNorm.X < fx.StartNorm.X ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                var dst = new Rectangle((int)(px - drawSize * 0.5f), (int)(py - drawSize * 0.5f), (int)drawSize, (int)drawSize);
                sb.Draw(sheet, dst, src, Color.White, 0f, Vector2.Zero, flip, 0f);
            }
        }

        // ===================== 4. PARTÍCULAS 60 FPS DE RASTRO E IMPACTO =====================
        foreach (var p in _particles)
        {
            var alpha = 1f - Math.Clamp(p.Life / MathF.Max(0.05f, p.MaxLife), 0f, 1f);
            var col = new Color(p.Color.R, p.Color.G, p.Color.B, (int)(p.Color.A * alpha));
            var sz = (int)MathF.Max(2f, p.Size * (0.6f + alpha * 0.6f));
            sb.Draw(_gfx.Terrain.WhitePixelTexture,
                new Rectangle((int)(p.X * pixelWidth) + shakeX, (int)(p.Y * pixelHeight), sz, sz),
                col);
        }

        // ===================== 5. AURAS 60 FPS DA INDIVIDUALIDADE & BANNER CINEMATOGRÁFICO =====================
        foreach (var c in battle.Combatants)
        {
            if (!c.IsAlive || c.InnateHud is null || c.InnateHud.IsHiddenInPvp) continue;
            if (!_currentSlotPositions.TryGetValue(c.Id, out var slotPos)) continue;
            var cx = (int)(((slotPos.X + 0.5f) / Math.Max(1, renderCols)) * pixelWidth) + shakeX;
            var cy = (int)(((slotPos.Y + 0.5f) / StageRows) * pixelHeight);
            var auraCol = TibiaPixelCanvas.FromHex(c.InnateHud.PrimaryColorHex, Color.MediumPurple);
            var pulse = 0.85f + 0.25f * MathF.Sin((float)_elapsed * 4.5f);
            var rad = (int)((c.InnateHud.IsAwakenedFormActive ? 46f : 32f) * pulse);
            sb.Draw(_gfx.Terrain.LightHaloTexture,
                new Rectangle(cx - rad, cy - rad, rad * 2, rad * 2),
                new Color(auraCol.R, auraCol.G, auraCol.B, (byte)(c.InnateHud.IsAwakenedFormActive ? 145 : 85)));
        }

        if (_cinematicBannerTimer > 0f)
        {
            var frac = Math.Clamp(_cinematicBannerTimer / 0.48f, 0f, 1f);
            var bandH = Math.Max(26, pixelHeight / 7);
            var bandY = (pixelHeight - bandH) / 2;
            sb.Draw(_gfx.Terrain.WhitePixelTexture,
                new Rectangle(0, bandY, pixelWidth, bandH),
                new Color((byte)10, (byte)8, (byte)18, (byte)(185 * frac)));
            sb.Draw(_gfx.Terrain.WhitePixelTexture,
                new Rectangle(0, bandY, pixelWidth, 3),
                new Color(_cinematicBannerColor.R, _cinematicBannerColor.G, _cinematicBannerColor.B, (byte)(240 * frac)));
            sb.Draw(_gfx.Terrain.WhitePixelTexture,
                new Rectangle(0, bandY + bandH - 3, pixelWidth, 3),
                new Color(_cinematicBannerColor.R, _cinematicBannerColor.G, _cinematicBannerColor.B, (byte)(240 * frac)));
        }
    }

    private void DrawBiomeArenaBackdrop(SpriteBatch sb, int pw, int ph, int renderCols, float tileW, float tileH, int shakeX, BattleSnapshotDto battle)
    {
        var groundTile = _currentBiome switch
        {
            BiomeType.Desert => TileType.Sand,
            BiomeType.Savanna => TileType.SavannaGrass,
            BiomeType.Swamp => TileType.Swamp,
            BiomeType.Tundra or BiomeType.FrozenPeaks => TileType.Snow,
            BiomeType.CherryBlossom => TileType.CherryGround,
            BiomeType.MushroomGrove => TileType.MushroomFloor,
            BiomeType.CursedGraveyard => TileType.GraveyardSoil,
            BiomeType.Jungle => TileType.JungleFloor,
            BiomeType.Volcano or BiomeType.Ashlands => TileType.AshGround,
            BiomeType.ArcaneRuins => TileType.RuinsFloor,
            BiomeType.CorruptedAbyss => TileType.AbyssGround,
            BiomeType.CrystalCavern => TileType.CaveFloor,
            BiomeType.PvpFrontier => TileType.PvpGround,
            BiomeType.Town => TileType.TownFloor,
            _ => TileType.Grass
        };

        var waterFrame = (int)(_elapsed * 4.5);
        var propFrame = (int)(_elapsed * 6.0);

        // Chão completo (32×11 normal ou 44×11 widescreen!) em tiles quadrados 32×32 estilo Tibia!
        for (var y = 0; y < StageRows; y++)
        {
            for (var x = 0; x < renderCols; x++)
            {
                var tile = (y == 0 && _currentBiome is BiomeType.Volcano or BiomeType.Ashlands)
                    ? TileType.Lava
                    : ((y == 0 && _currentBiome == BiomeType.Swamp) ? TileType.Water : groundTile);
                var variant = tile is TileType.Lava or TileType.Water ? (waterFrame + x) : (TibiaPixelCanvas.PixelHash(x, y, 83) & 3);
                var src = _gfx.Terrain.GetGroundSourceRect(tile, variant);
                var dst = new Rectangle((int)(x * tileW) + shakeX, (int)(y * tileH), (int)MathF.Ceiling(tileW), (int)MathF.Ceiling(tileH));
                sb.Draw(_gfx.Terrain.GroundTexture, dst, src, Color.White);
            }
        }

        // Decoração 3/4 na moldura superior da arena (árvores, cristais, pilares e tochas vivas!)
        var borderProp = _currentBiome switch
        {
            BiomeType.CherryBlossom => TibiaTerrainAtlas.PropKind.TreeCherry,
            BiomeType.Tundra or BiomeType.FrozenPeaks => TibiaTerrainAtlas.PropKind.TreePine,
            BiomeType.Desert or BiomeType.Savanna => TibiaTerrainAtlas.PropKind.TreePalm,
            BiomeType.MushroomGrove => TibiaTerrainAtlas.PropKind.TreeMushroom,
            BiomeType.CrystalCavern or BiomeType.ArcaneRuins => TibiaTerrainAtlas.PropKind.Crystal,
            BiomeType.Volcano or BiomeType.Ashlands => TibiaTerrainAtlas.PropKind.Campfire,
            BiomeType.CorruptedAbyss or BiomeType.CursedGraveyard => TibiaTerrainAtlas.PropKind.Monument,
            _ => TibiaTerrainAtlas.PropKind.TreeOak
        };

        int[] decorXs = renderCols > 36
            ? [1, 5, 10, 15, 22, 29, 34, 39, 42]
            : [1, 5, 11, 16, 21, 27, 30];
        foreach (var dx in decorXs)
        {
            var isTorch = renderCols > 36 ? (dx is 15 or 29) : (dx is 11 or 21);
            var pk = isTorch ? TibiaTerrainAtlas.PropKind.Campfire : borderProp;
            var pFrame = (isTorch || pk == TibiaTerrainAtlas.PropKind.Crystal) ? ((propFrame + dx) & 3) : 0;
            var src = _gfx.Terrain.GetPropSourceRect(pk, pFrame);
            var dst = new Rectangle((int)(dx * tileW) + shakeX, (int)(tileH * 0.25f), (int)MathF.Ceiling(tileW), (int)MathF.Ceiling(tileH * 1.5f));
            sb.Draw(_gfx.Terrain.PropsTexture, dst, src, Color.White);
            if (isTorch)
            {
                var r = (int)(tileH * 2.5f);
                sb.Draw(_gfx.Terrain.LightHaloTexture, new Rectangle(dst.Center.X - r, dst.Center.Y - r, r * 2, r * 2), new Color(255, 166, 62, 105));
            }
        }

        // Transformação atmosférica dramática quando há Expansão de Domínio ativa ou Telegraph de Chefe!
        if (battle.ActiveDomain is { } dom)
        {
            var domCol = dom.ArenaTheme switch
            {
                DomainArenaTheme.CrimsonShrine or DomainArenaTheme.BladeField => new Color(156, 22, 34, 88),
                DomainArenaTheme.GoldenSanctuary => new Color(214, 172, 42, 74),
                DomainArenaTheme.FrozenClock => new Color(46, 138, 214, 86),
                DomainArenaTheme.ShadowThrone or DomainArenaTheme.AntiMagicAbyss => new Color(24, 12, 48, 120),
                _ => new Color(96, 36, 168, 86)
            };
            sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(0, 0, pw, ph), domCol);
        }
        else if (battle.ActiveTelegraph is not null)
        {
            var pulseA = 36 + (int)(MathF.Sin((float)_elapsed * 12f) * 24f);
            sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(0, 0, pw, ph), new Color(196, 22, 34, Math.Clamp(pulseA, 12, 72)));
        }

        if (_domainFlashTimer > 0f)
        {
            var a = (int)((_domainFlashTimer / 0.55f) * 140f);
            sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(0, 0, pw, ph), new Color(_domainFlashColor.R, _domainFlashColor.G, _domainFlashColor.B, Math.Clamp(a, 0, 160)));
        }
    }

    private void TriggerVisualEvent(BattleVisualEventDto ev, Dictionary<string, (int X, int Y)> slots)
    {
        var hasActor = slots.TryGetValue(ev.ActorId, out var aPos);
        var hasTarget = slots.TryGetValue(ev.TargetId, out var tPos);
        if (!hasActor) aPos = (6, 5);
        if (!hasTarget) tPos = (24, 5);

        var actorAnim = GetOrCreate(ev.ActorId);
        var targetAnim = GetOrCreate(ev.TargetId);

        var startNorm = new Vector2((aPos.X + 0.5f) / StageCols, (aPos.Y + 0.25f) / StageRows);
        var endNorm = new Vector2((tPos.X + 0.5f) / StageCols, (tPos.Y + 0.25f) / StageRows);

        // Constrói ou usa a planta visual ÚNICA da habilidade gerada na criação do personagem!
        var bp = ev.SkillVisual ?? BuildFallbackEventBlueprint(ev);
        _gfx.SkillSprites.GetOrSynthesize(bp);

        if (ev.ActorId != ev.TargetId)
        {
            actorAnim.LungeTimer = actorAnim.LungeDuration;
            actorAnim.LungeDir = tPos.X >= aPos.X ? 1 : -1;
        }
        actorAnim.CastAuraTimer = 0.45f;
        actorAnim.CastAuraColor = TibiaPixelCanvas.FromHex(bp.PrimaryColorHex, Color.Cyan);

        if (ev.Kind is "defend" or "shield" or "counter")
        {
            targetAnim.DefendTimer = 0.55f;
        }
        else if (ev.Kind is not ("heal" or "miss" or "charge" or "transform" or "summon" or "trap"))
        {
            targetAnim.HitFlashTimer = ev.IsCrit ? 0.34f : 0.20f;
            targetAnim.RecoilTimer = 0.22f;
            if (ev.IsCrit || ev.Kind is "domain" or "meteor" or "anomaly")
                _shakeTimer = 0.28f;
        }

        if (ev.Kind is "domain" or "anomaly" or "coop_resonance" or "innate_payoff" or "awakened_form" or "personal_domain")
        {
            _domainFlashTimer = 0.55f;
            _domainFlashColor = TibiaPixelCanvas.FromHex(bp.PrimaryColorHex, new Color(118, 36, 178));
            _cinematicBannerTimer = 0.48f;
            _cinematicBannerTitle = string.IsNullOrWhiteSpace(ev.Label) ? "MANIFESTAÇÃO SUPREMA!" : ev.Label;
            _cinematicBannerColor = ev.Kind == "coop_resonance" ? new Color(255, 224, 82)
                : ev.Kind == "awakened_form" ? new Color(100, 240, 255)
                : ev.Kind == "personal_domain" ? new Color(235, 110, 255)
                : new Color(255, 96, 132);
        }

        _activeSkillFx.Add(new ActiveSkillSpriteFx
        {
            Blueprint = bp,
            StartNorm = startNorm,
            EndNorm = endNorm,
            Duration = bp.Motion is SkillVisualMotion.BeamConnect or SkillVisualMotion.ExpandingRing ? 0.62f : 0.50f
        });

        // Mensagem flutuante expressiva SEM caixa/fundo — apenas texto limpo e vibrante!
        var popColor = ev.Kind switch
        {
            "heal" => new SadColor(96, 255, 146),
            "shield" or "defend" or "counter" => new SadColor(112, 238, 255),
            "miss" => new SadColor(196, 206, 220),
            "domain" or "anomaly" or "summon" => new SadColor(232, 132, 255),
            _ => ev.IsCrit ? new SadColor(255, 226, 78) : new SadColor(255, 92, 92)
        };
        if (!string.IsNullOrWhiteSpace(ev.Label))
        {
            var pretty = ev.IsCrit && !ev.Label.Contains('!') ? $"* {ev.Label}! *" : ev.Label;
            var offsetX = ((_popups.Count % 3) - 1) * 2;
            _popups.Add(new FloatingPopup
            {
                Text = pretty,
                Color = popColor,
                NormX = (tPos.X + 0.5f) / StageCols,
                OffsetCols = offsetX,
                BaseUiY = Math.Max(0, tPos.Y - 1),
                Duration = ev.IsCrit ? 1.45 : 1.25
            });
        }
    }

    private static Vector2 EvaluateFxNormalizedPos(ActiveSkillSpriteFx fx, float t) => fx.Blueprint.Motion switch
    {
        SkillVisualMotion.Projectile => Vector2.Lerp(fx.StartNorm, fx.EndNorm, t) + new Vector2(0, -MathF.Sin(t * MathF.PI) * 0.12f),
        SkillVisualMotion.FallingFromSky => Vector2.Lerp(new Vector2(fx.EndNorm.X - 0.08f, -0.08f), fx.EndNorm, t),
        SkillVisualMotion.MeleeArc => Vector2.Lerp(fx.StartNorm, fx.EndNorm, MathF.Min(1f, t * 2.2f)),
        SkillVisualMotion.OrbitingSwarm => fx.EndNorm + new Vector2(MathF.Cos(t * MathF.Tau) * 0.06f, MathF.Sin(t * MathF.Tau) * 0.09f),
        SkillVisualMotion.SelfAura => fx.StartNorm,
        _ => fx.EndNorm
    };

    private void SpawnTrailParticle(Vector2 pos, SkillVisualBlueprint bp)
    {
        var c1 = TibiaPixelCanvas.FromHex(bp.SecondaryColorHex, Color.White);
        var c2 = TibiaPixelCanvas.FromHex(bp.AccentColorHex, Color.Gold);
        _particles.Add(new BattleParticle
        {
            X = pos.X + (float)(_rng.NextDouble() * 0.02 - 0.01),
            Y = pos.Y + (float)(_rng.NextDouble() * 0.03 - 0.015),
            Vx = (float)(_rng.NextDouble() * 0.06 - 0.03),
            Vy = (float)(_rng.NextDouble() * 0.08 - 0.06),
            Life = 0f,
            MaxLife = 0.28f + (float)_rng.NextDouble() * 0.22f,
            Size = 3f + _rng.Next(0, 4),
            Color = _rng.Next(2) == 0 ? c1 : c2
        });
    }

    private void SpawnImpactBurst(Vector2 pos, SkillVisualBlueprint bp)
    {
        var c1 = TibiaPixelCanvas.FromHex(bp.PrimaryColorHex, Color.Orange);
        var c2 = TibiaPixelCanvas.FromHex(bp.AccentColorHex, Color.White);
        for (var i = 0; i < 16; i++)
        {
            var a = (float)(_rng.NextDouble() * Math.PI * 2.0);
            var spd = 0.08f + (float)_rng.NextDouble() * 0.18f;
            _particles.Add(new BattleParticle
            {
                X = pos.X,
                Y = pos.Y,
                Vx = MathF.Cos(a) * spd,
                Vy = MathF.Sin(a) * spd * 1.4f,
                Life = 0f,
                MaxLife = 0.30f + (float)_rng.NextDouble() * 0.25f,
                Size = 3f + _rng.Next(0, 4),
                Color = i % 2 == 0 ? c1 : c2
            });
        }
    }

    private static SkillVisualBlueprint BuildFallbackEventBlueprint(BattleVisualEventDto ev)
    {
        var arch = ev.Kind switch
        {
            "heal" => SkillVisualArchetype.HealingBloom,
            "shield" or "defend" or "counter" => SkillVisualArchetype.ShieldDome,
            "meteor" => SkillVisualArchetype.MeteorDrop,
            "lightning" => SkillVisualArchetype.LightningStrike,
            "domain" => SkillVisualArchetype.DomainExpansion,
            "summon" => SkillVisualArchetype.SummonPortal,
            "chrono" => SkillVisualArchetype.ChronoClock,
            "devour" or "curse" => SkillVisualArchetype.ShadowVortex,
            "fire" => SkillVisualArchetype.EnergyOrb,
            "arcane" or "anomaly" => SkillVisualArchetype.RunicCircle,
            _ => SkillVisualArchetype.SlashArc
        };
        var dummySkill = new SkillDefinition
        {
            Id = ev.SkillId ?? $"evt_{ev.Kind}_{ev.Element}",
            Name = ev.SkillName ?? ev.Label,
            Description = string.Empty,
            Element = ev.Element,
            Target = ev.ActorId == ev.TargetId ? SkillTarget.Self : SkillTarget.SingleEnemy
        };
        var bp = SkillVisualBlueprintGenerator.GenerateForSkill(dummySkill, extraSeed: (int)arch * 313);
        return bp with { Archetype = arch };
    }

    private UnitAnim GetOrCreate(string id)
    {
        if (!_units.TryGetValue(id, out var st))
        {
            st = new UnitAnim();
            _units[id] = st;
        }
        return st;
    }

    private static Dictionary<string, (int X, int Y)> ComputeSlotPositions(BattleSnapshotDto battle, string selfId)
    {
        var result = new Dictionary<string, (int X, int Y)>(StringComparer.Ordinal);
        var self = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = self?.Side ?? CombatantSide.Allies;

        var allies = battle.Combatants.Where(c => c.Side == selfSide).OrderByDescending(c => c.Id == selfId).ToList();
        var enemies = battle.Combatants.Where(c => c.Side != selfSide).ToList();

        for (var i = 0; i < allies.Count && i < AllySlots.Length; i++)
            result[allies[i].Id] = AllySlots[i];
        for (var i = 0; i < enemies.Count && i < EnemySlots.Length; i++)
            result[enemies[i].Id] = EnemySlots[i];
        return result;
    }

    private void DrawRectOutline(SpriteBatch sb, Rectangle r, Color col, int t)
    {
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Y, r.Width, t), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Bottom - t, r.Width, t), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.X, r.Y, t, r.Height), col);
        sb.Draw(_gfx.Terrain.WhitePixelTexture, new Rectangle(r.Right - t, r.Y, t, r.Height), col);
    }
}
