using System.Text;
using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Networking;
using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using SadConsoleCanvas = SadConsole.Console;

namespace Slopia.Client.UI;

internal enum ActiveOverlay : byte
{
    None = 0,
    Inventory = 1,
    Character = 2,
    SkillTree = 3,
    NpcDialog = 4,
    SocialParty = 5,
    Trade = 6,
    DungeonsAndRaids = 7,
    PauseMenu = 8,
    DeleteCharacterConfirm = 9
}

/// <summary>
/// Tela principal (100×44) do cliente Slopia em SadConsole:
/// - Viewport de sprites pixel-art 32×32 de alta definição (32×34 células) + molduras ornamentadas
/// - Suporte completo a Mouse + Teclado em todas as telas, menus, mapa e combate
/// - Combate BTA com Fila de até 3 ações, Mecânicas de Classe, Expansão de Domínio, Telegraphs e Interrupção [0]
/// </summary>
public sealed partial class SlopiaRootScreen : SadConsoleCanvas
{
    public const int ScreenWidth = 100;
    public const int ScreenHeight = 44;
    private const int ViewportWidth = 64;
    private const int ViewportHeight = 34;
    private const int QudViewportCols = 32; // 32 * 32px (2x)
    private const int QudViewportRows = 34;

    private readonly GameNetworkClient _network;
    private readonly List<ClassSummaryDto> _classes;
    private readonly List<UiLogEntry> _logHistory = [];
    private readonly ScreenSurface _mapSurface;
    private readonly ScreenSurface _combatStageSurface;
    private readonly ScreenSurface _combatPopupSurface;
    private readonly BattleStageAnimator _combatAnimator = new();

    // Auto-Battle vem DESLIGADO por padrão!
    private bool _autoBattleEnabled;
    private double _lastAutoBattleAttempt;

    // Feedback otimista curto (apenas entre envio e resposta do servidor, mantendo servidor autoritativo)
    private readonly List<QueuedBattleAction> _optimisticQueue = [];
    private double _optimisticQueueTimestamp;
    private long _lastSyncedBattleTick = -1;
    private string? _hoveredStageEnemyId;

    private string _playerName;
    private string _serverUrl;
    private int _selectedClassIndex;
    private int _loginFieldIndex; // 0 = Nome, 1 = Classe Especializada, 2 = Servidor

    private bool _chatInputActive;
    private ChatChannel _chatChannel = ChatChannel.Global;
    private bool _npcTalkInputActive;
    private readonly StringBuilder _chatBuffer = new();
    private readonly StringBuilder _deleteConfirmBuffer = new();

    private ActiveOverlay _overlay = ActiveOverlay.None;
    private int _inventoryCursor;
    private bool _inventoryFocusSlots;
    private int _slotCursor;
    private int _shopCursor;
    private int _socialCursor;
    private int _tradeInvCursor;
    private int _dungeonCursor;
    private int _raidCursor;
    private bool _endgameFocusRaids;
    private int _lastSeenNpcDialogVersion;

    private int _selectedEnemyIndex;
    private double _elapsedSeconds;

    public SlopiaRootScreen(
        GameNetworkClient network,
        ClassCatalog classCatalog,
        string initialName,
        string initialServerUrl,
        string? preferredClassId,
        bool autoConnect)
        : base(ScreenWidth, ScreenHeight)
    {
        _network = network;
        _classes =
        [
            new ClassSummaryDto(
                "random",
                "Aleatoria (Sorteio)",
                "Destino Imprevisivel",
                $"Sorteia automaticamente sua Classe Especializada entre todas as {classCatalog.All.Count} classes unicas!",
                "???",
                $"Mecanica surpresa: o servidor sorteia uma das {classCatalog.All.Count} classes unicas ao entrar!",
                "Destino",
                ["Sorteio completo entre todas as classes", "Combinacao unica com Classe de Nascenca", "Descoberta imprevisivel de mecanicas"]),
            .. classCatalog.ToSummaries()
        ];
        _selectedClassIndex = 1; // Começa na primeira classe real; índice 0 = Aleatória (Sorteio)!
        _playerName = initialName;
        _serverUrl = initialServerUrl;

        if (!string.IsNullOrWhiteSpace(preferredClassId))
        {
            var idx = _classes.FindIndex(c => c.Id.Equals(preferredClassId, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) _selectedClassIndex = idx;
        }

        // Superfície dedicada de sprites pixel-art 32×32 encaixada na viewport do mapa
        // Adapta-se automaticamente ao FontSize (1x, 2x ou 3x para monitores 4K!)
        var qudFont = QudTilesetFactory.CreateQudFont();
        var qudTilePixelSize = new Point(FontSize.X * 2, FontSize.Y);

        _mapSurface = new ScreenSurface(QudViewportCols, QudViewportRows)
        {
            Font = qudFont,
            FontSize = qudTilePixelSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X, FontSize.Y),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        Children.Add(_mapSurface);

        // Palco de animação de combate lateral (32×11 sprites 32×32!)
        _combatStageSurface = new ScreenSurface(BattleStageAnimator.StageCols, BattleStageAnimator.StageRows)
        {
            Font = qudFont,
            FontSize = qudTilePixelSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X, FontSize.Y * 2),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        Children.Add(_combatStageSurface);

        // Camada transparente sobre o palco de combate para números flutuantes nítidos (-42, CRIT!, +35 Vida)
        _combatPopupSurface = new ScreenSurface(ViewportWidth, BattleStageAnimator.StageRows)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X, FontSize.Y * 2),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        _combatPopupSurface.Surface.DefaultBackground = Color.Transparent;
        Children.Add(_combatPopupSurface);

        Surface.DefaultBackground = QudTheme.VoidBg;
        Surface.DefaultForeground = QudTheme.TextPrimary;
        IsFocused = true;
        UseKeyboard = true;
        UseMouse = true;

        if (autoConnect)
        {
            _network.Connect(_serverUrl, _playerName, _classes[_selectedClassIndex].Id);
        }
    }

    public override void Update(TimeSpan delta)
    {
        base.Update(delta);
        _elapsedSeconds += delta.TotalSeconds;

        foreach (var entry in _network.DrainNewLogs())
        {
            _logHistory.Add(entry);
            if (_logHistory.Count > 60)
                _logHistory.RemoveAt(0);
        }

        // Atualiza animações da Arena de Combate e Combate Automático (quando ligado)
        var state = _network.GetFullStateSnapshot();
        if (state.Welcome is not null && state.Battle is not null && state.Battle.Battle.Outcome == BattleOutcome.Ongoing)
        {
            var battle = state.Battle.Battle;
            if (battle.Tick != _lastSyncedBattleTick)
            {
                _lastSyncedBattleTick = battle.Tick;
                _optimisticQueue.Clear();
            }

            _combatAnimator.Update(delta.TotalSeconds, battle, state.Welcome.PlayerId);

            if (_autoBattleEnabled && _elapsedSeconds - _lastAutoBattleAttempt >= 0.25)
            {
                var self = battle.Combatants.FirstOrDefault(c => c.Id == state.Welcome.PlayerId);
                var selfSide = self?.Side ?? CombatantSide.Allies;
                var enemies = battle.Combatants.Where(c => c.Side != selfSide && c.IsAlive).ToList();
                var prefTarget = enemies.Count > 0 ? enemies[_selectedEnemyIndex % enemies.Count].Id : null;
                var autoIntent = AutoBattlePlanner.DecideNextAction(battle, state.Welcome.PlayerId, prefTarget);
                if (autoIntent is not null)
                {
                    EnqueueBattleAction(autoIntent.BattleId, autoIntent.Action, autoIntent.TargetId, autoIntent.SkillId);
                    _lastAutoBattleAttempt = _elapsedSeconds;
                }
            }
        }
        else
        {
            _combatAnimator.Reset();
            _optimisticQueue.Clear();
            _lastSyncedBattleTick = -1;
        }

        RenderFrame();
    }

    public override bool ProcessKeyboard(Keyboard keyboard)
    {
        if (keyboard.IsKeyPressed(Keys.F11))
        {
            Game.Instance.ToggleFullScreen();
            return true;
        }

        var state = _network.GetFullStateSnapshot();

        if (!_network.IsConnected || state.Welcome is null)
            return HandleLoginKeyboard(keyboard);

        if (_chatInputActive || _npcTalkInputActive)
            return HandleChatKeyboard(keyboard, state);

        if (state.Battle is not null && state.Battle.Battle.Outcome == BattleOutcome.Ongoing)
        {
            _overlay = ActiveOverlay.None;
            return HandleBattleKeyboard(keyboard, state.Welcome.PlayerId, state.Battle.Battle);
        }

        if (_overlay != ActiveOverlay.None)
            return HandleOverlayKeyboard(keyboard, state);

        return HandleExploreKeyboard(keyboard, state);
    }

    private bool HandleLoginKeyboard(Keyboard keyboard)
    {
        if (keyboard.IsKeyPressed(Keys.Tab) || keyboard.IsKeyPressed(Keys.Down))
        {
            _loginFieldIndex = (_loginFieldIndex + 1) % 3;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Up))
        {
            _loginFieldIndex = (_loginFieldIndex + 2) % 3;
            return true;
        }

