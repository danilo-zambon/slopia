using System.Text;
using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Networking;
using Slopia.Core.Classes;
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
/// Tela principal ASCII (100x44) do cliente Slopia em SadConsole — Fases 1–4:
/// - Login + Escolha de Classe Especializada
/// - Mapa 96x54 com NPCs, Corpses PvP (%), Eventos Mundiais e câmera centrada
/// - Painéis interativos: [I] 9 Slots/Inventário, [C] Ficha/Stats FF7, [K] Árvores Duplas,
///   [E] Diálogo/Loja NPC (IA assíncrona), [P] Social/Party/PvP, [T] Troca Segura 2 Etapas
/// - Combate BTA (PvE, Co-op, Duelos Consensuais e PvP Aberto estilo Tibia)
/// - Chat segmentado (Global, Local, Grupo, Sussurro)
/// </summary>
public sealed partial class SlopiaRootScreen : SadConsoleCanvas
{
    public const int ScreenWidth = 100;
    public const int ScreenHeight = 44;
    private const int ViewportWidth = 64;
    private const int ViewportHeight = 34;

    private readonly GameNetworkClient _network;
    private readonly List<ClassSummaryDto> _classes;
    private readonly List<UiLogEntry> _logHistory = [];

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

        IsFocused = true;
        UseKeyboard = true;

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

