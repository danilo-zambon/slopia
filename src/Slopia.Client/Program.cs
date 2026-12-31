using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Client.Network;
using Slopia.Client.Services;
using Slopia.Client.Sprites;
using Slopia.Client.UI;
using Slopia.Client.Vfx;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;
using Slopia.Simulation.WorldGen;

namespace Slopia.Client;

public sealed class SlopiaRealtimeGame : Game
{
    private enum WindowDisplayMode
    {
        MaximizedWindow,
        BorderlessWindow,
        Fullscreen
    }

    private enum UiFontSizePreset : byte
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    private enum DragSourceKind : byte
    {
        None = 0,
        InventoryItem = 1,
        GroundItem = 2
    }

    private const int BackpackCols = 10;
    private const int BackpackRows = 6;
    private const int BackpackSlotCount = BackpackCols * BackpackRows; // 60 slots
    private const int BackpackOriginY = 590;
    private const int BackpackCellStepX = 38;
    private const int BackpackCellStepY = 42;
    private const int BackpackCellW = 35;
    private const int BackpackCellH = 39;

    private const int SwMaximize = 3;
    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    private const int BaseTilePx = 32;
    private const int IntegerZoom = 2;
    private const int TilePx = BaseTilePx * IntegerZoom; // 64px (ampliação inteira 2× de 32×32, sem suavização)
    private const int DefaultViewCols = 15;
    private const int DefaultViewRows = 11;
    private const int HotbarHeight = 66;
    private const int ChatConsoleHeight = 154;
    private const int SidebarWidth = 404;
    private const int DefaultWindowWidth = (DefaultViewCols * TilePx) + SidebarWidth;
    private const int DefaultWindowHeight = (DefaultViewRows * TilePx) + HotbarHeight + ChatConsoleHeight;

    private int ViewportW => Math.Max(640, GraphicsDevice.Viewport.Width);
    private int ViewportH => Math.Max(480, GraphicsDevice.Viewport.Height);
    private int CurrentMapWidth => Math.Max(TilePx * 6, ViewportW - SidebarWidth);
    private int CurrentMapHeight => Math.Max(TilePx * 5, ViewportH - HotbarHeight - ChatConsoleHeight);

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

    private readonly GraphicsDeviceManager _graphics;
    private readonly TcpGameClient _net = new();
    private readonly TibiaClientHudState _hud;
    private readonly SkillTreeModalController _skillTreeModal = new();
    private readonly HotbarSlotConfigModalController _hotbarConfigModal = new();
    private readonly AutoCombatModalController _autoCombatModal = new();
    private readonly NpcShopModalController _npcShopModal = new();
    private readonly LoginScreenController _loginScreen = new();
    private SpriteBatch? _sb;
    private TibiaMiniFont? _font;
    private GpuSpriteCache? _sprites;
    private WindowDisplayMode _displayMode = WindowDisplayMode.MaximizedWindow;
    private UiFontSizePreset _fontSizePreset = UiFontSizePreset.Medium;
    private bool _applyingDisplayMode;
    private bool _settingsMenuOpen;
    private bool _displayModeDropdownOpen;
    private bool _fontSizeDropdownOpen;

    private double _nowSec;
    private DragSourceKind _dragKind;
    private string? _dragId;
    private ushort _dragSpriteItemId;
    private int _dragQuantity;
    private int _dragInventorySlotIndex = -1;
    private Point _dragStartMouse;
    private bool _dragActive;

    private KeyboardState _prevKb;
    private MouseState _prevMouse;

