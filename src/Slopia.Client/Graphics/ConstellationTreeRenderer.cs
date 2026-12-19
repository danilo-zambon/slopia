using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

public sealed record PlannedConstellationPath(
    string TargetNodeId,
    List<string> PathNodeIds,
    int TotalPointCost,
    int MaxRequiredLevel,
    int CombosActivated);

/// <summary>
/// Renderizador GPU 60 FPS da Constelação Radial Unificada (~145 nós, 6 rotas + 12 pontes + Centro):
/// - Medalhões esculpidos em pixel-art 3D (círculos chanfrados, diamantes de ponte, octógonos de ápice,
///   estrelas de anomalia, escudos de exploração e brasão solar central)
/// - Ícones reais do OpenTibia Sprite Pack (24×24) desenhados DENTRO de cada nó conforme a natureza da skill!
/// - Zoom/pan suaves, conexões com brilho duplo, highlight de combos, planejador de caminho (clique direito)
///   e anel pulsante para nós desbloqueáveis!
/// </summary>
public sealed class ConstellationTreeRenderer
{
    private readonly TibiaGraphicsEngine _gfx;
    private CharacterSheetMessage? _sheet;
    private string? _selectedNodeId;
    private string? _hoveredNodeId;
    private PlannedConstellationPath? _plannedPath;
    private string _searchFilter = string.Empty;
    private string _quickFilterMode = "all";

    private float _zoom = 1.0f;
    private float _targetZoom = 1.0f;
    private Vector2 _pan = Vector2.Zero;
    private Vector2 _targetPan = Vector2.Zero;
    private float _animTime;
    private int _lastPixelWidth = 1;
    private int _lastPixelHeight = 1;

    // Texturas GPU pré-geradas sob demanda (custo 0 por frame!)
    private Texture2D? _medallionCircle;
    private Texture2D? _medallionDiamond;
    private Texture2D? _medallionOctagon;
    private Texture2D? _medallionAnomaly;
    private Texture2D? _medallionWorld;
    private Texture2D? _medallionCenter;
    private Texture2D? _nodeIconsAtlas;

    private static readonly Color[] RouteColors =
    [
        new(92, 198, 248),   // Rota 0 (Nascença A) — Azul Celeste
        new(244, 198, 86),   // Rota 1 (Nascença B) — Ouro Solar
        new(218, 118, 250),  // Rota 2 (Híbrida A) — Violeta Individualidade
        new(88, 224, 146),   // Rota 3 (Especializada A) — Esmeralda
        new(242, 112, 112),  // Rota 4 (Especializada B) — Carmesim
        new(152, 148, 252)   // Rota 5 (Híbrida B) — Índigo Estelar
    ];

    // 16 ícones temáticos reais do OTSP (4×4 grid de 24×24)
    private static readonly int[] IconOtspIds =
    [
        1686, // 0: Espada (Dano físico / Corte)
        1842, // 1: Machado (Execução / Quebra)
        1900, // 2: Cajado (Dano mágico / Elemental)
        1899, // 3: Grimório (Domínio / Invocação / Passiva arcana)
        1927, // 4: Escudo (Defesa / Barreira / Contra-Postura)
        2133, // 5: Poção/Cura (Cura / Regeneração / Elo)
        2164, // 6: Chama (Fogo / Queimadura / Sobrecarga)
        2161, // 7: Cristal (Gelo / Raio / Fenômeno)
        1863, // 8: Foice (Sombra / Sangue / Veneno)
        2118, // 9: Relógio (Tempo / BTA / Eco)
        1883, // 10: Arco (Multi-hit / Cadeia / Marca)
        2148, // 11: Anel (Buff / Postura / Conversão)
        2219, // 12: Diamante (Ponte de Sinergia)
        2098, // 13: Botas (Gameplay de Mundo / Exploração)
        1977, // 14: Coroa (Ápice / Keystone / Mítica)
        2124  // 15: Estrela/Individualidade (Centro / Anomalia)
    ];

    public ConstellationTreeRenderer(TibiaGraphicsEngine gfx)
    {
        _gfx = gfx;
    }

    public float Zoom => _zoom;
    public PlannedConstellationPath? PlannedPath => _plannedPath;
    public string QuickFilterMode => _quickFilterMode;
    public string SearchFilter => _searchFilter;

    public void SetSearchAndFilter(string search, string mode)
    {
        _searchFilter = search ?? string.Empty;
        _quickFilterMode = string.IsNullOrWhiteSpace(mode) ? "all" : mode;
    }