        RenderFrame();
    }

    public override bool ProcessKeyboard(Keyboard keyboard)
    {
        var state = _network.GetFullStateSnapshot();

        if (!_network.IsConnected || state.Welcome is null)
        {
            return HandleLoginKeyboard(keyboard);
        }

        if (_chatInputActive || _npcTalkInputActive)
        {
            return HandleChatKeyboard(keyboard, state);
        }

        if (state.Battle is not null && state.Battle.Battle.Outcome == BattleOutcome.Ongoing)
        {
            _overlay = ActiveOverlay.None;
            return HandleBattleKeyboard(keyboard, state.Welcome.PlayerId, state.Battle.Battle);
        }

        if (_overlay != ActiveOverlay.None)
        {
            return HandleOverlayKeyboard(keyboard, state);
        }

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
            if (!_network.IsConnecting && !_network.IsConnected)
            {
                var name = string.IsNullOrWhiteSpace(_playerName) ? "Heroi" : _playerName.Trim();
                var url = string.IsNullOrWhiteSpace(_serverUrl) ? "ws://127.0.0.1:5050/ws" : _serverUrl.Trim();
                _network.Connect(url, name, _classes[_selectedClassIndex].Id);
            }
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
                {
                    _network.EnqueueSend(new NpcChatIntent(state.ActiveNpcDialog.NpcId, text));
                }
                else
                {
                    _network.EnqueueSend(new ChatSendIntent(text, _chatChannel));
                }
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

        if (keyboard.IsKeyPressed(Keys.I))
        {
            _overlay = ActiveOverlay.Inventory;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.C))
        {
            _overlay = ActiveOverlay.Character;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.K))
        {
            _overlay = ActiveOverlay.SkillTree;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.P))
        {
            _overlay = ActiveOverlay.SocialParty;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.M))
        {
            _overlay = ActiveOverlay.DungeonsAndRaids;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.T))
        {
            if (state.ActiveTrade is not null)
            {
                _overlay = ActiveOverlay.Trade;
            }
            else if (!string.IsNullOrWhiteSpace(state.PendingTradeFromId))
            {
                _network.EnqueueSend(new TradeIntent("accept"));
                _overlay = ActiveOverlay.Trade;
            }
            else
            {
                _overlay = ActiveOverlay.SocialParty;
            }
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.W) || keyboard.IsKeyPressed(Keys.Up))
        {
            _network.EnqueueSend(new MoveIntent(0, -1));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.S) || keyboard.IsKeyPressed(Keys.Down))
        {
            _network.EnqueueSend(new MoveIntent(0, 1));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.A) || keyboard.IsKeyPressed(Keys.Left))
        {
            _network.EnqueueSend(new MoveIntent(-1, 0));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.D) || keyboard.IsKeyPressed(Keys.Right))
        {
            _network.EnqueueSend(new MoveIntent(1, 0));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.E) || keyboard.IsKeyPressed(Keys.Space))
        {
            _network.EnqueueSend(new InteractIntent());
            return true;
        }

        return false;
    }

    private bool HandleOverlayKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            if (_overlay == ActiveOverlay.Trade && state.ActiveTrade is not null)
            {
                _network.EnqueueSend(new TradeIntent("cancel"));
            }
            if (_overlay == ActiveOverlay.NpcDialog)
            {
                _network.ClearNpcDialog();
            }
            _overlay = ActiveOverlay.None;
            return true;
        }

        if (_overlay == ActiveOverlay.NpcDialog)
            return HandleNpcDialogKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.SocialParty)
            return HandleSocialOverlayKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.Trade)
            return HandleTradeOverlayKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.DungeonsAndRaids)
            return HandleDungeonsAndRaidsKeyboard(keyboard, state);

        if (keyboard.IsKeyPressed(Keys.I))
        {
            _overlay = _overlay == ActiveOverlay.Inventory ? ActiveOverlay.None : ActiveOverlay.Inventory;
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.C))
        {
            _overlay = _overlay == ActiveOverlay.Character ? ActiveOverlay.None : ActiveOverlay.Character;
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.K))
        {
            _overlay = _overlay == ActiveOverlay.SkillTree ? ActiveOverlay.None : ActiveOverlay.SkillTree;
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.P))
        {
            _overlay = ActiveOverlay.SocialParty;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.M))
        {
            _overlay = ActiveOverlay.DungeonsAndRaids;
            return true;
        }

        var sheet = state.Sheet;
        if (sheet is null)
            return true;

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
                    {
                        _network.EnqueueSend(new IdentifyItemIntent(selectedItem.Id));
                    }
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

    private bool HandleBattleKeyboard(Keyboard keyboard, string selfId, BattleSnapshotDto battle)
    {
        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            _chatInputActive = true;
            _chatBuffer.Clear();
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
            _network.EnqueueSend(new BattleActionIntent(battle.BattleId, BattleActionType.Attack, targetId));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.D2) || keyboard.IsKeyPressed(Keys.NumPad2))
        {
            _network.EnqueueSend(new BattleActionIntent(battle.BattleId, BattleActionType.Defend, null));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.D3) || keyboard.IsKeyPressed(Keys.NumPad3))
        {
            _network.EnqueueSend(new BattleActionIntent(battle.BattleId, BattleActionType.Flee, null));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.D0) || keyboard.IsKeyPressed(Keys.NumPad0))
        {
            var intTargetId = battle.ActiveTelegraph?.CasterId ?? targetId;
            _network.EnqueueSend(new BattleActionIntent(battle.BattleId, BattleActionType.Interrupt, intTargetId));
            return true;
        }

        // Atalhos rápidos [4]..[9] para skills ativas da Effect DSL!
        if (self is not null && self.ActiveSkills.Count > 0)
        {
            Keys[] skillKeys = [Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9];
            for (var i = 0; i < Math.Min(skillKeys.Length, self.ActiveSkills.Count); i++)
            {
                if (keyboard.IsKeyPressed(skillKeys[i]))
                {
                    var skill = self.ActiveSkills[i];
                    _network.EnqueueSend(new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, targetId, skill.Id));
                    return true;
                }
            }
        }

        return false;
    }

    private void RenderFrame()
    {
        this.Clear();

        var state = _network.GetFullStateSnapshot();
        if (!_network.IsConnected || state.Welcome is null || state.World is null)
        {
            RenderLoginScreen();
            return;
        }

        // Auto-abre overlay quando servidor envia novo diálogo NPC ou sessão de troca ativa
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

        if (state.Battle is not null && state.Battle.Battle.Outcome == BattleOutcome.Ongoing)
        {
            RenderBattleArena(state.Welcome.PlayerId, state.Battle.Battle);
        }
        else if (_overlay == ActiveOverlay.Inventory && state.Sheet is not null)
        {
            RenderInventoryOverlay(state.Sheet);
        }
        else if (_overlay == ActiveOverlay.Character && state.Sheet is not null)
        {
            RenderCharacterOverlay(state.Sheet);
        }
        else if (_overlay == ActiveOverlay.SkillTree && state.Sheet is not null)
        {
            RenderSkillTreeOverlay(state.Sheet);
        }
        else if (_overlay == ActiveOverlay.NpcDialog && state.ActiveNpcDialog is not null)
        {
            RenderNpcDialogOverlay(state.ActiveNpcDialog, state.Sheet);
        }
        else if (_overlay == ActiveOverlay.SocialParty)
        {
            RenderSocialOverlay(state);
        }
        else if (_overlay == ActiveOverlay.Trade && state.ActiveTrade is not null)
        {
            RenderTradeOverlay(state.ActiveTrade, state.Sheet);
        }
        else if (_overlay == ActiveOverlay.DungeonsAndRaids)
        {
            RenderDungeonsAndRaidsOverlay(state);
        }
        else
        {
            RenderWorldMap(state.Welcome, state.World, state.InstanceState);
        }

        RenderHudPanel(state);
        RenderLogPanel();
    }

    private void RenderLoginScreen()
    {
        AsciiUiHelpers.DrawBox(this, 10, 4, 80, 34, "SLOPIA - RPG ASCII MULTIPLAYER (FASE 5 - ENDGAME & RAIDS)", Color.Gold);

        this.Print(14, 7, "  ____  _     ___  ____ ___    _   ", Color.Cyan);
        this.Print(14, 8, " / ___|| |   / _ \\|  _ \\_ _|  / \\  ", Color.Cyan);
        this.Print(14, 9, " \\___ \\| |  | | | | |_) | |  / _ \\ ", Color.LightCyan);
        this.Print(14, 10, "  ___) | |__| |_| |  __/| | / ___ \\", Color.LightCyan);
        this.Print(14, 11, " |____/|_____\\___/|_|  |___/_/   \\_\\", Color.White);

        var cls = _classes[_selectedClassIndex];

        this.Print(14, 15, $"{(_loginFieldIndex == 0 ? ">" : " ")} Nome do Jogador:", _loginFieldIndex == 0 ? Color.Yellow : Color.Gray);
        this.Print(35, 15, AsciiUiHelpers.ToSafeAscii(_playerName) + (_loginFieldIndex == 0 ? "_" : ""), Color.White);

        this.Print(14, 18, $"{(_loginFieldIndex == 1 ? ">" : " ")} Classe Especializada:", _loginFieldIndex == 1 ? Color.Yellow : Color.Gray);
        this.Print(38, 18, $"< {AsciiUiHelpers.ToSafeAscii(cls.Name)} ({AsciiUiHelpers.ToSafeAscii(cls.PrimaryStatsLabel)}) >", Color.LimeGreen);
        this.Print(16, 19, $"Arquetipo: {AsciiUiHelpers.Truncate(cls.Archetype, 66)}", Color.LightSkyBlue);
        this.Print(16, 20, AsciiUiHelpers.Truncate(cls.Lore, 70), Color.LightGray);
        this.Print(16, 21, "(Classe de Nascenca e 15 pontos de stat serao sorteados ao criar!)", Color.DarkGray);

        this.Print(14, 24, $"{(_loginFieldIndex == 2 ? ">" : " ")} Servidor (WS):", _loginFieldIndex == 2 ? Color.Yellow : Color.Gray);
        this.Print(35, 24, AsciiUiHelpers.ToSafeAscii(_serverUrl) + (_loginFieldIndex == 2 ? "_" : ""), Color.White);

        this.Print(14, 28, "[TAB/Setas] Navegar   [ESQ/DIR] Trocar Classe   [ENTER] Entrar", Color.LimeGreen);
        this.Print(14, 31, $"Status: {AsciiUiHelpers.Truncate(_network.StatusText, 64)}", Color.Orange);
    }

    private void RenderWorldMap(WelcomeMessage welcome, WorldSnapshotMessage world, InstanceStateMessage? instanceState)
    {
        var usingInstance = instanceState?.Instance is not null && instanceState.TileRows is not null;
        var tileRows = usingInstance ? instanceState!.TileRows! : welcome.TileRows;
        var mapW = usingInstance ? instanceState!.MapWidth : welcome.MapWidth;
        var mapH = usingInstance ? instanceState!.MapHeight : welcome.MapHeight;

        var title = usingInstance
            ? $"{world.ZoneName} [INSTANCIA | O=Sair | $=Bau]"
            : $"{world.ZoneName} - {FormatBiomeLabel(world.CurrentBiome)}";
        var borderColor = usingInstance
            ? (instanceState!.Instance!.Kind == InstanceKind.Raid ? Color.Crimson : Color.MediumPurple)
            : Color.DarkCyan;

        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, title, borderColor);

        // Câmera centrada no jogador local (suporta Overworld 96x54 e Instâncias 48x28!)
        var camX = Math.Clamp(world.Self.X - (ViewportWidth / 2), 0, Math.Max(0, mapW - ViewportWidth));
        var camY = Math.Clamp(world.Self.Y - (ViewportHeight / 2), 0, Math.Max(0, mapH - ViewportHeight));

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
                var (fg, bg) = GetTileColors(TileGlyphs.FromChar(ch));
                this.SetGlyph(vx + 1, vy + 1, ch, fg, bg);
            }
        }

        foreach (var monster in world.Monsters)
        {
            if (monster.InBattleId is not null) continue;
            var sx = monster.X - camX;
            var sy = monster.Y - camY;
            if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
            {
                this.SetGlyph(sx + 1, sy + 1, monster.Glyph, Color.OrangeRed, Color.Black);
            }
        }

        var pulseOn = ((int)(_elapsedSeconds * 4)) % 2 == 0;

        // NPCs reativos (M Mercador, F Ferreiro, G Guarda, Q Guia, ! Caravana em Perigo)
        if (world.Npcs is not null)
        {
            foreach (var npc in world.Npcs)
            {
                var sx = npc.X - camX;
                var sy = npc.Y - camY;
                if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
                {
                    var fg = npc.Role switch
                    {
                        NpcRole.Merchant => Color.Gold,
                        NpcRole.Blacksmith => Color.Orange,
                        NpcRole.GuardCaptain => Color.DeepSkyBlue,
                        NpcRole.QuestGuide => Color.MediumOrchid,
                        NpcRole.DistressedTraveler => pulseOn ? Color.Yellow : Color.Red,
                        _ => Color.Cyan
                    };
                    this.SetGlyph(sx + 1, sy + 1, npc.Glyph, fg, Color.Black);
                }
            }
        }

        // Corpse Containers saqueáveis de PvP estilo Tibia (%)
        if (world.Corpses is not null)
        {
            foreach (var corpse in world.Corpses)
            {
                var sx = corpse.X - camX;
                var sy = corpse.Y - camY;
                if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
                {
                    this.SetGlyph(sx + 1, sy + 1, '%', pulseOn ? Color.Magenta : Color.Red, Color.Black);
                }
            }
        }

        foreach (var p in world.Players)
        {
            if (p.Id == world.Self.Id) continue;
            var sx = p.X - camX;
            var sy = p.Y - camY;
            if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
            {
                var fg = p.IsDisconnectedCombatLocked
                    ? Color.DarkRed
                    : (p.InBattleId is not null ? Color.Magenta : (p.PartyId is not null && p.PartyId == world.Self.PartyId ? Color.LimeGreen : Color.Cyan));
                this.SetGlyph(sx + 1, sy + 1, '@', fg, Color.Black);
            }
        }

        var selfSx = world.Self.X - camX;
        var selfSy = world.Self.Y - camY;
        if (selfSx >= 0 && selfSx < ViewportWidth && selfSy >= 0 && selfSy < ViewportHeight)
        {
            this.SetGlyph(selfSx + 1, selfSy + 1, '@', Color.Yellow, Color.Black);
        }

        foreach (var marker in world.Battles)
        {
            var sx = marker.X - camX;
            var sy = marker.Y - camY;
            if (sx >= 0 && sx < ViewportWidth && sy >= 0 && sy < ViewportHeight)
            {
                var fg = marker.IsPvp ? (pulseOn ? Color.Red : Color.Magenta) : (pulseOn ? Color.Yellow : Color.Red);
                var bg = pulseOn ? Color.DarkRed : Color.Black;
                this.SetGlyph(sx + 1, sy + 1, 'X', fg, bg);
            }
        }

        // Banner de Evento Mundial ativo (World Director) no topo da viewport
        if (world.ActiveEvent is not null)
        {
            var ev = world.ActiveEvent;
            var banner = $"! {ev.Title} ({ev.CenterX},{ev.CenterY}) [{ev.Progress}/{ev.Goal}] {ev.RemainingSeconds}s !";
            this.Print(1, 1, AsciiUiHelpers.Truncate(banner.PadRight(ViewportWidth), ViewportWidth), Color.Yellow, Color.DarkRed);
        }
    }

    private void RenderInventoryOverlay(CharacterSheetMessage sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "EQUIPAMENTOS (9 SLOTS) & INVENTARIO [TAB troca | ESC fecha]", Color.Gold);

        this.Print(2, 2, _inventoryFocusSlots ? "> SLOTS EQUIPADOS ([ENTER/U] desequipar):" : "  SLOTS EQUIPADOS:", _inventoryFocusSlots ? Color.Yellow : Color.LightSteelBlue);
        for (var i = 0; i < 9; i++)
        {
            var slot = (EquipmentSlot)i;
            var label = EquipmentLoadout.GetSlotLabelPtBr(slot);
            var marker = (_inventoryFocusSlots && _slotCursor == i) ? ">" : " ";
            if (sheet.Equipped.TryGetValue(slot, out var item))
            {
                var handTag = item.HandRule == HandRule.TwoHanded ? " [2H]" : "";
                this.Print(2, 3 + i, $"{marker} {label,-15}: {AsciiUiHelpers.Truncate(item.Name + handTag, 40)}", GetRarityColor(item.Rarity));
            }
            else
            {
                this.Print(2, 3 + i, $"{marker} {label,-15}: (vazio)", _inventoryFocusSlots && _slotCursor == i ? Color.Yellow : Color.DarkGray);
            }
        }

        this.Print(2, 13, new string('-', 62), Color.DarkGray);
        this.Print(2, 14, !_inventoryFocusSlots ? $"> MOCHILA ({sheet.Inventory.Count} itens | [ENTER] equipar):" : $"  MOCHILA ({sheet.Inventory.Count} itens):", !_inventoryFocusSlots ? Color.Yellow : Color.LightSteelBlue);

        if (sheet.Inventory.Count == 0)
        {
            this.Print(4, 16, "Mochila vazia. Derrote monstros para conseguir drops!", Color.DarkGray);
        }
        else
        {
            _inventoryCursor = Math.Clamp(_inventoryCursor, 0, sheet.Inventory.Count - 1);
            var start = Math.Max(0, _inventoryCursor - 6);
            var visible = Math.Min(12, sheet.Inventory.Count - start);
            for (var i = 0; i < visible; i++)
            {
                var idx = start + i;
                var item = sheet.Inventory[idx];
                var selected = !_inventoryFocusSlots && idx == _inventoryCursor;
                var marker = selected ? ">" : " ";
                var slotShort = EquipmentLoadout.GetSlotLabelPtBr(item.Slot);
                var identTag = item.IsIdentified ? "" : " [? IDENTIFICAR]";
                var line = $"{marker} [{item.Rarity}] {item.Name} ({slotShort}){identTag}";
                var itemColor = selected
                    ? Color.Yellow
                    : (!item.IsIdentified ? Color.Magenta : GetRarityColor(item.Rarity));
                this.Print(2, 16 + i, AsciiUiHelpers.Truncate(line, 62), itemColor);
            }

            // Detalhes do item selecionado
            var sel = sheet.Inventory[_inventoryCursor];
            this.Print(2, 29, new string('-', 62), Color.DarkGray);
            this.Print(2, 30, AsciiUiHelpers.Truncate($"Detalhes: {sel.Name} (Lv.{sel.RequiredLevel}) | ATK+{sel.BonusAtk} DEF+{sel.BonusDef} MATK+{sel.BonusMatk} MDEF+{sel.BonusMdef}", 62), GetRarityColor(sel.Rarity));
            var st = sel.BonusStats;
            this.Print(2, 31, $"Stats: STR+{st.Str} VIT+{st.Vit} MAG+{st.Mag} SPR+{st.Spr} DEX+{st.Dex} LCK+{st.Lck}", Color.White);
            if (!sel.IsIdentified)
            {
                this.Print(2, 32, "Item selado! Pressione [R] para revelar nome, lore e efeito com IA!", Color.Magenta);
            }
            else if (sel.ProtectsEquipmentOnPvpDeath)
            {
                this.Print(2, 32, "[AMULETO DE PROTECAO] Salva TODOS equipamentos ao morrer em PvP!", Color.Gold);
            }
            else if (sel.IsConsumable)
            {
                this.Print(2, 32, $"[CONSUMIVEL] Pressione [ENTER] para usar (+{sel.RestoreHp} HP / +{sel.RestoreMp} MP).", Color.LimeGreen);
            }
            else if (sel.GrantedSkill is not null)
            {
                this.Print(2, 32, AsciiUiHelpers.Truncate($"Efeito DSL: [{sel.GrantedSkill.Name}] {sel.GrantedSkill.Description}", 62), Color.Cyan);
            }
        }

        this.Print(2, 34, "[TAB] Slots/Mochila [ENTER] Equipar/Usar [R] Identificar [ESC] Sair", Color.Gray);
    }

    private void RenderCharacterOverlay(CharacterSheetMessage sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "FICHA DE PERSONAGEM & ATRIBUTOS FF7 [ESC fecha]", Color.Cyan);

        this.Print(2, 2, $"{AsciiUiHelpers.ToSafeAscii(sheet.Name)}  |  Nivel {sheet.Level}  |  XP: {sheet.Xp}/{sheet.XpToNextLevel}", Color.Yellow);
        this.Print(2, 4, $"Classe de Nascenca (Aleatoria):  {AsciiUiHelpers.ToSafeAscii(sheet.BirthClassName)}", Color.LightSkyBlue);
        this.Print(2, 5, $"Classe Especializada (Escolha):  {AsciiUiHelpers.ToSafeAscii(sheet.SpecializedClassName)}", Color.LimeGreen);
        if (sheet.IsPureblood)
        {
            this.Print(2, 6, "Sinergia: SANGUE PURO (Maestria de Classe Duplicada)", Color.Gold);
        }
        else
        {
            this.Print(2, 6, "Sinergia: CLASSE HIBRIDA (Duas Arvores Complementares)", Color.MediumOrchid);
        }

        this.Print(2, 8, new string('-', 62), Color.DarkGray);
        this.Print(2, 9, $"PONTOS DE ATRIBUTO DISPONIVEIS: {sheet.UnspentStatPoints}", sheet.UnspentStatPoints > 0 ? Color.Yellow : Color.Gray);
        this.Print(2, 10, "(Pressione [1]..[6] para gastar +1 ponto no atributo desejado)", Color.DarkGray);

        var b = sheet.BaseStats;
        var t = sheet.TotalStats;
        this.Print(2, 12, $"[1] STR (Forca)     : Base {b.Str,3} | Total {t.Str,3}", Color.White);
        this.Print(2, 13, $"[2] VIT (Vitalidade): Base {b.Vit,3} | Total {t.Vit,3}", Color.White);
        this.Print(2, 14, $"[3] MAG (Magia)     : Base {b.Mag,3} | Total {t.Mag,3}", Color.White);
        this.Print(2, 15, $"[4] SPR (Espirito)  : Base {b.Spr,3} | Total {t.Spr,3}", Color.White);
        this.Print(2, 16, $"[5] DEX (Destreza)  : Base {b.Dex,3} | Total {t.Dex,3}", Color.White);
        this.Print(2, 17, $"[6] LCK (Sorte)     : Base {b.Lck,3} | Total {t.Lck,3}", Color.White);

        var d = sheet.Derived;
        this.Print(2, 19, new string('-', 62), Color.DarkGray);
        this.Print(2, 20, "ATRIBUTOS DERIVADOS (COM EQUIPAMENTOS):", Color.LightSteelBlue);
        this.Print(2, 22, $"HP Max : {d.MaxHp,5}      MP Max : {d.MaxMp,5}", Color.LimeGreen);
        this.Print(2, 23, $"ATK    : {d.Atk,5}      DEF    : {d.Def,5}", Color.White);
        this.Print(2, 24, $"MATK   : {d.Matk,5}      MDEF   : {d.Mdef,5}", Color.White);
        this.Print(2, 25, $"CRIT%  : {d.CritChance * 100,4:F1}%     EVA%   : {d.EvadeChance * 100,4:F1}%", Color.Gold);
        this.Print(2, 26, $"BTA/t  : {d.AtbRatePerTick,5:F1} (a 20 Hz)", Color.DeepSkyBlue);

        this.Print(2, 34, "[1..6] Alocar Stat  [I] Inventario  [K] Arvores de Skills  [ESC] Voltar", Color.Gray);
    }

    private void RenderSkillTreeOverlay(CharacterSheetMessage sheet)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "ARVORES DE HABILIDADES (2 CLASSES) [ESC fecha]", Color.MediumOrchid);

        this.Print(2, 2, $"Pontos de Skill Disponiveis: {sheet.UnspentSkillPoints}   |   Nivel Atual: {sheet.Level}", sheet.UnspentSkillPoints > 0 ? Color.Yellow : Color.Gray);
        this.Print(2, 3, $"Classes: {AsciiUiHelpers.ToSafeAscii(sheet.BirthClassName)} + {AsciiUiHelpers.ToSafeAscii(sheet.SpecializedClassName)}", Color.Cyan);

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
                var unlocked = sheet.UnlockedNodeIds.Contains(node.NodeId, StringComparer.OrdinalIgnoreCase);
                var parentOk = string.IsNullOrWhiteSpace(node.ParentNodeId) || sheet.UnlockedNodeIds.Contains(node.ParentNodeId, StringComparer.OrdinalIgnoreCase);
                var canUnlock = !unlocked && parentOk && sheet.Level >= node.RequiredLevel && sheet.UnspentSkillPoints > 0;

                var statusTag = unlocked ? "[OK]" : (canUnlock ? "[LIBERAR]" : $"[Lv.{node.RequiredLevel}]");
                var kindTag = node.Skill.Kind == SkillKind.Passive ? "Passiva" : $"MP:{node.Skill.MpCost}";
                var color = idx == _skillCursor ? Color.Yellow : (unlocked ? Color.LimeGreen : (canUnlock ? Color.Cyan : Color.DarkGray));
                var marker = idx == _skillCursor ? ">" : " ";

                this.Print(2, row, AsciiUiHelpers.Truncate($"{marker} T{node.Tier} {statusTag,-9} [{node.ClassId[..3].ToUpperInvariant()}] {node.Skill.Name} ({kindTag})", 62), color);
                row += 2;
            }

            var sel = nodes[_skillCursor];
            this.Print(2, 28, new string('-', 62), Color.DarkGray);
            this.Print(2, 29, AsciiUiHelpers.Truncate($"Tier {sel.Tier} | {sel.Skill.Name} ({sel.Skill.Kind} | Alvo: {sel.Skill.Target})", 62), Color.Yellow);
            this.Print(2, 30, AsciiUiHelpers.Truncate(sel.Skill.Description, 62), Color.White);
            this.Print(2, 31, $"Nivel minimo: {sel.RequiredLevel} | Custo MP: {sel.Skill.MpCost} | Efeitos DSL: {sel.Skill.Effects.Count}", Color.LightGray);
        }

        this.Print(2, 34, "[CIMA/BAIXO] Selecionar  [ENTER] Desbloquear (1 Ponto)  [ESC] Voltar", Color.Gray);
    }

    private void RenderBattleArena(string selfId, BattleSnapshotDto battle)
    {
        var selfCombatant = battle.Combatants.FirstOrDefault(c => c.Id == selfId);
        var selfSide = selfCombatant?.Side ?? CombatantSide.Allies;
        var enemySide = selfSide == CombatantSide.Allies ? CombatantSide.Enemies : CombatantSide.Allies;

        var battleTitle = battle.PvpMode switch
        {
            PvpMode.ConsensualDuel => $"DUELO CONSENSUAL BTA (SEM PERDA DE ITENS) - {battle.BattleId}",
            PvpMode.OpenWorldPvp => $"PVP ABERTO ESTILO TIBIA (DROP PARCIAL!) - {battle.BattleId}",
            _ => $"COMBATE BTA ATIVO ({battle.BattleId})"
        };
        var borderCol = battle.PvpMode == PvpMode.OpenWorldPvp ? Color.Red : (battle.IsPvp ? Color.Magenta : Color.OrangeRed);
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, battleTitle, borderCol);

        this.Print(2, 2, battle.IsPvp ? "ADVERSARIOS (PVP):" : "INIMIGOS:", Color.OrangeRed);
        if (battle.BossState is not null)
        {
            var bs = battle.BossState;
            var aggro = string.IsNullOrWhiteSpace(bs.TopThreatTargetName) ? "-" : bs.TopThreatTargetName;
            this.Print(14, 2, AsciiUiHelpers.Truncate($"FASE {bs.CurrentPhase}/{bs.TotalPhases}: {bs.PhaseName} | AGGRO: {aggro}", 50), Color.Gold);
        }

        var enemies = battle.Combatants.Where(c => c.Side == enemySide).ToList();
        var livingEnemies = enemies.Where(c => c.IsAlive).ToList();
        var selectedId = livingEnemies.Count > 0 ? livingEnemies[_selectedEnemyIndex % livingEnemies.Count].Id : null;

        var row = 3;
        foreach (var e in enemies)
        {
            var isSelected = e.Id == selectedId;
            var pointer = isSelected ? ">" : " ";
            var nameColor = !e.IsAlive ? Color.DarkGray : (isSelected ? Color.Yellow : Color.White);
            var shd = e.ShieldHp > 0 ? $" [SHD:{e.ShieldHp}]" : "";
            this.Print(2, row, AsciiUiHelpers.Truncate($"{pointer} [{e.Glyph}] {e.Name} Lv.{e.Level}{shd}", 30), nameColor);

            AsciiUiHelpers.DrawBar(this, 33, row, 12, e.Hp, e.MaxHp, Color.Red, Color.DarkRed);
            this.Print(48, row, $"{e.Hp,3}/{e.MaxHp,-3}", Color.LightCoral);

            var atbPct = (int)Math.Round(100.0 * e.Atb / Math.Max(1, e.AtbMax));
            this.Print(57, row, $"BTA:{atbPct,3}%", Color.Gray);

            if (e.ActiveStatuses.Count > 0)
            {
                var stLine = string.Join(" ", e.ActiveStatuses.Select(s => $"[{FormatStatusShort(s)}]"));
                this.Print(4, row + 1, AsciiUiHelpers.Truncate(stLine, 58), Color.MediumOrchid);
            }
            row += 2;
        }

        if (battle.ActiveTelegraph is not null)
        {
            var tele = battle.ActiveTelegraph;
            var pct = (int)Math.Round(100.0 * tele.ChargeTicks / Math.Max(1, tele.MaxChargeTicks));
            var pulse = ((int)(_elapsedSeconds * 6)) % 2 == 0;
            var intHint = tele.Interruptible ? " -> [0] INTERROMPER!" : " -> DEFENDA!";
            var teleText = $"[CONJURANDO: {tele.SkillName} {pct}%]{intHint}";
            this.Print(2, 9, AsciiUiHelpers.Truncate(teleText.PadRight(62), 62), pulse ? Color.Yellow : Color.White, Color.DarkRed);
        }

        this.Print(2, 10, new string('-', 62), Color.DarkGray);
        this.Print(2, 11, "SEU LADO / ALIADOS (BTA EM TEMPO REAL):", Color.Cyan);

        var allies = battle.Combatants.Where(c => c.Side == selfSide).ToList();
        row = 12;
        foreach (var a in allies)
        {
            var isSelf = a.Id == selfId;
            var tag = isSelf ? "*" : " ";
            var nameColor = !a.IsAlive ? Color.DarkGray : (isSelf ? Color.Yellow : Color.Cyan);
            var defTag = a.IsDefending ? " [DEF]" : string.Empty;
            var shdTag = a.ShieldHp > 0 ? $" [S:{a.ShieldHp}]" : string.Empty;
            this.Print(2, row, AsciiUiHelpers.Truncate($"{tag} {a.Name}{defTag}{shdTag}", 22), nameColor);

            AsciiUiHelpers.DrawBar(this, 24, row, 10, a.Hp, a.MaxHp, Color.LimeGreen, Color.DarkGreen);
            this.Print(37, row, $"{a.Hp,3}/{a.MaxHp,-3}", Color.White);

            var isReady = a.Atb >= a.AtbMax;
            AsciiUiHelpers.DrawBar(this, 46, row, 10, a.Atb, a.AtbMax, isReady ? Color.Yellow : Color.DeepSkyBlue, Color.DarkBlue);
            this.Print(59, row, isReady ? "OK!" : $"MP:{a.Mp,2}", isReady ? Color.Yellow : Color.DeepSkyBlue);

            var secondLineParts = new List<string>();
            if (a.QueuedAction != BattleActionType.None)
                secondLineParts.Add($"Fila: {FormatActionPtBr(a.QueuedAction)}");
            if (a.ActiveStatuses.Count > 0)
                secondLineParts.Add(string.Join(" ", a.ActiveStatuses.Select(s => $"[{FormatStatusShort(s)}]")));

            if (secondLineParts.Count > 0)
                this.Print(4, row + 1, AsciiUiHelpers.Truncate(string.Join(" | ", secondLineParts), 60), Color.Gold);

            row += 2;
        }

        // Barra de Comandos + Skills Ativas DSL ([4]..[9])
        AsciiUiHelpers.DrawBox(this, 2, 21, 62, 7, "COMANDOS BTA & SKILLS DSL (PRE-SELECIONE A QUALQUER HORA)", Color.Gold);
        this.Print(4, 22, "[1]Atacar [2]Def [3]Fugir [0]Interromper [TAB]Alvo", Color.White);

        if (selfCombatant is not null && selfCombatant.ActiveSkills.Count > 0)
        {
            for (var i = 0; i < Math.Min(4, selfCombatant.ActiveSkills.Count); i++)
            {
                var sk = selfCombatant.ActiveSkills[i];
                var canCast = selfCombatant.Mp >= sk.MpCost;
                var line = $"[{4 + i}] {sk.Name} ({sk.MpCost} MP) - {sk.Target}";
                this.Print(4, 23 + i, AsciiUiHelpers.Truncate(line, 58), canCast ? Color.Cyan : Color.DarkGray);
            }
        }
        else
        {
            this.Print(4, 24, "(Desbloqueie skills na arvore [K] ou equipe itens Raros+)", Color.DarkGray);
        }

        this.Print(2, 29, "ACOES RECENTES:", Color.LightGray);
        var recent = battle.RecentLog.TakeLast(5).ToList();
        for (var i = 0; i < recent.Count; i++)
        {
            this.Print(2, 30 + i, AsciiUiHelpers.Truncate(recent[i], 62), Color.LightYellow);
        }
    }

    private void RenderHudPanel(ClientStateSnapshot state)
    {
        var world = state.World!;
        var sheet = state.Sheet;
        AsciiUiHelpers.DrawBox(this, 66, 0, 34, 36, "PERSONAGEM & MUNDO", Color.SteelBlue);

        var self = world.Self;
        this.Print(68, 2, $"{AsciiUiHelpers.Truncate(self.Name, 17)} Lv.{self.Level} {world.Gold}g", Color.Yellow);
        if (!string.IsNullOrEmpty(self.BirthClassName))
        {
            this.Print(68, 3, AsciiUiHelpers.Truncate($"{self.BirthClassName} / {self.SpecializedClassName}", 30), Color.LightSkyBlue);
        }

        var (zoneLabel, zoneColor) = world.CurrentZoneType switch
        {
            ZoneType.SafeTown => ("VILA SEGURA", Color.LimeGreen),
            ZoneType.OpenPvp => ("ZONA PVP ABERTA!", Color.Red),
            _ => (FormatBiomeLabel(world.CurrentBiome).ToUpperInvariant(), Color.Cyan)
        };
        this.Print(68, 4, AsciiUiHelpers.Truncate($"Zona: {zoneLabel}", 30), zoneColor);

        if (world.CombatLockSeconds > 0)
        {
            this.Print(68, 5, $"[COMBAT LOCK PVP: {world.CombatLockSeconds}s!]", Color.Red);
        }
        else if (state.PendingPartyInvite is not null || state.PendingDuelInvite is not null || state.PendingTradeFromName is not null)
        {
            this.Print(68, 5, "[!] CONVITE PENDENTE -> [P]/[T]", Color.Yellow);
        }

        this.Print(68, 6, $"HP {self.Hp}/{self.MaxHp}", Color.LimeGreen);
        AsciiUiHelpers.DrawBar(this, 68, 7, 26, self.Hp, self.MaxHp, Color.LimeGreen, Color.DarkGreen);

        this.Print(68, 9, $"MP {self.Mp}/{self.MaxMp}", Color.DeepSkyBlue);
        AsciiUiHelpers.DrawBar(this, 68, 10, 26, self.Mp, self.MaxMp, Color.DeepSkyBlue, Color.DarkBlue);

        this.Print(68, 12, $"XP {world.Xp}/{world.XpToNextLevel}", Color.Gold);
        AsciiUiHelpers.DrawBar(this, 68, 13, 26, world.Xp, world.XpToNextLevel, Color.Gold, Color.DarkGoldenrod);

        if (world.UnspentStatPoints > 0 || world.UnspentSkillPoints > 0)
        {
            this.Print(68, 15, $"PONTOS! Stat:{world.UnspentStatPoints}[C] Skill:{world.UnspentSkillPoints}[K]", Color.Yellow);
        }
        else
        {
            this.Print(68, 15, "ATRIBUTOS TOTAIS (FF7):", Color.LightSteelBlue);
        }

        var s = world.SelfStats;
        this.Print(68, 16, $"STR:{s.Str,3}  VIT:{s.Vit,3}  MAG:{s.Mag,3}", Color.White);
        this.Print(68, 17, $"SPR:{s.Spr,3}  DEX:{s.Dex,3}  LCK:{s.Lck,3}", Color.White);

        var bagCount = sheet?.Inventory.Count ?? 0;
        var eqCount = sheet?.Equipped.Count ?? 0;
        this.Print(68, 19, $"Equip:{eqCount}/9 Mochila:{bagCount} Ouro:{world.Gold}g", Color.Gold);
        this.Print(68, 20, $"Online:{world.Players.Count} Mon:{world.Monsters.Count} NPC:{world.Npcs?.Count ?? 0}", Color.White);

        if (state.Party is not null)
        {
            this.Print(68, 21, $"GRUPO ({state.Party.Members.Count}/5):", Color.LimeGreen);
            var pRow = 22;
            foreach (var m in state.Party.Members.Take(3))
            {
                this.Print(68, pRow++, AsciiUiHelpers.Truncate($" * {m.Name} HP:{m.Hp}/{m.MaxHp}", 30), Color.LightGreen);
            }
        }
        else
        {
            this.Print(68, 21, $"Batalhas(X):{world.Battles.Count} Corpos(%):{world.Corpses?.Count ?? 0}", world.Battles.Count > 0 ? Color.Orange : Color.Gray);
            if (world.ActiveEvent is not null)
            {
                this.Print(68, 22, AsciiUiHelpers.Truncate($"EVT: {world.ActiveEvent.Title}", 30), Color.Magenta);
            }
        }

        this.Print(68, 25, "MENUS & CONTROLES:", Color.LightSteelBlue);
        this.Print(68, 26, "[E] NPC/Bau/Portal/Lutar/Curar", Color.LimeGreen);
        this.Print(68, 27, "[I] Itens  [C] Stats  [K] Skills", Color.Gold);
        this.Print(68, 28, "[P] Party/PvP  [T] Troca", Color.Cyan);
        this.Print(68, 29, "[M] Masmorras & Raids Endgame", Color.MediumOrchid);
        this.Print(68, 30, "[ENTER] Chat ([TAB] canal)", Color.Gray);

        this.Print(68, 32, "M/F/G/Q NPCs | % Corpo | $ Bau", Color.Gold);
        this.Print(68, 33, "@ Jogador | X Batalha | , PvP", Color.MediumPurple);
        this.Print(68, 34, $"Pos: ({self.X},{self.Y})", Color.DarkGray);
    }

    private void RenderLogPanel()
    {
        var title = _npcTalkInputActive
            ? "FALAR COM NPC (ENTER envia p/ IA local / ESC cancela)"
            : (_chatInputActive
                ? $"CHAT [{_chatChannel.ToString().ToUpperInvariant()}] ([TAB] troca canal | /w Nome msg | ENTER envia)"
                : "REGISTRO DO MUNDO & CHAT ([ENTER] falar | /l /p /g /w /evento)");
        AsciiUiHelpers.DrawBox(this, 0, 36, 100, 8, title, (_chatInputActive || _npcTalkInputActive) ? Color.Yellow : Color.DarkGray);

        var maxLines = (_chatInputActive || _npcTalkInputActive) ? 5 : 6;
        var recent = _logHistory.TakeLast(maxLines).ToList();
        for (var i = 0; i < recent.Count; i++)
        {
            var entry = recent[i];
            var fg = entry.Category switch
            {
                "combat" => Color.Orange,
                "global" or "chat" => Color.Cyan,
                "local" => Color.White,
                "party" => Color.LimeGreen,
                "whisper" => Color.Violet,
                "npc" => Color.Gold,
                "trade" => Color.Yellow,
                "event" => Color.Magenta,
                "pvp" => Color.Red,
                "error" => Color.LightCoral,
                _ => Color.LightGray
            };
            this.Print(2, 37 + i, AsciiUiHelpers.Truncate(entry.Text, 96), fg);
        }

        if (_chatInputActive || _npcTalkInputActive)
        {
            var prefix = _npcTalkInputActive ? "[NPC] > " : $"[{_chatChannel}] > ";
            this.Print(2, 42, prefix + AsciiUiHelpers.Truncate(_chatBuffer.ToString(), 84) + "_", Color.Yellow);
        }
    }

    private static (Color Fg, Color Bg) GetTileColors(TileType tile) => tile switch
    {
        TileType.Grass => (Color.DarkGreen, Color.Black),
        TileType.Tree => (Color.ForestGreen, Color.Black),
        TileType.Water => (Color.DeepSkyBlue, Color.DarkBlue),
        TileType.StoneWall => (Color.Gray, Color.DarkSlateGray),
        TileType.Road => (Color.SandyBrown, Color.Black),
        TileType.TownFloor => (Color.SlateGray, Color.Black),
        TileType.PvpGround => (Color.DarkRed, Color.Black),
        TileType.DungeonPortal => (Color.MediumPurple, Color.Black),
        TileType.Swamp => (Color.OliveDrab, Color.Black),
        TileType.Sand => (Color.Khaki, Color.Black),
        TileType.Mountain => (Color.LightGray, Color.DarkSlateGray),
        TileType.DungeonFloor => (Color.DimGray, Color.Black),
        TileType.TreasureChest => (Color.Gold, Color.Black),
        TileType.TrapTile => (Color.OrangeRed, Color.Black),
        _ => (Color.White, Color.Black)
    };

    private static Color GetRarityColor(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Comum => Color.White,
        ItemRarity.Incomum => Color.LimeGreen,
        ItemRarity.Raro => Color.DeepSkyBlue,
        ItemRarity.Epico => Color.MediumOrchid,
        ItemRarity.Lendario => Color.Gold,
        ItemRarity.Mitico => Color.Crimson,
        _ => Color.White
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
        BattleActionType.Attack => "ATACAR",
        BattleActionType.Defend => "DEFENDER",
        BattleActionType.Flee => "FUGIR",
        BattleActionType.UseSkill => "SKILL",
        BattleActionType.Interrupt => "INTERROMPER",
        _ => "-"
    };
}