    public SlopiaRealtimeGame()
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = DefaultWindowWidth,
            PreferredBackBufferHeight = DefaultWindowHeight,
            HardwareModeSwitch = false,
            IsFullScreen = false,
            SynchronizeWithVerticalRetrace = true
        };
        IsMouseVisible = true;
        IsFixedTimeStep = false; // VSync nativo (60/120/144/165Hz) sem micro-judder de fixed-step
        Window.AllowUserResizing = true;
        Window.Title = "Slopia — MMORPG 2D Tempo Real (Interface Estilo Tibia)";

        if (int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_SIM_RTT_MS"), out var simRtt) && simRtt > 0)
            _net.SimulatedRoundTripLatencyMs = simRtt;

        _hud = new TibiaClientHudState(LoadLocalContentOrEmpty());
    }

    protected override void LoadContent()
    {
        _sb = new SpriteBatch(GraphicsDevice);
        _font = new TibiaMiniFont(GraphicsDevice);
        _sprites = new GpuSpriteCache(GraphicsDevice);
        Window.TextInput += OnWindowTextInput;
        Window.ClientSizeChanged += OnClientSizeChanged;
        ApplyDisplayMode(WindowDisplayMode.MaximizedWindow);
    }

    private void OnClientSizeChanged(object? sender, EventArgs e)
    {
        if (_applyingDisplayMode || _graphics.IsFullScreen)
            return;

        var bounds = Window.ClientBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        if (_graphics.PreferredBackBufferWidth == bounds.Width &&
            _graphics.PreferredBackBufferHeight == bounds.Height)
            return;

        _applyingDisplayMode = true;
        try
        {
            _graphics.PreferredBackBufferWidth = bounds.Width;
            _graphics.PreferredBackBufferHeight = bounds.Height;
            _graphics.ApplyChanges();
        }
        finally
        {
            _applyingDisplayMode = false;
        }
    }

    private void ApplyDisplayMode(WindowDisplayMode mode, bool syncToServer = true)
    {
        _displayMode = mode;
        _applyingDisplayMode = true;
        try
        {
            var display = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            switch (mode)
            {
                case WindowDisplayMode.Fullscreen:
                    Window.IsBorderless = false;
                    if (OperatingSystem.IsWindows())
                        ShowWindow(Window.Handle, SwRestore);
                    _graphics.HardwareModeSwitch = false;
                    _graphics.PreferredBackBufferWidth = display.Width;
                    _graphics.PreferredBackBufferHeight = display.Height;
                    _graphics.IsFullScreen = true;
                    _graphics.ApplyChanges();
                    break;

                case WindowDisplayMode.BorderlessWindow:
                    _graphics.IsFullScreen = false;
                    _graphics.ApplyChanges();
                    if (OperatingSystem.IsWindows())
                        ShowWindow(Window.Handle, SwRestore);
                    Window.IsBorderless = true;
                    Window.Position = Point.Zero;
                    _graphics.PreferredBackBufferWidth = display.Width;
                    _graphics.PreferredBackBufferHeight = display.Height;
                    _graphics.ApplyChanges();
                    break;

                case WindowDisplayMode.MaximizedWindow:
                default:
                    _graphics.IsFullScreen = false;
                    Window.IsBorderless = false;
                    _graphics.PreferredBackBufferWidth = DefaultWindowWidth;
                    _graphics.PreferredBackBufferHeight = DefaultWindowHeight;
                    _graphics.ApplyChanges();
                    if (OperatingSystem.IsWindows())
                        ShowWindow(Window.Handle, SwMaximize);
                    var bounds = Window.ClientBounds;
                    if (bounds.Width > 0 && bounds.Height > 0 &&
                        (_graphics.PreferredBackBufferWidth != bounds.Width || _graphics.PreferredBackBufferHeight != bounds.Height))
                    {
                        _graphics.PreferredBackBufferWidth = bounds.Width;
                        _graphics.PreferredBackBufferHeight = bounds.Height;
                        _graphics.ApplyChanges();
                    }
                    break;
            }
        }
        finally
        {
            _applyingDisplayMode = false;
        }

        if (syncToServer && _hud.InWorld)
            _ = _net.SendAsync(new UpdateCharacterSettingsIntentPacket((byte)mode, (byte)_fontSizePreset));
    }

    private void ApplyFontSizePreset(UiFontSizePreset preset, bool syncToServer = true)
    {
        _fontSizePreset = preset;
        TibiaMiniFont.FontSizePreset = (byte)preset;
        if (syncToServer && _hud.InWorld)
            _ = _net.SendAsync(new UpdateCharacterSettingsIntentPacket((byte)_displayMode, (byte)preset));
    }

    private void ToggleFullscreen()
    {
        var nextMode = _displayMode == WindowDisplayMode.Fullscreen
            ? WindowDisplayMode.MaximizedWindow
            : WindowDisplayMode.Fullscreen;
        ApplyDisplayMode(nextMode);
    }

    private void OnWindowTextInput(object? sender, TextInputEventArgs e)
    {
        if (_settingsMenuOpen)
            return;

        if (!_hud.InWorld)
        {
            _loginScreen.HandleTextInput(e.Character);
            return;
        }

        if (!_hud.IsTypingChat)
            return;

        if (e.Character == '\b')
        {
            if (_hud.ChatInputBuffer.Length > 0)
                _hud.ChatInputBuffer = _hud.ChatInputBuffer[..^1];
        }
        else if (!char.IsControl(e.Character) && _hud.ChatInputBuffer.Length < 120)
        {
            _hud.ChatInputBuffer += e.Character;
        }
    }

    protected override void Update(GameTime gameTime)
    {
        _nowSec = gameTime.TotalGameTime.TotalSeconds;
        var dt = Math.Min(gameTime.ElapsedGameTime.TotalSeconds, 0.1);

        DrainNetworkPackets();
        _hud.TickAnimations(_nowSec, dt);

        var kb = Keyboard.GetState();
        var mouse = Mouse.GetState();

        // F11 ou Alt+Enter alterna Tela Cheia <-> Janela Maximizada
        var altDown = kb.IsKeyDown(Keys.LeftAlt) || kb.IsKeyDown(Keys.RightAlt);
        if (IsNewKeyPress(kb, Keys.F11) || (altDown && IsNewKeyPress(kb, Keys.Enter)))
        {
            ToggleFullscreen();
        }
        else if (_settingsMenuOpen)
        {
            if (IsNewKeyPress(kb, Keys.Escape))
            {
                _settingsMenuOpen = false;
                _displayModeDropdownOpen = false;
                _fontSizeDropdownOpen = false;
            }
            else
            {
                HandleEscMenuInput(mouse);
            }
        }
        else if (_hud.InWorld && _hotbarConfigModal.IsOpen)
        {
            var hbPkt = _hotbarConfigModal.HandleInput(kb, _prevKb, mouse, _prevMouse, _hud);
            if (hbPkt is not null)
                _ = _net.SendAsync(hbPkt);
        }
        else if (_hud.InWorld && _hud.ActiveNpcShop is not null)
        {
            var shopPkt = _npcShopModal.HandleInput(kb, _prevKb, mouse, _prevMouse, _hud);
            if (shopPkt is not null)
                _ = _net.SendAsync(shopPkt);
        }
        else if (_hud.InWorld && _autoCombatModal.IsOpen)
        {
            var acPkt = _autoCombatModal.HandleInput(kb, _prevKb, mouse, _prevMouse, _hud);
            if (acPkt is not null)
                _ = _net.SendAsync(acPkt);
        }
        else if (_hud.InWorld && _skillTreeModal.IsOpen)
        {
            var treePkt = _skillTreeModal.HandleInput(kb, _prevKb, mouse, _prevMouse, _hud);
            if (treePkt is not null)
                _ = _net.SendAsync(treePkt);
        }
        else if (IsNewKeyPress(kb, Keys.Escape))
        {
            if (_hud.InWorld && _hud.IsTypingChat)
            {
                _hud.ChatInputBuffer = string.Empty;
                _hud.IsTypingChat = false;
            }
            else if (_hud.InWorld && _hud.IsCrosshairArmed)
            {
                _hud.CancelCrosshair();
            }
            else
            {
                _settingsMenuOpen = true;
                _displayModeDropdownOpen = false;
                _fontSizeDropdownOpen = false;
            }
        }
        else if (!_hud.InWorld)
        {
            _loginScreen.UpdateInput(
                kb,
                _prevKb,
                mouse,
                _prevMouse,
                _nowSec,
                _hud.Content,
                ViewportW,
                ViewportH,
                onSubmitAuth: sub => _ = ConnectAndAuthenticateAsync(sub),
                onCreateCharacter: createPkt => _ = _net.SendAsync(createPkt),
                onDeleteCharacter: charId => _ = _net.SendAsync(new DeleteCharacterIntentPacket(charId)),
                onSelectCharacter: charId => _ = _net.SendAsync(new SelectCharacterPacket(charId)),
                onLogout: () => _ = LogoutToLoginScreenAsync("Desconectado da conta."));
        }
        else
        {
            HandleRealtimeGameplayInput(kb, mouse);
        }

        // Atualiza rastreador de hover de 1s sobre skills fora da Skill Tree (Hotbar, Auto-Combat, Config Hotbar)
        // e rastreador de hover sobre itens (Mochila, Paperdoll, Loja de NPC, Hotbar, Chão)
        string? hoveredOutsideSkill = null;
        HoveredItemTooltipTarget? hoveredItem = null;
        if (_hud.InWorld && !_skillTreeModal.IsOpen && !_settingsMenuOpen)
        {
            if (_hotbarConfigModal.IsOpen)
            {
                hoveredOutsideSkill = _hotbarConfigModal.GetHoveredSkillId(mouse);
                hoveredItem = _hotbarConfigModal.GetHoveredItem(mouse);
            }
            else if (_autoCombatModal.IsOpen)
            {
                hoveredOutsideSkill = _autoCombatModal.GetHoveredSkillId(mouse);
            }
            else if (_hud.ActiveNpcShop is not null)
            {
                hoveredItem = _npcShopModal.GetHoveredItem(mouse);
            }
            else if (!_dragActive)
            {
                var sideX = CurrentMapWidth;
                if (mouse.X >= 0 && mouse.X < CurrentMapWidth && mouse.Y >= CurrentMapHeight && mouse.Y < CurrentMapHeight + HotbarHeight)
                {
                    var slotW = (CurrentMapWidth - 16) / 8;
                    var slotIdx = (mouse.X - 8) / Math.Max(1, slotW);
                    if (slotIdx is >= 0 and < 8 && slotIdx < _hud.Hotbar.Count)
                    {
                        var hb = _hud.Hotbar[slotIdx];
                        if (hb.Kind == HotbarSlotKind.Skill)
                            hoveredOutsideSkill = hb.TargetId;
                        else if (hb.Kind == HotbarSlotKind.ItemTemplate && !string.IsNullOrWhiteSpace(hb.TargetId))
                            hoveredItem = new HoveredItemTooltipTarget(hb.TargetId, RolledSkillIds: null, Quantity: 1);
                    }
                }
                else if (mouse.Y is >= 204 and < 318 && mouse.X >= sideX + 12 && mouse.X < sideX + 126)
                {
                    var col = (mouse.X - (sideX + 12)) / 38;
                    var row = (mouse.Y - 204) / 38;
                    if (row is >= 0 and < 3 && col is >= 0 and < 3 && PaperdollGrid[row, col] is { } eqSlot &&
                        _hud.EquippedSlots.TryGetValue(eqSlot, out var eqItem))
                    {
                        hoveredItem = new HoveredItemTooltipTarget(eqItem.TemplateId, eqItem.RolledSkillIds, eqItem.Quantity, IsEquipped: true);
                    }
                }
                else if (TryGetBackpackSlotAt(mouse.X, mouse.Y, sideX, out var bpSlotIdx) &&
                         bpSlotIdx >= 0 && bpSlotIdx < _hud.BackpackItems.Count)
                {
                    var bpItem = _hud.BackpackItems[bpSlotIdx];
                    hoveredItem = new HoveredItemTooltipTarget(bpItem.TemplateId, bpItem.RolledSkillIds, bpItem.Quantity, IsEquipped: false);
                }
                else if (mouse.X >= 0 && mouse.X < CurrentMapWidth && mouse.Y >= 0 && mouse.Y < CurrentMapHeight &&
                         _hud.Entities.TryGetValue(_hud.SelfEntityId, out var selfHoverEnt))
                {
                    var viewColsF = (float)CurrentMapWidth / TilePx;
                    var viewRowsF = (float)CurrentMapHeight / TilePx;
                    var hoverTile = ScreenToWorldTile(mouse.X, mouse.Y, selfHoverEnt, viewColsF, viewRowsF);
                    var gItem = _hud.GroundItems.Values.FirstOrDefault(g => g.Position == hoverTile);
                    if (gItem is not null)
                        hoveredItem = new HoveredItemTooltipTarget(gItem.TemplateId, RolledSkillIds: null, Quantity: gItem.Quantity);
                }
            }
        }
        _hud.UpdateOutsideSkillHover(hoveredOutsideSkill, _nowSec);
        _hud.UpdateItemHover(hoveredItem, _nowSec);

        _prevKb = kb;
        _prevMouse = mouse;
        base.Update(gameTime);
    }

    private async Task ConnectAndAuthenticateAsync(LoginAuthSubmission submission)
    {
        try
        {
            await _net.ConnectAsync(submission.Host, submission.Port);
            await _net.SendAsync(new AuthenticateAccountPacket(
                submission.Login,
                submission.Password,
                _hud.Content.ContentHash,
                RegisterIfMissing: submission.RegisterIfMissing));
        }
        catch (Exception ex)
        {
            _loginScreen.SetError($"Falha de conexao em {submission.Host}:{submission.Port}: {ex.Message}");
        }
    }

    private async Task LogoutToLoginScreenAsync(string message)
    {
        _settingsMenuOpen = false;
        _displayModeDropdownOpen = false;
        _fontSizeDropdownOpen = false;
        _skillTreeModal.Close();
        _hotbarConfigModal.Close();
        _autoCombatModal.Close();
        await _net.DisconnectAsync();
        _hud.ResetSession();
        _loginScreen.ResetToAuthForm(message, isError: false);
    }

    private void DrainNetworkPackets()
    {
        while (_net.TryDequeuePacket(out var pkt) && pkt is not null)
        {
            switch (pkt)
            {
                case AuthResultPacket auth:
                    _loginScreen.HandleAuthResult(auth);
                    break;

                case ContentVersionChangedPacket _:
                    _hud.UpdateContent(LoadLocalContentOrEmpty());
                    break;

                case CharacterSettingsSyncPacket settingsSync:
                    if (Enum.IsDefined((WindowDisplayMode)settingsSync.DisplayMode))
                        ApplyDisplayMode((WindowDisplayMode)settingsSync.DisplayMode, syncToServer: false);
                    if (Enum.IsDefined((UiFontSizePreset)settingsSync.FontSize))
                        ApplyFontSizePreset((UiFontSizePreset)settingsSync.FontSize, syncToServer: false);
                    break;

                default:
                    _hud.ApplyServerPacket(pkt, _nowSec);
                    break;
            }
        }
    }

    private void HandleRealtimeGameplayInput(KeyboardState kb, MouseState mouse)
    {
        // 0. Modo de digitação no Console de Chat
        if (IsNewKeyPress(kb, Keys.Enter))
        {
            if (!_hud.IsTypingChat)
            {
                _hud.IsTypingChat = true;
            }
            else
            {
                var chatPkt = _hud.SubmitChatLine(_hud.ChatInputBuffer);
                _hud.ChatInputBuffer = string.Empty;
                _hud.IsTypingChat = false;
                if (chatPkt is not null)
                    _ = _net.SendAsync(chatPkt);
            }
            return;
        }

        if (_hud.IsTypingChat)
        {
            if (IsNewKeyPress(kb, Keys.Escape))
            {
                _hud.ChatInputBuffer = string.Empty;
                _hud.IsTypingChat = false;
            }
            return;
        }

        // Atalho [K] abre/fecha a janela da Skill Tree; [P] abre aba de Atributos; [O] abre Combate Automático
        if (IsNewKeyPress(kb, Keys.K))
        {
            _skillTreeModal.Toggle(targetTab: 0);
            return;
        }
        if (IsNewKeyPress(kb, Keys.P))
        {
            _skillTreeModal.Toggle(targetTab: 1);
            return;
        }
        if (IsNewKeyPress(kb, Keys.O))
        {
            _autoCombatModal.Toggle();
            return;
        }

        // Sincroniza os limites exatos da área visível da tela para TAB, Shift+TAB e Battle List
        _hud.VisibleViewportHalfCols = Math.Max(4, (int)MathF.Ceiling(((float)CurrentMapWidth / TilePx) * 0.5f));
        _hud.VisibleViewportHalfRows = Math.Max(3, (int)MathF.Ceiling(((float)CurrentMapHeight / TilePx) * 0.5f));

        // Atalho [TAB] / [SHIFT+TAB]: navega apenas pelos inimigos VISÍVEIS na tela (TAB próximo / Shift+TAB anterior)
        if (IsNewKeyPress(kb, Keys.Tab))
        {
            var shiftDown = kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift);
            var nextEnemyId = _hud.SelectNearestNonPlayerEnemyTarget(reverse: shiftDown);
            if (nextEnemyId != 0)
                _ = _net.SendAsync(new SetTargetIntentPacket(nextEnemyId));
        }

        // 1. Movimento 8-direcional com Input Buffering / Pipelining para 150 ms de latência
        GridDirection? desiredDir = null;
        var dx = 0;
        var dy = 0;
        if (kb.IsKeyDown(Keys.W) || kb.IsKeyDown(Keys.Up)) dy--;
        if (kb.IsKeyDown(Keys.S) || kb.IsKeyDown(Keys.Down)) dy++;
        if (kb.IsKeyDown(Keys.A) || kb.IsKeyDown(Keys.Left)) dx--;
        if (kb.IsKeyDown(Keys.D) || kb.IsKeyDown(Keys.Right)) dx++;
        if (kb.IsKeyDown(Keys.Q)) { dx = -1; dy = -1; }
        if (kb.IsKeyDown(Keys.E)) { dx = 1; dy = -1; }
        if (kb.IsKeyDown(Keys.Z)) { dx = -1; dy = 1; }
        if (kb.IsKeyDown(Keys.C)) { dx = 1; dy = 1; }

        if (dx != 0 || dy != 0)
        {
            desiredDir = (dx, dy) switch
            {
                (0, -1) => GridDirection.North,
                (1, 0) => GridDirection.East,
                (0, 1) => GridDirection.South,
                (-1, 0) => GridDirection.West,
                (1, -1) => GridDirection.NorthEast,
                (1, 1) => GridDirection.SouthEast,
                (-1, 1) => GridDirection.SouthWest,
                _ => GridDirection.NorthWest
            };
        }

        var isFreshMovePress =
            IsNewKeyPress(kb, Keys.W) || IsNewKeyPress(kb, Keys.Up) ||
            IsNewKeyPress(kb, Keys.S) || IsNewKeyPress(kb, Keys.Down) ||
            IsNewKeyPress(kb, Keys.A) || IsNewKeyPress(kb, Keys.Left) ||
            IsNewKeyPress(kb, Keys.D) || IsNewKeyPress(kb, Keys.Right) ||
            IsNewKeyPress(kb, Keys.Q) || IsNewKeyPress(kb, Keys.E) ||
            IsNewKeyPress(kb, Keys.Z) || IsNewKeyPress(kb, Keys.C);

        var movePkt = _hud.RequestOrPumpBufferedMove(desiredDir, _nowSec, isFreshMovePress);
        if (movePkt is not null)
            _ = _net.SendAsync(movePkt);

        // 2. Hotkeys personalizadas da Hotbar (padrão F1..F8 + 1..8 / NumPad1..8 quando não remapeado)
        Keys[] numKeys = [Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8];
        Keys[] padKeys = [Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.NumPad7, Keys.NumPad8];
        var explicitlyBoundKeys = new HashSet<Keys>(_hud.Hotbar.Where(h => h.BoundKey != Keys.None).Select(h => h.BoundKey));
        for (var i = 0; i < Math.Min(8, _hud.Hotbar.Count); i++)
        {
            var slot = _hud.Hotbar[i];
            var primaryKey = slot.BoundKey != Keys.None ? slot.BoundKey : TibiaClientHudState.GetDefaultHotbarKey(i);
            var isDefaultFn = primaryKey == TibiaClientHudState.GetDefaultHotbarKey(i);
            var secondaryNumPressed = isDefaultFn &&
                ((!explicitlyBoundKeys.Contains(numKeys[i]) && IsNewKeyPress(kb, numKeys[i])) ||
                 (!explicitlyBoundKeys.Contains(padKeys[i]) && IsNewKeyPress(kb, padKeys[i])));
            if ((primaryKey != Keys.None && IsNewKeyPress(kb, primaryKey)) || secondaryNumPressed)
            {
                var hotPkt = _hud.TriggerHotbarSlot(i, preferCrosshairOnTileItems: false);
                if (hotPkt is not null)
                    _ = _net.SendAsync(hotPkt);
            }
        }

        // 4. Interações de Mouse (incluindo Arrastar e Soltar Inventário <-> Chão)
        var leftClick = mouse.LeftButton == ButtonState.Pressed && _prevMouse.LeftButton == ButtonState.Released;
        var leftReleased = mouse.LeftButton == ButtonState.Released && _prevMouse.LeftButton == ButtonState.Pressed;
        var rightClick = mouse.RightButton == ButtonState.Pressed && _prevMouse.RightButton == ButtonState.Released;

        var mapW = CurrentMapWidth;
        var mapH = CurrentMapHeight;
        var viewColsF = mapW / (float)TilePx;
        var viewRowsF = mapH / (float)TilePx;
        var self = _hud.Entities.GetValueOrDefault(_hud.SelfEntityId);
        var sideXForDrag = mapW;

        // 4.0 Atualização de Arrastar e Soltar (Inventário <-> Chão)
        if (_dragKind != DragSourceKind.None)
        {
            if (mouse.LeftButton == ButtonState.Pressed)
            {
                if (!_dragActive &&
                    (Math.Abs(mouse.X - _dragStartMouse.X) >= 6 || Math.Abs(mouse.Y - _dragStartMouse.Y) >= 6))
                {
                    _dragActive = true;
                }
                return;
            }

            if (leftReleased)
            {
                var dragKind = _dragKind;
                var dragId = _dragId;
                var wasDragged = _dragActive;
                var slotIndex = _dragInventorySlotIndex;
                ClearItemDragState();

                if (wasDragged && !string.IsNullOrWhiteSpace(dragId))
                {
                    if (dragKind == DragSourceKind.InventoryItem &&
                        self is not null &&
                        mouse.X >= 0 && mouse.X < mapW && mouse.Y >= 0 && mouse.Y < mapH)
                    {
                        var dropTile = ScreenToWorldTile(mouse.X, mouse.Y, self, viewColsF, viewRowsF);
                        _ = _net.SendAsync(new DropItemToGroundIntentPacket(dragId, dropTile));
                    }
                    else if (dragKind == DragSourceKind.GroundItem &&
                             mouse.X >= sideXForDrag && mouse.Y >= 560)
                    {
                        _ = _net.SendAsync(new PickupGroundItemIntentPacket(dragId));
                    }
                    return;
                }

                // Clique curto sem arrastar no inventário -> mantém comportamento normal (equipar / usar)
                if (!wasDragged && dragKind == DragSourceKind.InventoryItem &&
                    slotIndex >= 0 && slotIndex < _hud.BackpackItems.Count)
                {
                    TriggerBackpackSlotInteraction(_hud.BackpackItems[slotIndex], rightClick: false);
                }
                return;
            }

            ClearItemDragState();
        }

        if (!leftClick && !rightClick)
            return;

        // 4A. Clique no Mapa
        if (self is not null && mouse.X >= 0 && mouse.X < mapW && mouse.Y >= 0 && mouse.Y < mapH)
        {
            var clickedTile = ScreenToWorldTile(mouse.X, mouse.Y, self, viewColsF, viewRowsF);

            var clickedActor = _hud.Entities.Values.FirstOrDefault(e =>
                e.LogicalPos.Z == self.LogicalPos.Z &&
                clickedTile.X >= e.LogicalPos.X && clickedTile.X < e.LogicalPos.X + e.FootprintW &&
                clickedTile.Y >= e.LogicalPos.Y && clickedTile.Y < e.LogicalPos.Y + e.FootprintH);

            if (leftClick && _hud.IsCrosshairArmed)
            {
                var crossPkt = _hud.ResolveArmedCrosshairClick(clickedTile, clickedActor?.EntityId);
                if (crossPkt is not null)
                    _ = _net.SendAsync(crossPkt);
                return;
            }

            if (rightClick && _hud.IsCrosshairArmed)
            {
                _hud.CancelCrosshair();
                return;
            }

            // Clique em NPC Comerciante ou em sua Bancada de Comércio -> abre a loja da categoria!
            var clickedStall = WorldZonesAndTradeLayout.FindStallAtTile(clickedTile);
            if (clickedStall is not null)
            {
                _ = _net.SendAsync(new NpcShopActionIntentPacket(clickedStall.NpcId, ActionKind: 0, string.Empty, 0));
                return;
            }

            // Clique em corpo físico adjacente no chão -> saqueia!
            var clickedCorpse = _hud.Corpses.Values.FirstOrDefault(c =>
                c.Position == clickedTile && c.Position.ChebyshevDistance2D(self.LogicalPos) <= 1);
            if (clickedCorpse is not null && (leftClick || (rightClick && clickedActor is null)))
            {
                _ = _net.SendAsync(new LootCorpseIntentPacket(clickedCorpse.CorpseId));
                return;
            }

            // Item solto no chão: clicar e arrastar com botão esquerdo para a mochila pega o item (ou clique direito rápido se sem ator)
            var clickedGroundItem = _hud.GroundItems.Values.LastOrDefault(g => g.Position == clickedTile);
            if (clickedGroundItem is not null)
            {
                if (leftClick)
                {
                    _dragKind = DragSourceKind.GroundItem;
                    _dragId = clickedGroundItem.GroundItemId;
                    _dragSpriteItemId = clickedGroundItem.SpriteItemId;
                    _dragQuantity = clickedGroundItem.Quantity;
                    _dragInventorySlotIndex = -1;
                    _dragStartMouse = new Point(mouse.X, mouse.Y);
                    _dragActive = false;
                    return;
                }
                if (rightClick && clickedActor is null && clickedGroundItem.Position.ChebyshevDistance2D(self.LogicalPos) <= 2)
                {
                    _ = _net.SendAsync(new PickupGroundItemIntentPacket(clickedGroundItem.GroundItemId));
                    return;
                }
            }

            if (rightClick)
            {
                if (clickedActor is null &&
                    _hud.TryLookupClientRichCell(clickedTile.X, clickedTile.Y, clickedTile.Z, out var interactCell) &&
                    TibiaClientHudState.IsInteractiveWorldCell(interactCell))
                {
                    _ = _net.SendAsync(new InteractWorldTileIntentPacket(clickedTile));
                    return;
                }

                var isOwnSummon = clickedActor is not null && clickedActor.OwnerEntityId == _hud.SelfEntityId;
                var nextTarget = clickedActor is not null && !isOwnSummon && clickedActor.EntityId != _hud.SelfEntityId && clickedActor.EntityId != _hud.LockedTargetId
                    ? clickedActor.EntityId
                    : 0UL;
                _hud.LockedTargetId = nextTarget;
                _ = _net.SendAsync(new SetTargetIntentPacket(nextTarget));
            }
            return;
        }

        // 4B. Clique na Hotbar (1..8): Esquerdo = Usar | Direito = Configurar Skill/Item e Atalho
        if ((leftClick || rightClick) && mouse.X >= 0 && mouse.X < mapW && mouse.Y >= mapH && mouse.Y < mapH + HotbarHeight)
        {
            var slotW = (mapW - 16) / 8;
            var slotIdx = (mouse.X - 8) / Math.Max(1, slotW);
            if (slotIdx is >= 0 and < 8)
            {
                if (rightClick)
                {
                    _hotbarConfigModal.Open(slotIdx);
                }
                else
                {
                    var pkt = _hud.TriggerHotbarSlot(slotIdx, preferCrosshairOnTileItems: true);
                    if (pkt is not null)
                        _ = _net.SendAsync(pkt);
                }
            }
            return;
        }

        // 4C. Clique nas Abas ou Caixa de Chat
        if (leftClick && mouse.X >= 0 && mouse.X < mapW && mouse.Y >= mapH + HotbarHeight)
        {
            var chatTop = mapH + HotbarHeight;
            if (mouse.Y <= chatTop + 28)
            {
                var tabIdx = (mouse.X - 8) / 122;
                if (tabIdx is >= 0 and <= 2)
                    _hud.ActiveChatTab = (byte)tabIdx;
            }
            else if (mouse.Y >= chatTop + ChatConsoleHeight - 30)
            {
                _hud.IsTypingChat = true;
            }
            return;
        }

        // 4D. Clique na Coluna Lateral Direita Estilo Tibia
        if (mouse.X >= mapW)
            HandleSidebarMouseClick(mouse, leftClick, rightClick, mapW);
    }

    private void HandleSidebarMouseClick(MouseState mouse, bool leftClick, bool rightClick, int sideX)
    {
        // 0. Botões de Skill Tree [K] e Atributos [P]
        if (leftClick && GetSkillTreeBtnRect(sideX).Contains(mouse.X, mouse.Y))
        {
            _skillTreeModal.Toggle(targetTab: 0);
            return;
        }
        if (leftClick && GetAttributesBtnRect(sideX).Contains(mouse.X, mouse.Y))
        {
            _skillTreeModal.Toggle(targetTab: 1);
            return;
        }

        // 0B. Botão único centralizado da Central de Automático [O] (y = 322..348)
        if (leftClick && GetAutoConfigBtnRect(sideX).Contains(mouse.X, mouse.Y))
        {
            _autoCombatModal.Toggle();
            return;
        }

        // 1. Grade 3x3 de Equipamentos (y = 204..318, x = sideX + 12 .. sideX + 126) -> Desequipar
        if ((leftClick || rightClick) && mouse.Y is >= 204 and < 318 && mouse.X >= sideX + 12 && mouse.X < sideX + 126)
        {
            var col = (mouse.X - (sideX + 12)) / 38;
            var row = (mouse.Y - 204) / 38;
            if (row is >= 0 and < 3 && col is >= 0 and < 3 && PaperdollGrid[row, col] is { } slot &&
                _hud.EquippedSlots.TryGetValue(slot, out var eqItem))
            {
                _ = _net.SendAsync(new EquipItemIntentPacket(eqItem.InstanceId, Equip: false));
            }
            return;
        }

        // 2. Botões de Postura (Offensive/Balanced/Defensive) e Perseguição (Stand/Chase) ao lado do Paperdoll
        if (leftClick)
        {
            FightStance[] stanceModes = [FightStance.Offensive, FightStance.Balanced, FightStance.Defensive];
            for (var i = 0; i < stanceModes.Length; i++)
            {
                if (GetStanceButtonRect(sideX, i).Contains(mouse.X, mouse.Y))
                {
                    _ = _net.SendAsync(new SetCombatModesIntentPacket(stanceModes[i], _hud.Chase));
                    return;
                }
            }

            ChaseMode[] chaseModes = [ChaseMode.Stand, ChaseMode.Chase];
            for (var i = 0; i < chaseModes.Length; i++)
            {
                if (GetChaseButtonRect(sideX, i).Contains(mouse.X, mouse.Y))
                {
                    _ = _net.SendAsync(new SetCombatModesIntentPacket(_hud.Stance, chaseModes[i]));
                    return;
                }
            }
        }

        // 3. Battle List (y = 374..556) -> Target Lock ou disparo direto com Crosshair armado!
        if (leftClick && mouse.Y is >= 374 and < 556 && mouse.X >= sideX + 12 && mouse.X <= sideX + SidebarWidth - 12)
        {
            var battleList = _hud.GetBattleListEntities();
            var idx = (mouse.Y - 374) / 26;
            if (idx >= 0 && idx < Math.Min(7, battleList.Count))
            {
                var chosen = battleList[idx];
                if (chosen.OwnerEntityId == _hud.SelfEntityId)
                    return;
                if (_hud.IsCrosshairArmed)
                {
                    var crossPkt = _hud.ResolveArmedCrosshairClick(chosen.LogicalPos, chosen.EntityId);
                    if (crossPkt is not null)
                        _ = _net.SendAsync(crossPkt);
                }
                else
                {
                    _hud.LockedTargetId = _hud.LockedTargetId == chosen.EntityId ? 0UL : chosen.EntityId;
                    _ = _net.SendAsync(new SetTargetIntentPacket(_hud.LockedTargetId));
                }
            }
            return;
        }

        // 4. Botão Rápido de Saquear Corpo Adjacente (y = 562..588)
        if (leftClick && mouse.Y is >= 562 and < 588 && mouse.X >= sideX + 218 && mouse.X <= sideX + SidebarWidth - 12)
        {
            var corpse = _hud.FindNearestLootableCorpse();
            if (corpse is not null)
                _ = _net.SendAsync(new LootCorpseIntentPacket(corpse.CorpseId));
            return;
        }

        // 5. Grade da Mochila / Inventário (8x5 = 40 slots; esquerdo inicia arraste para o chão ou clica p/ usar/equipar)
        if ((leftClick || rightClick) && TryGetBackpackSlotAt(mouse.X, mouse.Y, sideX, out var itemIdx))
        {
            if (itemIdx >= 0 && itemIdx < _hud.BackpackItems.Count)
            {
                var item = _hud.BackpackItems[itemIdx];
                if (leftClick)
                {
                    var sprId = _hud.Content.Items.TryGetValue(item.TemplateId, out var tmpl) ? tmpl.SpriteItemId : (ushort)2886;
                    _dragKind = DragSourceKind.InventoryItem;
                    _dragId = item.InstanceId;
                    _dragSpriteItemId = sprId;
                    _dragQuantity = item.Quantity;
                    _dragInventorySlotIndex = itemIdx;
                    _dragStartMouse = new Point(mouse.X, mouse.Y);
                    _dragActive = false;
                }
                else
                {
                    TriggerBackpackSlotInteraction(item, rightClick: true);
                }
            }
        }
    }

    private void ClearItemDragState()
    {
        _dragKind = DragSourceKind.None;
        _dragId = null;
        _dragSpriteItemId = 0;
        _dragQuantity = 0;
        _dragInventorySlotIndex = -1;
        _dragActive = false;
    }

    private static TileCoord ScreenToWorldTile(int screenX, int screenY, ClientEntityView self, float viewColsF, float viewRowsF)
    {
        var camX = self.RenderPos.X - (viewColsF * 0.5f) + 0.5f;
        var camY = self.RenderPos.Y - (viewRowsF * 0.5f) + 0.5f;
        return new TileCoord(
            (int)MathF.Floor(camX + ((float)screenX / TilePx)),
            (int)MathF.Floor(camY + ((float)screenY / TilePx)),
            self.LogicalPos.Z);
    }

    private static bool TryGetBackpackSlotAt(int mouseX, int mouseY, int sideX, out int slotIndex)
    {
        var startX = sideX + 14;
        var relX = mouseX - startX;
        var relY = mouseY - BackpackOriginY;
        if (relX < 0 || relY < 0)
        {
            slotIndex = -1;
            return false;
        }
        var col = relX / BackpackCellStepX;
        var row = relY / BackpackCellStepY;
        if (col is >= 0 and < BackpackCols && row is >= 0 and < BackpackRows &&
            (relX % BackpackCellStepX) < BackpackCellW &&
            (relY % BackpackCellStepY) < BackpackCellH)
        {
            slotIndex = (row * BackpackCols) + col;
            return true;
        }
        slotIndex = -1;
        return false;
    }

    private void TriggerBackpackSlotInteraction(InventoryItemWireEntry item, bool rightClick)
    {
        if (!_hud.Content.Items.TryGetValue(item.TemplateId, out var tmpl))
            return;

        if (tmpl.Slot != EquipmentSlotKind.Consumable)
        {
            _ = _net.SendAsync(new EquipItemIntentPacket(item.InstanceId, Equip: true));
        }
        else if (tmpl.UsageTarget == ItemUsageTargetKind.Self)
        {
            _ = _net.SendAsync(new UseItemIntentPacket(item.InstanceId, _hud.SelfEntityId, null));
        }
        else if (rightClick && _hud.LockedTargetId != 0 && _hud.Entities.TryGetValue(_hud.LockedTargetId, out var lockedEnt))
        {
            _ = _net.SendAsync(new UseItemIntentPacket(item.InstanceId, _hud.LockedTargetId, lockedEnt.LogicalPos));
        }
        else
        {
            _hud.ArmCrosshairForItem(item.InstanceId);
        }
    }

    protected override void Draw(GameTime gameTime)
    {
        if (_sb is null || _font is null || _sprites is null)
            return;

        // Renderiza diretamente no backbuffer inteiro (100% sem tarjas pretas em qualquer resolução)
        GraphicsDevice.Clear(new Color(18, 20, 26));

        _sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

        if (!_hud.InWorld)
        {
            _loginScreen.Draw(_sb, _font, _sprites, _hud.Content, ViewportW, ViewportH);
        }
        else
        {
            DrawWorldViewport(_sb, _font, _sprites);
            DrawHotbarStrip(_sb, _font, _sprites);
            DrawChatAndServerLogConsole(_sb, _font, _sprites);
            DrawTibiaRightSidebar(_sb, _font, _sprites);
            DrawRedScreenAlertBanner(_sb, _font, _sprites);
            DrawDraggedItemGhost(_sb, _font, _sprites);

            if (_skillTreeModal.IsOpen)
                _skillTreeModal.Draw(_sb, _font, _sprites, _hud, ViewportW, ViewportH, _nowSec);
            if (_autoCombatModal.IsOpen)
                _autoCombatModal.Draw(_sb, _font, _sprites, _hud, ViewportW, ViewportH);
            if (_hotbarConfigModal.IsOpen)
                _hotbarConfigModal.Draw(_sb, _font, _sprites, _hud, ViewportW, ViewportH);
            if (_hud.ActiveNpcShop is not null)
                _npcShopModal.Draw(_sb, _font, _sprites, _hud, ViewportW, ViewportH);

            if (!_skillTreeModal.IsOpen && !_settingsMenuOpen && !string.IsNullOrEmpty(_hud.ActiveOutsideSkillTooltipId))
            {
                SkillTreePresentationHelper.DrawSkillHoverTooltip(
                    _sb, _font, _sprites, _hud, _hud.ActiveOutsideSkillTooltipId, Mouse.GetState().Position, ViewportW, ViewportH);
            }
            else if (!_skillTreeModal.IsOpen && !_settingsMenuOpen && _hud.ActiveItemTooltipTarget is { } activeItemTip)
            {
                ItemTooltipHelper.DrawItemHoverTooltip(
                    _sb, _font, _sprites, _hud, activeItemTip, Mouse.GetState().Position, ViewportW, ViewportH);
            }
        }

        if (_settingsMenuOpen)
            DrawEscSettingsMenu(_sb, _font, _sprites);

        _sb.End();

        base.Draw(gameTime);
    }

    private static Rectangle GetSkillTreeBtnRect(int sideX) => new(sideX + 134, 102, 126, 26);
    private static Rectangle GetAttributesBtnRect(int sideX) => new(sideX + 264, 102, 128, 26);
    private static Rectangle GetAutoConfigBtnRect(int sideX) => new(sideX + 12, 322, SidebarWidth - 24, 26);

    private static Rectangle GetStanceButtonRect(int sideX, int index) =>
        new(sideX + 136, 204 + (index * 38), 124, 34);

    private static Rectangle GetChaseButtonRect(int sideX, int index) =>
        new(sideX + 266, 204 + (index * 57), 126, 53);

    private readonly record struct EscMenuLayout(
        Rectangle Panel,
        Rectangle DisplayModeSelector,
        Rectangle[] DisplayModeDropdownOptions,
        Rectangle FontSizeSelector,
        Rectangle[] FontSizeDropdownOptions,
        Rectangle ContinueButton,
        Rectangle? LogoutButton,
        Rectangle ExitButton);

    private EscMenuLayout ComputeEscMenuLayout()
    {
        const int panelW = 480;
        var hasLogout = _hud.InWorld;
        var panelH = hasLogout ? 430 : 376;
        var px = (ViewportW - panelW) / 2;
        var py = (ViewportH - panelH) / 2;
        var panelRect = new Rectangle(px, py, panelW, panelH);

        const int btnW = 416;
        const int btnH = 44;
        const int gap = 12;
        const int optH = 38;
        var bx = px + ((panelW - btnW) / 2);

        var selectorRect = new Rectangle(bx, py + 88, btnW, btnH);
        Rectangle[] dropdownOpts =
        [
            new Rectangle(bx, selectorRect.Bottom + 2, btnW, optH),
            new Rectangle(bx, selectorRect.Bottom + 2 + optH, btnW, optH),
            new Rectangle(bx, selectorRect.Bottom + 2 + (optH * 2), btnW, optH)
        ];

        var fontSelectorRect = new Rectangle(bx, selectorRect.Bottom + 32, btnW, btnH);
        Rectangle[] fontDropdownOpts =
        [
            new Rectangle(bx, fontSelectorRect.Bottom + 2, btnW, optH),
            new Rectangle(bx, fontSelectorRect.Bottom + 2 + optH, btnW, optH),
            new Rectangle(bx, fontSelectorRect.Bottom + 2 + (optH * 2), btnW, optH)
        ];

        var nextY = fontSelectorRect.Bottom + gap + 14;
        var continueBtn = new Rectangle(bx, nextY, btnW, btnH);
        nextY += btnH + gap;

        Rectangle? logoutBtn = null;
        if (hasLogout)
        {
            logoutBtn = new Rectangle(bx, nextY, btnW, btnH);
            nextY += btnH + gap;
        }

        var exitBtn = new Rectangle(bx, nextY, btnW, btnH);
        return new EscMenuLayout(panelRect, selectorRect, dropdownOpts, fontSelectorRect, fontDropdownOpts, continueBtn, logoutBtn, exitBtn);
    }

    private void HandleEscMenuInput(MouseState mouse)
    {
        var leftClick = mouse.LeftButton == ButtonState.Pressed && _prevMouse.LeftButton == ButtonState.Released;
        if (!leftClick)
            return;

        var layout = ComputeEscMenuLayout();
        if (!layout.Panel.Contains(mouse.X, mouse.Y))
        {
            _settingsMenuOpen = false;
            _displayModeDropdownOpen = false;
            _fontSizeDropdownOpen = false;
            return;
        }

        if (_displayModeDropdownOpen)
        {
            WindowDisplayMode[] modes =
            [
                WindowDisplayMode.MaximizedWindow,
                WindowDisplayMode.BorderlessWindow,
                WindowDisplayMode.Fullscreen
            ];
            for (var i = 0; i < layout.DisplayModeDropdownOptions.Length; i++)
            {
                if (layout.DisplayModeDropdownOptions[i].Contains(mouse.X, mouse.Y))
                {
                    ApplyDisplayMode(modes[i]);
                    _displayModeDropdownOpen = false;
                    return;
                }
            }

            _displayModeDropdownOpen = false;
            if (layout.FontSizeSelector.Contains(mouse.X, mouse.Y))
                _fontSizeDropdownOpen = true;
            return;
        }

        if (_fontSizeDropdownOpen)
        {
            UiFontSizePreset[] sizes =
            [
                UiFontSizePreset.Small,
                UiFontSizePreset.Medium,
                UiFontSizePreset.Large
            ];
            for (var i = 0; i < layout.FontSizeDropdownOptions.Length; i++)
            {
                if (layout.FontSizeDropdownOptions[i].Contains(mouse.X, mouse.Y))
                {
                    ApplyFontSizePreset(sizes[i]);
                    _fontSizeDropdownOpen = false;
                    return;
                }
            }

            _fontSizeDropdownOpen = false;
            if (layout.DisplayModeSelector.Contains(mouse.X, mouse.Y))
                _displayModeDropdownOpen = true;
            return;
        }

        if (layout.DisplayModeSelector.Contains(mouse.X, mouse.Y))
        {
            _displayModeDropdownOpen = true;
            _fontSizeDropdownOpen = false;
            return;
        }

        if (layout.FontSizeSelector.Contains(mouse.X, mouse.Y))
        {
            _fontSizeDropdownOpen = true;
            _displayModeDropdownOpen = false;
            return;
        }

        if (layout.ContinueButton.Contains(mouse.X, mouse.Y))
        {
            _settingsMenuOpen = false;
            _displayModeDropdownOpen = false;
            _fontSizeDropdownOpen = false;
            return;
        }

        if (layout.LogoutButton is { } logoutRect && logoutRect.Contains(mouse.X, mouse.Y))
        {
            _ = LogoutToLoginScreenAsync("Dados salvos. Voce voltou para a tela de login.");
            return;
        }

        if (layout.ExitButton.Contains(mouse.X, mouse.Y))
            SaveAndExitGame();
    }

    private void SaveAndExitGame()
    {
        try
        {
            if (_hud.InWorld && _net.IsConnected)
            {
                _net.SendAsync(new UpdateCharacterSettingsIntentPacket((byte)_displayMode, (byte)_fontSizePreset))
                    .Wait(TimeSpan.FromMilliseconds(300));
            }
            if (_net.IsConnected)
            {
                _net.DisconnectAsync().Wait(TimeSpan.FromMilliseconds(500));
            }
        }
        catch
        {
        }
        Exit();
    }

    private static string GetDisplayModeLabel(WindowDisplayMode mode) => mode switch
    {
        WindowDisplayMode.MaximizedWindow => "Janela Maximizada",
        WindowDisplayMode.BorderlessWindow => "Janela Sem Borda",
        _ => "Tela Cheia"
    };

    private static string GetFontSizeLabel(UiFontSizePreset preset) => preset switch
    {
        UiFontSizePreset.Small => "Pequeno",
        UiFontSizePreset.Large => "Grande",
        _ => "Medio (Padrao)"
    };

    private void DrawEscSettingsMenu(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        // Fundo escuro semitransparente cobrindo toda a tela
        sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, ViewportW, ViewportH), new Color(0, 0, 0, 175));

        var layout = ComputeEscMenuLayout();
        var panel = layout.Panel;
        DrawPanel(sb, sprites, panel.X, panel.Y, panel.Width, panel.Height, new Color(24, 27, 36), new Color(214, 176, 94));

        var title = "CONFIGURACOES";
        var titleW = font.MeasureWidth(title, 2);
        font.DrawOutlined(sb, title, panel.X + ((panel.Width - titleW) / 2), panel.Y + 16, new Color(255, 224, 140), scale: 2);

        var modeLabel = GetDisplayModeLabel(_displayMode);
        var fontLabel = GetFontSizeLabel(_fontSizePreset);
        var subtitle = $"Resolucao: {ViewportW}x{ViewportH}";
        var subW = font.MeasureWidth(subtitle, 1);
        font.DrawOutlined(sb, subtitle, panel.X + ((panel.Width - subW) / 2), panel.Y + 46, new Color(175, 195, 220), scale: 1);

        var mouse = Mouse.GetState();

        // Botões inferiores (desenhados antes dos dropdowns para que os dropdowns fiquem por cima)
        DrawMenuButton(sb, font, sprites, layout.ContinueButton, "Continuar (ESC)", active: false, danger: false, mouse);
        if (layout.LogoutButton is { } logoutRect)
            DrawMenuButton(sb, font, sprites, logoutRect, "Voltar ao Login (Salvar)", active: false, danger: false, mouse);
        DrawMenuButton(sb, font, sprites, layout.ExitButton, "Sair do Jogo", active: false, danger: true, mouse);

        // Seletor 1: Modo de Tela
        DrawDropdownHeader(sb, font, sprites, "MODO DE TELA", modeLabel, layout.DisplayModeSelector, _displayModeDropdownOpen, mouse);

        // Seletor 2: Tamanho da Letra (igual ao de Modo de Tela)
        DrawDropdownHeader(sb, font, sprites, "TAMANHO DA LETRA", fontLabel, layout.FontSizeSelector, _fontSizeDropdownOpen, mouse);

        // Dropdown aberto (desenhado por último para sobrepor os elementos abaixo)
        if (_displayModeDropdownOpen)
        {
            WindowDisplayMode[] modes =
            [
                WindowDisplayMode.MaximizedWindow,
                WindowDisplayMode.BorderlessWindow,
                WindowDisplayMode.Fullscreen
            ];
            for (var i = 0; i < layout.DisplayModeDropdownOptions.Length; i++)
            {
                var optRect = layout.DisplayModeDropdownOptions[i];
                var optMode = modes[i];
                DrawDropdownOption(sb, font, sprites, optRect, GetDisplayModeLabel(optMode), optMode == _displayMode, mouse);
            }
        }
        else if (_fontSizeDropdownOpen)
        {
            UiFontSizePreset[] sizes =
            [
                UiFontSizePreset.Small,
                UiFontSizePreset.Medium,
                UiFontSizePreset.Large
            ];
            for (var i = 0; i < layout.FontSizeDropdownOptions.Length; i++)
            {
                var optRect = layout.FontSizeDropdownOptions[i];
                var optSize = sizes[i];
                DrawDropdownOption(sb, font, sprites, optRect, GetFontSizeLabel(optSize), optSize == _fontSizePreset, mouse);
            }
        }

        var footer = "F11 ou Alt+Enter alterna Tela Cheia rapidamente";
        var footerW = font.MeasureWidth(footer, 1);
        font.DrawOutlined(sb, footer, panel.X + ((panel.Width - footerW) / 2), panel.Bottom - 22, new Color(145, 155, 175), scale: 1);
    }

    private static void DrawDropdownHeader(
        SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, string caption, string currentValue, Rectangle selRect, bool isOpen, MouseState mouse)
    {
        font.DrawOutlined(sb, caption, selRect.X, selRect.Y - 18, new Color(220, 200, 130), scale: 1);
        var selHover = selRect.Contains(mouse.X, mouse.Y);
        DrawPanel(sb, sprites, selRect.X, selRect.Y, selRect.Width, selRect.Height,
            isOpen ? new Color(52, 62, 82) : (selHover ? new Color(50, 56, 74) : new Color(36, 40, 52)),
            isOpen || selHover ? new Color(242, 205, 118) : new Color(120, 128, 148));

        var valH = font.LineHeight(2);
        font.DrawOutlined(sb, currentValue, selRect.X + 14, selRect.Y + Math.Max(6, (selRect.Height - valH) / 2 + 2), new Color(145, 250, 175), scale: 2);

        var arrowBox = new Rectangle(selRect.Right - 42, selRect.Y + 4, 36, selRect.Height - 8);
        DrawPanel(sb, sprites, arrowBox.X, arrowBox.Y, arrowBox.Width, arrowBox.Height, new Color(46, 52, 68), new Color(190, 160, 92));
        var arrowGlyph = isOpen ? "^" : "v";
        var arrowW = font.MeasureWidth(arrowGlyph, 2);
        font.DrawOutlined(sb, arrowGlyph, arrowBox.X + ((arrowBox.Width - arrowW) / 2), arrowBox.Y + Math.Max(4, (arrowBox.Height - valH) / 2 + 2), new Color(255, 226, 140), scale: 2);
    }

    private static void DrawDropdownOption(
        SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle optRect, string label, bool isCurrent, MouseState mouse)
    {
        var optHover = optRect.Contains(mouse.X, mouse.Y);
        var bg = isCurrent
            ? new Color(52, 78, 56)
            : (optHover ? new Color(58, 66, 86) : new Color(28, 32, 44));
        var border = isCurrent
            ? new Color(120, 240, 150)
            : (optHover ? new Color(235, 200, 115) : new Color(105, 112, 132));
        DrawPanel(sb, sprites, optRect.X, optRect.Y, optRect.Width, optRect.Height, bg, border);
        var optText = isCurrent ? $"* {label}" : label;
        var valH = font.LineHeight(2);
        font.DrawOutlined(sb, optText, optRect.X + 14, optRect.Y + Math.Max(4, (optRect.Height - valH) / 2 + 2), isCurrent ? new Color(150, 252, 178) : Color.White, scale: 2);
    }

    private static void DrawMenuButton(
        SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, Rectangle rect, string label, bool active, bool danger, MouseState mouse)
    {
        var hovered = rect.Contains(mouse.X, mouse.Y);
        var bg = danger
            ? (hovered ? new Color(110, 38, 44) : new Color(76, 28, 34))
            : active
                ? new Color(52, 74, 54)
                : (hovered ? new Color(54, 60, 78) : new Color(36, 40, 52));
        var border = danger
            ? new Color(220, 95, 95)
            : active
                ? new Color(110, 235, 145)
                : (hovered ? new Color(235, 200, 115) : new Color(115, 122, 140));

        DrawPanel(sb, sprites, rect.X, rect.Y, rect.Width, rect.Height, bg, border);
        var textW = font.MeasureWidth(label, 2);
        var textColor = active ? new Color(145, 250, 175) : (danger ? new Color(255, 185, 185) : Color.White);
        font.DrawOutlined(sb, label, rect.X + ((rect.Width - textW) / 2), rect.Y + 13, textColor, scale: 2);
    }

    private bool IsClientWallOrDoor(int tx, int ty, sbyte z)
    {
        _hud.TryLookupClientRichCell(tx, ty, z, out var cell);
        return cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor ||
               cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall;
    }

    private bool IsClientBlockingMountain(int tx, int ty, sbyte z)
    {
        _hud.TryLookupClientRichCell(tx, ty, z, out var cell);
        return (cell.SemanticFlags & TileSemanticFlags.MountainMassif) != 0 &&
               !cell.IsInsideStructure &&
               cell.Ground is not (TerrainTileKind.CaveFloor or TerrainTileKind.DungeonFloor or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                   or TerrainTileKind.RampNorth or TerrainTileKind.RampEast or TerrainTileKind.RampSouth or TerrainTileKind.RampWest);
    }

    private TerrainTileKind LookupNonWallOrMountainGround(int tx, int ty, sbyte z, TerrainTileKind fallback)
    {
        if (IsClientBlockingMountain(tx, ty, z))
            return fallback;
        return LookupNonWallGround(tx, ty, z, fallback);
    }

    private TerrainTileKind LookupNonWallGround(int tx, int ty, sbyte z, TerrainTileKind fallback)
    {
        _hud.TryLookupClientRichCell(tx, ty, z, out var cell);
        if (cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor ||
            cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall)
            return fallback;
        if (cell.Ground is TerrainTileKind.StairsDown or TerrainTileKind.StairsUp or TerrainTileKind.TeleportPortal or TerrainTileKind.MagicWall)
            return fallback;
        return cell.Ground == TerrainTileKind.ShopCounter ? TerrainTileKind.TownStone : cell.Ground;
    }

    private TerrainTileKind ResolveClientVisualBaseGround(int tx, int ty, sbyte z, RichTileCell cell)
    {
        var terrain = cell.Ground;
        var isThemedWall = cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall;

        if (terrain == TerrainTileKind.StoneWall || isThemedWall)
        {
            if (z < 0)
                return TerrainTileKind.DungeonFloor;

            // Na projeção oblíqua 45° do Tibia, toda parede fica nas bordas LESTE (Vertical) e/ou SUL (Horizontal) do SQM.
            // Logo, o chão visível sob o SQM da parede SEMPRE corresponde ao lado NOROESTE exposto:
            //   - Parede Vertical (N-S, borda Leste)  -> copia o chão do vizinho OESTE (tx - 1, ty)!
            //   - Parede Horizontal (W-E, borda Sul)  -> copia o chão do vizinho NORTE (tx, ty - 1)!
            //   - Canto SE ou Pilar NW                -> copia o chão do vizinho NOROESTE (tx - 1, ty - 1)!
            // Assim, paredes Norte/Oeste mostram terreno EXTERNO por fora e paredes Sul/Leste mostram piso INTERNO por dentro!
            var hasN = IsClientWallOrDoor(tx, ty - 1, z);
            var hasW = IsClientWallOrDoor(tx - 1, ty, z);
            var fallback = z > 0 ? TerrainTileKind.WoodFloor : TerrainTileKind.Grass;

            if (hasN && !hasW)
                return LookupNonWallGround(tx - 1, ty, z, LookupNonWallGround(tx - 1, ty - 1, z, fallback));
            if (hasW && !hasN)
                return LookupNonWallGround(tx, ty - 1, z, LookupNonWallGround(tx - 1, ty - 1, z, fallback));

            var nw = LookupNonWallGround(tx - 1, ty - 1, z, TerrainTileKind.TreeBlocked);
            if (nw != TerrainTileKind.TreeBlocked) return nw;
            var w = LookupNonWallGround(tx - 1, ty, z, TerrainTileKind.TreeBlocked);
            if (w != TerrainTileKind.TreeBlocked) return w;
            var n = LookupNonWallGround(tx, ty - 1, z, fallback);
            return n;
        }

        if (terrain is TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor)
        {
            if (z < 0)
                return TerrainTileKind.DungeonFloor;
            var isVert = IsClientWallOrDoor(tx, ty - 1, z) || IsClientWallOrDoor(tx, ty + 1, z);
            var fallback = z > 0 ? TerrainTileKind.WoodFloor : TerrainTileKind.TownStone;
            return isVert
                ? LookupNonWallGround(tx - 1, ty, z, fallback)
                : LookupNonWallGround(tx, ty - 1, z, fallback);
        }

        if (IsClientBlockingMountain(tx, ty, z))
        {
            var openN = !IsClientBlockingMountain(tx, ty - 1, z);
            var openW = !IsClientBlockingMountain(tx - 1, ty, z);
            var openE = !IsClientBlockingMountain(tx + 1, ty, z);
            var openS = !IsClientBlockingMountain(tx, ty + 1, z);
            var fb = terrain == TerrainTileKind.VolcanicRock ? TerrainTileKind.VolcanicRock : TerrainTileKind.MountainRock;
            if (openN || openW || openE || openS)
            {
                if (openN)
                {
                    var ng = LookupNonWallOrMountainGround(tx, ty - 1, z, TerrainTileKind.TreeBlocked);
                    if (ng != TerrainTileKind.TreeBlocked) return ng;
                }
                if (openW)
                {
                    var wg = LookupNonWallOrMountainGround(tx - 1, ty, z, TerrainTileKind.TreeBlocked);
                    if (wg != TerrainTileKind.TreeBlocked) return wg;
                }
                if (openS)
                {
                    var sg = LookupNonWallOrMountainGround(tx, ty + 1, z, TerrainTileKind.TreeBlocked);
                    if (sg != TerrainTileKind.TreeBlocked) return sg;
                }
                if (openE)
                {
                    var eg = LookupNonWallOrMountainGround(tx + 1, ty, z, TerrainTileKind.TreeBlocked);
                    if (eg != TerrainTileKind.TreeBlocked) return eg;
                }
                return LookupNonWallOrMountainGround(tx + 1, ty + 1, z, fb);
            }
            return fb;
        }

        if (terrain is TerrainTileKind.StairsDown or TerrainTileKind.StairsUp or TerrainTileKind.TeleportPortal or TerrainTileKind.MagicWall)
        {
            return GpuSpriteCache.ResolveWallBaseFloor(
                z,
                _hud.LookupClientTerrain(tx, ty - 1, z),
                _hud.LookupClientTerrain(tx, ty + 1, z),
                _hud.LookupClientTerrain(tx - 1, ty, z),
                _hud.LookupClientTerrain(tx + 1, ty, z));
        }
        if (terrain == TerrainTileKind.ShopCounter) return TerrainTileKind.TownStone;
        if (terrain == TerrainTileKind.TreeBlocked) return TerrainTileKind.Grass;
        if (WorldCoherenceValidator.IsRamp(terrain)) return TerrainTileKind.MountainRock;
        if (terrain is TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp) return z < 0 ? TerrainTileKind.CaveFloor : TerrainTileKind.Dirt;
        return terrain;
    }

    private void DrawWorldViewport(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        var self = _hud.Entities.GetValueOrDefault(_hud.SelfEntityId);
        if (self is null)
            return;

        var mapW = CurrentMapWidth;
        var mapH = CurrentMapHeight;
        var viewColsF = mapW / (float)TilePx;
        var viewRowsF = mapH / (float)TilePx;
        var shake = _hud.CameraShakeOffsetPx;
        var camLeft = self.RenderPos.X - (viewColsF * 0.5f) + 0.5f + (shake.X / TilePx);
        var camTop = self.RenderPos.Y - (viewRowsF * 0.5f) + 0.5f + (shake.Y / TilePx);
        var camLeftPx = (int)MathF.Round(camLeft * TilePx);
        var camTopPx = (int)MathF.Round(camTop * TilePx);
        var animPhase = (int)(_nowSec * 5.0) & 3;

        var minTileX = (int)MathF.Floor(camLeft) - 1;
        var maxTileX = (int)MathF.Ceiling(camLeft + viewColsF) + 1;
        var minTileY = (int)MathF.Floor(camTop) - 1;
        var maxTileY = (int)MathF.Ceiling(camTop + viewRowsF) + 1;

        // 1A. Piso Base (variações 4×4 não-repetitivas) + Bordas Orgânicas de Autotile (12 peças)
        // Água, bordas de pântano/lava e cachoeiras animam em sincronia global; somente tiles visíveis são processados!
        Span<AutotileOverlayLayer> overlays = stackalloc AutotileOverlayLayer[4];
        var curZ = self.LogicalPos.Z;
        var visibleLights = new List<(int ScreenX, int ScreenY, int RadiusSqm, bool WarmFire)>();
        if (curZ < 0)
            visibleLights.Add(((int)MathF.Round((self.RenderPos.X * TilePx) - camLeftPx + (TilePx * 0.5f)), (int)MathF.Round((self.RenderPos.Y * TilePx) - camTopPx + (TilePx * 0.5f)), 5, true));

        for (var ty = minTileY; ty <= maxTileY; ty++)
        {
            for (var tx = minTileX; tx <= maxTileX; tx++)
            {
                var sx = (tx * TilePx) - camLeftPx;
                var sy = (ty * TilePx) - camTopPx;
                if (sx + TilePx < 0 || sy + TilePx < 0 || sx >= mapW || sy >= mapH)
                    continue;

                _hud.TryLookupClientRichCell(tx, ty, curZ, out var cell);
                var terrain = cell.Ground;
                var baseGround = ResolveClientVisualBaseGround(tx, ty, curZ, cell);
                var groundTex = sprites.GetGroundVariantTexture(baseGround, cell.GroundVariant, animPhase);
                sb.Draw(groundTex, new Rectangle(sx, sy, TilePx, TilePx), Color.White);

                var isBlockingMtn = IsClientBlockingMountain(tx, ty, curZ);
                var isWallOrDoorTile = IsClientWallOrDoor(tx, ty, curZ);
                var ovCount = (isBlockingMtn || isWallOrDoorTile)
                    ? 0
                    : AutotileBorderResolver.ComputeOverlays(
                        curZ,
                        (qx, qy) =>
                        {
                            if (IsClientWallOrDoor(qx, qy, curZ) || IsClientBlockingMountain(qx, qy, curZ))
                                return baseGround;
                            return _hud.LookupClientTerrain(qx, qy, curZ);
                        },
                        tx,
                        ty,
                        overlays);
                for (var oi = 0; oi < ovCount; oi++)
                {
                    var sheet = sprites.GetAutotileSheetTexture(overlays[oi].InvaderTerrain, animPhase);
                    var pieces = overlays[oi].Pieces;
                    for (var pi = 0; pi < WorldTileSupplementSynthesizer.Ordered12Pieces.Length; pi++)
                    {
                        if ((pieces & WorldTileSupplementSynthesizer.Ordered12Pieces[pi]) == 0)
                            continue;
                        sb.Draw(sheet, new Rectangle(sx, sy, TilePx, TilePx), new Rectangle(pi * 32, 0, 32, 32), Color.White);
                    }
                }

                var lightR = (int)cell.LightRadius;
                var isFire = cell.Prop is TilePropKind.CampfireLit or TilePropKind.FlameLamppost or TilePropKind.WallTorch || terrain == TerrainTileKind.Lava;
                if (lightR <= 0 && isFire) lightR = terrain == TerrainTileKind.Lava ? 4 : 5;
                else if (lightR <= 0 && (cell.Prop == TilePropKind.DungeonShortcutPortal || terrain is TerrainTileKind.TeleportPortal or TerrainTileKind.MagicWall)) lightR = terrain == TerrainTileKind.MagicWall ? 3 : 4;
                if (lightR > 0)
                    visibleLights.Add((sx + (TilePx / 2), sy + (TilePx / 2), lightR, isFire));
            }
        }

        // 1B. Estruturas 2.5D, Portas Orientadas, Pilares, Escadas, Rampas e Objetos Causais / Árvores 2×2
        for (var ty = minTileY; ty <= maxTileY; ty++)
        {
            for (var tx = minTileX; tx <= maxTileX; tx++)
            {
                var sx = (tx * TilePx) - camLeftPx;
                var sy = (ty * TilePx) - camTopPx;
                if (sx + (TilePx * 2) < 0 || sy + (TilePx * 2) < 0 || sx - TilePx >= mapW || sy - TilePx >= mapH)
                    continue;

                _hud.TryLookupClientRichCell(tx, ty, curZ, out var cell);
                var terrain = cell.Ground;
                var isThemedWall = cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall;

                if (IsClientBlockingMountain(tx, ty, curZ))
                {
                    // Penhasco 3D real de montanha (cinza 4468..4471 ou vulcânico 1026..1029) — jamais piso plano!
                    var isVolcanic = terrain == TerrainTileKind.VolcanicRock || cell.Biome == BiomeKind.VolcanicLands;
                    var openE = !IsClientBlockingMountain(tx + 1, ty, curZ);
                    var openS = !IsClientBlockingMountain(tx, ty + 1, curZ);
                    var cliffTex = sprites.GetMountainCliffTexture(isVolcanic, openE, openS);
                    var cW = Math.Max(1, cliffTex.Width / 32) * TilePx;
                    var cH = Math.Max(1, cliffTex.Height / 32) * TilePx;
                    sb.Draw(cliffTex, new Rectangle(sx + TilePx - cW, sy + TilePx - cH, cW, cH), Color.White);
                }
                else if (terrain == TerrainTileKind.StoneWall || isThemedWall)
                {
                    var hasN = IsClientWallOrDoor(tx, ty - 1, curZ);
                    var hasS = IsClientWallOrDoor(tx, ty + 1, curZ);
                    var hasW = IsClientWallOrDoor(tx - 1, ty, curZ);
                    var hasE = IsClientWallOrDoor(tx + 1, ty, curZ);

                    var wallProp = isThemedWall ? cell.Prop : TilePropKind.None;
                    var wallTex = (!hasN && !hasS && !hasW && !hasE && wallProp == TilePropKind.None)
                        ? sprites.GetPillarTexture(curZ)
                        : sprites.GetThemedWallTexture(wallProp, GpuSpriteCache.ResolveStoneWallPiece(hasN, hasS, hasW, hasE));
                    var wallW = Math.Max(1, wallTex.Width / 32) * TilePx;
                    var wallH = Math.Max(1, wallTex.Height / 32) * TilePx;
                    sb.Draw(wallTex, new Rectangle(sx + TilePx - wallW, sy + TilePx - wallH, wallW, wallH), Color.White);
                }
                else if (terrain is TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor)
                {
                    var isVert = IsClientWallOrDoor(tx, ty - 1, curZ) || IsClientWallOrDoor(tx, ty + 1, curZ);
                    var doorTex = sprites.GetDoorTexture(terrain == TerrainTileKind.OpenDoor, isVert);
                    var dW = Math.Max(1, doorTex.Width / 32) * TilePx;
                    var dH = Math.Max(1, doorTex.Height / 32) * TilePx;
                    sb.Draw(doorTex, new Rectangle(sx + TilePx - dW, sy + TilePx - dH, dW, dH), Color.White);
                }
                else if (terrain is TerrainTileKind.StairsDown or TerrainTileKind.StairsUp)
                {
                    var floorKind = ResolveClientVisualBaseGround(tx, ty, curZ, cell);
                    var stairsPiece = GpuSpriteCache.ResolveStairsPiece(terrain, curZ, floorKind);
                    var stairTex = sprites.GetStairsTexture(stairsPiece);
                    var stairW = Math.Max(1, stairTex.Width / 32) * TilePx;
                    var stairH = Math.Max(1, stairTex.Height / 32) * TilePx;
                    sb.Draw(stairTex, new Rectangle(sx + TilePx - stairW, sy + TilePx - stairH, stairW, stairH), Color.White);
                }
                else if (WorldCoherenceValidator.IsRamp(terrain))
                {
                    var rTex = sprites.GetRampTexture(terrain);
                    var rW = Math.Max(1, rTex.Width / 32) * TilePx;
                    var rH = Math.Max(1, rTex.Height / 32) * TilePx;
                    sb.Draw(rTex, new Rectangle(sx + TilePx - rW, sy + TilePx - rH, rW, rH), Color.White);
                }
                else if (terrain == TerrainTileKind.TeleportPortal)
                {
                    var pulse = 0.85f + (0.15f * MathF.Sin((float)(_nowSec * 5.0)));
                    var pTex = sprites.GetRawPackItemTexture(1949, animPhase) ?? sprites.GetTerrainTexture(terrain, animPhase);
                    sb.Draw(pTex, new Rectangle(sx, sy, TilePx, TilePx), Color.White * pulse);
                }
                else if (terrain == TerrainTileKind.MagicWall)
                {
                    // Toda parede invocada por magia usa a sprite clássica da Magic Wall do Tibia (ID 2129 animada)
                    var mwTex = sprites.GetMagicWallTexture(animPhase);
                    var mwW = Math.Max(1, mwTex.Width / 32) * TilePx;
                    var mwH = Math.Max(1, mwTex.Height / 32) * TilePx;
                    sb.Draw(mwTex, new Rectangle(sx + TilePx - mwW, sy + TilePx - mwH, mwW, mwH), Color.White);
                }
                else if (terrain == TerrainTileKind.ShopCounter)
                {
                    var cTex = sprites.GetRawPackItemTexture(2317) ?? sprites.GetTerrainTexture(terrain, 0);
                    var cW = Math.Max(1, cTex.Width / 32) * TilePx;
                    var cH = Math.Max(1, cTex.Height / 32) * TilePx;
                    sb.Draw(cTex, new Rectangle(sx + TilePx - cW, sy + TilePx - cH, cW, cH), Color.White);

                    if (WorldZonesAndTradeLayout.TryGetCounterShowcaseSprite(new TileCoord(tx, ty, curZ), out var showcaseSpr, out _))
                    {
                        var itemTex = sprites.GetItemTexture(showcaseSpr);
                        sb.Draw(itemTex, new Rectangle(sx + 12, sy + 8, TilePx - 24, TilePx - 24), Color.White);
                    }
                }
                else if (terrain == TerrainTileKind.TreeBlocked)
                {
                    var treeTex = sprites.GetPropTexture(TilePropKind.PineTree, Math.Abs((tx * 37) ^ (ty * 19)), 0);
                    var scaleW = Math.Max(1, treeTex.Width / 32) * TilePx;
                    var scaleH = Math.Max(1, treeTex.Height / 32) * TilePx;
                    sb.Draw(treeTex, new Rectangle(sx + TilePx - scaleW, sy + TilePx - scaleH, scaleW, scaleH), Color.White);
                }

                if (cell.Prop != TilePropKind.None && !isThemedWall)
                {
                    // Fogueiras, tochas e armadilhas começam em quadros diferentes por coordenada! Vegetação balança suavemente!
                    var propPhase = (animPhase + (tx * 31) + (ty * 17)) & 3;
                    var propVar = Math.Abs((tx * 37) ^ (ty * 19) ^ cell.GroundVariant);
                    var pTex = sprites.GetPropTexture(cell.Prop, propVar, propPhase);
                    var pW = Math.Max(1, pTex.Width / 32) * TilePx;
                    var pH = Math.Max(1, pTex.Height / 32) * TilePx;
                    var swayPx = cell.Prop is TilePropKind.SwayingReeds or TilePropKind.Bush or TilePropKind.TemperateTree or TilePropKind.PalmTree
                        ? (int)MathF.Round(MathF.Sin((float)(_nowSec * 2.1 + (tx * 0.7) + (ty * 0.4))) * 1.4f)
                        : 0;
                    sb.Draw(pTex, new Rectangle(sx + TilePx - pW + swayPx, sy + TilePx - pH, pW, pH), Color.White);
                }
            }
        }

        // 1C. Iluminação ambiente suave em cavernas (Z < 0) e à noite com brilho quente radial nas fontes de fogo!
        var ambientLight = TibiaClassicRenderRules.ComputeAmbientLight(curZ, _hud.WorldDayHour);
        if (ambientLight < 0.99f)
        {
            var darknessAlpha = Math.Clamp((1.0f - ambientLight) * 0.72f, 0f, 0.72f);
            sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, mapW, mapH), new Color(8, 10, 18) * darknessAlpha);
            foreach (var (lx, ly, lRad, isWarm) in visibleLights)
            {
                var diam = lRad * TilePx * 2;
                var flicker = isWarm ? (0.94f + (0.06f * MathF.Sin((float)(_nowSec * 9.0 + (lx * 0.1))))) : 1.0f;
                var tint = isWarm ? new Color(255, 195, 115) : new Color(150, 200, 255);
                sb.Draw(sprites.SoftRadialGlow, new Rectangle(lx - (diam / 2), ly - (diam / 2), diam, diam), tint * (0.34f * flicker));
            }
        }

        // 2. Corpos Físicos com Loot e Itens Soltos no Chão
        foreach (var corpse in _hud.Corpses.Values)
        {
            if (corpse.Position.Z != self.LogicalPos.Z)
                continue;
            var sx = (corpse.Position.X * TilePx) - camLeftPx;
            var sy = (corpse.Position.Y * TilePx) - camTopPx;
            if (sx + TilePx < 0 || sy + TilePx < 0 || sx >= mapW || sy >= mapH)
                continue;

            var cTex = sprites.GetItemTexture(corpse.SpriteItemId);
            sb.Draw(cTex, new Rectangle(sx + 4, sy + 4, TilePx - 8, TilePx - 8), Color.White);
            if (corpse.Position.ChebyshevDistance2D(self.LogicalPos) <= 1)
                DrawBorder(sb, sprites, sx + 2, sy + 2, TilePx - 4, TilePx - 4, 1, new Color(255, 215, 80));
        }

        foreach (var gItem in _hud.GroundItems.Values)
        {
            if (gItem.Position.Z != self.LogicalPos.Z)
                continue;
            var sx = (gItem.Position.X * TilePx) - camLeftPx;
            var sy = (gItem.Position.Y * TilePx) - camTopPx;
            if (sx + TilePx < 0 || sy + TilePx < 0 || sx >= mapW || sy >= mapH)
                continue;

            var gTex = sprites.GetItemTexture(gItem.SpriteItemId);
            sb.Draw(gTex, new Rectangle(sx + 8, sy + 8, TilePx - 16, TilePx - 16), Color.White);
            if (gItem.Quantity > 1)
                font.DrawOutlined(sb, $"x{gItem.Quantity}", sx + 6, sy + TilePx - 18, new Color(255, 232, 145), scale: 1);
            if (gItem.Position.ChebyshevDistance2D(self.LogicalPos) <= 2)
                DrawBorder(sb, sprites, sx + 4, sy + 4, TilePx - 8, TilePx - 8, 1, new Color(135, 230, 165, 180));
        }

        // 3. Domínios Anime no Chão/Arena (Vazio Ilimitado cósmico & Santuário Malevolente colossal)
        var animNowSec = _nowSec < _hud.HitstopUntilSec ? _hud.HitstopUntilSec - 0.09 : _nowSec;
        CinematicAnimeVfxRenderer.DrawDomainsUnderEntities(
            sb, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);

        // 3B. Pós-imagens (Godspeed), Núcleos Opacos (Faísca Negra / Pilar Negro) e Barras de Canalização
        CinematicAnimeVfxRenderer.DrawAfterimagesAndOpaqueCores(
            sb, font, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);

        // 3C. VFX Procedurais de fallback (habilidades internas de monstros) e Alertas de Impacto Atrasado
        foreach (var vfx in _hud.ActiveVfx)
        {
            var sheet = sprites.GetProceduralSkillVfxSheet(vfx.Visual);
            var frames = Math.Max(1, sheet.Width / 64);
            var progress = Math.Clamp((_nowSec - vfx.SpawnTimeSec) / vfx.DurationSec, 0.0, 0.999);
            var frameIdx = (int)(progress * frames);
            var srcRect = new Rectangle(frameIdx * 64, 0, 64, 64);

            foreach (var tile in vfx.Tiles)
            {
                if (tile.Z != self.LogicalPos.Z)
                    continue;
                var sx = (tile.X * TilePx) - camLeftPx;
                var sy = (tile.Y * TilePx) - camTopPx;
                if (sx + TilePx < 0 || sy + TilePx < 0 || sx >= mapW || sy >= mapH)
                    continue;
                sb.Draw(sheet, new Rectangle(sx - 6, sy - 6, TilePx + 12, TilePx + 12), srcRect, Color.White);
            }
        }

        // 4. Entidades Ordenadas por Y
        foreach (var ent in _hud.Entities.Values.Where(e => e.LogicalPos.Z == self.LogicalPos.Z).OrderBy(e => e.RenderPos.Y).ThenBy(e => e.RenderPos.X))
        {
            var sx = (int)MathF.Round(ent.RenderPos.X * TilePx) - camLeftPx;
            var sy = (int)MathF.Round(ent.RenderPos.Y * TilePx) - camTopPx;
            var footW = ent.FootprintW * TilePx;
            var footH = ent.FootprintH * TilePx;
            if (sx + footW < 0 || sy + footH < 0 || sx >= mapW || sy >= mapH)
                continue;

            if (ent.EntityId == _hud.LockedTargetId)
                DrawBorder(sb, sprites, sx, sy, footW, footH, 3, new Color(245, 45, 45));

            var isWalkingAnim = ent.StepTotalSec > 0 || ent.WalkAnimHoldRemainingSec > 0;
            var walkPhase = isWalkingAnim ? (((int)(_nowSec * 9.0) & 3) | 1) : 0;
            if (ent.OutfitId >= 9001 && ent.OutfitId <= 9099 &&
                sprites.TryGetCustomSummonWalkFrame(ent.OutfitId, walkPhase, out var customSumTex, out var customSrcRect))
            {
                var hdDrawW = Math.Max(TilePx, (int)Math.Round(customSrcRect.Width * (TilePx / 64.0)));
                var hdDrawH = Math.Max(TilePx, (int)Math.Round(customSrcRect.Height * (TilePx / 64.0)));
                var flip = ent.Facing.ToCardinalFacing() == GridDirection.East ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                sb.Draw(customSumTex, new Rectangle(sx + ((footW - hdDrawW) / 2), sy + footH - hdDrawH, hdDrawW, hdDrawH), customSrcRect, Color.White, 0f, Vector2.Zero, flip, 0f);
            }
            else
            {
                var outfitTex = sprites.GetOutfitTexture(ent.OutfitId, ent.Facing, walkPhase);
                var drawW = Math.Max(TilePx, (outfitTex.Width / 32) * TilePx);
                var drawH = Math.Max(TilePx, (outfitTex.Height / 32) * TilePx);
                sb.Draw(outfitTex, new Rectangle(sx + footW - drawW, sy + footH - drawH, drawW, drawH), Color.White);
            }

            var hpPct = ent.MaxHp > 0 ? Math.Clamp((float)ent.Hp / ent.MaxHp, 0f, 1f) : 0f;
            var hpColor = hpPct > 0.6f ? new Color(60, 220, 80) : (hpPct > 0.28f ? new Color(240, 200, 50) : new Color(235, 50, 50));
            var barW = 40;
            var barX = sx + (footW / 2) - (barW / 2);
            var barY = sy - 10;

            sb.Draw(sprites.WhitePixel, new Rectangle(barX - 1, barY - 1, barW + 2, 6), Color.Black);
            sb.Draw(sprites.WhitePixel, new Rectangle(barX, barY, (int)(barW * hpPct), 4), hpColor);

            var markPrefix = ent.AggressorMark switch
            {
                PvpAggressorMark.Aggressor => "[!] ",
                PvpAggressorMark.SerialAggressor => "[!!] ",
                _ => string.Empty
            };
            var displayName = markPrefix + _hud.ResolveDisplayName(ent.RawNameOrKey);
            var nameColor = ent.AggressorMark == PvpAggressorMark.SerialAggressor
                ? new Color(255, 65, 65)
                : ent.AggressorMark == PvpAggressorMark.Aggressor
                    ? Color.White
                    : hpColor;
            var nameW = font.MeasureWidth(displayName, 1);
            font.DrawOutlined(sb, displayName, sx + (footW / 2) - (nameW / 2), barY - 12, nameColor, scale: 1);
        }

        // 4B. Placas Visuais de Portais de Teleporte ([TP] TREINO / COMERCIO / TEMPLO) e Placas de Categorias das Lojas!
        foreach (var tp in WorldZonesAndTradeLayout.Teleports)
        {
            if (tp.Source.Z != self.LogicalPos.Z)
                continue;
            var sx = (tp.Source.X * TilePx) - camLeftPx;
            var sy = (tp.Source.Y * TilePx) - camTopPx;
            if (sx + TilePx < 0 || sy + TilePx < 0 || sx >= mapW || sy >= mapH)
                continue;

            var tpColor = NpcShopModalController.ParseHexColor(tp.AccentHex, new Color(80, 225, 255));
            var tpLabel = $"[TP] {tp.ShortLabel}";
            var tw = font.MeasureWidth(tpLabel, 1);
            var bx = sx + (TilePx / 2) - (tw / 2) - 5;
            var by = sy - 20;
            DrawPanel(sb, sprites, bx, by, tw + 10, 18, new Color(12, 16, 26, 225), tpColor);
            font.DrawOutlined(sb, tpLabel, bx + 5, by + 4, tpColor, scale: 1);
        }

        foreach (var stall in WorldZonesAndTradeLayout.MerchantStalls)
        {
            if (stall.NpcPosition.Z != self.LogicalPos.Z)
                continue;
            var sx = (stall.NpcPosition.X * TilePx) - camLeftPx;
            var sy = (stall.NpcPosition.Y * TilePx) - camTopPx;
            if (sx + (TilePx * 2) < 0 || sy + (TilePx * 2) < 0 || sx - TilePx >= mapW || sy - TilePx >= mapH)
                continue;

            var catColor = NpcShopModalController.ParseHexColor(stall.CategoryColorHex, new Color(255, 224, 140));
            var sign = $"[ {stall.CategorySign} ]";
            var sw = font.MeasureWidth(sign, 1);
            var bx = sx + (TilePx / 2) - (sw / 2) - 6;
            var by = sy - 42;
            DrawPanel(sb, sprites, bx, by, sw + 12, 20, new Color(16, 18, 28, 238), catColor);
            font.DrawOutlined(sb, sign, bx + 6, by + 5, catColor, scale: 1);
        }

        // 5. Projéteis (HD 2D Anime com rotação + fallback procedural)
        foreach (var proj in _hud.Projectiles)
        {
            if (proj.From.Z != self.LogicalPos.Z)
                continue;
            var t = (float)Math.Clamp((_nowSec - proj.SpawnTimeSec) / proj.DurationSec, 0.0, 1.0);
            var wx = MathHelper.Lerp(proj.From.X, proj.To.X, t);
            var wy = MathHelper.Lerp(proj.From.Y, proj.To.Y, t);
            var sx = (int)MathF.Round(wx * TilePx) - camLeftPx;
            var sy = (int)MathF.Round(wy * TilePx) - camTopPx;
            if (sx + TilePx < 0 || sy + TilePx < 0 || sx >= mapW || sy >= mapH)
                continue;

            var (sheet, src0, fc, fw, fh) = sprites.GetSkillVisualSheetAndFrame0(proj.Visual);
            var fIdx = fc > 1 ? Math.Clamp((int)(t * fc), 0, fc - 1) : 0;
            var srcRect = new Rectangle(fIdx * fw, 0, fw, fh);
            var rot = MathF.Atan2(proj.To.Y - proj.From.Y, proj.To.X - proj.From.X);
            var scale = (TilePx * 1.15f) / Math.Max(1f, fw);
            sb.Draw(sheet, new Vector2(sx + TilePx * 0.5f, sy + TilePx * 0.5f), srcRect, Color.White, rot, new Vector2(fw * 0.5f, fh * 0.5f), scale, SpriteEffects.None, 0f);
        }

        // 5B. PASSE ADITIVO HD 2D ANIME (Additive Glow + LinearClamp): Nano Banana VFX, Feixes, Orbes Móveis, Auras e Elástico Físico!
        sb.End();
        sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp);
        CinematicAnimeVfxRenderer.DrawAdditiveAnimeVfxAurasAndTethers(
            sb, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);
        sb.End();
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

        // 5C. Pós-Efeito de Tela (Inversão de Cor Faísca Negra, Flash Elétrico, Vinhetas de Domínio)
        CinematicAnimeVfxRenderer.DrawScreenPostFx(sb, sprites, _hud, mapW, mapH, _nowSec);

        // 6. Números de Dano/Cura e Balões de Fala Estilo Tibia
        foreach (var sp in _hud.Splats)
        {
            if (sp.Tile.Z != self.LogicalPos.Z)
                continue;
            var age = (float)(_nowSec - sp.SpawnTimeSec);
            var sx = (sp.Tile.X * TilePx) - camLeftPx + 12;
            var sy = (sp.Tile.Y * TilePx) - camTopPx - (int)(age * 28f);
            if (sx >= 0 && sx < mapW && sy >= 0 && sy < mapH)
                font.DrawOutlined(sb, sp.Text, sx, sy, sp.Color, scale: 2);
        }

        foreach (var bub in _hud.SpeechBubbles)
        {
            if (bub.Origin.Z != self.LogicalPos.Z)
                continue;
            var label = $"{bub.SpeakerName} diz: {bub.Text}";
            var w = font.MeasureWidth(label, 1);
            var sx = Math.Clamp((bub.Origin.X * TilePx) - camLeftPx + (TilePx / 2) - (w / 2), 6, mapW - w - 6);
            var sy = Math.Clamp((bub.Origin.Y * TilePx) - camTopPx - 34, 6, mapH - 20);
            font.DrawOutlined(sb, label, sx, sy, new Color(255, 240, 120), scale: 1);
        }

        // 7. Destaque de Mira Crosshair ou Destino de Arraste no sqm sob o cursor
        var mouse = Mouse.GetState();
        if (_dragActive && _dragKind == DragSourceKind.InventoryItem &&
            mouse.X >= 0 && mouse.X < mapW && mouse.Y >= 0 && mouse.Y < mapH)
        {
            var dropX = (int)MathF.Floor(camLeft + ((float)mouse.X / TilePx));
            var dropY = (int)MathF.Floor(camTop + ((float)mouse.Y / TilePx));
            var dropTile = new TileCoord(dropX, dropY, self.LogicalPos.Z);
            var inReach = dropTile.ChebyshevDistance2D(self.LogicalPos) <= 3;
            var sx = (dropX * TilePx) - camLeftPx;
            var sy = (dropY * TilePx) - camTopPx;
            DrawBorder(sb, sprites, sx, sy, TilePx, TilePx, 3, inReach ? new Color(95, 245, 130) : new Color(245, 85, 85));
        }
        else if (_hud.IsCrosshairArmed && mouse.X >= 0 && mouse.X < mapW && mouse.Y >= 0 && mouse.Y < mapH)
        {
            var aimX = (int)MathF.Floor(camLeft + ((float)mouse.X / TilePx));
            var aimY = (int)MathF.Floor(camTop + ((float)mouse.Y / TilePx));
            var sx = (aimX * TilePx) - camLeftPx;
            var sy = (aimY * TilePx) - camTopPx;
            DrawBorder(sb, sprites, sx, sy, TilePx, TilePx, 3, new Color(64, 235, 255));
            font.DrawOutlined(sb, "+", sx + (TilePx / 2) - 4, sy + (TilePx / 2) - 6, new Color(64, 235, 255), scale: 2);
        }
    }

    private void DrawRedScreenAlertBanner(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        if (string.IsNullOrWhiteSpace(_hud.RedScreenAlertText) || _nowSec >= _hud.RedScreenAlertUntilSec)
            return;

        var mapW = CurrentMapWidth;
        var msg = _hud.RedScreenAlertText;
        var textScale = font.MeasureWidth(msg, 2) <= mapW - 44 ? 2 : 1;
        var textW = font.MeasureWidth(msg, textScale);
        var textH = font.LineHeight(textScale);
        var boxW = Math.Min(mapW - 20, textW + 32);
        var boxH = textH + 18;
        var boxX = Math.Max(10, (mapW - boxW) / 2);
        var boxY = 22;

        DrawPanel(sb, sprites, boxX, boxY, boxW, boxH, new Color(54, 10, 12, 232), new Color(255, 58, 58));
        DrawBorder(sb, sprites, boxX + 1, boxY + 1, boxW - 2, boxH - 2, 1, new Color(255, 110, 110));
        font.DrawOutlined(sb, msg, boxX + Math.Max(8, (boxW - textW) / 2), boxY + Math.Max(6, (boxH - textH) / 2), new Color(255, 72, 72), scale: textScale);
    }

    private void DrawDraggedItemGhost(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        if (!_dragActive || _dragKind == DragSourceKind.None || _dragSpriteItemId == 0)
            return;

        var mouse = Mouse.GetState();
        var tex = sprites.GetItemTexture(_dragSpriteItemId);
        var gx = mouse.X - 18;
        var gy = mouse.Y - 18;
        DrawPanel(sb, sprites, gx - 2, gy - 2, 40, 40, new Color(24, 28, 38, 210), new Color(255, 224, 120));
        sb.Draw(tex, new Rectangle(gx + 2, gy + 2, 32, 32), Color.White);
        if (_dragQuantity > 1)
            font.DrawOutlined(sb, $"x{_dragQuantity}", gx + 16, gy + 22, new Color(255, 234, 150), scale: 1);
    }

    private void DrawHotbarStrip(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        var mapW = CurrentMapWidth;
        var mapH = CurrentMapHeight;
        TibiaUiTheme.DrawStoneBackdrop(sb, sprites, new Rectangle(0, mapH, mapW, HotbarHeight));

        var slotW = (mapW - 16) / 8;
        var gcdRem = Math.Max(0.0, _hud.GlobalCooldownUntilSec - _nowSec);

        for (var i = 0; i < Math.Min(8, _hud.Hotbar.Count); i++)
        {
            var b = _hud.Hotbar[i];
            var bx = 8 + (i * slotW);
            var by = mapH + 6;
            var slotRect = new Rectangle(bx, by, slotW - 4, HotbarHeight - 12);
            var waitSec = gcdRem;
            var label = "VAZIO";
            var boundKey = b.BoundKey != Keys.None ? b.BoundKey : TibiaClientHudState.GetDefaultHotbarKey(i);
            var keyLabel = TibiaClientHudState.FormatKeyLabel(boundKey);

            var isToggleOn = false;
            if (b.Kind == HotbarSlotKind.Skill && _hud.Content.Skills.TryGetValue(b.TargetId, out var sk))
            {
                isToggleOn = _hud.ActiveToggleSkillIds.Contains(sk.Id);
                var cdRem = isToggleOn ? 0.0 : Math.Max(0.0, _hud.SkillCooldownUntilSec.GetValueOrDefault(sk.Id) - _nowSec);
                var exRem = isToggleOn ? 0.0 : Math.Max(0.0, _hud.ExhaustUntilSec.GetValueOrDefault(sk.ExhaustGroupId) - _nowSec);
                waitSec = isToggleOn ? 0.0 : Math.Max(waitSec, Math.Max(cdRem, exRem));
                var armed = _hud.ArmedCrosshairSkillId == sk.Id;

                Color? borderCol;
                if (isToggleOn)
                {
                    var pulse = (float)(0.5 + 0.5 * Math.Sin(_nowSec * 6.0));
                    borderCol = Color.Lerp(new Color(64, 240, 215), new Color(255, 224, 96), pulse);
                }
                else
                {
                    borderCol = armed ? new Color(64, 235, 255) : (waitSec > 0 ? new Color(185, 70, 70) : null);
                }

                TibiaUiTheme.DrawSlot(sb, sprites, slotRect, hovered: false, highlightBorder: borderCol);
                if (isToggleOn)
                    sb.Draw(sprites.WhitePixel, new Rectangle(slotRect.X + 2, slotRect.Y + 2, slotRect.Width - 4, slotRect.Height - 4), new Color(36, 190, 175, 48));

                var (vfxSheet, vfxSrc0, _, _, _) = sprites.GetSkillVisualSheetAndFrame0(sk.Visual);
                sb.Draw(vfxSheet, new Rectangle(bx + 4, by + 4, 34, 34), vfxSrc0, waitSec > 0 ? new Color(145, 145, 155) : Color.White);
                label = _hud.Content.Glossary.Resolve(sk.NameKey);
            }
            else if (b.Kind == HotbarSlotKind.ItemTemplate && _hud.Content.Items.TryGetValue(b.TargetId, out var tmpl))
            {
                var qty = _hud.BackpackItems.Where(it => it.TemplateId == tmpl.Id).Sum(it => it.Quantity);
                var healCdRem = Math.Max(0.0, _hud.ExhaustUntilSec.GetValueOrDefault("healing") - _nowSec);
                waitSec = healCdRem;
                var armed = _hud.ArmedCrosshairItemId == tmpl.Id;
                var itemRarityCol = ItemTooltipHelper.GetRarityColor(tmpl.Rarity);
                TibiaUiTheme.DrawSlot(sb, sprites, slotRect, hovered: false, highlightBorder: armed ? new Color(64, 235, 255) : itemRarityCol);

                var iTex = sprites.GetItemTexture(tmpl.SpriteItemId);
                sb.Draw(iTex, new Rectangle(bx + 5, by + 5, 32, 32), qty == 0 ? new Color(120, 120, 120) : Color.White);
                label = $"x{qty}";
            }
            else
            {
                waitSec = 0;
                TibiaUiTheme.DrawSlot(sb, sprites, slotRect);
                label = "Dir:Edit";
            }

            if (label.Length > 10) label = label[..10];
            var textX = b.Kind == HotbarSlotKind.Empty ? bx + 8 : bx + 44;
            font.DrawOutlined(sb, isToggleOn ? $"[{keyLabel}] ON" : $"[{keyLabel}]", textX, by + 8, isToggleOn ? new Color(110, 255, 190) : new Color(255, 224, 140), scale: 1);
            font.DrawOutlined(sb, waitSec > 0.05 ? $"{waitSec:F1}s" : label, textX, by + 28, waitSec > 0.05 ? new Color(255, 120, 120) : (isToggleOn ? new Color(220, 255, 245) : (b.Kind == HotbarSlotKind.Empty ? new Color(135, 145, 165) : Color.White)), scale: 1);
        }
    }

    private void DrawChatAndServerLogConsole(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        var mapW = CurrentMapWidth;
        var topY = CurrentMapHeight + HotbarHeight;
        TibiaUiTheme.DrawStoneBackdrop(sb, sprites, new Rectangle(0, topY, mapW, ChatConsoleHeight));

        string[] tabs = ["Local Chat", "Party", "Server Log"];
        for (byte t = 0; t < 3; t++)
        {
            var active = _hud.ActiveChatTab == t;
            var tabRect = new Rectangle(8 + (t * 122), topY + 4, 118, 22);
            TibiaUiTheme.DrawTibiaButton(
                sb, font, sprites, tabRect, tabs[t],
                active: active, hovered: false,
                activeFill: new Color(56, 56, 56),
                textColor: active ? TibiaUiTheme.TextGold : TibiaUiTheme.TextMuted);
        }

        if (!string.IsNullOrEmpty(_hud.PartyId))
            font.DrawOutlined(sb, $"PARTY ATIVA ({_hud.PartyId})", 386, topY + 9, new Color(130, 230, 255), scale: 1);

        // Caixa afundada clássica do Console do Tibia
        var logBox = new Rectangle(8, topY + 28, mapW - 16, ChatConsoleHeight - 60);
        TibiaUiTheme.DrawSunkenBox(sb, sprites, logBox, new Color(30, 30, 30));

        var filtered = _hud.ChatLines
            .Where(l => _hud.ActiveChatTab == 2 ? l.TabChannel == 2 : l.TabChannel == _hud.ActiveChatTab || l.TabChannel == 2)
            .TakeLast(4)
            .ToList();

        for (var i = 0; i < filtered.Count; i++)
        {
            var line = filtered[i];
            var maxChars = Math.Max(40, (mapW - 28) / 9);
            var txt = line.FormattedText.Length > maxChars ? line.FormattedText[..maxChars] : line.FormattedText;
            font.DrawOutlined(sb, txt, 14, logBox.Y + 4 + (i * 21), line.Color, scale: 1);
        }

        // Barra de entrada de texto afundada estilo Tibia
        var inputY = topY + ChatConsoleHeight - 28;
        TibiaUiTheme.DrawSunkenBox(sb, sprites, new Rectangle(8, inputY, mapW - 16, 22),
            _hud.IsTypingChat ? new Color(40, 40, 40) : new Color(28, 28, 28),
            _hud.IsTypingChat ? TibiaUiTheme.TextGold : null);
        var prompt = _hud.IsTypingChat
            ? $"> {_hud.ChatInputBuffer}_"
            : "[ENTER] Chat (/party invite Nome | /party accept | /party leave)";
        font.DrawOutlined(sb, prompt, 14, inputY + 5, _hud.IsTypingChat ? Color.White : TibiaUiTheme.TextMuted, scale: 1);
    }

    private void DrawTibiaRightSidebar(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        var sideX = CurrentMapWidth;
        var self = _hud.Entities.GetValueOrDefault(_hud.SelfEntityId);
        TibiaUiTheme.DrawStoneBackdrop(sb, sprites, new Rectangle(sideX, 0, SidebarWidth, ViewportH));

        // 1. Minimapa Multi-Andar clássico (114x114) + Bússola & Status/Ouro/Cap à direita
        DrawMinimap(sb, sprites, self, sideX + 12, 10, 114, 114);

        var infoX = sideX + 134;
        var heroBox = new Rectangle(infoX, 10, SidebarWidth - 146, 86);
        TibiaUiTheme.DrawSunkenBox(sb, sprites, heroBox, new Color(36, 36, 36));

        var heroName = self?.RawNameOrKey ?? "Heroi";
        if (heroName.Length > 18) heroName = heroName[..18];
        font.DrawOutlined(sb, heroName, infoX + 6, 14, TibiaUiTheme.TextGold, scale: 1);
        font.DrawOutlined(sb, $"Lv.{_hud.SelfLevel} | Andar Z:{self?.LogicalPos.Z ?? 0}", infoX + 6, 30, TibiaUiTheme.TextPrimary, scale: 1);
        font.DrawOutlined(sb, $"XP: {_hud.SelfXp}/{_hud.SelfNextXp}", infoX + 6, 46, new Color(155, 225, 155), scale: 1);
        font.DrawOutlined(sb, $"Gold: {_hud.Gold}g", infoX + 6, 62, new Color(245, 215, 95), scale: 1);

        var freeCap = Math.Max(0, _hud.MaxCapacityOz - _hud.CurrentWeightOz);
        font.DrawOutlined(sb, $"Cap: {freeCap}/{_hud.MaxCapacityOz}oz", infoX + 6, 78, freeCap < 30 ? new Color(255, 110, 110) : new Color(175, 215, 245), scale: 1);

        var availTreePts = _hud.TreeState is { } ts ? Math.Max(0, ts.MaxSkillPoints - ts.SpentPoints) : 0;
        var availAttrPts = _hud.AttributesState is { } ats ? Math.Max(0, ats.MaxAttributePoints - ats.SpentPoints) : 0;
        var curMouse = Mouse.GetState();

        var treeBtnRect = GetSkillTreeBtnRect(sideX);
        var treeHover = treeBtnRect.Contains(curMouse.X, curMouse.Y);
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, treeBtnRect,
            availTreePts > 0 ? $"SKILLS +{availTreePts}" : "SKILLS [K]",
            active: false, hovered: treeHover,
            textColor: availTreePts > 0 ? TibiaUiTheme.TextGold : TibiaUiTheme.TextPrimary);

        var attrBtnRect = GetAttributesBtnRect(sideX);
        var attrHover = attrBtnRect.Contains(curMouse.X, curMouse.Y);
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, attrBtnRect,
            availAttrPts > 0 ? $"ATRIB +{availAttrPts}" : "ATRIB [P]",
            active: false, hovered: attrHover,
            textColor: availAttrPts > 0 ? new Color(145, 235, 255) : TibiaUiTheme.TextPrimary);

        // 2. Barras clássicas de Vida (coração vermelho) e Mana (gota azul) do Tibia
        var hp = self?.Hp ?? 0;
        var maxHp = Math.Max(1, self?.MaxHp ?? 1);
        TibiaUiTheme.DrawVitalBar(sb, font, sprites, new Rectangle(sideX + 12, 134, SidebarWidth - 24, 22), (float)hp / maxHp, isHp: true, $"HP {hp}/{maxHp}");
        TibiaUiTheme.DrawVitalBar(sb, font, sprites, new Rectangle(sideX + 12, 160, SidebarWidth - 24, 22), (float)_hud.SelfResource / Math.Max(1, _hud.SelfMaxResource), isHp: false, $"MP {_hud.SelfResource}/{_hud.SelfMaxResource}");

        // 3. Janelinha clássica de Equipamentos (Paperdoll 3x3) + Controles de Combate Tibia
        var sidebarMouse = Mouse.GetState();
        TibiaUiTheme.DrawRaisedPanel(sb, sprites, new Rectangle(sideX + 8, 184, SidebarWidth - 16, 168), TibiaUiTheme.PanelBg);
        sb.Draw(sprites.WhitePixel, new Rectangle(sideX + 10, 186, SidebarWidth - 20, 15), TibiaUiTheme.TitleBarBg);
        font.DrawOutlined(sb, "Inventory & Combat", sideX + 14, 188, TibiaUiTheme.TextTitle, scale: 1);

        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                var sx = sideX + 12 + (c * 38);
                var sy = 204 + (r * 38);
                var slotRect = new Rectangle(sx, sy, 35, 35);
                var slotHover = slotRect.Contains(sidebarMouse.X, sidebarMouse.Y);
                var slot = PaperdollGrid[r, c];
                ItemTemplateDefinition? eqTmpl = null;
                var hasEq = slot.HasValue && _hud.EquippedSlots.TryGetValue(slot.Value, out var eq) &&
                    _hud.Content.Items.TryGetValue(eq.TemplateId, out eqTmpl);
                Color? eqBorder = hasEq && eqTmpl is not null ? ItemTooltipHelper.GetRarityColor(eqTmpl.Rarity) : null;
                TibiaUiTheme.DrawSlot(sb, sprites, slotRect, hovered: slotHover, highlightBorder: eqBorder);
                if (hasEq && eqTmpl is not null)
                {
                    sb.Draw(sprites.GetItemTexture(eqTmpl.SpriteItemId), new Rectangle(sx + 2, sy + 2, 31, 31), Color.White);
                }
                else
                {
                    font.DrawOutlined(sb, PaperdollLabels[r, c], sx + 4, sy + 12, new Color(112, 112, 112), scale: 1);
                }
            }
        }

        // Botões clássicos de Postura (levantado vs afundado/pressionado igual ao Tibia!)
        (FightStance Mode, string Label, Color ActiveCol)[] stances =
        [
            (FightStance.Offensive, "OFENSIVO", new Color(115, 42, 42)),
            (FightStance.Balanced, "EQUILIBR.", new Color(98, 86, 42)),
            (FightStance.Defensive, "DEFENSIVO", new Color(42, 74, 108))
        ];
        for (var i = 0; i < 3; i++)
        {
            var act = _hud.Stance == stances[i].Mode;
            var rect = GetStanceButtonRect(sideX, i);
            var hover = rect.Contains(sidebarMouse.X, sidebarMouse.Y);
            TibiaUiTheme.DrawTibiaButton(sb, font, sprites, rect, stances[i].Label, act, hover, activeFill: stances[i].ActiveCol);
        }

        // Botões clássicos de Perseguição (Stand vs Chase)
        (ChaseMode Mode, string Label)[] chases = [(ChaseMode.Stand, "PARADO"), (ChaseMode.Chase, "SEGUIR")];
        for (var i = 0; i < 2; i++)
        {
            var act = _hud.Chase == chases[i].Mode;
            var rect = GetChaseButtonRect(sideX, i);
            var hover = rect.Contains(sidebarMouse.X, sidebarMouse.Y);
            TibiaUiTheme.DrawTibiaButton(sb, font, sprites, rect, chases[i].Label, act, hover, activeFill: new Color(44, 88, 54));
        }

        // 3B. Botão Único Centralizado da Central de Automático [O]
        var autoCfg = _hud.AutoCombatConfig;
        var activeAutoCount = AutoCombatModalController.CountEnabledAutomations(autoCfg);
        var autoCfgRect = GetAutoConfigBtnRect(sideX);
        var autoCfgHover = autoCfgRect.Contains(sidebarMouse.X, sidebarMouse.Y);
        var cfgLbl = activeAutoCount > 0
            ? $"AUTOMATICO [O] ({activeAutoCount}/6 ATIVOS)"
            : "AUTOMATICO [O] (CONFIGURAR)";
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, autoCfgRect, cfgLbl,
            active: activeAutoCount > 0, hovered: autoCfgHover,
            activeFill: new Color(42, 76, 48),
            textColor: activeAutoCount > 0 ? new Color(175, 250, 185) : TibiaUiTheme.TextGold);

        // 4. Janelinha clássica "Battle" (somente entidades VISÍVEIS na tela; TAB / Shift+TAB)
        var battleWinRect = new Rectangle(sideX + 8, 354, SidebarWidth - 16, 206);
        var battleInner = TibiaUiTheme.DrawMiniWindow(sb, font, sprites, battleWinRect, "Battle [TAB / SHIFT+TAB]");
        TibiaUiTheme.DrawSunkenBox(sb, sprites, battleInner, new Color(30, 30, 30));

        var battleList = _hud.GetBattleListEntities();
        for (var i = 0; i < Math.Min(7, battleList.Count); i++)
        {
            var ent = battleList[i];
            var ey = 374 + (i * 26);
            var rowRect = new Rectangle(sideX + 14, ey, SidebarWidth - 28, 24);
            var isLocked = ent.EntityId == _hud.LockedTargetId;
            if (isLocked)
            {
                sb.Draw(sprites.WhitePixel, rowRect, new Color(76, 32, 32));
                TibiaUiTheme.DrawInnerOutline(sb, sprites, rowRect, new Color(240, 58, 58));
            }
            else if (rowRect.Contains(sidebarMouse.X, sidebarMouse.Y))
            {
                sb.Draw(sprites.WhitePixel, rowRect, new Color(46, 46, 46));
            }

            // Mini sprite da criatura na Battle List (igual ao cliente do Tibia!)
            if (ent.OutfitId >= 9001 && ent.OutfitId <= 9099 &&
                sprites.TryGetCustomSummonWalkFrame(ent.OutfitId, 0, out var miniSumTex, out var miniSumSrc))
            {
                sb.Draw(miniSumTex, new Rectangle(rowRect.X + 2, rowRect.Y + 1, 20, 20), miniSumSrc, Color.White);
            }
            else
            {
                var miniTex = sprites.GetOutfitTexture(ent.OutfitId == 0 ? (ushort)27 : ent.OutfitId, GridDirection.South, 0);
                sb.Draw(miniTex, new Rectangle(rowRect.X + 2, rowRect.Y + 1, 20, 20), Color.White);
            }

            var markTag = ent.AggressorMark == PvpAggressorMark.SerialAggressor ? "[!!] " : (ent.AggressorMark == PvpAggressorMark.Aggressor ? "[!] " : string.Empty);
            var label = $"{markTag}{_hud.ResolveDisplayName(ent.RawNameOrKey)}";
            if (label.Length > 28) label = label[..28];
            font.DrawOutlined(sb, label, rowRect.X + 26, rowRect.Y + 2, isLocked ? new Color(255, 145, 145) : (ent.IsMonster ? TibiaUiTheme.TextPrimary : new Color(155, 225, 255)), scale: 1);

            // Mini barra de vida sob o nome (igual à Battle List do Tibia!)
            var hpPct = Math.Clamp((float)ent.Hp / Math.Max(1, ent.MaxHp), 0f, 1f);
            var hpBarW = Math.Max(40, rowRect.Width - 32);
            var hpBarCol = hpPct > 0.6f ? new Color(55, 205, 55) : (hpPct > 0.3f ? new Color(225, 195, 45) : new Color(220, 48, 48));
            sb.Draw(sprites.WhitePixel, new Rectangle(rowRect.X + 26, rowRect.Y + 17, hpBarW, 4), Color.Black);
            sb.Draw(sprites.WhitePixel, new Rectangle(rowRect.X + 27, rowRect.Y + 18, (int)((hpBarW - 2) * hpPct), 2), hpBarCol);
        }

        // 5. Janelinha clássica "Backpack" (10x6 = 60 slots) + Botão de Saque de Corpo Adjacente
        var isDropTargetHighlight = _dragActive && _dragKind == DragSourceKind.GroundItem;
        var bpWinH = Math.Max(160, ViewportH - 566);
        TibiaUiTheme.DrawMiniWindow(sb, font, sprites, new Rectangle(sideX + 8, 562, SidebarWidth - 16, bpWinH), $"Backpack ({_hud.BackpackItems.Count}/{BackpackSlotCount})");
        var nearCorpse = _hud.FindNearestLootableCorpse();
        if (nearCorpse is not null)
        {
            TibiaUiTheme.DrawTibiaButton(sb, font, sprites, new Rectangle(sideX + 218, 562, SidebarWidth - 230, 22),
                "SAQUEAR CORPO", active: false, hovered: false, textColor: TibiaUiTheme.TextGold);
        }

        if (isDropTargetHighlight)
        {
            DrawBorder(
                sb,
                sprites,
                sideX + 10,
                BackpackOriginY - 3,
                (BackpackCols * BackpackCellStepX) + 4,
                (BackpackRows * BackpackCellStepY) + 4,
                2,
                new Color(100, 250, 145));
        }

        for (var slotIdx = 0; slotIdx < BackpackSlotCount; slotIdx++)
        {
            var col = slotIdx % BackpackCols;
            var row = slotIdx / BackpackCols;
            var ix = sideX + 14 + (col * BackpackCellStepX);
            var iy = BackpackOriginY + (row * BackpackCellStepY);
            var slotRect = new Rectangle(ix, iy, BackpackCellW, BackpackCellH);
            var isBeingDragged = _dragActive && _dragKind == DragSourceKind.InventoryItem && _dragInventorySlotIndex == slotIdx;
            var isHovered = slotRect.Contains(sidebarMouse.X, sidebarMouse.Y);
            Color? bpBorder = isBeingDragged ? TibiaUiTheme.TextGold : null;
            if (!isBeingDragged && slotIdx < _hud.BackpackItems.Count &&
                _hud.Content.Items.TryGetValue(_hud.BackpackItems[slotIdx].TemplateId, out var bpRarityTmpl))
            {
                bpBorder = ItemTooltipHelper.GetRarityColor(bpRarityTmpl.Rarity);
            }
            TibiaUiTheme.DrawSlot(sb, sprites, slotRect, hovered: isHovered, highlightBorder: bpBorder);

            if (slotIdx < _hud.BackpackItems.Count)
            {
                var item = _hud.BackpackItems[slotIdx];
                if (_hud.Content.Items.TryGetValue(item.TemplateId, out var tmpl))
                {
                    sb.Draw(sprites.GetItemTexture(tmpl.SpriteItemId), new Rectangle(ix + 2, iy + 3, 30, 30), isBeingDragged ? new Color(255, 255, 255, 120) : Color.White);
                    if (item.Quantity > 1)
                        font.DrawOutlined(sb, $"x{item.Quantity}", ix + 6, iy + 23, TibiaUiTheme.TextGold, scale: 1);
                }
            }
        }
    }

    private void DrawMinimap(SpriteBatch sb, GpuSpriteCache sprites, ClientEntityView? self, int x, int y, int w, int h)
    {
        TibiaUiTheme.DrawSunkenBox(sb, sprites, new Rectangle(x, y, w, h), new Color(14, 14, 14));
        if (self is null)
            return;

        const int cellPx = 3;
        var halfCols = (w - 8) / (cellPx * 2);
        var halfRows = (h - 8) / (cellPx * 2);
        var center = self.LogicalPos;

        for (var dy = -halfRows; dy <= halfRows; dy++)
        {
            for (var dx = -halfCols; dx <= halfCols; dx++)
            {
                var coord = new TileCoord(center.X + dx, center.Y + dy, center.Z);
                if (!_hud.ExploredMinimap.TryGetValue(coord, out var t))
                    continue;

                var c = t switch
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

                var px = x + (w / 2) + (dx * cellPx);
                var py = y + (h / 2) + (dy * cellPx);
                sb.Draw(sprites.WhitePixel, new Rectangle(px, py, cellPx, cellPx), c);
            }
        }

        // Cruz branca central indicando a posição do jogador
        sb.Draw(sprites.WhitePixel, new Rectangle(x + (w / 2) - 2, y + (h / 2), 5, 2), Color.White);
        sb.Draw(sprites.WhitePixel, new Rectangle(x + (w / 2), y + (h / 2) - 2, 2, 5), Color.White);
    }

    private bool IsNewKeyPress(KeyboardState kb, Keys key) => kb.IsKeyDown(key) && !_prevKb.IsKeyDown(key);

    private static void DrawPanel(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, Color fill, Color border)
    {
        // Toda caixa/dialogo do cliente usa o chanfro 3D clássico do Tibia
        var rect = new Rectangle(x, y, w, h);
        var isDark = (fill.R + fill.G + fill.B) < 95;
        if (isDark)
            TibiaUiTheme.DrawSunkenBox(sb, sprites, rect, fill);
        else
            TibiaUiTheme.DrawRaisedPanel(sb, sprites, rect, fill);
        if (border.A > 0 && (border.R > 165 || border.G > 165 || border.B > 165))
            TibiaUiTheme.DrawInnerOutline(sb, sprites, new Rectangle(x + 1, y + 1, Math.Max(1, w - 2), Math.Max(1, h - 2)), border * 0.72f);
    }

    private static void DrawBorder(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, int t, Color color)
    {
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, t), color);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y + h - t, w, t), color);
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, t, h), color);
        sb.Draw(sprites.WhitePixel, new Rectangle(x + w - t, y, t, h), color);
    }

    private static void DrawBar(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites, int x, int y, int w, int h, float pct, Color fill, string label)
    {
        sb.Draw(sprites.WhitePixel, new Rectangle(x, y, w, h), new Color(16, 18, 22));
        sb.Draw(sprites.WhitePixel, new Rectangle(x + 2, y + 2, (int)((w - 4) * Math.Clamp(pct, 0f, 1f)), h - 4), fill);
        DrawBorder(sb, sprites, x, y, w, h, 1, new Color(110, 115, 130));
        font.DrawOutlined(sb, label, x + 8, y + Math.Max(3, (h - 11) / 2), Color.White, scale: 1);
    }

    public static ImmutableWorldContent LoadLocalContentOrEmpty()
    {
        try
        {
            string[] roots = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
            foreach (var root in roots)
            {
                var dir = new DirectoryInfo(root);
                for (var i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
                {
                    var candidate = Path.Combine(dir.FullName, "data");
                    if (File.Exists(Path.Combine(candidate, "i18n", "pt-BR.json")))
                    {
                        var loaded = ContentBundleCompiler.LoadFromDirectory(candidate);
                        loaded.Glossary.TryLoadLocalOverlayFromDirectory(candidate);
                        return loaded;
                    }
                }
            }
        }
        catch
        {
        }

        return new ImmutableWorldContent("empty", 0, new GlossaryCatalog("pt-BR", new Dictionary<string, string>()), [], [], [], [], [], []);
    }

    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        try
        {
            if (_hud.InWorld && _net.IsConnected)
            {
                _net.SendAsync(new UpdateCharacterSettingsIntentPacket((byte)_displayMode, (byte)_fontSizePreset))
                    .Wait(TimeSpan.FromMilliseconds(250));
            }
            if (_net.IsConnected)
            {
                _net.DisconnectAsync().Wait(TimeSpan.FromMilliseconds(400));
            }
        }
        catch
        {
        }
        base.OnExiting(sender, args);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _font?.Dispose();
            _sprites?.Dispose();
            _sb?.Dispose();
            _net.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        base.Dispose(disposing);
    }
}