    public void AdjustZoom(float delta) =>
        _targetZoom = Math.Clamp(_targetZoom + delta, 0.60f, 2.30f);

    public void PanByPixels(float dx, float dy)
    {
        var limit = MathF.Max(520f, 650f * _targetZoom);
        _targetPan = new Vector2(
            Math.Clamp(_targetPan.X + dx, -limit, limit),
            Math.Clamp(_targetPan.Y + dy, -limit, limit));
    }

    public void Recenter()
    {
        _targetZoom = 1.0f;
        _targetPan = Vector2.Zero;
    }

    public void ClearPlannedPath() => _plannedPath = null;

    public void Update(
        double deltaSeconds,
        CharacterSheetMessage? sheet,
        string? selectedNodeId,
        string? hoveredNodeId)
    {
        _sheet = sheet;
        _selectedNodeId = selectedNodeId;
        _hoveredNodeId = hoveredNodeId;
        var dt = (float)Math.Clamp(deltaSeconds, 0.001, 0.05);
        _animTime += dt;

        var lerp = 1f - MathF.Exp(-dt * 12f);
        _zoom += (_targetZoom - _zoom) * lerp;
        _pan += (_targetPan - _pan) * lerp;
    }

    public SkillTreeNode? PickNodeAtPixel(int localPxX, int localPxY)
    {
        if (_sheet is null || _sheet.AvailableTreeNodes.Count == 0)
            return null;

        SkillTreeNode? best = null;
        var bestDistSq = float.MaxValue;
        var hitRadius = Math.Clamp(16f * _zoom, 11f, 28f);

        foreach (var node in _sheet.AvailableTreeNodes)
        {
            var pos = NodeToScreenPixel(node, _lastPixelWidth, _lastPixelHeight);
            var dx = localPxX - pos.X;
            var dy = localPxY - pos.Y;
            var d2 = dx * dx + dy * dy;
            if (d2 <= hitRadius * hitRadius && d2 < bestDistSq)
            {
                bestDistSq = d2;
                best = node;
            }
        }
        return best;
    }

    public PlannedConstellationPath? PlanPathToNode(CharacterSheetMessage sheet, string targetNodeId)
    {
        var byId = sheet.AvailableTreeNodes.ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);
        if (!byId.TryGetValue(targetNodeId, out var target))
            return null;

        var unlocked = new HashSet<string>(sheet.UnlockedNodeIds, StringComparer.OrdinalIgnoreCase);
        if (unlocked.Contains(target.NodeId))
        {
            _plannedPath = new PlannedConstellationPath(target.NodeId, [target.NodeId], 0, target.RequiredLevel, 0);
            return _plannedPath;
        }

