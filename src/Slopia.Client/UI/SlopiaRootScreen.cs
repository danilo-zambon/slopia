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
    DungeonsAndRaids = 7
}

/// <summary>
/// Tela principal (100×44) do cliente Slopia em SadConsole:
/// - Visual Caves of Qud: viewport de sprites pixel-art 16×16 (32×34) + molduras CP437 ornamentadas e paleta abissal
/// - Suporte completo a Mouse + Teclado em todas as telas, menus, mapa e combate
/// - Combate BTA com Fila de até 3 ações, Telegraphs [CONJURANDO], Aggro e Interrupção [0]
/// </summary>
public sealed partial class SlopiaRootScreen : SadConsoleCanvas
{
    public const int ScreenWidth = 100;
    public const int ScreenHeight = 44;
    private const int ViewportWidth = 64;
    private const int ViewportHeight = 34;
    private const int QudViewportCols = 32; // 32 * 16px = 512px == 64 * 8px
    private const int QudViewportRows = 34; // 34 * 16px = 544px == 34 * 16px

    private readonly GameNetworkClient _network;
    private readonly List<ClassSummaryDto> _classes;
    private readonly List<UiLogEntry> _logHistory = [];
    private readonly ScreenSurface _mapSurface;
    private readonly ScreenSurface _combatStageSurface;
    private readonly ScreenSurface _combatPopupSurface;
    private readonly LoopHeroCombatAnimator _combatAnimator = new();
    private bool _useQudTiles = true;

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

    private ActiveOverlay _overlay = ActiveOverlay.None;
    private int _inventoryCursor;
    private bool _inventoryFocusSlots;
    private int _slotCursor;
    private int _skillCursor;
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
        _classes = classCatalog.ToSummaries();
        _playerName = initialName;
        _serverUrl = initialServerUrl;

