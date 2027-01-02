using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Client.UI;

public enum TibiaHudWindowKind : byte
{
    Equipment = 0,
    Attributes = 1,
    Inventory = 2,
    TenShadows = 3,
    CapturedSpirits = 4,
    Minimap = 5,
    CharacterStatus = 6,
    PoraoRelics = 7,
    CopiedSkills = 8
}

public sealed class TibiaHudWindowInstance
{
    public int WindowId { get; init; }
    public TibiaHudWindowKind Kind { get; init; }
    public bool IsDocked { get; set; } = true;
    public bool IsMinimized { get; set; }
    public bool IsLocked { get; set; }
    public int DockedHeight { get; set; } = 160;
    public Rectangle FloatingBounds { get; set; } = new(40, 80, 340, 220);
    public int ScrollOffset { get; set; }
    public Rectangle LastRenderedBounds { get; set; }
    public Rectangle TitleBarRect { get; set; }
    public Rectangle LockBtnRect { get; set; }
    public Rectangle MinimizeBtnRect { get; set; }
    public Rectangle CloseBtnRect { get; set; }
    public Rectangle ResizeBottomRect { get; set; }
    public Rectangle ResizeCornerRect { get; set; }
    public Rectangle ContentRect { get; set; }
}

public readonly record struct SidebarWindowActionResult(
    bool ConsumedPointer,
    IWirePacket? PacketToSend = null,
    int StartDragBackpackSlotIndex = -1,
    int RightClickBackpackSlotIndex = -1);

/// <summary>
/// Gerenciador modular de janelas estilo Tibia clássico (encaixáveis na barra lateral direita ou flutuantes no mapa):
/// suporta mover/reordenar arrastando a barra de título, redimensionar arrastando a borda inferior/canto,
/// minimizar, fechar e abrir múltiplas cópias repetidas de Equipamentos, Atributos (ao vivo com buffs/debuffs) e Inventário.
/// </summary>
public sealed class TibiaSidebarWindowManager
{
    private const int TitleBarHeight = 20;
    private const int ResizeGripHeight = 7;
    private const int WindowGap = 5;
    private const int BackpackCellSize = 34;
    private const int BackpackCellGap = 3;
    private const int BackpackSlotCount = EconomyPvpAndWorldRules.MaxBackpackSlots;

    private static readonly EquipmentSlotKind?[,] PaperdollGrid =
    {
        { EquipmentSlotKind.Amulet, EquipmentSlotKind.Helmet, EquipmentSlotKind.Ring1 },
        { EquipmentSlotKind.MainHand, EquipmentSlotKind.Armor, EquipmentSlotKind.OffHand },
        { EquipmentSlotKind.Ring2, EquipmentSlotKind.Pants, EquipmentSlotKind.Boots }
    };

    private static readonly string[,] PaperdollLabels =
    {
        { "AMU", "ELM", "AN1" },
        { "MAO", "ARM", "ESC" },
        { "AN2", "CAL", "BOT" }
    };

    private readonly List<TibiaHudWindowInstance> _windows = [];
    private int _nextWindowId = 1;
    private int _dockScrollPx;

    // Estado ativo de arrasto (mover ou redimensionar)
    private int _activeDragWindowId;
    private byte _activeDragMode; // 0 = none, 1 = move, 2 = resize bottom, 3 = resize corner (W+H)
    private Point _dragStartMouse;
    private Point _dragOffset;
    private Rectangle _dragStartBounds;
    private int _dragStartDockedHeight;

    // Menu de contexto (botão direito na área das abas) para abrir/criar novas janelas
    private bool _contextMenuOpen;
    private Rectangle _contextMenuBounds;
    private int _contextMenuHeaderHeight = 22;
    private readonly List<(TibiaHudWindowKind Kind, string Label)> _activeContextMenuOptions = [];
    private readonly List<Rectangle> _contextMenuOptionRects = [];
    private bool _hasTenShadowsSkill;
    private bool _hasGetoCaptureSkill;
    private bool _hasPoraoRelicsSkill;
    private bool _hasYutaCopySkill;
    private bool _autoOpenedTenShadows;
    private bool _autoOpenedCapturedSpirits;
    private bool _autoOpenedPoraoRelics;
    private bool _autoOpenedCopiedSkills;

    private static readonly (sbyte ShadowIndex, string Label, ushort OutfitId)[] TenShadowSelectorRows =
    [
        (-1, "Aleatorio (Todas as 10)", 0),
        (0,  "Caes Divinos (2x)",       9001),
        (1,  "Nue",                     9003),
        (2,  "Grande Serpente",         9004),
        (3,  "Sapo Gama (2x)",          9005),
        (4,  "Elefante Maximo",         9006),
        (5,  "Fuga dos Coelhos (5x)",   9007),
        (6,  "Cervo Redondo",           9008),
        (7,  "Touro Perfurante",        9009),
        (8,  "Tigre Funebre",           9010),
        (9,  "General Mahoraga",        9011)
    ];

    public IReadOnlyList<TibiaHudWindowInstance> Windows => _windows;
    public bool IsDraggingOrResizing => _activeDragWindowId != 0 && _activeDragMode != 0;
    public bool IsContextMenuOpen => _contextMenuOpen;
    public Rectangle ContextMenuBounds => _contextMenuBounds;
    public IReadOnlyList<(TibiaHudWindowKind Kind, string Label)> ActiveContextMenuOptions => _activeContextMenuOptions;

    public void CloseContextMenu() => _contextMenuOpen = false;

    /// <summary>
    /// Garante que abas especiais de skills (10 Sombras, Maldições, Relíquias do Porão e Skills Copiadas)
    /// existam SOMENTE enquanto a skill correspondente estiver desbloqueada.
    /// </summary>
    public void SyncSpecialKitTabs(
        bool hasTenShadowsSkill,
        bool hasGetoCaptureSkill,
        bool hasPoraoRelicsSkill = false,
        bool hasYutaCopySkill = false)
    {
        _hasTenShadowsSkill = hasTenShadowsSkill;
        _hasGetoCaptureSkill = hasGetoCaptureSkill;
        _hasPoraoRelicsSkill = hasPoraoRelicsSkill;
        _hasYutaCopySkill = hasYutaCopySkill;

        if (!hasTenShadowsSkill)
        {
            _windows.RemoveAll(w => w.Kind == TibiaHudWindowKind.TenShadows);
            _autoOpenedTenShadows = false;
        }
        else if (!_autoOpenedTenShadows)
        {
            if (!_windows.Any(w => w.Kind == TibiaHudWindowKind.TenShadows))
                SpawnWindow(TibiaHudWindowKind.TenShadows, docked: true);
            _autoOpenedTenShadows = true;
        }

        if (!hasGetoCaptureSkill)
        {
            _windows.RemoveAll(w => w.Kind == TibiaHudWindowKind.CapturedSpirits);
            _autoOpenedCapturedSpirits = false;
        }
        else if (!_autoOpenedCapturedSpirits)
        {
            if (!_windows.Any(w => w.Kind == TibiaHudWindowKind.CapturedSpirits))
                SpawnWindow(TibiaHudWindowKind.CapturedSpirits, docked: true);
            _autoOpenedCapturedSpirits = true;
        }

        if (!hasPoraoRelicsSkill)
        {
            _windows.RemoveAll(w => w.Kind == TibiaHudWindowKind.PoraoRelics);
            _autoOpenedPoraoRelics = false;
        }
        else if (!_autoOpenedPoraoRelics)
        {
            if (!_windows.Any(w => w.Kind == TibiaHudWindowKind.PoraoRelics))
                SpawnWindow(TibiaHudWindowKind.PoraoRelics, docked: true);
            _autoOpenedPoraoRelics = true;
        }

        if (!hasYutaCopySkill)
        {
            _windows.RemoveAll(w => w.Kind == TibiaHudWindowKind.CopiedSkills);
            _autoOpenedCopiedSkills = false;
        }
        else if (!_autoOpenedCopiedSkills)
        {
            if (!_windows.Any(w => w.Kind == TibiaHudWindowKind.CopiedSkills))
                SpawnWindow(TibiaHudWindowKind.CopiedSkills, docked: true);
            _autoOpenedCopiedSkills = true;
        }
    }

    public TibiaSidebarWindowManager()
    {
        ResetToDefaultLayout();
    }

    public void ResetToDefaultLayout()
    {
        _windows.Clear();
        _nextWindowId = 1;
        _dockScrollPx = 0;
        _activeDragWindowId = 0;
        _activeDragMode = 0;
        _hasTenShadowsSkill = false;
        _hasGetoCaptureSkill = false;
        _hasPoraoRelicsSkill = false;
        _hasYutaCopySkill = false;
        _autoOpenedTenShadows = false;
        _autoOpenedCapturedSpirits = false;
        _autoOpenedPoraoRelics = false;
        _autoOpenedCopiedSkills = false;
        _contextMenuOpen = false;

        // Ordem padrão: Mapa -> Status -> Equipamentos -> Atributos -> Inventário (Battle removida visualmente)
        SpawnWindow(TibiaHudWindowKind.Minimap, docked: true);
        SpawnWindow(TibiaHudWindowKind.CharacterStatus, docked: true);
        SpawnWindow(TibiaHudWindowKind.Equipment, docked: true);
        SpawnWindow(TibiaHudWindowKind.Attributes, docked: true);
        SpawnWindow(TibiaHudWindowKind.Inventory, docked: true);
    }

    public TibiaHudWindowInstance SpawnWindow(TibiaHudWindowKind kind, bool docked = true, Point? floatingPos = null)
    {
        var (defH, defW) = kind switch
        {
            TibiaHudWindowKind.Minimap => (248, 280),
            TibiaHudWindowKind.CharacterStatus => (176, 388),
            TibiaHudWindowKind.Equipment => (150, 388),
            TibiaHudWindowKind.Attributes => (162, 360),
            TibiaHudWindowKind.TenShadows => (196, 360),
            TibiaHudWindowKind.CapturedSpirits => (196, 360),
            TibiaHudWindowKind.PoraoRelics => (250, 388),
            TibiaHudWindowKind.CopiedSkills => (166, 220),
            _ => (220, 388)
        };
        var pos = floatingPos ?? new Point(60 + ((_windows.Count % 5) * 26), 80 + ((_windows.Count % 5) * 26));
        var win = new TibiaHudWindowInstance
        {
            WindowId = _nextWindowId++,
            Kind = kind,
            IsDocked = docked,
            DockedHeight = defH,
            FloatingBounds = new Rectangle(pos.X, pos.Y, defW, defH + 24)
        };
        _windows.Add(win);
        return win;
    }

    public bool CloseWindow(int windowId)
    {
        var idx = _windows.FindIndex(w => w.WindowId == windowId);
        if (idx < 0)
            return false;
        if (_windows[idx].IsLocked)
            return false;
        if (_activeDragWindowId == windowId)
        {
            _activeDragWindowId = 0;
            _activeDragMode = 0;
        }
        _windows.RemoveAt(idx);
        return true;
    }

    public bool ToggleLock(int windowId)
    {
        var win = _windows.FirstOrDefault(w => w.WindowId == windowId);
        if (win is null)
            return false;
        win.IsLocked = !win.IsLocked;
        if (win.IsLocked && _activeDragWindowId == windowId && _activeDragMode is 2 or 3)
        {
            _activeDragWindowId = 0;
            _activeDragMode = 0;
        }
        return win.IsLocked;
    }

    public bool ToggleMinimize(int windowId)
    {
        var win = _windows.FirstOrDefault(w => w.WindowId == windowId);
        if (win is null || win.IsLocked)
            return false;
        win.IsMinimized = !win.IsMinimized;
        return true;
    }

    public TibiaHudWindowInstance? DuplicateWindow(int windowId)
    {
        var src = _windows.FirstOrDefault(w => w.WindowId == windowId);
        if (src is null)
            return null;

        var copy = new TibiaHudWindowInstance
        {
            WindowId = _nextWindowId++,
            Kind = src.Kind,
            IsDocked = src.IsDocked,
            IsMinimized = false,
            DockedHeight = src.DockedHeight,
            FloatingBounds = new Rectangle(src.FloatingBounds.X + 24, src.FloatingBounds.Y + 24, src.FloatingBounds.Width, src.FloatingBounds.Height)
        };

        var idx = _windows.IndexOf(src);
        if (src.IsDocked && idx >= 0 && idx < _windows.Count)
            _windows.Insert(idx + 1, copy);
        else
            _windows.Add(copy);
        return copy;
    }

    private static (int MinH, int MaxH, int MinW) GetConstraints(TibiaHudWindowKind kind) => kind switch
    {
        TibiaHudWindowKind.Minimap => (150, 420, 180),
        TibiaHudWindowKind.CharacterStatus => (154, 220, 260),
        TibiaHudWindowKind.Equipment => (144, 240, 276),
        TibiaHudWindowKind.Attributes => (94, 520, 250),
        TibiaHudWindowKind.TenShadows => (110, 420, 240),
        TibiaHudWindowKind.CapturedSpirits => (110, 460, 240),
        TibiaHudWindowKind.PoraoRelics => (166, 400, 240),
        TibiaHudWindowKind.CopiedSkills => (112, 380, 180),
        _ => (116, 480, 210)
    };