        var dist = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var pq = new PriorityQueue<string, int>();
        var children = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in sheet.AvailableTreeNodes)
        {
            foreach (var p in n.GetEffectiveParentIds())
            {
                if (!children.TryGetValue(p, out var list))
                {
                    list = [];
                    children[p] = list;
                }
                list.Add(n.NodeId);
            }
        }

        var prev = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in unlocked)
        {
            dist[u] = 0;
            pq.Enqueue(u, 0);
        }

        while (pq.Count > 0)
        {
            var cur = pq.Dequeue();
            if (cur.Equals(target.NodeId, StringComparison.OrdinalIgnoreCase))
                break;

            if (!children.TryGetValue(cur, out var nexts))
                continue;

            var curCost = dist[cur];
            foreach (var nxtId in nexts)
            {
                if (!byId.TryGetValue(nxtId, out var nxtNode)) continue;
                var stepCost = unlocked.Contains(nxtId) ? 0 : Math.Max(1, nxtNode.PointCost);
                var cand = curCost + stepCost;
                if (!dist.TryGetValue(nxtId, out var old) || cand < old)
                {
                    dist[nxtId] = cand;
                    prev[nxtId] = cur;
                    pq.Enqueue(nxtId, cand);
                }
            }
        }

        if (!dist.TryGetValue(target.NodeId, out var totalCost))
            return null;

        var path = new List<string>();
        var cursor = target.NodeId;
        while (!string.IsNullOrWhiteSpace(cursor))
        {
            path.Add(cursor);
            if (unlocked.Contains(cursor))
                break;
            if (!prev.TryGetValue(cursor, out cursor!))
                break;
        }
        path.Reverse();

        var maxLv = path.Where(id => !unlocked.Contains(id) && byId.ContainsKey(id))
            .Select(id => byId[id].RequiredLevel)
            .DefaultIfEmpty(target.RequiredLevel)
            .Max();
        var combos = path.Count(id => byId.TryGetValue(id, out var n) && (n.ComboRole is ComboRole.Finisher or ComboRole.Bridge or ComboRole.Keystone));

        _plannedPath = new PlannedConstellationPath(target.NodeId, path, totalCost, maxLv, combos);
        return _plannedPath;
    }

    public void Draw(SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        EnsureNodeTextures(sb.GraphicsDevice);
        _lastPixelWidth = Math.Max(1, pixelWidth);
        _lastPixelHeight = Math.Max(1, pixelHeight);

        var white = _gfx.Terrain.WhitePixelTexture;
        var halo = _gfx.Terrain.LightHaloTexture;

        // 1. Fundo celestial profundo estilo grimório/constelação medieval
        sb.Draw(white, new Rectangle(0, 0, pixelWidth, pixelHeight), new Color(12, 15, 24));
        var center = new Vector2(pixelWidth * 0.5f, pixelHeight * 0.5f) + _pan;
        var maxRadius = MathF.Min(pixelWidth, pixelHeight) * 0.44f * _zoom;

        // Nebulosa central suave
        var nebR = (int)(maxRadius * 1.15f);
        sb.Draw(halo, new Rectangle((int)(center.X - nebR), (int)(center.Y - nebR), nebR * 2, nebR * 2), new Color(42, 56, 94, 48));

        // Estrelas cintilantes no fundo
        for (var s = 0; s < 64; s++)
        {
            var sx = (int)((MathF.Sin(s * 71.3f + 0.4f) * 0.5f + 0.5f) * pixelWidth);
            var sy = (int)((MathF.Cos(s * 39.7f + 0.9f) * 0.5f + 0.5f) * pixelHeight);
            var tw = 45 + (int)(MathF.Sin(_animTime * 1.8f + s) * 35);
            var sz = (s % 5) == 0 ? 2 : 1;
            sb.Draw(white, new Rectangle(sx, sy, sz, sz), new Color(196, 214, 248, tw));
        }

        // 6 raios divisores sutis separando as 6 rotas temáticas
        for (var sec = 0; sec < 6; sec++)
        {
            var ang = (sec * MathF.PI / 3f) + (MathF.PI / 6f);
            var end = center + new Vector2(MathF.Cos(ang) * maxRadius * 1.05f, MathF.Sin(ang) * maxRadius * 1.05f);
            DrawLine(sb, white, center, end, new Color(46, 54, 76, 60), 1f);
        }

        // Anéis guia concêntricos (Anéis 1..6)
        for (var r = 1; r <= 6; r++)
        {
            var rad = maxRadius * (r / 6f);
            var ringCol = r is 3 or 6 ? new Color(84, 76, 58, 92) : new Color(40, 48, 68, 80);
            DrawCircleOutline(sb, white, center, rad, ringCol, segments: 64);
        }

        if (_sheet is null || _sheet.AvailableTreeNodes.Count == 0)
            return;

        var byId = _sheet.AvailableTreeNodes.ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);
        var unlocked = new HashSet<string>(_sheet.UnlockedNodeIds, StringComparer.OrdinalIgnoreCase);
        var plannedSet = _plannedPath is not null
            ? new HashSet<string>(_plannedPath.PathNodeIds, StringComparer.OrdinalIgnoreCase)
            : [];

        var focusId = _hoveredNodeId ?? _selectedNodeId;
        var comboHighlights = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(focusId) && byId.TryGetValue(focusId, out var focusNode) && focusNode.ComboWithNodeIds is not null)
        {
            foreach (var cid in focusNode.ComboWithNodeIds)
                comboHighlights.Add(cid);
        }

        // 2. Conexões duplas (halo suave + fio principal nítido)
        foreach (var node in _sheet.AvailableTreeNodes)
        {
            var p2 = NodeToScreenPixel(node, pixelWidth, pixelHeight);
            var nodeUnlocked = unlocked.Contains(node.NodeId);

            foreach (var parentId in node.GetEffectiveParentIds())
            {
                if (!byId.TryGetValue(parentId, out var parent)) continue;
                var p1 = NodeToScreenPixel(parent, pixelWidth, pixelHeight);
                var parentUnlocked = unlocked.Contains(parentId);
                var onPlanned = plannedSet.Contains(node.NodeId) && plannedSet.Contains(parentId);

                if (onPlanned)
                {
                    DrawLine(sb, white, p1, p2, new Color(255, 224, 96, 85), 7f);
                    DrawLine(sb, white, p1, p2, new Color(255, 246, 178, 245), 3f);
                }
                else if (nodeUnlocked && parentUnlocked)
                {
                    var rc = node.IsBridgeNode ? new Color(255, 212, 78) : GetRouteColor(node.RouteIndex);
                    DrawLine(sb, white, p1, p2, new Color((int)rc.R, (int)rc.G, (int)rc.B, 72), 6f);
                    DrawLine(sb, white, p1, p2, rc, 2.4f);
                }
                else if (parentUnlocked)
                {
                    var rc = node.IsBridgeNode ? new Color(255, 212, 78) : GetRouteColor(node.RouteIndex);
                    DrawLine(sb, white, p1, p2, new Color((int)rc.R, (int)rc.G, (int)rc.B, 145), 1.8f);
                }
                else
                {
                    DrawLine(sb, white, p1, p2, new Color(56, 62, 82, 105), 1.2f);
                }
            }
        }

        // 3. Arcos luminosos de Sinergia/Combo ao passar o mouse ou selecionar nó
        if (!string.IsNullOrWhiteSpace(focusId) && byId.TryGetValue(focusId, out var fNode) && comboHighlights.Count > 0)
        {
            var fp = NodeToScreenPixel(fNode, pixelWidth, pixelHeight);
            var pulse = 0.65f + 0.35f * MathF.Sin(_animTime * 6f);
            var comboGlow = new Color(255, 220, 82, (int)(90 * pulse));
            var comboCol = new Color(255, 242, 138, (int)(225 * pulse));
            foreach (var cid in comboHighlights)
            {
                if (byId.TryGetValue(cid, out var cn))
                {
                    var cp = NodeToScreenPixel(cn, pixelWidth, pixelHeight);
                    DrawLine(sb, white, fp, cp, comboGlow, 6.5f);
                    DrawLine(sb, white, fp, cp, comboCol, 2.2f);
                }
            }
        }

        // 4. Medalhões Esculpidos + Ícones Reais OTSP para cada Nó!
        var hasFilter = !string.IsNullOrWhiteSpace(_searchFilter) || _quickFilterMode != "all";
        foreach (var node in _sheet.AvailableTreeNodes)
        {
            var pos = NodeToScreenPixel(node, pixelWidth, pixelHeight);
            var isUnlocked = unlocked.Contains(node.NodeId);
            var isSelected = string.Equals(node.NodeId, _selectedNodeId, StringComparison.OrdinalIgnoreCase);
            var isHovered = string.Equals(node.NodeId, _hoveredNodeId, StringComparison.OrdinalIgnoreCase);
            var isCombo = comboHighlights.Contains(node.NodeId);
            var isPlanned = plannedSet.Contains(node.NodeId);
            var matchesFilter = !hasFilter || MatchesFilter(node);
            var parentOk = node.GetEffectiveParentIds().All(p => false) || node.GetEffectiveParentIds().Any(p => unlocked.Contains(p));
            var isAvailable = !isUnlocked && parentOk && _sheet.Level >= node.RequiredLevel;

            var baseRadius = node.Ring == 0 ? 19f
                : node.IsRareAnomaly || node.Rarity == SkillRarity.Mitica ? 14.5f
                : node.ComboRole is ComboRole.Keystone or ComboRole.Bridge ? 13.5f
                : 11f;
            var radius = Math.Clamp(baseRadius * _zoom, 7f, 28f);

            var rarityCol = GetRarityColor(node.Rarity);
            var frameTint = rarityCol;
            var iconTint = Color.White;

            if (!matchesFilter)
            {
                frameTint = new Color(48, 52, 64, 105);
                iconTint = new Color(90, 96, 110, 95);
            }
            else if (!isUnlocked && !isAvailable && !isPlanned && !isSelected && !isCombo)
            {
                frameTint = new Color((int)(rarityCol.R * 0.48f), (int)(rarityCol.G * 0.48f), (int)(rarityCol.B * 0.48f), 215);
                iconTint = new Color(135, 140, 152, 185);
            }
            else if (isAvailable)
            {
                var avPulse = 0.85f + 0.15f * MathF.Sin(_animTime * 4.5f + node.RouteIndex);
                frameTint = new Color(
                    Math.Min(255, (int)(rarityCol.R * avPulse + 30)),
                    Math.Min(255, (int)(rarityCol.G * avPulse + 30)),
                    Math.Min(255, (int)(rarityCol.B * avPulse + 20)),
                    255);
            }

            // Aura luminosa por trás do medalhão
            if (isUnlocked || isAvailable || isSelected || isCombo || isPlanned || node.IsRareAnomaly || (hasFilter && matchesFilter))
            {
                var pulse = node.IsRareAnomaly || isSelected || isCombo || isAvailable
                    ? (0.88f + 0.20f * MathF.Sin(_animTime * 5f))
                    : 1f;
                var hr = (int)(radius * 2.15f * pulse);
                var haloCol = isSelected ? new Color(255, 250, 200, 195)
                    : isCombo ? new Color(255, 224, 86, 175)
                    : isPlanned ? new Color(255, 245, 180, 165)
                    : isAvailable ? new Color(110, 244, 158, 125)
                    : new Color((int)rarityCol.R, (int)rarityCol.G, (int)rarityCol.B, isUnlocked ? 135 : 85);
                sb.Draw(halo, new Rectangle((int)(pos.X - hr), (int)(pos.Y - hr), hr * 2, hr * 2), haloCol);
            }

            // Escolhe o medalhão esculpido conforme o papel do nó
            var medallionTex = node.Ring == 0 ? _medallionCenter!
                : node.IsRareAnomaly ? _medallionAnomaly!
                : node.ComboRole == ComboRole.Keystone || node.Rarity == SkillRarity.Mitica ? _medallionOctagon!
                : node.IsBridgeNode ? _medallionDiamond!
                : node.IsWorldGameplayNode ? _medallionWorld!
                : _medallionCircle!;

            var sz = (int)MathF.Round(radius * 2f);
            var medalRect = new Rectangle((int)MathF.Round(pos.X - radius), (int)MathF.Round(pos.Y - radius), sz, sz);
            sb.Draw(medallionTex, medalRect, frameTint);

            // Desenha o ícone temático real do OTSP centralizado dentro do medalhão!
            if (_nodeIconsAtlas is not null && sz >= 14)
            {
                var iconIdx = PickNodeIconIndex(node);
                var iconSrc = new Rectangle((iconIdx % 4) * 24, (iconIdx / 4) * 24, 24, 24);
                var iconSz = Math.Max(10, (int)MathF.Round(sz * (node.Ring == 0 ? 0.56f : 0.62f)));
                var iconRect = new Rectangle((int)MathF.Round(pos.X - iconSz * 0.5f), (int)MathF.Round(pos.Y - iconSz * 0.5f), iconSz, iconSz);
                sb.Draw(_nodeIconsAtlas, iconRect, iconSrc, iconTint);
            }

            // Anel animado elegante ao redor do nó selecionado ou sob o cursor
            if (isSelected || isHovered)
            {
                var ringR = radius + (isSelected ? 4.5f : 3f);
                DrawCircleOutline(sb, white, pos, ringR, isSelected ? Color.White : new Color(255, 226, 118, 220), segments: 24);
                if (isSelected)
                {
                    for (var k = 0; k < 4; k++)
                    {
                        var a = _animTime * 2.2f + k * (MathF.PI * 0.5f);
                        var sx = (int)(pos.X + MathF.Cos(a) * (ringR + 1.5f));
                        var sy = (int)(pos.Y + MathF.Sin(a) * (ringR + 1.5f));
                        sb.Draw(white, new Rectangle(sx - 1, sy - 1, 3, 3), new Color(255, 232, 128));
                    }
                }
            }
        }
    }

    private static int PickNodeIconIndex(SkillTreeNode node)
    {
        if (node.Ring == 0 || node.IsRareAnomaly) return 15;
        if (node.IsWorldGameplayNode) return 13;
        if (node.IsBridgeNode) return 12;
        if (node.ComboRole == ComboRole.Keystone || node.Rarity == SkillRarity.Mitica) return 14;

        var primaryOp = node.Skill.Effects.FirstOrDefault()?.Op ?? EffectOp.Damage;
        return primaryOp switch
        {
            EffectOp.Heal or EffectOp.RestoreMp or EffectOp.SoulLink or EffectOp.TimeRewind => 5,
            EffectOp.Shield or EffectOp.ReflectShield or EffectOp.CounterStance or EffectOp.AllyLinkBuff => 4,
            EffectOp.DomainExpand or EffectOp.Summon or EffectOp.SummonCaptured or EffectOp.DivineIntervention => 3,
            EffectOp.Execute or EffectOp.ArmorBreak or EffectOp.BloodPact or EffectOp.DomainBreak => 1,
            EffectOp.MultiHit or EffectOp.CloneStrike or EffectOp.ChainBounce or EffectOp.MarkTarget => 10,
            EffectOp.AtbShift or EffectOp.EchoLoop or EffectOp.DelayTrigger or EffectOp.DelayedJudgment or EffectOp.FateSwap => 9,
            EffectOp.StatMod or EffectOp.ClassModeShift or EffectOp.ResourceConvert or EffectOp.Overdrive => 11,
            EffectOp.PhenomenonSeed or EffectOp.InnatePulse => 7,
            _ => node.Skill.Element switch
            {
                ElementType.Fire => 6,
                ElementType.Ice or ElementType.Lightning => 7,
                ElementType.Shadow or ElementType.Poison => 8,
                ElementType.Arcane => 2,
                ElementType.Holy => 5,
                _ => 0
            }
        };
    }

    private void EnsureNodeTextures(GraphicsDevice device)
    {
        if (_medallionCircle is not null)
            return;

        _medallionCircle = BuildMedallionCircle(32).ToTexture2D(device);
        _medallionDiamond = BuildMedallionDiamond(32).ToTexture2D(device);
        _medallionOctagon = BuildMedallionOctagon(32).ToTexture2D(device);
        _medallionAnomaly = BuildMedallionStar(32).ToTexture2D(device);
        _medallionWorld = BuildMedallionShield(32).ToTexture2D(device);
        _medallionCenter = BuildMedallionCenter(48).ToTexture2D(device);
        _nodeIconsAtlas = BuildNodeIconsAtlas().ToTexture2D(device);
    }

    private static TibiaPixelCanvas BuildMedallionCircle(int sz)
    {
        var c = new TibiaPixelCanvas(sz, sz);
        var half = (sz - 1) * 0.5f;
        var rOut = half - 0.8f;
        var rRim = rOut - 3.0f;
        for (var y = 0; y < sz; y++)
        {
            for (var x = 0; x < sz; x++)
            {
                var dx = x - half;
                var dy = y - half;
                var d = MathF.Sqrt(dx * dx + dy * dy);
                if (d > rOut) continue;
                if (d > rOut - 1.1f)
                    c.SetPixel(x, y, new Color(28, 24, 34, 245));
                else if (d > rRim)
                {
                    var light = Math.Clamp(0.68f - (dx + dy) / (sz * 1.15f), 0.35f, 1f);
                    var v = (int)(light * 255);
                    c.SetPixel(x, y, new Color(v, v, v, 255));
                }
                else
                {
                    var inner = (int)(36 + (1f - d / rRim) * 28);
                    c.SetPixel(x, y, new Color(inner, inner + 4, inner + 12, 242));
                }
            }
        }
        return c;
    }

    private static TibiaPixelCanvas BuildMedallionDiamond(int sz)
    {
        var c = new TibiaPixelCanvas(sz, sz);
        var half = (sz - 1) * 0.5f;
        var rOut = half - 1.0f;
        var rRim = rOut - 3.2f;
        for (var y = 0; y < sz; y++)
        {
            for (var x = 0; x < sz; x++)
            {
                var d = MathF.Abs(x - half) + MathF.Abs(y - half);
                if (d > rOut) continue;
                if (d > rOut - 1.2f)
                    c.SetPixel(x, y, new Color(28, 22, 18, 250));
                else if (d > rRim)
                {
                    var light = Math.Clamp(0.74f - ((x - half) + (y - half)) / (sz * 1.1f), 0.42f, 1f);
                    var v = (int)(light * 255);
                    c.SetPixel(x, y, new Color(v, v, v, 255));
                }
                else
                {
                    c.SetPixel(x, y, new Color(34, 36, 48, 245));
                }
            }
        }
        return c;
    }

    private static TibiaPixelCanvas BuildMedallionOctagon(int sz)
    {
        var c = new TibiaPixelCanvas(sz, sz);
        var half = (sz - 1) * 0.5f;
        var rOut = half - 0.8f;
        var rRim = rOut - 3.6f;
        for (var y = 0; y < sz; y++)
        {
            for (var x = 0; x < sz; x++)
            {
                var ax = MathF.Abs(x - half);
                var ay = MathF.Abs(y - half);
                var d = MathF.Max(MathF.Max(ax, ay), (ax + ay) * 0.72f);
                if (d > rOut) continue;
                if (d > rOut - 1.2f)
                    c.SetPixel(x, y, new Color(24, 18, 26, 255));
                else if (d > rRim)
                {
                    var light = Math.Clamp(0.76f - ((x - half) + (y - half)) / (sz * 1.1f), 0.44f, 1f);
                    var v = (int)(light * 255);
                    c.SetPixel(x, y, new Color(v, v, v, 255));
                }
                else
                {
                    c.SetPixel(x, y, new Color(30, 32, 46, 248));
                }
            }
        }
        return c;
    }

    private static TibiaPixelCanvas BuildMedallionStar(int sz)
    {
        var c = new TibiaPixelCanvas(sz, sz);
        var half = (sz - 1) * 0.5f;
        for (var y = 0; y < sz; y++)
        {
            for (var x = 0; x < sz; x++)
            {
                var dx = x - half;
                var dy = y - half;
                var d = MathF.Sqrt(dx * dx + dy * dy);
                var ang = MathF.Atan2(dy, dx);
                var starR = (half - 2.5f) + MathF.Cos(ang * 8f) * 2.2f;
                if (d > starR) continue;
                if (d > starR - 1.2f)
                    c.SetPixel(x, y, new Color(26, 12, 24, 255));
                else if (d > starR - 4.0f)
                {
                    var v = (int)(Math.Clamp(0.82f - (dx + dy) / (sz * 1.2f), 0.45f, 1f) * 255);
                    c.SetPixel(x, y, new Color(v, v, v, 255));
                }
                else
                    c.SetPixel(x, y, new Color(36, 20, 42, 248));
            }
        }
        return c;
    }

    private static TibiaPixelCanvas BuildMedallionShield(int sz)
    {
        var c = new TibiaPixelCanvas(sz, sz);
        var half = (sz - 1) * 0.5f;
        for (var y = 2; y < sz - 2; y++)
        {
            var ny = (y - 2f) / (sz - 4f);
            var halfW = ny < 0.55f ? (half - 3f) : (half - 3f) * (1f - (ny - 0.55f) / 0.45f);
            for (var x = 2; x < sz - 2; x++)
            {
                var ax = MathF.Abs(x - half);
                if (ax > halfW) continue;
                var edge = halfW - ax;
                var topBot = MathF.Min(y - 2, (sz - 3) - y);
                var border = MathF.Min(edge, topBot);
                if (border < 1.2f)
                    c.SetPixel(x, y, new Color(16, 26, 36, 255));
                else if (border < 3.6f)
                    c.SetPixel(x, y, new Color(210, 245, 255, 255));
                else
                    c.SetPixel(x, y, new Color(22, 42, 56, 245));
            }
        }
        return c;
    }

    private static TibiaPixelCanvas BuildMedallionCenter(int sz)
    {
        var c = new TibiaPixelCanvas(sz, sz);
        var half = (sz - 1) * 0.5f;
        for (var y = 0; y < sz; y++)
        {
            for (var x = 0; x < sz; x++)
            {
                var dx = x - half;
                var dy = y - half;
                var d = MathF.Sqrt(dx * dx + dy * dy);
                var ang = MathF.Atan2(dy, dx);
                var sunR = (half - 2.8f) + MathF.Cos(ang * 12f) * 1.8f;
                if (d > sunR) continue;
                if (d > sunR - 1.4f)
                    c.SetPixel(x, y, new Color(34, 24, 14, 255));
                else if (d > sunR - 5.2f)
                {
                    var v = (int)(Math.Clamp(0.84f - (dx + dy) / (sz * 1.2f), 0.48f, 1f) * 255);
                    c.SetPixel(x, y, new Color(v, v, v, 255));
                }
                else if (d > sunR - 7.0f)
                    c.SetPixel(x, y, new Color(56, 44, 24, 250));
                else
                    c.SetPixel(x, y, new Color(30, 24, 46, 248));
            }
        }
        return c;
    }

    // 16 ícones temáticos no cliente Tibia completo (pixelart/ Tibia.dat)
    private static readonly int[] IconFullTibiaIds =
    [
        3271, // 0: Espada (Spike Sword)
        3266, // 1: Machado (Battle Axe)
        3341, // 2: Cajado (Arcane Staff)
        8072, // 3: Grimório (Spellbook of Enlightenment)
        3414, // 4: Escudo (Mastermind Shield)
        239,  // 5: Poção/Cura (Great Health Potion)
        3071, // 6: Chama (Wand of Inferno)
        942,  // 7: Cristal (Flawless Ice Crystal)
        9384, // 8: Foice (Scythe of the Reaper)
        3076, // 9: Relógio/Orbe (Crystal Ball)
        3350, // 10: Arco (Bow)
        3007, // 11: Anel (Crystal Ring)
        281,  // 12: Pérola/Diamante (Giant Shimmering Pearl)
        3079, // 13: Botas (Boots of Haste)
        3011, // 14: Coroa (Crown)
        3014  // 15: Estrela (Star Amulet)
    ];

    private static TibiaPixelCanvas BuildNodeIconsAtlas()
    {
        var atlas = new TibiaPixelCanvas(4 * 24, 4 * 24);
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return atlas;

        var ids = pack.IsFullTibiaClientPack ? IconFullTibiaIds : IconOtspIds;
        for (var i = 0; i < ids.Length; i++)
        {
            if (!pack.TryComposeItem(ids[i], out var w, out var h, out var rgba))
                continue;
            var cell = new TibiaPixelCanvas(24, 24);
            cell.BlitRgbaFitted(rgba, w, h, 2, 2, 20, 20, alignBottom: false, maxScale: 1.0f);
            atlas.BlitFrom(cell, (i % 4) * 24, (i / 4) * 24);
        }
        return atlas;
    }

    private Vector2 NodeToScreenPixel(SkillTreeNode node, int pw, int ph)
    {
        var center = new Vector2(pw * 0.5f, ph * 0.5f) + _pan;
        var maxRadius = MathF.Min(pw, ph) * 0.44f * _zoom;
        return new Vector2(center.X + (float)node.PosX * maxRadius, center.Y + (float)node.PosY * maxRadius);
    }

    private bool MatchesFilter(SkillTreeNode node)
    {
        var modeOk = _quickFilterMode switch
        {
            "rarity" => node.Rarity >= SkillRarity.Epica,
            "innate" => node.Skill.Tags.Any(t => t.Contains("individualidade", StringComparison.OrdinalIgnoreCase)) || node.Ring == 0,
            "bridges" => node.IsBridgeNode || node.IsAdaptiveApex,
            "world" => node.IsWorldGameplayNode,
            "setup" => node.ComboRole == ComboRole.Setup,
            "finisher" => node.ComboRole is ComboRole.Finisher or ComboRole.Keystone,
            _ => true
        };
        if (!modeOk) return false;
        if (string.IsNullOrWhiteSpace(_searchFilter)) return true;

        var q = _searchFilter.Trim();
        return node.Skill.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
               || SkillMechanicsDescriber.SanitizeLegacyEnglishTerms(node.Skill.Description).Contains(q, StringComparison.OrdinalIgnoreCase)
               || PtBrLabels.FormatSkillRarity(node.Rarity).Contains(q, StringComparison.OrdinalIgnoreCase)
               || node.BranchName.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private static Color GetRouteColor(int routeIdx) =>
        routeIdx >= 0 && routeIdx < RouteColors.Length ? RouteColors[routeIdx] : new Color(255, 224, 120);

    private static Color GetRarityColor(SkillRarity r) => r switch
    {
        SkillRarity.Comum => new(186, 194, 206),
        SkillRarity.Incomum => new(94, 226, 146),
        SkillRarity.Rara => new(88, 178, 255),
        SkillRarity.Epica => new(214, 114, 255),
        SkillRarity.Lendaria => new(252, 210, 74),
        SkillRarity.Mitica => new(255, 124, 58),
        SkillRarity.Anomalia => new(255, 68, 124),
        _ => Color.White
    };

    private static void DrawLine(SpriteBatch sb, Texture2D pixel, Vector2 a, Vector2 b, Color color, float thickness)
    {
        var diff = b - a;
        var len = diff.Length();
        if (len < 1f) return;
        var angle = MathF.Atan2(diff.Y, diff.X);
        sb.Draw(pixel, a, null, color, angle, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);
    }

    private static void DrawCircleOutline(SpriteBatch sb, Texture2D pixel, Vector2 center, float radius, Color color, int segments)
    {
        var prev = center + new Vector2(radius, 0f);
        for (var i = 1; i <= segments; i++)
        {
            var a = (float)(i * Math.PI * 2.0 / segments);
            var cur = center + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
            DrawLine(sb, pixel, prev, cur, color, 1.2f);
            prev = cur;
        }
    }
}
