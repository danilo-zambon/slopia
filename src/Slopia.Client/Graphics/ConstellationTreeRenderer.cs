using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.Graphics;

public sealed record PlannedConstellationPath(
    string TargetNodeId,
    List<string> PathNodeIds,
    int TotalPointCost,
    int MaxRequiredLevel,
    int CombosActivated);

/// <summary>
/// Renderizador GPU 60 FPS da Constelação Radial Unificada (~145 nós, 6 rotas + 12 pontes + Centro).
/// Suporta zoom/pan suaves, linhas brilhantes por rota/ponte, highlight de combos, planejador de caminho (clique direito)
/// e busca/filtros rápidos [F].
/// </summary>
public sealed class ConstellationTreeRenderer
{
    private readonly TibiaGraphicsEngine _gfx;
    private CharacterSheetMessage? _sheet;
    private string? _selectedNodeId;
    private string? _hoveredNodeId;
    private PlannedConstellationPath? _plannedPath;
    private string _searchFilter = string.Empty;
    private string _quickFilterMode = "all"; // all | rarity | innate | bridges | world | setup | finisher

    private float _zoom = 1.0f;
    private float _targetZoom = 1.0f;
    private Vector2 _pan = Vector2.Zero;
    private Vector2 _targetPan = Vector2.Zero;
    private float _animTime;
    private int _lastPixelWidth = 1;
    private int _lastPixelHeight = 1;

    private static readonly Color[] RouteColors =
    [
        new(78, 198, 255),   // Rota 0 (Nascença A) — Ciano Celeste
        new(255, 196, 78),   // Rota 1 (Nascença B) — Ouro Solar
        new(236, 98, 255),   // Rota 2 (Híbrida A) — Violeta Individualidade
        new(76, 232, 152),   // Rota 3 (Especializada A) — Esmeralda
        new(255, 114, 114),  // Rota 4 (Especializada B) — Carmesim
        new(150, 140, 255)   // Rota 5 (Híbrida B) — Índigo Estelar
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
        _targetZoom = Math.Clamp(_targetZoom + delta, 0.55f, 2.25f);

    public void PanByPixels(float dx, float dy) =>
        _targetPan += new Vector2(dx, dy);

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
        var hitRadius = Math.Clamp(14f * _zoom, 10f, 26f);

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

    /// <summary>
    /// Planejador de Rota (Clique Direito): calcula o caminho de menor custo (1/2 pts)
    /// a partir do conjunto já desbloqueado até qualquer nó distante da Constelação!
    /// </summary>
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

        // Constroi grafo reverso (filho -> pais) e executa Dijkstra do alvo até qualquer nó já desbloqueado
        var dist = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var nextStep = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pq = new PriorityQueue<string, int>();

        // Grafo direto (pai -> filhos) para busca a partir dos nós já desbloqueados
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
        _lastPixelWidth = Math.Max(1, pixelWidth);
        _lastPixelHeight = Math.Max(1, pixelHeight);

        var white = _gfx.Terrain.WhitePixelTexture;
        var halo = _gfx.Terrain.LightHaloTexture;

        // 1. Céu noturno profundo + anéis concêntricos guia (Anéis 1..6)
        sb.Draw(white, new Rectangle(0, 0, pixelWidth, pixelHeight), new Color(8, 11, 20));
        var center = new Vector2(pixelWidth * 0.5f, pixelHeight * 0.5f) + _pan;
        var maxRadius = MathF.Min(pixelWidth, pixelHeight) * 0.43f * _zoom;

        // Estrelas de fundo suaves
        for (var s = 0; s < 48; s++)
        {
            var sx = (int)((MathF.Sin(s * 71.3f) * 0.5f + 0.5f) * pixelWidth);
            var sy = (int)((MathF.Cos(s * 39.7f) * 0.5f + 0.5f) * pixelHeight);
            var tw = 65 + (int)(MathF.Sin(_animTime * 2f + s) * 45);
            sb.Draw(white, new Rectangle(sx, sy, 2, 2), new Color(180, 205, 255, tw));
        }

        // Anéis guia concêntricos (Anéis 1..6)
        for (var r = 1; r <= 6; r++)
        {
            var rad = maxRadius * (r / 6f);
            DrawCircleOutline(sb, white, center, rad, new Color(26, 36, 58, 130), segments: 48);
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

        // 2. Arestas brilhantes diferenciadas por rota, ponte, estado e caminho planejado!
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

                Color edgeCol;
                float thickness;
                if (onPlanned)
                {
                    edgeCol = new Color(255, 245, 150, 240);
                    thickness = 3.2f;
                }
                else if (nodeUnlocked && parentUnlocked)
                {
                    edgeCol = node.IsBridgeNode ? new Color(255, 210, 72) : GetRouteColor(node.RouteIndex);
                    thickness = 2.6f;
                }
                else if (parentUnlocked)
                {
                    var rc = node.IsBridgeNode ? new Color(255, 210, 72) : GetRouteColor(node.RouteIndex);
                    edgeCol = new Color(rc.R, rc.G, rc.B, (byte)165);
                    thickness = 1.8f;
                }
                else
                {
                    edgeCol = new Color(46, 56, 78, 120);
                    thickness = 1.2f;
                }

                DrawLine(sb, white, p1, p2, edgeCol, thickness);
            }
        }

