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

    private const int SwMaximize = 3;
    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    private const int BaseTilePx = 32;
    private const int IntegerZoom = 2;
    private const int TilePx = BaseTilePx * IntegerZoom; // 64px (ampliaÃ§Ã£o inteira 2Ã— de 32Ã—32, sem suavizaÃ§Ã£o)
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

    private readonly GraphicsDeviceManager _graphics;
    private readonly TcpGameClient _net = new();
    private readonly TibiaClientHudState _hud;
    private readonly SkillTreeModalController _skillTreeModal = new();
    private readonly HotbarSlotConfigModalController _hotbarConfigModal = new();
    private readonly AutoCombatModalController _autoCombatModal = new();
    private readonly NpcShopModalController _npcShopModal = new();
    private readonly WaystoneModalController _waystoneModal = new();
    private readonly LoginScreenController _loginScreen = new();
    private readonly TibiaSidebarWindowManager _sidebarWindows = new();
    private readonly TibiaLightmapRenderer _lightmapRenderer = new();
    private readonly List<TibiaWorldLightSource> _frameWorldLights = [];
    private const int SidebarDockTopY = 6;
    private const int SidebarFooterHeight = 68;
    private int SidebarFooterTopY => Math.Max(120, ViewportH - SidebarFooterHeight);
    private int SidebarButtonsRow1Y => SidebarFooterTopY + 6;
    private int SidebarButtonsRow2Y => SidebarFooterTopY + 36;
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
    private Rectangle[] _archonSixPathsRects = [];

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
        Window.Title = "Slopia â€” MMORPG 2D Tempo Real (Interface Estilo Tibia)";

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
        else if (_hud.InWorld && _waystoneModal.IsOpen)
        {
            var wsPkt = _waystoneModal.HandleInput(kb, _prevKb, mouse, _prevMouse, _hud, _nowSec);
            if (wsPkt is not null)
                _ = _net.SendAsync(wsPkt);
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
            if (_sidebarWindows.IsContextMenuOpen)
            {
                _sidebarWindows.CloseContextMenu();
            }
            else if (_hud.InWorld && _hud.IsTypingChat)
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
        // e rastreador de hover sobre itens (Mochila, Paperdoll, Loja de NPC, Hotbar, ChÃ£o)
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
                else if (_sidebarWindows.GetHoveredItem(mouse.Position, _hud, SidebarDockTopY, SidebarFooterTopY) is { } winHoveredItem)
                {
                    hoveredItem = winHoveredItem;
                }
                else if (mouse.X >= 0 && mouse.X < CurrentMapWidth && mouse.Y >= 0 && mouse.Y < CurrentMapHeight &&
                         !_sidebarWindows.IsPointOverFloatingWindow(mouse.Position) &&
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
        _waystoneModal.Close();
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
        // 0. Modo de digitaÃ§Ã£o no Console de Chat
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

        // Atalho [K] abre/fecha a janela da Skill Tree; [P] abre aba de Atributos; [O] abre Combate AutomÃ¡tico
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
        if (_hud.PendingOpenWaystoneModal)
        {
            _hud.PendingOpenWaystoneModal = false;
            _waystoneModal.Open();
        }

        if (IsNewKeyPress(kb, Keys.O))
        {
            _autoCombatModal.Toggle();
            return;
        }
        if (IsNewKeyPress(kb, Keys.G))
        {
            _waystoneModal.Toggle();
            return;
        }

        // Sincroniza os limites exatos da Ã¡rea visÃ­vel da tela para TAB, Shift+TAB e Battle List
        _hud.VisibleViewportHalfCols = Math.Max(4, (int)MathF.Ceiling(((float)CurrentMapWidth / TilePx) * 0.5f));
        _hud.VisibleViewportHalfRows = Math.Max(3, (int)MathF.Ceiling(((float)CurrentMapHeight / TilePx) * 0.5f));

        // Atalho [TAB] / [SHIFT+TAB]: navega apenas pelos inimigos VISÃVEIS na tela (TAB prÃ³ximo / Shift+TAB anterior)
        if (IsNewKeyPress(kb, Keys.Tab))
        {
            var shiftDown = kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift);
            var nextEnemyId = _hud.SelectNearestNonPlayerEnemyTarget(reverse: shiftDown);
            if (nextEnemyId != 0)
                _ = _net.SendAsync(new SetTargetIntentPacket(nextEnemyId));
        }

        // 1. Movimento 8-direcional com Input Buffering / Pipelining para 150 ms de latÃªncia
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

        // 2. Atalhos Ctrl+1..9 / Ctrl+0 das Skills Copiadas â€” somente quando a skill que copia skills do Yuta estÃ¡ desbloqueada!
        var ctrlDown = kb.IsKeyDown(Keys.LeftControl) || kb.IsKeyDown(Keys.RightControl);
        if (ctrlDown && _hud.HasYutaCopySkill && _hud.CopiedSkillIds.Count > 0)
        {
            Keys[] copiedTopKeys = [Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0];
            Keys[] copiedPadKeys = [Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.NumPad7, Keys.NumPad8, Keys.NumPad9, Keys.NumPad0];
            var maxBind = Math.Min(10, _hud.CopiedSkillIds.Count);
            for (var ci = 0; ci < maxBind; ci++)
            {
                if (IsNewKeyPress(kb, copiedTopKeys[ci]) || IsNewKeyPress(kb, copiedPadKeys[ci]))
                {
                    var copiedPkt = _hud.TriggerSkillById(_hud.CopiedSkillIds[ci], preferCrosshairOnTileItems: false);
                    if (copiedPkt is not null)
                        _ = _net.SendAsync(copiedPkt);
                }
            }
        }

        // 2B. Hotkeys personalizadas da Hotbar (padrÃ£o F1..F8 + 1..8 / NumPad1..8 quando nÃ£o remapeado; ignoradas quando Ctrl estÃ¡ pressionado)
        Keys[] numKeys = [Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8];
        Keys[] padKeys = [Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.NumPad7, Keys.NumPad8];
        var explicitlyBoundKeys = new HashSet<Keys>(_hud.Hotbar.Where(h => h.BoundKey != Keys.None).Select(h => h.BoundKey));
        // Atalhos dedicados Alt+1..9 da Barra Seis Caminhos (Skill 3 do Arconte da Origem)
        var altHeld = kb.IsKeyDown(Keys.LeftAlt) || kb.IsKeyDown(Keys.RightAlt);
        var shiftHeld = kb.IsKeyDown(Keys.LeftShift) || kb.IsKeyDown(Keys.RightShift);
        if (altHeld && _hud.ArchonState?.SelfHasSixPathsActive == true)
        {
            Keys[] altNums = [Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9];
            for (var si = 0; si < altNums.Length; si++)
            {
                if (IsNewKeyPress(kb, altNums[si]))
                {
                    var act = ArchonVisualRenderer.SixPathsBarButtons[si].Action;
                    _ = _net.SendAsync(new ArchonSubSkillIntentPacket(act, _hud.LockedTargetId));
                }
            }
        }

        if (!ctrlDown && !altHeld)
        {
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
                    if (shiftHeld && slot.Kind == 0 && string.Equals(slot.TargetId, "arconte_reversao", StringComparison.Ordinal))
                    {
                        _ = _net.SendAsync(new ArchonSubSkillIntentPacket(ArchonSubActionKind.TimeReversalWithSelfPosition, 0));
                    }
                    else
                    {
                        var hotPkt = _hud.TriggerHotbarSlot(i, preferCrosshairOnTileItems: false);
                        if (hotPkt is not null)
                            _ = _net.SendAsync(hotPkt);
                    }
                }
            }
        }

        // 4. InteraÃ§Ãµes de Mouse (incluindo Arrastar e Soltar InventÃ¡rio <-> ChÃ£o)
        var leftClick = mouse.LeftButton == ButtonState.Pressed && _prevMouse.LeftButton == ButtonState.Released;
        var leftReleased = mouse.LeftButton == ButtonState.Released && _prevMouse.LeftButton == ButtonState.Pressed;
        var rightClick = mouse.RightButton == ButtonState.Pressed && _prevMouse.RightButton == ButtonState.Released;

        var mapW = CurrentMapWidth;
        var mapH = CurrentMapHeight;
        var viewColsF = mapW / (float)TilePx;
        var viewRowsF = mapH / (float)TilePx;
        var self = _hud.Entities.GetValueOrDefault(_hud.SelfEntityId);
        var sideXForDrag = mapW;

        // 4.00 Clique nos botões da Barra Condicional Seis Caminhos (Skill 3 do Arconte da Origem)
        if (leftClick && _hud.ArchonState?.SelfHasSixPathsActive == true && _archonSixPathsRects.Length > 0)
        {
            for (var si = 0; si < Math.Min(_archonSixPathsRects.Length, ArchonVisualRenderer.SixPathsBarButtons.Length); si++)
            {
                if (_archonSixPathsRects[si].Contains(mouse.X, mouse.Y))
                {
                    var act = ArchonVisualRenderer.SixPathsBarButtons[si].Action;
                    _ = _net.SendAsync(new ArchonSubSkillIntentPacket(act, _hud.LockedTargetId));
                    return;
                }
            }
        }

        // 4.0 AtualizaÃ§Ã£o de Arrastar e Soltar (InventÃ¡rio <-> ChÃ£o)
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
                             (_sidebarWindows.IsPointOverInventoryWindow(mouse.Position) || (mouse.X >= sideXForDrag && mouse.Y >= SidebarDockTopY && mouse.Y < SidebarFooterTopY)))
                    {
                        _ = _net.SendAsync(new PickupGroundItemIntentPacket(dragId));
                    }
                    return;
                }

                // Clique curto sem arrastar no inventÃ¡rio -> mantÃ©m comportamento normal (equipar / usar)
                if (!wasDragged && dragKind == DragSourceKind.InventoryItem &&
                    slotIndex >= 0 && slotIndex < _hud.BackpackItems.Count)
                {
                    TriggerBackpackSlotInteraction(_hud.BackpackItems[slotIndex], rightClick: false);
                }
                return;
            }

            ClearItemDragState();
        }

        // 4.0B Janelas mÃ³veis/redimensionÃ¡veis estilo Tibia (encaixadas na sidebar ou flutuantes sobre o mapa)
        var winAction = _sidebarWindows.HandleInput(mouse, _prevMouse, _hud, mapW, SidebarWidth, SidebarDockTopY, ViewportW, ViewportH, SidebarFooterTopY);
        if (winAction.PacketToSend is not null)
            _ = _net.SendAsync(winAction.PacketToSend);
        if (winAction.StartDragBackpackSlotIndex >= 0 && winAction.StartDragBackpackSlotIndex < _hud.BackpackItems.Count)
        {
            var item = _hud.BackpackItems[winAction.StartDragBackpackSlotIndex];
            var sprId = _hud.Content.Items.TryGetValue(item.TemplateId, out var tmpl) ? tmpl.SpriteItemId : (ushort)2886;
            _dragKind = DragSourceKind.InventoryItem;
            _dragId = item.InstanceId;
            _dragSpriteItemId = sprId;
            _dragQuantity = item.Quantity;
            _dragInventorySlotIndex = winAction.StartDragBackpackSlotIndex;
            _dragStartMouse = new Point(mouse.X, mouse.Y);
            _dragActive = false;
            return;
        }
        if (winAction.RightClickBackpackSlotIndex >= 0 && winAction.RightClickBackpackSlotIndex < _hud.BackpackItems.Count)
        {
            TriggerBackpackSlotInteraction(_hud.BackpackItems[winAction.RightClickBackpackSlotIndex], rightClick: true);
            return;
        }
        if (winAction.ConsumedPointer)
            return;

        if (!leftClick && !rightClick)
            return;

        // 4A. Clique no Mapa (ignora cliques sobre Buffs/Passivas no canto superior esquerdo)
        if (self is not null && mouse.X >= 0 && mouse.X < mapW && mouse.Y >= 0 && mouse.Y < mapH)
        {
            if (TryGetHoveredActiveEffect(mouse.Position) is not null)
                return;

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

            // Clique em NPC Comerciante, sua cabeÃ§a 2.5D ou em sua Bancada de ComÃ©rcio -> abre a loja da categoria!
            var clickedStall = WorldZonesAndTradeLayout.FindStallAtTile(clickedTile);
            if (clickedStall is null && clickedActor is not null)
            {
                clickedStall = WorldZonesAndTradeLayout.MerchantStalls.FirstOrDefault(s =>
                    s.NpcPosition == clickedActor.LogicalPos ||
                    string.Equals(s.DisplayName, clickedActor.RawNameOrKey, StringComparison.Ordinal));
            }
            if (clickedStall is not null)
            {
                _ = _net.SendAsync(new NpcShopActionIntentPacket(clickedStall.NpcId, ActionKind: 0, string.Empty, 0));
                return;
            }

            // Clique em corpo fÃ­sico adjacente no chÃ£o -> saqueia!
            var clickedCorpse = _hud.Corpses.Values.FirstOrDefault(c =>
                c.Position == clickedTile && c.Position.ChebyshevDistance2D(self.LogicalPos) <= 1);
            if (clickedCorpse is not null && (leftClick || (rightClick && clickedActor is null)))
            {
                _ = _net.SendAsync(new LootCorpseIntentPacket(clickedCorpse.CorpseId));
                return;
            }

            // Item solto no chÃ£o: clicar e arrastar com botÃ£o esquerdo para a mochila pega o item (ou clique direito rÃ¡pido se sem ator)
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
        if (!leftClick)
            return;

        // BotÃµes principais abaixo das informaÃ§Ãµes do personagem: Skills [K], Atributos [P], AutomÃ¡tico [O]
        if (GetSkillTreeBtnRect(sideX).Contains(mouse.X, mouse.Y))
        {
            _skillTreeModal.Toggle(targetTab: 0);
            return;
        }
        if (GetAttributesBtnRect(sideX).Contains(mouse.X, mouse.Y))
        {
            _skillTreeModal.Toggle(targetTab: 1);
            return;
        }
        if (GetAutoConfigBtnRect(sideX).Contains(mouse.X, mouse.Y))
        {
            _autoCombatModal.Toggle();
            return;
        }
        if (GetWaystoneBtnRect(sideX).Contains(mouse.X, mouse.Y))
        {
            _waystoneModal.Toggle();
            return;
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

        // Renderiza diretamente no backbuffer inteiro (100% sem tarjas pretas em qualquer resoluÃ§Ã£o)
        GraphicsDevice.Clear(new Color(18, 20, 26));

        _sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

        if (!_hud.InWorld)
        {
            _loginScreen.Draw(_sb, _font, _sprites, _hud.Content, ViewportW, ViewportH);
        }
        else
        {
            DrawWorldViewport(_sb, _font, _sprites);
            DrawTopLeftActiveEffectsBar(_sb, _font, _sprites);
            DrawHotbarStrip(_sb, _font, _sprites);
            DrawChatAndServerLogConsole(_sb, _font, _sprites);
            DrawTibiaRightSidebar(_sb, _font, _sprites);
            _sidebarWindows.DrawFloatingWindows(
                _sb, _font, _sprites, _hud, Mouse.GetState(), ViewportW, ViewportH,
                highlightInventoryDropTarget: _dragActive && _dragKind == DragSourceKind.GroundItem,
                draggedBackpackSlotIndex: _dragActive && _dragKind == DragSourceKind.InventoryItem ? _dragInventorySlotIndex : -1,
                nowSec: _nowSec);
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
            if (_waystoneModal.IsOpen)
                _waystoneModal.Draw(_sb, _font, _sprites, _hud, ViewportW, ViewportH, _nowSec);

            var hoveredCopiedTabSkill = !_skillTreeModal.IsOpen && !_autoCombatModal.IsOpen && !_hotbarConfigModal.IsOpen && !_waystoneModal.IsOpen && !_settingsMenuOpen && _hud.ActiveNpcShop is null
                ? _sidebarWindows.GetHoveredCopiedSkill(Mouse.GetState().Position, _hud, SidebarDockTopY, SidebarFooterTopY)
                : null;
            var hoveredPorao = !_skillTreeModal.IsOpen && !_autoCombatModal.IsOpen && !_hotbarConfigModal.IsOpen && !_waystoneModal.IsOpen && !_settingsMenuOpen && _hud.ActiveNpcShop is null
                ? _sidebarWindows.GetHoveredPoraoRelic(Mouse.GetState().Position, _hud, SidebarDockTopY, SidebarFooterTopY)
                : null;
            var hoveredBuff = !_skillTreeModal.IsOpen && !_autoCombatModal.IsOpen && !_hotbarConfigModal.IsOpen && !_waystoneModal.IsOpen && !_settingsMenuOpen && _hud.ActiveNpcShop is null
                ? TryGetHoveredActiveEffect(Mouse.GetState().Position)
                : null;
            if (!string.IsNullOrEmpty(hoveredCopiedTabSkill))
            {
                SkillTreePresentationHelper.DrawSkillHoverTooltip(
                    _sb, _font, _sprites, _hud, hoveredCopiedTabSkill, Mouse.GetState().Position, ViewportW, ViewportH);
            }
            else if (hoveredPorao is { } hPorao)
            {
                DrawHoveredPoraoRelicTooltip(_sb, _font, _sprites, hPorao.Entry, hPorao.SlotIndex, Mouse.GetState().Position);
            }
            else if (hoveredBuff is not null)
            {
                DrawHoveredActiveEffectTooltip(_sb, _font, _sprites, hoveredBuff, Mouse.GetState().Position);
            }
            else if (!_skillTreeModal.IsOpen && !_waystoneModal.IsOpen && !_settingsMenuOpen && !string.IsNullOrEmpty(_hud.ActiveOutsideSkillTooltipId))
            {
                SkillTreePresentationHelper.DrawSkillHoverTooltip(
                    _sb, _font, _sprites, _hud, _hud.ActiveOutsideSkillTooltipId, Mouse.GetState().Position, ViewportW, ViewportH);
            }
            else if (!_skillTreeModal.IsOpen && !_waystoneModal.IsOpen && !_settingsMenuOpen && _hud.ActiveItemTooltipTarget is { } activeItemTip)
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

    private void DrawHoveredPoraoRelicTooltip(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        PoraoRelicWireEntry entry,
        int slotIndex,
        Point mousePos)
    {
        var layout = TooltipLayoutEngine.BuildPoraoRelicTooltipLayout(
            entry,
            slotIndex,
            _hud.PoraoRelics.Count,
            _hud.PoraoNextReplaceSlotIndex,
            _hud.Content,
            mousePos,
            ViewportW,
            ViewportH);
        if (layout is null)
            return;

        var borderCol = entry.GlitchSeed != 0 ? new Color(0, 255, 190) : TibiaUiTheme.TextGold;
        TooltipLayoutEngine.DrawLayout(sb, font, sprites, layout, borderCol);
    }

    private Rectangle GetSkillTreeBtnRect(int sideX) => new(sideX + 8, SidebarButtonsRow1Y, (SidebarWidth - 22) / 2, 26);
    private Rectangle GetAttributesBtnRect(int sideX)
    {
        var w = (SidebarWidth - 22) / 2;
        return new Rectangle(sideX + 8 + w + 6, SidebarButtonsRow1Y, (SidebarWidth - 16) - w - 6, 26);
    }
    private Rectangle GetAutoConfigBtnRect(int sideX) => new(sideX + 8, SidebarButtonsRow2Y, 240, 26);
    private Rectangle GetWaystoneBtnRect(int sideX) => new(sideX + 8 + 240 + 6, SidebarButtonsRow2Y, (SidebarWidth - 16) - 246, 26);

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

        // BotÃµes inferiores (desenhados antes dos dropdowns para que os dropdowns fiquem por cima)
        DrawMenuButton(sb, font, sprites, layout.ContinueButton, "Continuar (ESC)", active: false, danger: false, mouse);
        if (layout.LogoutButton is { } logoutRect)
            DrawMenuButton(sb, font, sprites, logoutRect, "Voltar ao Login (Salvar)", active: false, danger: false, mouse);
        DrawMenuButton(sb, font, sprites, layout.ExitButton, "Sair do Jogo", active: false, danger: true, mouse);

        // Seletor 1: Modo de Tela
        DrawDropdownHeader(sb, font, sprites, "MODO DE TELA", modeLabel, layout.DisplayModeSelector, _displayModeDropdownOpen, mouse);

        // Seletor 2: Tamanho da Letra (igual ao de Modo de Tela)
        DrawDropdownHeader(sb, font, sprites, "TAMANHO DA LETRA", fontLabel, layout.FontSizeSelector, _fontSizeDropdownOpen, mouse);

        // Dropdown aberto (desenhado por Ãºltimo para sobrepor os elementos abaixo)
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

            // Na projeÃ§Ã£o oblÃ­qua 45Â° do Tibia, toda parede fica nas bordas LESTE (Vertical) e/ou SUL (Horizontal) do SQM.
            // Logo, o chÃ£o visÃ­vel sob o SQM da parede SEMPRE corresponde ao lado NOROESTE exposto:
            //   - Parede Vertical (N-S, borda Leste)  -> copia o chÃ£o do vizinho OESTE (tx - 1, ty)!
            //   - Parede Horizontal (W-E, borda Sul)  -> copia o chÃ£o do vizinho NORTE (tx, ty - 1)!
            //   - Canto SE ou Pilar NW                -> copia o chÃ£o do vizinho NOROESTE (tx - 1, ty - 1)!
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

        // 1A. Piso Base (variaÃ§Ãµes 4Ã—4 nÃ£o-repetitivas) + Bordas OrgÃ¢nicas de Autotile (12 peÃ§as)
        // Ãgua, bordas de pÃ¢ntano/lava e cachoeiras animam em sincronia global; somente tiles visÃ­veis sÃ£o processados!
        Span<AutotileOverlayLayer> overlays = stackalloc AutotileOverlayLayer[4];
        var curZ = self.LogicalPos.Z;
        var ambientLight = TibiaClassicRenderRules.ComputeAmbientLight(curZ, _hud.WorldDayHour);
        var needsLightmap = curZ < 0 || ambientLight < 0.99f;
        _frameWorldLights.Clear();
        if (needsLightmap)
        {
            // Visibilidade pessoal natural estilo Tibia (branco neutro fiel Ã s cores das sprites, zero cÃ­rculo amarelo!)
            _frameWorldLights.Add(new TibiaWorldLightSource(
                self.RenderPos.X + 0.5f,
                self.RenderPos.Y + 0.5f,
                RadiusTiles: 4.5f,
                R: 1.00f,
                G: 0.99f,
                B: 0.96f,
                Intensity: 0.88f));
        }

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

                if (needsLightmap)
                {
                    TryCollectTileWorldLight(tx, ty, curZ, cell, terrain, _nowSec, _frameWorldLights);
                }
            }
        }

        // 1B. Estruturas 2.5D, Portas Orientadas, Pilares, Escadas, Rampas e Objetos Causais / Ãrvores 2Ã—2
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
                    // Penhasco 3D real de montanha (cinza 4468..4471 ou vulcÃ¢nico 1026..1029) â€” jamais piso plano!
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
                    // Toda parede invocada por magia usa a sprite clÃ¡ssica da Magic Wall do Tibia (ID 2129 animada)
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
                    // Fogueiras, tochas e armadilhas comeÃ§am em quadros diferentes por coordenada! VegetaÃ§Ã£o balanÃ§a suavemente!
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

        // 2. Corpos FÃ­sicos com Loot e Itens Soltos no ChÃ£o (iluminados junto com o cenÃ¡rio no passe multiplicativo 4B!)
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

        // 3. DomÃ­nios Anime no ChÃ£o/Arena (Vazio Ilimitado cÃ³smico & SantuÃ¡rio Malevolente colossal)
        var animNowSec = _nowSec < _hud.HitstopUntilSec ? _hud.HitstopUntilSec - 0.09 : _nowSec;
        CinematicAnimeVfxRenderer.DrawDomainsUnderEntities(
            sb, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);
        ArchonVisualRenderer.DrawUnderEntities(
            sb, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);
        PoraoPhysicsRenderer.DrawGroundCreepsAndReticles(
            sb, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);

        // 3B. PÃ³s-imagens (Godspeed), NÃºcleos Opacos (FaÃ­sca Negra / Pilar Negro) e Barras de CanalizaÃ§Ã£o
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

        // 4A. Entidades Ordenadas por Y (sprites de herÃ³is, monstros, NPCs, invocaÃ§Ãµes e familiares â€” iluminados junto com o mundo!)
        var visibleFloorEntities = _hud.Entities.Values
            .Where(e => e.LogicalPos.Z == self.LogicalPos.Z)
            .OrderBy(e => e.RenderPos.Y)
            .ThenBy(e => e.RenderPos.X)
            .ToList();

        foreach (var ent in visibleFloorEntities)
        {
            var sx = (int)MathF.Round(ent.RenderPos.X * TilePx) - camLeftPx;
            var sy = (int)MathF.Round(ent.RenderPos.Y * TilePx) - camTopPx;
            var footW = ent.FootprintW * TilePx;
            var footH = ent.FootprintH * TilePx;
            if (sx + footW < 0 || sy + footH < 0 || sx >= mapW || sy >= mapH)
                continue;

            var isWalkingAnim = ent.StepTotalSec > 0 || ent.WalkAnimHoldRemainingSec > 0;
            var walkPhase = isWalkingAnim ? (((int)(_nowSec * 9.0) & 3) | 1) : 0;
            if (ent.OutfitId >= 9001 && ent.OutfitId <= 9999 &&
                sprites.TryGetHdCreatureFrame(ent.OutfitId, walkPhase, out var customSumTex, out var customSrcRect, out var drawScaleSqm))
            {
                var hdDrawW = Math.Max((int)Math.Round(TilePx * 0.85), (int)Math.Round(TilePx * drawScaleSqm));
                var hdDrawH = hdDrawW;
                var flip = ent.Facing.ToCardinalFacing() == GridDirection.East ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                var dstRect = new Rectangle(sx + ((footW - hdDrawW) / 2), sy + footH - hdDrawH, hdDrawW, hdDrawH);
                if (customSrcRect.Width >= 128)
                {
                    sb.End();
                    sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
                    sb.Draw(customSumTex, dstRect, customSrcRect, Color.White, 0f, Vector2.Zero, flip, 0f);
                    sb.End();
                    sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
                }
                else
                {
                    sb.Draw(customSumTex, dstRect, customSrcRect, Color.White, 0f, Vector2.Zero, flip, 0f);
                }
            }
            else
            {
                var outfitTex = sprites.GetOutfitTexture(ent.OutfitId, ent.Facing, walkPhase);
                var drawW = Math.Max(TilePx, (outfitTex.Width / 32) * TilePx);
                var drawH = Math.Max(TilePx, (outfitTex.Height / 32) * TilePx);
                var entTint = (ent.EntityId == _hud.SelfEntityId && _hud.ArchonState?.SelfIsTrueInvisible == true)
                    ? new Color(235, 242, 255) * 0.36f
                    : Color.White;
                sb.Draw(outfitTex, new Rectangle(sx + footW - drawW, sy + footH - drawH, drawW, drawH), entTint);
            }

            // Familiares Visuais do PorÃ£o (Incubus, Psy Fly, Twisted Pair, Orbitais e Seguidores) + Aura do Manto Sagrado!
            if (ent.EntityId == _hud.SelfEntityId)
            {
                var pCenterX = sx + (footW * 0.5f);
                var pCenterY = sy + (footH * 0.5f);

                if (_hud.HolyMantleShieldUp)
                {
                    var mPulse = 0.72f + (0.28f * MathF.Sin((float)(_nowSec * 5.0)));
                    var mRad = (int)(TilePx * 0.72f);
                    sb.Draw(sprites.CircleRing, new Rectangle((int)(pCenterX - mRad), (int)(pCenterY - mRad), mRad * 2, mRad * 2), new Color(165, 232, 255) * (0.68f * mPulse));
                }

                if (_hud.ActivePoraoFamiliars.Count > 0)
                {
                    var orbitals = new List<PoraoFamiliarVisualWireEntry>();
                    var flankers = new List<PoraoFamiliarVisualWireEntry>();
                    var followers = new List<PoraoFamiliarVisualWireEntry>();
                    foreach (var fam in _hud.ActivePoraoFamiliars)
                    {
                        var kind = (PoraoFamiliarKind)fam.FamiliarKind;
                        if (kind is PoraoFamiliarKind.PsyFly or PoraoFamiliarKind.OrbitalShield)
                            orbitals.Add(fam);
                        else if (kind == PoraoFamiliarKind.TwistedPair)
                            flankers.Add(fam);
                        else
                            followers.Add(fam);
                    }

                    const int famDrawPx = 28;
                    // 1. Orbitais (Psy Fly, Halo of Flies, Cube of Meat, Guardian Angel, etc.) orbitando suavemente!
                    for (var oi = 0; oi < orbitals.Count; oi++)
                    {
                        var fam = orbitals[oi];
                        var ang = (float)(_nowSec * 2.6 + (oi * (Math.PI * 2.0 / Math.Max(1, orbitals.Count))));
                        var orbRadius = TilePx * 0.88f;
                        var fx = pCenterX + (MathF.Cos(ang) * orbRadius);
                        var fy = pCenterY + (MathF.Sin(ang) * orbRadius * 0.78f);
                        var bob = MathF.Sin((float)(_nowSec * 7.0 + oi)) * 2.0f;
                        sb.Draw(sprites.CircleFilled, new Rectangle((int)(fx - 9), (int)(fy + 8), 18, 6), new Color(0, 0, 0, 95));
                        if ((PoraoFamiliarKind)fam.FamiliarKind == PoraoFamiliarKind.PsyFly)
                            sb.Draw(sprites.SoftRadialGlow, new Rectangle((int)(fx - 18), (int)(fy - 18 + bob), 36, 36), new Color(217, 70, 239) * 0.42f);
                        var fTex = sprites.GetPoraoRelicTexture(fam.RelicId);
                        sb.Draw(fTex, new Rectangle((int)(fx - (famDrawPx * 0.5f)), (int)(fy - (famDrawPx * 0.5f) + bob), famDrawPx, famDrawPx), Color.White);
                    }

                    // 2. Flanqueadores (Twisted Pair) nos lados esquerdo e direito do jogador!
                    var (fDirX, fDirY) = ent.Facing.ToCardinalFacing() switch
                    {
                        GridDirection.North => (0f, -1f),
                        GridDirection.South => (0f, 1f),
                        GridDirection.East => (1f, 0f),
                        GridDirection.West => (-1f, 0f),
                        _ => (0f, 1f)
                    };
                    var sideDirX = -fDirY;
                    var sideDirY = fDirX;
                    for (var fli = 0; fli < flankers.Count; fli++)
                    {
                        var sign = (fli % 2 == 0) ? -1f : 1f;
                        var tier = 1 + (fli / 2);
                        var fx = pCenterX + (sideDirX * TilePx * (0.64f * tier) * sign);
                        var fy = pCenterY + (sideDirY * TilePx * (0.64f * tier) * sign);
                        var bob = MathF.Sin((float)(_nowSec * 6.5 + fli * 1.4)) * 2.5f;
                        sb.Draw(sprites.CircleFilled, new Rectangle((int)(fx - 9), (int)(fy + 9), 18, 6), new Color(0, 0, 0, 95));
                        var fTex = sprites.GetPoraoRelicTexture(flankers[fli].RelicId);
                        sb.Draw(fTex, new Rectangle((int)(fx - (famDrawPx * 0.5f)), (int)(fy - (famDrawPx * 0.5f) + bob), famDrawPx, famDrawPx), Color.White);
                    }

                    // 3. Seguidores (Incubus, Brother Bobby, Lil Brimstone, Seraphim, etc.) em fila atrÃ¡s do jogador!
                    for (var fi = 0; fi < followers.Count; fi++)
                    {
                        var rowIdx = (fi / 3) + 1;
                        var lane = (fi % 3) switch { 0 => 0f, 1 => -1f, _ => 1f };
                        var fx = pCenterX - (fDirX * TilePx * (0.68f * rowIdx)) + (sideDirX * TilePx * 0.52f * lane);
                        var fy = pCenterY - (fDirY * TilePx * (0.68f * rowIdx)) + (sideDirY * TilePx * 0.52f * lane);
                        var bob = MathF.Sin((float)(_nowSec * 5.8 + fi * 1.15)) * 2.8f;
                        sb.Draw(sprites.CircleFilled, new Rectangle((int)(fx - 9), (int)(fy + 9), 18, 6), new Color(0, 0, 0, 95));
                        var fTex = sprites.GetPoraoRelicTexture(followers[fi].RelicId);
                        sb.Draw(fTex, new Rectangle((int)(fx - (famDrawPx * 0.5f)), (int)(fy - (famDrawPx * 0.5f) + bob), famDrawPx, famDrawPx), Color.White);
                    }
                }
            }
        }

        // 4A-LIGHT. Passe de IluminaÃ§Ã£o Multiplicativa ClÃ¡ssica Estilo Tibia (DstColor * SrcColor + bilinear GPU):
        // ilumina chÃ£o, paredes, objetos e criaturas mantendo 100% das cores originais onde hÃ¡ luz (zero cÃ­rculo amarelo!),
        // e deixando barras de vida, nomes, placas e VFX aditivos nÃ­tidos por cima!
        if (needsLightmap)
        {
            // Fontes dinÃ¢micas de luz vindas de magias, domÃ­nios e projÃ©teis no andar atual!
            foreach (var dom in _hud.ActiveDomains)
            {
                if (dom.Center.Z != curZ) continue;
                var c = NpcShopModalController.ParseHexColor(dom.PrimaryColorHex, new Color(180, 140, 255));
                _frameWorldLights.Add(new TibiaWorldLightSource(
                    dom.Center.X + 0.5f, dom.Center.Y + 0.5f,
                    Math.Clamp(dom.RadiusSqm + 2.5f, 4f, 12f),
                    c.R / 255f, c.G / 255f, c.B / 255f, 0.85f));
            }
            var vfxLightsAdded = 0;
            foreach (var cv in _hud.ActiveCinematicVfx)
            {
                if (vfxLightsAdded >= 12) break;
                if (cv.Packet.OriginTile.Z != curZ) continue;
                var tx = cv.Packet.TargetTile.X + 0.5f;
                var ty = cv.Packet.TargetTile.Y + 0.5f;
                if (tx < minTileX - 4 || tx > maxTileX + 4 || ty < minTileY - 4 || ty > maxTileY + 4)
                    continue;
                var c = NpcShopModalController.ParseHexColor(cv.Packet.TintHex ?? "#D8EEFF", new Color(216, 238, 255));
                _frameWorldLights.Add(new TibiaWorldLightSource(
                    tx, ty,
                    3.8f, c.R / 255f, c.G / 255f, c.B / 255f, 0.72f));
                vfxLightsAdded++;
            }

            var lightMinX = minTileX - 1;
            var lightMinY = minTileY - 1;
            var lightTilesW = (maxTileX - minTileX) + 3;
            var lightTilesH = (maxTileY - minTileY) + 3;
            _lightmapRenderer.DrawMultiplicativeLightmap(
                sb, GraphicsDevice, lightMinX, lightMinY, lightTilesW, lightTilesH,
                TilePx, camLeftPx, camTopPx, mapW, mapH, curZ, _hud.WorldDayHour, _frameWorldLights);
        }

        // 4A-UI. Borda de Alvo Travado, Barras de Vida e Nomes das Entidades (sempre nÃ­tidos sobre a iluminaÃ§Ã£o, igual ao Tibia!)
        foreach (var ent in visibleFloorEntities)
        {
            var sx = (int)MathF.Round(ent.RenderPos.X * TilePx) - camLeftPx;
            var sy = (int)MathF.Round(ent.RenderPos.Y * TilePx) - camTopPx;
            var footW = ent.FootprintW * TilePx;
            var footH = ent.FootprintH * TilePx;
            if (sx + footW < 0 || sy + footH < 0 || sx >= mapW || sy >= mapH)
                continue;

            if (ent.EntityId == _hud.LockedTargetId)
                DrawBorder(sb, sprites, sx, sy, footW, footH, 3, new Color(245, 45, 45));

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

        // 4C. Placas DinÃ¢micas do Mundo Infinito (Waystones, Entradas de Hunts com Foco/NÃ­vel, Dungeons e Cidades)
        foreach (var b in _hud.WorldBanners)
        {
            if (b.Position.Z != self.LogicalPos.Z)
                continue;
            var sx = (b.Position.X * TilePx) - camLeftPx;
            var sy = (b.Position.Y * TilePx) - camTopPx;
            if (sx + (TilePx * 3) < 0 || sy + (TilePx * 2) < 0 || sx - (TilePx * 2) >= mapW || sy - (TilePx * 2) >= mapH)
                continue;

            var bCol = NpcShopModalController.ParseHexColor(b.AccentHex, new Color(100, 230, 255));
            var tw = font.MeasureWidth(b.Title, 1);
            var subW = string.IsNullOrEmpty(b.Subtitle) ? 0 : font.MeasureWidth(b.Subtitle, 1);
            var boxW = Math.Max(tw, subW) + 12;
            var boxH = string.IsNullOrEmpty(b.Subtitle) ? 18 : 30;
            var bx = sx + (TilePx / 2) - (boxW / 2);
            var by = sy - boxH - 6;
            DrawPanel(sb, sprites, bx, by, boxW, boxH, new Color(12, 16, 26, 224), bCol);
            font.DrawOutlined(sb, b.Title, bx + ((boxW - tw) / 2), by + 4, bCol, scale: 1);
            if (!string.IsNullOrEmpty(b.Subtitle))
                font.DrawOutlined(sb, b.Subtitle, bx + ((boxW - subW) / 2), by + 16, new Color(215, 220, 232), scale: 1);
        }

        // 5. ProjÃ©teis (HD 2D Anime com rotaÃ§Ã£o + fallback procedural)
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

        // 5A. ProjÃ©teis FÃ­sicos 60 FPS Interpolados do PorÃ£o (LÃ¡grimas com sombra, Fetos C Section, Bombas Dr. Fetus, Facas, Moscas, Aranhas)
        PoraoPhysicsRenderer.DrawPhysicsProjectilesAlpha(
            sb, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);

        // 5B. PASSE ADITIVO HD 2D ANIME (Additive Glow + LinearClamp): Nano Banana VFX, Feixes, Orbes MÃ³veis, Auras, ElÃ¡stico FÃ­sico + Tech X / Godhead / Tech Zero!
        sb.End();
        sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp);
        CinematicAnimeVfxRenderer.DrawAdditiveAnimeVfxAurasAndTethers(
            sb, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);
        PoraoPhysicsRenderer.DrawPhysicsProjectilesAdditive(
            sb, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);
        sb.End();
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);

        // 5C. PÃ³s-Efeito de Tela (InversÃ£o de Cor FaÃ­sca Negra, Flash ElÃ©trico, Vinhetas de DomÃ­nio) + Visuais do Arconte da Origem
        ArchonVisualRenderer.DrawOverEntitiesAndWorld(
            sb, font, sprites, _hud, self.LogicalPos.Z, camLeftPx, camTopPx, mapW, mapH, TilePx, animNowSec);
        CinematicAnimeVfxRenderer.DrawScreenPostFx(sb, sprites, _hud, mapW, mapH, _nowSec);
        ArchonVisualRenderer.DrawScreenOverlaysAndSixPathsBar(
            sb, font, sprites, _hud, mapW, mapH, _nowSec, Mouse.GetState(), out _archonSixPathsRects);

        // 6. NÃºmeros de Dano/Cura e BalÃµes de Fala Estilo Tibia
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

    private static void TryCollectTileWorldLight(
        int tx,
        int ty,
        sbyte curZ,
        RichTileCell cell,
        TerrainTileKind terrain,
        double nowSec,
        List<TibiaWorldLightSource> dst)
    {
        var cx = tx + 0.5f;
        var cy = ty + 0.5f;

        if (cell.Prop is TilePropKind.CampfireLit or TilePropKind.FlameLamppost or TilePropKind.WallTorch)
        {
            var flicker = 0.96f + (0.04f * MathF.Sin((float)((nowSec * 7.2) + (tx * 1.7) + (ty * 2.3))));
            var rad = Math.Max((float)cell.LightRadius, cell.Prop == TilePropKind.CampfireLit ? 5.6f : 5.2f);
            // Fogo autÃªntico de tocha estilo Tibia: centro claro/quente sem saturaÃ§Ã£o amarela artificial
            dst.Add(new TibiaWorldLightSource(cx, cy, rad, 1.00f, 0.91f, 0.74f, 0.96f * flicker));
            return;
        }

        if (terrain == TerrainTileKind.Lava)
        {
            var flicker = 0.95f + (0.05f * MathF.Sin((float)((nowSec * 4.5) + (tx * 0.9) + (ty * 1.3))));
            dst.Add(new TibiaWorldLightSource(cx, cy, 4.4f, 1.00f, 0.64f, 0.38f, 0.85f * flicker));
            return;
        }

        if (cell.Prop == TilePropKind.Waystone)
        {
            var pulse = 0.94f + (0.06f * MathF.Sin((float)((nowSec * 3.1) + tx + ty)));
            dst.Add(new TibiaWorldLightSource(cx, cy, 5.8f, 0.76f, 0.96f, 1.00f, 0.94f * pulse));
            return;
        }

        if (cell.Prop == TilePropKind.DungeonShortcutPortal || terrain is TerrainTileKind.TeleportPortal or TerrainTileKind.MagicWall)
        {
            var rad = terrain == TerrainTileKind.MagicWall ? 3.5f : 4.6f;
            dst.Add(new TibiaWorldLightSource(cx, cy, rad, 0.72f, 0.90f, 1.00f, 0.88f));
            return;
        }

        if (cell.Prop == TilePropKind.TreasureChest && curZ < 0)
        {
            dst.Add(new TibiaWorldLightSource(cx, cy, 3.2f, 1.00f, 0.93f, 0.76f, 0.65f));
            return;
        }

        if (curZ < 0 && terrain is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown)
        {
            dst.Add(new TibiaWorldLightSource(cx, cy, 3.4f, 0.88f, 0.92f, 1.00f, 0.72f));
            return;
        }

        if (cell.LightRadius > 0)
        {
            dst.Add(new TibiaWorldLightSource(cx, cy, Math.Max(2.8f, (float)cell.LightRadius), 0.98f, 0.94f, 0.86f, 0.78f));
        }
    }

    private readonly List<(Rectangle Rect, ClientActiveEffectView Effect)> _topLeftEffectHitboxes = [];

    private ClientActiveEffectView? TryGetHoveredActiveEffect(Point mousePos)
    {
        for (var i = 0; i < _topLeftEffectHitboxes.Count; i++)
        {
            if (_topLeftEffectHitboxes[i].Rect.Contains(mousePos))
                return _topLeftEffectHitboxes[i].Effect;
        }
        return null;
    }

    private void DrawTopLeftActiveEffectsBar(SpriteBatch sb, TibiaMiniFont font, GpuSpriteCache sprites)
    {
        _topLeftEffectHitboxes.Clear();
        if (_hud.ActiveEffects.Count == 0)
            return;

        const int boxSize = 44;
        const int gap = 6;
        const int startX = 10;
        const int startY = 10;
        var mapW = CurrentMapWidth;
        var maxPerRow = Math.Max(1, Math.Min(10, (mapW - (startX * 2)) / (boxSize + gap)));
        var mousePos = Mouse.GetState().Position;

        var visibleIndex = 0;
        for (var i = 0; i < _hud.ActiveEffects.Count; i++)
        {
            var eff = _hud.ActiveEffects[i];
            if (eff.IsTimed && eff.GetRemainingSec(_nowSec) <= 0.02)
                continue;

            var col = visibleIndex % maxPerRow;
            var row = visibleIndex / maxPerRow;
            visibleIndex++;

            var bx = startX + (col * (boxSize + gap));
            var by = startY + (row * (boxSize + gap));
            var rect = new Rectangle(bx, by, boxSize, boxSize);
            _topLeftEffectHitboxes.Add((rect, eff));

            var accent = NpcShopModalController.ParseHexColor(eff.Wire.AccentColorHex, new Color(56, 189, 248));
            var hovered = rect.Contains(mousePos);

            // Fundo escuro contrastante do quadradinho
            var fillBg = eff.Wire.Category switch
            {
                2 => new Color(16, 42, 46, 228), // Ativa Passiva (Toggle)
                1 => new Color(34, 20, 48, 228), // Passiva Pura
                _ => new Color(18, 22, 34, 228)  // Buff TemporÃ¡rio
            };
            sb.Draw(sprites.WhitePixel, rect, hovered ? new Color(36, 44, 62, 242) : fillBg);

            // Ãcone HD da skill (quando houver IconSkillId) ou emblema estilizado
            var innerIconRect = new Rectangle(bx + 5, by + 5, boxSize - 10, boxSize - 10);
            if (!string.IsNullOrWhiteSpace(eff.Wire.IconSkillId) &&
                _hud.Content.Skills.TryGetValue(eff.Wire.IconSkillId, out var iconSkill))
            {
                var (vfxSheet, vfxSrc0, _, _, _) = sprites.GetSkillVisualSheetAndFrame0(iconSkill.Visual);
                sb.Draw(vfxSheet, innerIconRect, vfxSrc0, Color.White);
            }
            else
            {
                sb.Draw(sprites.WhitePixel, new Rectangle(bx + 7, by + 7, boxSize - 14, boxSize - 14), new Color(accent.R, accent.G, accent.B, (byte)55));
                var glyph = eff.Wire.EffectId switch
                {
                    "buff_shield" => "ESC",
                    "buff_haste" => "VEL",
                    "buff_domain_counter" => "DOM",
                    "buff_parry" => "PAR",
                    "buff_jackpot" => "777",
                    _ => "BUF"
                };
                var gw = font.MeasureWidth(glyph, 1);
                font.DrawOutlined(sb, glyph, bx + ((boxSize - gw) / 2), by + 13, accent, scale: 1);
            }

            // Barra de progresso perimetral em volta do quadradinho (comeÃ§a cheia e diminui sentido horÃ¡rio atÃ© 0!)
            var ratio01 = eff.GetRemainingRatio01(_nowSec);
            var barColor = eff.Wire.Category == 2
                ? Color.Lerp(accent, new Color(255, 224, 96), (float)(0.5 + (0.5 * Math.Sin(_nowSec * 5.0))))
                : accent;
            DrawSquarePerimeterProgressBar(sb, sprites, rect, thickness: 3, fill01: ratio01, barColor, new Color(26, 30, 42, 230));

            // Faixa discreta no rodapÃ© do quadradinho indicando tempo restante / ON / PAS
            string badgeText;
            Color badgeColor;
            if (eff.IsTimed)
            {
                var rem = eff.GetRemainingSec(_nowSec);
                badgeText = rem >= 10.0 ? $"{(int)Math.Ceiling(rem)}s" : $"{rem:0.0}s";
                badgeColor = rem <= 3.0 ? new Color(255, 130, 130) : Color.White;
            }
            else if (eff.Wire.Category == 2)
            {
                badgeText = "ON";
                badgeColor = new Color(115, 255, 210);
            }
            else
            {
                badgeText = "PAS";
                badgeColor = new Color(220, 180, 255);
            }

            var tagBg = new Rectangle(bx + 3, by + boxSize - 14, boxSize - 6, 11);
            sb.Draw(sprites.WhitePixel, tagBg, new Color(10, 12, 18, 210));
            var tw = font.MeasureWidth(badgeText, 1);
            font.DrawOutlined(sb, badgeText, bx + Math.Max(4, (boxSize - tw) / 2), by + boxSize - 13, badgeColor, scale: 1);
        }
    }

    /// <summary>
    /// Desenha uma barra de progresso contÃ­nua em volta de todo o perÃ­metro de um quadradinho (sentido horÃ¡rio,
    /// comeÃ§ando do topo-centro em 100% cheia e diminuindo suavemente atÃ© 0% conforme o buff expira).
    /// </summary>
    private static void DrawSquarePerimeterProgressBar(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        Rectangle rect,
        int thickness,
        float fill01,
        Color fillColor,
        Color trackColor)
    {
        var t = Math.Max(1, thickness);
        var w = rect.Width;
        var h = rect.Height;

        // Trilha escura de fundo nos 4 lados
        sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Y, w, t), trackColor);
        sb.Draw(sprites.WhitePixel, new Rectangle(rect.Right - t, rect.Y, t, h), trackColor);
        sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Bottom - t, w, t), trackColor);
        sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Y, t, h), trackColor);

        var clamped = Math.Clamp(fill01, 0f, 1f);
        if (clamped <= 0.001f)
            return;

        if (clamped >= 0.999f)
        {
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Y, w, t), fillColor);
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.Right - t, rect.Y, t, h), fillColor);
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Bottom - t, w, t), fillColor);
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Y, t, h), fillColor);
            return;
        }

        // PerÃ­metro total dividido em 5 segmentos horÃ¡rios a partir do topo-centro
        var halfTop = w / 2f;
        var totalPerimeter = (2f * w) + (2f * h);
        var rem = clamped * totalPerimeter;

        // 1. Topo-direita (centro -> canto superior direito)
        var s1 = Math.Min(rem, halfTop);
        if (s1 > 0f)
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.X + (int)halfTop, rect.Y, Math.Max(1, (int)MathF.Ceiling(s1)), t), fillColor);
        rem -= s1;
        if (rem <= 0f) return;

        // 2. Lateral direita (topo -> base)
        var s2 = Math.Min(rem, h);
        if (s2 > 0f)
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.Right - t, rect.Y, t, Math.Max(1, (int)MathF.Ceiling(s2))), fillColor);
        rem -= s2;
        if (rem <= 0f) return;

        // 3. Base (direita -> esquerda)
        var s3 = Math.Min(rem, w);
        if (s3 > 0f)
        {
            var len = Math.Max(1, (int)MathF.Ceiling(s3));
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.Right - len, rect.Bottom - t, len, t), fillColor);
        }
        rem -= s3;
        if (rem <= 0f) return;

        // 4. Lateral esquerda (base -> topo)
        var s4 = Math.Min(rem, h);
        if (s4 > 0f)
        {
            var len = Math.Max(1, (int)MathF.Ceiling(s4));
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Bottom - len, t, len), fillColor);
        }
        rem -= s4;
        if (rem <= 0f) return;

        // 5. Topo-esquerda (canto superior esquerdo -> topo-centro)
        var s5 = Math.Min(rem, halfTop);
        if (s5 > 0f)
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Y, Math.Max(1, (int)MathF.Ceiling(s5)), t), fillColor);
    }

    private void DrawHoveredActiveEffectTooltip(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        ClientActiveEffectView eff,
        Point mousePos)
    {
        var accent = NpcShopModalController.ParseHexColor(eff.Wire.AccentColorHex, new Color(56, 189, 248));
        var layout = TooltipLayoutEngine.BuildActiveEffectTooltipLayout(eff, _hud.Content, _nowSec, mousePos, ViewportW, ViewportH);
        TooltipLayoutEngine.DrawLayout(sb, font, sprites, layout, accent);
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

        // Caixa afundada clÃ¡ssica do Console do Tibia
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
        var curMouse = Mouse.GetState();

        // Fundo da barra lateral direita inteira
        TibiaUiTheme.DrawStoneBackdrop(sb, sprites, new Rectangle(sideX, 0, SidebarWidth, ViewportH));

        // Janelas encaixadas estilo Tibia (Mapa -> Status -> Equipamentos -> Atributos -> InventÃ¡rio + abas especiais condicionais)
        // Desenhadas ANTES do rodapÃ© fixo para que, ao rolar a pilha, janelas passando por baixo fiquem limpas atrÃ¡s dos botÃµes!
        _sidebarWindows.DrawDockedWindows(
            sb, font, sprites, _hud, curMouse, sideX, SidebarWidth, SidebarDockTopY, ViewportW, ViewportH,
            highlightInventoryDropTarget: _dragActive && _dragKind == DragSourceKind.GroundItem,
            draggedBackpackSlotIndex: _dragActive && _dragKind == DragSourceKind.InventoryItem ? _dragInventorySlotIndex : -1,
            dockBottomY: SidebarFooterTopY,
            nowSec: _nowSec);

        // RodapÃ© compacto fixo embaixo da barra lateral (botÃµes SKILLS [K], ATRIB [P] e AUTOMATICO [O])
        TibiaUiTheme.DrawStoneBackdrop(sb, sprites, new Rectangle(sideX, SidebarFooterTopY, SidebarWidth, ViewportH - SidebarFooterTopY));
        sb.Draw(sprites.WhitePixel, new Rectangle(sideX + 4, SidebarFooterTopY, SidebarWidth - 8, 1), TibiaUiTheme.BevelShadow);

        var availTreePts = _hud.TreeState is { } ts ? Math.Max(0, ts.MaxSkillPoints - ts.SpentPoints) : 0;
        var availAttrPts = _hud.AttributesState is { } ats ? Math.Max(0, ats.MaxAttributePoints - ats.SpentPoints) : 0;

        var treeBtnRect = GetSkillTreeBtnRect(sideX);
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, treeBtnRect,
            availTreePts > 0 ? $"SKILLS [K] (+{availTreePts})" : "SKILLS [K]",
            active: false, hovered: treeBtnRect.Contains(curMouse.X, curMouse.Y),
            textColor: availTreePts > 0 ? TibiaUiTheme.TextGold : TibiaUiTheme.TextPrimary);

        var attrBtnRect = GetAttributesBtnRect(sideX);
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, attrBtnRect,
            availAttrPts > 0 ? $"ATRIB [P] (+{availAttrPts})" : "ATRIB [P]",
            active: false, hovered: attrBtnRect.Contains(curMouse.X, curMouse.Y),
            textColor: availAttrPts > 0 ? new Color(145, 235, 255) : TibiaUiTheme.TextPrimary);

        var activeAutoCount = AutoCombatModalController.CountEnabledAutomations(_hud.AutoCombatConfig);
        var autoCfgRect = GetAutoConfigBtnRect(sideX);
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, autoCfgRect,
            activeAutoCount > 0 ? $"AUTOMATICO [O] ({activeAutoCount}/7)" : "AUTOMATICO [O]",
            active: activeAutoCount > 0, hovered: autoCfgRect.Contains(curMouse.X, curMouse.Y),
            activeFill: new Color(42, 76, 48),
            textColor: activeAutoCount > 0 ? new Color(175, 250, 185) : TibiaUiTheme.TextGold);

        var wsBtnRect = GetWaystoneBtnRect(sideX);
        TibiaUiTheme.DrawTibiaButton(sb, font, sprites, wsBtnRect,
            $"WAYSTONES [G] ({_hud.UnlockedWaystones.Count})",
            active: _waystoneModal.IsOpen, hovered: wsBtnRect.Contains(curMouse.X, curMouse.Y),
            activeFill: new Color(36, 70, 92),
            textColor: new Color(125, 235, 255));
    }

    private bool IsNewKeyPress(KeyboardState kb, Keys key) => kb.IsKeyDown(key) && !_prevKb.IsKeyDown(key);

    private static void DrawPanel(SpriteBatch sb, GpuSpriteCache sprites, int x, int y, int w, int h, Color fill, Color border)
    {
        // Toda caixa/dialogo do cliente usa o chanfro 3D clÃ¡ssico do Tibia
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
            _lightmapRenderer.Dispose();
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
