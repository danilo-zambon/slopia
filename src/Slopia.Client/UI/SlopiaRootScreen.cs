using System.Text;
using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Networking;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using SadConsoleCanvas = SadConsole.Console;

namespace Slopia.Client.UI;

/// <summary>
/// Tela principal ASCII (100x44) do cliente Slopia em SadConsole:
/// - Modo Login/Conexão
/// - Modo Exploração (Mapa 64x34 + HUD FF7 + Log/Chat)
/// - Modo Combate BTA Multiplayer (Ativo com pré-seleção de ações e entrada cooperativa)
/// </summary>
public sealed class SlopiaRootScreen : SadConsoleCanvas
{
    public const int ScreenWidth = 100;
    public const int ScreenHeight = 44;

    private readonly GameNetworkClient _network;
    private readonly List<UiLogEntry> _logHistory = [];

    private string _playerName;
    private string _serverUrl;
    private int _loginFieldIndex; // 0 = Nome, 1 = Servidor

    private bool _chatInputActive;
    private readonly StringBuilder _chatBuffer = new();

    private int _selectedEnemyIndex;
    private double _elapsedSeconds;

    public SlopiaRootScreen(GameNetworkClient network, string initialName, string initialServerUrl, bool autoConnect)
        : base(ScreenWidth, ScreenHeight)
    {
        _network = network;
        _playerName = initialName;
        _serverUrl = initialServerUrl;
        IsFocused = true;
        UseKeyboard = true;

        if (autoConnect)
        {
            _network.Connect(_serverUrl, _playerName);
        }
    }

    public override void Update(TimeSpan delta)
    {
        base.Update(delta);
        _elapsedSeconds += delta.TotalSeconds;

        foreach (var entry in _network.DrainNewLogs())
        {
            _logHistory.Add(entry);
            if (_logHistory.Count > 50)
                _logHistory.RemoveAt(0);
        }

        RenderFrame();
    }

    public override bool ProcessKeyboard(Keyboard keyboard)
    {
        var (welcome, _, battle) = _network.GetStateSnapshot();

        if (!_network.IsConnected || welcome is null)
        {
            return HandleLoginKeyboard(keyboard);
        }

        if (_chatInputActive)
        {
            return HandleChatKeyboard(keyboard);
        }

        if (battle is not null && battle.Battle.Outcome == BattleOutcome.Ongoing)
        {
            return HandleBattleKeyboard(keyboard, battle.Battle);
        }

        return HandleExploreKeyboard(keyboard);
    }