    public void LayoutWindows(int sideX, int sidebarWidth, int dockTopY, int viewportW, int viewportH, int dockBottomY = 0)
    {
        var dockW = Math.Max(180, sidebarWidth - 16);
        var effectiveDockBottomY = dockBottomY > dockTopY ? Math.Min(viewportH, dockBottomY) : viewportH;
        var dockAreaH = Math.Max(60, effectiveDockBottomY - dockTopY - 6);

        var totalDockedH = 0;
        foreach (var w in _windows)
        {
            if (!w.IsDocked) continue;
            var h = w.IsMinimized ? TitleBarHeight + 4 : Math.Clamp(w.DockedHeight, GetConstraints(w.Kind).MinH, GetConstraints(w.Kind).MaxH);
            totalDockedH += h + WindowGap;
        }
        var maxDockScroll = Math.Max(0, totalDockedH - dockAreaH);
        _dockScrollPx = Math.Clamp(_dockScrollPx, 0, maxDockScroll);

        var cursorY = dockTopY - _dockScrollPx;
        foreach (var w in _windows)
        {
            var (minH, maxH, minW) = GetConstraints(w.Kind);
            Rectangle bounds;
            if (w.IsDocked)
            {
                var h = w.IsMinimized ? TitleBarHeight + 4 : Math.Clamp(w.DockedHeight, minH, maxH);
                w.DockedHeight = Math.Clamp(w.DockedHeight, minH, maxH);
                bounds = new Rectangle(sideX + 8, cursorY, dockW, h);
                cursorY += h + WindowGap;
            }
            else
            {
                var fw = Math.Clamp(w.FloatingBounds.Width, minW, Math.Max(minW, viewportW - 40));
                var fh = w.IsMinimized ? TitleBarHeight + 4 : Math.Clamp(w.FloatingBounds.Height, minH, Math.Max(minH, viewportH - 60));
                var fx = Math.Clamp(w.FloatingBounds.X, 4, Math.Max(4, viewportW - fw - 4));
                var fy = Math.Clamp(w.FloatingBounds.Y, 4, Math.Max(4, viewportH - fh - 4));
                if (!w.IsMinimized)
                    w.FloatingBounds = new Rectangle(fx, fy, fw, fh);
                else
                    w.FloatingBounds = new Rectangle(fx, fy, fw, w.FloatingBounds.Height);
                bounds = new Rectangle(fx, fy, fw, fh);
            }

            w.LastRenderedBounds = bounds;
            w.TitleBarRect = new Rectangle(bounds.X + 2, bounds.Y + 2, Math.Max(1, bounds.Width - 4), TitleBarHeight);
            // Ordem exata da esquerda para a direita: [Cadeado], [Maximizar/Minimizar (-/+)], [Fechar (X)]
            w.CloseBtnRect = new Rectangle(bounds.Right - 20, bounds.Y + 4, 16, 16);
            w.MinimizeBtnRect = new Rectangle(bounds.Right - 38, bounds.Y + 4, 16, 16);
            w.LockBtnRect = new Rectangle(bounds.Right - 56, bounds.Y + 4, 16, 16);
            w.ResizeBottomRect = (w.IsMinimized || w.IsLocked)
                ? Rectangle.Empty
                : new Rectangle(bounds.X + 4, bounds.Bottom - ResizeGripHeight, Math.Max(1, bounds.Width - 18), ResizeGripHeight);
            w.ResizeCornerRect = (w.IsMinimized || w.IsDocked || w.IsLocked)
                ? Rectangle.Empty
                : new Rectangle(bounds.Right - 14, bounds.Bottom - 14, 14, 14);
            w.ContentRect = w.IsMinimized
                ? Rectangle.Empty
                : new Rectangle(bounds.X + 5, bounds.Y + TitleBarHeight + 4, Math.Max(1, bounds.Width - 10), Math.Max(1, bounds.Height - TitleBarHeight - ResizeGripHeight - 6));
        }
    }

    public bool IsPointOverFloatingWindow(Point p)
    {
        for (var i = _windows.Count - 1; i >= 0; i--)
        {
            if (!_windows[i].IsDocked && _windows[i].LastRenderedBounds.Contains(p))
                return true;
        }
        return false;
    }

    public bool IsPointOverInventoryWindow(Point p)
    {
        for (var i = _windows.Count - 1; i >= 0; i--)
        {
            var w = _windows[i];
            if (w.Kind == TibiaHudWindowKind.Inventory && !w.IsMinimized && w.LastRenderedBounds.Contains(p))
                return true;
        }
        return false;
    }

    public HoveredItemTooltipTarget? GetHoveredItem(Point mousePos, TibiaClientHudState hud, int dockTopY, int dockBottomY = int.MaxValue)
    {
        // Percorre de frente para trás (flutuantes primeiro, depois encaixadas visíveis)
        foreach (var w in EnumerateHitTestOrder(dockTopY, dockBottomY))
        {
            if (w.IsDocked && (mousePos.Y < dockTopY || mousePos.Y >= dockBottomY))
                continue;
            if (w.IsMinimized || !w.ContentRect.Contains(mousePos))
                continue;

            if (w.Kind == TibiaHudWindowKind.Equipment)
            {
                if (TryGetPaperdollSlotAt(w, mousePos, out var slot) &&
                    hud.EquippedSlots.TryGetValue(slot, out var eq))
                {
                    return new HoveredItemTooltipTarget(eq.TemplateId, eq.RolledSkillIds, eq.Quantity, IsEquipped: true);
                }
            }
            else if (w.Kind == TibiaHudWindowKind.Inventory)
            {
                var hasLootBtn = hud.FindNearestLootableCorpse() is not null;
                if (TryGetInventorySlotAt(w, mousePos, hasLootBtn, out var idx) &&
                    idx >= 0 && idx < hud.BackpackItems.Count)
                {
                    var bp = hud.BackpackItems[idx];
                    return new HoveredItemTooltipTarget(bp.TemplateId, bp.RolledSkillIds, bp.Quantity, IsEquipped: false);
                }
            }
        }
        return null;
    }

    public SidebarWindowActionResult HandleInput(
        MouseState mouse,
        MouseState prevMouse,
        TibiaClientHudState hud,
        int sideX,
        int sidebarWidth,
        int dockTopY,
        int viewportW,
        int viewportH,
        int dockBottomY = 0)
    {
        var effectiveDockBottomY = dockBottomY > dockTopY ? Math.Min(viewportH, dockBottomY) : viewportH;
        SyncSpecialKitTabs(hud.HasTenShadowsSummonSkill, hud.HasGetoCaptureSkill, hud.HasPoraoRelicsSkill, hud.HasYutaCopySkill);
        LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH, effectiveDockBottomY);

        var leftPressed = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        var leftHeld = mouse.LeftButton == ButtonState.Pressed;
        var leftReleased = mouse.LeftButton == ButtonState.Released && prevMouse.LeftButton == ButtonState.Pressed;
        var rightPressed = mouse.RightButton == ButtonState.Pressed && prevMouse.RightButton == ButtonState.Released;
        var wheelDelta = mouse.ScrollWheelValue - prevMouse.ScrollWheelValue;
        var mp = mouse.Position;