public static class Program
{
    public static int Main(string[] args)
    {
        NativeLibraryBootstrap.Initialize();

        if (args.Contains("--verify-assets", StringComparer.OrdinalIgnoreCase))
        {
            var pack = SpritePackLoader.Preferred;
            if (pack is null)
            {
                Console.Error.WriteLine("[Slopia.Client] Nenhum pacote de sprites encontrado em PixelArt/ ou data/sprites/otsp/.");
                return 1;
            }

            var vfx = ProceduralSkillVfxSynthesizer.SynthesizeSheet(
                new SkillVisualSpec(ProceduralVfxArchetype.SlashArc, "#FF5722", "#FFC107", "#FFFFFF", 1337));

            var vfxManifestCount = 0;
            var vfxDir = Path.Combine(Directory.GetCurrentDirectory(), "data", "sprites", "vfx");
            if (Directory.Exists(vfxDir))
                vfxManifestCount = Directory.GetFiles(vfxDir, "*.png").Length;
            Console.WriteLine($"[Slopia.Client] Assets OK | Items={pack.ItemCount} | Outfits={pack.OutfitCount} | Sprites={pack.SpriteCount} | ProceduralVfx={vfx.Width}x{vfx.Height} | AnimeHdVfxPngs={vfxManifestCount}");
            return 0;
        }

        using var game = new SlopiaRealtimeGame();
        game.Run();
        return 0;
    }
}