        // 3. Arcos luminosos de Highlight de Combos ao passar o mouse / selecionar nó!
        if (!string.IsNullOrWhiteSpace(focusId) && byId.TryGetValue(focusId, out var fNode) && comboHighlights.Count > 0)
        {
            var fp = NodeToScreenPixel(fNode, pixelWidth, pixelHeight);
            var pulse = 0.65f + 0.35f * MathF.Sin(_animTime * 6f);
            var comboCol = new Color((byte)255, (byte)230, (byte)96, (byte)(210 * pulse));
            foreach (var cid in comboHighlights)
            {
                if (byId.TryGetValue(cid, out var cn))
                    DrawLine(sb, white, fp, NodeToScreenPixel(cn, pixelWidth, pixelHeight), comboCol, 2.8f);
            }
        }

        // 4. Estrelas / Nós da Constelação!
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

            var baseRadius = node.Ring == 0 ? 13f
                : node.IsRareAnomaly || node.Rarity == SkillRarity.Mitica ? 9.5f
                : node.ComboRole is ComboRole.Keystone or ComboRole.Bridge ? 8.5f
                : 6.5f;
            var radius = Math.Clamp(baseRadius * _zoom, 4f, 22f);

            var rarityCol = GetRarityColor(node.Rarity);
            if (!matchesFilter)
                rarityCol = new Color(rarityCol.R / 4, rarityCol.G / 4, rarityCol.B / 4, (byte)90);
            else if (!isUnlocked && !isPlanned && !isSelected && !isCombo)
                rarityCol = new Color((byte)(rarityCol.R * 0.55f), (byte)(rarityCol.G * 0.55f), (byte)(rarityCol.B * 0.55f), (byte)205);

            // Halo luminoso para Centro, Desbloqueados, Anomalias, Combos, Planejados ou Filtrados
            if (isUnlocked || isSelected || isCombo || isPlanned || node.IsRareAnomaly || (hasFilter && matchesFilter))
            {
                var pulse = node.IsRareAnomaly || isSelected || isCombo ? (0.85f + 0.25f * MathF.Sin(_animTime * 5f)) : 1f;
                var hr = (int)(radius * 2.4f * pulse);
                var haloCol = isCombo ? new Color(255, 228, 88, 175)
                    : isPlanned ? new Color(255, 255, 200, 165)
                    : isSelected ? new Color(255, 255, 255, 195)
                    : new Color(rarityCol.R, rarityCol.G, rarityCol.B, (byte)(isUnlocked ? 140 : 95));
                sb.Draw(halo, new Rectangle((int)(pos.X - hr), (int)(pos.Y - hr), hr * 2, hr * 2), haloCol);
            }

            // Corpo da estrela (quadrado rotacionado/diamante para Keystones/Pontes/Mundo; núcleo brilhante para normais)
            var sz = (int)(radius * 2f);
            var rect = new Rectangle((int)(pos.X - radius), (int)(pos.Y - radius), sz, sz);
            sb.Draw(white, rect, rarityCol);

            // Borda interna para distinguir Gameplay Overworld (ciano), Ponte (ouro) ou Selecionado (branco)
            if (isSelected || isHovered)
            {
                DrawRectBorder(sb, white, new Rectangle(rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4), Color.White, 2);
            }
            else if (node.IsWorldGameplayNode)
            {
                DrawRectBorder(sb, white, rect, new Color(80, 240, 255), 1);
            }
            else if (node.IsBridgeNode)
            {
                DrawRectBorder(sb, white, rect, new Color(255, 215, 64), 1);
            }
        }
    }

    private Vector2 NodeToScreenPixel(SkillTreeNode node, int pw, int ph)
    {
        var center = new Vector2(pw * 0.5f, ph * 0.5f) + _pan;
        var maxRadius = MathF.Min(pw, ph) * 0.43f * _zoom;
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
               || node.Skill.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
               || node.Rarity.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)
               || node.BranchName.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private static Color GetRouteColor(int routeIdx) =>
        routeIdx >= 0 && routeIdx < RouteColors.Length ? RouteColors[routeIdx] : new Color(255, 224, 120);

    private static Color GetRarityColor(SkillRarity r) => r switch
    {
        SkillRarity.Comum => new(190, 200, 212),
        SkillRarity.Incomum => new(88, 228, 152),
        SkillRarity.Rara => new(86, 178, 255),
        SkillRarity.Epica => new(216, 108, 255),
        SkillRarity.Lendaria => new(255, 212, 72),
        SkillRarity.Mitica => new(255, 118, 56),
        SkillRarity.Anomalia => new(255, 58, 116),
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
            DrawLine(sb, pixel, prev, cur, color, 1f);
            prev = cur;
        }
    }

    private static void DrawRectBorder(SpriteBatch sb, Texture2D pixel, Rectangle r, Color col, int t)
    {
        sb.Draw(pixel, new Rectangle(r.X, r.Y, r.Width, t), col);
        sb.Draw(pixel, new Rectangle(r.X, r.Bottom - t, r.Width, t), col);
        sb.Draw(pixel, new Rectangle(r.X, r.Y, t, r.Height), col);
        sb.Draw(pixel, new Rectangle(r.Right - t, r.Y, t, r.Height), col);
    }
}