        if (!string.IsNullOrWhiteSpace(preferredClassId))
        {
            var idx = _classes.FindIndex(c => c.Id.Equals(preferredClassId, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) _selectedClassIndex = idx;
        }

        // Superfície dedicada de sprites pixel-art 16×16 estilo Caves of Qud encaixada na viewport do mapa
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

        // Palco de animação de combate estilo Loop Hero (32×11 sprites Qud lado a lado!)
        _combatStageSurface = new ScreenSurface(LoopHeroCombatAnimator.StageCols, LoopHeroCombatAnimator.StageRows)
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

        // Camada transparente sobre o palco Loop Hero para números flutuantes nítidos (-42, CRIT!, +35 HP)
        _combatPopupSurface = new ScreenSurface(ViewportWidth, LoopHeroCombatAnimator.StageRows)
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

        // Atualiza animações estilo Loop Hero e Auto-Battle (quando ligado)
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
        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            _chatInputActive = true;
            _npcTalkInputActive = false;
            _chatBuffer.Clear();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.V))
        {
            _useQudTiles = !_useQudTiles;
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

        if (_overlay == ActiveOverlay.SkillTree && sheet.AvailableTreeNodes.Count > 0)
        {
            _skillCursor = Math.Clamp(_skillCursor, 0, sheet.AvailableTreeNodes.Count - 1);
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
                _skillCursor = (_skillCursor - 1 + sheet.AvailableTreeNodes.Count) % sheet.AvailableTreeNodes.Count;
            else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
                _skillCursor = (_skillCursor + 1) % sheet.AvailableTreeNodes.Count;
            else if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.E))
            {
                var node = sheet.AvailableTreeNodes[_skillCursor];
                _network.EnqueueSend(new UnlockSkillNodeIntent(node.NodeId));
            }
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
        _mapSurface.IsVisible = !inBattle && _overlay == ActiveOverlay.None && _useQudTiles;
        _combatStageSurface.IsVisible = inBattle;
        _combatPopupSurface.IsVisible = inBattle;

        if (inBattle)
            RenderBattleArena(state.Welcome.PlayerId, state.Battle!.Battle, state.World.CurrentBiome);
        else if (_overlay == ActiveOverlay.Inventory && state.Sheet is not null)
            RenderInventoryOverlay(state.Sheet);
        else if (_overlay == ActiveOverlay.Character && state.Sheet is not null)
            RenderCharacterOverlay(state.Sheet);
        else if (_overlay == ActiveOverlay.SkillTree && state.Sheet is not null)
            RenderSkillTreeOverlay(state.Sheet);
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

        RenderHudPanel(state);
        RenderLogPanel();
    }

    private void RenderLoginScreen()
    {
        AsciiUiHelpers.DrawBox(this, 8, 3, 84, 37, "SLOPIA - RPG TATICO MULTIPLAYER (ESTILO CAVES OF QUD)", QudTheme.BorderBright);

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
        this.Print(42, 17, AsciiUiHelpers.Truncate($"{cls.Name} ({cls.PrimaryStatsLabel})", 34).PadRight(34), QudTheme.AccentEmerald, QudTheme.HeaderBg);
        AddButton(77, 17, ">", QudTheme.AccentGold, () =>
        {
            _loginFieldIndex = 1;
            _selectedClassIndex = (_selectedClassIndex + 1) % _classes.Count;
        });

        this.Print(16, 19, $"Arquetipo: {AsciiUiHelpers.Truncate(cls.Archetype, 68)}", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(16, 20, AsciiUiHelpers.Truncate(cls.Lore, 72), QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(16, 21, "(Classe de Nascenca e 15 pontos de stat serao sorteados ao criar!)", QudTheme.TextDim, QudTheme.PanelBg);

        AddRowHotspot(12, 24, 74, () => _loginFieldIndex = 2);
        this.Print(14, 24, $"{(_loginFieldIndex == 2 ? ">" : " ")} Servidor (WS):", _loginFieldIndex == 2 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(35, 24, AsciiUiHelpers.ToSafeAscii(_serverUrl) + (_loginFieldIndex == 2 ? "_" : ""), QudTheme.TextPrimary, QudTheme.HeaderBg);

        AddButton(34, 28, ">>> ENTRAR NO MUNDO <<<", QudTheme.AccentEmerald, TriggerLoginConnect, fixedWidth: 27);

        this.Print(14, 32, "Mouse ou Teclado: Clique nos campos/botoes ou use [TAB/Setas/ENTER]", QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(14, 35, $"Status: {AsciiUiHelpers.Truncate(_network.StatusText, 68)}", QudTheme.AccentAmber, QudTheme.PanelBg);
    }

    private void RenderWorldMap(WelcomeMessage welcome, WorldSnapshotMessage world, InstanceStateMessage? instanceState)
    {
        var usingInstance = instanceState?.Instance is not null && instanceState.TileRows is not null;
        var tileRows = usingInstance ? instanceState!.TileRows! : welcome.TileRows;
        var mapW = usingInstance ? instanceState!.MapWidth : welcome.MapWidth;
        var mapH = usingInstance ? instanceState!.MapHeight : welcome.MapHeight;

        var viewW = _useQudTiles ? QudViewportCols : ViewportWidth;
        var viewH = _useQudTiles ? QudViewportRows : ViewportHeight;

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

        if (_useQudTiles)
        {
            RenderQudSpriteViewport(world, tileRows, camX, camY, animFrame, pulseOn, hasHover, hoverWx, hoverWy);
        }
        else
        {
            RenderClassicAsciiViewport(world, tileRows, camX, camY, pulseOn);
        }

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

        // 1. Terreno Caves of Qud 16×16 com ondas de água defasadas por posição (efeito vivo!)
        var wavePhase = (int)(_elapsedSeconds * 2.5);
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
                var tileAnim = tile == TileType.Water ? (((mx + my + wavePhase) % 2) == 0) : animFrame;
                var glyph = QudTilesetFactory.PickTerrainGlyph(tile, mx, my, tileAnim);
                var (fg, bg) = GetQudTerrainColors(tile, mx, my);
                if (tile == TileType.TreasureChest && pulseOn)
                    fg = Color.White;
                surf.SetGlyph(vx, vy, (int)glyph, fg, bg);
            }
        }

        // 1b. Partículas ambientes vivas no mundo (vaga-lumes, esporos, areia, brasas)
        for (var p = 0; p < 10; p++)
        {
            var px = (int)(((_elapsedSeconds * (1.6 + (p % 3) * 0.5)) + (p * 9)) % QudViewportCols);
            var py = (int)(((_elapsedSeconds * (0.7 + (p % 2) * 0.4)) + (p * 5)) % QudViewportRows);
            var curTile = (camY + py < tileRows.Length && camX + px < tileRows[camY + py].Length)
                ? TileGlyphs.FromChar(tileRows[camY + py][camX + px])
                : TileType.Grass;
            if (curTile is TileType.Grass or TileType.Swamp or TileType.Sand or TileType.PvpGround or TileType.DungeonFloor)
            {
                var moteCol = world.CurrentBiome switch
                {
                    BiomeType.Swamp => QudTheme.AccentEmerald,
                    BiomeType.Desert => QudTheme.AccentGold,
                    BiomeType.PvpFrontier => QudTheme.AccentCrimson,
                    _ => QudTheme.AccentCyan
                };
                surf.SetGlyph(px, py, (int)QudGlyph.FxAmbientMote, moteCol, surf.GetBackground(px, py));
            }
        }

        // 2. Marcador de Evento Mundial (Farol pulsante)
        if (world.ActiveEvent is not null)
        {
            var ex = world.ActiveEvent.CenterX - camX;
            var ey = world.ActiveEvent.CenterY - camY;
            if (ex >= 0 && ex < QudViewportCols && ey >= 0 && ey < QudViewportRows)
            {
                surf.SetGlyph(ex, ey, (int)QudGlyph.EventBeacon, pulseOn ? QudTheme.AccentGold : QudTheme.AccentMagenta, QudTheme.DangerBg);
            }
        }

        // 3. Monstros & Bosses (sprites 16×16 individuais)
        foreach (var monster in world.Monsters)
        {
            if (monster.InBattleId is not null) continue;
            var sx = monster.X - camX;
            var sy = monster.Y - camY;
            if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
            {
                var mGlyph = QudTilesetFactory.PickMonsterGlyph(monster);
                var mFg = mGlyph switch
                {
                    QudGlyph.BossRaid => QudTheme.AccentCrimson,
                    QudGlyph.BossDungeon => QudTheme.AccentMagenta,
                    QudGlyph.MonsterSlime or QudGlyph.MonsterEnt or QudGlyph.MonsterHydra => QudTheme.AccentEmerald,
                    QudGlyph.MonsterSpecter or QudGlyph.MonsterCosmic => QudTheme.AccentMagenta,
                    QudGlyph.MonsterGolem => QudTheme.AccentGold,
                    QudGlyph.MonsterWolf => QudTheme.TextPrimary,
                    _ => QudTheme.AccentAmber
                };
                var bg = surf.GetBackground(sx, sy);
                surf.SetGlyph(sx, sy, (int)mGlyph, mFg, bg);
            }
        }

        // 4. NPCs da Vila e Eventos
        if (world.Npcs is not null)
        {
            foreach (var npc in world.Npcs)
            {
                var sx = npc.X - camX;
                var sy = npc.Y - camY;
                if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
                {
                    var nGlyph = QudTilesetFactory.PickNpcGlyph(npc.Role);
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
                    surf.SetGlyph(sx, sy, (int)nGlyph, nFg, bg);
                }
            }
        }

        // 5. Corpses PvP (%) — Crânio e costelas estilo Tibia/Qud
        if (world.Corpses is not null)
        {
            foreach (var corpse in world.Corpses)
            {
                var sx = corpse.X - camX;
                var sy = corpse.Y - camY;
                if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
                {
                    surf.SetGlyph(sx, sy, (int)QudGlyph.CorpseRibcage, pulseOn ? QudTheme.AccentMagenta : QudTheme.AccentCrimson, QudTheme.DangerBg);
                }
            }
        }

        // 6. Outros Jogadores
        foreach (var p in world.Players)
        {
            if (p.Id == world.Self.Id) continue;
            var sx = p.X - camX;
            var sy = p.Y - camY;
            if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
            {
                var isParty = p.PartyId is not null && p.PartyId == world.Self.PartyId;
                var pGlyph = isParty ? QudGlyph.PartyAlly : QudGlyph.OtherPlayer;
                var fg = p.IsDisconnectedCombatLocked
                    ? QudTheme.AccentCrimson
                    : (p.InBattleId is not null ? QudTheme.AccentMagenta : (isParty ? QudTheme.AccentEmerald : QudTheme.AccentCyan));
                var bg = surf.GetBackground(sx, sy);
                surf.SetGlyph(sx, sy, (int)pGlyph, fg, bg);
            }
        }

        // 7. Jogador Local (HeroSelf — icônico andarilho Qud dourado/ciano!)
        var selfSx = world.Self.X - camX;
        var selfSy = world.Self.Y - camY;
        if (selfSx >= 0 && selfSx < QudViewportCols && selfSy >= 0 && selfSy < QudViewportRows)
        {
            var bg = surf.GetBackground(selfSx, selfSy);
            surf.SetGlyph(selfSx, selfSy, (int)QudGlyph.HeroSelf, QudTheme.AccentGold, bg);
        }

        // 8. Batalhas Ativas (Espadas Cruzadas pulsantes!)
        foreach (var marker in world.Battles)
        {
            var sx = marker.X - camX;
            var sy = marker.Y - camY;
            if (sx >= 0 && sx < QudViewportCols && sy >= 0 && sy < QudViewportRows)
            {
                var fg = marker.IsPvp ? (pulseOn ? QudTheme.AccentCrimson : QudTheme.AccentMagenta) : (pulseOn ? QudTheme.AccentGold : QudTheme.AccentCrimson);
                var bg = pulseOn ? QudTheme.DangerBg : QudTheme.VoidBg;
                surf.SetGlyph(sx, sy, (int)QudGlyph.BattleSwords, fg, bg);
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

    private void RenderClassicAsciiViewport(WorldSnapshotMessage world, string[] tileRows, int camX, int camY, bool pulseOn)
    {
        for (var vy = 0; vy < ViewportHeight; vy++)
        {
            var my = camY + vy;
            if (my >= tileRows.Length) break;
            var row = tileRows[my];
            for (var vx = 0; vx < ViewportWidth; vx++)
            {
                var mx = camX + vx;
                if (mx >= row.Length) break;
                var ch = row[mx];
                var (fg, bg) = GetQudTerrainColors(TileGlyphs.FromChar(ch), mx, my);
                this.SetGlyph(vx + 1, vy + 1, ch, fg, bg);
            }
        }

        foreach (var m in world.Monsters.Where(x => x.InBattleId is null))
        {
            var sx = m.X - camX; var sy = m.Y - camY;
            if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
                this.SetGlyph(sx + 1, sy + 1, m.Glyph, QudTheme.AccentAmber, QudTheme.VoidBg);
        }

        if (world.Npcs is not null)
        {
            foreach (var n in world.Npcs)
            {
                var sx = n.X - camX; var sy = n.Y - camY;
                if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
                    this.SetGlyph(sx + 1, sy + 1, n.Glyph, QudTheme.AccentGold, QudTheme.VoidBg);
            }
        }

        if (world.Corpses is not null)
        {
            foreach (var c in world.Corpses)
            {
                var sx = c.X - camX; var sy = c.Y - camY;
                if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
                    this.SetGlyph(sx + 1, sy + 1, '%', pulseOn ? QudTheme.AccentMagenta : QudTheme.AccentCrimson, QudTheme.DangerBg);
            }
        }

        foreach (var p in world.Players.Where(x => x.Id != world.Self.Id))
        {
            var sx = p.X - camX; var sy = p.Y - camY;
            if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
                this.SetGlyph(sx + 1, sy + 1, '@', QudTheme.AccentCyan, QudTheme.VoidBg);
        }

        var selfSx = world.Self.X - camX; var selfSy = world.Self.Y - camY;
        if (selfSx >= 0 && selfSx < ViewportWidth && selfSy >= 0 && selfSy < ViewportHeight)
            this.SetGlyph(selfSx + 1, selfSy + 1, '@', QudTheme.AccentGold, QudTheme.VoidBg);

        foreach (var b in world.Battles)
        {
            var sx = b.X - camX; var sy = b.Y - camY;
            if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
                this.SetGlyph(sx + 1, sy + 1, 'X', pulseOn ? QudTheme.AccentGold : QudTheme.AccentCrimson, QudTheme.DangerBg);
        }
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
            this.Print(2, 29, AsciiUiHelpers.Truncate($"{sel.Name} (Lv.{sel.RequiredLevel}) | ATK+{sel.BonusAtk} DEF+{sel.BonusDef} MATK+{sel.BonusMatk} MDEF+{sel.BonusMdef}", 62), GetRarityColor(sel.Rarity), QudTheme.PanelBg);
            var st = sel.BonusStats;
            this.Print(2, 30, $"Stats: STR+{st.Str} VIT+{st.Vit} MAG+{st.Mag} SPR+{st.Spr} DEX+{st.Dex} LCK+{st.Lck}", QudTheme.TextPrimary, QudTheme.PanelBg);
            if (!sel.IsIdentified)
                this.Print(2, 31, "Item selado! Clique em [Identificar IA] para revelar poder!", QudTheme.AccentMagenta, QudTheme.PanelBg);
            else if (sel.ProtectsEquipmentOnPvpDeath)
                this.Print(2, 31, "[AMULETO DE PROTECAO] Salva TODOS equipamentos ao morrer em PvP!", QudTheme.AccentGold, QudTheme.PanelBg);
            else if (sel.IsConsumable)
                this.Print(2, 31, $"[CONSUMIVEL] Restaura +{sel.RestoreHp} HP / +{sel.RestoreMp} MP.", QudTheme.AccentEmerald, QudTheme.PanelBg);
            else if (sel.GrantedSkill is not null)
                this.Print(2, 31, AsciiUiHelpers.Truncate($"Efeito DSL: [{sel.GrantedSkill.Name}] {sel.GrantedSkill.Description}", 62), QudTheme.AccentCyan, QudTheme.PanelBg);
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
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "FICHA DE PERSONAGEM & ATRIBUTOS FF7", QudTheme.BorderBright);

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
            (StatKind.Str, "[1] STR (Forca)     ", b.Str, t.Str),
            (StatKind.Vit, "[2] VIT (Vitalidade)", b.Vit, t.Vit),
            (StatKind.Mag, "[3] MAG (Magia)     ", b.Mag, t.Mag),
            (StatKind.Spr, "[4] SPR (Espirito)  ", b.Spr, t.Spr),
            (StatKind.Dex, "[5] DEX (Destreza)  ", b.Dex, t.Dex),
            (StatKind.Lck, "[6] LCK (Sorte)     ", b.Lck, t.Lck)
        ];

        for (var i = 0; i < rows.Length; i++)
        {
            var r = rows[i];
            this.Print(2, 11 + i, $"{r.Label}: Base {r.BaseVal,3} | Total {r.TotalVal,3}", QudTheme.TextPrimary, QudTheme.PanelBg);
            AddButton(48, 11 + i, "+1", sheet.UnspentStatPoints > 0 ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
                _network.EnqueueSend(new AllocateStatIntent(r.Kind)), tooltip: $"Alocar +1 ponto em {r.Kind}");
        }

        var d = sheet.Derived;
        AsciiUiHelpers.DrawDivider(this, 2, 19, 62);
        this.Print(2, 20, "ATRIBUTOS DERIVADOS (COM EQUIPAMENTOS):", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(2, 22, $"HP Max : {d.MaxHp,5}      MP Max : {d.MaxMp,5}", QudTheme.AccentEmerald, QudTheme.PanelBg);
        this.Print(2, 23, $"ATK    : {d.Atk,5}      DEF    : {d.Def,5}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(2, 24, $"MATK   : {d.Matk,5}      MDEF   : {d.Mdef,5}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(2, 25, $"CRIT%  : {d.CritChance * 100,4:F1}%     EVA%   : {d.EvadeChance * 100,4:F1}%", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(2, 26, $"BTA/t  : {d.AtbRatePerTick,5:F1} (a 20 Hz)", QudTheme.AccentCobalt, QudTheme.PanelBg);

        AddButton(2, 33, "[I] Inventario", QudTheme.AccentGold, () => _overlay = ActiveOverlay.Inventory);
        AddButton(20, 33, "[K] Skills", QudTheme.AccentMagenta, () => _overlay = ActiveOverlay.SkillTree);
        AddButton(52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderSkillTreeOverlay(CharacterSheetMessage sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "ARVORES DE HABILIDADES (2 CLASSES)", QudTheme.BorderViolet);

        this.Print(2, 2, $"Pontos de Skill: {sheet.UnspentSkillPoints} | Nivel: {sheet.Level}", sheet.UnspentSkillPoints > 0 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(2, 3, $"Classes: {AsciiUiHelpers.ToSafeAscii(sheet.BirthClassName)} + {AsciiUiHelpers.ToSafeAscii(sheet.SpecializedClassName)}", QudTheme.AccentCyan, QudTheme.PanelBg);

        var nodes = sheet.AvailableTreeNodes;
        if (nodes.Count > 0)
        {
            _skillCursor = Math.Clamp(_skillCursor, 0, nodes.Count - 1);
            var start = Math.Max(0, _skillCursor - 5);
            var visible = Math.Min(11, nodes.Count - start);
            var row = 5;
            for (var i = 0; i < visible && row < 27; i++)
            {
                var idx = start + i;
                var node = nodes[idx];
                var hovered = AddRowHotspot(2, row, 62, () => _skillCursor = idx, node.Skill.Description);
                var unlocked = sheet.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase);
                var parentOk = string.IsNullOrWhiteSpace(node.ParentNodeId) || sheet.UnlockedNodeIds.Contains(node.ParentNodeId, StringComparer.OrdinalIgnoreCase);
                var canUnlock = !unlocked && parentOk && sheet.Level >= node.RequiredLevel && sheet.UnspentSkillPoints > 0;

                var statusTag = unlocked ? "[OK]" : (canUnlock ? "[LIBERAR]" : $"[Lv.{node.RequiredLevel}]");
                var kindTag = node.Skill.Kind == SkillKind.Passive ? "Passiva" : $"MP:{node.Skill.MpCost}";
                var color = idx == _skillCursor ? QudTheme.AccentGold : (unlocked ? QudTheme.AccentEmerald : (canUnlock ? QudTheme.AccentCyan : QudTheme.TextDim));
                var marker = idx == _skillCursor ? ">" : " ";
                var bg = hovered ? QudTheme.HoverBg : (idx == _skillCursor ? QudTheme.SelectedBg : QudTheme.PanelBg);

                this.Print(2, row, AsciiUiHelpers.Truncate($"{marker} T{node.Tier} {statusTag,-9} [{node.ClassId[..3].ToUpperInvariant()}] {node.Skill.Name} ({kindTag})", 62).PadRight(62), color, bg);
                row += 2;
            }

            var sel = nodes[_skillCursor];
            AsciiUiHelpers.DrawDivider(this, 2, 28, 62);
            this.Print(2, 29, AsciiUiHelpers.Truncate($"Tier {sel.Tier} | {sel.Skill.Name} ({sel.Skill.Kind} | Alvo: {sel.Skill.Target})", 62), QudTheme.AccentGold, QudTheme.PanelBg);
            this.Print(2, 30, AsciiUiHelpers.Truncate(sel.Skill.Description, 62), QudTheme.TextPrimary, QudTheme.PanelBg);

            AddButton(2, 33, "[ENTER] Desbloquear (1 Pt)", QudTheme.AccentEmerald, () =>
                _network.EnqueueSend(new UnlockSkillNodeIntent(sel.NodeId)));
        }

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
            PvpMode.OpenWorldPvp => $"PVP ABERTO TIBIA (DROP PARCIAL!) - {battle.BattleId}",
            _ => $"COMBATE BTA - PALCO LOOP HERO ({battle.BattleId})"
        };
        var borderCol = battle.PvpMode == PvpMode.OpenWorldPvp ? QudTheme.BorderCrimson : (battle.IsPvp ? QudTheme.BorderViolet : QudTheme.AccentAmber);
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, battleTitle, borderCol);

        // Linha 1: Cabeçalho de Boss/Fase ou dica do Palco Loop Hero
        if (battle.BossState is not null)
        {
            var bs = battle.BossState;
            var aggro = string.IsNullOrWhiteSpace(bs.TopThreatTargetName) ? "-" : bs.TopThreatTargetName;
            this.Print(2, 1, AsciiUiHelpers.Truncate($"FASE {bs.CurrentPhase}/{bs.TotalPhases}: {bs.PhaseName}  |  AGGRO: {aggro}", 62).PadRight(62), QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else
        {
            this.Print(2, 1, "ALIADOS (ESQ) vs INIMIGOS (DIR) - Clique no inimigo para mirar!", QudTheme.TextMuted, QudTheme.PanelBg);
        }

        var enemies = battle.Combatants.Where(c => c.Side == enemySide).ToList();
        var livingEnemies = enemies.Where(c => c.IsAlive).ToList();
        var selectedId = livingEnemies.Count > 0 ? livingEnemies[_selectedEnemyIndex % livingEnemies.Count].Id : null;

        // ===== PALCO ANIMADO ESTILO LOOP HERO (Rows 2..12) =====
        Point? hoveredStageCell = null;
        if (_mouseOnScreen && _mouseCell.X >= 1 && _mouseCell.X <= ViewportWidth && _mouseCell.Y >= 2 && _mouseCell.Y < 2 + LoopHeroCombatAnimator.StageRows)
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
            var statusTag = a.IsDefending ? " [D]" : (a.ShieldHp > 0 ? $" [S{a.ShieldHp}]" : "");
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
            var line = $"{(isSel ? ">" : " ")}{AsciiUiHelpers.Truncate(e.Name, 11)} {e.Hp}/{e.MaxHp} {atbPct,3}%";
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

        // ===== BARRA DE COMANDOS CLICÁVEIS + AUTO-BATTLE + SKILLS DSL (Rows 21..29) =====
        AsciiUiHelpers.DrawBox(this, 2, 21, 62, 9, "COMANDOS BTA & SKILLS DSL (CLIQUE OU TECLADO | FILA 3 ACOES)", QudTheme.BorderGold);

        AddButton(4, 22, "[1]Atacar", QudTheme.TextPrimary, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.Attack, selectedId, displayLabel: "Atacar"));
        AddButton(15, 22, "[2]Def", QudTheme.AccentEmerald, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.Defend, null, displayLabel: "Defender"));
        AddButton(23, 22, "[3]Fugir", QudTheme.AccentAmber, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.Flee, null, displayLabel: "Fugir"));
        AddButton(33, 22, "[0]Interr", battle.ActiveTelegraph is not null ? QudTheme.AccentGold : QudTheme.AccentCrimson, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.Interrupt, battle.ActiveTelegraph?.CasterId ?? selectedId, displayLabel: "Interromp"));

        // Botão Auto-Battle (DESLIGADO por padrão!)
        AddButton(45, 22, _autoBattleEnabled ? "[A]Auto:ON " : "[A]Auto:OFF",
            _autoBattleEnabled ? QudTheme.AccentEmerald : QudTheme.TextMuted,
            () => _autoBattleEnabled = !_autoBattleEnabled,
            isActive: _autoBattleEnabled,
            tooltip: "Ligar/Desligar Auto-Battle (desligado por padrao)");

        if (selfCombatant is not null && selfCombatant.ActiveSkills.Count > 0)
        {
            for (var i = 0; i < Math.Min(5, selfCombatant.ActiveSkills.Count); i++)
            {
                var sk = selfCombatant.ActiveSkills[i];
                var canCast = selfCombatant.Mp >= sk.MpCost;
                var line = $"[{4 + i}] {sk.Name} ({sk.MpCost} MP) - {sk.Target}";
                var hovered = AddRowHotspot(4, 24 + i, 58, () =>
                    EnqueueBattleAction(battle.BattleId, BattleActionType.UseSkill, selectedId, sk.Id, sk.Name),
                    sk.Description);
                var bg = hovered ? QudTheme.HoverBg : QudTheme.PanelBg;
                this.Print(4, 24 + i, AsciiUiHelpers.Truncate(line, 58).PadRight(58), canCast ? QudTheme.AccentCyan : QudTheme.TextDim, bg);
            }
        }
        else
        {
            this.Print(4, 25, "(Desbloqueie skills na arvore [K] ou equipe itens Raros+)", QudTheme.TextDim, QudTheme.PanelBg);
        }

        this.Print(2, 30, "LOG DE COMBATE:", QudTheme.TextMuted, QudTheme.PanelBg);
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
        this.Print(68, 2, $"{AsciiUiHelpers.Truncate(self.Name, 17)} Lv.{self.Level} {world.Gold}g", QudTheme.AccentGold, QudTheme.PanelBg);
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
            this.Print(68, 5, $"[COMBAT LOCK PVP: {world.CombatLockSeconds}s!]", QudTheme.AccentCrimson, QudTheme.DangerBg);
        else if (state.PendingPartyInvite is not null || state.PendingDuelInvite is not null || state.PendingTradeFromName is not null)
            this.Print(68, 5, "[!] CONVITE PENDENTE -> [P]/[T]", QudTheme.AccentGold, QudTheme.HeaderBg);

        this.Print(68, 6, $"HP {self.Hp}/{self.MaxHp}", QudTheme.AccentEmerald, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, 68, 7, 26, self.Hp, self.MaxHp, QudTheme.AccentEmerald, QudTheme.VoidBg);

        this.Print(68, 9, $"MP {self.Mp}/{self.MaxMp}", QudTheme.AccentCobalt, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, 68, 10, 26, self.Mp, self.MaxMp, QudTheme.AccentCobalt, QudTheme.VoidBg);

        this.Print(68, 12, $"XP {world.Xp}/{world.XpToNextLevel}", QudTheme.AccentGold, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, 68, 13, 26, world.Xp, world.XpToNextLevel, QudTheme.AccentGold, QudTheme.VoidBg);

        if (world.UnspentStatPoints > 0 || world.UnspentSkillPoints > 0)
            this.Print(68, 15, $"PONTOS! Stat:{world.UnspentStatPoints}[C] Skill:{world.UnspentSkillPoints}[K]", QudTheme.AccentGold, QudTheme.PanelBg);
        else
            this.Print(68, 15, "ATRIBUTOS TOTAIS (FF7):", QudTheme.AccentCyan, QudTheme.PanelBg);

        var s = world.SelfStats;
        this.Print(68, 16, $"STR:{s.Str,3}  VIT:{s.Vit,3}  MAG:{s.Mag,3}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(68, 17, $"SPR:{s.Spr,3}  DEX:{s.Dex,3}  LCK:{s.Lck,3}", QudTheme.TextPrimary, QudTheme.PanelBg);

        var bagCount = sheet?.Inventory.Count ?? 0;
        var eqCount = sheet?.Equipped.Count ?? 0;
        this.Print(68, 19, $"Equip:{eqCount}/9 Bag:{bagCount} Ouro:{world.Gold}g", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(68, 20, $"On:{world.Players.Count} Mon:{world.Monsters.Count} NPC:{world.Npcs?.Count ?? 0}", QudTheme.TextMuted, QudTheme.PanelBg);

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
        AddButton(84, 27, "[K] Skills", QudTheme.AccentMagenta, () => _overlay = _overlay == ActiveOverlay.SkillTree ? ActiveOverlay.None : ActiveOverlay.SkillTree, isActive: _overlay == ActiveOverlay.SkillTree, fixedWidth: 14);

        AddButton(68, 29, "[P] Social/PvP", QudTheme.AccentCyan, () => _overlay = _overlay == ActiveOverlay.SocialParty ? ActiveOverlay.None : ActiveOverlay.SocialParty, isActive: _overlay == ActiveOverlay.SocialParty, fixedWidth: 15);
        AddButton(84, 29, "[T] Troca", QudTheme.AccentGold, () =>
        {
            if (state.ActiveTrade is not null) _overlay = ActiveOverlay.Trade;
            else if (!string.IsNullOrWhiteSpace(state.PendingTradeFromId)) { _network.EnqueueSend(new TradeIntent("accept")); _overlay = ActiveOverlay.Trade; }
            else _overlay = ActiveOverlay.SocialParty;
        }, isActive: _overlay == ActiveOverlay.Trade, fixedWidth: 14);

        AddButton(68, 31, "[M] Masmorras & Raids", QudTheme.AccentMagenta, () => _overlay = _overlay == ActiveOverlay.DungeonsAndRaids ? ActiveOverlay.None : ActiveOverlay.DungeonsAndRaids, isActive: _overlay == ActiveOverlay.DungeonsAndRaids, fixedWidth: 30);

        AddButton(68, 33, _useQudTiles ? "[V] Qud 16px" : "[V] ASCII", QudTheme.BorderBright, () => _useQudTiles = !_useQudTiles, fixedWidth: 14, tooltip: "Alternar Qud 16px / ASCII");
        AddButton(83, 33, "[F11] Tela", QudTheme.AccentGold, () => Game.Instance.ToggleFullScreen(), fixedWidth: 15, tooltip: "Alternar Tela Cheia (ideal para 4K!)");
        this.Print(68, 34, $"AutoBTA:{(_autoBattleEnabled ? "ON " : "OFF")}  Pos:({self.X},{self.Y})", _autoBattleEnabled ? QudTheme.AccentEmerald : QudTheme.TextDim, QudTheme.PanelBg);
    }

    private void RenderLogPanel()
    {
        var title = _npcTalkInputActive
            ? "FALAR COM NPC (ENTER envia p/ IA local / ESC cancela)"
            : (_chatInputActive
                ? $"CHAT [{_chatChannel.ToString().ToUpperInvariant()}] ([TAB] canal | /w Nome msg | ENTER envia)"
                : "REGISTRO DO MUNDO & CHAT");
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
            var prefix = _npcTalkInputActive ? "[NPC] > " : $"[{_chatChannel}] > ";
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
        BiomeType.Town => "Vila Segura",
        BiomeType.Plains => "Planicies",
        BiomeType.Forest => "Floresta",
        BiomeType.Swamp => "Pantano",
        BiomeType.Desert => "Deserto",
        BiomeType.PvpFrontier => "Fronteira PvP",
        _ => "Slopia"
    };

    private static string FormatStatusShort(StatusEffectKind status) => status switch
    {
        StatusEffectKind.Haste => "HASTE",
        StatusEffectKind.Slow => "SLOW",
        StatusEffectKind.Stop => "STOP",
        StatusEffectKind.Poison => "VEN",
        StatusEffectKind.Burn => "QUEIM",
        StatusEffectKind.Regen => "REGEN",
        StatusEffectKind.Barrier => "BARR",
        StatusEffectKind.MBarrier => "MBARR",
        StatusEffectKind.Silence => "SIL",
        StatusEffectKind.Blind => "CEG",
        StatusEffectKind.Stun => "STUN",
        _ => status.ToString().ToUpperInvariant()
    };

    private static string FormatActionPtBr(BattleActionType action) => action switch
    {
        BattleActionType.Attack => "Atacar",
        BattleActionType.Defend => "Defender",
        BattleActionType.Flee => "Fugir",
        BattleActionType.UseSkill => "Skill",
        BattleActionType.Interrupt => "Interromp",
        _ => "-"
    };
}