        // 1. Scroll com a rodinha do mouse sobre janelas roláveis (Atributos / Inventário / 10 Sombras / Maldições / Copiadas) ou pilha da sidebar
        if (wheelDelta != 0)
        {
            var step = wheelDelta > 0 ? -1 : 1;
            var hitWin = FindTopWindowAt(mp, dockTopY, effectiveDockBottomY);
            if (hitWin is not null && !hitWin.IsMinimized &&
                hitWin.Kind is TibiaHudWindowKind.Attributes or TibiaHudWindowKind.Inventory or TibiaHudWindowKind.TenShadows or TibiaHudWindowKind.CapturedSpirits or TibiaHudWindowKind.CopiedSkills)
            {
                var maxScroll = ComputeMaxWindowScroll(hitWin, hud);
                if (maxScroll > 0)
                {
                    hitWin.ScrollOffset = Math.Clamp(hitWin.ScrollOffset + step, 0, maxScroll);
                    return new SidebarWindowActionResult(true);
                }
            }
            if (mp.X >= sideX && mp.Y >= dockTopY && mp.Y < effectiveDockBottomY)
            {
                _dockScrollPx = Math.Max(0, _dockScrollPx + (step * 34));
                LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH, effectiveDockBottomY);
                return new SidebarWindowActionResult(true);
            }
        }

        // 2. Arrasto / Redimensionamento ativo em andamento
        if (_activeDragWindowId != 0 && _activeDragMode != 0)
        {
            var win = _windows.FirstOrDefault(w => w.WindowId == _activeDragWindowId);
            if (win is null || leftReleased || !leftHeld)
            {
                if (win is not null && _activeDragMode == 1)
                {
                    // Se soltou dentro da barra lateral direita -> reencaixa na posição vertical exata!
                    if (mp.X >= sideX - 24 && mp.Y >= dockTopY - 24 && mp.Y < effectiveDockBottomY)
                    {
                        win.IsDocked = true;
                        ReorderDockedWindowByY(win, mp.Y);
                    }
                }
                _activeDragWindowId = 0;
                _activeDragMode = 0;
                LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH, effectiveDockBottomY);
                return new SidebarWindowActionResult(true);
            }

            var (minH, maxH, minW) = GetConstraints(win.Kind);
            if (_activeDragMode == 1)
            {
                // Mover: se arrastar para fora da barra lateral -> desencaixa como janela flutuante!
                if (win.IsDocked && mp.X < sideX - 20)
                {
                    win.IsDocked = false;
                    var fw = Math.Max(minW, Math.Min(360, sidebarWidth - 16));
                    var fh = Math.Clamp(win.DockedHeight, minH, maxH);
                    win.FloatingBounds = new Rectangle(mp.X - (fw / 2), mp.Y - 10, fw, fh);
                    _dragOffset = new Point(fw / 2, 10);
                    BringToFront(win);
                }
                else if (win.IsDocked)
                {
                    ReorderDockedWindowByY(win, mp.Y);
                }
                else
                {
                    var nx = Math.Clamp(mp.X - _dragOffset.X, 4, Math.Max(4, viewportW - win.FloatingBounds.Width - 4));
                    var ny = Math.Clamp(mp.Y - _dragOffset.Y, 4, Math.Max(4, viewportH - win.FloatingBounds.Height - 4));
                    win.FloatingBounds = new Rectangle(nx, ny, win.FloatingBounds.Width, win.FloatingBounds.Height);
                }
            }
            else if (_activeDragMode == 2)
            {
                // Redimensionar altura pela borda inferior
                var dy = mp.Y - _dragStartMouse.Y;
                if (win.IsDocked)
                {
                    win.DockedHeight = Math.Clamp(_dragStartDockedHeight + dy, minH, maxH);
                }
                else
                {
                    var nh = Math.Clamp(_dragStartBounds.Height + dy, minH, Math.Max(minH, viewportH - _dragStartBounds.Y - 8));
                    win.FloatingBounds = new Rectangle(_dragStartBounds.X, _dragStartBounds.Y, _dragStartBounds.Width, nh);
                }
            }
            else if (_activeDragMode == 3)
            {
                // Redimensionar largura e altura pelo canto inferior direito (janela flutuante)
                var dx = mp.X - _dragStartMouse.X;
                var dy = mp.Y - _dragStartMouse.Y;
                var nw = Math.Clamp(_dragStartBounds.Width + dx, minW, Math.Max(minW, viewportW - _dragStartBounds.X - 8));
                var nh = Math.Clamp(_dragStartBounds.Height + dy, minH, Math.Max(minH, viewportH - _dragStartBounds.Y - 8));
                win.FloatingBounds = new Rectangle(_dragStartBounds.X, _dragStartBounds.Y, nw, nh);
            }

            LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH, effectiveDockBottomY);
            return new SidebarWindowActionResult(true);
        }

        if (!leftPressed && !rightPressed)
            return new SidebarWindowActionResult(false);

        // 2B. Se o menu de contexto (botão direito na área das abas) estiver aberto, processa clique nele ou fecha!
        if (_contextMenuOpen)
        {
            if (leftPressed && _contextMenuBounds.Contains(mp))
            {
                for (var i = 0; i < _activeContextMenuOptions.Count && i < _contextMenuOptionRects.Count; i++)
                {
                    if (_contextMenuOptionRects[i].Contains(mp))
                    {
                        SpawnWindow(_activeContextMenuOptions[i].Kind, docked: true);
                        _contextMenuOpen = false;
                        LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH, effectiveDockBottomY);
                        return new SidebarWindowActionResult(true);
                    }
                }
            }
            if (rightPressed && mp.X >= sideX && mp.Y >= dockTopY && mp.Y < effectiveDockBottomY)
            {
                OpenContextMenuAt(mp, viewportW, viewportH);
                return new SidebarWindowActionResult(true);
            }
            _contextMenuOpen = false;
            if (_contextMenuBounds.Contains(mp))
                return new SidebarWindowActionResult(true);
        }

        var target = FindTopWindowAt(mp, dockTopY, effectiveDockBottomY);
        if (target is null)
        {
            // Botão direito em espaço vazio na área das abas -> abre menu de criar janelas!
            if (rightPressed && mp.X >= sideX && mp.Y >= dockTopY && mp.Y < effectiveDockBottomY)
            {
                OpenContextMenuAt(mp, viewportW, viewportH);
                return new SidebarWindowActionResult(true);
            }
            return new SidebarWindowActionResult(false);
        }

        if (!target.IsDocked)
            BringToFront(target);

        // 3. Botões da barra de título ([Cadeado], [-/+] minimizar/maximizar, [X] fechar) e início de arrasto/redimensionamento
        if (leftPressed)
        {
            if (target.LockBtnRect.Contains(mp))
            {
                ToggleLock(target.WindowId);
                LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH);
                return new SidebarWindowActionResult(true);
            }
            if (target.CloseBtnRect.Contains(mp))
            {
                if (!target.IsLocked)
                    CloseWindow(target.WindowId);
                return new SidebarWindowActionResult(true);
            }
            if (target.MinimizeBtnRect.Contains(mp))
            {
                if (!target.IsLocked)
                {
                    ToggleMinimize(target.WindowId);
                    LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH);
                }
                return new SidebarWindowActionResult(true);
            }
            if (!target.IsMinimized && !target.IsLocked && target.ResizeCornerRect.Contains(mp))
            {
                _activeDragWindowId = target.WindowId;
                _activeDragMode = 3;
                _dragStartMouse = mp;
                _dragStartBounds = target.FloatingBounds;
                return new SidebarWindowActionResult(true);
            }
            if (!target.IsMinimized && !target.IsLocked && target.ResizeBottomRect.Contains(mp))
            {
                _activeDragWindowId = target.WindowId;
                _activeDragMode = 2;
                _dragStartMouse = mp;
                _dragStartBounds = target.FloatingBounds;
                _dragStartDockedHeight = target.DockedHeight;
                return new SidebarWindowActionResult(true);
            }
            if (target.TitleBarRect.Contains(mp))
            {
                _activeDragWindowId = target.WindowId;
                _activeDragMode = 1;
                _dragStartMouse = mp;
                _dragOffset = new Point(mp.X - target.LastRenderedBounds.X, mp.Y - target.LastRenderedBounds.Y);
                return new SidebarWindowActionResult(true);
            }
        }

        // Botão direito na barra de título (ou em área das abas fora de slots de item) abre o menu de criar novas janelas!
        if (rightPressed && mp.X >= sideX && mp.Y >= dockTopY && mp.Y < effectiveDockBottomY)
        {
            var clickedItemSlot = !target.IsMinimized && target.ContentRect.Contains(mp) && (
                (target.Kind == TibiaHudWindowKind.Equipment && TryGetPaperdollSlotAt(target, mp, out var eqSl) && hud.EquippedSlots.ContainsKey(eqSl)) ||
                (target.Kind == TibiaHudWindowKind.Inventory && TryGetInventorySlotAt(target, mp, hud.FindNearestLootableCorpse() is not null, out var bpIdx) && bpIdx >= 0 && bpIdx < hud.BackpackItems.Count));
            if (!clickedItemSlot)
            {
                OpenContextMenuAt(mp, viewportW, viewportH);
                return new SidebarWindowActionResult(true);
            }
        }

        if (target.IsMinimized || !target.ContentRect.Contains(mp))
            return new SidebarWindowActionResult(true);

        // 4. Interações internas de cada tipo de janela
        if (target.Kind == TibiaHudWindowKind.Equipment)
        {
            // Clique no Paperdoll 3x3 -> desequipar
            if (TryGetPaperdollSlotAt(target, mp, out var eqSlot) &&
                hud.EquippedSlots.TryGetValue(eqSlot, out var eqItem))
            {
                return new SidebarWindowActionResult(true, new EquipItemIntentPacket(eqItem.InstanceId, Equip: false));
            }

            if (leftPressed)
            {
                // Botões de Postura e Perseguição
                FightStance[] stances = [FightStance.Offensive, FightStance.Balanced, FightStance.Defensive];
                for (var i = 0; i < 3; i++)
                {
                    if (GetEquipmentStanceRect(target, i).Contains(mp))
                        return new SidebarWindowActionResult(true, new SetCombatModesIntentPacket(stances[i], hud.Chase));
                }
                ChaseMode[] chases = [ChaseMode.Stand, ChaseMode.Chase];
                for (var i = 0; i < 2; i++)
                {
                    if (GetEquipmentChaseRect(target, i).Contains(mp))
                        return new SidebarWindowActionResult(true, new SetCombatModesIntentPacket(hud.Stance, chases[i]));
                }
            }
            return new SidebarWindowActionResult(true);
        }

        if (target.Kind == TibiaHudWindowKind.Inventory)
        {
            var corpse = hud.FindNearestLootableCorpse();
            if (leftPressed)
            {
                if (corpse is not null && GetInventoryLootButtonRect(target).Contains(mp))
                    return new SidebarWindowActionResult(true, new LootCorpseIntentPacket(corpse.CorpseId));
            }

            if (TryGetInventorySlotAt(target, mp, corpse is not null, out var slotIdx) &&
                slotIdx >= 0 && slotIdx < hud.BackpackItems.Count)
            {
                return leftPressed
                    ? new SidebarWindowActionResult(true, StartDragBackpackSlotIndex: slotIdx)
                    : new SidebarWindowActionResult(true, RightClickBackpackSlotIndex: slotIdx);
            }
            return new SidebarWindowActionResult(true);
        }

        if (target.Kind == TibiaHudWindowKind.TenShadows && leftPressed)
        {
            if (TryGetTenShadowRowAt(target, mp, out var selectedShadowIdx))
            {
                hud.SelectedTenShadowIndex = selectedShadowIdx;
                return new SidebarWindowActionResult(true, new SelectTenShadowIntentPacket(selectedShadowIdx));
            }
            return new SidebarWindowActionResult(true);
        }

        if (target.Kind == TibiaHudWindowKind.PoraoRelics && leftPressed)
        {
            if (TryGetPoraoRelicSlotAt(target, mp, out var relicSlotIdx) && relicSlotIdx < hud.PoraoRelics.Count)
            {
                hud.SelectedPoraoSlotIndex = (sbyte)relicSlotIdx;
                return new SidebarWindowActionResult(true, new SelectPoraoRelicSlotIntentPacket((sbyte)relicSlotIdx));
            }
            return new SidebarWindowActionResult(true);
        }

        if (target.Kind == TibiaHudWindowKind.CopiedSkills && leftPressed)
        {
            if (TryGetCopiedSkillIndexAt(target, mp, hud.CopiedSkillIds.Count, out var copiedIdx) &&
                copiedIdx >= 0 && copiedIdx < hud.CopiedSkillIds.Count)
            {
                var pkt = hud.TriggerSkillById(hud.CopiedSkillIds[copiedIdx], preferCrosshairOnTileItems: true);
                return new SidebarWindowActionResult(true, pkt);
            }
            return new SidebarWindowActionResult(true);
        }

        return new SidebarWindowActionResult(true);
    }

    public void DrawDockedWindows(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        MouseState mouse,
        int sideX,
        int sidebarWidth,
        int dockTopY,
        int viewportW,
        int viewportH,
        bool highlightInventoryDropTarget,
        int draggedBackpackSlotIndex,
        int dockBottomY = 0,
        double nowSec = 0)
    {
        var effectiveDockBottomY = dockBottomY > dockTopY ? Math.Min(viewportH, dockBottomY) : viewportH;
        SyncSpecialKitTabs(hud.HasTenShadowsSummonSkill, hud.HasGetoCaptureSkill, hud.HasPoraoRelicsSkill, hud.HasYutaCopySkill);
        LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH, effectiveDockBottomY);
        var dockClip = new Rectangle(sideX, dockTopY, sidebarWidth, Math.Max(1, effectiveDockBottomY - dockTopY));

        foreach (var win in _windows)
        {
            if (!win.IsDocked) continue;
            if (win.LastRenderedBounds.Bottom < dockTopY || win.LastRenderedBounds.Y >= effectiveDockBottomY)
                continue;
            DrawSingleWindow(sb, font, sprites, hud, mouse, win, dockClip, highlightInventoryDropTarget, draggedBackpackSlotIndex, nowSec);
        }
    }

    public void DrawFloatingWindows(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        MouseState mouse,
        int viewportW,
        int viewportH,
        bool highlightInventoryDropTarget,
        int draggedBackpackSlotIndex,
        double nowSec = 0)
    {
        var screenClip = new Rectangle(0, 0, viewportW, viewportH);
        foreach (var win in _windows)
        {
            if (win.IsDocked) continue;
            DrawSingleWindow(sb, font, sprites, hud, mouse, win, screenClip, highlightInventoryDropTarget, draggedBackpackSlotIndex, nowSec);
        }

        if (_contextMenuOpen)
            DrawContextMenu(sb, font, sprites, mouse);
    }

    public void OpenContextMenuAt(Point mp, int viewportW, int viewportH)
    {
        const string headerTitle = "Criar Nova Aba";
        _activeContextMenuOptions.Clear();
        _activeContextMenuOptions.Add((TibiaHudWindowKind.Minimap, "Nova aba: Mapa"));
        _activeContextMenuOptions.Add((TibiaHudWindowKind.CharacterStatus, "Nova aba: Status"));
        _activeContextMenuOptions.Add((TibiaHudWindowKind.Equipment, "Nova aba: Equipamentos"));
        _activeContextMenuOptions.Add((TibiaHudWindowKind.Attributes, "Nova aba: Atributos"));
        _activeContextMenuOptions.Add((TibiaHudWindowKind.Inventory, "Nova aba: Inventario"));
        if (_hasTenShadowsSkill)
            _activeContextMenuOptions.Add((TibiaHudWindowKind.TenShadows, "Nova aba: 10 Sombras"));
        if (_hasGetoCaptureSkill)
            _activeContextMenuOptions.Add((TibiaHudWindowKind.CapturedSpirits, "Nova aba: Maldicoes Capturadas"));
        if (_hasPoraoRelicsSkill)
            _activeContextMenuOptions.Add((TibiaHudWindowKind.PoraoRelics, "Nova aba: Porao (Reliquias)"));
        if (_hasYutaCopySkill)
            _activeContextMenuOptions.Add((TibiaHudWindowKind.CopiedSkills, "Nova aba: Skills Copiadas"));

        var (_, drawH, stepX, _, _) = TibiaMiniFont.GetEffectiveMetrics(scale: 1);
        var maxChars = headerTitle.Length;
        for (var i = 0; i < _activeContextMenuOptions.Count; i++)
            maxChars = Math.Max(maxChars, _activeContextMenuOptions[i].Label.Length);

        var menuW = Math.Max(220, (maxChars * stepX) + 32);
        var headerH = Math.Max(22, drawH + 10);
        var optH = Math.Max(24, drawH + 12);
        var menuH = headerH + (_activeContextMenuOptions.Count * optH) + 8;
        var mx = Math.Clamp(mp.X, 6, Math.Max(6, viewportW - menuW - 6));
        var my = Math.Clamp(mp.Y, 6, Math.Max(6, viewportH - menuH - 6));
        _contextMenuHeaderHeight = headerH;
        _contextMenuBounds = new Rectangle(mx, my, menuW, menuH);
        _contextMenuOptionRects.Clear();
        for (var i = 0; i < _activeContextMenuOptions.Count; i++)
            _contextMenuOptionRects.Add(new Rectangle(mx + 4, my + headerH + 3 + (i * optH), menuW - 8, optH - 2));
        _contextMenuOpen = true;
    }

    private void DrawContextMenu(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, MouseState mouse)
    {
        var (_, drawH, _, _, _) = TibiaMiniFont.GetEffectiveMetrics(scale: 1);
        TibiaUiTheme.DrawRaisedPanel(sb, sprites, _contextMenuBounds, new Color(48, 50, 56));
        var headerBar = new Rectangle(_contextMenuBounds.X + 2, _contextMenuBounds.Y + 2, _contextMenuBounds.Width - 4, _contextMenuHeaderHeight - 2);
        sb.Draw(sprites.WhitePixel, headerBar, TibiaUiTheme.TitleBarBg);
        font.DrawOutlined(sb, "Criar Nova Aba", headerBar.X + 8, headerBar.Y + Math.Max(2, (headerBar.Height - drawH) / 2), TibiaUiTheme.TextGold, scale: 1);

        for (var i = 0; i < _activeContextMenuOptions.Count && i < _contextMenuOptionRects.Count; i++)
        {
            var r = _contextMenuOptionRects[i];
            var hover = r.Contains(mouse.Position);
            sb.Draw(sprites.WhitePixel, r, hover ? new Color(76, 92, 118) : new Color(36, 38, 44));
            if (hover)
                TibiaUiTheme.DrawInnerOutline(sb, sprites, r, TibiaUiTheme.TextGold);
            font.DrawOutlined(sb, _activeContextMenuOptions[i].Label, r.X + 8, r.Y + Math.Max(2, (r.Height - drawH) / 2), hover ? Color.White : TibiaUiTheme.TextPrimary, scale: 1);
        }
    }

    private void DrawSingleWindow(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        MouseState mouse,
        TibiaHudWindowInstance win,
        Rectangle visibleClip,
        bool highlightInventoryDropTarget,
        int draggedBackpackSlotIndex,
        double nowSec)
    {
        var b = win.LastRenderedBounds;
        if (b.Y < visibleClip.Y && win.IsDocked)
        {
            // Se rolando na barra lateral, só desenha quando a barra de título estiver visível abaixo do cabeçalho fixo
            if (b.Bottom <= visibleClip.Y + 4) return;
        }

        TibiaUiTheme.DrawRaisedPanel(sb, sprites, b, TibiaUiTheme.PanelBg);

        // Barra de título estilo Tibia clássico (arrastável)
        var isDragged = _activeDragWindowId == win.WindowId && _activeDragMode == 1;
        sb.Draw(sprites.WhitePixel, win.TitleBarRect, isDragged ? new Color(68, 80, 102) : TibiaUiTheme.TitleBarBg);
        sb.Draw(sprites.WhitePixel, new Rectangle(win.TitleBarRect.X, win.TitleBarRect.Bottom - 1, win.TitleBarRect.Width, 1), TibiaUiTheme.BevelShadow);

        var copyNum = CountPrecedingSameKind(win);
        var suffix = copyNum > 1 ? $" #{copyNum}" : string.Empty;
        var title = win.Kind switch
        {
            TibiaHudWindowKind.Minimap => $"Mapa - {hud.ActiveRegionName} (Z:{hud.Entities.GetValueOrDefault(hud.SelfEntityId)?.LogicalPos.Z ?? 0}){suffix}",
            TibiaHudWindowKind.CharacterStatus => $"Status{suffix}",
            TibiaHudWindowKind.Equipment => $"Equipamentos{suffix}",
            TibiaHudWindowKind.Attributes => $"Atributos{suffix}",
            TibiaHudWindowKind.TenShadows => $"10 Sombras{suffix}",
            TibiaHudWindowKind.CapturedSpirits => $"Maldicoes ({hud.CapturedSpirits.Count}){suffix}",
            TibiaHudWindowKind.PoraoRelics => $"Porao ({hud.PoraoRelics.Count}/20){suffix}",
            TibiaHudWindowKind.CopiedSkills => $"Skills Copiadas ({hud.CopiedSkillIds.Count}){suffix}",
            _ => $"Inventario ({hud.BackpackItems.Count}/{BackpackSlotCount}){suffix}"
        };
        var maxTitleW = Math.Max(40, win.LockBtnRect.X - (win.TitleBarRect.X + 8));
        var displayTitle = title;
        while (displayTitle.Length > 3 && font.MeasureWidth(displayTitle, 1) > maxTitleW)
            displayTitle = displayTitle[..^1];
        if (displayTitle.Length < title.Length && displayTitle.Length > 2)
            displayTitle = displayTitle[..^2] + "..";
        font.DrawOutlined(sb, displayTitle, win.TitleBarRect.X + 5, win.TitleBarRect.Y + 4, TibiaUiTheme.TextTitle, scale: 1);

        // Ordem: [Cadeado (fechado/aberto)], [Maximizar/Minimizar (+ quando minimizada, - quando maximizada)], [Fechar (X)] — todos ícones brancos
        DrawTitleBitmapIconButton(
            sb,
            sprites,
            win.LockBtnRect,
            win.IsLocked ? IconLockClosed : IconLockOpen,
            mouse,
            Color.White,
            disabled: false,
            activeFill: win.IsLocked ? new Color(62, 82, 108) : null);

        var lockedControlIconColor = win.IsLocked ? new Color(255, 255, 255, 115) : Color.White;
        DrawTitleBitmapIconButton(
            sb,
            sprites,
            win.MinimizeBtnRect,
            win.IsMinimized ? IconPlus : IconMinus,
            mouse,
            lockedControlIconColor,
            disabled: win.IsLocked);
        DrawTitleBitmapIconButton(
            sb,
            sprites,
            win.CloseBtnRect,
            IconClose,
            mouse,
            lockedControlIconColor,
            disabled: win.IsLocked);

        if (win.IsMinimized || win.ContentRect.Height < 12)
            return;

        switch (win.Kind)
        {
            case TibiaHudWindowKind.Minimap:
                DrawMinimapContent(sb, sprites, hud, win);
                break;
            case TibiaHudWindowKind.CharacterStatus:
                DrawCharacterStatusContent(sb, font, sprites, hud, win);
                break;
            case TibiaHudWindowKind.Equipment:
                DrawEquipmentContent(sb, font, sprites, hud, mouse, win);
                break;
            case TibiaHudWindowKind.Attributes:
                DrawLiveAttributesContent(sb, font, sprites, hud, win);
                break;
            case TibiaHudWindowKind.TenShadows:
                DrawTenShadowsContent(sb, font, sprites, hud, mouse, win);
                break;
            case TibiaHudWindowKind.CapturedSpirits:
                DrawCapturedSpiritsContent(sb, font, sprites, hud, win);
                break;
            case TibiaHudWindowKind.PoraoRelics:
                DrawPoraoRelicsContent(sb, font, sprites, hud, mouse, win, nowSec);
                break;
            case TibiaHudWindowKind.CopiedSkills:
                DrawCopiedSkillsContent(sb, font, sprites, hud, mouse, win);
                break;
            case TibiaHudWindowKind.Inventory:
                DrawInventoryContent(sb, font, sprites, hud, mouse, win, highlightInventoryDropTarget, draggedBackpackSlotIndex);
                break;
        }

        // Alça inferior de redimensionamento (desabilitada/travada quando o cadeado está fechado)
        if (!win.IsLocked && !win.ResizeBottomRect.IsEmpty)
        {
            var gripHover = win.ResizeBottomRect.Contains(mouse.Position) || (_activeDragWindowId == win.WindowId && _activeDragMode == 2);
            sb.Draw(sprites.WhitePixel, win.ResizeBottomRect, gripHover ? new Color(92, 108, 132) : new Color(56, 56, 56));
            var gx = win.ResizeBottomRect.X + (win.ResizeBottomRect.Width / 2) - 14;
            var gy = win.ResizeBottomRect.Y + 2;
            sb.Draw(sprites.WhitePixel, new Rectangle(gx, gy, 28, 1), gripHover ? TibiaUiTheme.TextGold : TibiaUiTheme.BevelLight);
            sb.Draw(sprites.WhitePixel, new Rectangle(gx, gy + 2, 28, 1), gripHover ? TibiaUiTheme.TextGold : TibiaUiTheme.BevelLight);
        }
        else
        {
            var lockedFooter = new Rectangle(b.X + 4, b.Bottom - ResizeGripHeight, Math.Max(1, b.Width - 8), ResizeGripHeight);
            sb.Draw(sprites.WhitePixel, lockedFooter, new Color(46, 46, 50));
        }

        // Canto de redimensionamento (W+H) quando flutuante e destrancada
        if (!win.IsLocked && !win.IsDocked && !win.ResizeCornerRect.IsEmpty)
        {
            var cHover = win.ResizeCornerRect.Contains(mouse.Position) || (_activeDragWindowId == win.WindowId && _activeDragMode == 3);
            var col = cHover ? TibiaUiTheme.TextGold : TibiaUiTheme.BevelLight;
            sb.Draw(sprites.WhitePixel, new Rectangle(win.ResizeCornerRect.Right - 4, win.ResizeCornerRect.Bottom - 4, 3, 3), col);
            sb.Draw(sprites.WhitePixel, new Rectangle(win.ResizeCornerRect.Right - 8, win.ResizeCornerRect.Bottom - 4, 3, 3), col);
            sb.Draw(sprites.WhitePixel, new Rectangle(win.ResizeCornerRect.Right - 4, win.ResizeCornerRect.Bottom - 8, 3, 3), col);
        }
    }

    private static void DrawMinimapContent(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        TibiaHudWindowInstance win)
    {
        var c = win.ContentRect;
        var sq = Math.Max(40, Math.Min(c.Width, c.Height));
        var mx = c.X + ((c.Width - sq) / 2);
        var my = c.Y + ((c.Height - sq) / 2);
        var mapRect = new Rectangle(mx, my, sq, sq);
        TibiaUiTheme.DrawSunkenBox(sb, sprites, mapRect, new Color(14, 14, 14));

        var self = hud.Entities.GetValueOrDefault(hud.SelfEntityId);
        if (self is null)
            return;

        const int cellPx = 4;
        var halfCols = (sq - 8) / (cellPx * 2);
        var halfRows = (sq - 8) / (cellPx * 2);
        var center = self.LogicalPos;

        for (var dy = -halfRows; dy <= halfRows; dy++)
        {
            for (var dx = -halfCols; dx <= halfCols; dx++)
            {
                var coord = new TileCoord(center.X + dx, center.Y + dy, center.Z);
                if (!hud.ExploredMinimap.TryGetValue(coord, out var t))
                    continue;

                var col = t switch
                {
                    TerrainTileKind.Grass => new Color(46, 125, 50),
                    TerrainTileKind.TownStone or TerrainTileKind.Road => new Color(158, 158, 158),
                    TerrainTileKind.Sand => new Color(212, 184, 106),
                    TerrainTileKind.Water => new Color(30, 100, 200),
                    TerrainTileKind.StoneWall => new Color(55, 45, 45),
                    TerrainTileKind.WoodFloor => new Color(141, 110, 75),
                    TerrainTileKind.DungeonFloor => new Color(95, 88, 82),
                    TerrainTileKind.StairsDown or TerrainTileKind.StairsUp => new Color(255, 235, 59),
                    TerrainTileKind.TeleportPortal => new Color(64, 228, 255),
                    TerrainTileKind.MagicWall => new Color(80, 210, 255),
                    TerrainTileKind.ShopCounter => new Color(192, 138, 76),
                    TerrainTileKind.Lava => new Color(230, 81, 0),
                    TerrainTileKind.TreeBlocked => new Color(27, 77, 32),
                    _ => new Color(60, 60, 60)
                };

                var px = mx + (sq / 2) + (dx * cellPx);
                var py = my + (sq / 2) + (dy * cellPx);
                sb.Draw(sprites.WhitePixel, new Rectangle(px, py, cellPx, cellPx), col);
            }
        }

        // Cruz branca central indicando a posição do jogador
        sb.Draw(sprites.WhitePixel, new Rectangle(mx + (sq / 2) - 2, my + (sq / 2), 5, 2), Color.White);
        sb.Draw(sprites.WhitePixel, new Rectangle(mx + (sq / 2), my + (sq / 2) - 2, 2, 5), Color.White);
    }

    private static void DrawCharacterStatusContent(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        TibiaHudWindowInstance win)
    {
        var c = win.ContentRect;
        TibiaUiTheme.DrawSunkenBox(sb, sprites, c, new Color(30, 32, 38));

        var self = hud.Entities.GetValueOrDefault(hud.SelfEntityId);
        var heroName = self?.RawNameOrKey ?? "Heroi";
        var lvlTxt = $"Lv.{hud.SelfLevel}";
        var lvlW = font.MeasureWidth(lvlTxt, 2);
        var maxNameW = Math.Max(40, c.Width - lvlW - 24);
        while (heroName.Length > 3 && font.MeasureWidth(heroName, 2) > maxNameW)
            heroName = heroName[..^1];

        font.DrawOutlined(sb, heroName, c.X + 8, c.Y + 6, TibiaUiTheme.TextGold, scale: 2);
        font.DrawOutlined(sb, lvlTxt, c.Right - lvlW - 8, c.Y + 6, Color.White, scale: 2);

        var hp = self?.Hp ?? 0;
        var maxHp = Math.Max(1, self?.MaxHp ?? 1);
        var mp = hud.SelfResource;
        var maxMp = Math.Max(1, hud.SelfMaxResource);
        TibiaUiTheme.DrawVitalBar(sb, font, sprites, new Rectangle(c.X + 8, c.Y + 32, Math.Max(40, c.Width - 16), 24), (float)hp / maxHp, isHp: true, $"HP: {hp} / {maxHp}");
        TibiaUiTheme.DrawVitalBar(sb, font, sprites, new Rectangle(c.X + 8, c.Y + 60, Math.Max(40, c.Width - 16), 24), (float)mp / maxMp, isHp: false, $"MP: {mp} / {maxMp}");

        var xpPct = hud.SelfNextXp > 0 ? Math.Clamp((float)hud.SelfXp / hud.SelfNextXp, 0f, 1f) : 0f;
        var xpBarRect = new Rectangle(c.X + 8, c.Y + 89, Math.Max(40, c.Width - 16), 6);
        sb.Draw(sprites.WhitePixel, xpBarRect, new Color(16, 18, 22));
        sb.Draw(sprites.WhitePixel, new Rectangle(xpBarRect.X + 1, xpBarRect.Y + 1, (int)((xpBarRect.Width - 2) * xpPct), 4), new Color(110, 225, 130));

        var freeCap = Math.Max(0, hud.MaxCapacityOz - hud.CurrentWeightOz);
        if (c.Y + 100 <= c.Bottom - 12)
        {
            font.DrawOutlined(sb, $"XP: {hud.SelfXp} / {hud.SelfNextXp}", c.X + 8, c.Y + 100, new Color(155, 235, 165), scale: 1);
            var zTxt = $"Andar Z: {self?.LogicalPos.Z ?? 0}";
            font.DrawOutlined(sb, zTxt, c.Right - font.MeasureWidth(zTxt, 1) - 8, c.Y + 100, new Color(195, 210, 230), scale: 1);
        }
        if (c.Y + 119 <= c.Bottom - 12)
        {
            font.DrawOutlined(sb, $"Ouro: {hud.Gold}g", c.X + 8, c.Y + 119, new Color(250, 220, 105), scale: 1);
            var capTxt = $"Cap: {freeCap} / {hud.MaxCapacityOz} oz";
            font.DrawOutlined(sb, capTxt, c.Right - font.MeasureWidth(capTxt, 1) - 8, c.Y + 119, freeCap < 30 ? new Color(255, 110, 110) : new Color(175, 220, 250), scale: 1);
        }
    }

    private void DrawEquipmentContent(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        MouseState mouse,
        TibiaHudWindowInstance win)
    {
        var c = win.ContentRect;
        var ox = c.X + 2;
        var oy = c.Y + 2;

        // Grade 3x3 de Equipamentos (com bordas de raridade)
        for (var r = 0; r < 3; r++)
        {
            for (var col = 0; col < 3; col++)
            {
                var sx = ox + (col * 37);
                var sy = oy + (r * 37);
                if (sy + 35 > c.Bottom) continue;
                var slotRect = new Rectangle(sx, sy, 35, 35);
                var slotHover = slotRect.Contains(mouse.Position);
                var slot = PaperdollGrid[r, col];
                ItemTemplateDefinition? eqTmpl = null;
                var hasEq = slot.HasValue && hud.EquippedSlots.TryGetValue(slot.Value, out var eq) &&
                    hud.Content.Items.TryGetValue(eq.TemplateId, out eqTmpl);
                Color? eqBorder = hasEq && eqTmpl is not null ? ItemTooltipHelper.GetRarityColor(eqTmpl.Rarity) : null;
                TibiaUiTheme.DrawSlot(sb, sprites, slotRect, hovered: slotHover, highlightBorder: eqBorder);
                if (hasEq && eqTmpl is not null)
                {
                    sb.Draw(sprites.GetItemTexture(eqTmpl.SpriteItemId), new Rectangle(sx + 2, sy + 2, 31, 31), Color.White);
                }
                else
                {
                    font.DrawOutlined(sb, PaperdollLabels[r, col], sx + 4, sy + 12, new Color(112, 112, 112), scale: 1);
                }
            }
        }

        // Postura (Ofensivo / Equilibrado / Defensivo) & Perseguição (Parado / Seguir)
        (FightStance Mode, string Label, Color ActiveCol)[] stances =
        [
            (FightStance.Offensive, "OFENSIVO", new Color(115, 42, 42)),
            (FightStance.Balanced, "EQUILIBR.", new Color(98, 86, 42)),
            (FightStance.Defensive, "DEFENSIVO", new Color(42, 74, 108))
        ];
        for (var i = 0; i < 3; i++)
        {
            var rect = GetEquipmentStanceRect(win, i);
            if (rect.Bottom <= c.Bottom + 2)
                TibiaUiTheme.DrawTibiaButton(sb, font, sprites, rect, stances[i].Label, hud.Stance == stances[i].Mode, rect.Contains(mouse.Position), activeFill: stances[i].ActiveCol);
        }

        (ChaseMode Mode, string Label)[] chases = [(ChaseMode.Stand, "PARADO"), (ChaseMode.Chase, "SEGUIR")];
        for (var i = 0; i < 2; i++)
        {
            var rect = GetEquipmentChaseRect(win, i);
            if (rect.Bottom <= c.Bottom + 2)
                TibiaUiTheme.DrawTibiaButton(sb, font, sprites, rect, chases[i].Label, hud.Chase == chases[i].Mode, rect.Contains(mouse.Position), activeFill: new Color(44, 88, 54));
        }
    }

    private void DrawLiveAttributesContent(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        TibiaHudWindowInstance win)
    {
        var c = win.ContentRect;
        TibiaUiTheme.DrawSunkenBox(sb, sprites, c, new Color(26, 28, 34));

        var rows = hud.LiveStats;
        if (rows.Count == 0)
        {
            font.DrawOutlined(sb, "Sincronizando atributos...", c.X + 8, c.Y + 8, TibiaUiTheme.TextMuted, scale: 1);
            return;
        }

        const int rowH = 17;
        var maxVisible = Math.Max(1, (c.Height - 6) / rowH);
        var maxScroll = Math.Max(0, rows.Count - maxVisible);
        win.ScrollOffset = Math.Clamp(win.ScrollOffset, 0, maxScroll);

        var showScroll = maxScroll > 0;
        var scrollW = showScroll ? 8 : 0;
        var usableW = c.Width - 10 - scrollW;
        var visibleCount = Math.Min(maxVisible, rows.Count - win.ScrollOffset);

        // Tabela alinhada em colunas fixas sem divisórias: [Nome] | [Base] | [(+Buff)] | [= Total]
        // Garante que todos os valores fiquem perfeitamente alinhados e que "= Total" NUNCA seja cortado!
        var hasAnyBuff = false;
        var maxBaseW = 0;
        var maxDeltaW = 0;
        var maxTotalW = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var bw = font.MeasureWidth(FormatLiveStatValue(r.BaseValue, r.UnitKind), 1);
            if (bw > maxBaseW) maxBaseW = bw;
            if (r.BuffDelta != 0)
            {
                hasAnyBuff = true;
                var sign = r.BuffDelta > 0 ? "+" : "-";
                var dw = font.MeasureWidth($"({sign}{FormatLiveStatValue(Math.Abs(r.BuffDelta), r.UnitKind)})", 1);
                if (dw > maxDeltaW) maxDeltaW = dw;
                var tw = font.MeasureWidth($"={FormatLiveStatValue(r.TotalValue, r.UnitKind)}", 1);
                if (tw > maxTotalW) maxTotalW = tw;
            }
        }

        var rightEdge = c.X + usableW + 2;
        var colGap = 5;
        int baseRightX, deltaRightX, totalRightX, maxLabelW;
        if (hasAnyBuff)
        {
            totalRightX = rightEdge;
            deltaRightX = totalRightX - maxTotalW - colGap;
            baseRightX = deltaRightX - maxDeltaW - colGap;
            maxLabelW = Math.Max(42, (baseRightX - maxBaseW) - (c.X + 6) - 6);
        }
        else
        {
            totalRightX = rightEdge;
            deltaRightX = rightEdge;
            baseRightX = rightEdge;
            maxLabelW = Math.Max(60, (baseRightX - maxBaseW) - (c.X + 6) - 8);
        }

        for (var v = 0; v < visibleCount; v++)
        {
            var s = rows[win.ScrollOffset + v];
            var ry = c.Y + 4 + (v * rowH);
            if (v % 2 == 1)
                sb.Draw(sprites.WhitePixel, new Rectangle(c.X + 2, ry - 1, usableW + 4, rowH), new Color(34, 37, 46, 150));

            var label = GetShortStatDisplayName((StatAttribute)s.StatCode);
            while (label.Length > 3 && font.MeasureWidth(label, 1) > maxLabelW)
                label = label[..^1];
            font.DrawOutlined(sb, label, c.X + 6, ry, new Color(195, 208, 226), scale: 1);

            if (hud.ArchonState?.SelfHasInfiniteStats == true)
            {
                const string infStr = "INF (MAX)";
                var infX = totalRightX - font.MeasureWidth(infStr, 1);
                font.DrawOutlined(sb, infStr, infX, ry, TibiaUiTheme.TextGold, scale: 1);
                continue;
            }

            var baseStr = FormatLiveStatValue(s.BaseValue, s.UnitKind);
            var baseX = Math.Max(c.X + 6 + maxLabelW + 4, baseRightX - font.MeasureWidth(baseStr, 1));
            font.DrawOutlined(sb, baseStr, baseX, ry, s.BuffDelta == 0 ? Color.White : new Color(215, 220, 230), scale: 1);

            if (s.BuffDelta != 0)
            {
                var sign = s.BuffDelta > 0 ? "+" : "-";
                var deltaTxt = $"({sign}{FormatLiveStatValue(Math.Abs(s.BuffDelta), s.UnitKind)})";
                var deltaCol = s.BuffDelta > 0 ? new Color(95, 245, 145) : new Color(255, 105, 105);
                var deltaX = deltaRightX - font.MeasureWidth(deltaTxt, 1);
                font.DrawOutlined(sb, deltaTxt, deltaX, ry, deltaCol, scale: 1);

                var totStr = $"={FormatLiveStatValue(s.TotalValue, s.UnitKind)}";
                var totX = totalRightX - font.MeasureWidth(totStr, 1);
                font.DrawOutlined(sb, totStr, totX, ry, TibiaUiTheme.TextGold, scale: 1);
            }
        }

        // Mini barra de scroll vertical se houver mais linhas do que cabem
        if (showScroll)
        {
            var track = new Rectangle(c.Right - scrollW - 2, c.Y + 3, scrollW, Math.Max(12, c.Height - 6));
            sb.Draw(sprites.WhitePixel, track, new Color(18, 20, 26));
            var thumbH = Math.Max(16, (int)Math.Round(track.Height * (visibleCount / (float)rows.Count)));
            var thumbY = track.Y + (int)Math.Round((track.Height - thumbH) * (win.ScrollOffset / (float)maxScroll));
            sb.Draw(sprites.WhitePixel, new Rectangle(track.X + 1, thumbY, track.Width - 2, thumbH), new Color(120, 140, 170));
        }
    }

    private void DrawInventoryContent(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        MouseState mouse,
        TibiaHudWindowInstance win,
        bool highlightInventoryDropTarget,
        int draggedBackpackSlotIndex)
    {
        var c = win.ContentRect;
        TibiaUiTheme.DrawSunkenBox(sb, sprites, c, new Color(26, 26, 28));

        if (highlightInventoryDropTarget)
            TibiaUiTheme.DrawInnerOutline(sb, sprites, c, new Color(100, 250, 145));

        var nearCorpse = hud.FindNearestLootableCorpse();
        var topPad = nearCorpse is not null ? 24 : 4;
        if (nearCorpse is not null)
        {
            var lootRect = GetInventoryLootButtonRect(win);
            TibiaUiTheme.DrawTibiaButton(sb, font, sprites, lootRect, "SAQUEAR CORPO", active: false, hovered: lootRect.Contains(mouse.Position), textColor: TibiaUiTheme.TextGold);
        }

        var (cols, visibleRows, totalRows, showScroll) = ComputeInventoryGridMetrics(win, topPad);
        var maxScroll = Math.Max(0, totalRows - visibleRows);
        win.ScrollOffset = Math.Clamp(win.ScrollOffset, 0, maxScroll);

        var startX = c.X + 4;
        var startY = c.Y + topPad;
        var step = BackpackCellSize + BackpackCellGap;

        for (var vr = 0; vr < visibleRows; vr++)
        {
            var dataRow = win.ScrollOffset + vr;
            for (var col = 0; col < cols; col++)
            {
                var slotIdx = (dataRow * cols) + col;
                if (slotIdx >= BackpackSlotCount)
                    break;

                var ix = startX + (col * step);
                var iy = startY + (vr * step);
                var slotRect = new Rectangle(ix, iy, BackpackCellSize, BackpackCellSize);
                if (slotRect.Bottom > c.Bottom - 2)
                    continue;

                var isDragged = draggedBackpackSlotIndex == slotIdx;
                var isHovered = slotRect.Contains(mouse.Position);
                Color? bpBorder = isDragged ? TibiaUiTheme.TextGold : null;
                if (!isDragged && slotIdx < hud.BackpackItems.Count &&
                    hud.Content.Items.TryGetValue(hud.BackpackItems[slotIdx].TemplateId, out var rarityTmpl))
                {
                    bpBorder = ItemTooltipHelper.GetRarityColor(rarityTmpl.Rarity);
                }

                TibiaUiTheme.DrawSlot(sb, sprites, slotRect, hovered: isHovered, highlightBorder: bpBorder);
                if (slotIdx < hud.BackpackItems.Count)
                {
                    var item = hud.BackpackItems[slotIdx];
                    if (hud.Content.Items.TryGetValue(item.TemplateId, out var tmpl))
                    {
                        sb.Draw(sprites.GetItemTexture(tmpl.SpriteItemId), new Rectangle(ix + 2, iy + 2, 30, 30), isDragged ? new Color(255, 255, 255, 120) : Color.White);
                        if (item.Quantity > 1)
                            font.DrawOutlined(sb, $"x{item.Quantity}", ix + 5, iy + 21, TibiaUiTheme.TextGold, scale: 1);
                    }
                }
            }
        }

        if (showScroll && maxScroll > 0)
        {
            var track = new Rectangle(c.Right - 9, startY, 7, Math.Max(16, c.Bottom - startY - 4));
            sb.Draw(sprites.WhitePixel, track, new Color(18, 20, 26));
            var thumbH = Math.Max(16, (int)Math.Round(track.Height * (visibleRows / (float)totalRows)));
            var thumbY = track.Y + (int)Math.Round((track.Height - thumbH) * (win.ScrollOffset / (float)maxScroll));
            sb.Draw(sprites.WhitePixel, new Rectangle(track.X + 1, thumbY, track.Width - 2, thumbH), new Color(120, 140, 170));
        }
    }

    // Ícones pixel-art 10x10 nítidos em branco puro para os botões da barra de título (centralizados em 16x16)
    private static readonly string[] IconLockClosed =
    [
        "...####...",
        "..##..##..",
        "..##..##..",
        "..##..##..",
        ".########.",
        ".########.",
        ".###..###.",
        ".###..###.",
        ".########.",
        ".########."
    ];

    private static readonly string[] IconLockOpen =
    [
        ".....####.",
        "....##..##",
        "....##..##",
        "....##....",
        "########..",
        "########..",
        "###..###..",
        "###..###..",
        "########..",
        "########.."
    ];

    private static readonly string[] IconMinus =
    [
        "..........",
        "..........",
        "..........",
        "..........",
        ".########.",
        ".########.",
        "..........",
        "..........",
        "..........",
        ".........."
    ];

    private static readonly string[] IconPlus =
    [
        "..........",
        "....##....",
        "....##....",
        "....##....",
        ".########.",
        ".########.",
        "....##....",
        "....##....",
        "....##....",
        ".........."
    ];

    private static readonly string[] IconClose =
    [
        "..........",
        ".##....##.",
        ".###..###.",
        "..######..",
        "...####...",
        "...####...",
        "..######..",
        ".###..###.",
        ".##....##.",
        ".........."
    ];

    private static void DrawTitleBitmapIconButton(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        Rectangle rect,
        string[] bitmap,
        MouseState mouse,
        Color fg,
        bool disabled = false,
        Color? activeFill = null)
    {
        var hover = !disabled && rect.Contains(mouse.Position);
        var bg = disabled
            ? new Color(46, 46, 50)
            : hover
                ? new Color(84, 88, 96)
                : activeFill ?? new Color(56, 56, 60);
        TibiaUiTheme.DrawRaisedPanel(sb, sprites, rect, bg);

        var rows = bitmap.Length;
        var cols = rows > 0 ? bitmap[0].Length : 0;
        var ox = rect.X + ((rect.Width - cols) / 2);
        var oy = rect.Y + ((rect.Height - rows) / 2);
        var shadowCol = new Color(10, 12, 16, Math.Min((int)fg.A, 180));

        for (var r = 0; r < rows; r++)
        {
            var line = bitmap[r];
            for (var c = 0; c < line.Length; c++)
            {
                if (line[c] == '#')
                    sb.Draw(sprites.WhitePixel, new Rectangle(ox + c + 1, oy + r + 1, 1, 1), shadowCol);
            }
        }
        for (var r = 0; r < rows; r++)
        {
            var line = bitmap[r];
            for (var c = 0; c < line.Length; c++)
            {
                if (line[c] == '#')
                    sb.Draw(sprites.WhitePixel, new Rectangle(ox + c, oy + r, 1, 1), fg);
            }
        }
    }

    private int CountPrecedingSameKind(TibiaHudWindowInstance win)
    {
        var count = 0;
        for (var i = 0; i < _windows.Count; i++)
        {
            if (_windows[i].Kind == win.Kind) count++;
            if (_windows[i].WindowId == win.WindowId) break;
        }
        return count;
    }

    private void BringToFront(TibiaHudWindowInstance win)
    {
        var idx = _windows.IndexOf(win);
        if (idx >= 0 && idx < _windows.Count - 1)
        {
            _windows.RemoveAt(idx);
            _windows.Add(win);
        }
    }

    private void ReorderDockedWindowByY(TibiaHudWindowInstance moving, int mouseY)
    {
        var docked = _windows.Where(w => w.IsDocked && w.WindowId != moving.WindowId).ToList();
        var insertAtDockedIdx = docked.Count;
        for (var i = 0; i < docked.Count; i++)
        {
            var midY = docked[i].LastRenderedBounds.Y + (docked[i].LastRenderedBounds.Height / 2);
            if (mouseY < midY)
            {
                insertAtDockedIdx = i;
                break;
            }
        }

        _windows.Remove(moving);
        var seenDocked = 0;
        var globalInsert = _windows.Count;
        for (var i = 0; i < _windows.Count; i++)
        {
            if (_windows[i].IsDocked)
            {
                if (seenDocked == insertAtDockedIdx)
                {
                    globalInsert = i;
                    break;
                }
                seenDocked++;
            }
        }
        _windows.Insert(globalInsert, moving);
    }

    private IEnumerable<TibiaHudWindowInstance> EnumerateHitTestOrder(int dockTopY, int dockBottomY = int.MaxValue)
    {
        // Flutuantes de cima para baixo no Z-order
        for (var i = _windows.Count - 1; i >= 0; i--)
            if (!_windows[i].IsDocked)
                yield return _windows[i];

        // Encaixadas na barra lateral (respeitando recorte entre topo e rodapé fixo)
        for (var i = _windows.Count - 1; i >= 0; i--)
            if (_windows[i].IsDocked && _windows[i].LastRenderedBounds.Bottom > dockTopY && _windows[i].LastRenderedBounds.Y < dockBottomY)
                yield return _windows[i];
    }

    private TibiaHudWindowInstance? FindTopWindowAt(Point p, int dockTopY, int dockBottomY = int.MaxValue)
    {
        foreach (var w in EnumerateHitTestOrder(dockTopY, dockBottomY))
        {
            if (w.IsDocked && (p.Y < dockTopY || p.Y >= dockBottomY))
                continue;
            if (w.LastRenderedBounds.Contains(p))
                return w;
        }
        return null;
    }

    private static void DrawTenShadowsContent(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        MouseState mouse,
        TibiaHudWindowInstance win)
    {
        var c = win.ContentRect;
        TibiaUiTheme.DrawSunkenBox(sb, sprites, c, new Color(24, 26, 32));

        const int rowH = 24;
        var visibleRows = Math.Max(1, (c.Height - 6) / rowH);
        var maxScroll = Math.Max(0, TenShadowSelectorRows.Length - visibleRows);
        win.ScrollOffset = Math.Clamp(win.ScrollOffset, 0, maxScroll);
        var hasScroll = maxScroll > 0;
        var rowW = c.Width - (hasScroll ? 15 : 8);

        for (var vi = 0; vi < visibleRows; vi++)
        {
            var idx = win.ScrollOffset + vi;
            if (idx >= TenShadowSelectorRows.Length)
                break;

            var entry = TenShadowSelectorRows[idx];
            var ry = c.Y + 3 + (vi * rowH);
            if (ry + rowH - 2 > c.Bottom - 2)
                break;

            var rowRect = new Rectangle(c.X + 4, ry, Math.Max(40, rowW), rowH - 2);
            var isSelected = (entry.ShadowIndex < 0 && hud.SelectedTenShadowIndex < 0) ||
                             (entry.ShadowIndex >= 0 && hud.SelectedTenShadowIndex == entry.ShadowIndex);
            var isHover = rowRect.Contains(mouse.Position);

            var bg = isSelected
                ? new Color(56, 74, 108)
                : isHover
                    ? new Color(46, 52, 64)
                    : (idx % 2 == 0 ? new Color(30, 33, 40) : new Color(25, 28, 34));
            sb.Draw(sprites.WhitePixel, rowRect, bg);
            if (isSelected)
                TibiaUiTheme.DrawInnerOutline(sb, sprites, rowRect, TibiaUiTheme.TextGold);

            // Miniatura da sombra (ou símbolo [?] para Aleatório)
            var iconRect = new Rectangle(rowRect.X + 3, rowRect.Y + 2, 18, 18);
            if (entry.OutfitId > 0)
            {
                var tex = sprites.GetOutfitTexture(entry.OutfitId, GridDirection.South, 0);
                sb.Draw(tex, iconRect, Color.White);
            }
            else
            {
                sb.Draw(sprites.WhitePixel, iconRect, new Color(44, 54, 74));
                font.DrawOutlined(sb, "?", iconRect.X + 5, iconRect.Y + 4, TibiaUiTheme.TextGold, scale: 1);
            }

            var textX = iconRect.Right + 6;
            var badgeText = isSelected ? "ATIVO" : string.Empty;
            var badgeW = isSelected ? font.MeasureWidth(badgeText, 1) + 8 : 0;
            var maxLabelW = Math.Max(30, rowRect.Right - textX - badgeW - 4);
            var label = entry.Label;
            while (label.Length > 3 && font.MeasureWidth(label, 1) > maxLabelW)
                label = label[..^1];

            font.DrawOutlined(sb, label, textX, rowRect.Y + 5, isSelected ? Color.White : TibiaUiTheme.TextPrimary, scale: 1);
            if (isSelected)
                font.DrawOutlined(sb, badgeText, rowRect.Right - badgeW + 2, rowRect.Y + 5, TibiaUiTheme.TextGold, scale: 1);
        }

        if (hasScroll)
        {
            var track = new Rectangle(c.Right - 9, c.Y + 3, 6, Math.Max(14, c.Height - 6));
            sb.Draw(sprites.WhitePixel, track, new Color(16, 18, 22));
            var thumbH = Math.Max(14, (int)Math.Round(track.Height * (visibleRows / (float)TenShadowSelectorRows.Length)));
            var thumbY = track.Y + (int)Math.Round((track.Height - thumbH) * (win.ScrollOffset / (float)maxScroll));
            sb.Draw(sprites.WhitePixel, new Rectangle(track.X + 1, thumbY, track.Width - 2, thumbH), new Color(120, 140, 170));
        }
    }

    private static void DrawCapturedSpiritsContent(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        TibiaHudWindowInstance win)
    {
        var c = win.ContentRect;
        TibiaUiTheme.DrawSunkenBox(sb, sprites, c, new Color(24, 26, 32));

        var total = hud.CapturedSpirits.Count;
        var deployed = hud.CapturedSpirits.Count(s => s.IsDeployed);
        var summaryBar = new Rectangle(c.X + 3, c.Y + 3, Math.Max(20, c.Width - 6), 18);
        sb.Draw(sprites.WhitePixel, summaryBar, new Color(36, 40, 50));
        font.DrawOutlined(sb, $"Total: {total} | Em campo: {deployed}", summaryBar.X + 5, summaryBar.Y + 3, TibiaUiTheme.TextGold, scale: 1);

        if (total == 0)
        {
            font.DrawOutlined(sb, "Nenhum monstro capturado.", c.X + 8, summaryBar.Bottom + 10, new Color(155, 165, 180), scale: 1);
            return;
        }

        const int rowH = 30;
        var listTop = summaryBar.Bottom + 3;
        var listH = Math.Max(rowH, c.Bottom - listTop - 3);
        var visibleRows = Math.Max(1, listH / rowH);
        var maxScroll = Math.Max(0, total - visibleRows);
        win.ScrollOffset = Math.Clamp(win.ScrollOffset, 0, maxScroll);
        var hasScroll = maxScroll > 0;
        var rowW = c.Width - (hasScroll ? 15 : 8);

        for (var vi = 0; vi < visibleRows; vi++)
        {
            var idx = win.ScrollOffset + vi;
            if (idx >= total)
                break;

            var sp = hud.CapturedSpirits[idx];
            var ry = listTop + (vi * rowH);
            if (ry + rowH - 2 > c.Bottom - 2)
                break;

            var rowRect = new Rectangle(c.X + 4, ry, Math.Max(40, rowW), rowH - 2);
            var bg = sp.IsDeployed
                ? new Color(34, 48, 56)
                : (idx % 2 == 0 ? new Color(30, 32, 38) : new Color(25, 27, 33));
            sb.Draw(sprites.WhitePixel, rowRect, bg);
            if (sp.IsDeployed)
                TibiaUiTheme.DrawInnerOutline(sb, sprites, rowRect, new Color(75, 210, 190));

            // Miniatura do monstro capturado (estilo Battle List)
            var spriteTex = sprites.GetOutfitTexture(sp.OutfitId == 0 ? (ushort)67 : sp.OutfitId, GridDirection.South, 0);
            sb.Draw(spriteTex, new Rectangle(rowRect.X + 3, rowRect.Y + 3, 22, 22), Color.White);

            var infoX = rowRect.X + 29;
            var statusTag = sp.IsDeployed ? "CAMPO" : "ACERVO";
            var statusCol = sp.IsDeployed ? new Color(96, 245, 210) : new Color(185, 165, 225);
            var statusW = font.MeasureWidth(statusTag, 1) + 6;
            var nameText = $"{sp.DisplayName} Nv.{sp.Level}";
            var maxNameW = Math.Max(30, rowRect.Right - infoX - statusW - 4);
            while (nameText.Length > 3 && font.MeasureWidth(nameText, 1) > maxNameW)
                nameText = nameText[..^1];

            font.DrawOutlined(sb, nameText, infoX, rowRect.Y + 2, Color.White, scale: 1);
            font.DrawOutlined(sb, statusTag, rowRect.Right - statusW, rowRect.Y + 2, statusCol, scale: 1);

            // Barra de vida clássica estilo Battle List
            var barW = Math.Max(20, rowRect.Right - infoX - 5);
            var hpBarRect = new Rectangle(infoX, rowRect.Y + 18, barW, 6);
            sb.Draw(sprites.WhitePixel, hpBarRect, new Color(16, 16, 20));
            var hpRatio = Math.Clamp(sp.CurrentHp / (float)Math.Max(1, sp.MaxHp), 0f, 1f);
            var hpFillCol = hpRatio > 0.6f ? new Color(64, 210, 88) : hpRatio > 0.25f ? new Color(235, 195, 62) : new Color(225, 68, 68);
            var fillW = Math.Max(hpRatio > 0 ? 1 : 0, (int)Math.Round((hpBarRect.Width - 2) * hpRatio));
            sb.Draw(sprites.WhitePixel, new Rectangle(hpBarRect.X + 1, hpBarRect.Y + 1, fillW, hpBarRect.Height - 2), hpFillCol);
        }

        if (hasScroll)
        {
            var track = new Rectangle(c.Right - 9, listTop, 6, Math.Max(14, c.Bottom - listTop - 3));
            sb.Draw(sprites.WhitePixel, track, new Color(16, 18, 22));
            var thumbH = Math.Max(14, (int)Math.Round(track.Height * (visibleRows / (float)total)));
            var thumbY = track.Y + (int)Math.Round((track.Height - thumbH) * (win.ScrollOffset / (float)maxScroll));
            sb.Draw(sprites.WhitePixel, new Rectangle(track.X + 1, thumbY, track.Width - 2, thumbH), new Color(120, 140, 170));
        }
    }

    public (PoraoRelicWireEntry Entry, int SlotIndex)? GetHoveredPoraoRelic(Point mousePos, TibiaClientHudState hud, int dockTopY, int dockBottomY = int.MaxValue)
    {
        foreach (var w in EnumerateHitTestOrder(dockTopY, dockBottomY))
        {
            if (w.IsDocked && (mousePos.Y < dockTopY || mousePos.Y >= dockBottomY))
                continue;
            if (w.Kind != TibiaHudWindowKind.PoraoRelics || w.IsMinimized || !w.ContentRect.Contains(mousePos))
                continue;
            if (TryGetPoraoRelicSlotAt(w, mousePos, out var slotIdx) && slotIdx >= 0 && slotIdx < hud.PoraoRelics.Count)
                return (hud.PoraoRelics[slotIdx], slotIdx);
        }
        return null;
    }

    public static (int StartX, int StartY, int CellSize, int Gap, int Cols) ComputePoraoGridLayout(TibiaHudWindowInstance win)
    {
        var c = win.ContentRect;
        const int cols = 5;
        const int rows = 4;
        const int gap = 4;
        const int headerReserve = 26;
        const int bottomMargin = 6;
        var availW = Math.Max(120, c.Width - 10);
        var availH = Math.Max(92, c.Height - headerReserve - bottomMargin);
        var byW = (availW - ((cols - 1) * gap)) / cols;
        var byH = (availH - ((rows - 1) * gap)) / rows;
        var cellSize = Math.Clamp(Math.Min(byW, byH), 20, 42);
        var totalGridW = (cols * cellSize) + ((cols - 1) * gap);
        var startX = c.X + Math.Max(4, (c.Width - totalGridW) / 2);
        var startY = c.Y + headerReserve;
        return (startX, startY, cellSize, gap, cols);
    }

    public static readonly Color PoraoQuality4Color = new(255, 205, 64);
    public static readonly Color PoraoSelectionColor = new(35, 245, 255);

    private static bool TryGetPoraoRelicSlotAt(TibiaHudWindowInstance win, Point p, out int slotIndex)
    {
        var (startX, startY, cellSize, gap, cols) = ComputePoraoGridLayout(win);
        var step = cellSize + gap;
        var rx = p.X - startX;
        var ry = p.Y - startY;
        if (rx >= 0 && ry >= 0)
        {
            var col = rx / step;
            var row = ry / step;
            if (col >= 0 && col < cols && row >= 0 && row < 4 && (rx % step) < cellSize && (ry % step) < cellSize)
            {
                slotIndex = (row * cols) + col;
                return slotIndex is >= 0 and < 20;
            }
        }
        slotIndex = -1;
        return false;
    }

    private static void DrawPoraoRelicsContent(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        MouseState mouse,
        TibiaHudWindowInstance win,
        double nowSec)
    {
        var c = win.ContentRect;
        TibiaUiTheme.DrawSunkenBox(sb, sprites, c, new Color(24, 24, 30));

        // Cabeçalho compacto: estado do Gerador 30s + Transformações ativas
        var headerBar = new Rectangle(c.X + 3, c.Y + 3, Math.Max(20, c.Width - 6), 19);
        sb.Draw(sprites.WhitePixel, headerBar, new Color(36, 36, 46));
        var genText = hud.PoraoGeneratorActive
            ? $"Gerador ON ({Math.Max(1, (int)Math.Ceiling(hud.NextPoraoRelicMs / 1000.0))}s)"
            : "Gerador OFF (D6: clique)";
        font.DrawOutlined(sb, genText, headerBar.X + 5, headerBar.Y + 4, hud.PoraoGeneratorActive ? new Color(110, 250, 175) : new Color(185, 190, 205), scale: 1);
        if (!string.IsNullOrEmpty(hud.PoraoActiveTransformations))
        {
            var tw = font.MeasureWidth(hud.PoraoActiveTransformations, 1);
            font.DrawOutlined(sb, hud.PoraoActiveTransformations, headerBar.Right - tw - 5, headerBar.Y + 4, TibiaUiTheme.TextGold, scale: 1);
        }

        // Grade 5x4 dos 20 itens imaginários do Porão (sprites originais 32x32!)
        var (startX, startY, cellSize, gap, cols) = ComputePoraoGridLayout(win);
        var step = cellSize + gap;
        Rectangle? selectedRect = null;

        for (var idx = 0; idx < 20; idx++)
        {
            var row = idx / cols;
            var col = idx % cols;
            var rect = new Rectangle(startX + (col * step), startY + (row * step), cellSize, cellSize);
            if (rect.Bottom > c.Bottom - 2)
                continue;

            var hovered = rect.Contains(mouse.Position);
            var isSelected = hud.SelectedPoraoSlotIndex == idx && idx < hud.PoraoRelics.Count;
            var isNextReplace = hud.PoraoRelics.Count >= 20 && hud.PoraoNextReplaceSlotIndex == idx;

            Color? borderCol = null;
            if (idx < hud.PoraoRelics.Count)
            {
                var slot = hud.PoraoRelics[idx];
                if (isSelected)
                    borderCol = PoraoSelectionColor;
                else if (slot.GlitchSeed != 0)
                    borderCol = new Color(0, 255, 180);
                else if (hud.Content.PoraoRelics.TryGetValue(slot.RelicId, out var rDef))
                {
                    borderCol = rDef.Quality switch
                    {
                        4 => PoraoQuality4Color,
                        3 => new Color(192, 118, 255),
                        2 => new Color(96, 185, 255),
                        1 => new Color(110, 215, 130),
                        _ => new Color(145, 150, 160)
                    };
                }
            }
            else if (isNextReplace)
            {
                borderCol = new Color(245, 150, 65);
            }

            TibiaUiTheme.DrawSlot(sb, sprites, rect, hovered: hovered, highlightBorder: borderCol);

            if (idx < hud.PoraoRelics.Count)
            {
                var slot = hud.PoraoRelics[idx];
                var tex = sprites.GetPoraoRelicTexture(slot.RelicId);
                sb.Draw(tex, new Rectangle(rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 6), Color.White);
                if (slot.GlitchSeed != 0)
                    font.DrawOutlined(sb, "GL", rect.X + 2, rect.Y + 1, new Color(0, 255, 190), scale: 1);
                if (isNextReplace)
                    sb.Draw(sprites.WhitePixel, new Rectangle(rect.Right - 6, rect.Y + 2, 4, 4), new Color(255, 145, 55));
                if (isSelected)
                    selectedRect = rect;
            }
            else
            {
                font.DrawOutlined(sb, $"{idx + 1}", rect.X + 4, rect.Y + 4, new Color(85, 90, 102), scale: 1);
            }
        }

        // Indicador animado de seleção (cor ciano elétrico + 4 setinhas brancas/ciano pulsando ao redor do slot selecionado!)
        if (selectedRect is { } sel)
        {
            var pulse01 = 0.5f + (0.5f * MathF.Sin((float)(nowSec * 8.0)));
            var shift = (int)MathF.Round((1f - pulse01) * 3.0f);
            var frameCol = Color.Lerp(PoraoSelectionColor, Color.White, pulse01 * 0.45f);
            var arrowCol = Color.White;

            // Borda dupla ciano brilhante distinta de Qualidade 4 (ouro)
            sb.Draw(sprites.WhitePixel, new Rectangle(sel.X, sel.Y, sel.Width, 2), frameCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(sel.X, sel.Bottom - 2, sel.Width, 2), frameCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(sel.X, sel.Y, 2, sel.Height), frameCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(sel.Right - 2, sel.Y, 2, sel.Height), frameCol);

            var midX = sel.X + (sel.Width / 2);
            var midY = sel.Y + (sel.Height / 2);

            // Setinha superior apontando para baixo (v)
            var topY = sel.Y - 3 + shift;
            sb.Draw(sprites.WhitePixel, new Rectangle(midX - 3, topY, 7, 1), PoraoSelectionColor);
            sb.Draw(sprites.WhitePixel, new Rectangle(midX - 2, topY + 1, 5, 1), arrowCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(midX - 1, topY + 2, 3, 1), arrowCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(midX, topY + 3, 1, 1), PoraoSelectionColor);

            // Setinha inferior apontando para cima (^)
            var botY = sel.Bottom + 2 - shift;
            sb.Draw(sprites.WhitePixel, new Rectangle(midX - 3, botY, 7, 1), PoraoSelectionColor);
            sb.Draw(sprites.WhitePixel, new Rectangle(midX - 2, botY - 1, 5, 1), arrowCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(midX - 1, botY - 2, 3, 1), arrowCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(midX, botY - 3, 1, 1), PoraoSelectionColor);

            // Setinha esquerda apontando para direita (>)
            var leftX = sel.X - 3 + shift;
            sb.Draw(sprites.WhitePixel, new Rectangle(leftX, midY - 3, 1, 7), PoraoSelectionColor);
            sb.Draw(sprites.WhitePixel, new Rectangle(leftX + 1, midY - 2, 1, 5), arrowCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(leftX + 2, midY - 1, 1, 3), arrowCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(leftX + 3, midY, 1, 1), PoraoSelectionColor);

            // Setinha direita apontando para esquerda (<)
            var rightX = sel.Right + 2 - shift;
            sb.Draw(sprites.WhitePixel, new Rectangle(rightX, midY - 3, 1, 7), PoraoSelectionColor);
            sb.Draw(sprites.WhitePixel, new Rectangle(rightX - 1, midY - 2, 1, 5), arrowCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(rightX - 2, midY - 1, 1, 3), arrowCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(rightX - 3, midY, 1, 1), PoraoSelectionColor);
        }
    }

    private static bool TryGetTenShadowRowAt(TibiaHudWindowInstance win, Point p, out sbyte shadowIndex)
    {
        const int rowH = 24;
        var c = win.ContentRect;
        var relY = p.Y - (c.Y + 3);
        if (relY >= 0 && p.X >= c.X + 4 && p.X <= c.Right - 4)
        {
            var vr = relY / rowH;
            var idx = win.ScrollOffset + vr;
            if (idx >= 0 && idx < TenShadowSelectorRows.Length)
            {
                shadowIndex = TenShadowSelectorRows[idx].ShadowIndex;
                return true;
            }
        }
        shadowIndex = -1;
        return false;
    }

    public string? GetHoveredCopiedSkill(Point mousePos, TibiaClientHudState hud, int dockTopY, int dockBottomY = int.MaxValue)
    {
        foreach (var w in EnumerateHitTestOrder(dockTopY, dockBottomY))
        {
            if (w.IsDocked && (mousePos.Y < dockTopY || mousePos.Y >= dockBottomY))
                continue;
            if (w.Kind != TibiaHudWindowKind.CopiedSkills || w.IsMinimized || !w.ContentRect.Contains(mousePos))
                continue;
            if (TryGetCopiedSkillIndexAt(w, mousePos, hud.CopiedSkillIds.Count, out var idx) &&
                idx >= 0 && idx < hud.CopiedSkillIds.Count)
                return hud.CopiedSkillIds[idx];
        }
        return null;
    }

    private static (int StartX, int StartY, int CellSize, int Gap, int VisibleRows, int TotalRows) ComputeCopiedSkillsGridLayout(TibiaHudWindowInstance win, int count)
    {
        const int cols = 3;
        const int gap = 6;
        var c = win.ContentRect;
        var totalRows = Math.Max(1, (count + cols - 1) / cols);
        var availW = Math.Max(110, c.Width - 18);
        var cellSize = Math.Clamp((availW - ((cols - 1) * gap)) / cols, 34, 48);
        var step = cellSize + gap;
        var visibleRows = Math.Max(1, (c.Height - 8) / step);
        var gridW = (cols * cellSize) + ((cols - 1) * gap);
        var startX = c.X + Math.Max(4, (c.Width - 10 - gridW) / 2);
        var startY = c.Y + 4;
        return (startX, startY, cellSize, gap, visibleRows, totalRows);
    }

    private static bool TryGetCopiedSkillIndexAt(TibiaHudWindowInstance win, Point p, int count, out int skillIndex)
    {
        const int cols = 3;
        var (startX, startY, cellSize, gap, visibleRows, _) = ComputeCopiedSkillsGridLayout(win, count);
        var step = cellSize + gap;
        var rx = p.X - startX;
        var ry = p.Y - startY;
        if (rx >= 0 && ry >= 0)
        {
            var col = rx / step;
            var vr = ry / step;
            if (col >= 0 && col < cols && vr >= 0 && vr < visibleRows && (rx % step) < cellSize && (ry % step) < cellSize)
            {
                var idx = ((win.ScrollOffset + vr) * cols) + col;
                if (idx >= 0 && idx < count)
                {
                    skillIndex = idx;
                    return true;
                }
            }
        }
        skillIndex = -1;
        return false;
    }

    private static void DrawCopiedSkillsContent(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        MouseState mouse,
        TibiaHudWindowInstance win)
    {
        var c = win.ContentRect;
        TibiaUiTheme.DrawSunkenBox(sb, sprites, c, new Color(24, 24, 32));

        var count = hud.CopiedSkillIds.Count;
        if (count == 0)
        {
            font.DrawOutlined(sb, "Nenhuma skill copiada.", c.X + 8, c.Y + 10, new Color(160, 168, 185), scale: 1);
            return;
        }

        const int cols = 3;
        var (startX, startY, cellSize, gap, visibleRows, totalRows) = ComputeCopiedSkillsGridLayout(win, count);
        var maxScroll = Math.Max(0, totalRows - visibleRows);
        win.ScrollOffset = Math.Clamp(win.ScrollOffset, 0, maxScroll);
        var step = cellSize + gap;

        for (var vr = 0; vr < visibleRows; vr++)
        {
            var row = win.ScrollOffset + vr;
            for (var col = 0; col < cols; col++)
            {
                var idx = (row * cols) + col;
                if (idx >= count)
                    break;

                var rect = new Rectangle(startX + (col * step), startY + (vr * step), cellSize, cellSize);
                if (rect.Bottom > c.Bottom - 2)
                    continue;

                var sid = hud.CopiedSkillIds[idx];
                if (!hud.Content.Skills.TryGetValue(sid, out var sk))
                    continue;

                var hovered = rect.Contains(mouse.Position);
                var armed = hud.ArmedCrosshairSkillId == sk.Id;
                var borderCol = armed
                    ? new Color(64, 235, 255)
                    : hovered
                        ? TibiaUiTheme.TextGold
                        : new Color(185, 120, 255);

                TibiaUiTheme.DrawSlot(sb, sprites, rect, hovered: hovered, highlightBorder: borderCol);
                var (vfxSheet, vfxSrc0, _, _, _) = sprites.GetSkillVisualSheetAndFrame0(sk.Visual);
                sb.Draw(vfxSheet, new Rectangle(rect.X + 4, rect.Y + 4, rect.Width - 8, rect.Height - 8), vfxSrc0, Color.White);

                var shortcut = idx < 9 ? $"C+{idx + 1}" : idx == 9 ? "C+0" : string.Empty;
                if (!string.IsNullOrEmpty(shortcut))
                    font.DrawOutlined(sb, shortcut, rect.X + 3, rect.Y + 2, new Color(255, 224, 140), scale: 1);
            }
        }

        if (maxScroll > 0)
        {
            var track = new Rectangle(c.Right - 9, c.Y + 3, 6, Math.Max(14, c.Height - 6));
            sb.Draw(sprites.WhitePixel, track, new Color(16, 18, 22));
            var thumbH = Math.Max(14, (int)Math.Round(track.Height * (visibleRows / (float)totalRows)));
            var thumbY = track.Y + (int)Math.Round((track.Height - thumbH) * (win.ScrollOffset / (float)maxScroll));
            sb.Draw(sprites.WhitePixel, new Rectangle(track.X + 1, thumbY, track.Width - 2, thumbH), new Color(120, 140, 170));
        }
    }

    private int ComputeMaxWindowScroll(TibiaHudWindowInstance win, TibiaClientHudState hud)
    {
        if (win.Kind == TibiaHudWindowKind.Attributes)
        {
            var visible = Math.Max(1, (win.ContentRect.Height - 6) / 17);
            return Math.Max(0, hud.LiveStats.Count - visible);
        }
        if (win.Kind == TibiaHudWindowKind.TenShadows)
        {
            var visible = Math.Max(1, (win.ContentRect.Height - 6) / 24);
            return Math.Max(0, TenShadowSelectorRows.Length - visible);
        }
        if (win.Kind == TibiaHudWindowKind.CapturedSpirits)
        {
            var listH = Math.Max(30, win.ContentRect.Height - 27);
            var visible = Math.Max(1, listH / 30);
            return Math.Max(0, hud.CapturedSpirits.Count - visible);
        }
        if (win.Kind == TibiaHudWindowKind.CopiedSkills)
        {
            var (_, _, _, _, visibleRows, totalRows) = ComputeCopiedSkillsGridLayout(win, hud.CopiedSkillIds.Count);
            return Math.Max(0, totalRows - visibleRows);
        }
        if (win.Kind == TibiaHudWindowKind.Inventory)
        {
            var topPad = hud.FindNearestLootableCorpse() is not null ? 24 : 4;
            var (_, visibleRows, totalRows, _) = ComputeInventoryGridMetrics(win, topPad);
            return Math.Max(0, totalRows - visibleRows);
        }
        return 0;
    }

    private static (int Cols, int VisibleRows, int TotalRows, bool ShowScroll) ComputeInventoryGridMetrics(TibiaHudWindowInstance win, int topPad)
    {
        var step = BackpackCellSize + BackpackCellGap;
        var availW = Math.Max(step, win.ContentRect.Width - 16);
        var cols = Math.Clamp(availW / step, 3, 10);
        var totalRows = (BackpackSlotCount + cols - 1) / cols;
        var availH = Math.Max(step, win.ContentRect.Height - topPad - 4);
        var visibleRows = Math.Max(1, availH / step);
        return (cols, visibleRows, totalRows, totalRows > visibleRows);
    }

    private static bool TryGetPaperdollSlotAt(TibiaHudWindowInstance win, Point p, out EquipmentSlotKind slot)
    {
        var ox = win.ContentRect.X + 2;
        var oy = win.ContentRect.Y + 2;
        var relX = p.X - ox;
        var relY = p.Y - oy;
        if (relX >= 0 && relY >= 0)
        {
            var col = relX / 37;
            var row = relY / 37;
            if (row is >= 0 and < 3 && col is >= 0 and < 3 && (relX % 37) < 35 && (relY % 37) < 35 &&
                PaperdollGrid[row, col] is { } found)
            {
                slot = found;
                return true;
            }
        }
        slot = default;
        return false;
    }

    private static Rectangle GetEquipmentStanceRect(TibiaHudWindowInstance win, int index)
    {
        var c = win.ContentRect;
        var left = c.X + 118;
        var availW = Math.Max(80, c.Right - left - 4);
        var stanceW = Math.Max(68, (availW - 6) / 2);
        return new Rectangle(left, c.Y + 2 + (index * 37), stanceW, 33);
    }

    private static Rectangle GetEquipmentChaseRect(TibiaHudWindowInstance win, int index)
    {
        var c = win.ContentRect;
        var left = c.X + 118;
        var availW = Math.Max(80, c.Right - left - 4);
        var stanceW = Math.Max(68, (availW - 6) / 2);
        var chaseX = left + stanceW + 4;
        var chaseW = Math.Max(56, c.Right - chaseX - 4);
        return new Rectangle(chaseX, c.Y + 2 + (index * 56), chaseW, 52);
    }

    private static Rectangle GetInventoryLootButtonRect(TibiaHudWindowInstance win) =>
        new(win.ContentRect.X + 4, win.ContentRect.Y + 2, Math.Max(80, win.ContentRect.Width - 8), 20);

    private static bool TryGetInventorySlotAt(TibiaHudWindowInstance win, Point p, bool hasLootButton, out int slotIndex)
    {
        var c = win.ContentRect;
        var topPad = hasLootButton ? 24 : 4;
        var step = BackpackCellSize + BackpackCellGap;
        var (cols, visibleRows, _, _) = ComputeInventoryGridMetrics(win, topPad);
        var relX = p.X - (c.X + 4);
        var relY = p.Y - (c.Y + topPad);
        if (relX >= 0 && relY >= 0)
        {
            var col = relX / step;
            var vr = relY / step;
            if (col >= 0 && col < cols && vr >= 0 && vr < visibleRows && (relX % step) < BackpackCellSize && (relY % step) < BackpackCellSize)
            {
                var idx = ((win.ScrollOffset + vr) * cols) + col;
                if (idx >= 0 && idx < BackpackSlotCount)
                {
                    slotIndex = idx;
                    return true;
                }
            }
        }
        slotIndex = -1;
        return false;
    }

    public static string GetShortStatDisplayName(StatAttribute attr) => attr switch
    {
        StatAttribute.Might => "Ataque",
        StatAttribute.Fortitude => "Vida Max",
        StatAttribute.VitalRegen => "Regen HP",
        StatAttribute.MaxEnergy => "Energia Max",
        StatAttribute.Willpower => "Regen MP",
        StatAttribute.Focus => "Poder Skill",
        StatAttribute.AttackSpeed => "Vel. Ataque",
        StatAttribute.Defense => "Armadura",
        StatAttribute.MagicResist => "Resist. Mag.",
        StatAttribute.Precision => "Critico",
        StatAttribute.CritDamage => "Dano Crit.",
        StatAttribute.CooldownHaste => "Red. Recarga",
        StatAttribute.Agility => "Vel. Mov.",
        StatAttribute.Lifesteal => "Roubo Vida",
        StatAttribute.Tenacity => "Tenacidade",
        StatAttribute.DefensePenetration => "Penetracao",
        StatAttribute.SummonPower => "Poder Invoc.",
        StatAttribute.SummonDuration => "Tempo Invoc.",
        StatAttribute.Evasion => "Esquiva",
        StatAttribute.StatusDuration => "Dur. Buff/Deb",
        StatAttribute.StatusPotency => "Pot. Buff/Deb",
        StatAttribute.AreaSize => "Area Efeito",
        StatAttribute.SkillResetChance => "Reset Skill",
        StatAttribute.Luck => "Sorte",
        _ => attr.ToString()
    };

    public static string FormatLiveStatValue(int rawValue, byte unitKind) => unitKind switch
    {
        1 => $"{rawValue / 10.0:0.0}%",
        2 => $"{rawValue}/s",
        _ => rawValue.ToString()
    };
}