    private bool HandleLoginKeyboard(Keyboard keyboard)
    {
        if (keyboard.IsKeyPressed(Keys.Tab) || keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.Down))
        {
            _loginFieldIndex = (_loginFieldIndex + 1) % 2;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            if (!_network.IsConnecting && !_network.IsConnected)
            {
                var name = string.IsNullOrWhiteSpace(_playerName) ? "Heroi" : _playerName.Trim();
                var url = string.IsNullOrWhiteSpace(_serverUrl) ? "ws://127.0.0.1:5050/ws" : _serverUrl.Trim();
                _network.Connect(url, name);
            }
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Back))
        {
            if (_loginFieldIndex == 0 && _playerName.Length > 0)
                _playerName = _playerName[..^1];
            else if (_loginFieldIndex == 1 && _serverUrl.Length > 0)
                _serverUrl = _serverUrl[..^1];
            return true;
        }

        foreach (var key in keyboard.KeysPressed)
        {
            if (key.Character >= 32 && key.Character <= 126)
            {
                if (_loginFieldIndex == 0 && _playerName.Length < 18)
                    _playerName += key.Character;
                else if (_loginFieldIndex == 1 && _serverUrl.Length < 48)
                    _serverUrl += key.Character;
            }
        }

        return true;
    }

    private bool HandleChatKeyboard(Keyboard keyboard)
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            _chatInputActive = false;
            _chatBuffer.Clear();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            var text = _chatBuffer.ToString().Trim();
            if (!string.IsNullOrEmpty(text))
            {
                _network.EnqueueSend(new ChatSendIntent(text));
            }
            _chatInputActive = false;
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
            if (key.Character >= 32 && key.Character <= 126 && _chatBuffer.Length < 80)
            {
                _chatBuffer.Append(key.Character);
            }
        }

        return true;
    }

    private bool HandleExploreKeyboard(Keyboard keyboard)
    {
        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            _chatInputActive = true;
            _chatBuffer.Clear();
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

    private bool HandleBattleKeyboard(Keyboard keyboard, BattleSnapshotDto battle)
    {
        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            _chatInputActive = true;
            _chatBuffer.Clear();
            return true;
        }

        var livingEnemies = battle.Combatants.Where(c => c.Side == CombatantSide.Enemies && c.IsAlive).ToList();
        if (livingEnemies.Count > 0)
        {
            _selectedEnemyIndex %= livingEnemies.Count;
        }

        if (keyboard.IsKeyPressed(Keys.Tab) && livingEnemies.Count > 1)
        {
            _selectedEnemyIndex = (_selectedEnemyIndex + 1) % livingEnemies.Count;
            return true;
        }

        var targetId = livingEnemies.Count > 0 ? livingEnemies[_selectedEnemyIndex].Id : null;

        if (keyboard.IsKeyPressed(Keys.D1) || keyboard.IsKeyPressed(Keys.NumPad1) || keyboard.IsKeyPressed(Keys.A))
        {
            _network.EnqueueSend(new BattleActionIntent(battle.BattleId, BattleActionType.Attack, targetId));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.D2) || keyboard.IsKeyPressed(Keys.NumPad2) || keyboard.IsKeyPressed(Keys.D))
        {
            _network.EnqueueSend(new BattleActionIntent(battle.BattleId, BattleActionType.Defend, null));
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.D3) || keyboard.IsKeyPressed(Keys.NumPad3) || keyboard.IsKeyPressed(Keys.F))
        {
            _network.EnqueueSend(new BattleActionIntent(battle.BattleId, BattleActionType.Flee, null));
            return true;
        }

        return false;
    }

    private void RenderFrame()
    {
        this.Clear();

        var (welcome, world, battle) = _network.GetStateSnapshot();
        if (!_network.IsConnected || welcome is null || world is null)
        {
            RenderLoginScreen();
            return;
        }

        // 1. Painel Esquerdo: Mapa ASCII (66x36 com borda) ou Arena BTA
        if (battle is not null && battle.Battle.Outcome == BattleOutcome.Ongoing)
        {
            RenderBattleArena(welcome.PlayerId, battle.Battle);
        }
        else
        {
            RenderWorldMap(welcome, world);
        }

        // 2. Painel Direito: HUD FF7 + Status do Servidor (x: 66..99, y: 0..35)
        RenderHudPanel(world);

        // 3. Painel Inferior: Log de Eventos e Chat (x: 0..99, y: 36..43)
        RenderLogPanel();
    }

    private void RenderLoginScreen()
    {
        AsciiUiHelpers.DrawBox(this, 18, 8, 64, 24, "SLOPIA - RPG ASCII MULTIPLAYER (FASE 1)", Color.Gold);

        this.Print(22, 11, "  ____  _     ___  ____ ___    _   ", Color.Cyan);
        this.Print(22, 12, " / ___|| |   / _ \\|  _ \\_ _|  / \\  ", Color.Cyan);
        this.Print(22, 13, " \\___ \\| |  | | | | |_) | |  / _ \\ ", Color.LightCyan);
        this.Print(22, 14, "  ___) | |__| |_| |  __/| | / ___ \\", Color.LightCyan);
        this.Print(22, 15, " |____/|_____\\___/|_|  |___/_/   \\_\\", Color.White);

        var nameMarker = _loginFieldIndex == 0 ? ">" : " ";
        var urlMarker = _loginFieldIndex == 1 ? ">" : " ";

        this.Print(22, 19, $"{nameMarker} Nome do Jogador:", _loginFieldIndex == 0 ? Color.Yellow : Color.Gray);
        this.Print(41, 19, AsciiUiHelpers.ToSafeAscii(_playerName) + (_loginFieldIndex == 0 ? "_" : ""), Color.White);

        this.Print(22, 21, $"{urlMarker} Servidor (WS):  ", _loginFieldIndex == 1 ? Color.Yellow : Color.Gray);
        this.Print(41, 21, AsciiUiHelpers.ToSafeAscii(_serverUrl) + (_loginFieldIndex == 1 ? "_" : ""), Color.White);

        this.Print(22, 25, "[TAB] Trocar campo   [ENTER] Conectar ao Servidor", Color.LimeGreen);
        this.Print(22, 28, $"Status: {AsciiUiHelpers.Truncate(_network.StatusText, 50)}", Color.Orange);
    }

    private void RenderWorldMap(WelcomeMessage welcome, WorldSnapshotMessage world)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, $"{world.ZoneName} (Tick {world.Tick})", Color.DarkCyan);

        // Desenha terreno
        var maxH = Math.Min(34, welcome.TileRows.Length);
        for (var y = 0; y < maxH; y++)
        {
            var row = welcome.TileRows[y];
            var maxW = Math.Min(64, row.Length);
            for (var x = 0; x < maxW; x++)
            {
                var ch = row[x];
                var (fg, bg) = GetTileColors(TileGlyphs.FromChar(ch));
                this.SetGlyph(x + 1, y + 1, ch, fg, bg);
            }
        }

        // Desenha monstros livres
        foreach (var monster in world.Monsters)
        {
            if (monster.InBattleId is not null)
                continue;
            if (monster.X >= 0 && monster.X < 64 && monster.Y >= 0 && monster.Y < 34)
            {
                this.SetGlyph(monster.X + 1, monster.Y + 1, monster.Glyph, Color.OrangeRed, Color.Black);
            }
        }

        // Desenha outros jogadores
        foreach (var p in world.Players)
        {
            if (p.Id == world.Self.Id)
                continue;
            if (p.X >= 0 && p.X < 64 && p.Y >= 0 && p.Y < 34)
            {
                var fg = p.InBattleId is not null ? Color.Magenta : Color.Cyan;
                this.SetGlyph(p.X + 1, p.Y + 1, '@', fg, Color.Black);
            }
        }

        // Desenha jogador local
        if (world.Self.X >= 0 && world.Self.X < 64 && world.Self.Y >= 0 && world.Self.Y < 34)
        {
            this.SetGlyph(world.Self.X + 1, world.Self.Y + 1, '@', Color.Yellow, Color.Black);
        }

        // Desenha marcadores de batalha pulsantes (outros jogadores podem entrar com [E]!)
        var pulseOn = ((int)(_elapsedSeconds * 4)) % 2 == 0;
        foreach (var marker in world.Battles)
        {
            if (marker.X >= 0 && marker.X < 64 && marker.Y >= 0 && marker.Y < 34)
            {
                var fg = pulseOn ? Color.Yellow : Color.Red;
                var bg = pulseOn ? Color.DarkRed : Color.Black;
                this.SetGlyph(marker.X + 1, marker.Y + 1, 'X', fg, bg);
            }
        }
    }

    private void RenderBattleArena(string selfId, BattleSnapshotDto battle)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, $"COMBATE BTA ATIVO ({battle.BattleId})", Color.OrangeRed);

        // Inimigos
        this.Print(2, 2, "INIMIGOS:", Color.OrangeRed);
        var enemies = battle.Combatants.Where(c => c.Side == CombatantSide.Enemies).ToList();
        var livingEnemies = enemies.Where(c => c.IsAlive).ToList();
        var selectedId = livingEnemies.Count > 0 ? livingEnemies[_selectedEnemyIndex % livingEnemies.Count].Id : null;

        var row = 4;
        foreach (var e in enemies)
        {
            var isSelected = e.Id == selectedId;
            var pointer = isSelected ? ">" : " ";
            var nameColor = !e.IsAlive ? Color.DarkGray : (isSelected ? Color.Yellow : Color.White);
            this.Print(2, row, $"{pointer} [{e.Glyph}] {AsciiUiHelpers.Truncate(e.Name, 18),-18} Lv.{e.Level}", nameColor);

            AsciiUiHelpers.DrawBar(this, 31, row, 14, e.Hp, e.MaxHp, Color.Red, Color.DarkRed);
            this.Print(48, row, $"{e.Hp,3}/{e.MaxHp,-3}", Color.LightCoral);

            // Barra BTA inimigo
            var atbPct = (int)Math.Round(100.0 * e.Atb / Math.Max(1, e.AtbMax));
            this.Print(57, row, $"BTA:{atbPct,3}%", Color.Gray);
            row += 2;
        }

        // Divisor
        this.Print(2, 13, new string('-', 62), Color.DarkGray);

        // Aliados (Jogador + Aliados que entraram na batalha!)
        this.Print(2, 14, "ALIADOS (BTA EM TEMPO REAL):", Color.Cyan);
        var allies = battle.Combatants.Where(c => c.Side == CombatantSide.Allies).ToList();
        row = 16;
        foreach (var a in allies)
        {
            var isSelf = a.Id == selfId;
            var tag = isSelf ? "*" : " ";
            var nameColor = !a.IsAlive ? Color.DarkGray : (isSelf ? Color.Yellow : Color.Cyan);
            var defTag = a.IsDefending ? " [DEF]" : string.Empty;
            this.Print(2, row, $"{tag} {AsciiUiHelpers.Truncate(a.Name, 14),-14}{defTag}", nameColor);

            // HP
            this.Print(24, row, "HP", Color.LimeGreen);
            AsciiUiHelpers.DrawBar(this, 27, row, 10, a.Hp, a.MaxHp, Color.LimeGreen, Color.DarkGreen);
            this.Print(40, row, $"{a.Hp,3}/{a.MaxHp,-3}", Color.White);

            // BTA
            var isReady = a.Atb >= a.AtbMax;
            var btaColor = isReady ? Color.Yellow : Color.DeepSkyBlue;
            AsciiUiHelpers.DrawBar(this, 49, row, 10, a.Atb, a.AtbMax, btaColor, Color.DarkBlue);
            if (isReady)
            {
                this.Print(62, row, "OK", Color.Yellow);
            }

            if (a.QueuedAction != BattleActionType.None)
            {
                this.Print(4, row + 1, $"Fila: {FormatActionPtBr(a.QueuedAction)}", Color.Gold);
            }

            row += 2;
        }

        // Comandos rápidos
        AsciiUiHelpers.DrawBox(this, 2, 25, 62, 4, "COMANDOS RAPIDOS (PRE-SELECIONE A QUALQUER MOMENTO)", Color.Gold);
        this.Print(4, 27, "[1] Atacar   [2] Defender   [3] Fugir   [TAB] Trocar Alvo", Color.White);

        // Log recente da batalha
        this.Print(2, 30, "ACOES RECENTES:", Color.LightGray);
        var recent = battle.RecentLog.TakeLast(4).ToList();
        for (var i = 0; i < recent.Count; i++)
        {
            this.Print(2, 31 + i, AsciiUiHelpers.Truncate(recent[i], 62), Color.LightYellow);
        }
    }

    private void RenderHudPanel(WorldSnapshotMessage world)
    {
        AsciiUiHelpers.DrawBox(this, 66, 0, 34, 36, "PERSONAGEM & MUNDO", Color.SteelBlue);

        var self = world.Self;
        this.Print(68, 2, $"{AsciiUiHelpers.Truncate(self.Name, 20)}  Lv.{self.Level}", Color.Yellow);

        var (zoneLabel, zoneColor) = world.CurrentZoneType switch
        {
            ZoneType.SafeTown => ("VILA SEGURA", Color.LimeGreen),
            ZoneType.OpenPvp => ("ZONA PVP ABERTA", Color.Red),
            _ => ("TERRAS PVE", Color.Cyan)
        };
        this.Print(68, 3, $"Zona: {zoneLabel}", zoneColor);

        // HP / MP / XP
        this.Print(68, 5, $"HP {self.Hp}/{self.MaxHp}", Color.LimeGreen);
        AsciiUiHelpers.DrawBar(this, 68, 6, 26, self.Hp, self.MaxHp, Color.LimeGreen, Color.DarkGreen);

        this.Print(68, 8, $"MP {self.Mp}/{self.MaxMp}", Color.DeepSkyBlue);
        AsciiUiHelpers.DrawBar(this, 68, 9, 26, self.Mp, self.MaxMp, Color.DeepSkyBlue, Color.DarkBlue);

        this.Print(68, 11, $"XP {world.Xp}/{world.XpToNextLevel}", Color.Gold);
        AsciiUiHelpers.DrawBar(this, 68, 12, 26, world.Xp, world.XpToNextLevel, Color.Gold, Color.DarkGoldenrod);

        // Stats FF7
        var s = world.SelfStats;
        this.Print(68, 14, "ATRIBUTOS (FF7):", Color.LightSteelBlue);
        this.Print(68, 15, $"STR: {s.Str,3}   VIT: {s.Vit,3}", Color.White);
        this.Print(68, 16, $"MAG: {s.Mag,3}   SPR: {s.Spr,3}", Color.White);
        this.Print(68, 17, $"DEX: {s.Dex,3}   LCK: {s.Lck,3}", Color.White);

        // Mundo Online
        this.Print(68, 19, "ONLINE NA AREA:", Color.LightSteelBlue);
        this.Print(68, 20, $"Jogadores: {world.Players.Count}  Monstros: {world.Monsters.Count}", Color.White);
        this.Print(68, 21, $"Batalhas ativas (X): {world.Battles.Count}", world.Battles.Count > 0 ? Color.Orange : Color.Gray);

        // Legenda ASCII
        this.Print(68, 23, "LEGENDA:", Color.LightSteelBlue);
        this.Print(68, 24, "@ Voce (Amarelo) / Aliado", Color.Yellow);
        this.Print(68, 25, "g s w e Monstros PvE", Color.OrangeRed);
        this.Print(68, 26, "X Batalha ativa (ajude!)", Color.Red);
        this.Print(68, 27, "O Portal de Masmorra", Color.MediumPurple);

        // Controles
        this.Print(68, 29, "CONTROLES:", Color.LightSteelBlue);
        this.Print(68, 30, "WASD / Setas : Mover", Color.Gray);
        this.Print(68, 31, "[E] Lutar / Ajudar / Curar", Color.LimeGreen);
        this.Print(68, 32, "[ENTER] Chat global", Color.Gray);
        this.Print(68, 33, $"Pos: ({self.X},{self.Y})", Color.DarkGray);
    }

    private void RenderLogPanel()
    {
        var title = _chatInputActive ? "CHAT ATIVO (ENTER envia / ESC cancela)" : "REGISTRO DO MUNDO & CHAT ([ENTER] falar)";
        AsciiUiHelpers.DrawBox(this, 0, 36, 100, 8, title, _chatInputActive ? Color.Yellow : Color.DarkGray);

        var maxLines = _chatInputActive ? 5 : 6;
        var recent = _logHistory.TakeLast(maxLines).ToList();
        for (var i = 0; i < recent.Count; i++)
        {
            var entry = recent[i];
            var fg = entry.Category switch
            {
                "combat" => Color.Orange,
                "chat" => Color.Cyan,
                "pvp" => Color.Red,
                "error" => Color.LightCoral,
                _ => Color.LightGray
            };
            this.Print(2, 37 + i, AsciiUiHelpers.Truncate(entry.Text, 96), fg);
        }

        if (_chatInputActive)
        {
            this.Print(2, 42, "> " + AsciiUiHelpers.Truncate(_chatBuffer.ToString(), 90) + "_", Color.Yellow);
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
        _ => (Color.White, Color.Black)
    };

    private static string FormatActionPtBr(BattleActionType action) => action switch
    {
        BattleActionType.Attack => "ATACAR",
        BattleActionType.Defend => "DEFENDER",
        BattleActionType.Flee => "FUGIR",
        _ => "-"
    };
}
