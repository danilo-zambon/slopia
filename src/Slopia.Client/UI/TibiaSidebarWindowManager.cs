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
    Inventory = 2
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
    private readonly Rectangle[] _contextMenuOptionRects = new Rectangle[3];
    private static readonly (TibiaHudWindowKind Kind, string Label)[] ContextMenuOptions =
    [
        (TibiaHudWindowKind.Equipment, "Nova aba: Equipamentos"),
        (TibiaHudWindowKind.Attributes, "Nova aba: Atributos"),
        (TibiaHudWindowKind.Inventory, "Nova aba: Inventario")
    ];

    public IReadOnlyList<TibiaHudWindowInstance> Windows => _windows;
    public bool IsDraggingOrResizing => _activeDragWindowId != 0 && _activeDragMode != 0;
    public bool IsContextMenuOpen => _contextMenuOpen;

    public void CloseContextMenu() => _contextMenuOpen = false;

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

        // Ordem padrão solicitada: Equipamentos -> Atributos -> Inventário (Battle removida visualmente)
        SpawnWindow(TibiaHudWindowKind.Equipment, docked: true);
        SpawnWindow(TibiaHudWindowKind.Attributes, docked: true);
        SpawnWindow(TibiaHudWindowKind.Inventory, docked: true);
    }

    public TibiaHudWindowInstance SpawnWindow(TibiaHudWindowKind kind, bool docked = true, Point? floatingPos = null)
    {
        var (defH, defW) = kind switch
        {
            TibiaHudWindowKind.Equipment => (150, 388),
            TibiaHudWindowKind.Attributes => (162, 360),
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
        TibiaHudWindowKind.Equipment => (144, 240, 276),
        TibiaHudWindowKind.Attributes => (94, 520, 250),
        _ => (116, 480, 210)
    };

    public void LayoutWindows(int sideX, int sidebarWidth, int dockTopY, int viewportW, int viewportH)
    {
        var dockW = Math.Max(180, sidebarWidth - 16);
        var dockAreaH = Math.Max(60, viewportH - dockTopY - 6);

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

    public HoveredItemTooltipTarget? GetHoveredItem(Point mousePos, TibiaClientHudState hud, int dockTopY)
    {
        // Percorre de frente para trás (flutuantes primeiro, depois encaixadas visíveis)
        foreach (var w in EnumerateHitTestOrder(dockTopY))
        {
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
        int viewportH)
    {
        LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH);

        var leftPressed = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
        var leftHeld = mouse.LeftButton == ButtonState.Pressed;
        var leftReleased = mouse.LeftButton == ButtonState.Released && prevMouse.LeftButton == ButtonState.Pressed;
        var rightPressed = mouse.RightButton == ButtonState.Pressed && prevMouse.RightButton == ButtonState.Released;
        var wheelDelta = mouse.ScrollWheelValue - prevMouse.ScrollWheelValue;
        var mp = mouse.Position;

        // 1. Scroll com a rodinha do mouse sobre janelas roláveis (Atributos / Inventário) ou pilha da sidebar
        if (wheelDelta != 0)
        {
            var step = wheelDelta > 0 ? -1 : 1;
            var hitWin = FindTopWindowAt(mp, dockTopY);
            if (hitWin is not null && !hitWin.IsMinimized && hitWin.Kind is TibiaHudWindowKind.Attributes or TibiaHudWindowKind.Inventory)
            {
                var maxScroll = ComputeMaxWindowScroll(hitWin, hud);
                if (maxScroll > 0)
                {
                    hitWin.ScrollOffset = Math.Clamp(hitWin.ScrollOffset + step, 0, maxScroll);
                    return new SidebarWindowActionResult(true);
                }
            }
            if (mp.X >= sideX && mp.Y >= dockTopY)
            {
                _dockScrollPx = Math.Max(0, _dockScrollPx + (step * 34));
                LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH);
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
                    if (mp.X >= sideX - 24 && mp.Y >= dockTopY - 24)
                    {
                        win.IsDocked = true;
                        ReorderDockedWindowByY(win, mp.Y);
                    }
                }
                _activeDragWindowId = 0;
                _activeDragMode = 0;
                LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH);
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

            LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH);
            return new SidebarWindowActionResult(true);
        }

        if (!leftPressed && !rightPressed)
            return new SidebarWindowActionResult(false);

        // 2B. Se o menu de contexto (botão direito na área das abas) estiver aberto, processa clique nele ou fecha!
        if (_contextMenuOpen)
        {
            if (leftPressed && _contextMenuBounds.Contains(mp))
            {
                for (var i = 0; i < ContextMenuOptions.Length; i++)
                {
                    if (_contextMenuOptionRects[i].Contains(mp))
                    {
                        SpawnWindow(ContextMenuOptions[i].Kind, docked: true);
                        _contextMenuOpen = false;
                        LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH);
                        return new SidebarWindowActionResult(true);
                    }
                }
            }
            if (rightPressed && mp.X >= sideX && mp.Y >= dockTopY)
            {
                OpenContextMenuAt(mp, viewportW, viewportH);
                return new SidebarWindowActionResult(true);
            }
            _contextMenuOpen = false;
            if (_contextMenuBounds.Contains(mp))
                return new SidebarWindowActionResult(true);
        }

        var target = FindTopWindowAt(mp, dockTopY);
        if (target is null)
        {
            // Botão direito em espaço vazio na área das abas -> abre menu de criar janelas!
            if (rightPressed && mp.X >= sideX && mp.Y >= dockTopY)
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
        if (rightPressed && mp.X >= sideX && mp.Y >= dockTopY)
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
        int draggedBackpackSlotIndex)
    {
        LayoutWindows(sideX, sidebarWidth, dockTopY, viewportW, viewportH);
        var dockClip = new Rectangle(sideX, dockTopY, sidebarWidth, Math.Max(1, viewportH - dockTopY));

        foreach (var win in _windows)
        {
            if (!win.IsDocked) continue;
            if (win.LastRenderedBounds.Bottom < dockTopY || win.LastRenderedBounds.Y > viewportH)
                continue;
            DrawSingleWindow(sb, font, sprites, hud, mouse, win, dockClip, highlightInventoryDropTarget, draggedBackpackSlotIndex);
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
        int draggedBackpackSlotIndex)
    {
        var screenClip = new Rectangle(0, 0, viewportW, viewportH);
        foreach (var win in _windows)
        {
            if (win.IsDocked) continue;
            DrawSingleWindow(sb, font, sprites, hud, mouse, win, screenClip, highlightInventoryDropTarget, draggedBackpackSlotIndex);
        }

        if (_contextMenuOpen)
            DrawContextMenu(sb, font, sprites, mouse);
    }

    public void OpenContextMenuAt(Point mp, int viewportW, int viewportH)
    {
        const int menuW = 206;
        const int headerH = 20;
        const int optH = 24;
        var menuH = headerH + (ContextMenuOptions.Length * optH) + 8;
        var mx = Math.Clamp(mp.X, 6, Math.Max(6, viewportW - menuW - 6));
        var my = Math.Clamp(mp.Y, 6, Math.Max(6, viewportH - menuH - 6));
        _contextMenuBounds = new Rectangle(mx, my, menuW, menuH);
        for (var i = 0; i < ContextMenuOptions.Length; i++)
            _contextMenuOptionRects[i] = new Rectangle(mx + 4, my + headerH + 3 + (i * optH), menuW - 8, optH - 2);
        _contextMenuOpen = true;
    }

    private void DrawContextMenu(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, MouseState mouse)
    {
        TibiaUiTheme.DrawRaisedPanel(sb, sprites, _contextMenuBounds, new Color(48, 50, 56));
        sb.Draw(sprites.WhitePixel, new Rectangle(_contextMenuBounds.X + 2, _contextMenuBounds.Y + 2, _contextMenuBounds.Width - 4, 18), TibiaUiTheme.TitleBarBg);
        font.DrawOutlined(sb, "Criar Nova Aba", _contextMenuBounds.X + 8, _contextMenuBounds.Y + 5, TibiaUiTheme.TextGold, scale: 1);

        for (var i = 0; i < ContextMenuOptions.Length; i++)
        {
            var r = _contextMenuOptionRects[i];
            var hover = r.Contains(mouse.Position);
            sb.Draw(sprites.WhitePixel, r, hover ? new Color(76, 92, 118) : new Color(36, 38, 44));
            if (hover)
                TibiaUiTheme.DrawInnerOutline(sb, sprites, r, TibiaUiTheme.TextGold);
            font.DrawOutlined(sb, ContextMenuOptions[i].Label, r.X + 8, r.Y + 5, hover ? Color.White : TibiaUiTheme.TextPrimary, scale: 1);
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
        int draggedBackpackSlotIndex)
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
            TibiaHudWindowKind.Equipment => $"Equipamentos{suffix}",
            TibiaHudWindowKind.Attributes => $"Atributos{suffix}",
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
            case TibiaHudWindowKind.Equipment:
                DrawEquipmentContent(sb, font, sprites, hud, mouse, win);
                break;
            case TibiaHudWindowKind.Attributes:
                DrawLiveAttributesContent(sb, font, sprites, hud, win);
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

        // Coluna fixa de valores calculada sobre todos os 24 atributos para alinhamento perfeito em tabela sem divisórias (sem tremer ao rolar!)
        var maxLabelW = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            var lw = font.MeasureWidth(GetShortStatDisplayName((StatAttribute)rows[i].StatCode), 1);
            if (lw > maxLabelW) maxLabelW = lw;
        }
        var valueColX = c.X + 6 + Math.Min(maxLabelW + 12, Math.Max(78, usableW - 110));

        for (var v = 0; v < visibleCount; v++)
        {
            var s = rows[win.ScrollOffset + v];
            var ry = c.Y + 4 + (v * rowH);
            if (v % 2 == 1)
                sb.Draw(sprites.WhitePixel, new Rectangle(c.X + 2, ry - 1, usableW + 4, rowH), new Color(34, 37, 46, 150));

            var label = GetShortStatDisplayName((StatAttribute)s.StatCode);
            var baseStr = FormatLiveStatValue(s.BaseValue, s.UnitKind);
            font.DrawOutlined(sb, label, c.X + 6, ry, new Color(195, 208, 226), scale: 1);

            var rx = valueColX;
            if (s.BuffDelta == 0)
            {
                font.DrawOutlined(sb, baseStr, rx, ry, Color.White, scale: 1);
            }
            else
            {
                // Formato alinhado em coluna (sem divisórias): "120 (+80) = 200" ou "12.0% (-40.0%) = -28.0%" com cor própria!
                font.DrawOutlined(sb, $"{baseStr} ", rx, ry, new Color(215, 220, 230), scale: 1);
                rx += font.MeasureWidth($"{baseStr} ", 1);

                var sign = s.BuffDelta > 0 ? "+" : "-";
                var deltaAbs = FormatLiveStatValue(Math.Abs(s.BuffDelta), s.UnitKind);
                var deltaTxt = $"({sign}{deltaAbs})";
                var deltaCol = s.BuffDelta > 0 ? new Color(95, 245, 145) : new Color(255, 105, 105);
                font.DrawOutlined(sb, deltaTxt, rx, ry, deltaCol, scale: 1);
                rx += font.MeasureWidth(deltaTxt, 1);

                var totStr = $" = {FormatLiveStatValue(s.TotalValue, s.UnitKind)}";
                if (rx + font.MeasureWidth(totStr, 1) <= c.X + usableW + 4)
                    font.DrawOutlined(sb, totStr, rx, ry, TibiaUiTheme.TextGold, scale: 1);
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

    private IEnumerable<TibiaHudWindowInstance> EnumerateHitTestOrder(int dockTopY)
    {
        // Flutuantes de cima para baixo no Z-order
        for (var i = _windows.Count - 1; i >= 0; i--)
            if (!_windows[i].IsDocked)
                yield return _windows[i];

        // Encaixadas na barra lateral (respeitando recorte abaixo do cabeçalho fixo)
        for (var i = _windows.Count - 1; i >= 0; i--)
            if (_windows[i].IsDocked && _windows[i].LastRenderedBounds.Bottom > dockTopY)
                yield return _windows[i];
    }

    private TibiaHudWindowInstance? FindTopWindowAt(Point p, int dockTopY)
    {
        foreach (var w in EnumerateHitTestOrder(dockTopY))
        {
            if (w.IsDocked && p.Y < dockTopY)
                continue;
            if (w.LastRenderedBounds.Contains(p))
                return w;
        }
        return null;
    }

    private int ComputeMaxWindowScroll(TibiaHudWindowInstance win, TibiaClientHudState hud)
    {
        if (win.Kind == TibiaHudWindowKind.Attributes)
        {
            var visible = Math.Max(1, (win.ContentRect.Height - 6) / 17);
            return Math.Max(0, hud.LiveStats.Count - visible);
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