        if (_loginFieldIndex == 1)
        {
            if (keyboard.IsKeyPressed(Keys.Left))
            {
                _selectedClassIndex = (_selectedClassIndex - 1 + _classes.Count) % _classes.Count;
                return true;
            }
            if (keyboard.IsKeyPressed(Keys.Right))
            {
                _selectedClassIndex = (_selectedClassIndex + 1) % _classes.Count;
                return true;
            }
        }

        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            TriggerLoginConnect();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Back))
        {
            if (_loginFieldIndex == 0 && _playerName.Length > 0)
                _playerName = _playerName[..^1];
            else if (_loginFieldIndex == 2 && _serverUrl.Length > 0)
                _serverUrl = _serverUrl[..^1];
            return true;
        }

        foreach (var key in keyboard.KeysPressed)
        {
            if (key.Character >= 32 && key.Character <= 126)
            {
                if (_loginFieldIndex == 0 && _playerName.Length < 18)
                    _playerName += key.Character;
                else if (_loginFieldIndex == 2 && _serverUrl.Length < 48)
                    _serverUrl += key.Character;
            }
        }

        return true;
    }

    private void TriggerLoginConnect()
    {
        if (_network.IsConnecting || _network.IsConnected)
            return;

        var name = string.IsNullOrWhiteSpace(_playerName) ? "Heroi" : _playerName.Trim();
        var url = string.IsNullOrWhiteSpace(_serverUrl) ? "ws://127.0.0.1:5050/ws" : _serverUrl.Trim();
        _network.Connect(url, name, _classes[_selectedClassIndex].Id);
    }

    private bool HandleChatKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            _chatInputActive = false;
            _npcTalkInputActive = false;
            _chatBuffer.Clear();
            return true;
        }

        if (!_npcTalkInputActive && keyboard.IsKeyPressed(Keys.Tab))
        {
            _chatChannel = _chatChannel switch
            {
                ChatChannel.Global => ChatChannel.Local,
                ChatChannel.Local => ChatChannel.Party,
                _ => ChatChannel.Global
            };
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            var text = _chatBuffer.ToString().Trim();
            if (!string.IsNullOrEmpty(text))
            {
                if (_npcTalkInputActive && state.ActiveNpcDialog is not null)
                    _network.EnqueueSend(new NpcChatIntent(state.ActiveNpcDialog.NpcId, text));
                else
                    _network.EnqueueSend(new ChatSendIntent(text, _chatChannel));
            }

            _chatInputActive = false;
            _npcTalkInputActive = false;
            _chatBuffer.Clear();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Back) && _chatBuffer.Length > 0)
        {
            _chatBuffer.Length--;
            return true;
        }

        foreach (var key in keyboard.KeysPressed)
        {
            if (key.Character >= 32 && key.Character <= 126 && _chatBuffer.Length < 90)
                _chatBuffer.Append(key.Character);
        }

        return true;
    }

    private bool HandleExploreKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            _overlay = ActiveOverlay.PauseMenu;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            _chatInputActive = true;
            _npcTalkInputActive = false;
            _chatBuffer.Clear();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.I)) { _overlay = ActiveOverlay.Inventory; return true; }
        if (keyboard.IsKeyPressed(Keys.C)) { _overlay = ActiveOverlay.Character; return true; }
        if (keyboard.IsKeyPressed(Keys.K)) { _overlay = ActiveOverlay.SkillTree; return true; }
        if (keyboard.IsKeyPressed(Keys.P)) { _overlay = ActiveOverlay.SocialParty; return true; }
        if (keyboard.IsKeyPressed(Keys.M)) { _overlay = ActiveOverlay.DungeonsAndRaids; return true; }

        if (keyboard.IsKeyPressed(Keys.T))
        {
            if (state.ActiveTrade is not null)
                _overlay = ActiveOverlay.Trade;
            else if (!string.IsNullOrWhiteSpace(state.PendingTradeFromId))
            {
                _network.EnqueueSend(new TradeIntent("accept"));
                _overlay = ActiveOverlay.Trade;
            }
            else
                _overlay = ActiveOverlay.SocialParty;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.W) || keyboard.IsKeyPressed(Keys.Up)) { _network.EnqueueSend(new MoveIntent(0, -1)); return true; }
        if (keyboard.IsKeyPressed(Keys.S) || keyboard.IsKeyPressed(Keys.Down)) { _network.EnqueueSend(new MoveIntent(0, 1)); return true; }
        if (keyboard.IsKeyPressed(Keys.A) || keyboard.IsKeyPressed(Keys.Left)) { _network.EnqueueSend(new MoveIntent(-1, 0)); return true; }
        if (keyboard.IsKeyPressed(Keys.D) || keyboard.IsKeyPressed(Keys.Right)) { _network.EnqueueSend(new MoveIntent(1, 0)); return true; }
        if (keyboard.IsKeyPressed(Keys.E) || keyboard.IsKeyPressed(Keys.Space)) { _network.EnqueueSend(new InteractIntent()); return true; }

        return false;
    }

    private bool HandleOverlayKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            if (_overlay == ActiveOverlay.Trade && state.ActiveTrade is not null)
                _network.EnqueueSend(new TradeIntent("cancel"));
            if (_overlay == ActiveOverlay.NpcDialog)
                _network.ClearNpcDialog();
            _overlay = ActiveOverlay.None;
            return true;
        }

        if (_overlay == ActiveOverlay.NpcDialog) return HandleNpcDialogKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.SocialParty) return HandleSocialOverlayKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.Trade) return HandleTradeOverlayKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.DungeonsAndRaids) return HandleDungeonsAndRaidsKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.PauseMenu) return HandlePauseMenuKeyboard(keyboard);
        if (_overlay == ActiveOverlay.DeleteCharacterConfirm) return HandleDeleteConfirmKeyboard(keyboard);

        if (keyboard.IsKeyPressed(Keys.I)) { _overlay = _overlay == ActiveOverlay.Inventory ? ActiveOverlay.None : ActiveOverlay.Inventory; return true; }
        if (keyboard.IsKeyPressed(Keys.C)) { _overlay = _overlay == ActiveOverlay.Character ? ActiveOverlay.None : ActiveOverlay.Character; return true; }
        if (keyboard.IsKeyPressed(Keys.K)) { _overlay = _overlay == ActiveOverlay.SkillTree ? ActiveOverlay.None : ActiveOverlay.SkillTree; return true; }
        if (keyboard.IsKeyPressed(Keys.P)) { _overlay = ActiveOverlay.SocialParty; return true; }
        if (keyboard.IsKeyPressed(Keys.M)) { _overlay = ActiveOverlay.DungeonsAndRaids; return true; }

        var sheet = state.Sheet;
        if (sheet is null) return true;

        if (_overlay == ActiveOverlay.Character)
        {
            if (keyboard.IsKeyPressed(Keys.D1)) _network.EnqueueSend(new AllocateStatIntent(StatKind.Str));
            else if (keyboard.IsKeyPressed(Keys.D2)) _network.EnqueueSend(new AllocateStatIntent(StatKind.Vit));
            else if (keyboard.IsKeyPressed(Keys.D3)) _network.EnqueueSend(new AllocateStatIntent(StatKind.Mag));
            else if (keyboard.IsKeyPressed(Keys.D4)) _network.EnqueueSend(new AllocateStatIntent(StatKind.Spr));
            else if (keyboard.IsKeyPressed(Keys.D5)) _network.EnqueueSend(new AllocateStatIntent(StatKind.Dex));
            else if (keyboard.IsKeyPressed(Keys.D6)) _network.EnqueueSend(new AllocateStatIntent(StatKind.Lck));
            return true;
        }

        if (_overlay == ActiveOverlay.Inventory)
        {
            if (keyboard.IsKeyPressed(Keys.Tab))
            {
                _inventoryFocusSlots = !_inventoryFocusSlots;
                return true;
            }

            if (_inventoryFocusSlots)
            {
                if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
                    _slotCursor = (_slotCursor + 8) % 9;
                else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
                    _slotCursor = (_slotCursor + 1) % 9;
                else if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.U))
                    _network.EnqueueSend(new UnequipSlotIntent((EquipmentSlot)_slotCursor));
            }
            else if (sheet.Inventory.Count > 0)
            {
                _inventoryCursor = Math.Clamp(_inventoryCursor, 0, sheet.Inventory.Count - 1);
                if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
                    _inventoryCursor = (_inventoryCursor - 1 + sheet.Inventory.Count) % sheet.Inventory.Count;
                else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
                    _inventoryCursor = (_inventoryCursor + 1) % sheet.Inventory.Count;
                else if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.E))
                {
                    var selectedItem = sheet.Inventory[_inventoryCursor];
                    if (selectedItem.IsConsumable)
                        _network.EnqueueSend(new UseItemIntent(selectedItem.Id));
                    else
                        _network.EnqueueSend(new EquipItemIntent(selectedItem.Id));
                }
                else if (keyboard.IsKeyPressed(Keys.R))
                {
                    var selectedItem = sheet.Inventory[_inventoryCursor];
                    if (!selectedItem.IsIdentified)
                        _network.EnqueueSend(new IdentifyItemIntent(selectedItem.Id));
                }
            }
            return true;
        }

        if (_overlay == ActiveOverlay.SkillTree && sheet is not null)
        {
            return HandleHeroSiegeTreeKeyboard(keyboard, sheet);
        }

        return true;
    }

    private void EnqueueBattleAction(
        string battleId,
        BattleActionType action,
        string? targetId,
        string? skillId = null,
        string? displayLabel = null,
        bool clearQueue = false)
    {
        if (action == BattleActionType.None || clearQueue)
        {
            _optimisticQueue.Clear();
        }
        else if (_optimisticQueue.Count < BtaEngine.MaxQueuedActions)
        {
            _optimisticQueue.Add(new QueuedBattleAction(action, targetId, skillId, displayLabel ?? FormatActionPtBr(action)));
        }
        _optimisticQueueTimestamp = _elapsedSeconds;
        _network.EnqueueSend(new BattleActionIntent(battleId, action, targetId, skillId, clearQueue));
    }

    private bool HandleBattleKeyboard(Keyboard keyboard, string selfId, BattleSnapshotDto battle)
    {
        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            _chatInputActive = true;
            _chatBuffer.Clear();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.A))
        {
            _autoBattleEnabled = !_autoBattleEnabled;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Back) || keyboard.IsKeyPressed(Keys.X))
        {
            EnqueueBattleAction(battle.BattleId, BattleActionType.None, null, clearQueue: true);
            return true;
        }

        var self = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = self?.Side ?? CombatantSide.Allies;
        var enemySide = selfSide == CombatantSide.Allies ? CombatantSide.Enemies : CombatantSide.Allies;

        var livingEnemies = battle.Combatants.Where(c => c.Side == enemySide && c.IsAlive).ToList();
        if (livingEnemies.Count > 0)
            _selectedEnemyIndex %= livingEnemies.Count;

        if (keyboard.IsKeyPressed(Keys.Tab) && livingEnemies.Count > 1)
        {
            _selectedEnemyIndex = (_selectedEnemyIndex + 1) % livingEnemies.Count;
            return true;
        }

        var targetId = livingEnemies.Count > 0 ? livingEnemies[_selectedEnemyIndex].Id : null;

        if (keyboard.IsKeyPressed(Keys.D1) || keyboard.IsKeyPressed(Keys.NumPad1))
        {
            EnqueueBattleAction(battle.BattleId, BattleActionType.Attack, targetId, displayLabel: "Atacar");
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D2) || keyboard.IsKeyPressed(Keys.NumPad2))
        {
            EnqueueBattleAction(battle.BattleId, BattleActionType.Defend, null, displayLabel: "Defender");
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D3) || keyboard.IsKeyPressed(Keys.NumPad3))
        {
            EnqueueBattleAction(battle.BattleId, BattleActionType.Flee, null, displayLabel: "Fugir");
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D0) || keyboard.IsKeyPressed(Keys.NumPad0))
        {
            var intTargetId = battle.ActiveTelegraph?.CasterId ?? targetId;
            EnqueueBattleAction(battle.BattleId, BattleActionType.Interrupt, intTargetId, displayLabel: "Interromp");
            return true;
        }

        if (self is not null && self.ActiveSkills.Count > 0)
        {
            Keys[] skillKeys = [Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9];
            for (var i = 0; i < Math.Min(skillKeys.Length, self.ActiveSkills.Count); i++)
            {
                if (keyboard.IsKeyPressed(skillKeys[i]))
                {
                    var skill = self.ActiveSkills[i];
                    EnqueueBattleAction(battle.BattleId, BattleActionType.UseSkill, targetId, skill.Id, skill.Name);
                    return true;
                }
            }
        }

        return false;
    }

    private void RenderFrame()
    {
        this.Clear();
        _hotspots.Clear();
        _hoverInfoText = null;
        _hoveredStageEnemyId = null;

        var state = _network.GetFullStateSnapshot();
        if (!_network.IsConnected || state.Welcome is null || state.World is null)
        {
            _mapSurface.IsVisible = false;
            _combatStageSurface.IsVisible = false;
            _combatPopupSurface.IsVisible = false;
            RenderLoginScreen();
            return;
        }

        if (state.ActiveNpcDialog is not null && state.NpcDialogVersion != _lastSeenNpcDialogVersion)
        {
            _lastSeenNpcDialogVersion = state.NpcDialogVersion;
            _overlay = ActiveOverlay.NpcDialog;
        }
        else if (state.ActiveTrade is not null && _overlay != ActiveOverlay.Trade)
        {
            _overlay = ActiveOverlay.Trade;
        }
        else if (state.ActiveTrade is null && _overlay == ActiveOverlay.Trade)
        {
            _overlay = ActiveOverlay.None;
        }

        var inBattle = state.Battle is not null && state.Battle.Battle.Outcome == BattleOutcome.Ongoing;
        _mapSurface.IsVisible = !inBattle && _overlay == ActiveOverlay.None;
        _combatStageSurface.IsVisible = inBattle;
        _combatPopupSurface.IsVisible = inBattle;

        var fullWidthOverlay = !inBattle && _overlay == ActiveOverlay.SkillTree && state.Sheet is not null;

        if (inBattle)
            RenderBattleArena(state.Welcome.PlayerId, state.Battle!.Battle, state.World.CurrentBiome);
        else if (_overlay == ActiveOverlay.PauseMenu)
            RenderPauseMenuOverlay(state);
        else if (_overlay == ActiveOverlay.DeleteCharacterConfirm)
            RenderDeleteConfirmOverlay(state);
        else if (_overlay == ActiveOverlay.Inventory && state.Sheet is not null)
            RenderInventoryOverlay(state.Sheet);
        else if (_overlay == ActiveOverlay.Character && state.Sheet is not null)
            RenderCharacterOverlay(state.Sheet);
        else if (fullWidthOverlay)
            RenderHeroSiegeSkillTreeOverlay(state.Sheet!);
        else if (_overlay == ActiveOverlay.NpcDialog && state.ActiveNpcDialog is not null)
            RenderNpcDialogOverlay(state.ActiveNpcDialog, state.Sheet);
        else if (_overlay == ActiveOverlay.SocialParty)
            RenderSocialOverlay(state);
        else if (_overlay == ActiveOverlay.Trade && state.ActiveTrade is not null)
            RenderTradeOverlay(state.ActiveTrade, state.Sheet);
        else if (_overlay == ActiveOverlay.DungeonsAndRaids)
            RenderDungeonsAndRaidsOverlay(state);
        else
            RenderWorldMap(state.Welcome, state.World, state.InstanceState);

        if (!fullWidthOverlay)
            RenderHudPanel(state);
        RenderLogPanel();
    }

    private void RenderLoginScreen()
    {
        AsciiUiHelpers.DrawBox(this, 8, 3, 84, 37, "SLOPIA - RPG TATICO MULTIPLAYER EM PORTUGUES", QudTheme.BorderBright);

        this.Print(14, 6, "  ____  _     ___  ____ ___    _   ", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(14, 7, " / ___|| |   / _ \\|  _ \\_ _|  / \\  ", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(14, 8, " \\___ \\| |  | | | | |_) | |  / _ \\ ", QudTheme.BorderBright, QudTheme.PanelBg);
        this.Print(14, 9, "  ___) | |__| |_| |  __/| | / ___ \\", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(14, 10, " |____/|_____\\___/|_|  |___/_/   \\_\\", QudTheme.TextPrimary, QudTheme.PanelBg);

        var cls = _classes[_selectedClassIndex];

        AddRowHotspot(12, 14, 74, () => _loginFieldIndex = 0);
        this.Print(14, 14, $"{(_loginFieldIndex == 0 ? ">" : " ")} Nome do Jogador:", _loginFieldIndex == 0 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(35, 14, AsciiUiHelpers.ToSafeAscii(_playerName) + (_loginFieldIndex == 0 ? "_" : ""), QudTheme.TextPrimary, QudTheme.HeaderBg);

        AddRowHotspot(12, 17, 74, () => _loginFieldIndex = 1);
        this.Print(14, 17, $"{(_loginFieldIndex == 1 ? ">" : " ")} Classe Especializada:", _loginFieldIndex == 1 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        AddButton(38, 17, "<", QudTheme.AccentGold, () =>
        {
            _loginFieldIndex = 1;
            _selectedClassIndex = (_selectedClassIndex - 1 + _classes.Count) % _classes.Count;
        });
        var clsLabel = cls.Id == "random" ? "ALEATORIA (Sorteio!)" : $"{cls.Name} ({cls.PrimaryStatsLabel})";
        this.Print(42, 17, AsciiUiHelpers.Truncate(clsLabel, 25).PadRight(25), cls.Id == "random" ? QudTheme.AccentMagenta : QudTheme.AccentEmerald, QudTheme.HeaderBg);
        AddButton(68, 17, ">", QudTheme.AccentGold, () =>
        {
            _loginFieldIndex = 1;
            _selectedClassIndex = (_selectedClassIndex + 1) % _classes.Count;
        });
        AddButton(72, 17, "Aleatoria", QudTheme.AccentMagenta, () =>
        {
            _loginFieldIndex = 1;
            _selectedClassIndex = 0;
        }, isActive: _selectedClassIndex == 0, tooltip: "Definir classe escolhida aleatoriamente ao entrar!");

        this.Print(16, 19, $"Arquetipo ({_selectedClassIndex}/{_classes.Count - 1}): {AsciiUiHelpers.Truncate(cls.Archetype, 34)} | Recurso: {AsciiUiHelpers.Truncate(cls.ResourceName, 18)}", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(16, 20, AsciiUiHelpers.Truncate(cls.Lore, 72), QudTheme.TextMuted, QudTheme.PanelBg);
        if (cls.UniqueMechanics is { Count: > 0 })
        {
            for (var m = 0; m < Math.Min(3, cls.UniqueMechanics.Count); m++)
            {
                this.Print(16, 21 + m, AsciiUiHelpers.Truncate($"* {cls.UniqueMechanics[m]}", 72), m == 0 ? QudTheme.AccentGold : QudTheme.AccentEmerald, QudTheme.PanelBg);
            }
        }
        else if (!string.IsNullOrWhiteSpace(cls.UniqueMechanic))
        {
            this.Print(16, 21, AsciiUiHelpers.Truncate($"Mecanicas: {cls.UniqueMechanic}", 72), QudTheme.AccentGold, QudTheme.PanelBg);
        }

        AddRowHotspot(12, 25, 74, () => _loginFieldIndex = 2);
        this.Print(14, 25, $"{(_loginFieldIndex == 2 ? ">" : " ")} Servidor (WS):", _loginFieldIndex == 2 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(35, 25, AsciiUiHelpers.ToSafeAscii(_serverUrl) + (_loginFieldIndex == 2 ? "_" : ""), QudTheme.TextPrimary, QudTheme.HeaderBg);

        AddButton(34, 29, ">>> ENTRAR NO MUNDO <<<", QudTheme.AccentEmerald, TriggerLoginConnect, fixedWidth: 27);

        this.Print(14, 33, "Mouse ou Teclado: Clique nos campos/botoes ou use [TAB/Setas/ENTER]", QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(14, 35, $"Status: {AsciiUiHelpers.Truncate(_network.StatusText, 68)}", QudTheme.AccentAmber, QudTheme.PanelBg);
    }

    private bool HandlePauseMenuKeyboard(Keyboard keyboard)
    {
        if (keyboard.IsKeyPressed(Keys.D1) || keyboard.IsKeyPressed(Keys.Enter))
        {
            _overlay = ActiveOverlay.None;
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D2) || keyboard.IsKeyPressed(Keys.L))
        {
            LogoutToCharacterSelect();
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D3) || keyboard.IsKeyPressed(Keys.Q))
        {
            _network.Disconnect();
            Game.Instance.MonoGameInstance.Exit();
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.D4))
        {
            _deleteConfirmBuffer.Clear();
            _overlay = ActiveOverlay.DeleteCharacterConfirm;
            return true;
        }
        return true;
    }

    private bool HandleDeleteConfirmKeyboard(Keyboard keyboard)
    {
        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            var typed = _deleteConfirmBuffer.ToString().Trim();
            if (typed.Equals("excluir", StringComparison.OrdinalIgnoreCase))
            {
                _network.EnqueueSend(new DeleteCharacterIntent(typed));
                _deleteConfirmBuffer.Clear();
                _overlay = ActiveOverlay.None;
            }
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Back))
        {
            if (_deleteConfirmBuffer.Length > 0)
                _deleteConfirmBuffer.Length--;
            return true;
        }

        foreach (var key in keyboard.KeysPressed)
        {
            if (key.Character >= 32 && key.Character <= 126 && _deleteConfirmBuffer.Length < 16)
            {
                _deleteConfirmBuffer.Append(key.Character);
            }
        }
        return true;
    }

    private void LogoutToCharacterSelect()
    {
        _overlay = ActiveOverlay.None;
        _autoBattleEnabled = false;
        _chatInputActive = false;
        _npcTalkInputActive = false;
        _chatBuffer.Clear();
        _optimisticQueue.Clear();
        _combatAnimator.Reset();
        _logHistory.Clear();
        _network.Disconnect();
    }

    private void RenderPauseMenuOverlay(ClientStateSnapshot state)
    {
        var world = state.World;
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "MENU DO JOGO & TROCA DE PERSONAGEM", QudTheme.BorderGold);

        this.Print(4, 4, "OPCOES DA SESSAO ATUAL:", QudTheme.AccentCyan, QudTheme.PanelBg);
        if (world is not null)
        {
            this.Print(4, 6, $"Personagem: {AsciiUiHelpers.ToSafeAscii(world.Self.Name)} (Nv.{world.Self.Level})", QudTheme.AccentGold, QudTheme.PanelBg);
            this.Print(4, 7, $"Classes:    {AsciiUiHelpers.ToSafeAscii(world.Self.BirthClassName)} / {AsciiUiHelpers.ToSafeAscii(world.Self.SpecializedClassName)}", QudTheme.TextPrimary, QudTheme.PanelBg);
            if (world.CombatLockSeconds > 0)
            {
                this.Print(4, 9, $"[AVISO] Trava de Combate PvP ativa ({world.CombatLockSeconds}s)!", QudTheme.AccentCrimson, QudTheme.DangerBg);
                this.Print(4, 10, "Ao sair agora, seu personagem permanecera no mundo ate o fim da trava.", QudTheme.AccentAmber, QudTheme.PanelBg);
            }
        }

        AddButton(12, 13, "[1] Continuar Jogando", QudTheme.AccentEmerald, () => _overlay = ActiveOverlay.None, fixedWidth: 42);
        AddButton(12, 16, "[2] Sair / Trocar de Personagem", QudTheme.AccentGold, LogoutToCharacterSelect, fixedWidth: 42, tooltip: "Voltar a tela inicial para escolher ou criar outro personagem");
        AddButton(12, 19, "[3] Fechar Jogo", QudTheme.AccentAmber, () =>
        {
            _network.Disconnect();
            Game.Instance.MonoGameInstance.Exit();
        }, fixedWidth: 42, tooltip: "Encerrar o cliente de Slopia com seguranca");
        AddButton(12, 22, "[4] Excluir Personagem (Permanente)", QudTheme.AccentCrimson, () =>
        {
            _deleteConfirmBuffer.Clear();
            _overlay = ActiveOverlay.DeleteCharacterConfirm;
        }, fixedWidth: 42, tooltip: "Apaga permanentemente este personagem (pede digitacao de 'excluir')");

        this.Print(4, 27, "Seu progresso, inventario, habilidades e ouro sao salvos no servidor", QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(4, 28, "automaticamente ao sair para trocar de personagem.", QudTheme.TextMuted, QudTheme.PanelBg);
        AddButton(52, 33, "[ESC] Voltar", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderDeleteConfirmOverlay(ClientStateSnapshot state)
    {
        var world = state.World;
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "EXCLUIR PERSONAGEM - ACAO IRREVERSIVEL", QudTheme.BorderCrimson);

        this.Print(4, 4, "ATENCAO! ESTA ACAO NAO PODE SER DESFEITA!", QudTheme.AccentCrimson, QudTheme.DangerBg);
        if (world is not null)
        {
            this.Print(4, 7, $"Personagem: {AsciiUiHelpers.ToSafeAscii(world.Self.Name)} (Nv.{world.Self.Level})", QudTheme.AccentGold, QudTheme.PanelBg);
            this.Print(4, 8, $"Ouro: {world.Gold}g  |  Classes: {AsciiUiHelpers.ToSafeAscii(world.Self.BirthClassName)} / {AsciiUiHelpers.ToSafeAscii(world.Self.SpecializedClassName)}", QudTheme.TextPrimary, QudTheme.PanelBg);
        }

        this.Print(4, 11, "Todos os equipamentos, inventario, ouro, arvore de habilidades", QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(4, 12, "e progresso de raides deste personagem serao APAGADOS para sempre.", QudTheme.TextMuted, QudTheme.PanelBg);

        this.Print(4, 16, "Digite exatamente a palavra  excluir  abaixo para confirmar:", QudTheme.AccentAmber, QudTheme.PanelBg);

        var typed = _deleteConfirmBuffer.ToString();
        var isValid = typed.Trim().Equals("excluir", StringComparison.OrdinalIgnoreCase);

        this.Print(4, 18, $"> {AsciiUiHelpers.ToSafeAscii(typed)}_".PadRight(56), isValid ? QudTheme.AccentCrimson : QudTheme.TextPrimary, QudTheme.HeaderBg);
        this.Print(4, 20, isValid ? "Confirmacao valida! Clique no botao vermelho ou aperte [ENTER]." : "Aguardando digitacao exata de 'excluir'...", isValid ? QudTheme.AccentCrimson : QudTheme.TextDim, QudTheme.PanelBg);

        AddButton(8, 24, "[ENTER] CONFIRMAR EXCLUSAO PERMANENTE", isValid ? QudTheme.AccentCrimson : QudTheme.TextDim, () =>
        {
            if (isValid)
            {
                _network.EnqueueSend(new DeleteCharacterIntent(typed.Trim()));
                _deleteConfirmBuffer.Clear();
                _overlay = ActiveOverlay.None;
            }
        }, isActive: isValid, fixedWidth: 48, tooltip: "Exclui permanentemente o personagem apos digitar 'excluir'");

        AddButton(20, 28, "[ESC] Cancelar e Voltar", QudTheme.AccentEmerald, () =>
        {
            _deleteConfirmBuffer.Clear();
            _overlay = ActiveOverlay.PauseMenu;
        }, fixedWidth: 26);
    }

    private void RenderWorldMap(WelcomeMessage welcome, WorldSnapshotMessage world, InstanceStateMessage? instanceState)
    {
        var usingInstance = instanceState?.Instance is not null && instanceState.TileRows is not null;
        var tileRows = usingInstance ? instanceState!.TileRows! : welcome.TileRows;
        var mapW = usingInstance ? instanceState!.MapWidth : welcome.MapWidth;
        var mapH = usingInstance ? instanceState!.MapHeight : welcome.MapHeight;

        var viewW = QudViewportCols;
        var viewH = QudViewportRows;

        var camX = Math.Clamp(world.Self.X - (viewW / 2), 0, Math.Max(0, mapW - viewW));
        var camY = Math.Clamp(world.Self.Y - (viewH / 2), 0, Math.Max(0, mapH - viewH));
        _lastMapCamX = camX;
        _lastMapCamY = camY;
        _lastMapWidth = mapW;
        _lastMapHeight = mapH;

        var title = usingInstance
            ? $"{world.ZoneName} [O=Sair | $=Bau]"
            : $"{world.ZoneName} - {FormatBiomeLabel(world.CurrentBiome)}";
        var borderColor = usingInstance
            ? (instanceState!.Instance!.Kind == InstanceKind.Raid ? QudTheme.BorderCrimson : QudTheme.BorderViolet)
            : QudTheme.BorderTeal;

        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, title, borderColor, QudTheme.VoidBg);

        var animFrame = ((int)(_elapsedSeconds * 2)) % 2 == 0;
        var pulseOn = ((int)(_elapsedSeconds * 4)) % 2 == 0;

        var hasHover = TryGetHoveredMapWorldCoord(out var hoverWx, out var hoverWy);
        if (hasHover)
        {
            _hoverInfoText = InspectMapTileTooltip(hoverWx, hoverWy, world, tileRows);
        }

        RenderQudSpriteViewport(world, tileRows, camX, camY, animFrame, pulseOn, hasHover, hoverWx, hoverWy);

        // Banner de Evento Mundial ativo (exibido na borda inferior do mapa para não tapar os sprites Qud!)
        if (world.ActiveEvent is not null)
        {
            var ev = world.ActiveEvent;
            var banner = $" ! {ev.Title} ({ev.CenterX},{ev.CenterY}) [{ev.Progress}/{ev.Goal}] {ev.RemainingSeconds}s ! ";
            this.Print(2, 35, AsciiUiHelpers.Truncate(banner, 62), QudTheme.AccentGold, QudTheme.DangerBg);
        }
        else if (!string.IsNullOrWhiteSpace(_hoverInfoText))
        {
            this.Print(2, 35, AsciiUiHelpers.Truncate($" {_hoverInfoText} ", 62), QudTheme.AccentCyan, QudTheme.HeaderBg);
        }
    }

    private void RenderQudSpriteViewport(
        WorldSnapshotMessage world,
        string[] tileRows,
        int camX,
        int camY,
        bool animFrame,
        bool pulseOn,
        bool hasHover,
        int hoverWx,
        int hoverWy)
    {
        var surf = _mapSurface.Surface;
        surf.Clear();

        // 1. Terreno e Objetos 32×32 animados (água, lava, portais, árvores ao vento, baús cintilantes, cristais, armadilhas!)
        var wavePhase = (int)(_elapsedSeconds * 2.5);
        var entityPhase = (int)(_elapsedSeconds * 3.0);
        for (var vy = 0; vy < QudViewportRows; vy++)
        {
            var my = camY + vy;
            if (my < 0 || my >= tileRows.Length) continue;
            var row = tileRows[my];

            for (var vx = 0; vx < QudViewportCols; vx++)
            {
                var mx = camX + vx;
                if (mx < 0 || mx >= row.Length) continue;
                var tile = TileGlyphs.FromChar(row[mx]);
                var tileAnim = tile is TileType.Water or TileType.Lava ? (((mx + my + wavePhase) % 2) == 0) : animFrame;
                var glyph = QudTilesetFactory.PickTerrainGlyph(tile, mx, my, tileAnim);
                var objAnimB = ((mx + my + wavePhase) % 2) == 1;
                var glyphIndex = QudTilesetFactory.GetAnimatedGlyph(glyph, objAnimB);
                var (fg, bg) = GetQudTerrainColors(tile, mx, my);
                if (tile == TileType.TreasureChest && pulseOn)
                    fg = Color.White;
                else if (tile == TileType.Crystal && animFrame)
                    fg = Color.White;
                surf.SetGlyph(vx, vy, glyphIndex, fg, bg);
            }
        }

        // 1b. Partículas ambientes vivas no mundo (vaga-lumes, esporos, neve, brasas, runas)
        for (var p = 0; p < 12; p++)
        {
            var px = (int)(((_elapsedSeconds * (1.6 + (p % 3) * 0.5)) + (p * 9)) % QudViewportCols);
            var py = (int)(((_elapsedSeconds * (0.7 + (p % 2) * 0.4)) + (p * 5)) % QudViewportRows);
            var curTile = (camY + py < tileRows.Length && camX + px < tileRows[camY + py].Length)
                ? TileGlyphs.FromChar(tileRows[camY + py][camX + px])
                : TileType.Grass;
            if (curTile is TileType.Grass or TileType.Swamp or TileType.Sand or TileType.PvpGround or TileType.DungeonFloor or TileType.Snow or TileType.RuinsFloor or TileType.AbyssGround)
            {
                var moteCol = world.CurrentBiome switch
                {
                    BiomeType.Swamp => QudTheme.AccentEmerald,
                    BiomeType.Desert => QudTheme.AccentGold,
                    BiomeType.Tundra => Color.White,
                    BiomeType.Volcano or BiomeType.PvpFrontier => QudTheme.AccentCrimson,
                    BiomeType.ArcaneRuins or BiomeType.CorruptedAbyss => QudTheme.AccentMagenta,
                    _ => QudTheme.AccentCyan
                };
                surf.SetGlyph(px, py, (int)QudGlyph.FxAmbientMote, moteCol, surf.GetBackground(px, py));
            }
        }

        // 2. Marcador de Evento Mundial (Farol pulsante animado)
        if (world.ActiveEvent is not null)
        {
            var ex = world.ActiveEvent.CenterX - camX;
            var ey = world.ActiveEvent.CenterY - camY;
            if (ex >= 0 && ex < QudViewportCols && ey >= 0 && ey < QudViewportRows)
            {
                surf.SetGlyph(ex, ey, QudTilesetFactory.GetAnimatedGlyph(QudGlyph.EventBeacon, pulseOn), pulseOn ? QudTheme.AccentGold : QudTheme.AccentMagenta, QudTheme.DangerBg);
            }
        }

        // 3. Monstros, Guardiões de Baú & Criaturas Pacíficas (sprites 32×32 animados!)
        foreach (var monster in world.Monsters)
        {
            if (monster.InBattleId is not null) continue;
            var sx = monster.X - camX;
            var sy = monster.Y - camY;
            if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
            {
                var mGlyph = QudTilesetFactory.PickMonsterGlyph(monster);
                var mAnimB = ((entityPhase + monster.X + monster.Y) % 2) == 1;
                var mFg = !monster.IsAggressive
                    ? QudTheme.AccentCyan
                    : (monster.IsChestGuard
                        ? (pulseOn ? QudTheme.AccentGold : QudTheme.AccentMagenta)
                        : (mGlyph switch
                        {
                            QudGlyph.BossRaid or QudGlyph.MonsterDragon or QudGlyph.MonsterDemon => QudTheme.AccentCrimson,
                            QudGlyph.BossDungeon or QudGlyph.MonsterSpider => QudTheme.AccentMagenta,
                            QudGlyph.MonsterSlime or QudGlyph.MonsterEnt or QudGlyph.MonsterHydra or QudGlyph.MonsterSerpent => QudTheme.AccentEmerald,
                            QudGlyph.MonsterSpecter or QudGlyph.MonsterCosmic or QudGlyph.MonsterKnight or QudGlyph.MonsterBat => QudTheme.AccentMagenta,
                            QudGlyph.MonsterYeti or QudGlyph.MonsterSkeleton => Color.White,
                            QudGlyph.MonsterElemental => QudTheme.AccentCyan,
                            QudGlyph.MonsterFireBeast => QudTheme.AccentCrimson,
                            QudGlyph.MonsterGolem or QudGlyph.MonsterGargoyle => QudTheme.AccentGold,
                            QudGlyph.MonsterWolf => QudTheme.TextPrimary,
                            _ => QudTheme.AccentAmber
                        }));
                var bg = surf.GetBackground(sx, sy);
                surf.SetGlyph(sx, sy, QudTilesetFactory.GetAnimatedGlyph(mGlyph, mAnimB), mFg, bg);
            }
        }

        // 4. NPCs da Vila e Eventos (sprites 32×32 animados!)
        if (world.Npcs is not null)
        {
            foreach (var npc in world.Npcs)
            {
                var sx = npc.X - camX;
                var sy = npc.Y - camY;
                if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
                {
                    var nGlyph = QudTilesetFactory.PickNpcGlyph(npc.Role);
                    var nAnimB = ((entityPhase + npc.X + npc.Y) % 2) == 1;
                    var nFg = npc.Role switch
                    {
                        NpcRole.Merchant => QudTheme.AccentGold,
                        NpcRole.Blacksmith => QudTheme.AccentAmber,
                        NpcRole.GuardCaptain => QudTheme.AccentCobalt,
                        NpcRole.QuestGuide => QudTheme.AccentMagenta,
                        NpcRole.DistressedTraveler => pulseOn ? QudTheme.AccentGold : QudTheme.AccentCrimson,
                        _ => QudTheme.AccentCyan
                    };
                    var bg = surf.GetBackground(sx, sy);
                    surf.SetGlyph(sx, sy, QudTilesetFactory.GetAnimatedGlyph(nGlyph, nAnimB), nFg, bg);
                }
            }
        }

        // 5. Espólios PvP (%) — Crânio e costelas com chama espectral animada
        if (world.Corpses is not null)
        {
            foreach (var corpse in world.Corpses)
            {
                var sx = corpse.X - camX;
                var sy = corpse.Y - camY;
                if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
                {
                    surf.SetGlyph(sx, sy, QudTilesetFactory.GetAnimatedGlyph(QudGlyph.CorpseRibcage, pulseOn), pulseOn ? QudTheme.AccentMagenta : QudTheme.AccentCrimson, QudTheme.DangerBg);
                }
            }
        }

        // 6. Outros Jogadores (animados!)
        foreach (var p in world.Players)
        {
            if (p.Id == world.Self.Id) continue;
            var sx = p.X - camX;
            var sy = p.Y - camY;
            if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
            {
                var isParty = p.PartyId is not null && p.PartyId == world.Self.PartyId;
                var pGlyph = isParty ? QudGlyph.PartyAlly : QudGlyph.OtherPlayer;
                var pAnimB = ((entityPhase + p.X) % 2) == 1;
                var fg = p.IsDisconnectedCombatLocked
                    ? QudTheme.AccentCrimson
                    : (p.InBattleId is not null ? QudTheme.AccentMagenta : (isParty ? QudTheme.AccentEmerald : QudTheme.AccentCyan));
                var bg = surf.GetBackground(sx, sy);
                surf.SetGlyph(sx, sy, QudTilesetFactory.GetAnimatedGlyph(pGlyph, pAnimB), fg, bg);
            }
        }

        // 7. Jogador Local (HeroSelf — sprite 32×32 animado!)
        var selfSx = world.Self.X - camX;
        var selfSy = world.Self.Y - camY;
        if (selfSx >= 0 && selfSx < QudViewportCols && selfSy >= 0 && selfSy < QudViewportRows)
        {
            var bg = surf.GetBackground(selfSx, selfSy);
            var heroAnimB = (entityPhase % 2) == 1;
            surf.SetGlyph(selfSx, selfSy, QudTilesetFactory.GetAnimatedGlyph(QudGlyph.HeroSelf, heroAnimB), QudTheme.AccentGold, bg);
        }

        // 8. Batalhas Ativas (Espadas Cruzadas pulsantes e animadas!)
        foreach (var marker in world.Battles)
        {
            var sx = marker.X - camX;
            var sy = marker.Y - camY;
            if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
            {
                var fg = marker.IsPvp ? (pulseOn ? QudTheme.AccentCrimson : QudTheme.AccentMagenta) : (pulseOn ? QudTheme.AccentGold : QudTheme.AccentCrimson);
                var bg = pulseOn ? QudTheme.DangerBg : QudTheme.VoidBg;
                surf.SetGlyph(sx, sy, QudTilesetFactory.GetAnimatedGlyph(QudGlyph.BattleSwords, pulseOn), fg, bg);
            }
        }

        // 9. Destaque sutil no tile sob o cursor do mouse!
        if (hasHover)
        {
            var hx = hoverWx - camX;
            var hy = hoverWy - camY;
            if (hx >= 0 && hx < QudViewportCols && hy >= 0 && hy < QudViewportRows)
            {
                surf.SetBackground(hx, hy, QudTheme.HoverBg);
            }
        }

        surf.IsDirty = true;
    }

    private void RenderInventoryOverlay(CharacterSheetMessage sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "EQUIPAMENTOS (9 SLOTS) & INVENTARIO", QudTheme.BorderGold);

        this.Print(2, 2, _inventoryFocusSlots ? "> SLOTS EQUIPADOS (clique p/ selecionar):" : "  SLOTS EQUIPADOS:", _inventoryFocusSlots ? QudTheme.AccentGold : QudTheme.AccentCyan, QudTheme.PanelBg);
        for (var i = 0; i < 9; i++)
        {
            var idx = i;
            var slot = (EquipmentSlot)idx;
            var label = EquipmentLoadout.GetSlotLabelPtBr(slot);
            var hovered = AddRowHotspot(2, 3 + idx, 62, () =>
            {
                _inventoryFocusSlots = true;
                _slotCursor = idx;
            }, $"Slot: {label}");
            var sel = _inventoryFocusSlots && _slotCursor == idx;
            var marker = sel ? ">" : " ";
            var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
            if (sheet.Equipped.TryGetValue(slot, out var item))
            {
                var handTag = item.HandRule == HandRule.TwoHanded ? " [2H]" : "";
                this.Print(2, 3 + idx, $"{marker} {label,-15}: {AsciiUiHelpers.Truncate(item.Name + handTag, 40)}".PadRight(62), GetRarityColor(item.Rarity), bg);
            }
            else
            {
                this.Print(2, 3 + idx, $"{marker} {label,-15}: (vazio)".PadRight(62), sel ? QudTheme.AccentGold : QudTheme.TextDim, bg);
            }
        }

        AsciiUiHelpers.DrawDivider(this, 2, 13, 62);
        this.Print(2, 14, !_inventoryFocusSlots ? $"> MOCHILA ({sheet.Inventory.Count} itens | Ouro: {sheet.Gold}g):" : $"  MOCHILA ({sheet.Inventory.Count} itens | Ouro: {sheet.Gold}g):", !_inventoryFocusSlots ? QudTheme.AccentGold : QudTheme.AccentCyan, QudTheme.PanelBg);

        if (sheet.Inventory.Count == 0)
        {
            this.Print(4, 16, "Mochila vazia. Derrote monstros ou visite a loja do Aldo!", QudTheme.TextDim, QudTheme.PanelBg);
        }
        else
        {
            _inventoryCursor = Math.Clamp(_inventoryCursor, 0, sheet.Inventory.Count - 1);
            var start = Math.Max(0, _inventoryCursor - 5);
            var visible = Math.Min(11, sheet.Inventory.Count - start);
            for (var i = 0; i < visible; i++)
            {
                var idx = start + i;
                var item = sheet.Inventory[idx];
                var hovered = AddRowHotspot(2, 16 + i, 62, () =>
                {
                    _inventoryFocusSlots = false;
                    _inventoryCursor = idx;
                }, item.Description);
                var selected = !_inventoryFocusSlots && idx == _inventoryCursor;
                var marker = selected ? ">" : " ";
                var slotShort = EquipmentLoadout.GetSlotLabelPtBr(item.Slot);
                var identTag = item.IsIdentified ? "" : " [? IDENTIFICAR]";
                var line = $"{marker} [{item.Rarity}] {item.Name} ({slotShort}){identTag}";
                var itemColor = selected ? QudTheme.AccentGold : (!item.IsIdentified ? QudTheme.AccentMagenta : GetRarityColor(item.Rarity));
                var bg = hovered ? QudTheme.HoverBg : (selected ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(2, 16 + i, AsciiUiHelpers.Truncate(line, 62).PadRight(62), itemColor, bg);
            }

            var sel = sheet.Inventory[_inventoryCursor];
            AsciiUiHelpers.DrawDivider(this, 2, 28, 62);
            this.Print(2, 29, AsciiUiHelpers.Truncate($"{sel.Name} (Nv.{sel.RequiredLevel}) | ATQ+{sel.BonusAtk} DEF+{sel.BonusDef} MATQ+{sel.BonusMatk} MDEF+{sel.BonusMdef}", 62), GetRarityColor(sel.Rarity), QudTheme.PanelBg);
            var st = sel.BonusStats;
            this.Print(2, 30, $"Atributos: FOR+{st.Str} VIT+{st.Vit} MAG+{st.Mag} ESP+{st.Spr} DES+{st.Dex} SOR+{st.Lck}", QudTheme.TextPrimary, QudTheme.PanelBg);
            if (!sel.IsIdentified)
                this.Print(2, 31, "Item selado! Clique em [Identificar IA] para revelar poder!", QudTheme.AccentMagenta, QudTheme.PanelBg);
            else if (sel.ProtectsEquipmentOnPvpDeath)
                this.Print(2, 31, "[AMULETO DE PROTECAO] Salva TODOS equipamentos ao morrer em PvP!", QudTheme.AccentGold, QudTheme.PanelBg);
            else if (sel.IsConsumable)
                this.Print(2, 31, $"[CONSUMIVEL] Restaura +{sel.RestoreHp} Vida / +{sel.RestoreMp} Mana.", QudTheme.AccentEmerald, QudTheme.PanelBg);
            else if (sel.GrantedSkill is not null)
                this.Print(2, 31, AsciiUiHelpers.Truncate($"Efeito Especial: [{sel.GrantedSkill.Name}] {sel.GrantedSkill.Description}", 62), QudTheme.AccentCyan, QudTheme.PanelBg);
        }

        // Botões clicáveis de inventário
        if (!_inventoryFocusSlots && sheet.Inventory.Count > 0)
        {
            var sel = sheet.Inventory[Math.Clamp(_inventoryCursor, 0, sheet.Inventory.Count - 1)];
            AddButton(2, 33, sel.IsConsumable ? "[ENTER] Usar" : "[ENTER] Equipar", QudTheme.AccentEmerald, () =>
            {
                if (sel.IsConsumable) _network.EnqueueSend(new UseItemIntent(sel.Id));
                else _network.EnqueueSend(new EquipItemIntent(sel.Id));
            });

            if (!sel.IsIdentified)
            {
                AddButton(21, 33, "[R] Identificar IA", QudTheme.AccentMagenta, () =>
                    _network.EnqueueSend(new IdentifyItemIntent(sel.Id)));
            }
        }
        else if (_inventoryFocusSlots)
        {
            var curSlot = (EquipmentSlot)_slotCursor;
            AddButton(2, 33, "[U] Desequipar Slot", QudTheme.AccentAmber, () =>
                _network.EnqueueSend(new UnequipSlotIntent(curSlot)));
        }

        AddButton(52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderCharacterOverlay(CharacterSheetMessage sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "FICHA DE PERSONAGEM & ATRIBUTOS", QudTheme.BorderBright);

        this.Print(2, 2, $"{AsciiUiHelpers.ToSafeAscii(sheet.Name)} | Nivel {sheet.Level} | XP: {sheet.Xp}/{sheet.XpToNextLevel} | {sheet.Gold}g", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(2, 4, $"Classe de Nascenca (Aleatoria):  {AsciiUiHelpers.ToSafeAscii(sheet.BirthClassName)}", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(2, 5, $"Classe Especializada (Escolha):  {AsciiUiHelpers.ToSafeAscii(sheet.SpecializedClassName)}", QudTheme.AccentEmerald, QudTheme.PanelBg);
        this.Print(2, 6, sheet.IsPureblood ? "Sinergia: SANGUE PURO (Maestria Duplicada)" : "Sinergia: CLASSE HIBRIDA (Duas Arvores Complementares)", sheet.IsPureblood ? QudTheme.AccentGold : QudTheme.AccentMagenta, QudTheme.PanelBg);

        AsciiUiHelpers.DrawDivider(this, 2, 8, 62);
        this.Print(2, 9, $"PONTOS DE ATRIBUTO DISPONIVEIS: {sheet.UnspentStatPoints}", sheet.UnspentStatPoints > 0 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);

        var b = sheet.BaseStats;
        var t = sheet.TotalStats;
        (StatKind Kind, string Label, int BaseVal, int TotalVal)[] rows =
        [
            (StatKind.Str, "[1] FOR (Forca)     ", b.Str, t.Str),
            (StatKind.Vit, "[2] VIT (Vitalidade)", b.Vit, t.Vit),
            (StatKind.Mag, "[3] MAG (Magia)     ", b.Mag, t.Mag),
            (StatKind.Spr, "[4] ESP (Espirito)  ", b.Spr, t.Spr),
            (StatKind.Dex, "[5] DES (Destreza)  ", b.Dex, t.Dex),
            (StatKind.Lck, "[6] SOR (Sorte)     ", b.Lck, t.Lck)
        ];

        for (var i = 0; i < rows.Length; i++)
        {
            var r = rows[i];
            this.Print(2, 11 + i, $"{r.Label}: Base {r.BaseVal,3} | Total {r.TotalVal,3}", QudTheme.TextPrimary, QudTheme.PanelBg);
            AddButton(48, 11 + i, "+1", sheet.UnspentStatPoints > 0 ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
                _network.EnqueueSend(new AllocateStatIntent(r.Kind)), tooltip: $"Alocar +1 ponto em {PtBrLabels.FormatStatFull(r.Kind)}");
        }

        var d = sheet.Derived;
        AsciiUiHelpers.DrawDivider(this, 2, 19, 62);
        this.Print(2, 20, "ATRIBUTOS DERIVADOS (COM EQUIPAMENTOS):", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(2, 22, $"Vida Max: {d.MaxHp,5}     Mana Max: {d.MaxMp,5}", QudTheme.AccentEmerald, QudTheme.PanelBg);
        this.Print(2, 23, $"ATQ     : {d.Atk,5}     DEF     : {d.Def,5}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(2, 24, $"MATQ    : {d.Matk,5}     MDEF    : {d.Mdef,5}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(2, 25, $"CRIT%   : {d.CritChance * 100,4:F1}%    ESQ%    : {d.EvadeChance * 100,4:F1}%", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(2, 26, $"BTA/t   : {d.AtbRatePerTick,5:F1} (a 20 Hz)", QudTheme.AccentCobalt, QudTheme.PanelBg);

        AddButton(2, 33, "[I] Inventario", QudTheme.AccentGold, () => _overlay = ActiveOverlay.Inventory);
        AddButton(20, 33, "[K] Habilidades", QudTheme.AccentMagenta, () => _overlay = ActiveOverlay.SkillTree);
        AddButton(52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderBattleArena(string selfId, BattleSnapshotDto battle, BiomeType biome)
    {
        var selfCombatant = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = selfCombatant?.Side ?? CombatantSide.Allies;
        var enemySide = selfSide == CombatantSide.Allies ? CombatantSide.Enemies : CombatantSide.Allies;

        var battleTitle = battle.PvpMode switch
        {
            PvpMode.ConsensualDuel => $"DUELO CONSENSUAL BTA (SEM PERDA) - {battle.BattleId}",
            PvpMode.OpenWorldPvp => $"PVP ABERTO (PERDA PARCIAL!) - {battle.BattleId}",
            _ => $"ARENA DE COMBATE BTA ({battle.BattleId})"
        };
        var borderCol = battle.PvpMode == PvpMode.OpenWorldPvp ? QudTheme.BorderCrimson : (battle.IsPvp ? QudTheme.BorderViolet : QudTheme.AccentAmber);
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, battleTitle, borderCol);

        // Linha 1: Cabeçalho de Chefe/Fase, Domínio Ativo ou Recurso de Classe
        if (battle.BossState is not null)
        {
            var bs = battle.BossState;
            var aggro = string.IsNullOrWhiteSpace(bs.TopThreatTargetName) ? "-" : bs.TopThreatTargetName;
            this.Print(2, 1, AsciiUiHelpers.Truncate($"FASE {bs.CurrentPhase}/{bs.TotalPhases}: {bs.PhaseName}  |  AMEACA: {aggro}", 62).PadRight(62), QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else if (battle.ActiveDomain is { RemainingTurns: > 0 } dom)
        {
            this.Print(2, 1, AsciiUiHelpers.Truncate($"[DOMINIO ATIVO] {dom.Name} ({dom.RemainingTurns}t) | Clique no alvo p/ mirar!", 62).PadRight(62), QudTheme.AccentMagenta, QudTheme.HeaderBg);
        }
        else if (selfCombatant is not null)
        {
            var resLine = $"{AsciiUiHelpers.Truncate(selfCombatant.ResourceName, 20)}: {selfCombatant.ClassCharges}/{selfCombatant.MaxClassCharges}  |  Clique no inimigo p/ mirar!";
            this.Print(2, 1, AsciiUiHelpers.Truncate(resLine, 62).PadRight(62), QudTheme.AccentCyan, QudTheme.PanelBg);
        }
        else
        {
            this.Print(2, 1, "ALIADOS (ESQ) vs INIMIGOS (DIR) - Clique no inimigo para mirar!", QudTheme.TextMuted, QudTheme.PanelBg);
        }

        var enemies = battle.Combatants.Where(c => c.Side == enemySide).ToList();
        var livingEnemies = enemies.Where(c => c.IsAlive).ToList();
        var selectedId = livingEnemies.Count > 0 ? livingEnemies[_selectedEnemyIndex % livingEnemies.Count].Id : null;

        // ===== PALCO ANIMADO DE COMBATE (Rows 2..12) =====
        Point? hoveredStageCell = null;
        if (_mouseOnScreen && _mouseCell.X >= 1 && _mouseCell.X <= ViewportWidth && _mouseCell.Y >= 2 && _mouseCell.Y < 2 + BattleStageAnimator.StageRows)
        {
            hoveredStageCell = new Point((_mouseCell.X - 1) / 2, _mouseCell.Y - 2);
        }

        _combatPopupSurface.Surface.Clear();
        var (_, stageHoveredEnemy) = _combatAnimator.RenderStage(
            _combatStageSurface.Surface,
            _combatPopupSurface.Surface,
            battle,
            selfId,
            selectedId,
            biome,
            hoveredStageCell);
        _combatPopupSurface.Surface.IsDirty = true;
        _hoveredStageEnemyId = stageHoveredEnemy;

        // Linha 13: Barra piscante de Telegraph ou divisória
        if (battle.ActiveTelegraph is not null)
        {
            var tele = battle.ActiveTelegraph;
            var pct = (int)Math.Round(100.0 * tele.ChargeTicks / Math.Max(1, tele.MaxChargeTicks));
            var pulse = ((int)(_elapsedSeconds * 6)) % 2 == 0;
            var intHint = tele.Interruptible ? " -> [0] INTERROMPER!" : " -> DEFENDA!";
            var teleText = $"[CONJURANDO: {tele.SkillName} {pct}%]{intHint}";
            this.Print(2, 13, AsciiUiHelpers.Truncate(teleText.PadRight(62), 62), pulse ? QudTheme.AccentGold : QudTheme.TextPrimary, QudTheme.DangerBg);
        }
        else
        {
            AsciiUiHelpers.DrawDivider(this, 2, 13, 62);
        }

        // ===== PAINEL COMPACTO DE STATUS (Rows 14..18: Esquerda Aliados | Direita Inimigos clicáveis) =====
        var allies = battle.Combatants.Where(c => c.Side == selfSide).ToList();
        for (var i = 0; i < Math.Min(4, allies.Count); i++)
        {
            var a = allies[i];
            var isSelf = a.Id == selfId;
            var atbPct = (int)Math.Round(100.0 * a.Atb / Math.Max(1, a.AtbMax));
            var statusTag = a.HasCounterStance
                ? " [CT]"
                : (a.IsDefending
                    ? " [D]"
                    : (!string.IsNullOrWhiteSpace(a.ActiveFormName)
                        ? " [F]"
                        : (a.ShieldHp > 0 ? $" [E{a.ShieldHp}]" : (a.IsSummon ? " [I]" : (a.ClassCharges > 0 ? $" [C{a.ClassCharges}]" : "")))));
            var line = $"{(isSelf ? "*" : " ")}{AsciiUiHelpers.Truncate(a.Name, 9)} {a.Hp}/{a.MaxHp} BTA:{atbPct,3}%{statusTag}";
            this.Print(2, 14 + i, AsciiUiHelpers.Truncate(line, 30), !a.IsAlive ? QudTheme.TextDim : (isSelf ? QudTheme.AccentGold : QudTheme.AccentCyan), QudTheme.PanelBg);
        }

        for (var i = 0; i < Math.Min(4, enemies.Count); i++)
        {
            var e = enemies[i];
            var livingIdx = livingEnemies.FindIndex(x => x.Id == e.Id);
            var hovered = livingIdx >= 0 && AddRowHotspot(33, 14 + i, 31, () => _selectedEnemyIndex = livingIdx, $"Mirar em {e.Name}");
            var isSel = e.Id == selectedId;
            var atbPct = (int)Math.Round(100.0 * e.Atb / Math.Max(1, e.AtbMax));
            var markTag = e.IsMarked ? "!" : "";
            var line = $"{(isSel ? ">" : " ")}{markTag}{AsciiUiHelpers.Truncate(e.Name, 10)} {e.Hp}/{e.MaxHp} {atbPct,3}%";
            var bg = hovered ? QudTheme.HoverBg : (isSel ? QudTheme.SelectedBg : QudTheme.PanelBg);
            this.Print(33, 14 + i, AsciiUiHelpers.Truncate(line, 31).PadRight(31), !e.IsAlive ? QudTheme.TextDim : (isSel ? QudTheme.AccentGold : QudTheme.AccentAmber), bg);
        }

        // ===== FILA DE 3 AÇÕES + AUTO-BATTLE (Rows 18..20) =====
        var serverQueue = selfCombatant?.ActionQueue;
        List<QueuedBattleAction> displayQueue;
        if (serverQueue is { Count: > 0 })
        {
            displayQueue = serverQueue;
        }
        else if (selfCombatant is not null && selfCombatant.QueuedAction != BattleActionType.None)
        {
            displayQueue = [new QueuedBattleAction(selfCombatant.QueuedAction, selfCombatant.QueuedTargetId, selfCombatant.QueuedSkillId, FormatActionPtBr(selfCombatant.QueuedAction))];
        }
        else if (_optimisticQueue.Count > 0 && (_elapsedSeconds - _optimisticQueueTimestamp) < 0.6)
        {
            displayQueue = _optimisticQueue;
        }
        else
        {
            displayQueue = [];
        }

        AsciiUiHelpers.DrawDivider(this, 2, 18, 62);
        this.Print(2, 19, $"FILA [{displayQueue.Count}/{BtaEngine.MaxQueuedActions}]:", displayQueue.Count > 0 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);

        for (var q = 0; q < BtaEngine.MaxQueuedActions; q++)
        {
            var hasItem = q < displayQueue.Count;
            var lbl = hasItem
                ? $"{q + 1}:{AsciiUiHelpers.Truncate(displayQueue[q].Label ?? FormatActionPtBr(displayQueue[q].Action), 10)}"
                : $"{q + 1}:(vazio)";
            var cardX = 14 + (q * 13);
            var cardFg = hasItem ? (q == 0 ? QudTheme.AccentGold : QudTheme.AccentCyan) : QudTheme.TextDim;
            var cardBg = hasItem ? QudTheme.SelectedBg : QudTheme.HeaderBg;
            this.Print(cardX, 19, $"[{lbl,-10}]", cardFg, cardBg);
        }

        AddButton(54, 19, "Limpar", QudTheme.AccentCrimson, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.None, null, clearQueue: true),
            tooltip: "Limpar todas as acoes da fila [Backspace]");

        // ===== BARRA DE COMANDOS CLICÁVEIS + AUTO-BTA + ATÉ 10 HABILIDADES ATIVAS EQUIPADAS (Rows 21..29) =====
        AsciiUiHelpers.DrawBox(this, 2, 21, 62, 9, "COMANDOS BTA & HABILIDADES EQUIPADAS (MAX 10 | FILA 3)", QudTheme.BorderGold);

        AddButton(4, 22, "[1]Atacar", QudTheme.TextPrimary, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.Attack, selectedId, displayLabel: "Atacar"));
        AddButton(15, 22, "[2]Def", QudTheme.AccentEmerald, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.Defend, null, displayLabel: "Defender"));
        AddButton(23, 22, "[3]Fugir", QudTheme.AccentAmber, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.Flee, null, displayLabel: "Fugir"));
        AddButton(33, 22, "[0]Interr", battle.ActiveTelegraph is not null ? QudTheme.AccentGold : QudTheme.AccentCrimson, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.Interrupt, battle.ActiveTelegraph?.CasterId ?? selectedId, displayLabel: "Interromp"));

        // Botão Combate Automático (DESLIGADO por padrão!)
        AddButton(45, 22, _autoBattleEnabled ? "[A]Auto:LIG" : "[A]Auto:DES",
            _autoBattleEnabled ? QudTheme.AccentEmerald : QudTheme.TextMuted,
            () => _autoBattleEnabled = !_autoBattleEnabled,
            isActive: _autoBattleEnabled,
            tooltip: "Ligar/Desligar Combate Automatico (desligado por padrao)");

        if (selfCombatant is not null && selfCombatant.ActiveSkills.Count > 0)
        {
            // Grade 2 colunas × 5 linhas exibindo TODAS as até 10 habilidades ativas equipadas!
            var count = Math.Min(10, selfCombatant.ActiveSkills.Count);
            for (var i = 0; i < count; i++)
            {
                var sk = selfCombatant.ActiveSkills[i];
                var col = i < 5 ? 0 : 1;
                var rowOffset = i % 5;
                var sx = col == 0 ? 4 : 34;
                var sy = 24 + rowOffset;
                var width = 28;

                var canCast = selfCombatant.Mp >= sk.MpCost;
                var targetPt = PtBrLabels.FormatTarget(sk.Target);
                var keyTag = i < 6 ? $"[{4 + i}]" : "[*]";
                var line = $"{keyTag}{AsciiUiHelpers.Truncate(sk.Name, 17)} ({sk.MpCost}M)";
                var hovered = AddRowHotspot(sx, sy, width, () =>
                    EnqueueBattleAction(battle.BattleId, BattleActionType.UseSkill, selectedId, sk.Id, sk.Name),
                    $"{sk.Name} ({sk.MpCost} Mana | {targetPt}): {sk.Description}");
                var bg = hovered ? QudTheme.HoverBg : QudTheme.PanelBg;
                this.Print(sx, sy, AsciiUiHelpers.Truncate(line, width).PadRight(width), canCast ? QudTheme.AccentCyan : QudTheme.TextDim, bg);
            }
        }
        else
        {
            this.Print(4, 25, "(Desbloqueie e equipe habilidades ativas na Teia [K]!)", QudTheme.TextDim, QudTheme.PanelBg);
        }

        this.Print(2, 30, "REGISTRO DE COMBATE:", QudTheme.TextMuted, QudTheme.PanelBg);
        var recent = battle.RecentLog.TakeLast(4).ToList();
        for (var i = 0; i < recent.Count; i++)
        {
            this.Print(2, 31 + i, AsciiUiHelpers.Truncate(recent[i], 62), QudTheme.AccentGold, QudTheme.PanelBg);
        }
    }

    private void RenderHudPanel(ClientStateSnapshot state)
    {
        var world = state.World!;
        var sheet = state.Sheet;
        AsciiUiHelpers.DrawBox(this, 66, 0, 34, 36, "PERSONAGEM & MUNDO", QudTheme.BorderTeal);

        var self = world.Self;
        this.Print(68, 2, $"{AsciiUiHelpers.Truncate(self.Name, 17)} Nv.{self.Level} {world.Gold}g", QudTheme.AccentGold, QudTheme.PanelBg);
        if (!string.IsNullOrEmpty(self.BirthClassName))
            this.Print(68, 3, AsciiUiHelpers.Truncate($"{self.BirthClassName} / {self.SpecializedClassName}", 30), QudTheme.AccentCyan, QudTheme.PanelBg);

        var (zoneLabel, zoneColor) = world.CurrentZoneType switch
        {
            ZoneType.SafeTown => ("VILA SEGURA", QudTheme.AccentEmerald),
            ZoneType.OpenPvp => ("ZONA PVP ABERTA!", QudTheme.AccentCrimson),
            _ => (FormatBiomeLabel(world.CurrentBiome).ToUpperInvariant(), QudTheme.AccentCyan)
        };
        this.Print(68, 4, AsciiUiHelpers.Truncate($"Zona: {zoneLabel}", 30), zoneColor, QudTheme.PanelBg);

        if (world.CombatLockSeconds > 0)
            this.Print(68, 5, $"[TRAVA DE COMBATE: {world.CombatLockSeconds}s!]", QudTheme.AccentCrimson, QudTheme.DangerBg);
        else if (state.PendingPartyInvite is not null || state.PendingDuelInvite is not null || state.PendingTradeFromName is not null)
            this.Print(68, 5, "[!] CONVITE PENDENTE -> [P]/[T]", QudTheme.AccentGold, QudTheme.HeaderBg);

        this.Print(68, 6, $"Vida {self.Hp}/{self.MaxHp}", QudTheme.AccentEmerald, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, 68, 7, 26, self.Hp, self.MaxHp, QudTheme.AccentEmerald, QudTheme.VoidBg);

        this.Print(68, 9, $"Mana {self.Mp}/{self.MaxMp}", QudTheme.AccentCobalt, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, 68, 10, 26, self.Mp, self.MaxMp, QudTheme.AccentCobalt, QudTheme.VoidBg);

        this.Print(68, 12, $"EXP  {world.Xp}/{world.XpToNextLevel}", QudTheme.AccentGold, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, 68, 13, 26, world.Xp, world.XpToNextLevel, QudTheme.AccentGold, QudTheme.VoidBg);

        if (world.UnspentStatPoints > 0 || world.UnspentSkillPoints > 0)
            this.Print(68, 15, $"PONTOS! Atr:{world.UnspentStatPoints}[C] Hab:{world.UnspentSkillPoints}[K]", QudTheme.AccentGold, QudTheme.PanelBg);
        else
            this.Print(68, 15, "ATRIBUTOS TOTAIS:", QudTheme.AccentCyan, QudTheme.PanelBg);

        var s = world.SelfStats;
        this.Print(68, 16, $"FOR:{s.Str,3}  VIT:{s.Vit,3}  MAG:{s.Mag,3}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(68, 17, $"ESP:{s.Spr,3}  DES:{s.Dex,3}  SOR:{s.Lck,3}", QudTheme.TextPrimary, QudTheme.PanelBg);

        var bagCount = sheet?.Inventory.Count ?? 0;
        var eqCount = sheet?.Equipped.Count ?? 0;
        this.Print(68, 19, $"Equip:{eqCount}/9 Moch:{bagCount} Ouro:{world.Gold}g", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(68, 20, $"Jog:{world.Players.Count} Mon:{world.Monsters.Count} NPC:{world.Npcs?.Count ?? 0}", QudTheme.TextMuted, QudTheme.PanelBg);

        if (state.Party is not null)
        {
            this.Print(68, 21, $"GRUPO ({state.Party.Members.Count}/5):", QudTheme.AccentEmerald, QudTheme.PanelBg);
            var pRow = 22;
            foreach (var m in state.Party.Members.Take(2))
                this.Print(68, pRow++, AsciiUiHelpers.Truncate($" * {m.Name} {m.Hp}/{m.MaxHp}", 30), QudTheme.TextPrimary, QudTheme.PanelBg);
        }
        else if (world.ActiveEvent is not null)
        {
            this.Print(68, 22, AsciiUiHelpers.Truncate($"EVT: {world.ActiveEvent.Title}", 30), QudTheme.AccentMagenta, QudTheme.PanelBg);
        }

        // ===== BOTÕES CLICÁVEIS DO HUD (QUD CHROME) =====
        AsciiUiHelpers.DrawDivider(this, 68, 24, 30);
        AddButton(68, 25, "[E] Interagir", QudTheme.AccentEmerald, () => _network.EnqueueSend(new InteractIntent()), fixedWidth: 15);
        AddButton(84, 25, "[I] Itens", QudTheme.AccentGold, () => _overlay = _overlay == ActiveOverlay.Inventory ? ActiveOverlay.None : ActiveOverlay.Inventory, isActive: _overlay == ActiveOverlay.Inventory, fixedWidth: 14);

        AddButton(68, 27, "[C] Ficha", QudTheme.AccentCyan, () => _overlay = _overlay == ActiveOverlay.Character ? ActiveOverlay.None : ActiveOverlay.Character, isActive: _overlay == ActiveOverlay.Character, fixedWidth: 15);
        AddButton(84, 27, "[K] Arvore", QudTheme.AccentMagenta, () => _overlay = _overlay == ActiveOverlay.SkillTree ? ActiveOverlay.None : ActiveOverlay.SkillTree, isActive: _overlay == ActiveOverlay.SkillTree, fixedWidth: 14);

        AddButton(68, 29, "[P] Social/PvP", QudTheme.AccentCyan, () => _overlay = _overlay == ActiveOverlay.SocialParty ? ActiveOverlay.None : ActiveOverlay.SocialParty, isActive: _overlay == ActiveOverlay.SocialParty, fixedWidth: 15);
        AddButton(84, 29, "[T] Troca", QudTheme.AccentGold, () =>
        {
            if (state.ActiveTrade is not null) _overlay = ActiveOverlay.Trade;
            else if (!string.IsNullOrWhiteSpace(state.PendingTradeFromId)) { _network.EnqueueSend(new TradeIntent("accept")); _overlay = ActiveOverlay.Trade; }
            else _overlay = ActiveOverlay.SocialParty;
        }, isActive: _overlay == ActiveOverlay.Trade, fixedWidth: 14);

        AddButton(68, 31, "[M] Masmorras & Raides", QudTheme.AccentMagenta, () => _overlay = _overlay == ActiveOverlay.DungeonsAndRaids ? ActiveOverlay.None : ActiveOverlay.DungeonsAndRaids, isActive: _overlay == ActiveOverlay.DungeonsAndRaids, fixedWidth: 30);

        AddButton(68, 33, "[ESC] Sair/Tro", QudTheme.AccentAmber, () => _overlay = ActiveOverlay.PauseMenu, fixedWidth: 14, tooltip: "Abrir menu para trocar de personagem ou sair do jogo");
        AddButton(83, 33, "[F11] Tela", QudTheme.AccentGold, () => Game.Instance.ToggleFullScreen(), fixedWidth: 15, tooltip: "Alternar Tela Cheia (ideal para 4K!)");
        this.Print(68, 34, $"AutoBTA:{(_autoBattleEnabled ? "LIG" : "DES")}  Pos:({self.X},{self.Y})", _autoBattleEnabled ? QudTheme.AccentEmerald : QudTheme.TextDim, QudTheme.PanelBg);
    }

    private void RenderLogPanel()
    {
        var title = _npcTalkInputActive
            ? "FALAR COM NPC (ENTER envia / ESC cancela)"
            : (_chatInputActive
                ? $"CONVERSA [{PtBrLabels.FormatChatChannel(_chatChannel).ToUpperInvariant()}] ([TAB] canal | /w Nome msg | ENTER envia)"
                : "REGISTRO DO MUNDO & CONVERSA");
        AsciiUiHelpers.DrawBox(this, 0, 36, 100, 8, title, (_chatInputActive || _npcTalkInputActive) ? QudTheme.BorderGold : QudTheme.BorderTeal);

        // Abas clicáveis de canal de chat no canto superior direito do painel de log
        AddButton(62, 36, "Global", QudTheme.AccentCyan, () => _chatChannel = ChatChannel.Global, isActive: _chatChannel == ChatChannel.Global);
        AddButton(71, 36, "Local", QudTheme.TextPrimary, () => _chatChannel = ChatChannel.Local, isActive: _chatChannel == ChatChannel.Local);
        AddButton(79, 36, "Grupo", QudTheme.AccentEmerald, () => _chatChannel = ChatChannel.Party, isActive: _chatChannel == ChatChannel.Party);
        AddButton(88, 36, "Falar", QudTheme.AccentGold, () =>
        {
            _chatInputActive = true;
            _npcTalkInputActive = false;
            _chatBuffer.Clear();
        }, isActive: _chatInputActive);

        var maxLines = 5;
        var recent = _logHistory.TakeLast(maxLines).ToList();
        for (var i = 0; i < recent.Count; i++)
        {
            var entry = recent[i];
            var fg = entry.Category switch
            {
                "combat" => QudTheme.AccentAmber,
                "global" or "chat" => QudTheme.AccentCyan,
                "local" => QudTheme.TextPrimary,
                "party" => QudTheme.AccentEmerald,
                "whisper" => QudTheme.AccentMagenta,
                "npc" => QudTheme.AccentGold,
                "trade" => QudTheme.AccentGold,
                "event" => QudTheme.AccentMagenta,
                "pvp" => QudTheme.AccentCrimson,
                "error" => QudTheme.AccentCrimson,
                _ => QudTheme.TextMuted
            };
            this.Print(2, 37 + i, AsciiUiHelpers.Truncate(entry.Text, 96), fg, QudTheme.PanelBg);
        }

        if (_chatInputActive || _npcTalkInputActive)
        {
            var prefix = _npcTalkInputActive ? "[NPC] > " : $"[{PtBrLabels.FormatChatChannel(_chatChannel)}] > ";
            this.Print(2, 42, (prefix + AsciiUiHelpers.Truncate(_chatBuffer.ToString(), 84) + "_").PadRight(96), QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else
        {
            var hint = !string.IsNullOrWhiteSpace(_hoverInfoText)
                ? $"Inspecao: {_hoverInfoText}"
                : "Clique aqui ou pressione [ENTER] para falar | Clique no mapa para andar/interagir!";
            var hovered = AddRowHotspot(2, 42, 96, () =>
            {
                _chatInputActive = true;
                _npcTalkInputActive = false;
                _chatBuffer.Clear();
            });
            this.Print(2, 42, AsciiUiHelpers.Truncate(hint, 96).PadRight(96), hovered ? QudTheme.AccentGold : QudTheme.TextDim, hovered ? QudTheme.HoverBg : QudTheme.HeaderBg);
        }
    }

    private static (Color Fg, Color Bg) GetQudTerrainColors(TileType tile, int x, int y) => tile switch
    {
        TileType.Grass => ((x + y) % 2 == 0) ? QudTheme.Grass : QudTheme.GrassAlt,
        TileType.Tree => QudTheme.Tree,
        TileType.Water => QudTheme.Water,
        TileType.StoneWall => QudTheme.StoneWall,
        TileType.Road => QudTheme.Road,
        TileType.TownFloor => QudTheme.TownFloor,
        TileType.PvpGround => QudTheme.PvpGround,
        TileType.DungeonPortal => QudTheme.DungeonPortal,
        TileType.Swamp => QudTheme.Swamp,
        TileType.Sand => QudTheme.Sand,
        TileType.Mountain => QudTheme.Mountain,
        TileType.DungeonFloor => QudTheme.DungeonFloor,
        TileType.TreasureChest => QudTheme.TreasureChest,
        TileType.TrapTile => QudTheme.TrapTile,
        TileType.Snow => QudTheme.Snow,
        TileType.Lava => QudTheme.Lava,
        TileType.RuinsFloor => QudTheme.RuinsFloor,
        TileType.AbyssGround => QudTheme.AbyssGround,
        TileType.Crystal => QudTheme.Crystal,
        TileType.Bridge => QudTheme.Bridge,
        _ => QudTheme.Grass
    };

    private static Color GetRarityColor(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Comum => QudTheme.TextPrimary,
        ItemRarity.Incomum => QudTheme.AccentEmerald,
        ItemRarity.Raro => QudTheme.AccentCobalt,
        ItemRarity.Epico => QudTheme.AccentMagenta,
        ItemRarity.Lendario => QudTheme.AccentGold,
        ItemRarity.Mitico => QudTheme.AccentCrimson,
        _ => QudTheme.TextPrimary
    };

    private static string FormatBiomeLabel(BiomeType biome) => biome switch
    {
        BiomeType.Town => "Cidade Segura",
        BiomeType.Plains => "Planicies (Nv.1-6)",
        BiomeType.Forest => "Floresta (Nv.6-15)",
        BiomeType.Swamp => "Pantano (Nv.14-25)",
        BiomeType.Desert => "Deserto (Nv.24-38)",
        BiomeType.Tundra => "Tundra Glacial (Nv.35-50)",
        BiomeType.Volcano => "Vulcao (Nv.48-65)",
        BiomeType.ArcaneRuins => "Ruinas Arcanas (Nv.62-78)",
        BiomeType.CorruptedAbyss => "Abismo (Nv.76-95)",
        BiomeType.PvpFrontier => "Fronteira PvP",
        _ => "Slopia"
    };

    private static string FormatStatusShort(StatusEffectKind status) => PtBrLabels.FormatStatusShort(status);

    private static string FormatActionPtBr(BattleActionType action) => action switch
    {
        BattleActionType.Attack => "Atacar",
        BattleActionType.Defend => "Defender",
        BattleActionType.Flee => "Fugir",
        BattleActionType.UseSkill => "Habil.",
        BattleActionType.Interrupt => "Interromp",
        _ => "-"
    };
}
