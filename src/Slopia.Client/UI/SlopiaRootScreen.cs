using System.Text;
using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Audio;
using Slopia.Client.Graphics;
using Slopia.Client.Networking;
using Slopia.Client.Services;
using Slopia.Core.Classes;
using Slopia.Core.Combat;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Core.Sprites;
using SadConsoleCanvas = SadConsole.Console;

namespace Slopia.Client.UI;

internal enum ChatTab : byte
{
    Global = 0,
    Local = 1,
    Party = 2,
    Logs = 3
}

internal sealed record ActiveSpeechBubble(
    string SpeakerId,
    string SpeakerName,
    string Text,
    int OriginX,
    int OriginY,
    int Z,
    ChatChannel Channel,
    bool IsNpc,
    double ExpiresAtSeconds);

internal sealed record PlayerContextMenuState(
    string TargetPlayerId,
    string TargetPlayerName,
    int TargetLevel,
    int AnchorCellX,
    int AnchorCellY);

internal enum ActiveOverlay : byte
{
    None = 0,
    Inventory = 1,
    Character = 2,
    SkillTree = 3,
    NpcDialog = 4,
    SocialParty = 5,
    Trade = 6,
    Waystones = 7,
    Options = 8,
    DeleteCharacterConfirm = 9,
    DeathScreen = 10,
    Grimoire = 11,
    WorldMap = 12,
    Depot = 13,
    Forge = 14,
    Journal = 15,
    Bestiary = 16
}

/// <summary>
/// Tela principal widescreen 16:9 (128×36) do cliente Slopia em SadConsole:
/// - Preenche a tela toda (borderless fullscreen 16:9) com sprites pixel-art 32×32
/// - Chat lateral vertical minimizável (expandindo o mapa de 32×34 para 44×34 tiles ao minimizar!)
/// - Motor de áudio procedural estilo Loop Hero (BGM exploração/combate + SFX chiptune)
/// - Suporte completo a Mouse + Teclado em todas as telas, menus, mapa e combate
/// </summary>
public sealed partial class SlopiaRootScreen : SadConsoleCanvas
{
    public const int ScreenWidth = 128;
    public const int ScreenHeight = 36;
    private const int MainPanelX = 28;          // Chat vertical fica à esquerda (0..27); área principal começa em 28
    private const int HudPanelX = 94;           // HUD fixo à direita (94..127)
    private const int ViewportWidth = 64;
    private const int WideViewportWidth = 88;
    private const int ViewportHeight = 34;
    private const int QudViewportCols = 32;     // legado
    private const int QudWideViewportCols = 44; // legado
    private const int QudViewportRows = 34;
    private const int TibiaNormalCols = 12;     // Câmera Tibia levemente afastada com chat aberto (mesmo tilePx de 17×13!)
    private const int TibiaWideCols = 17;       // Câmera Tibia 17×13 com chat minimizado (~82 px/tile — preenche 98% da tela!)
    private const int TibiaViewportRows = 13;
    private readonly int _tibiaTilePx;
    private const double NormalKeyMoveIntervalSeconds = 0.135;
    private const double DiagonalKeyMoveIntervalSeconds = NormalKeyMoveIntervalSeconds * 2.0;
    private double _nextKeyMoveAllowedTime;

    private readonly GameNetworkClient _network;
    private readonly LoopHeroAudioEngine _audio;
    private readonly ServerHistoryStore _serverHistory;
    private readonly List<ClassSummaryDto> _classes;
    private readonly List<UiLogEntry> _logHistory = [];
    private readonly ScreenSurface _mapSurface;
    private readonly ScreenSurface _mapSurfaceWide;
    private readonly ScreenSurface _mapOverlaySurface;
    private readonly ScreenSurface _combatStageSurface;
    private readonly ScreenSurface _combatStageSurfaceWide;
    private readonly ScreenSurface _combatPopupSurface;
    private readonly ScreenSurface _combatPopupSurfaceWide;
    private readonly ScreenSurface _itemPreviewSurface;
    private readonly ScreenSurface _constellationSurface;
    private readonly ScreenSurface _constellationSurfaceWide;
    private readonly ScreenSurface _skillPreviewSurface;
    private readonly ScreenSurface _minimapHudSurface;
    private readonly ScreenSurface _tibiaEquipHudSurface;
    private readonly ScreenSurface _worldMapSurface;
    private readonly ScreenSurface _worldMapSurfaceWide;
    private readonly ScreenSurface _bestiaryPreviewSurface;
    private readonly ScreenSurface _tooltipSurface;
    private readonly TibiaGraphicsEngine _tibiaGfx;
    private readonly TibiaUiChromeRenderer _tibiaUiChrome;
    private readonly TibiaWorldRenderer _tibiaWorldRenderer;
    private readonly TibiaBattleRenderer _tibiaBattleRenderer;
    private readonly ConstellationTreeRenderer _constellationRenderer;
    private readonly TibiaMinimapRenderer _minimapRenderer;
    private int _worldMapFloorZ;
    private bool _worldMapDragging;
    private Point _worldMapDragLastScreenPos;
    private GameSpriteBlueprint? _previewItemSprite;
    private SkillVisualBlueprint? _previewSkillBlueprint;
    private string? _warmedSkillSheetOwnerId;
    private int _lastMoveDirX = 1;
    private int _lastMoveDirY;
    private string? _lastAutoOpenedGrimoireKey;

    // Estado do chat lateral vertical minimizável (inicia minimizado por padrão para tela ampla!)
    private bool _chatMinimized = true;
    private int OverlayOriginX => _chatMinimized ? 4 : MainPanelX;
    private int OverlayStandardWidth => HudPanelX - OverlayOriginX;
    private int _unreadChatCount;
    private int _chatScrollOffset;
    private ChatTab _activeChatTab = ChatTab.Global;
    private readonly int[] _unreadByTab = new int[4];

    // Balões de fala estilo Tibia (fixos no local onde foram falados!) + menu de contexto botão direito em jogadores
    private readonly List<ActiveSpeechBubble> _activeSpeechBubbles = [];
    private PlayerContextMenuState? _playerContextMenu;
    private Rectangle _playerContextMenuBounds;
    private string? _lastAlertedPartyInviteKey;
    private string? _lastAlertedDuelInviteKey;

    // Delay de 1,5s antes de abrir a caixa flutuante com a mensagem completa ao passar o mouse
    private const double TooltipHoverDelaySeconds = 1.5;
    private string? _hoverTrackText;
    private double _hoverTrackStartSeconds;

    // Rastreamento de eventos para efeitos sonoros estilo Loop Hero
    private bool _wasInBattle;
    private int _lastKnownLevel = -1;
    private int _lastKnownGold = -1;
    private int _lastPlayerX = int.MinValue;
    private int _lastPlayerY = int.MinValue;
    private string? _lastTelegraphKey;

    // Auto-Battle vem DESLIGADO por padrão!
    private bool _autoBattleEnabled;
    private double _lastAutoBattleAttempt;

    // Feedback otimista curto (apenas entre envio e resposta do servidor, mantendo servidor autoritativo)
    private readonly List<QueuedBattleAction> _optimisticQueue = [];
    private double _optimisticQueueTimestamp;
    private long _lastSyncedBattleTick = -1;
    private string? _hoveredStageEnemyId;

    private string _playerName;
    private string _password;
    private bool _showPassword;
    private string _serverUrl;
    private int _selectedClassIndex;
    private int _loginFieldIndex; // 0 = Usuario, 1 = Senha, 2 = Classe Especializada, 3 = Servidor
    private int _selectedCloakIdx;
    private int _selectedHairIdx;
    private int _selectedSkinIdx;

    private bool _chatInputActive;
    private ChatChannel _chatChannel = ChatChannel.Global;
    private bool _npcTalkInputActive;
    private readonly StringBuilder _chatBuffer = new();
    private readonly StringBuilder _deleteConfirmBuffer = new();

    private ActiveOverlay _overlay = ActiveOverlay.None;
    private bool _isFullScreen;
    private bool _loginOptionsOpen;
    private bool _battleOptionsOpen;
    private int _inventoryTab; // 0 = Equipamentos & Mochila, 1 = Habilidades Ativas (Equipar ate 10)
    private int _inventoryCursor;
    private bool _inventoryFocusSlots;
    private int _slotCursor;
    private bool _invSkillFocusEquipped;
    private int _invEquippedSkillCursor;
    private int _invLibrarySkillCursor;
    private int _shopCursor;
    private int _socialCursor;
    private int _tradeInvCursor;
    private int _lastSeenNpcDialogVersion;
    private int _lastSeenWaystoneOpenVersion;

    private int _selectedEnemyIndex;
    private double _elapsedSeconds;

    public SlopiaRootScreen(
        GameNetworkClient network,
        LoopHeroAudioEngine audio,
        ServerHistoryStore serverHistory,
        ClassCatalog classCatalog,
        string initialName,
        string initialPassword,
        string initialServerUrl,
        string? preferredClassId,
        bool autoConnect,
        bool startFullScreen = true)
        : base(ScreenWidth, ScreenHeight)
    {
        _isFullScreen = startFullScreen;
        _network = network;
        _audio = audio;
        _serverHistory = serverHistory;
        _network.OnAuthenticated = (url, user) => _serverHistory.RecordSuccessfulConnection(url, user);
        _tibiaGfx = new TibiaGraphicsEngine(SadConsole.Host.Global.GraphicsDevice);
        _tibiaUiChrome = new TibiaUiChromeRenderer(SadConsole.Host.Global.GraphicsDevice, _tibiaGfx);
        TibiaSpriteRenderStep.InsertBeforeSurface(this, _tibiaUiChrome.DrawChrome);
        _tibiaWorldRenderer = new TibiaWorldRenderer(_tibiaGfx)
        {
            OnDoorToggled = open => _audio.PlaySfx(open ? RetroSfx.DoorOpen : RetroSfx.DoorClose, 0.05f, 0.72f),
            OnChestOpened = () => _audio.PlaySfx(RetroSfx.ChestOpen, 0.04f, 0.90f)
        };
        _tibiaBattleRenderer = new TibiaBattleRenderer(_tibiaGfx)
        {
            OnVisualEvent = ev => _audio.PlayBattleVisualEvent(ev)
        };
        _constellationRenderer = new ConstellationTreeRenderer(_tibiaGfx);
        _minimapRenderer = new TibiaMinimapRenderer(_tibiaGfx);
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
        _password = initialPassword;
        _serverUrl = initialServerUrl;

        if (!string.IsNullOrWhiteSpace(preferredClassId))
        {
            var idx = _classes.FindIndex(c => c.Id.Equals(preferredClassId, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) _selectedClassIndex = idx;
        }

        // Superfícies de mapa com câmera mais afastada do personagem (15×15 com chat aberto | 21×15 com chat minimizado!)
        // Ambas compartilham exatamente o mesmo _tibiaTilePx quadrado (sem distorção nem mudança de zoom ao minimizar chat!)
        var qudFont = QudTilesetFactory.CreateQudFont();
        var qudTilePixelSize = new Point(FontSize.X * 2, FontSize.Y);
        _tibiaTilePx = Math.Max(28, Math.Min(
            (ViewportWidth * FontSize.X) / TibiaNormalCols,
            Math.Min(
                (WideViewportWidth * FontSize.X) / TibiaWideCols,
                (ViewportHeight * FontSize.Y) / TibiaViewportRows)));
        var tibiaTileSizePt = new Point(_tibiaTilePx, _tibiaTilePx);

        var normalBoxPxW = ViewportWidth * FontSize.X;
        var wideBoxPxW = WideViewportWidth * FontSize.X;
        var mapBoxPxH = ViewportHeight * FontSize.Y;
        var normalMapPxW = TibiaNormalCols * _tibiaTilePx;
        var wideMapPxW = TibiaWideCols * _tibiaTilePx;
        var mapPxH = TibiaViewportRows * _tibiaTilePx;

        _mapSurface = new ScreenSurface(TibiaNormalCols, TibiaViewportRows)
        {
            Font = qudFont,
            FontSize = tibiaTileSizePt,
            UsePixelPositioning = true,
            Position = new Point(
                FontSize.X * (MainPanelX + 1) + ((normalBoxPxW - normalMapPxW) / 2),
                FontSize.Y + ((mapBoxPxH - mapPxH) / 2)),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_mapSurface, _tibiaWorldRenderer.Draw);
        Children.Add(_mapSurface);

        _mapSurfaceWide = new ScreenSurface(TibiaWideCols, TibiaViewportRows)
        {
            Font = qudFont,
            FontSize = tibiaTileSizePt,
            UsePixelPositioning = true,
            Position = new Point(
                FontSize.X * 5 + ((wideBoxPxW - wideMapPxW) / 2),
                FontSize.Y + ((mapBoxPxH - mapPxH) / 2)),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_mapSurfaceWide, _tibiaWorldRenderer.Draw);
        Children.Add(_mapSurfaceWide);

        // Camada transparente sobre o mapa para nomes/níveis de monstros, balões de fala estilo Tibia e alertas de convite!
        _mapOverlaySurface = new ScreenSurface(ScreenWidth, ScreenHeight)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(0, 0),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        _mapOverlaySurface.Surface.DefaultBackground = Color.Transparent;
        Children.Add(_mapOverlaySurface);

        // Palco de animação de combate lateral (32×11 sprites 32×32 com chat aberto | 44×11 widescreen com chat minimizado!)
        _combatStageSurface = new ScreenSurface(BattleStageAnimator.StageCols, BattleStageAnimator.StageRows)
        {
            Font = qudFont,
            FontSize = qudTilePixelSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * (MainPanelX + 1), FontSize.Y * 2),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_combatStageSurface, _tibiaBattleRenderer.Draw);
        Children.Add(_combatStageSurface);

        _combatStageSurfaceWide = new ScreenSurface(WideViewportWidth / 2, BattleStageAnimator.StageRows)
        {
            Font = qudFont,
            FontSize = qudTilePixelSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * 5, FontSize.Y * 2),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_combatStageSurfaceWide, _tibiaBattleRenderer.Draw);
        Children.Add(_combatStageSurfaceWide);

        // Camada transparente sobre o palco de combate para números flutuantes nítidos (-42, CRIT!, +35 Vida)
        _combatPopupSurface = new ScreenSurface(ViewportWidth, BattleStageAnimator.StageRows)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * (MainPanelX + 1), FontSize.Y * 2),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        _combatPopupSurface.Surface.DefaultBackground = Color.Transparent;
        Children.Add(_combatPopupSurface);

        _combatPopupSurfaceWide = new ScreenSurface(WideViewportWidth, BattleStageAnimator.StageRows)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * 5, FontSize.Y * 2),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        _combatPopupSurfaceWide.Surface.DefaultBackground = Color.Transparent;
        Children.Add(_combatPopupSurfaceWide);

        // Miniatura RGBA 32-bit do sprite auditado pela IA para o item selecionado no Inventário
        _itemPreviewSurface = new ScreenSurface(2, 2)
        {
            Font = qudFont,
            FontSize = new Point(FontSize.X * 2, FontSize.Y),
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * (MainPanelX + 59), FontSize.Y * 27),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_itemPreviewSurface, DrawSelectedItemSpritePreview);
        Children.Add(_itemPreviewSurface);

        // Canvas GPU 60 FPS da Constelação Radial Unificada (versão normal e expandida sem chat!)
        _constellationSurface = new ScreenSurface(56, 29)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * (MainPanelX + 1), FontSize.Y * 4),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_constellationSurface, _constellationRenderer.Draw);
        Children.Add(_constellationSurface);

        _constellationSurfaceWide = new ScreenSurface(74, 29)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * 5, FontSize.Y * 4),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_constellationSurfaceWide, _constellationRenderer.Draw);
        Children.Add(_constellationSurfaceWide);

        // Mini-Preview GPU animado 64×64 (6 quadros em loop 60 FPS) da skill selecionada na Constelação [K]
        _skillPreviewSurface = new ScreenSurface(4, 4)
        {
            Font = qudFont,
            FontSize = new Point(FontSize.X * 2, FontSize.Y),
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * 118, FontSize.Y * 2),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_skillPreviewSurface, DrawSelectedSkillSpritePreview);
        Children.Add(_skillPreviewSurface);

        // Minimapa GPU 60 FPS dedicado no CANTO SUPERIOR DIREITO da tela (estilo Tibia, com bordinha fina!)
        _minimapHudSurface = new ScreenSurface(18, 8)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * (HudPanelX + 2), FontSize.Y * 1),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_minimapHudSurface, _minimapRenderer.DrawHudMinimap);
        Children.Add(_minimapHudSurface);

        // Mapa do Mundo Interativo GPU 60 FPS ([Tab]) — normal e expandido!
        _worldMapSurface = new ScreenSurface(62, 26)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * (MainPanelX + 2), FontSize.Y * 5),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_worldMapSurface, _minimapRenderer.DrawWorldMap);
        Children.Add(_worldMapSurface);

        _worldMapSurfaceWide = new ScreenSurface(86, 26)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * 6, FontSize.Y * 5),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_worldMapSurfaceWide, _minimapRenderer.DrawWorldMap);
        Children.Add(_worldMapSurfaceWide);

        // Preview GPU 64×64 do monstro selecionado no Bestiário Vivo [B]
        _bestiaryPreviewSurface = new ScreenSurface(4, 4)
        {
            Font = qudFont,
            FontSize = new Point(FontSize.X * 2, FontSize.Y),
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * (MainPanelX + 55), FontSize.Y * 3),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_bestiaryPreviewSurface, DrawBestiaryMonsterPreview);
        Children.Add(_bestiaryPreviewSurface);

        // Paperdoll Clássico 3×3 de Equipamentos estilo Tibia na barra lateral direita (sprites reais 32×32 OTSP!)
        _tibiaEquipHudSurface = new ScreenSurface(13, 8)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(FontSize.X * (HudPanelX + 1), FontSize.Y * 11),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        TibiaSpriteRenderStep.AttachToSurface(_tibiaEquipHudSurface, _tibiaUiChrome.DrawRightSidebarEquipmentGrid);
        Children.Add(_tibiaEquipHudSurface);

        // Camada de tooltip sempre acima de mapa, sprites e combate (evita recorte de Z-order!)
        _tooltipSurface = new ScreenSurface(ScreenWidth, ScreenHeight)
        {
            Font = Font,
            FontSize = FontSize,
            UsePixelPositioning = true,
            Position = new Point(0, 0),
            UseMouse = false,
            UseKeyboard = false,
            IsVisible = false
        };
        _tooltipSurface.Surface.DefaultBackground = Color.Transparent;
        Children.Add(_tooltipSurface);

        Surface.DefaultBackground = Color.Transparent;
        Surface.DefaultForeground = QudTheme.TextPrimary;
        IsFocused = true;
        UseKeyboard = true;
        UseMouse = true;

        if (autoConnect && !string.IsNullOrWhiteSpace(_password))
        {
            _network.Connect(_serverUrl, _playerName, _password, _classes[_selectedClassIndex].Id);
        }
    }

    public override void Update(TimeSpan delta)
    {
        base.Update(delta);
        _elapsedSeconds += delta.TotalSeconds;

        var newLogs = _network.DrainNewLogs();
        foreach (var entry in newLogs)
        {
            _logHistory.Add(entry);
            if (_logHistory.Count > 240)
                _logHistory.RemoveAt(0);

            var tab = ClassifyLogToTab(entry.Category);
            if (tab != _activeChatTab)
                _unreadByTab[(int)tab] = Math.Min(99, _unreadByTab[(int)tab] + 1);

            var isPlayerChat = entry.Category is "global" or "local" or "party" or "whisper" or "chat";
            if (_chatMinimized)
                _unreadChatCount = Math.Min(99, _unreadChatCount + 1);
            if (isPlayerChat)
                _audio.PlaySfx(RetroSfx.ChatPing, 0.04f, 0.55f);
        }

        // Drena novos balões de fala estilo Tibia (duração de 5s sobre a cabeça do personagem!)
        var newBubbles = _network.DrainSpeechBubbles();
        foreach (var b in newBubbles)
        {
            // Mantém no máximo 2 falas recentes por falante para não poluir a tela
            var existingForSpeaker = _activeSpeechBubbles.Where(x => x.SpeakerId == b.SpeakerId).ToList();
            if (existingForSpeaker.Count >= 2)
                _activeSpeechBubbles.Remove(existingForSpeaker[0]);

            _activeSpeechBubbles.Add(new ActiveSpeechBubble(
                b.SpeakerId, b.SpeakerName, b.Text, b.X, b.Y, b.Z, b.Channel, b.IsNpc, _elapsedSeconds + 5.0));
        }
        _activeSpeechBubbles.RemoveAll(b => b.ExpiresAtSeconds <= _elapsedSeconds);

        // Atualiza animações da Arena de Combate, Trilha Loop Hero e Combate Automático
        var state = _network.GetFullStateSnapshot();

        // Alerta sonoro imediato ao receber novo convite de Grupo ou Duelo!
        var partyKey = state.PendingPartyInvite is { } pi ? $"{pi.PartyId}:{pi.FromPlayerId}" : null;
        if (partyKey is not null && partyKey != _lastAlertedPartyInviteKey)
            _audio.PlaySfx(RetroSfx.ChatPing, 0.02f, 0.90f);
        _lastAlertedPartyInviteKey = partyKey;

        var duelKey = state.PendingDuelInvite is { } di ? di.FromPlayerId : null;
        if (duelKey is not null && duelKey != _lastAlertedDuelInviteKey)
            _audio.PlaySfx(RetroSfx.TelegraphWarn, 0.02f, 0.85f);
        _lastAlertedDuelInviteKey = duelKey;
        var inBattle = state.Welcome is not null && state.Battle is not null && state.Battle.Battle.Outcome == BattleOutcome.Ongoing;
        _audio.UpdateMusic(ResolveAdaptiveMusicContext(state, inBattle));
        _tibiaWorldRenderer.Update(delta.TotalSeconds, state.World);

        // Pré-sintetiza as sprites RGBA únicas das habilidades desbloqueadas assim que a ficha do personagem carrega!
        if (state.Sheet is not null && !string.Equals(_warmedSkillSheetOwnerId, state.Sheet.PlayerId, StringComparison.Ordinal))
        {
            _warmedSkillSheetOwnerId = state.Sheet.PlayerId;
            _tibiaBattleRenderer.WarmupSkillSprites(state.Sheet.AvailableTreeNodes
                .Where(n => state.Sheet.UnlockedNodeIds.Contains(n.NodeId))
                .Select(n => n.Skill.Visual));
        }

        if (state.World is not null)
        {
            var self = state.World.Self;
            if (_lastKnownLevel > 0 && self.Level > _lastKnownLevel)
                _audio.PlaySfx(RetroSfx.LevelUp);
            if (_lastKnownGold >= 0 && state.World.Gold > _lastKnownGold)
                _audio.PlaySfx(RetroSfx.LootPickup, 0.04f, 0.85f);
            if (!inBattle && _lastPlayerX != int.MinValue && (self.X != _lastPlayerX || self.Y != _lastPlayerY))
                _audio.PlaySfx(RetroSfx.Footstep, 0.14f, 0.42f);

            _lastKnownLevel = self.Level;
            _lastKnownGold = state.World.Gold;
            _lastPlayerX = self.X;
            _lastPlayerY = self.Y;
        }
        else
        {
            _lastKnownLevel = -1;
            _lastKnownGold = -1;
            _lastPlayerX = int.MinValue;
            _lastPlayerY = int.MinValue;
        }

        if (state.PendingDeath is not null && !inBattle)
        {
            if (_overlay != ActiveOverlay.DeathScreen)
            {
                _overlay = ActiveOverlay.DeathScreen;
                _deathRespawnCursor = 0;
                _audio.PlaySfx(RetroSfx.Defeat);
            }
        }
        else if (state.PendingDeath is null && _overlay == ActiveOverlay.DeathScreen)
        {
            _overlay = ActiveOverlay.None;
        }

        if (state.WaystoneOpenVersion != _lastSeenWaystoneOpenVersion && !inBattle && state.PendingDeath is null)
        {
            _lastSeenWaystoneOpenVersion = state.WaystoneOpenVersion;
            _overlay = ActiveOverlay.Waystones;
        }

        if (_wasInBattle && !inBattle && state.World is not null)
        {
            _audio.PlaySfx(state.World.Self.IsAlive ? RetroSfx.Victory : RetroSfx.Defeat);
        }
        _wasInBattle = inBattle;

        if (inBattle)
        {
            var battle = state.Battle!.Battle;
            var teleKey = battle.ActiveTelegraph is not null
                ? $"{battle.BattleId}:{battle.ActiveTelegraph.CasterId}:{battle.ActiveTelegraph.SkillName}"
                : null;
            if (teleKey is not null && teleKey != _lastTelegraphKey)
                _audio.PlaySfx(RetroSfx.TelegraphWarn, 0.03f, 0.9f);
            _lastTelegraphKey = teleKey;

            if (battle.Tick != _lastSyncedBattleTick)
            {
                _lastSyncedBattleTick = battle.Tick;
                _optimisticQueue.Clear();
            }

            _tibiaBattleRenderer.Update(delta.TotalSeconds, battle, state.Welcome!.PlayerId);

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
            _lastTelegraphKey = null;
            _tibiaBattleRenderer.Reset();
            _optimisticQueue.Clear();
            _lastSyncedBattleTick = -1;
        }

        _constellationRenderer.Update(delta.TotalSeconds, state.Sheet, _selectedConstellationNodeId, _hoveredConstellationNodeId);
        _minimapRenderer.Update(delta.TotalSeconds, state.World, state.WorldMap);

        if (state.InspectedGrimoire is { } grimoire && !inBattle)
        {
            var gKey = $"{grimoire.PlayerId}:{grimoire.Individuality.Id}:{grimoire.Individuality.AwakeningStage}:{grimoire.ActiveBuildVows.Count}";
            if (!string.Equals(_lastAutoOpenedGrimoireKey, gKey, StringComparison.Ordinal))
            {
                _lastAutoOpenedGrimoireKey = gKey;
                _overlay = ActiveOverlay.Grimoire;
            }
        }
        else if (state.InspectedGrimoire is null)
        {
            _lastAutoOpenedGrimoireKey = null;
        }

        RenderFrame();
    }

    public override bool ProcessKeyboard(Keyboard keyboard)
    {
        var state = _network.GetFullStateSnapshot();

        if (!_network.IsConnected || state.Welcome is null)
            return HandleLoginKeyboard(keyboard);

        if (state.LatestAwakening is { } awakening)
        {
            if (awakening.Completed && (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.Escape) || keyboard.IsKeyPressed(Keys.Space)))
            {
                _network.DismissAwakening();
                return true;
            }
            if (!awakening.Completed)
                return true;
        }

        if (keyboard.IsKeyPressed(Keys.F8) && !_chatInputActive && !_npcTalkInputActive && _overlay != ActiveOverlay.DeleteCharacterConfirm)
        {
            ToggleChatMinimized();
            return true;
        }

        // Atalhos rápidos [F5] Aceitar / [F6] Recusar para avisos de convite de Grupo ou Duelo na tela!
        if (state.PendingDeath is null && !_chatInputActive && !_npcTalkInputActive &&
            (state.Battle is null || state.Battle.Battle.Outcome != BattleOutcome.Ongoing))
        {
            if (state.PendingPartyInvite is not null)
            {
                if (keyboard.IsKeyPressed(Keys.F5))
                {
                    _network.EnqueueSend(new PartyIntent("accept"));
                    return true;
                }
                if (keyboard.IsKeyPressed(Keys.F6))
                {
                    _network.EnqueueSend(new PartyIntent("decline"));
                    return true;
                }
            }
            else if (state.PendingDuelInvite is { } duelInv)
            {
                if (keyboard.IsKeyPressed(Keys.F5))
                {
                    _network.EnqueueSend(new DuelRequestIntent("accept", duelInv.FromPlayerId));
                    _network.ClearPendingDuelInvite();
                    _overlay = ActiveOverlay.None;
                    return true;
                }
                if (keyboard.IsKeyPressed(Keys.F6))
                {
                    _network.EnqueueSend(new DuelRequestIntent("decline", duelInv.FromPlayerId));
                    _network.ClearPendingDuelInvite();
                    return true;
                }
            }
        }

        if (_chatInputActive)
            return HandleChatKeyboard(keyboard, state);

        if (state.Battle is not null && state.Battle.Battle.Outcome == BattleOutcome.Ongoing)
        {
            _overlay = ActiveOverlay.None;
            if (_battleOptionsOpen)
            {
                if (keyboard.IsKeyPressed(Keys.Escape))
                {
                    _battleOptionsOpen = false;
                    return true;
                }
                return HandleOptionsKeyboard(keyboard, isLoggedIn: true, inBattle: true);
            }
            return HandleBattleKeyboard(keyboard, state.Welcome.PlayerId, state.Battle.Battle);
        }

        _battleOptionsOpen = false;

        if (state.PendingDeath is not null)
        {
            _overlay = ActiveOverlay.DeathScreen;
            return HandleDeathScreenKeyboard(keyboard, state);
        }

        if (_overlay != ActiveOverlay.None)
            return HandleOverlayKeyboard(keyboard, state);

        return HandleExploreKeyboard(keyboard, state);
    }

    private static bool TryHandleClipboard(Keyboard keyboard, ref string text, int maxLength, bool allowCopy = true)
    {
        var ctrl = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);
        if (!ctrl)
            return false;

        if (keyboard.IsKeyPressed(Keys.V))
        {
            var pasted = AsciiUiHelpers.ToSafeAscii(CrossPlatformClipboard.GetText()).Trim();
            if (!string.IsNullOrEmpty(pasted))
            {
                var combined = text + pasted;
                text = combined.Length > maxLength ? combined[..maxLength] : combined;
            }
            return true;
        }

        if (allowCopy && keyboard.IsKeyPressed(Keys.C))
        {
            if (!string.IsNullOrEmpty(text))
                CrossPlatformClipboard.SetText(text);
            return true;
        }

        if (allowCopy && keyboard.IsKeyPressed(Keys.X))
        {
            if (!string.IsNullOrEmpty(text))
            {
                CrossPlatformClipboard.SetText(text);
                text = string.Empty;
            }
            return true;
        }

        return true; // Evita digitar letras enquanto Ctrl está pressionado
    }

    private static bool TryHandleClipboard(Keyboard keyboard, StringBuilder buffer, int maxLength)
    {
        var ctrl = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);
        if (!ctrl)
            return false;

        var current = buffer.ToString();
        if (TryHandleClipboard(keyboard, ref current, maxLength, allowCopy: true))
        {
            buffer.Clear();
            buffer.Append(current);
            return true;
        }

        return true;
    }

    private bool HandleLoginKeyboard(Keyboard keyboard)
    {
        if (_loginOptionsOpen)
        {
            if (keyboard.IsKeyPressed(Keys.Escape))
            {
                _loginOptionsOpen = false;
                return true;
            }
            return HandleOptionsKeyboard(keyboard, isLoggedIn: false, inBattle: false);
        }

        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            if (_network.IsConnecting)
            {
                _network.Disconnect("Conexao cancelada.");
                return true;
            }
            _loginOptionsOpen = true;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Tab) || keyboard.IsKeyPressed(Keys.Down))
        {
            _loginFieldIndex = (_loginFieldIndex + 1) % 4;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Up))
        {
            _loginFieldIndex = (_loginFieldIndex + 3) % 4;
            return true;
        }

        // Ctrl+C / Ctrl+V / Ctrl+X nos campos de login (Usuario, Senha e Servidor)
        if (_loginFieldIndex == 0 && TryHandleClipboard(keyboard, ref _playerName, 18, allowCopy: true))
            return true;
        if (_loginFieldIndex == 1 && TryHandleClipboard(keyboard, ref _password, 32, allowCopy: _showPassword))
            return true;
        if (_loginFieldIndex == 3 && TryHandleClipboard(keyboard, ref _serverUrl, 64, allowCopy: true))
            return true;

        if (_loginFieldIndex == 2)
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
            else if (_loginFieldIndex == 1 && _password.Length > 0)
                _password = _password[..^1];
            else if (_loginFieldIndex == 3 && _serverUrl.Length > 0)
                _serverUrl = _serverUrl[..^1];
            return true;
        }

        var ctrlDown = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);
        if (!ctrlDown)
        {
            foreach (var key in keyboard.KeysPressed)
            {
                if (key.Character >= 32 && key.Character <= 126)
                {
                    if (_loginFieldIndex == 0 && _playerName.Length < 18)
                        _playerName += key.Character;
                    else if (_loginFieldIndex == 1 && _password.Length < 32)
                        _password += key.Character;
                    else if (_loginFieldIndex == 3 && _serverUrl.Length < 64)
                        _serverUrl += key.Character;
                }
            }
        }

        return true;
    }

    private void TriggerLoginConnect()
    {
        if (_network.IsConnecting || _network.IsConnected)
            return;

        var name = _playerName.Trim();
        var pass = _password.Trim();
        if (name.Length < 3)
        {
            _network.Disconnect("Informe um Usuario com pelo menos 3 caracteres.");
            _loginFieldIndex = 0;
            return;
        }
        if (pass.Length < 4)
        {
            _network.Disconnect("Informe uma Senha com pelo menos 4 caracteres.");
            _loginFieldIndex = 1;
            return;
        }

        var url = ServerHistoryStore.NormalizeServerUrl(_serverUrl);
        _serverUrl = url;
        var appearance = new CharacterAppearanceDto(
            PaperdollPalettes.Cloaks[_selectedCloakIdx].Hex,
            PaperdollPalettes.Hairs[_selectedHairIdx].Hex,
            PaperdollPalettes.Skins[_selectedSkinIdx].Hex);
        _network.Connect(url, name, pass, _classes[_selectedClassIndex].Id, appearance);
    }

    private bool HandleChatKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            _chatInputActive = false;
            _chatBuffer.Clear();
            return true;
        }

        if (TryHandleClipboard(keyboard, _chatBuffer, 90))
            return true;

        if (keyboard.IsKeyPressed(Keys.Tab))
        {
            _chatChannel = _chatChannel switch
            {
                ChatChannel.Global => ChatChannel.Local,
                ChatChannel.Local => ChatChannel.Party,
                _ => ChatChannel.Global
            };
            SelectChatTab(_chatChannel switch
            {
                ChatChannel.Local => ChatTab.Local,
                ChatChannel.Party => ChatTab.Party,
                _ => ChatTab.Global
            });
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            var text = _chatBuffer.ToString().Trim();
            if (!string.IsNullOrEmpty(text))
            {
                _network.EnqueueSend(new ChatSendIntent(text, _chatChannel));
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
            if (key.Character >= 32 && key.Character <= 126 && _chatBuffer.Length < 90)
                _chatBuffer.Append(key.Character);
        }

        return true;
    }

    private bool HandleExploreKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            if (_playerContextMenu is not null)
            {
                _playerContextMenu = null;
                return true;
            }
            _overlay = ActiveOverlay.Options;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            OpenChatInput();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.H))
        {
            ToggleChatMinimized();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.I)) { _overlay = ActiveOverlay.Inventory; return true; }
        if (keyboard.IsKeyPressed(Keys.C)) { _overlay = ActiveOverlay.Character; return true; }
        if (keyboard.IsKeyPressed(Keys.K)) { _overlay = ActiveOverlay.SkillTree; return true; }
        if (keyboard.IsKeyPressed(Keys.P)) { _overlay = ActiveOverlay.SocialParty; return true; }
        if (keyboard.IsKeyPressed(Keys.M)) { _overlay = ActiveOverlay.Waystones; return true; }
        if (keyboard.IsKeyPressed(Keys.J))
        {
            _overlay = ActiveOverlay.Journal;
            _network.EnqueueSend(new RequestJournalAndBountiesIntent("open"));
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.B))
        {
            _overlay = ActiveOverlay.Bestiary;
            _network.EnqueueSend(new RequestBestiaryIntent());
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.Tab) && state.World is { } wMap)
        {
            _worldMapFloorZ = wMap.CurrentZ;
            _overlay = ActiveOverlay.WorldMap;
            _network.EnqueueSend(new RequestWorldMapIntent(_worldMapFloorZ));
            return true;
        }

        // v6.0: Habilidades de Campo Overworld ([F] Classe de Nascença | [G] Classe Especializada) e Grimório [V]
        if (keyboard.IsKeyPressed(Keys.F))
        {
            _network.EnqueueSend(new UseClassFieldSkillIntent(0, _lastMoveDirX, _lastMoveDirY));
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.G))
        {
            _network.EnqueueSend(new UseClassFieldSkillIntent(1, _lastMoveDirX, _lastMoveDirY));
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.V) && state.World is { } wGrim)
        {
            var nearestOther = wGrim.Players
                .Where(p => p.Id != wGrim.Self.Id && Math.Abs(p.X - wGrim.Self.X) + Math.Abs(p.Y - wGrim.Self.Y) <= 8)
                .OrderBy(p => Math.Abs(p.X - wGrim.Self.X) + Math.Abs(p.Y - wGrim.Self.Y))
                .FirstOrDefault();
            var targetPlayerId = nearestOther?.Id ?? wGrim.Self.Id;
            _network.EnqueueSend(new InspectGrimoireIntent(targetPlayerId));
            return true;
        }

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

        // Movimento 8 direções (cardinais + DIAGONAL!):
        // - Combinação simultânea WASD / Setas (ex: W+D = Nordeste, W+A = Noroeste, S+D = Sudeste, S+A = Sudoeste)
        // - Atalhos dedicados estilo Tibia: [Q]=NO, [Z]=SO, Teclado Numérico [7][9][1][3] (diagonais) e [8][2][4][6]
        var moveDx = 0;
        var moveDy = 0;
        var pressedMove = false;

        // 1. Atalhos dedicados de diagonal (Q, Z e Numpad 1/3/7/9 estilo Tibia!)
        if (keyboard.IsKeyPressed(Keys.Q) || keyboard.IsKeyPressed(Keys.NumPad7)) { moveDx = -1; moveDy = -1; pressedMove = true; }
        else if (keyboard.IsKeyPressed(Keys.NumPad9)) { moveDx = 1; moveDy = -1; pressedMove = true; }
        else if (keyboard.IsKeyPressed(Keys.Z) || keyboard.IsKeyPressed(Keys.NumPad1)) { moveDx = -1; moveDy = 1; pressedMove = true; }
        else if (keyboard.IsKeyPressed(Keys.NumPad3)) { moveDx = 1; moveDy = 1; pressedMove = true; }
        else
        {
            // 2. Combinação de eixos X + Y (permite andar na diagonal segurando W+D, W+A, S+D, S+A ou duas setas!)
            var pressUp = keyboard.IsKeyPressed(Keys.W) || keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.NumPad8);
            var pressDown = keyboard.IsKeyPressed(Keys.S) || keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.NumPad2);
            var pressLeft = keyboard.IsKeyPressed(Keys.A) || keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.NumPad4);
            var pressRight = keyboard.IsKeyPressed(Keys.D) || keyboard.IsKeyPressed(Keys.Right) || keyboard.IsKeyPressed(Keys.NumPad6);

            var downUp = keyboard.IsKeyDown(Keys.W) || keyboard.IsKeyDown(Keys.Up) || keyboard.IsKeyDown(Keys.NumPad8);
            var downDown = keyboard.IsKeyDown(Keys.S) || keyboard.IsKeyDown(Keys.Down) || keyboard.IsKeyDown(Keys.NumPad2);
            var downLeft = keyboard.IsKeyDown(Keys.A) || keyboard.IsKeyDown(Keys.Left) || keyboard.IsKeyDown(Keys.NumPad4);
            var downRight = keyboard.IsKeyDown(Keys.D) || keyboard.IsKeyDown(Keys.Right) || keyboard.IsKeyDown(Keys.NumPad6);

            var anyPressed = pressUp || pressDown || pressLeft || pressRight;
            if (anyPressed)
            {
                // Se já estiver segurando uma tecla perpendicular enquanto aperta outra, já sai direto na diagonal!
                if (pressUp || downUp) moveDy -= 1;
                if (pressDown || downDown) moveDy += 1;
                if (pressLeft || downLeft) moveDx -= 1;
                if (pressRight || downRight) moveDx += 1;
                pressedMove = true;
            }
            else if (_elapsedSeconds >= _nextKeyMoveAllowedTime)
            {
                if (keyboard.IsKeyDown(Keys.Q) || keyboard.IsKeyDown(Keys.NumPad7)) { moveDx = -1; moveDy = -1; }
                else if (keyboard.IsKeyDown(Keys.NumPad9)) { moveDx = 1; moveDy = -1; }
                else if (keyboard.IsKeyDown(Keys.Z) || keyboard.IsKeyDown(Keys.NumPad1)) { moveDx = -1; moveDy = 1; }
                else if (keyboard.IsKeyDown(Keys.NumPad3)) { moveDx = 1; moveDy = 1; }
                else
                {
                    if (downUp) moveDy -= 1;
                    if (downDown) moveDy += 1;
                    if (downLeft) moveDx -= 1;
                    if (downRight) moveDx += 1;
                }
            }
        }

        if (moveDx != 0 || moveDy != 0)
        {
            _lastMoveDirX = moveDx;
            _lastMoveDirY = moveDy;
            var isDiagonal = moveDx != 0 && moveDy != 0;
            var stepInterval = isDiagonal ? DiagonalKeyMoveIntervalSeconds : NormalKeyMoveIntervalSeconds;
            if (!pressedMove || _elapsedSeconds >= _nextKeyMoveAllowedTime)
            {
                _network.EnqueueSend(new MoveIntent(moveDx, moveDy));
                _nextKeyMoveAllowedTime = _elapsedSeconds + stepInterval;
            }
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.E) || keyboard.IsKeyPressed(Keys.Space)) { _network.EnqueueSend(new InteractIntent()); return true; }

        return false;
    }

    private bool HandleOverlayKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (_overlay == ActiveOverlay.NpcDialog && _npcTalkInputActive)
            return HandleNpcDialogKeyboard(keyboard, state);

        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            if (_overlay == ActiveOverlay.DeleteCharacterConfirm)
            {
                _deleteConfirmBuffer.Clear();
                _overlay = ActiveOverlay.Options;
                return true;
            }
            if (_overlay == ActiveOverlay.Trade && state.ActiveTrade is not null)
                _network.EnqueueSend(new TradeIntent("cancel"));
            if (_overlay == ActiveOverlay.NpcDialog)
            {
                _npcTalkInputActive = false;
                _npcInputBuffer.Clear();
                _network.ClearNpcDialog();
            }
            if (_overlay == ActiveOverlay.Grimoire)
            {
                _network.ClearInspectedGrimoire();
            }
            _overlay = ActiveOverlay.None;
            return true;
        }

        if (_overlay == ActiveOverlay.Grimoire)
        {
            if (keyboard.IsKeyPressed(Keys.V))
            {
                _network.ClearInspectedGrimoire();
                _overlay = ActiveOverlay.None;
                return true;
            }
            return true;
        }

        if (_overlay == ActiveOverlay.WorldMap)
        {
            if (keyboard.IsKeyPressed(Keys.Tab)) { _overlay = ActiveOverlay.None; return true; }
            if (keyboard.IsKeyPressed(Keys.PageUp) || keyboard.IsKeyPressed(Keys.Q))
            {
                _worldMapFloorZ = Math.Clamp(_worldMapFloorZ + 1, -3, 2);
                _network.EnqueueSend(new RequestWorldMapIntent(_worldMapFloorZ));
                return true;
            }
            if (keyboard.IsKeyPressed(Keys.PageDown) || keyboard.IsKeyPressed(Keys.E))
            {
                _worldMapFloorZ = Math.Clamp(_worldMapFloorZ - 1, -3, 2);
                _network.EnqueueSend(new RequestWorldMapIntent(_worldMapFloorZ));
                return true;
            }
            if (keyboard.IsKeyPressed(Keys.OemPlus) || keyboard.IsKeyPressed(Keys.Add)) { _minimapRenderer.AdjustZoom(0.25f); return true; }
            if (keyboard.IsKeyPressed(Keys.OemMinus) || keyboard.IsKeyPressed(Keys.Subtract)) { _minimapRenderer.AdjustZoom(-0.25f); return true; }
            if (keyboard.IsKeyPressed(Keys.Home)) { _minimapRenderer.Recenter(); return true; }
            if (keyboard.IsKeyPressed(Keys.C)) { _minimapRenderer.MarkedDestination = null; return true; }
            if (keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.A)) { _minimapRenderer.PanByPixels(42, 0); return true; }
            if (keyboard.IsKeyPressed(Keys.Right) || keyboard.IsKeyPressed(Keys.D)) { _minimapRenderer.PanByPixels(-42, 0); return true; }
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) { _minimapRenderer.PanByPixels(0, 42); return true; }
            if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) { _minimapRenderer.PanByPixels(0, -42); return true; }
            return true;
        }

        // Menus modais ou com entrada de texto têm prioridade absoluta (zero conflito de atalhos!)
        if (_overlay == ActiveOverlay.DeathScreen) return HandleDeathScreenKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.DeleteCharacterConfirm) return HandleDeleteConfirmKeyboard(keyboard);
        if (_overlay == ActiveOverlay.Options) return HandleOptionsKeyboard(keyboard, isLoggedIn: true, inBattle: false);
        if (_overlay == ActiveOverlay.NpcDialog) return HandleNpcDialogKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.Trade) return HandleTradeOverlayKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.Depot) return HandleDepotKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.Forge) return HandleForgeKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.Journal) return HandleJournalKeyboard(keyboard, state);
        if (_overlay == ActiveOverlay.Bestiary) return HandleBestiaryKeyboard(keyboard, state);

        // Despacha primeiro os comandos específicos do menu ativo; se a tecla não pertencer a ele, permite trocar de menu!
        var sheet = state.Sheet;
        if (_overlay == ActiveOverlay.SkillTree && sheet is not null && HandleHeroSiegeTreeKeyboard(keyboard, sheet))
            return true;
        if (_overlay == ActiveOverlay.SocialParty && HandleSocialOverlayKeyboard(keyboard, state))
            return true;
        if (_overlay == ActiveOverlay.Waystones && HandleWaystonesKeyboard(keyboard, state))
            return true;

        if (sheet is not null && _overlay == ActiveOverlay.Character)
        {
            if (keyboard.IsKeyPressed(Keys.D1)) { _network.EnqueueSend(new AllocateStatIntent(StatKind.Str)); return true; }
            if (keyboard.IsKeyPressed(Keys.D2)) { _network.EnqueueSend(new AllocateStatIntent(StatKind.Vit)); return true; }
            if (keyboard.IsKeyPressed(Keys.D3)) { _network.EnqueueSend(new AllocateStatIntent(StatKind.Mag)); return true; }
            if (keyboard.IsKeyPressed(Keys.D4)) { _network.EnqueueSend(new AllocateStatIntent(StatKind.Spr)); return true; }
            if (keyboard.IsKeyPressed(Keys.D5)) { _network.EnqueueSend(new AllocateStatIntent(StatKind.Dex)); return true; }
            if (keyboard.IsKeyPressed(Keys.D6)) { _network.EnqueueSend(new AllocateStatIntent(StatKind.Lck)); return true; }
        }

        if (sheet is not null && _overlay == ActiveOverlay.Inventory)
        {
            if (keyboard.IsKeyPressed(Keys.D1) || keyboard.IsKeyPressed(Keys.NumPad1)) { _inventoryTab = 0; return true; }
            if (keyboard.IsKeyPressed(Keys.D2) || keyboard.IsKeyPressed(Keys.NumPad2)) { _inventoryTab = 1; return true; }
            if (keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.Right))
            {
                _inventoryTab = _inventoryTab == 0 ? 1 : 0;
                return true;
            }

            if (_inventoryTab == 1)
            {
                var unlockedActives = CollectUnlockedActiveSkills(sheet);
                var equippedIds = sheet.EquippedActiveSkillIds ?? [];

                if (keyboard.IsKeyPressed(Keys.Tab))
                {
                    _invSkillFocusEquipped = !_invSkillFocusEquipped;
                    return true;
                }

                if (_invSkillFocusEquipped)
                {
                    if (equippedIds.Count > 0)
                    {
                        _invEquippedSkillCursor = Math.Clamp(_invEquippedSkillCursor, 0, equippedIds.Count - 1);
                        if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) { _invEquippedSkillCursor = (_invEquippedSkillCursor - 1 + equippedIds.Count) % equippedIds.Count; return true; }
                        if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) { _invEquippedSkillCursor = (_invEquippedSkillCursor + 1) % equippedIds.Count; return true; }
                        if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.U) || keyboard.IsKeyPressed(Keys.E))
                        {
                            _network.EnqueueSend(new ToggleEquipSkillIntent(equippedIds[_invEquippedSkillCursor]));
                            return true;
                        }
                    }
                }
                else if (unlockedActives.Count > 0)
                {
                    _invLibrarySkillCursor = Math.Clamp(_invLibrarySkillCursor, 0, unlockedActives.Count - 1);
                    if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) { _invLibrarySkillCursor = (_invLibrarySkillCursor - 1 + unlockedActives.Count) % unlockedActives.Count; return true; }
                    if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) { _invLibrarySkillCursor = (_invLibrarySkillCursor + 1) % unlockedActives.Count; return true; }
                    if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.E) || keyboard.IsKeyPressed(Keys.U))
                    {
                        _network.EnqueueSend(new ToggleEquipSkillIntent(unlockedActives[_invLibrarySkillCursor].Skill.Id));
                        return true;
                    }
                }
                return true;
            }

            if (keyboard.IsKeyPressed(Keys.Tab))
            {
                _inventoryFocusSlots = !_inventoryFocusSlots;
                return true;
            }

            if (_inventoryFocusSlots)
            {
                if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) { _slotCursor = (_slotCursor + 8) % 9; return true; }
                if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) { _slotCursor = (_slotCursor + 1) % 9; return true; }
                if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.U)) { _network.EnqueueSend(new UnequipSlotIntent((EquipmentSlot)_slotCursor)); return true; }
            }
            else if (sheet.Inventory.Count > 0)
            {
                _inventoryCursor = Math.Clamp(_inventoryCursor, 0, sheet.Inventory.Count - 1);
                if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) { _inventoryCursor = (_inventoryCursor - 1 + sheet.Inventory.Count) % sheet.Inventory.Count; return true; }
                if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) { _inventoryCursor = (_inventoryCursor + 1) % sheet.Inventory.Count; return true; }
                if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.E))
                {
                    var selectedItem = sheet.Inventory[_inventoryCursor];
                    if (selectedItem.IsConsumable) _network.EnqueueSend(new UseItemIntent(selectedItem.Id));
                    else _network.EnqueueSend(new EquipItemIntent(selectedItem.Id));
                    return true;
                }
                if (keyboard.IsKeyPressed(Keys.R))
                {
                    var selectedItem = sheet.Inventory[_inventoryCursor];
                    if (!selectedItem.IsIdentified) _network.EnqueueSend(new IdentifyItemIntent(selectedItem.Id));
                    return true;
                }
            }
        }

        // Navegação rápida entre menus principais (sem conflitar com teclas internas de nenhum menu!)
        if (keyboard.IsKeyPressed(Keys.I)) { _overlay = _overlay == ActiveOverlay.Inventory ? ActiveOverlay.None : ActiveOverlay.Inventory; return true; }
        if (keyboard.IsKeyPressed(Keys.C)) { _overlay = _overlay == ActiveOverlay.Character ? ActiveOverlay.None : ActiveOverlay.Character; return true; }
        if (keyboard.IsKeyPressed(Keys.K)) { _overlay = _overlay == ActiveOverlay.SkillTree ? ActiveOverlay.None : ActiveOverlay.SkillTree; return true; }
        if (keyboard.IsKeyPressed(Keys.P)) { _overlay = _overlay == ActiveOverlay.SocialParty ? ActiveOverlay.None : ActiveOverlay.SocialParty; return true; }
        if (keyboard.IsKeyPressed(Keys.M)) { _overlay = _overlay == ActiveOverlay.Waystones ? ActiveOverlay.None : ActiveOverlay.Waystones; return true; }
        if (keyboard.IsKeyPressed(Keys.H)) { ToggleChatMinimized(); return true; }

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
        var itemId = action == BattleActionType.UseItem ? skillId : null;
        _network.EnqueueSend(new BattleActionIntent(battleId, action, targetId, skillId, clearQueue, itemId));
    }

    private bool HandleBattleKeyboard(Keyboard keyboard, string selfId, BattleSnapshotDto battle)
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            _battleOptionsOpen = true;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter))
        {
            OpenChatInput();
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.H))
        {
            ToggleChatMinimized();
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

        if (self is not null && self.Consumables is { Count: > 0 })
        {
            var groupedBelt = self.Consumables
                .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .Take(4)
                .ToList();
            Keys[] beltKeys = [Keys.F1, Keys.F2, Keys.F3, Keys.F4];
            for (var b = 0; b < Math.Min(beltKeys.Length, groupedBelt.Count); b++)
            {
                if (keyboard.IsKeyPressed(beltKeys[b]))
                {
                    var picked = groupedBelt[b].First();
                    var useTarget = picked.BombDamage > 0 ? targetId : self.Id;
                    EnqueueBattleAction(battle.BattleId, BattleActionType.UseItem, useTarget, picked.ItemId, picked.Name);
                    return true;
                }
            }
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
        _tibiaUiChrome.BeginFrame(FontSize.X, FontSize.Y, state.Sheet);
        _tibiaUiChrome.SetHoveredEquipSlot(null);
        if (!_network.IsConnected || state.Welcome is null || state.World is null)
        {
            _mapSurface.IsVisible = false;
            _mapSurfaceWide.IsVisible = false;
            _mapOverlaySurface.IsVisible = false;
            _combatStageSurface.IsVisible = false;
            _combatStageSurfaceWide.IsVisible = false;
            _combatPopupSurface.IsVisible = false;
            _combatPopupSurfaceWide.IsVisible = false;
            _itemPreviewSurface.IsVisible = false;
            _constellationSurface.IsVisible = false;
            _constellationSurfaceWide.IsVisible = false;
            _skillPreviewSurface.IsVisible = false;
            _minimapHudSurface.IsVisible = false;
            _tibiaEquipHudSurface.IsVisible = false;
            _worldMapSurface.IsVisible = false;
            _worldMapSurfaceWide.IsVisible = false;
            _bestiaryPreviewSurface.IsVisible = false;
            if (_loginOptionsOpen)
                RenderOptionsOverlay(state, isLoggedIn: false, inBattle: false);
            else
                RenderLoginScreen();
            RenderFullTooltipOverlay();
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
        if (!inBattle)
            _battleOptionsOpen = false;
        var showBattleOptions = inBattle && _battleOptionsOpen;
        var isExploring = !inBattle && _overlay == ActiveOverlay.None;
        var wideExplore = isExploring && _chatMinimized;
        var wideBattle = inBattle && !showBattleOptions && _chatMinimized;

        _mapSurface.IsVisible = isExploring && !wideExplore;
        _mapSurfaceWide.IsVisible = wideExplore;
        _mapOverlaySurface.IsVisible = false;
        _combatStageSurface.IsVisible = inBattle && !showBattleOptions && !wideBattle;
        _combatStageSurfaceWide.IsVisible = wideBattle;
        _combatPopupSurface.IsVisible = inBattle && !showBattleOptions && !wideBattle;
        _combatPopupSurfaceWide.IsVisible = wideBattle;
        _itemPreviewSurface.IsVisible = false;
        _previewItemSprite = null;
        _constellationSurface.IsVisible = false;
        _constellationSurfaceWide.IsVisible = false;
        _skillPreviewSurface.IsVisible = false;
        _previewSkillBlueprint = null;
        _minimapHudSurface.IsVisible = false;
        _tibiaEquipHudSurface.IsVisible = false;
        _worldMapSurface.IsVisible = false;
        _worldMapSurfaceWide.IsVisible = false;
        _bestiaryPreviewSurface.IsVisible = false;
        _previewBestiaryEntry = null;

        var fullWidthOverlay = !inBattle && _overlay == ActiveOverlay.SkillTree && state.Sheet is not null;

        if (showBattleOptions)
            RenderOptionsOverlay(state, isLoggedIn: true, inBattle: true);
        else if (inBattle)
            RenderBattleArena(state.Welcome.PlayerId, state.Battle!.Battle, state.World.CurrentBiome, wideBattle);
        else if (_overlay == ActiveOverlay.DeathScreen && state.PendingDeath is not null)
            RenderDeathScreenOverlay(state);
        else if (_overlay == ActiveOverlay.Options)
            RenderOptionsOverlay(state, isLoggedIn: true, inBattle: false);
        else if (_overlay == ActiveOverlay.DeleteCharacterConfirm)
            RenderDeleteConfirmOverlay(state);
        else if (_overlay == ActiveOverlay.Inventory && state.Sheet is not null)
            RenderInventoryOverlay(state.Sheet);
        else if (_overlay == ActiveOverlay.Character && state.Sheet is not null)
            RenderCharacterOverlay(state.Sheet);
        else if (fullWidthOverlay)
            RenderHeroSiegeSkillTreeOverlay(state.Sheet!);
        else if (_overlay == ActiveOverlay.NpcDialog && state.ActiveNpcDialog is not null)
            RenderNpcDialogOverlay(state.ActiveNpcDialog, state.Sheet, state.NpcDialogVersion);
        else if (_overlay == ActiveOverlay.SocialParty)
            RenderSocialOverlay(state);
        else if (_overlay == ActiveOverlay.Trade && state.ActiveTrade is not null)
            RenderTradeOverlay(state.ActiveTrade, state.Sheet);
        else if (_overlay == ActiveOverlay.Waystones)
            RenderWaystonesOverlay(state);
        else if (_overlay == ActiveOverlay.Grimoire && state.InspectedGrimoire is not null)
            RenderGrimoireOverlay(state.InspectedGrimoire);
        else if (_overlay == ActiveOverlay.WorldMap)
            RenderWorldMapOverlay(state);
        else if (_overlay == ActiveOverlay.Depot)
            RenderDepotOverlay(state);
        else if (_overlay == ActiveOverlay.Forge)
            RenderForgeOverlay(state);
        else if (_overlay == ActiveOverlay.Journal)
            RenderJournalOverlay(state);
        else if (_overlay == ActiveOverlay.Bestiary)
            RenderBestiaryOverlay(state);
        else
            RenderWorldMap(state.Welcome, state.World, state.InstanceState, wideExplore);

        if (!fullWidthOverlay)
            RenderHudPanel(state, HudPanelX);

        RenderVerticalChatPanel(wideExplore, inBattle);
        RenderMapOverlaysAndInviteAlerts(state, isExploring, wideExplore, inBattle);
        if (state.LatestAwakening is { } awakening)
        {
            _mapSurface.IsVisible = false;
            _mapSurfaceWide.IsVisible = false;
            _mapOverlaySurface.IsVisible = false;
            _constellationSurface.IsVisible = false;
            _constellationSurfaceWide.IsVisible = false;
            _skillPreviewSurface.IsVisible = false;
            _minimapHudSurface.IsVisible = false;
            _tibiaEquipHudSurface.IsVisible = false;
            _worldMapSurface.IsVisible = false;
            _worldMapSurfaceWide.IsVisible = false;
            RenderAwakeningModal(awakening);
        }
        RenderFullTooltipOverlay();
    }

    /// <summary>
    /// Barra superior unificada clicável para navegar entre todos os menus sem precisar fechar e abrir.
    /// </summary>
    private void RenderOverlayNavBar(int startX, int y, ActiveOverlay active)
    {
        AddButton(startX, y, "[I]Itens", QudTheme.AccentGold, () => _overlay = ActiveOverlay.Inventory, isActive: active == ActiveOverlay.Inventory, fixedWidth: 10);
        AddButton(startX + 11, y, "[C]Ficha", QudTheme.AccentCyan, () => _overlay = ActiveOverlay.Character, isActive: active == ActiveOverlay.Character, fixedWidth: 10);
        AddButton(startX + 22, y, "[K]Skills", QudTheme.AccentMagenta, () => _overlay = ActiveOverlay.SkillTree, isActive: active == ActiveOverlay.SkillTree, fixedWidth: 11);
        AddButton(startX + 34, y, "[P]Social", QudTheme.AccentCyan, () => _overlay = ActiveOverlay.SocialParty, isActive: active == ActiveOverlay.SocialParty, fixedWidth: 11);
        AddButton(startX + 46, y, "[M]Wayst", QudTheme.AccentCyan, () => _overlay = ActiveOverlay.Waystones, isActive: active == ActiveOverlay.Waystones, fixedWidth: 9, tooltip: "Waystones - Pedras de Teleporte Descobertas");
        AddButton(startX + 56, y, "[ESC]", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 7, tooltip: "Fechar menu e voltar ao mapa [ESC]");
    }

    /// <summary>
    /// Tooltip discreto renderizado em camada superior logo abaixo do ponteiro do mouse
    /// apos 1,5s de permanencia sobre o elemento, exibindo o texto completo (word-wrap)
    /// sem cortar em "..." e sem conflito de Z-order com sprites.
    /// </summary>
    private void RenderFullTooltipOverlay()
    {
        if (!_mouseOnScreen || string.IsNullOrWhiteSpace(_hoverInfoText))
        {
            _hoverTrackText = null;
            _tooltipSurface.IsVisible = false;
            return;
        }

        if (!string.Equals(_hoverInfoText, _hoverTrackText, StringComparison.Ordinal))
        {
            _hoverTrackText = _hoverInfoText;
            _hoverTrackStartSeconds = _elapsedSeconds;
        }

        if (_elapsedSeconds - _hoverTrackStartSeconds < TooltipHoverDelaySeconds)
        {
            _tooltipSurface.IsVisible = false;
            return;
        }

        var lines = AsciiUiHelpers.WrapText(_hoverInfoText, 54, maxLines: 14);
        if (lines.Count == 0)
        {
            _tooltipSurface.IsVisible = false;
            return;
        }

        var contentW = lines.Max(l => l.Length);
        var boxW = Math.Clamp(contentW + 4, 14, 58);
        var boxH = lines.Count + 2;

        // Posiciona logo abaixo do ponteiro do mouse; se faltar espaço embaixo, abre logo acima
        var x = Math.Clamp(_mouseCell.X, 1, Math.Max(1, ScreenWidth - boxW - 1));
        var y = _mouseCell.Y + 1;
        if (y + boxH > ScreenHeight)
        {
            y = Math.Max(0, _mouseCell.Y - boxH);
        }

        var surf = _tooltipSurface.Surface;
        surf.Clear();

        var bg = QudTheme.PanelBgSolid;
        var border = QudTheme.BorderBright;
        var textFg = QudTheme.TextPrimary;

        for (var r = 0; r < boxH; r++)
        {
            for (var c = 0; c < boxW; c++)
            {
                var isTop = r == 0;
                var isBot = r == boxH - 1;
                var isLeft = c == 0;
                var isRight = c == boxW - 1;

                if (isTop || isBot || isLeft || isRight)
                    surf.SetGlyph(x + c, y + r, ' ', border, QudTheme.HeaderBg);
                else
                    surf.SetGlyph(x + c, y + r, ' ', textFg, bg);
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            surf.Print(x + 2, y + 1 + i, lines[i], textFg, bg);
        }

        surf.IsDirty = true;
        _tooltipSurface.IsVisible = true;
    }

    private void ToggleChatMinimized()
    {
        _chatMinimized = !_chatMinimized;
        if (!_chatMinimized)
        {
            _unreadChatCount = 0;
            _chatScrollOffset = 0;
        }
        _audio.PlaySfx(RetroSfx.UiClick, 0.04f, 0.7f);
    }

    private void OpenChatInput()
    {
        _chatMinimized = false;
        _unreadChatCount = 0;
        _chatScrollOffset = 0;
        _chatInputActive = true;
        _chatBuffer.Clear();
        if (_activeChatTab == ChatTab.Logs)
            SelectChatTab(ChatTab.Global);
    }

    private void SelectChatTab(ChatTab tab)
    {
        _activeChatTab = tab;
        _unreadByTab[(int)tab] = 0;
        _chatScrollOffset = 0;
        _chatChannel = tab switch
        {
            ChatTab.Local => ChatChannel.Local,
            ChatTab.Party => ChatChannel.Party,
            _ => ChatChannel.Global
        };
    }

    private static ChatTab ClassifyLogToTab(string category) => category switch
    {
        "global" or "chat" or "whisper" => ChatTab.Global,
        "local" => ChatTab.Local,
        "party" => ChatTab.Party,
        _ => ChatTab.Logs
    };

    /// <summary>
    /// Camada sobreposta transparente sobre o mapa:
    /// 1. Nome + Nível em cima de cada monstro (em VERMELHO vibrante quando muito mais forte que o jogador!)
    /// 2. Balões de fala estilo Tibia acima dos personagens/NPCs que falam
    /// 3. Aviso flutuante clicável na tela para aceitar/recusar convites de Grupo e Duelo!
    /// </summary>
    private void RenderMapOverlaysAndInviteAlerts(ClientStateSnapshot state, bool isExploring, bool wideExplore, bool inBattle)
    {
        var hasInvite = !inBattle && state.PendingDeath is null &&
                        (state.PendingPartyInvite is not null || state.PendingDuelInvite is not null);

        if (!isExploring && !hasInvite)
        {
            _mapOverlaySurface.IsVisible = false;
            return;
        }

        var surf = _mapOverlaySurface.Surface;
        surf.Clear();

        if (isExploring && state.World is { } world)
        {
            var viewCols = wideExplore ? TibiaWideCols : TibiaNormalCols;
            var activeSurf = wideExplore ? _mapSurfaceWide : _mapSurface;
            var surfPxW = viewCols * _tibiaTilePx;
            var surfPxH = TibiaViewportRows * _tibiaTilePx;
            var mapStartX = wideExplore ? 5 : (MainPanelX + 1);
            var mapEndX = mapStartX + (wideExplore ? WideViewportWidth : ViewportWidth) - 1;
            const int mapStartY = 1;
            const int mapEndY = ViewportHeight;

            bool TryWorldToConsoleCell(float wx, float wy, out int cellX, out int cellY)
            {
                var px = activeSurf.Position.X + (surfPxW * 0.5f) + (wx - _tibiaWorldRenderer.CameraCenterX) * _tibiaTilePx;
                var py = activeSurf.Position.Y + (surfPxH * 0.5f) + (wy - _tibiaWorldRenderer.CameraCenterY) * _tibiaTilePx;
                cellX = (int)MathF.Round(px / Math.Max(1, FontSize.X));
                cellY = (int)MathF.Round(py / Math.Max(1, FontSize.Y));
                return cellX >= mapStartX && cellX <= mapEndX && cellY >= mapStartY && cellY <= mapEndY;
            }

            // 1. Nomes de jogadores, NPCs e monstros agora são renderizados diretamente na GPU em 60 FPS
            //    com fonte compacta estilo Tibia (TibiaMiniFont) e empilhamento inteligente em TibiaWorldRenderer (nunca desaparecem!).
            var occupied = new bool[ScreenWidth, ScreenHeight];

            // 2. Balões de fala estilo Tibia: permanecem FIXOS no tile exato (OriginX, OriginY) onde a mensagem foi falada
            //    (não seguem o personagem ao andar!) e ficam sempre ACIMA do nome do personagem sem sobreposição!
            var groupedBySpot = _activeSpeechBubbles
                .Where(b => b.Z == world.CurrentZ)
                .GroupBy(b => (b.SpeakerId, b.OriginX, b.OriginY))
                .ToList();

            foreach (var group in groupedBySpot)
            {
                var latest = group.Last();
                float worldX = latest.OriginX;
                float worldY = latest.OriginY;

                // Âncora bem acima do nameplate GPU (cabeça em -0.82, nameplate/HP em -1.18 => base do balão em -1.42!)
                if (!TryWorldToConsoleCell(worldX, worldY - 1.42f, out var centerCellX, out var anchorCellY))
                    continue;

                var speechColor = latest.IsNpc
                    ? new Color(255, 196, 84)
                    : (latest.Channel == ChatChannel.Party
                        ? new Color(112, 244, 176)
                        : new Color(255, 244, 88));
                var speechBg = Color.Transparent;

                var lines = new List<string> { $"{AsciiUiHelpers.Truncate(latest.SpeakerName, 18)} diz:" };
                foreach (var bubble in group)
                    lines.AddRange(AsciiUiHelpers.WrapText(bubble.Text, 28, maxLines: 2));

                var maxLineLen = lines.Max(l => l.Length);
                var blockX0 = Math.Clamp(centerCellX - (maxLineLen / 2), mapStartX, Math.Max(mapStartX, mapEndX - maxLineLen + 1));
                var baseRow = Math.Max(mapStartY, anchorCellY - lines.Count + 1);

                // Empilha para cima se outro balão já ocupar aquelas células no mesmo local
                for (var shift = 0; shift < 8 && baseRow > mapStartY; shift++)
                {
                    var collides = false;
                    for (var i = 0; i < lines.Count && !collides; i++)
                    {
                        var ry = baseRow + i;
                        if (ry < mapStartY || ry > mapEndY) continue;
                        for (var cx = blockX0; cx < Math.Min(mapEndX + 1, blockX0 + maxLineLen); cx++)
                        {
                            if (occupied[cx, ry]) { collides = true; break; }
                        }
                    }
                    if (!collides) break;
                    baseRow = Math.Max(mapStartY, baseRow - 1);
                }

                for (var i = 0; i < lines.Count; i++)
                {
                    var rowY = baseRow + i;
                    if (rowY < mapStartY || rowY > mapEndY) continue;
                    var ln = lines[i];
                    var startX = Math.Clamp(centerCellX - (ln.Length / 2), mapStartX, Math.Max(mapStartX, mapEndX - ln.Length + 1));
                    surf.Print(startX, rowY, ln, speechColor, speechBg);
                    for (var cx = startX; cx < Math.Min(ScreenWidth, startX + ln.Length); cx++)
                        occupied[cx, rowY] = true;
                }
            }

            // 2b. Pings de Radar de Classe Overworld (Baús, Chefes, Raros, Monstros — dentro da tela ou seta direcional na borda!)
            if (world.RadarPings is { Count: > 0 } pings)
            {
                var pingPulse = ((int)(_elapsedSeconds * 5)) % 2 == 0;
                foreach (var ping in pings.Take(8))
                {
                    var pCol = ping.Kind switch
                    {
                        "chest" => QudTheme.AccentGold,
                        "boss" => QudTheme.AccentCrimson,
                        "rare" => QudTheme.AccentMagenta,
                        "portal" => QudTheme.AccentCyan,
                        _ => QudTheme.AccentEmerald
                    };
                    var tag = AsciiUiHelpers.Truncate($"[{ping.Label}]", 14);
                    if (TryWorldToConsoleCell(ping.X, ping.Y - 0.5f, out var pxCell, out var pyCell))
                    {
                        var sx = Math.Clamp(pxCell - tag.Length / 2, mapStartX, Math.Max(mapStartX, mapEndX - tag.Length + 1));
                        surf.Print(sx, pyCell, tag, pingPulse ? Color.White : pCol, new Color(10, 14, 24, 200));
                    }
                    else
                    {
                        var dx = ping.X - world.Self.X;
                        var dy = ping.Y - world.Self.Y;
                        var arrow = (Math.Sign(dx), Math.Sign(dy)) switch
                        {
                            (0, -1) => "^",
                            (0, 1) => "v",
                            (-1, 0) => "<",
                            (1, 0) => ">",
                            (1, -1) => "/",
                            (-1, -1) => "\\",
                            (1, 1) => "\\",
                            (-1, 1) => "/",
                            _ => "*"
                        };
                        var edgeX = Math.Clamp(mapStartX + (int)((Math.Clamp(dx, -20, 20) + 20) / 40.0 * (mapEndX - mapStartX - tag.Length - 2)), mapStartX + 1, Math.Max(mapStartX + 1, mapEndX - tag.Length - 2));
                        var edgeY = Math.Clamp(mapStartY + (int)((Math.Clamp(dy, -20, 20) + 20) / 40.0 * (mapEndY - mapStartY - 1)), mapStartY + 1, mapEndY - 1);
                        surf.Print(edgeX, edgeY, $"{arrow}{tag}", pCol, new Color(10, 14, 24, 210));
                    }
                }
            }
        }

        // 3. Aviso flutuante proeminente na tela para aceitar/recusar Convite de Grupo ou Desafio de Duelo!
        if (hasInvite)
        {
            var boxX = wideExplore ? 16 : MainPanelX + 2;
            const int boxW = 62;
            const int boxY = 1;
            const int boxH = 4;

            var isParty = state.PendingPartyInvite is not null;
            var headerBg = isParty ? new Color(36, 74, 52, 250) : new Color(76, 36, 80, 250);
            var alertBg = QudTheme.PanelBgSolid;

            // Painel sólido estilo janela clássica Tibia (sem bordas ASCII Qud)
            for (var r = 0; r < boxH; r++)
            {
                var rowBg = r == 0 || r == boxH - 1 ? headerBg : alertBg;
                surf.Print(boxX, boxY + r, new string(' ', boxW), QudTheme.TextPrimary, rowBg);
            }

            if (isParty && state.PendingPartyInvite is { } pinv)
            {
                var title = $" [CONVITE DE GRUPO] {AsciiUiHelpers.Truncate(pinv.FromPlayerName, 18)} convidou voce! ";
                surf.Print(boxX + 2, boxY + 1, AsciiUiHelpers.Truncate(title, boxW - 4), QudTheme.AccentGold, alertBg);

                DrawOverlayButton(surf, boxX + 4, boxY + 2, "[F5] Aceitar Grupo", QudTheme.AccentEmerald, () =>
                {
                    _network.EnqueueSend(new PartyIntent("accept"));
                }, "Aceitar o convite para entrar no grupo [F5]");

                DrawOverlayButton(surf, boxX + 28, boxY + 2, "[F6] Recusar", QudTheme.AccentCrimson, () =>
                {
                    _network.EnqueueSend(new PartyIntent("decline"));
                }, "Recusar o convite de grupo [F6]");
            }
            else if (state.PendingDuelInvite is { } dinv)
            {
                var title = $" [DESAFIO DE DUELO] {AsciiUiHelpers.Truncate(dinv.FromPlayerName, 18)} desafiou voce! ";
                surf.Print(boxX + 2, boxY + 1, AsciiUiHelpers.Truncate(title, boxW - 4), QudTheme.AccentGold, alertBg);

                DrawOverlayButton(surf, boxX + 4, boxY + 2, "[F5] Aceitar Duelo", QudTheme.AccentMagenta, () =>
                {
                    _network.EnqueueSend(new DuelRequestIntent("accept", dinv.FromPlayerId));
                    _network.ClearPendingDuelInvite();
                    _overlay = ActiveOverlay.None;
                }, "Aceitar duelo consensual sem perda de itens [F5]");

                DrawOverlayButton(surf, boxX + 28, boxY + 2, "[F6] Recusar", QudTheme.AccentCrimson, () =>
                {
                    _network.EnqueueSend(new DuelRequestIntent("decline", dinv.FromPlayerId));
                    _network.ClearPendingDuelInvite();
                }, "Recusar o desafio de duelo [F6]");
            }
        }

        // 4. Menu de Contexto Estilo Tibia ao clicar com BOTÃO DIREITO sobre outro jogador!
        if (isExploring && _playerContextMenu is not null && state.World is { } ctxWorld)
        {
            RenderPlayerContextMenu(surf, state, ctxWorld, _playerContextMenu);
        }
        else if (!isExploring)
        {
            _playerContextMenu = null;
            _playerContextMenuBounds = default;
        }

        surf.IsDirty = true;
        _mapOverlaySurface.IsVisible = true;
    }

    private void RenderPlayerContextMenu(ICellSurface surf, ClientStateSnapshot state, WorldSnapshotMessage world, PlayerContextMenuState menu)
    {
        var liveTarget = world.Players.FirstOrDefault(p => p.Id == menu.TargetPlayerId);
        var targetName = liveTarget?.Name ?? menu.TargetPlayerName;
        var targetLevel = liveTarget?.Level ?? menu.TargetLevel;
        var targetId = menu.TargetPlayerId;
        var inOpenPvp = world.CurrentZoneType == ZoneType.OpenPvp;
        var alreadyInParty = state.Party?.Members.Any(m => m.PlayerId == targetId) == true;
        var canInviteGuild = state.GuildState?.Guild?.Members.Any(m => m.PlayerId == world.Self.Id && m.Role >= GuildRole.Officer) == true;

        var items = new List<(string Label, Color Fg, Action OnClick, string Tooltip)>();

        if (!alreadyInParty)
        {
            items.Add((
                "Convidar p/ Grupo (Party)",
                QudTheme.AccentEmerald,
                () => _network.EnqueueSend(new PartyIntent("invite", targetId)),
                $"Envia convite de Grupo para {targetName}"));
        }

        items.Add((
            "Desafiar Duelo (PvP)",
            QudTheme.AccentAmber,
            () => _network.EnqueueSend(new DuelRequestIntent("challenge", targetId)),
            $"Desafia {targetName} para um Duelo PvP consensual (sem perda de itens)"));

        if (inOpenPvp)
        {
            items.Add((
                "Atacar (PvP Aberto!)",
                QudTheme.AccentCrimson,
                () => _network.EnqueueSend(new PvpAttackIntent(targetId)),
                $"Inicia ataque direto de PvP Aberto contra {targetName}!"));
        }

        items.Add((
            "Propor Troca (Trade)",
            QudTheme.AccentGold,
            () => _network.EnqueueSend(new TradeIntent("request", targetId)),
            $"Abre proposta de Troca Segura em 2 etapas com {targetName}"));

        items.Add((
            "Inspecionar Grimorio",
            QudTheme.AccentCyan,
            () => _network.EnqueueSend(new InspectGrimoireIntent(targetId)),
            $"Abre o Grimorio e Individualidade de {targetName}"));

        if (canInviteGuild)
        {
            items.Add((
                "Convidar p/ Guilda",
                QudTheme.AccentMagenta,
                () => _network.EnqueueSend(new GuildIntent("invite", targetId)),
                $"Convida {targetName} para a sua Guilda"));
        }

        items.Add((
            "Sussurrar (/w)",
            QudTheme.TextPrimary,
            () =>
            {
                _chatMinimized = false;
                _chatInputActive = true;
                _chatBuffer.Clear();
                _chatBuffer.Append($"/w {targetName} ");
            },
            $"Envia mensagem privada (/w {targetName}) no chat"));

        items.Add((
            "Cancelar",
            QudTheme.TextDim,
            () => { },
            "Fecha este menu"));

        const int menuW = 29;
        var menuH = items.Count + 3;
        var mx = Math.Clamp(menu.AnchorCellX, 1, Math.Max(1, ScreenWidth - menuW - 1));
        var my = Math.Clamp(menu.AnchorCellY, 1, Math.Max(1, ScreenHeight - menuH - 1));
        _playerContextMenuBounds = new Rectangle(mx, my, menuW, menuH);

        // Moldura clássica Tibia com fundo sólido de pedra/ardósia e barra superior
        var ctxBg = QudTheme.PanelBgSolid;
        for (var ry = my; ry < my + menuH; ry++)
            surf.Print(mx, ry, new string(' ', menuW), QudTheme.TextPrimary, ctxBg);

        surf.Print(mx, my, new string(' ', menuW), QudTheme.BorderGold, QudTheme.HeaderBg);
        var title = AsciiUiHelpers.Truncate($" {targetName} (Nv.{targetLevel})", menuW - 2);
        surf.Print(mx + 1, my, title, QudTheme.AccentGold, QudTheme.HeaderBg);
        surf.Print(mx, my + menuH - 1, new string(' ', menuW), QudTheme.BorderGold, QudTheme.HeaderBg);

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var rowY = my + 1 + i;
            var hovered = IsMouseInRect(mx + 1, rowY, menuW - 2, 1);
            var rowBg = hovered ? QudTheme.HoverBg : ctxBg;
            var rowFg = hovered ? Color.White : item.Fg;
            var line = (" " + AsciiUiHelpers.Truncate(item.Label, menuW - 4)).PadRight(menuW - 2);
            surf.Print(mx + 1, rowY, line, rowFg, rowBg);

            var capturedClick = item.OnClick;
            _hotspots.Add(new UiHotspot(mx + 1, rowY, menuW - 2, 1, () =>
            {
                _playerContextMenu = null;
                capturedClick();
            }, item.Tooltip));
            if (hovered && !string.IsNullOrWhiteSpace(item.Tooltip))
                _hoverInfoText = item.Tooltip;
        }
    }

    private void DrawOverlayButton(ICellSurface surf, int x, int y, string label, Color fg, Action onClick, string? tooltip = null)
    {
        var safe = AsciiUiHelpers.ToSafeAscii(label);
        var text = $" {safe} ";
        var hovered = IsMouseInRect(x, y, text.Length, 1);
        var bg = hovered ? QudTheme.HoverBg : QudTheme.HeaderBg;
        surf.Print(x, y, text, hovered ? Color.White : fg, bg);
        _hotspots.Add(new UiHotspot(x, y, text.Length, 1, onClick, tooltip));
        if (hovered && !string.IsNullOrWhiteSpace(tooltip))
            _hoverInfoText = tooltip;
    }

    private void RenderLoginScreen()
    {
        // Painel Esquerdo: Conta (Usuario + Senha), Classe (nova conta) e Servidor (x=2..85, w=84, h=34)
        const int ox = 2;
        AsciiUiHelpers.DrawBox(this, ox, 1, 84, 34, "SLOPIA - LOGIN DE CONTA UNICA (QUALQUER CLIENTE)", QudTheme.BorderBright);

        // Brasão limpo estilo Tibia (ZERO banner ASCII de terminal Caves of Qud!)
        AsciiUiHelpers.DrawBox(this, ox + 12, 3, 60, 5, null, QudTheme.BorderGold, QudTheme.VoidBg);
        this.Print(ox + 33, 4, "S L O P I A", QudTheme.AccentGold, Color.Transparent);
        this.Print(ox + 20, 6, "MMORPG Tatico 2.5D  -  36 Classes  -  Mundo Vivo", QudTheme.TextMuted, Color.Transparent);

        var cls = _classes[_selectedClassIndex];

        // Campo 0: Usuario
        AddRowHotspot(ox + 3, 9, 78, () => _loginFieldIndex = 0, "Usuario unico da conta (acessivel de qualquer cliente com sua senha)");
        this.Print(ox + 4, 9, $"{(_loginFieldIndex == 0 ? ">" : " ")} Usuario (Login):", _loginFieldIndex == 0 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(ox + 24, 9, (AsciiUiHelpers.ToSafeAscii(_playerName) + (_loginFieldIndex == 0 ? "_" : "")).PadRight(26), QudTheme.TextPrimary, QudTheme.HeaderBg);
        this.Print(ox + 52, 9, "(min 3 chars | Ctrl+C/V/X)", QudTheme.TextDim, QudTheme.PanelBg);

        // Campo 1: Senha
        AddRowHotspot(ox + 3, 11, 62, () => _loginFieldIndex = 1, "Senha da conta (min 4 chars). Contas novas sao criadas automaticamente!");
        this.Print(ox + 4, 11, $"{(_loginFieldIndex == 1 ? ">" : " ")} Senha:", _loginFieldIndex == 1 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        var passDisplay = _showPassword ? AsciiUiHelpers.ToSafeAscii(_password) : new string('*', _password.Length);
        this.Print(ox + 24, 11, (passDisplay + (_loginFieldIndex == 1 ? "_" : "")).PadRight(32), QudTheme.AccentGold, QudTheme.HeaderBg);
        AddButton(ox + 58, 11, _showPassword ? "Ocultar" : "Ver", QudTheme.AccentCyan, () => _showPassword = !_showPassword, isActive: _showPassword, fixedWidth: 9);

        // Campo 2: Classe Especializada (usada apenas ao criar nova conta!)
        AddRowHotspot(ox + 3, 13, 78, () => _loginFieldIndex = 2);
        this.Print(ox + 4, 13, $"{(_loginFieldIndex == 2 ? ">" : " ")} Classe (nova conta):", _loginFieldIndex == 2 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        AddButton(ox + 26, 13, "<", QudTheme.AccentGold, () =>
        {
            _loginFieldIndex = 2;
            _selectedClassIndex = (_selectedClassIndex - 1 + _classes.Count) % _classes.Count;
        });
        var clsLabel = cls.Id == "random" ? "ALEATORIA (Sorteio!)" : $"{cls.Name} ({cls.PrimaryStatsLabel})";
        this.Print(ox + 30, 13, AsciiUiHelpers.Truncate(clsLabel, 30).PadRight(30), cls.Id == "random" ? QudTheme.AccentMagenta : QudTheme.AccentEmerald, QudTheme.HeaderBg);
        AddButton(ox + 61, 13, ">", QudTheme.AccentGold, () =>
        {
            _loginFieldIndex = 2;
            _selectedClassIndex = (_selectedClassIndex + 1) % _classes.Count;
        });
        AddButton(ox + 65, 13, "Aleatoria", QudTheme.AccentMagenta, () =>
        {
            _loginFieldIndex = 2;
            _selectedClassIndex = 0;
        }, isActive: _selectedClassIndex == 0, tooltip: "Sortear Classe Especializada ao criar conta (sempre diferente da nascenca!)");

        // Descricao & Mecanicas com Word-Wrap completo (sem "...")!
        this.Print(ox + 5, 15, $"Arquetipo ({_selectedClassIndex}/{_classes.Count - 1}): {AsciiUiHelpers.ToSafeAscii(cls.Archetype)} | Recurso: {AsciiUiHelpers.ToSafeAscii(cls.ResourceName)}".PadRight(76)[..76], QudTheme.AccentCyan, QudTheme.PanelBg);
        var loreLines = AsciiUiHelpers.PrintWrapped(this, ox + 5, 16, 76, 2, cls.Lore, QudTheme.TextMuted, QudTheme.PanelBg);
        var mechY = 16 + Math.Max(1, loreLines);
        if (cls.UniqueMechanics is { Count: > 0 })
        {
            for (var m = 0; m < Math.Min(3, cls.UniqueMechanics.Count) && mechY <= 21; m++)
            {
                var used = AsciiUiHelpers.PrintWrapped(this, ox + 5, mechY, 76, 2, $"* {cls.UniqueMechanics[m]}", m == 0 ? QudTheme.AccentGold : QudTheme.AccentEmerald, QudTheme.PanelBg);
                mechY += Math.Max(1, used);
            }
        }
        else if (!string.IsNullOrWhiteSpace(cls.UniqueMechanic))
        {
            AsciiUiHelpers.PrintWrapped(this, ox + 5, mechY, 76, 2, $"Mecanicas: {cls.UniqueMechanic}", QudTheme.AccentGold, QudTheme.PanelBg);
        }

        // Campo 3: Servidor (WS)
        AddRowHotspot(ox + 3, 23, 78, () => _loginFieldIndex = 3, "Endereco do servidor (ex: ws://25.28.84.31:5050/ws ou 25.28.84.31:5050). Ctrl+V cola!");
        this.Print(ox + 4, 23, $"{(_loginFieldIndex == 3 ? ">" : " ")} Servidor (WS):", _loginFieldIndex == 3 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        var urlView = AsciiUiHelpers.ToSafeAscii(_serverUrl) + (_loginFieldIndex == 3 ? "_" : "");
        if (urlView.Length > 52) urlView = urlView[^52..];
        this.Print(ox + 24, 23, urlView.PadRight(54), QudTheme.TextPrimary, QudTheme.HeaderBg);

        // Customização Visual do Personagem (Capa, Cabelo e Tom de Pele para Paperdoll 4-Direcional!)
        var cloakDef = PaperdollPalettes.Cloaks[_selectedCloakIdx];
        var hairDef = PaperdollPalettes.Hairs[_selectedHairIdx];
        var skinDef = PaperdollPalettes.Skins[_selectedSkinIdx];
        this.Print(ox + 4, 24, "Aparencia:", QudTheme.AccentCyan, QudTheme.PanelBg);
        AddButton(ox + 15, 24, $"Capa:{AsciiUiHelpers.Truncate(cloakDef.Name, 8)}", QudTheme.FromHex(cloakDef.Hex, QudTheme.AccentGold), () => _selectedCloakIdx = (_selectedCloakIdx + 1) % PaperdollPalettes.Cloaks.Length, fixedWidth: 16, tooltip: "Clique para alternar a cor da capa/armadura");
        AddButton(ox + 33, 24, $"Cab:{AsciiUiHelpers.Truncate(hairDef.Name, 8)}", QudTheme.FromHex(hairDef.Hex, QudTheme.AccentGold), () => _selectedHairIdx = (_selectedHairIdx + 1) % PaperdollPalettes.Hairs.Length, fixedWidth: 15, tooltip: "Clique para alternar a cor do cabelo");
        AddButton(ox + 50, 24, $"Pele:{AsciiUiHelpers.Truncate(skinDef.Name, 7)}", QudTheme.FromHex(skinDef.Hex, QudTheme.AccentGold), () => _selectedSkinIdx = (_selectedSkinIdx + 1) % PaperdollPalettes.Skins.Length, fixedWidth: 15, tooltip: "Clique para alternar o tom de pele");

        if (_network.IsConnecting)
        {
            AddButton(ox + 22, 26, "Conectando...", QudTheme.AccentAmber, () => { }, fixedWidth: 20);
            AddButton(ox + 44, 26, "[ESC] Cancelar", QudTheme.AccentCrimson, () => _network.Disconnect("Conexao cancelada."), fixedWidth: 16);
        }
        else
        {
            AddButton(ox + 24, 26, ">>> ENTRAR / CRIAR CONTA <<<", QudTheme.AccentEmerald, TriggerLoginConnect, fixedWidth: 32);
        }

        this.Print(ox + 4, 29, "[TAB/Setas] Campos  |  Ctrl+C/V/X  |  [ESC] Opcoes", QudTheme.TextMuted, QudTheme.PanelBg);

        AsciiUiHelpers.PrintWrapped(this, ox + 4, 31, 76, 3, $"Status: {_network.StatusText}", QudTheme.AccentAmber, QudTheme.PanelBg);

        // ===== Painel Direito: LISTA DE SERVIDORES POR ORDEM DE ULTIMA ENTRADA (x=87..125, w=39, h=34) =====
        const int sx = 87;
        AsciiUiHelpers.DrawBox(this, sx, 1, 39, 34, "SERVIDORES (ULTIMA ENTRADA)", QudTheme.BorderGold);
        this.Print(sx + 2, 3, "Clique p/ selecionar servidor:", QudTheme.AccentCyan, QudTheme.PanelBg);
        AsciiUiHelpers.DrawDivider(this, sx + 1, 4, 37);

        var entries = _serverHistory.Entries;
        if (entries.Count == 0)
        {
            this.Print(sx + 2, 6, "Nenhum servidor salvo ainda.", QudTheme.TextDim, QudTheme.PanelBg);
        }
        else
        {
            var rowY = 5;
            for (var i = 0; i < Math.Min(9, entries.Count) && rowY <= 30; i++)
            {
                var entry = entries[i];
                var isCurrent = ServerHistoryStore.NormalizeServerUrl(_serverUrl)
                    .Equals(entry.Url, StringComparison.OrdinalIgnoreCase);

                var hovered = AddRowHotspot(sx + 2, rowY, 31, () =>
                {
                    _serverUrl = entry.Url;
                    if (!string.IsNullOrWhiteSpace(entry.LastUsername))
                        _playerName = entry.LastUsername;
                    _loginFieldIndex = string.IsNullOrWhiteSpace(_password) ? 1 : 3;
                }, $"Conectar em {entry.Url} (ultima conta: {(string.IsNullOrWhiteSpace(entry.LastUsername) ? "nenhuma" : entry.LastUsername)})");

                var bg = hovered ? QudTheme.HoverBg : (isCurrent ? QudTheme.SelectedBg : QudTheme.PanelBg);
                var shortUrl = entry.Url.Replace("ws://", "", StringComparison.OrdinalIgnoreCase).Replace("/ws", "", StringComparison.OrdinalIgnoreCase);
                this.Print(sx + 2, rowY, $"{(isCurrent ? ">" : " ")}{i + 1}. {AsciiUiHelpers.Truncate(shortUrl, 27)}".PadRight(31), isCurrent ? QudTheme.AccentGold : QudTheme.TextPrimary, bg);

                if (entries.Count > 1)
                {
                    var removeUrl = entry.Url;
                    AddButton(sx + 34, rowY, "x", QudTheme.AccentCrimson, () => _serverHistory.Remove(removeUrl), fixedWidth: 3, tooltip: $"Remover {shortUrl} da lista");
                }

                var whenText = entry.LastConnectedUtc > DateTimeOffset.MinValue
                    ? entry.LastConnectedUtc.ToLocalTime().ToString("dd/MM HH:mm")
                    : "Padrao local";
                var userTag = string.IsNullOrWhiteSpace(entry.LastUsername) ? "-" : AsciiUiHelpers.Truncate(entry.LastUsername, 12);
                this.Print(sx + 4, rowY + 1, $"Ult: {whenText} | {userTag}".PadRight(31), QudTheme.TextDim, QudTheme.PanelBg);

                rowY += 3;
            }
        }

        AsciiUiHelpers.DrawDivider(this, sx + 1, 32, 37);
        this.Print(sx + 2, 33, "Ordenado pelo ultimo acesso!", QudTheme.TextDim, QudTheme.PanelBg);
    }

    private void ToggleFullScreenOption()
    {
        _isFullScreen = !_isFullScreen;
        Game.Instance.ToggleFullScreen();
    }

    private void CloseOptionsMenu()
    {
        _loginOptionsOpen = false;
        _battleOptionsOpen = false;
        if (_overlay == ActiveOverlay.Options)
            _overlay = ActiveOverlay.None;
    }

    private bool HandleOptionsKeyboard(Keyboard keyboard, bool isLoggedIn, bool inBattle)
    {
        if (keyboard.IsKeyPressed(Keys.D1) || keyboard.IsKeyPressed(Keys.Enter))
        {
            CloseOptionsMenu();
            return true;
        }
        if (isLoggedIn && (keyboard.IsKeyPressed(Keys.D2) || keyboard.IsKeyPressed(Keys.L)))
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
        if (isLoggedIn && !inBattle && keyboard.IsKeyPressed(Keys.D4))
        {
            _deleteConfirmBuffer.Clear();
            _overlay = ActiveOverlay.DeleteCharacterConfirm;
            return true;
        }
        return true;
    }

    private bool HandleDeleteConfirmKeyboard(Keyboard keyboard)
    {
        if (TryHandleClipboard(keyboard, _deleteConfirmBuffer, 16))
            return true;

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
        _loginOptionsOpen = false;
        _battleOptionsOpen = false;
        _autoBattleEnabled = false;
        _chatInputActive = false;
        _npcTalkInputActive = false;
        _chatBuffer.Clear();
        _npcInputBuffer.Clear();
        _npcDialogHistory.Clear();
        _npcHistoryOwnerId = null;
        _activeSpeechBubbles.Clear();
        _hoverTrackText = null;
        Array.Clear(_unreadByTab);
        _optimisticQueue.Clear();
        _tibiaBattleRenderer.Reset();
        _warmedSkillSheetOwnerId = null;
        _logHistory.Clear();
        _network.Disconnect();
    }

    private void RenderOptionsOverlay(ClientStateSnapshot state, bool isLoggedIn, bool inBattle)
    {
        var ox = isLoggedIn ? OverlayOriginX : 29;
        var pw = isLoggedIn ? OverlayStandardWidth : 70;
        var world = state.World;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, "OPCOES", QudTheme.BorderGold);

        // ===== SEÇÃO 1: VÍDEO & ÁUDIO (TODAS AS OPÇÕES FORA DE GAMEPLAY) =====
        this.Print(ox + 4, 3, "VIDEO & TELA", QudTheme.AccentGold, QudTheme.PanelBg);
        AddButton(
            ox + 4,
            5,
            _isFullScreen ? "Modo de Tela: Tela Cheia  (Trocar p/ Janela)" : "Modo de Tela: Janela      (Trocar p/ Tela Cheia)",
            QudTheme.AccentGold,
            ToggleFullScreenOption,
            isActive: _isFullScreen,
            fixedWidth: 54,
            tooltip: "Alterna entre modo Tela Cheia e modo Janela");

        AsciiUiHelpers.DrawDivider(this, ox + 2, 7, pw - 4);
        this.Print(ox + 4, 8, "AUDIO & VOLUME", QudTheme.AccentCyan, QudTheme.PanelBg);
        AddButton(
            ox + 4,
            10,
            _audio.IsMuted ? "Som Geral: DESLIGADO (Mudo)" : "Som Geral: LIGADO",
            _audio.IsMuted ? QudTheme.TextMuted : QudTheme.AccentEmerald,
            () => _audio.ToggleMute(),
            isActive: !_audio.IsMuted,
            fixedWidth: 36,
            tooltip: "Liga ou desliga todo o audio do jogo");

        var bgmPct = (int)MathF.Round(_audio.BgmVolume * 100);
        var sfxPct = (int)MathF.Round(_audio.SfxVolume * 100);
        this.Print(ox + 4, 12, $"Musica (BGM): {bgmPct,3}%", QudTheme.AccentCyan, QudTheme.PanelBg);
        AddButton(ox + 24, 12, "-", QudTheme.AccentGold, () => _audio.SetBgmVolume(_audio.BgmVolume - 0.10f), fixedWidth: 3, tooltip: "Diminuir volume da musica");
        AsciiUiHelpers.DrawCompactBar(this, ox + 28, 12, 18, bgmPct, 100, QudTheme.AccentCyan, QudTheme.BorderTeal, QudTheme.VoidBg);
        AddButton(ox + 47, 12, "+", QudTheme.AccentGold, () => _audio.SetBgmVolume(_audio.BgmVolume + 0.10f), fixedWidth: 3, tooltip: "Aumentar volume da musica");

        this.Print(ox + 4, 14, $"Efeitos (SFX):{sfxPct,3}%", QudTheme.AccentEmerald, QudTheme.PanelBg);
        AddButton(ox + 24, 14, "-", QudTheme.AccentGold, () => _audio.SetSfxVolume(_audio.SfxVolume - 0.10f), fixedWidth: 3, tooltip: "Diminuir volume dos efeitos sonoros");
        AsciiUiHelpers.DrawCompactBar(this, ox + 28, 14, 18, sfxPct, 100, QudTheme.AccentEmerald, QudTheme.BorderTeal, QudTheme.VoidBg);
        AddButton(ox + 47, 14, "+", QudTheme.AccentGold, () => _audio.SetSfxVolume(_audio.SfxVolume + 0.10f), fixedWidth: 3, tooltip: "Aumentar volume dos efeitos sonoros");

        // ===== SEÇÃO 2: SESSÃO & SISTEMA =====
        AsciiUiHelpers.DrawDivider(this, ox + 2, 16, pw - 4);
        this.Print(ox + 4, 17, "SESSAO & SISTEMA", QudTheme.AccentGold, QudTheme.PanelBg);

        if (isLoggedIn && world is not null)
        {
            this.Print(ox + 4, 19, $"Personagem: {AsciiUiHelpers.ToSafeAscii(world.Self.Name)} (Nv.{world.Self.Level}) | {AsciiUiHelpers.ToSafeAscii(world.Self.BirthClassName)} / {AsciiUiHelpers.ToSafeAscii(world.Self.SpecializedClassName)}", QudTheme.TextPrimary, QudTheme.PanelBg);
            if (world.CombatLockSeconds > 0)
            {
                this.Print(ox + 4, 20, $"[AVISO] Trava PvP ativa ({world.CombatLockSeconds}s): ao sair, o personagem fica no mundo.", QudTheme.AccentCrimson, QudTheme.DangerBg);
            }
        }

        AddButton(ox + 10, 22, isLoggedIn ? "[1] Continuar Jogando" : "[1] Voltar ao Login", QudTheme.AccentEmerald, CloseOptionsMenu, fixedWidth: 44);
        if (isLoggedIn)
        {
            AddButton(ox + 10, 24, "[2] Sair / Trocar de Personagem", QudTheme.AccentGold, LogoutToCharacterSelect, fixedWidth: 44, tooltip: "Voltar a tela inicial para escolher ou criar outro personagem");
        }
        AddButton(ox + 10, isLoggedIn ? 26 : 25, "[3] Fechar Jogo", QudTheme.AccentAmber, () =>
        {
            _network.Disconnect();
            Game.Instance.MonoGameInstance.Exit();
        }, fixedWidth: 44, tooltip: "Encerrar o cliente de Slopia com seguranca");

        if (isLoggedIn && !inBattle)
        {
            AddButton(ox + 10, 28, "[4] Excluir Personagem (Permanente)", QudTheme.AccentCrimson, () =>
            {
                _deleteConfirmBuffer.Clear();
                _overlay = ActiveOverlay.DeleteCharacterConfirm;
            }, fixedWidth: 44, tooltip: "Apaga permanentemente este personagem (pede digitacao de 'excluir')");
        }

        if (isLoggedIn)
            this.Print(ox + 4, 31, "Progresso, inventario, skills e ouro sao salvos automaticamente.", QudTheme.TextMuted, QudTheme.PanelBg);

        AddButton(ox + pw - 16, 33, "[ESC] Voltar", QudTheme.TextMuted, CloseOptionsMenu, fixedWidth: 14);
    }

    private void RenderDeleteConfirmOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        var world = state.World;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, "EXCLUIR PERSONAGEM - ACAO IRREVERSIVEL", QudTheme.BorderCrimson);

        this.Print(ox + 4, 4, "ATENCAO! ESTA ACAO NAO PODE SER DESFEITA!", QudTheme.AccentCrimson, QudTheme.DangerBg);
        if (world is not null)
        {
            this.Print(ox + 4, 7, $"Personagem: {AsciiUiHelpers.ToSafeAscii(world.Self.Name)} (Nv.{world.Self.Level})", QudTheme.AccentGold, QudTheme.PanelBg);
            this.Print(ox + 4, 8, $"Ouro: {world.Gold}g  |  Classes: {AsciiUiHelpers.ToSafeAscii(world.Self.BirthClassName)} / {AsciiUiHelpers.ToSafeAscii(world.Self.SpecializedClassName)}", QudTheme.TextPrimary, QudTheme.PanelBg);
        }

        this.Print(ox + 4, 11, "Todos os equipamentos, inventario, ouro, arvore de habilidades", QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(ox + 4, 12, "e progresso de raides deste personagem serao APAGADOS para sempre.", QudTheme.TextMuted, QudTheme.PanelBg);

        this.Print(ox + 4, 16, "Digite exatamente a palavra  excluir  abaixo para confirmar:", QudTheme.AccentAmber, QudTheme.PanelBg);

        var typed = _deleteConfirmBuffer.ToString();
        var isValid = typed.Trim().Equals("excluir", StringComparison.OrdinalIgnoreCase);

        this.Print(ox + 4, 18, $"> {AsciiUiHelpers.ToSafeAscii(typed)}_".PadRight(56), isValid ? QudTheme.AccentCrimson : QudTheme.TextPrimary, QudTheme.HeaderBg);
        this.Print(ox + 4, 20, isValid ? "Confirmacao valida! Clique no botao vermelho ou aperte [ENTER]." : "Aguardando digitacao exata de 'excluir'...", isValid ? QudTheme.AccentCrimson : QudTheme.TextDim, QudTheme.PanelBg);

        AddButton(ox + 8, 24, "[ENTER] CONFIRMAR EXCLUSAO PERMANENTE", isValid ? QudTheme.AccentCrimson : QudTheme.TextDim, () =>
        {
            if (isValid)
            {
                _network.EnqueueSend(new DeleteCharacterIntent(typed.Trim()));
                _deleteConfirmBuffer.Clear();
                _overlay = ActiveOverlay.None;
            }
        }, isActive: isValid, fixedWidth: 48, tooltip: "Exclui permanentemente o personagem apos digitar 'excluir'");

        AddButton(ox + 20, 28, "[ESC] Cancelar e Voltar", QudTheme.AccentEmerald, () =>
        {
            _deleteConfirmBuffer.Clear();
            _overlay = ActiveOverlay.Options;
        }, fixedWidth: 26);
    }

    private void RenderWorldMap(WelcomeMessage welcome, WorldSnapshotMessage world, InstanceStateMessage? instanceState, bool wideMode)
    {
        var usingInstance = instanceState?.Instance is not null && instanceState.TileRows is not null;
        var usingInfiniteViewport = !usingInstance && world.ViewportTileRows is { Length: > 0 };
        var tileRows = usingInstance
            ? instanceState!.TileRows!
            : (usingInfiniteViewport ? world.ViewportTileRows! : welcome.TileRows);
        var originX = usingInfiniteViewport ? world.ViewportOriginX : 0;
        var originY = usingInfiniteViewport ? world.ViewportOriginY : 0;
        var mapW = usingInstance ? instanceState!.MapWidth : welcome.MapWidth;
        var mapH = usingInstance ? instanceState!.MapHeight : welcome.MapHeight;

        var viewW = wideMode ? TibiaWideCols : TibiaNormalCols;
        var viewH = TibiaViewportRows;
        var boxX = wideMode ? 4 : MainPanelX;
        var boxW = wideMode ? 90 : 66;
        var bannerMaxW = boxW - 4;

        var camX = usingInfiniteViewport
            ? world.Self.X - (viewW / 2)
            : Math.Clamp(world.Self.X - (viewW / 2), 0, Math.Max(0, mapW - viewW));
        var camY = usingInfiniteViewport
            ? world.Self.Y - (viewH / 2)
            : Math.Clamp(world.Self.Y - (viewH / 2), 0, Math.Max(0, mapH - viewH));
        _lastMapCamX = camX;
        _lastMapCamY = camY;
        _lastMapOriginX = originX;
        _lastMapOriginY = originY;
        _lastMapIsInfinite = usingInfiniteViewport;
        _lastMapWidth = mapW;
        _lastMapHeight = mapH;

        var floorTag = world.CurrentZ == 0 ? "" : $" [{TileGlyphs.FormatFloorLabel(world.CurrentZ)}]";
        var title = usingInstance
            ? $"{world.ZoneName} [O=Sair | $=Bau]"
            : $"{world.ZoneName}{floorTag} - {FormatBiomeLabel(world.CurrentBiome)}";
        var borderColor = usingInstance
            ? (instanceState!.Instance!.Kind == InstanceKind.Raid ? QudTheme.BorderCrimson : QudTheme.BorderViolet)
            : (world.CurrentZ < 0 ? QudTheme.BorderViolet : (world.CurrentZ > 0 ? QudTheme.BorderGold : QudTheme.BorderTeal));

        AsciiUiHelpers.DrawBox(this, boxX, 0, boxW, 36, title, borderColor, QudTheme.VoidBg);

        var hasHover = TryGetHoveredMapWorldCoord(out var hoverWx, out var hoverWy);
        if (hasHover)
        {
            _hoverInfoText = InspectMapTileTooltip(hoverWx, hoverWy, world, tileRows, originX, originY);
        }

        _tibiaWorldRenderer.SetViewportFrame(
            world,
            tileRows,
            originX,
            originY,
            viewW,
            viewH,
            isFiniteMap: !usingInfiniteViewport,
            finiteMapWidth: mapW,
            finiteMapHeight: mapH,
            hasHover,
            hoverWx,
            hoverWy);

        // Banner de Evento Mundial ativo (exibido na borda inferior do mapa para não tapar os sprites!)
        if (world.ActiveEvent is not null)
        {
            var ev = world.ActiveEvent;
            var banner = $" ! {ev.Title} ({ev.CenterX},{ev.CenterY}) [{ev.Progress}/{ev.Goal}] {ev.RemainingSeconds}s ! ";
            this.Print(boxX + 2, 35, AsciiUiHelpers.Truncate(banner, bannerMaxW), QudTheme.AccentGold, QudTheme.DangerBg);
        }
    }

    private readonly record struct UnlockedActiveSkillEntry(
        SkillDefinition Skill,
        SkillRarity Rarity,
        int Rank,
        int MaxRank,
        string SourceLabel,
        string ResourceName);

    private string GetClassResourceName(string? classId)
    {
        if (!string.IsNullOrWhiteSpace(classId))
        {
            var match = _classes.FirstOrDefault(c => c.Id.Equals(classId, StringComparison.OrdinalIgnoreCase));
            if (match is not null && !string.IsNullOrWhiteSpace(match.ResourceName))
                return match.ResourceName;
        }
        return "Carga de Classe";
    }

    private List<UnlockedActiveSkillEntry> CollectUnlockedActiveSkills(CharacterSheetMessage sheet)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<UnlockedActiveSkillEntry>();
        var birthRes = GetClassResourceName(sheet.BirthClassId);
        var specRes = GetClassResourceName(sheet.SpecializedClassId);

        foreach (var node in sheet.AvailableTreeNodes)
        {
            if (node.Skill.Kind != SkillKind.Active)
                continue;
            var rank = GetNodeRank(sheet, node.NodeId);
            if (rank <= 0)
                continue;
            if (!seen.Add(node.Skill.Id))
                continue;

            var clsLabel = node.TreeSlot == 0 ? sheet.BirthClassName : sheet.SpecializedClassName;
            var resName = node.TreeSlot == 0 ? birthRes : specRes;
            list.Add(new UnlockedActiveSkillEntry(node.Skill, node.Rarity, rank, node.MaxRank, clsLabel, resName));
        }

        foreach (var item in sheet.Equipped.Values)
        {
            if (item.GrantedSkill is { Kind: SkillKind.Active } eqSkill && seen.Add(eqSkill.Id))
            {
                list.Add(new UnlockedActiveSkillEntry(eqSkill, SkillRarity.Rara, 1, 1, $"Equip: {item.Name}", specRes));
            }
        }

        return list;
    }

    private void RenderInventoryOverlay(CharacterSheetMessage sheet)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        _itemPreviewSurface.Position = new Point(FontSize.X * (ox + pw - 7), FontSize.Y * 27);
        var unlockedActives = CollectUnlockedActiveSkills(sheet);
        var equippedActivesCount = sheet.EquippedActiveSkillIds?.Count ?? 0;

        var boxTitle = _inventoryTab == 0
            ? "INVENTARIO: EQUIPAMENTOS (9 SLOTS) & MOCHILA"
            : $"INVENTARIO: HABILIDADES ATIVAS ({equippedActivesCount}/10 EQUIPADAS)";
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, boxTitle, _inventoryTab == 0 ? QudTheme.BorderGold : QudTheme.BorderViolet);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.Inventory);

        // Sub-abas do Inventário (y = 2)
        AddButton(ox + 2, 2, "[1] Equipamentos & Mochila", QudTheme.AccentGold, () => _inventoryTab = 0,
            isActive: _inventoryTab == 0, fixedWidth: 28, tooltip: "Gerenciar 9 slots de equipamentos e mochila");
        AddButton(ox + 31, 2, $"[2] Habilidades ({equippedActivesCount}/10 | {unlockedActives.Count})", QudTheme.AccentMagenta, () => _inventoryTab = 1,
            isActive: _inventoryTab == 1, fixedWidth: 33, tooltip: "Equipar/desequipar ate 10 habilidades ativas entre todas as desbloqueadas");

        if (_inventoryTab == 1)
        {
            RenderInventorySkillsTab(sheet, ox, unlockedActives);
            return;
        }

        this.Print(ox + 2, 3, _inventoryFocusSlots ? "> SLOTS EQUIPADOS (clique p/ selecionar):" : "  SLOTS EQUIPADOS:", _inventoryFocusSlots ? QudTheme.AccentGold : QudTheme.AccentCyan, QudTheme.PanelBg);
        for (var i = 0; i < 9; i++)
        {
            var idx = i;
            var slot = (EquipmentSlot)idx;
            var label = EquipmentLoadout.GetSlotLabelPtBr(slot);
            var hasItem = sheet.Equipped.TryGetValue(slot, out var item);
            var slotTip = hasItem && item is not null
                ? $"[{item.Rarity}] {item.Name} (Nv.{item.RequiredLevel}) | ATQ+{item.BonusAtk} DEF+{item.BonusDef} MATQ+{item.BonusMatk} MDEF+{item.BonusMdef} | {item.Description}"
                : $"Slot {label}: (vazio)";
            var hovered = AddRowHotspot(ox + 2, 4 + idx, 62, () =>
            {
                _inventoryFocusSlots = true;
                _slotCursor = idx;
            }, slotTip);
            var sel = _inventoryFocusSlots && _slotCursor == idx;
            var marker = sel ? ">" : " ";
            var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
            if (hasItem && item is not null)
            {
                var handTag = item.HandRule == HandRule.TwoHanded ? " [2H]" : "";
                this.Print(ox + 2, 4 + idx, $"{marker} {label,-15}: {AsciiUiHelpers.Truncate(item.Name + handTag, 40)}".PadRight(62), GetRarityColor(item.Rarity), bg);
            }
            else
            {
                this.Print(ox + 2, 4 + idx, $"{marker} {label,-15}: (vazio)".PadRight(62), sel ? QudTheme.AccentGold : QudTheme.TextDim, bg);
            }
        }

        AsciiUiHelpers.DrawDivider(this, ox + 2, 13, 62);
        this.Print(ox + 2, 14, !_inventoryFocusSlots ? $"> MOCHILA ({sheet.Inventory.Count} itens | Ouro: {sheet.Gold}g):" : $"  MOCHILA ({sheet.Inventory.Count} itens | Ouro: {sheet.Gold}g):", !_inventoryFocusSlots ? QudTheme.AccentGold : QudTheme.AccentCyan, QudTheme.PanelBg);

        if (sheet.Inventory.Count == 0)
        {
            this.Print(ox + 4, 16, "Mochila vazia. Derrote monstros ou visite a loja do Aldo!", QudTheme.TextDim, QudTheme.PanelBg);
        }
        else
        {
            _inventoryCursor = Math.Clamp(_inventoryCursor, 0, sheet.Inventory.Count - 1);
            var start = Math.Max(0, _inventoryCursor - 4);
            var visible = Math.Min(10, sheet.Inventory.Count - start);
            for (var i = 0; i < visible; i++)
            {
                var idx = start + i;
                var item = sheet.Inventory[idx];
                var specResName = GetClassResourceName(sheet.SpecializedClassId);
                var skillDetailTip = item.GrantedSkill is not null
                    ? "\n" + SkillMechanicsDescriber.BuildFullSkillTooltip(item.GrantedSkill, specResName)
                    : $" | {item.Description}";
                var fullTip = $"[{item.Rarity}] {item.Name} (Nv.{item.RequiredLevel} | {EquipmentLoadout.GetSlotLabelPtBr(item.Slot)}) | ATQ+{item.BonusAtk} DEF+{item.BonusDef} MATQ+{item.BonusMatk} MDEF+{item.BonusMdef}{skillDetailTip}";
                var hovered = AddRowHotspot(ox + 2, 16 + i, 62, () =>
                {
                    _inventoryFocusSlots = false;
                    _inventoryCursor = idx;
                }, fullTip);
                var selected = !_inventoryFocusSlots && idx == _inventoryCursor;
                var marker = selected ? ">" : " ";
                var slotShort = EquipmentLoadout.GetSlotLabelPtBr(item.Slot);
                var identTag = item.IsIdentified ? "" : " [? IDENTIFICAR]";
                var line = $"{marker} [{item.Rarity}] {item.Name} ({slotShort}){identTag}";
                var itemColor = selected ? QudTheme.AccentGold : (!item.IsIdentified ? QudTheme.AccentMagenta : GetRarityColor(item.Rarity));
                var bg = hovered ? QudTheme.HoverBg : (selected ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(ox + 2, 16 + i, AsciiUiHelpers.Truncate(line, 62).PadRight(62), itemColor, bg);
            }

            var sel = sheet.Inventory[_inventoryCursor];
            _previewItemSprite = sel.Sprite ?? GameSpriteGenerator.GenerateAndVerifyItemSprite(sel);
            _itemPreviewSurface.IsVisible = true;
            AsciiUiHelpers.DrawDivider(this, ox + 2, 26, 62);
            var titleUsed = AsciiUiHelpers.PrintWrapped(this, ox + 2, 27, 55, 2, $"{sel.Name} (Nv.{sel.RequiredLevel}) | ATQ+{sel.BonusAtk} DEF+{sel.BonusDef} MATQ+{sel.BonusMatk} MDEF+{sel.BonusMdef}", GetRarityColor(sel.Rarity), QudTheme.PanelBg);
            var st = sel.BonusStats;
            var detY = 27 + Math.Max(1, titleUsed);
            this.Print(ox + 2, detY, $"Atributos: FOR+{st.Str} VIT+{st.Vit} MAG+{st.Mag} ESP+{st.Spr} DES+{st.Dex} SOR+{st.Lck}", QudTheme.TextPrimary, QudTheme.PanelBg);
            detY++;
            var maxDetailLines = Math.Max(1, 33 - detY);
            if (!sel.IsIdentified)
                AsciiUiHelpers.PrintWrapped(this, ox + 2, detY, 55, maxDetailLines, "Item selado! Clique em [Identificar IA] para revelar poder!", QudTheme.AccentMagenta, QudTheme.PanelBg);
            else if (sel.ProtectsEquipmentOnPvpDeath)
                AsciiUiHelpers.PrintWrapped(this, ox + 2, detY, 55, maxDetailLines, "[AMULETO DE PROTECAO] Salva TODOS equipamentos ao morrer em PvP!", QudTheme.AccentGold, QudTheme.PanelBg);
            else if (sel.IsConsumable)
                AsciiUiHelpers.PrintWrapped(this, ox + 2, detY, 55, maxDetailLines, $"[CONSUMIVEL] Restaura +{sel.RestoreHp} Vida / +{sel.RestoreMp} Mana. {sel.Description}", QudTheme.AccentEmerald, QudTheme.PanelBg);
            else if (sel.GrantedSkill is not null)
            {
                var specResName = GetClassResourceName(sheet.SpecializedClassId);
                var effTxt = sel.GrantedSkill.Effects.Count > 0
                    ? string.Join(" | ", sel.GrantedSkill.Effects.Select(e => SkillMechanicsDescriber.FormatEffectLine(e, specResName)))
                    : sel.GrantedSkill.Description;
                AsciiUiHelpers.PrintWrapped(this, ox + 2, detY, 55, maxDetailLines, $"Habilidade [{sel.GrantedSkill.Name}]: {effTxt}", QudTheme.AccentCyan, QudTheme.PanelBg);
            }
            else if (!string.IsNullOrWhiteSpace(sel.Description))
                AsciiUiHelpers.PrintWrapped(this, ox + 2, detY, 55, maxDetailLines, sel.Description, QudTheme.TextMuted, QudTheme.PanelBg);
        }

        if (_inventoryFocusSlots && sheet.Equipped.TryGetValue((EquipmentSlot)_slotCursor, out var equippedPreview) && equippedPreview is not null)
        {
            _previewItemSprite = equippedPreview.Sprite ?? GameSpriteGenerator.GenerateAndVerifyItemSprite(equippedPreview);
            _itemPreviewSurface.IsVisible = true;
        }

        // Botões clicáveis de inventário
        if (!_inventoryFocusSlots && sheet.Inventory.Count > 0)
        {
            var sel = sheet.Inventory[Math.Clamp(_inventoryCursor, 0, sheet.Inventory.Count - 1)];
            AddButton(ox + 2, 33, sel.IsConsumable ? "[ENTER] Usar" : "[ENTER] Equipar", QudTheme.AccentEmerald, () =>
            {
                if (sel.IsConsumable) _network.EnqueueSend(new UseItemIntent(sel.Id));
                else _network.EnqueueSend(new EquipItemIntent(sel.Id));
            });

            if (!sel.IsIdentified)
            {
                AddButton(ox + 21, 33, "[R] Identificar IA", QudTheme.AccentMagenta, () =>
                    _network.EnqueueSend(new IdentifyItemIntent(sel.Id)));
            }
        }
        else if (_inventoryFocusSlots)
        {
            var curSlot = (EquipmentSlot)_slotCursor;
            AddButton(ox + 2, 33, "[U] Desequipar Slot", QudTheme.AccentAmber, () =>
                _network.EnqueueSend(new UnequipSlotIntent(curSlot)));
        }

        AddButton(ox + 52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderInventorySkillsTab(CharacterSheetMessage sheet, int ox, List<UnlockedActiveSkillEntry> unlockedActives)
    {
        var equippedIds = sheet.EquippedActiveSkillIds ?? [];
        var byId = unlockedActives.ToDictionary(x => x.Skill.Id, StringComparer.OrdinalIgnoreCase);

        // ===== SECAO SUPERIOR: ATÉ 10 HABILIDADES ATIVAS EQUIPADAS NO PERSONAGEM (y = 3..14) =====
        var eqHeader = _invSkillFocusEquipped
            ? $"> ATIVAS EQUIPADAS NO PERSONAGEM ({equippedIds.Count}/10 | Clique p/ remover):"
            : $"  ATIVAS EQUIPADAS NO PERSONAGEM ({equippedIds.Count}/10 | Clique p/ remover):";
        this.Print(ox + 2, 3, AsciiUiHelpers.Truncate(eqHeader, 62), _invSkillFocusEquipped ? QudTheme.AccentGold : QudTheme.AccentCyan, QudTheme.PanelBg);

        for (var i = 0; i < 10; i++)
        {
            var idx = i;
            var y = 4 + idx;
            if (idx < equippedIds.Count)
            {
                var skillId = equippedIds[idx];
                var hasEntry = byId.TryGetValue(skillId, out var entry);
                var name = hasEntry ? entry.Skill.Name : skillId;
                var mp = hasEntry ? entry.Skill.MpCost : 0;
                var rarityCol = hasEntry ? GetSkillRarityColor(entry.Rarity) : QudTheme.AccentCyan;
                var tip = hasEntry
                    ? SkillMechanicsDescriber.BuildFullSkillTooltip(
                        SkillRankScaler.ScaleForRank(entry.Skill, entry.Rank),
                        entry.ResourceName,
                        entry.Rarity,
                        entry.Rank,
                        entry.MaxRank,
                        footerHint: $"Equipada no slot #{idx + 1} (clique para desequipar)")
                    : $"Skill equipada #{idx + 1} (clique para desequipar)";

                var hovered = AddRowHotspot(ox + 2, y, 62, () =>
                {
                    _invSkillFocusEquipped = true;
                    _invEquippedSkillCursor = idx;
                    _network.EnqueueSend(new ToggleEquipSkillIntent(skillId));
                }, tip);

                var sel = _invSkillFocusEquipped && _invEquippedSkillCursor == idx;
                var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
                var keyTag = idx < 6 ? $"[{4 + idx}]" : $"#{idx + 1:00}";
                var line = $"{(sel ? ">" : " ")}{keyTag} {AsciiUiHelpers.Truncate(name, 34),-34} ({mp,2}M) [Remover]";
                this.Print(ox + 2, y, AsciiUiHelpers.Truncate(line, 62).PadRight(62), hovered ? QudTheme.AccentCrimson : rarityCol, bg);
            }
            else
            {
                this.Print(ox + 2, y, $"  #{idx + 1:00} (slot de habilidade livre)".PadRight(62), QudTheme.TextDim, QudTheme.PanelBg);
            }
        }

        AsciiUiHelpers.DrawDivider(this, ox + 2, 14, 62);

        // ===== SECAO INFERIOR: TODAS AS HABILIDADES ATIVAS DESBLOQUEADAS (ILIMITADAS!) (y = 15..25) =====
        var libHeader = !_invSkillFocusEquipped
            ? $"> HABILIDADES ATIVAS DESBLOQUEADAS ({unlockedActives.Count} | Sem limite!):"
            : $"  HABILIDADES ATIVAS DESBLOQUEADAS ({unlockedActives.Count} | Sem limite!):";
        this.Print(ox + 2, 15, AsciiUiHelpers.Truncate(libHeader, 62), !_invSkillFocusEquipped ? QudTheme.AccentGold : QudTheme.AccentMagenta, QudTheme.PanelBg);

        UnlockedActiveSkillEntry? detailEntry = null;
        if (unlockedActives.Count == 0)
        {
            this.Print(ox + 4, 17, "Nenhuma habilidade ativa desbloqueada ainda.", QudTheme.TextDim, QudTheme.PanelBg);
            this.Print(ox + 4, 18, "Abra a Arvore [K] para desbloquear quantas ativas quiser!", QudTheme.AccentCyan, QudTheme.PanelBg);
        }
        else
        {
            _invLibrarySkillCursor = Math.Clamp(_invLibrarySkillCursor, 0, unlockedActives.Count - 1);
            const int visibleRows = 9;
            var start = Math.Clamp(_invLibrarySkillCursor - (visibleRows / 2), 0, Math.Max(0, unlockedActives.Count - visibleRows));
            var count = Math.Min(visibleRows, unlockedActives.Count - start);

            for (var i = 0; i < count; i++)
            {
                var idx = start + i;
                var item = unlockedActives[idx];
                var equipped = IsSkillEquipped(sheet, item.Skill.Id);
                var tip = SkillMechanicsDescriber.BuildFullSkillTooltip(
                    SkillRankScaler.ScaleForRank(item.Skill, item.Rank),
                    item.ResourceName,
                    item.Rarity,
                    item.Rank,
                    item.MaxRank,
                    footerHint: $"Origem: {item.SourceLabel} (clique para {(equipped ? "desequipar" : "equipar")})");

                var hovered = AddRowHotspot(ox + 2, 16 + i, 62, () =>
                {
                    _invSkillFocusEquipped = false;
                    _invLibrarySkillCursor = idx;
                    _network.EnqueueSend(new ToggleEquipSkillIntent(item.Skill.Id));
                }, tip);

                var sel = !_invSkillFocusEquipped && idx == _invLibrarySkillCursor;
                var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
                var eqTag = equipped ? "[EQ] " : "[  ] ";
                var line = $"{(sel ? ">" : " ")}{eqTag}{AsciiUiHelpers.Truncate(item.Skill.Name, 30),-30} {item.Skill.MpCost,2}M Nv.{item.Rank}/{item.MaxRank}";
                var fg = equipped ? QudTheme.AccentEmerald : GetSkillRarityColor(item.Rarity);
                this.Print(ox + 2, 16 + i, AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : fg, bg);
            }

            if (unlockedActives.Count > visibleRows)
            {
                var scrollInfo = $"({start + 1}-{start + count}/{unlockedActives.Count})";
                this.Print(ox + 64 - scrollInfo.Length, 15, scrollInfo, QudTheme.TextDim, QudTheme.PanelBg);
            }

            if (_invSkillFocusEquipped && equippedIds.Count > 0)
            {
                var eqId = equippedIds[Math.Clamp(_invEquippedSkillCursor, 0, equippedIds.Count - 1)];
                if (byId.TryGetValue(eqId, out var eqDetail))
                    detailEntry = eqDetail;
            }
            detailEntry ??= unlockedActives[_invLibrarySkillCursor];
        }

        // ===== DETALHES COMPLETOS DA HABILIDADE SELECIONADA (y = 26..32) =====
        AsciiUiHelpers.DrawDivider(this, ox + 2, 26, 62);
        if (detailEntry is { } det)
        {
            var isEq = IsSkillEquipped(sheet, det.Skill.Id);
            var statusLabel = isEq ? "EQUIPADA" : "NAO EQUIPADA";
            var scaledDet = SkillRankScaler.ScaleForRank(det.Skill, det.Rank);
            var detTooltip = SkillMechanicsDescriber.BuildFullSkillTooltip(
                scaledDet,
                det.ResourceName,
                det.Rarity,
                det.Rank,
                det.MaxRank,
                footerHint: $"Origem: {det.SourceLabel}");
            if (IsMouseInRect(ox + 2, 27, 62, 6))
            {
                _hoverInfoText = detTooltip;
            }

            this.Print(ox + 2, 27, AsciiUiHelpers.Truncate($"{det.Skill.Name} [{statusLabel}] | {det.Skill.MpCost}M | {PtBrLabels.FormatTarget(det.Skill.Target)} | {PtBrLabels.FormatElement(det.Skill.Element)}", 62),
                isEq ? QudTheme.AccentEmerald : GetSkillRarityColor(det.Rarity), QudTheme.PanelBg);

            var dy = 28;
            var effSummary = scaledDet.Effects.Count > 0
                ? string.Join(" | ", scaledDet.Effects.Select(e => SkillMechanicsDescriber.FormatEffectLine(e, det.ResourceName)))
                : det.Skill.Description;
            dy += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, ox + 2, dy, 62, 2, $"Efeitos: {effSummary}", QudTheme.AccentCyan, QudTheme.PanelBg));

            var mechs = SkillMechanicsDescriber.GetMechanicExplanations(scaledDet, det.ResourceName);
            if (mechs.Count > 0 && dy <= 32)
            {
                dy += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, ox + 2, dy, 62, Math.Max(1, 33 - dy), $"Mecanica: {mechs[0]}", QudTheme.TextMuted, QudTheme.PanelBg));
            }
            else if (dy <= 32)
            {
                AsciiUiHelpers.PrintWrapped(this, ox + 2, dy, 62, Math.Max(1, 33 - dy), det.Skill.Description, QudTheme.TextPrimary, QudTheme.PanelBg);
            }

            AddButton(ox + 2, 33, isEq ? "[ENTER] Desequipar" : "[ENTER] Equipar (max 10)",
                isEq ? QudTheme.AccentAmber : QudTheme.AccentEmerald,
                () => _network.EnqueueSend(new ToggleEquipSkillIntent(det.Skill.Id)),
                fixedWidth: 26);
        }

        AddButton(ox + 30, 33, "[K] Abrir Arvore", QudTheme.AccentMagenta, () => _overlay = ActiveOverlay.SkillTree, fixedWidth: 18);
        AddButton(ox + 52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderCharacterOverlay(CharacterSheetMessage sheet)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, "FICHA DE PERSONAGEM & ATRIBUTOS", QudTheme.BorderBright);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.Character);

        this.Print(ox + 2, 3, $"{AsciiUiHelpers.ToSafeAscii(sheet.Name)} | Nivel {sheet.Level} | XP: {sheet.Xp}/{sheet.XpToNextLevel} | {sheet.Gold}g", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(ox + 2, 5, $"Classe de Nascenca (Aleatoria):  {AsciiUiHelpers.ToSafeAscii(sheet.BirthClassName)}", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(ox + 2, 6, $"Classe Especializada (Escolha):  {AsciiUiHelpers.ToSafeAscii(sheet.SpecializedClassName)}", QudTheme.AccentEmerald, QudTheme.PanelBg);
        this.Print(ox + 2, 7, "Sinergia: CLASSE DUPLA (Duas Arvores Complementares)", QudTheme.AccentMagenta, QudTheme.PanelBg);

        AsciiUiHelpers.DrawDivider(this, ox + 2, 8, 62);
        this.Print(ox + 2, 9, $"PONTOS DE ATRIBUTO DISPONIVEIS: {sheet.UnspentStatPoints}", sheet.UnspentStatPoints > 0 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);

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
            this.Print(ox + 2, 11 + i, $"{r.Label}: Base {r.BaseVal,3} | Total {r.TotalVal,3}", QudTheme.TextPrimary, QudTheme.PanelBg);
            AddButton(ox + 48, 11 + i, "+1", sheet.UnspentStatPoints > 0 ? QudTheme.AccentEmerald : QudTheme.TextDim, () =>
                _network.EnqueueSend(new AllocateStatIntent(r.Kind)), tooltip: $"Alocar +1 ponto em {PtBrLabels.FormatStatFull(r.Kind)}");
        }

        var d = sheet.Derived;
        AsciiUiHelpers.DrawDivider(this, ox + 2, 19, 62);
        this.Print(ox + 2, 20, "ATRIBUTOS DERIVADOS (COM EQUIPAMENTOS):", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(ox + 2, 22, $"Vida Max: {d.MaxHp,5}     Mana Max: {d.MaxMp,5}", QudTheme.AccentEmerald, QudTheme.PanelBg);
        this.Print(ox + 2, 23, $"ATQ     : {d.Atk,5}     DEF     : {d.Def,5}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(ox + 2, 24, $"MATQ    : {d.Matk,5}     MDEF    : {d.Mdef,5}", QudTheme.TextPrimary, QudTheme.PanelBg);
        this.Print(ox + 2, 25, $"CRIT%   : {d.CritChance * 100,4:F1}%    ESQ%    : {d.EvadeChance * 100,4:F1}%", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(ox + 2, 26, $"BTA/t   : {d.AtbRatePerTick,5:F1} (a 20 Hz)", QudTheme.AccentCobalt, QudTheme.PanelBg);

        if (sheet.CapturedCompanions is { Count: > 0 } roster)
        {
            AsciiUiHelpers.DrawDivider(this, ox + 2, 27, 62);
            var hasShadow = roster.Any(c => c.Mode == CaptureMode.Shadow);
            var title = hasShadow
                ? $"EXERCITO SOMBRIO / EQUIPE CAPTURADA ({roster.Count}/6):"
                : $"EQUIPE DE BESTAS CAPTURADAS ({roster.Count}/6):";
            this.Print(ox + 2, 28, title, QudTheme.AccentMagenta, QudTheme.PanelBg);
            for (var i = 0; i < Math.Min(3, roster.Count); i++)
            {
                var c = roster[i];
                var tag = c.Mode == CaptureMode.Shadow ? "Sombra" : "Besta";
                var line = $"[{i + 1}] {AsciiUiHelpers.ToSafeAscii(c.Name)} (Nv.{c.Level} | {tag} | {PtBrLabels.FormatElement(c.Element)})";
                this.Print(ox + 2, 29 + i, AsciiUiHelpers.Truncate(line, 62), QudTheme.AccentEmerald, QudTheme.PanelBg);
            }
        }

        AddButton(ox + 2, 33, "[I] Inventario", QudTheme.AccentGold, () => _overlay = ActiveOverlay.Inventory);
        AddButton(ox + 20, 33, "[K] Habilidades", QudTheme.AccentMagenta, () => _overlay = ActiveOverlay.SkillTree);
        AddButton(ox + 52, 33, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
    }

    private void RenderBattleArena(string selfId, BattleSnapshotDto battle, BiomeType biome, bool wideBattle)
    {
        var ox = wideBattle ? 4 : MainPanelX;
        var boxW = wideBattle ? 90 : 66;
        var innerW = boxW - 4;
        var stageColsUi = wideBattle ? WideViewportWidth : ViewportWidth;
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
        AsciiUiHelpers.DrawBox(this, ox, 0, boxW, 36, battleTitle, borderCol);

        // Linha 1: Cabeçalho de Chefe/Fase, Domínio Ativo ou Recurso de Classe
        if (battle.BossState is not null)
        {
            var bs = battle.BossState;
            var aggro = string.IsNullOrWhiteSpace(bs.TopThreatTargetName) ? "-" : bs.TopThreatTargetName;
            this.Print(ox + 2, 1, AsciiUiHelpers.Truncate($"FASE {bs.CurrentPhase}/{bs.TotalPhases}: {bs.PhaseName}  |  AMEACA: {aggro}", innerW).PadRight(innerW), QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else if (battle.ActiveDomain is { RemainingTurns: > 0 } dom)
        {
            var rulePt = AsciiUiHelpers.ToSafeAscii(PtBrLabels.FormatDomainRule(dom.Rule));
            this.Print(ox + 2, 1, AsciiUiHelpers.Truncate($"[DOMINIO] {dom.Name} ({dom.RemainingTurns}t) | {rulePt}", innerW).PadRight(innerW), QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else if (selfCombatant is not null)
        {
            var sbHud = new StringBuilder();
            if (selfCombatant.ClassMechanicsHud is { Count: > 0 } classHuds)
            {
                foreach (var ch in classHuds.Take(2))
                {
                    if (sbHud.Length > 0) sbHud.Append(" | ");
                    var modePart = string.IsNullOrWhiteSpace(ch.ModeLabel) ? "" : $"[{AsciiUiHelpers.Truncate(ch.ModeLabel, 6)}]";
                    sbHud.Append($"{AsciiUiHelpers.Truncate(ch.ResourceName, 8)}:{ch.ResourceValue}/{ch.MaxResource}{modePart}");
                }
            }
            else
            {
                sbHud.Append($"{AsciiUiHelpers.Truncate(selfCombatant.ResourceName, 14)}:{selfCombatant.ClassCharges}/{selfCombatant.MaxClassCharges}");
            }

            if (selfCombatant.InnateHud is { } innHud)
            {
                sbHud.Append($" | *{AsciiUiHelpers.Truncate(innHud.Name, 11)} {innHud.Stacks}/{innHud.MaxStacks}");
            }
            if (selfCombatant.ActiveBuildVows is { Count: > 0 } bv)
            {
                sbHud.Append($" V{bv.Count}");
            }

            var hudTipBuilder = new StringBuilder();
            if (selfCombatant.ClassMechanicsHud is { Count: > 0 })
            {
                foreach (var ch in selfCombatant.ClassMechanicsHud)
                    hudTipBuilder.AppendLine($"{ch.ClassId}: {ch.ResourceName} {ch.ResourceValue}/{ch.MaxResource} ({ch.StatusSummary})");
            }
            if (selfCombatant.InnateHud is { } ih)
            {
                hudTipBuilder.AppendLine($"Individualidade: {ih.Name} (Estagio Nv.{ih.AwakeningStage}) | {ih.ResourceName} {ih.Stacks}/{ih.MaxStacks}");
                if (ih.PhenomenonTags.Count > 0)
                    hudTipBuilder.AppendLine($"Fenomenos: {string.Join(", ", ih.PhenomenonTags)}");
            }
            if (selfCombatant.ActiveBuildVows is { Count: > 0 } bvs)
                hudTipBuilder.AppendLine($"Votos Ativos: {string.Join(", ", bvs)}");

            AddRowHotspot(ox + 2, 1, innerW, () => { }, hudTipBuilder.ToString().Trim());
            this.Print(ox + 2, 1, AsciiUiHelpers.Truncate(sbHud.ToString(), innerW).PadRight(innerW), QudTheme.AccentCyan, QudTheme.PanelBg);
        }
        else
        {
            this.Print(ox + 2, 1, "ALIADOS (ESQ) vs INIMIGOS (DIR) - Clique no inimigo para mirar!".PadRight(innerW), QudTheme.TextMuted, QudTheme.PanelBg);
        }

        var enemies = battle.Combatants.Where(c => c.Side == enemySide).ToList();
        var livingEnemies = enemies.Where(c => c.IsAlive).ToList();
        var selectedId = livingEnemies.Count > 0 ? livingEnemies[_selectedEnemyIndex % livingEnemies.Count].Id : null;

        // ===== PALCO ANIMADO DE COMBATE (Rows 2..12) =====
        Point? hoveredStageCell = null;
        if (_mouseOnScreen && _mouseCell.X >= ox + 1 && _mouseCell.X <= ox + stageColsUi && _mouseCell.Y >= 2 && _mouseCell.Y < 2 + BattleStageAnimator.StageRows)
        {
            var normX = ((_mouseCell.X - (ox + 1)) + 0.5) / stageColsUi;
            var logicalX = Math.Clamp((int)Math.Floor(normX * BattleStageAnimator.StageCols), 0, BattleStageAnimator.StageCols - 1);
            hoveredStageCell = new Point(logicalX, _mouseCell.Y - 2);
        }

        var activePopupSurface = wideBattle ? _combatPopupSurfaceWide.Surface : _combatPopupSurface.Surface;
        var (_, stageHoveredEnemy) = _tibiaBattleRenderer.PrepareFrameAndPopups(
            activePopupSurface,
            battle,
            selfId,
            selectedId,
            biome,
            hoveredStageCell);
        _hoveredStageEnemyId = stageHoveredEnemy;

        // Linha 13: Barra piscante de Telegraph ou divisória
        if (battle.ActiveTelegraph is not null)
        {
            var tele = battle.ActiveTelegraph;
            var pct = (int)Math.Round(100.0 * tele.ChargeTicks / Math.Max(1, tele.MaxChargeTicks));
            var pulse = ((int)(_elapsedSeconds * 6)) % 2 == 0;
            var intHint = tele.Interruptible ? " -> [0] INTERROMPER!" : " -> DEFENDA!";
            var teleText = $"[CONJURANDO: {tele.SkillName} {pct}%]{intHint}";
            this.Print(ox + 2, 13, AsciiUiHelpers.Truncate(teleText.PadRight(innerW), innerW), pulse ? QudTheme.AccentGold : QudTheme.TextPrimary, QudTheme.DangerBg);
        }
        else
        {
            AsciiUiHelpers.DrawDivider(this, ox + 2, 13, innerW);
        }

        // ===== PAINEL COMPACTO DE STATUS COM BARRINHA PROGRESSIVA DE BTA (Rows 14..17) =====
        var allies = battle.Combatants.Where(c => c.Side == selfSide).ToList();
        var allyHotspotW = wideBattle ? 42 : 30;
        var allyNameMax = wideBattle ? 14 : 8;
        var allyBarOffset = wideBattle ? 28 : 20;
        var allyBarW = wideBattle ? 10 : 7;
        var allyTagOffset = wideBattle ? 41 : 30;

        for (var i = 0; i < Math.Min(4, allies.Count); i++)
        {
            var a = allies[i];
            var isSelf = a.Id == selfId;
            var statusTag = a.HasCounterStance
                ? "CT"
                : (a.IsDefending
                    ? "DF"
                    : (!string.IsNullOrWhiteSpace(a.ActiveFormName)
                        ? "FM"
                        : (a.ShieldHp > 0 ? "ES" : (a.IsSummon ? "IN" : (a.ClassCharges > 0 ? $"C{a.ClassCharges}" : "")))));
            var statusListText = a.ActiveStatuses.Count > 0
                ? "\nStatus: " + string.Join("; ", a.ActiveStatuses.Select(SkillMechanicsDescriber.ExplainStatus))
                : "";
            var allyTip = $"{a.Name} | Vida: {a.Hp}/{a.MaxHp} | Mana: {a.Mp}/{a.MaxMp} | Escudo: {a.ShieldHp} | {a.ResourceName}: {a.ClassCharges}/{a.MaxClassCharges}{statusListText}";
            AddRowHotspot(ox + 2, 14 + i, allyHotspotW, () => { }, allyTip);

            var nameHp = wideBattle
                ? $"{(isSelf ? "*" : " ")}{AsciiUiHelpers.Truncate(a.Name, allyNameMax),-14} {a.Hp,4}/{a.MaxHp,-4}"
                : $"{(isSelf ? "*" : " ")}{AsciiUiHelpers.Truncate(a.Name, allyNameMax),-8} {a.Hp,3}/{a.MaxHp,-3}";
            this.Print(ox + 2, 14 + i, nameHp, !a.IsAlive ? QudTheme.TextDim : (isSelf ? QudTheme.AccentGold : QudTheme.AccentCyan), QudTheme.PanelBg);

            var atbReady = a.Atb >= a.AtbMax;
            var atbCol = !a.IsAlive ? QudTheme.TextDim : (atbReady ? QudTheme.AccentGold : QudTheme.AccentCobalt);
            AsciiUiHelpers.DrawCompactBar(this, ox + allyBarOffset, 14 + i, allyBarW, a.Atb, Math.Max(1, a.AtbMax), atbCol, QudTheme.BorderTeal, QudTheme.PanelBg);
            if (!string.IsNullOrEmpty(statusTag))
                this.Print(ox + allyTagOffset, 14 + i, statusTag[..Math.Min(2, statusTag.Length)], QudTheme.AccentEmerald, QudTheme.PanelBg);
        }

        var enemyColOffset = wideBattle ? 45 : 33;
        var enemyHotspotW = wideBattle ? 43 : 31;
        var enemyNameMax = wideBattle ? 16 : 9;
        var enemyLabelPad = wideBattle ? 29 : 22;
        var enemyBarOffset = wideBattle ? 75 : 55;
        var enemyBarW = wideBattle ? 10 : 7;

        for (var i = 0; i < Math.Min(4, enemies.Count); i++)
        {
            var e = enemies[i];
            var livingIdx = livingEnemies.FindIndex(x => x.Id == e.Id);
            var enemyStatusText = e.ActiveStatuses.Count > 0
                ? "\nStatus: " + string.Join("; ", e.ActiveStatuses.Select(SkillMechanicsDescriber.ExplainStatus))
                : "";
            var enemyInnateText = e.InnateHud is not null
                ? (e.InnateHud.IsHiddenInPvp
                    ? "\nIndividualidade: ??? (Oculta ate acionar gatilhos no PvP!)"
                    : $"\nIndividualidade: {e.InnateHud.Name} ({e.InnateHud.ResourceName} {e.InnateHud.Stacks}/{e.InnateHud.MaxStacks})")
                : "";
            var enemyTip = $"Mirar em {e.Name} (Nv.{e.Level}) | Vida: {e.Hp}/{e.MaxHp}{(e.IsMarked ? " | MARCADO (+dano recebido e +12% Crit)!" : "")}{enemyInnateText}{enemyStatusText}";
            var hovered = livingIdx >= 0 && AddRowHotspot(ox + enemyColOffset, 14 + i, enemyHotspotW, () => _selectedEnemyIndex = livingIdx, enemyTip);
            var isSel = e.Id == selectedId;
            var markTag = e.IsMarked ? "!" : (e.InnateHud is { IsHiddenInPvp: true } ? "?" : "");
            var bg = hovered ? QudTheme.HoverBg : (isSel ? QudTheme.SelectedBg : QudTheme.PanelBg);
            var label = wideBattle
                ? $"{(isSel ? ">" : " ")}{markTag}{AsciiUiHelpers.Truncate(e.Name, enemyNameMax),-16} {e.Hp,4}/{e.MaxHp,-4}"
                : $"{(isSel ? ">" : " ")}{markTag}{AsciiUiHelpers.Truncate(e.Name, enemyNameMax),-9} {e.Hp,4}/{e.MaxHp,-4}";
            this.Print(ox + enemyColOffset, 14 + i, AsciiUiHelpers.Truncate(label, enemyLabelPad).PadRight(enemyLabelPad), !e.IsAlive ? QudTheme.TextDim : (isSel ? QudTheme.AccentGold : QudTheme.AccentAmber), bg);

            var atbReady = e.Atb >= e.AtbMax;
            var eAtbCol = !e.IsAlive ? QudTheme.TextDim : (atbReady ? QudTheme.AccentCrimson : QudTheme.AccentAmber);
            AsciiUiHelpers.DrawCompactBar(this, ox + enemyBarOffset, 14 + i, enemyBarW, e.Atb, Math.Max(1, e.AtbMax), eAtbCol, QudTheme.BorderTeal, bg);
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

        AsciiUiHelpers.DrawDivider(this, ox + 2, 18, innerW);
        this.Print(ox + 2, 19, $"FILA [{displayQueue.Count}/{BtaEngine.MaxQueuedActions}]:", displayQueue.Count > 0 ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);

        var cardTextW = wideBattle ? 18 : 10;
        var cardStride = wideBattle ? 21 : 13;
        for (var q = 0; q < BtaEngine.MaxQueuedActions; q++)
        {
            var hasItem = q < displayQueue.Count;
            var lbl = hasItem
                ? $"{q + 1}:{AsciiUiHelpers.Truncate(displayQueue[q].Label ?? FormatActionPtBr(displayQueue[q].Action), cardTextW - 2)}"
                : $"{q + 1}:(vazio)";
            var cardX = ox + 14 + (q * cardStride);
            var cardFg = hasItem ? (q == 0 ? QudTheme.AccentGold : QudTheme.AccentCyan) : QudTheme.TextDim;
            var cardBg = hasItem ? QudTheme.SelectedBg : QudTheme.HeaderBg;
            this.Print(cardX, 19, $"[{AsciiUiHelpers.Truncate(lbl, cardTextW).PadRight(cardTextW)}]", cardFg, cardBg);
        }

        AddButton(ox + (wideBattle ? 78 : 54), 19, "Limpar", QudTheme.AccentCrimson, () =>
            EnqueueBattleAction(battle.BattleId, BattleActionType.None, null, clearQueue: true),
            tooltip: "Limpar todas as acoes da fila [Backspace]");

        // ===== BARRA DE COMANDOS CLICÁVEIS + AUTO-BTA + ATÉ 10 HABILIDADES ATIVAS EQUIPADAS (Rows 21..29) =====
        AsciiUiHelpers.DrawBox(this, ox + 2, 21, innerW, 9, "COMANDOS BTA & HABILIDADES EQUIPADAS (MAX 10 | FILA 3)", QudTheme.BorderGold);

        if (wideBattle)
        {
            AddButton(ox + 4, 22, "[1]Atacar", QudTheme.TextPrimary, () =>
                EnqueueBattleAction(battle.BattleId, BattleActionType.Attack, selectedId, displayLabel: "Atacar"));
            AddButton(ox + 18, 22, "[2]Defender", QudTheme.AccentEmerald, () =>
                EnqueueBattleAction(battle.BattleId, BattleActionType.Defend, null, displayLabel: "Defender"));
            AddButton(ox + 34, 22, "[3]Fugir", QudTheme.AccentAmber, () =>
                EnqueueBattleAction(battle.BattleId, BattleActionType.Flee, null, displayLabel: "Fugir"));
            AddButton(ox + 47, 22, "[0]Interromper", battle.ActiveTelegraph is not null ? QudTheme.AccentGold : QudTheme.AccentCrimson, () =>
                EnqueueBattleAction(battle.BattleId, BattleActionType.Interrupt, battle.ActiveTelegraph?.CasterId ?? selectedId, displayLabel: "Interromp"));
            AddButton(ox + 66, 22, _autoBattleEnabled ? "[A]Auto:LIG" : "[A]Auto:DES",
                _autoBattleEnabled ? QudTheme.AccentEmerald : QudTheme.TextMuted,
                () => _autoBattleEnabled = !_autoBattleEnabled,
                isActive: _autoBattleEnabled,
                tooltip: "Ligar/Desligar Combate Automatico (desligado por padrao)");
        }
        else
        {
            AddButton(ox + 4, 22, "[1]Atacar", QudTheme.TextPrimary, () =>
                EnqueueBattleAction(battle.BattleId, BattleActionType.Attack, selectedId, displayLabel: "Atacar"));
            AddButton(ox + 15, 22, "[2]Def", QudTheme.AccentEmerald, () =>
                EnqueueBattleAction(battle.BattleId, BattleActionType.Defend, null, displayLabel: "Defender"));
            AddButton(ox + 23, 22, "[3]Fugir", QudTheme.AccentAmber, () =>
                EnqueueBattleAction(battle.BattleId, BattleActionType.Flee, null, displayLabel: "Fugir"));
            AddButton(ox + 33, 22, "[0]Interr", battle.ActiveTelegraph is not null ? QudTheme.AccentGold : QudTheme.AccentCrimson, () =>
                EnqueueBattleAction(battle.BattleId, BattleActionType.Interrupt, battle.ActiveTelegraph?.CasterId ?? selectedId, displayLabel: "Interromp"));

            // Botão Combate Automático (DESLIGADO por padrão!)
            AddButton(ox + 45, 22, _autoBattleEnabled ? "[A]Auto:LIG" : "[A]Auto:DES",
                _autoBattleEnabled ? QudTheme.AccentEmerald : QudTheme.TextMuted,
                () => _autoBattleEnabled = !_autoBattleEnabled,
                isActive: _autoBattleEnabled,
                tooltip: "Ligar/Desligar Combate Automatico (desligado por padrao)");
        }

        // Cinto Rápido de Consumíveis BTA (Row 23 — compatível com modo normal e widescreen!)
        if (selfCombatant is not null && selfCombatant.Consumables is { Count: > 0 })
        {
            var beltGroups = selfCombatant.Consumables
                .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .Take(4)
                .ToList();
            var beltSlotW = wideBattle ? 20 : 14;
            var beltStep = wideBattle ? 21 : 15;
            for (var b = 0; b < beltGroups.Count; b++)
            {
                var grp = beltGroups[b];
                var qty = grp.Count();
                var item = grp.First();
                var useTarget = item.BombDamage > 0 ? selectedId : selfCombatant.Id;
                var shortName = AsciiUiHelpers.Truncate(item.Name, beltSlotW - 7);
                var beltCol = item.BombDamage > 0 ? QudTheme.AccentCrimson : (item.CleanseDebuffs ? QudTheme.AccentGold : (item.RestoreMp > 0 && item.RestoreHp == 0 ? QudTheme.AccentCobalt : QudTheme.AccentEmerald));
                var tip = SkillMechanicsDescriber.BuildConsumableTooltip(item, qty);
                AddButton(ox + 4 + (b * beltStep), 23, $"F{b + 1}:{shortName}x{qty}", beltCol, () =>
                {
                    EnqueueBattleAction(battle.BattleId, BattleActionType.UseItem, useTarget, item.ItemId, item.Name);
                }, fixedWidth: beltSlotW, tooltip: tip);
            }
        }
        else
        {
            this.Print(ox + 4, 23, "Cinto [F1-F4]: (Sem pocoes/antidotos/bombas na mochila)", QudTheme.TextDim, QudTheme.PanelBg);
        }

        if (selfCombatant is not null && selfCombatant.ActiveSkills.Count > 0)
        {
            // Grade 2 colunas × 5 linhas exibindo TODAS as até 10 habilidades ativas equipadas!
            var count = Math.Min(10, selfCombatant.ActiveSkills.Count);
            var col2Offset = wideBattle ? 46 : 34;
            var skillWidth = wideBattle ? 40 : 28;
            var skillNameMax = wideBattle ? 29 : 17;
            for (var i = 0; i < count; i++)
            {
                var sk = selfCombatant.ActiveSkills[i];
                var col = i < 5 ? 0 : 1;
                var rowOffset = i % 5;
                var sx = col == 0 ? ox + 4 : ox + col2Offset;
                var sy = 24 + rowOffset;

                var canCast = selfCombatant.Mp >= sk.MpCost;
                var targetPt = PtBrLabels.FormatTarget(sk.Target);
                var keyTag = i < 6 ? $"[{4 + i}]" : "[*]";
                var line = $"{keyTag}{AsciiUiHelpers.Truncate(sk.Name, skillNameMax)} ({sk.MpCost}M)";
                var hovered = AddRowHotspot(sx, sy, skillWidth, () =>
                    EnqueueBattleAction(battle.BattleId, BattleActionType.UseSkill, selectedId, sk.Id, sk.Name),
                    !string.IsNullOrWhiteSpace(sk.DetailedTooltip)
                        ? sk.DetailedTooltip
                        : $"{sk.Name} ({sk.MpCost} Mana | {targetPt}): {sk.Description}");
                var bg = hovered ? QudTheme.HoverBg : QudTheme.PanelBg;
                this.Print(sx, sy, AsciiUiHelpers.Truncate(line, skillWidth).PadRight(skillWidth), canCast ? QudTheme.AccentCyan : QudTheme.TextDim, bg);
            }
        }
        else
        {
            this.Print(ox + 4, 25, "(Desbloqueie em [K] e equipe ate 10 no Inventario [I]!)", QudTheme.TextDim, QudTheme.PanelBg);
        }

        this.Print(ox + 2, 30, "REGISTRO DE COMBATE (passe o mouse para texto completo):", QudTheme.TextMuted, QudTheme.PanelBg);
        var recent = battle.RecentLog.TakeLast(4).ToList();
        for (var i = 0; i < recent.Count; i++)
        {
            var logLine = recent[i];
            var hovered = AddRowHotspot(ox + 2, 31 + i, innerW, () => { }, logLine);
            this.Print(ox + 2, 31 + i, AsciiUiHelpers.Truncate(logLine, innerW).PadRight(innerW), hovered ? Color.White : QudTheme.AccentGold, hovered ? QudTheme.HoverBg : QudTheme.PanelBg);
        }
    }

    private void RenderHudPanel(ClientStateSnapshot state, int hudX)
    {
        var world = state.World!;
        var sheet = state.Sheet;
        var self = world.Self;
        var cx = hudX + 2;

        // =========================================================================
        // 1. PAINEL SUPERIOR DIREITO — MINIMAPA DEDICADO ESTILO TIBIA (y = 0..9)
        //    Com bordinha fina e estilosa em volta da superfície GPU + controles Z/Hora/Clima!
        // =========================================================================
        AsciiUiHelpers.DrawBox(this, hudX, 0, 34, 10, "MINIMAPA", QudTheme.BorderGold, QudTheme.PanelBg);

        _minimapHudSurface.IsVisible = true;
        if (IsMouseInRect(hudX + 2, 1, 18, 8))
        {
            var destHint = _minimapRenderer.MarkedDestination is { } d
                ? $"\nRota marcada: ({d.X},{d.Y},Z:{d.Z})"
                : "";
            _hoverInfoText = $"Minimapa 60 FPS ({TileGlyphs.FormatFloorLabel(world.CurrentZ)})\nClique ou aperte [Tab] para abrir o Mapa do Mundo.{destHint}";
        }
        _hotspots.Add(new UiHotspot(hudX + 2, 1, 18, 8, () =>
        {
            _worldMapFloorZ = world.CurrentZ;
            _overlay = ActiveOverlay.WorldMap;
            _network.EnqueueSend(new RequestWorldMapIntent(_worldMapFloorZ));
        }));

        // Controles laterais estilo Tibia à direita do Minimapa (x = hudX + 21..32): Rosa dos Ventos GPU + Zoom +/- + Andar/Hora/Clima!
        var rx = hudX + 21;
        _tibiaUiChrome.AddIcon(rx, 1, TibiaUiChromeRenderer.TibiaUiIcon.CompassRose, spanW: 5, spanH: 3);
        AddButton(rx + 6, 1, "+", QudTheme.AccentGold, () => _minimapRenderer.AdjustHudZoom(-3), fixedWidth: 5, tooltip: "Aproximar Zoom do Minimapa");
        AddButton(rx + 6, 2, "-", QudTheme.AccentGold, () => _minimapRenderer.AdjustHudZoom(3), fixedWidth: 5, tooltip: "Afastar Zoom do Minimapa");

        var floorTag = world.CurrentZ == 0 ? "Terreo" : (world.CurrentZ > 0 ? $"Andar +{world.CurrentZ}" : $"Sub {world.CurrentZ}");
        this.Print(rx, 4, AsciiUiHelpers.Truncate($"Z:{world.CurrentZ} {floorTag}", 11), QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(rx, 5, AsciiUiHelpers.Truncate($"{world.WorldHour:00}h {WorldClockAndWeather.FormatTimePhasePtBr(world.TimePhase)}", 11), QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(rx, 6, AsciiUiHelpers.Truncate(WorldClockAndWeather.FormatWeatherPtBr(world.Weather), 11), QudTheme.TextMuted, QudTheme.PanelBg);
        this.Print(rx, 7, AsciiUiHelpers.Truncate($"{self.X},{self.Y}", 11), QudTheme.TextDim, QudTheme.PanelBg);
        AddButton(rx, 8, "Tab:Mapa", QudTheme.AccentGold, () =>
        {
            _worldMapFloorZ = world.CurrentZ;
            _overlay = ActiveOverlay.WorldMap;
            _network.EnqueueSend(new RequestWorldMapIntent(_worldMapFloorZ));
        }, fixedWidth: 11, tooltip: "Abrir Mapa do Mundo Interativo com Nevoa de Guerra [Tab]");

        // =========================================================================
        // 2. PAINEL CENTRAL DIREITO — PAPERDOLL DE EQUIPAMENTOS 3×3 + VITAIS ESTILO TIBIA (y = 10..22)
        //    Esquerda: Paperdoll 3×3 GPU com sprites reais 32×32 OTSP (Elmo/Amuleto/Arma/Armadura/Escudo/Botas)
        //    Direita: Barras GPU HP Vermelho / MP Azul / EXP Ouro, Ouro, Zona e Habilidades de Campo [F]/[G]
        // =========================================================================
        var zoneBorder = world.CurrentZoneType switch
        {
            ZoneType.SafeTown => QudTheme.BorderBright,
            ZoneType.OpenPvp => QudTheme.BorderCrimson,
            _ => QudTheme.BorderTeal
        };
        AsciiUiHelpers.DrawBox(this, hudX, 10, 34, 13, AsciiUiHelpers.Truncate($"{self.Name} (Nv.{self.Level})", 28), zoneBorder, QudTheme.PanelBg);

        // Ativa o Paperdoll GPU 3×3 na metade esquerda do painel (hudX+1..hudX+13, y=11..18)
        _tibiaEquipHudSurface.IsVisible = true;
        if (IsMouseInRect(hudX + 1, 11, 13, 8))
        {
            var relNx = Math.Clamp((_mouseScreenPos.X - _tibiaEquipHudSurface.Position.X) / Math.Max(1f, _tibiaEquipHudSurface.Surface.Width * _tibiaEquipHudSurface.FontSize.X), 0f, 0.999f);
            var relNy = Math.Clamp((_mouseScreenPos.Y - _tibiaEquipHudSurface.Position.Y) / Math.Max(1f, _tibiaEquipHudSurface.Surface.Height * _tibiaEquipHudSurface.FontSize.Y), 0f, 0.999f);
            var hovSlot = TibiaUiChromeRenderer.PickEquipSlotAtNormalized(relNx, relNy);
            _tibiaUiChrome.SetHoveredEquipSlot(hovSlot);
            if (hovSlot is { } hs)
            {
                if (sheet?.Equipped.TryGetValue(hs, out var eqItem) == true && eqItem is not null)
                {
                    var upgTag = eqItem.UpgradeLevel > 0 ? $" +{eqItem.UpgradeLevel}" : "";
                    var atkStat = Math.Max(eqItem.BonusAtk, eqItem.BonusMatk);
                    var defStat = Math.Max(eqItem.BonusDef, eqItem.BonusMdef);
                    _hoverInfoText = $"[{PtBrLabels.FormatSlot(hs)}] {eqItem.Name}{upgTag} ({eqItem.Rarity})\n+{atkStat} Atk/Mag | +{defStat} Def\nClique para gerenciar no Inventario [I].";
                }
                else
                    _hoverInfoText = $"Slot [{PtBrLabels.FormatSlot(hs)}] vazio.\nClique para abrir o Inventario [I] e equipar itens.";
            }
        }
        _hotspots.Add(new UiHotspot(hudX + 1, 11, 13, 8, () => _overlay = ActiveOverlay.Inventory));

        // Coluna direita de vitais clássicos do Tibia (x = hudX + 15..32) com ícones GPU Coração/Gota/Moeda/Mochila!
        var vx = hudX + 15;
        _tibiaUiChrome.AddIcon(vx, 11, TibiaUiChromeRenderer.TibiaUiIcon.Heart);
        this.Print(vx + 2, 11, AsciiUiHelpers.Truncate($"{self.Hp}/{self.MaxHp}", 15), QudTheme.TextPrimary, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, vx, 12, 15, self.Hp, self.MaxHp, QudTheme.AccentCrimson, QudTheme.VoidBg);

        _tibiaUiChrome.AddIcon(vx, 13, TibiaUiChromeRenderer.TibiaUiIcon.ManaDrop);
        this.Print(vx + 2, 13, AsciiUiHelpers.Truncate($"{self.Mp}/{self.MaxMp}", 15), QudTheme.TextPrimary, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, vx, 14, 15, self.Mp, self.MaxMp, QudTheme.AccentCobalt, QudTheme.VoidBg);

        var xpPct = world.XpToNextLevel > 0 ? Math.Clamp((int)(world.Xp * 100L / world.XpToNextLevel), 0, 100) : 0;
        this.Print(vx, 15, $"EXP {xpPct,3}%", QudTheme.AccentGold, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, vx, 16, 15, world.Xp, world.XpToNextLevel, QudTheme.AccentGold, QudTheme.VoidBg);

        var bagCount = sheet?.Inventory.Count ?? 0;
        _tibiaUiChrome.AddIcon(vx, 17, TibiaUiChromeRenderer.TibiaUiIcon.GoldCoin);
        this.Print(vx + 2, 17, AsciiUiHelpers.Truncate($"{world.Gold}g", 15), QudTheme.AccentGold, QudTheme.PanelBg);
        _tibiaUiChrome.AddIcon(vx, 18, TibiaUiChromeRenderer.TibiaUiIcon.Backpack);
        this.Print(vx + 2, 18, AsciiUiHelpers.Truncate($"{bagCount} | WS:{state.DiscoveredWaystones.Count}", 15), QudTheme.TextMuted, QudTheme.PanelBg);

        // Barra de status / alertas / zona abaixo do Paperdoll (y = 19)
        if (world.CombatLockSeconds > 0)
            this.Print(cx, 19, $"[!] TRAVA PVP: {world.CombatLockSeconds}s", QudTheme.AccentCrimson, QudTheme.DangerBg);
        else if (world.IsStealthed)
            this.Print(cx, 19, "[FURTIVO - OCULTO]", QudTheme.AccentEmerald, QudTheme.HeaderBg);
        else if (state.PendingPartyInvite is not null || state.PendingDuelInvite is not null || state.PendingTradeFromName is not null)
            this.Print(cx, 19, "[!] CONVITE PENDENTE [P]/[T]", QudTheme.AccentGold, QudTheme.HeaderBg);
        else if (world.UnspentStatPoints > 0 || world.UnspentSkillPoints > 0)
            this.Print(cx, 19, $"PONTOS! Atr:{world.UnspentStatPoints}[C] Hab:{world.UnspentSkillPoints}[K]", QudTheme.AccentGold, QudTheme.HeaderBg);
        else
            this.Print(cx, 19, AsciiUiHelpers.Truncate($"{FormatBiomeLabel(world.CurrentBiome)} ({(world.CurrentZoneType == ZoneType.SafeTown ? "Segura" : world.CurrentZoneType == ZoneType.OpenPvp ? "PvP!" : "PvE")})", 30),
                world.CurrentZoneType == ZoneType.SafeTown ? QudTheme.AccentEmerald : (world.CurrentZoneType == ZoneType.OpenPvp ? QudTheme.AccentCrimson : QudTheme.TextMuted), QudTheme.PanelBg);

        // Habilidades de Campo Overworld ([F] Nascença | [G] Especializada)
        var f0Lbl = world.FieldSlot0CooldownSec > 0
            ? $"[F] {world.FieldSlot0CooldownSec}s"
            : $"[F]{AsciiUiHelpers.Truncate(world.FieldSlot0Label ?? "Campo 1", 10)}";
        var f1Lbl = world.FieldSlot1CooldownSec > 0
            ? $"[G] {world.FieldSlot1CooldownSec}s"
            : $"[G]{AsciiUiHelpers.Truncate(world.FieldSlot1Label ?? "Campo 2", 10)}";
        AddButton(cx, 20, f0Lbl, world.FieldSlot0CooldownSec > 0 ? QudTheme.TextDim : QudTheme.AccentGold, () =>
            _network.EnqueueSend(new UseClassFieldSkillIntent(0, _lastMoveDirX, _lastMoveDirY)),
            isActive: world.FieldSlot0CooldownSec == 0, fixedWidth: 15,
            tooltip: $"Habilidade de Campo da Classe de Nascenca [F]: {world.FieldSlot0Label ?? "Campo 1"}");
        AddButton(cx + 16, 20, f1Lbl, world.FieldSlot1CooldownSec > 0 ? QudTheme.TextDim : QudTheme.AccentMagenta, () =>
            _network.EnqueueSend(new UseClassFieldSkillIntent(1, _lastMoveDirX, _lastMoveDirY)),
            isActive: world.FieldSlot1CooldownSec == 0, fixedWidth: 14,
            tooltip: $"Habilidade de Campo da Classe Especializada [G]: {world.FieldSlot1Label ?? "Campo 2"}");

        // Atalhos contextuais da cidade (Depot & Forja) ou Ação/Interação
        if (world.CurrentZoneType == ZoneType.SafeTown)
        {
            AddButton(cx, 21, "Depot", QudTheme.AccentGold, () =>
            {
                _overlay = ActiveOverlay.Depot;
                _network.EnqueueSend(new DepotActionIntent("open"));
            }, isActive: _overlay == ActiveOverlay.Depot, fixedWidth: 9, tooltip: "Abrir Depot/Banco Seguro da cidade (48 slots + ouro)");
            AddButton(cx + 10, 21, "Forja", QudTheme.AccentAmber, () =>
            {
                _overlay = ActiveOverlay.Forge;
                _network.EnqueueSend(new ForgeActionIntent("open"));
            }, isActive: _overlay == ActiveOverlay.Forge, fixedWidth: 9, tooltip: "Abrir Forja Arcana (+1..+10, Desencantar, Craftar)");
            AddButton(cx + 20, 21, "E:Agir", QudTheme.AccentEmerald, () => _network.EnqueueSend(new InteractIntent()), fixedWidth: 10, tooltip: "Interagir com NPC/Bau/Waystone [E]");
        }
        else
        {
            AddButton(cx, 21, "[E] Interagir", QudTheme.AccentEmerald, () => _network.EnqueueSend(new InteractIntent()), fixedWidth: 15, tooltip: "Interagir com objeto/NPC/Bau [E]");
            AddButton(cx + 16, 21, "[M] Waystones", QudTheme.AccentCyan, () => _overlay = _overlay == ActiveOverlay.Waystones ? ActiveOverlay.None : ActiveOverlay.Waystones, isActive: _overlay == ActiveOverlay.Waystones, fixedWidth: 14, tooltip: "Viajar para Waystones descobertas [M]");
        }

        // =========================================================================
        // 3. PAINEL INFERIOR DIREITO — MENUS & BATTLE LIST ESTILO TIBIA (y = 23..35)
        // =========================================================================
        AsciiUiHelpers.DrawBox(this, hudX, 23, 34, 13, "MENUS & BATTLE LIST", QudTheme.BorderTeal, QudTheme.PanelBg);

        // Grade compacta de ícones de menu estilo cliente Tibia (3 colunas × 3 linhas)
        AddButton(cx, 24, "I:Inv", QudTheme.AccentGold, () => _overlay = _overlay == ActiveOverlay.Inventory ? ActiveOverlay.None : ActiveOverlay.Inventory, isActive: _overlay == ActiveOverlay.Inventory, fixedWidth: 9, tooltip: "Inventario e Equipamentos [I]");
        AddButton(cx + 10, 24, "C:Fic", QudTheme.AccentCyan, () => _overlay = _overlay == ActiveOverlay.Character ? ActiveOverlay.None : ActiveOverlay.Character, isActive: _overlay == ActiveOverlay.Character, fixedWidth: 9, tooltip: "Ficha e Atributos [C]");
        AddButton(cx + 20, 24, "K:Hab", QudTheme.AccentMagenta, () => _overlay = _overlay == ActiveOverlay.SkillTree ? ActiveOverlay.None : ActiveOverlay.SkillTree, isActive: _overlay == ActiveOverlay.SkillTree, fixedWidth: 10, tooltip: "Arvore de Habilidades / Constelacao [K]");

        AddButton(cx, 25, "J:Mis", QudTheme.AccentGold, () =>
        {
            _overlay = ActiveOverlay.Journal;
            _network.EnqueueSend(new RequestJournalAndBountiesIntent("open"));
        }, isActive: _overlay == ActiveOverlay.Journal, fixedWidth: 9, tooltip: "Diario de Missoes & Cacadas [J]");
        AddButton(cx + 10, 25, "B:Bes", QudTheme.AccentAmber, () =>
        {
            _overlay = ActiveOverlay.Bestiary;
            _network.EnqueueSend(new RequestBestiaryIntent());
        }, isActive: _overlay == ActiveOverlay.Bestiary, fixedWidth: 9, tooltip: "Bestiario Vivo [B]");
        AddButton(cx + 20, 25, "P:Soc", QudTheme.AccentCyan, () => _overlay = _overlay == ActiveOverlay.SocialParty ? ActiveOverlay.None : ActiveOverlay.SocialParty, isActive: _overlay == ActiveOverlay.SocialParty, fixedWidth: 10, tooltip: "Social, Guilda, PvP e Ranking [P]");

        AddButton(cx, 26, "V:Gri", QudTheme.AccentMagenta, () =>
        {
            var nearestOther = world.Players
                .Where(p => p.Id != self.Id && Math.Abs(p.X - self.X) + Math.Abs(p.Y - self.Y) <= 8)
                .OrderBy(p => Math.Abs(p.X - self.X) + Math.Abs(p.Y - self.Y))
                .FirstOrDefault();
            _network.EnqueueSend(new InspectGrimoireIntent(nearestOther?.Id ?? self.Id));
        }, isActive: _overlay == ActiveOverlay.Grimoire, fixedWidth: 9, tooltip: "Grimorio de Individualidade [V]");
        AddButton(cx + 10, 26, "M:Way", QudTheme.AccentCyan, () => _overlay = _overlay == ActiveOverlay.Waystones ? ActiveOverlay.None : ActiveOverlay.Waystones, isActive: _overlay == ActiveOverlay.Waystones, fixedWidth: 9, tooltip: "Waystones - Pedras de Teleporte [M]");
        AddButton(cx + 20, 26, _chatMinimized ? "H:+Ch" : "H:-Ch", _chatMinimized ? QudTheme.AccentGold : QudTheme.AccentCyan, ToggleChatMinimized, isActive: !_chatMinimized, fixedWidth: 10, tooltip: "Abrir ou minimizar o Chat lateral [H/F8]");

        AsciiUiHelpers.DrawDivider(this, cx, 27, 30);

        // Battle List estilo Tibia (jogadores próximos com botão direito p/ Party/PvP + monstros próximos!)
        var nearbyOtherPlayers = world.Players
            .Where(p => p.Id != self.Id && Math.Abs(p.X - self.X) <= 12 && Math.Abs(p.Y - self.Y) <= 12)
            .OrderBy(p => Math.Abs(p.X - self.X) + Math.Abs(p.Y - self.Y))
            .Take(3)
            .ToList();
        var nearbyMonsters = world.Monsters
            .Where(m => m.InBattleId is null && m.Hp > 0 && Math.Abs(m.X - self.X) <= 10 && Math.Abs(m.Y - self.Y) <= 10)
            .OrderBy(m => Math.Abs(m.X - self.X) + Math.Abs(m.Y - self.Y))
            .Take(Math.Max(2, 5 - nearbyOtherPlayers.Count))
            .ToList();

        if (nearbyOtherPlayers.Count > 0 || nearbyMonsters.Count > 0)
        {
            this.Print(cx, 28, $"BATTLE LIST ({nearbyOtherPlayers.Count + nearbyMonsters.Count}):", QudTheme.AccentGold, QudTheme.PanelBg);
            var rowY = 29;
            foreach (var pl in nearbyOtherPlayers)
            {
                if (rowY >= 35) break;
                var dist = Math.Abs(pl.X - self.X) + Math.Abs(pl.Y - self.Y);
                var capturedPl = pl;
                AddRowHotspot(cx, rowY, 30,
                    () => _playerContextMenu = new PlayerContextMenuState(capturedPl.Id, capturedPl.Name, capturedPl.Level, Math.Max(2, _mouseCell.X - 28), _mouseCell.Y),
                    $"{pl.Name} Nv.{pl.Level} - Clique ou Botao Direito para Party, Duelo, PvP, Troca e Grimorio!",
                    onRightClick: () => _playerContextMenu = new PlayerContextMenuState(capturedPl.Id, capturedPl.Name, capturedPl.Level, Math.Max(2, _mouseCell.X - 28), _mouseCell.Y));
                this.Print(cx, rowY, AsciiUiHelpers.Truncate($"@{pl.Name} Nv.{pl.Level}", 19).PadRight(19), QudTheme.AccentCyan, QudTheme.PanelBg);
                AsciiUiHelpers.DrawBar(this, cx + 20, rowY, 7, pl.Hp, pl.MaxHp, QudTheme.AccentEmerald, QudTheme.VoidBg);
                this.Print(cx + 28, rowY, $"{dist,2}", QudTheme.TextDim, QudTheme.PanelBg);
                rowY++;
            }
            foreach (var mon in nearbyMonsters)
            {
                if (rowY >= 35) break;
                var dist = Math.Abs(mon.X - self.X) + Math.Abs(mon.Y - self.Y);
                var captured = mon;
                AddRowHotspot(cx, rowY, 30, () =>
                {
                    var dx = Math.Sign(captured.X - self.X);
                    var dy = Math.Sign(captured.Y - self.Y);
                    if (dx != 0 || dy != 0)
                        _network.EnqueueSend(new MoveIntent(dx, dy));
                }, $"{mon.Name} Nv.{mon.Level} (HP {mon.Hp}/{mon.MaxHp}) - Clique para caminhar ate o alvo.");
                var nameCol = mon.TileFootprint >= 2 ? QudTheme.AccentMagenta : (mon.IsAggressive ? QudTheme.AccentCrimson : QudTheme.TextPrimary);
                this.Print(cx, rowY, AsciiUiHelpers.Truncate($"{mon.Name} Nv.{mon.Level}", 19).PadRight(19), nameCol, QudTheme.PanelBg);
                AsciiUiHelpers.DrawBar(this, cx + 20, rowY, 7, mon.Hp, mon.MaxHp, QudTheme.AccentCrimson, QudTheme.VoidBg);
                this.Print(cx + 28, rowY, $"{dist,2}", QudTheme.TextDim, QudTheme.PanelBg);
                rowY++;
            }
        }
        else if (state.Party is not null)
        {
            this.Print(cx, 28, $"GRUPO ({state.Party.Members.Count}/5):", QudTheme.AccentEmerald, QudTheme.PanelBg);
            var rowY = 29;
            foreach (var m in state.Party.Members.Take(4))
            {
                this.Print(cx, rowY, AsciiUiHelpers.Truncate($"{m.Name}", 18).PadRight(18), QudTheme.TextPrimary, QudTheme.PanelBg);
                AsciiUiHelpers.DrawBar(this, cx + 19, rowY, 10, m.Hp, m.MaxHp, QudTheme.AccentCrimson, QudTheme.VoidBg);
                rowY++;
            }
        }
        else if (world.ActiveEvent is not null)
        {
            this.Print(cx, 28, "EVENTO MUNDIAL ATIVO:", QudTheme.AccentMagenta, QudTheme.PanelBg);
            AsciiUiHelpers.PrintWrapped(this, cx, 29, 30, 4, $"{world.ActiveEvent.Title} ({world.ActiveEvent.CenterX},{world.ActiveEvent.CenterY})", QudTheme.TextPrimary, QudTheme.PanelBg);
        }
        else
        {
            this.Print(cx, 28, "ARREDORES TRANQUILOS", QudTheme.TextMuted, QudTheme.PanelBg);
            this.Print(cx, 30, "Use WASD/Mouse para explorar", QudTheme.TextDim, QudTheme.PanelBg);
            this.Print(cx, 31, "ou [H] para abrir o Chat.", QudTheme.TextDim, QudTheme.PanelBg);
        }
    }

    private void RenderVerticalChatPanel(bool wideExplore, bool inBattle)
    {
        if (_chatInputActive)
            _chatMinimized = false;

        if (_chatMinimized)
        {
            // Faixa vertical minimizada fixa na borda ESQUERDA (x=0..3, 4×36)
            var stripHovered = IsMouseInRect(0, 0, 4, 36);
            var stripBorder = _unreadChatCount > 0 ? QudTheme.BorderGold : (stripHovered ? QudTheme.BorderBright : QudTheme.BorderTeal);
            var stripBg = stripHovered ? QudTheme.HoverBg : QudTheme.HeaderBg;
            AsciiUiHelpers.DrawBox(this, 0, 0, 4, 36, "", stripBorder, stripBg);
            _hotspots.Add(new UiHotspot(0, 0, 4, 36, ToggleChatMinimized, "Clique ou aperte [H]/[F8] para expandir o Chat"));

            this.Print(1, 1, "+", QudTheme.AccentGold, stripBg);
            this.Print(1, 2, "=", QudTheme.BorderTeal, stripBg);

            if (_unreadChatCount > 0)
            {
                var pulse = ((int)(_elapsedSeconds * 4)) % 2 == 0;
                var badge = _unreadChatCount > 9 ? "9+" : $"!{_unreadChatCount}";
                this.Print(1, 5, badge, pulse ? QudTheme.AccentGold : QudTheme.AccentCrimson, QudTheme.DangerBg);
            }

            this.Print(1, 11, "C", QudTheme.AccentCyan, stripBg);
            this.Print(1, 13, "H", QudTheme.AccentCyan, stripBg);
            this.Print(1, 15, "A", QudTheme.AccentCyan, stripBg);
            this.Print(1, 17, "T", QudTheme.AccentCyan, stripBg);

            this.Print(1, 21, "[", QudTheme.TextDim, stripBg);
            this.Print(1, 22, "H", QudTheme.AccentGold, stripBg);
            this.Print(1, 23, "]", QudTheme.TextDim, stripBg);

            this.Print(1, 33, "+", QudTheme.AccentGold, stripBg);

            // Removido totalmente o antigo painel "ATALHOS & RESUMO": todos os overlays e o mapa preenchem o espaço liberado!
            return;
        }

        // ===== CHAT LATERAL VERTICAL ESQUERDO EXPANDIDO (x=0..27, 28×36) =====
        var tabName = _activeChatTab switch
        {
            ChatTab.Local => "LOCAL",
            ChatTab.Party => "GRUPO",
            ChatTab.Logs => "EVENTOS",
            _ => "GLOBAL"
        };
        var chatTitle = _chatInputActive ? $"FALAR:{tabName}" : $"CHAT:{tabName}";
        var borderCol = _chatInputActive ? QudTheme.BorderGold : QudTheme.BorderTeal;
        AsciiUiHelpers.DrawBox(this, 0, 0, 28, 36, chatTitle, borderCol);

        // Botão de minimizar [-] no canto superior direito do painel de chat
        AddButton(23, 0, "-", QudTheme.AccentGold, ToggleChatMinimized, fixedWidth: 3, tooltip: "Minimizar chat lateral [H/F8] (expande o mapa e a arena!)");

        // 4 Abas filtradas estritamente: Glob | Loc | Grp | Log (cada aba exibe APENAS as mensagens dela!)
        var globLbl = _unreadByTab[(int)ChatTab.Global] > 0 && _activeChatTab != ChatTab.Global ? "Glo*" : "Glob";
        var locLbl = _unreadByTab[(int)ChatTab.Local] > 0 && _activeChatTab != ChatTab.Local ? "Lo*" : "Loc";
        var grpLbl = _unreadByTab[(int)ChatTab.Party] > 0 && _activeChatTab != ChatTab.Party ? "Gr*" : "Grp";
        var logLbl = _unreadByTab[(int)ChatTab.Logs] > 0 && _activeChatTab != ChatTab.Logs ? "Ev*" : "Log";

        AddButton(1, 1, globLbl, QudTheme.AccentCyan, () => SelectChatTab(ChatTab.Global), isActive: _activeChatTab == ChatTab.Global, fixedWidth: 6, tooltip: "Aba Global (exibe apenas mensagens do chat Global)");
        AddButton(8, 1, locLbl, QudTheme.TextPrimary, () => SelectChatTab(ChatTab.Local), isActive: _activeChatTab == ChatTab.Local, fixedWidth: 5, tooltip: "Aba Local (exibe apenas falas locais proximas)");
        AddButton(14, 1, grpLbl, QudTheme.AccentEmerald, () => SelectChatTab(ChatTab.Party), isActive: _activeChatTab == ChatTab.Party, fixedWidth: 5, tooltip: "Aba Grupo (exibe apenas mensagens do seu grupo)");
        AddButton(20, 1, logLbl, QudTheme.AccentAmber, () => SelectChatTab(ChatTab.Logs), isActive: _activeChatTab == ChatTab.Logs, fixedWidth: 6, tooltip: "Aba Log (sistema, combate, eventos e NPCs)");

        AsciiUiHelpers.DrawDivider(this, 1, 2, 26);

        // Área vertical de mensagens filtradas estritamente pela aba selecionada (y = 3..31 => 29 linhas!)
        const int visibleRows = 29;
        var allWrapped = BuildWrappedChatLines(26, maxTotalLines: 220, filterTab: _activeChatTab);
        var maxScroll = Math.Max(0, allWrapped.Count - visibleRows);
        _chatScrollOffset = Math.Clamp(_chatScrollOffset, 0, maxScroll);

        var endIndex = allWrapped.Count - _chatScrollOffset;
        var startIndex = Math.Max(0, endIndex - visibleRows);
        var rowY = 3;
        if (allWrapped.Count == 0)
        {
            this.Print(2, 4, $"Sem mensagens em {tabName}.", QudTheme.TextDim, QudTheme.PanelBg);
        }
        else
        {
            for (var i = startIndex; i < endIndex && rowY < 32; i++)
            {
                this.Print(1, rowY++, allWrapped[i].Text, allWrapped[i].Color, QudTheme.PanelBg);
            }
        }

        if (_chatScrollOffset > 0)
        {
            var scrollTag = $"[^{_chatScrollOffset} linhas]";
            this.Print(27 - scrollTag.Length, 2, scrollTag, QudTheme.AccentGold, QudTheme.HeaderBg);
        }

        AsciiUiHelpers.DrawDivider(this, 1, 32, 26);

        // Rodapé do chat vertical: campo de digitação (2 linhas) ou dica clicável
        if (_chatInputActive)
        {
            var prefix = $"{PtBrLabels.FormatChatChannel(_chatChannel)[..1]}>";
            var fullInput = $"{prefix} {AsciiUiHelpers.ToSafeAscii(_chatBuffer.ToString())}_";
            if (fullInput.Length > 52)
                fullInput = fullInput[^52..];
            var line1 = fullInput.Length <= 26 ? fullInput : fullInput[..26];
            var line2 = fullInput.Length <= 26 ? "[TAB] Canal | [ENTER] Env" : fullInput[26..];
            this.Print(1, 33, line1.PadRight(26), QudTheme.AccentGold, QudTheme.HeaderBg);
            this.Print(1, 34, line2.PadRight(26), fullInput.Length <= 26 ? QudTheme.TextDim : QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else
        {
            var hovered = AddRowHotspot(1, 33, 26, OpenChatInput, "Clique ou aperte [ENTER] para falar (aparece tambem em cima do personagem!)");
            this.Print(1, 33, "[ENTER] Falar no chat...".PadRight(26), hovered ? QudTheme.AccentGold : QudTheme.TextMuted, hovered ? QudTheme.HoverBg : QudTheme.HeaderBg);

            this.Print(1, 34, "[H] Minimizar | Scroll".PadRight(26), QudTheme.TextDim, QudTheme.PanelBg);
        }
    }

    private List<(string Text, Color Color)> BuildWrappedChatLines(int maxWidth, int maxTotalLines, ChatTab? filterTab = null)
    {
        var result = new List<(string Text, Color Color)>();
        foreach (var entry in _logHistory)
        {
            if (filterTab.HasValue && ClassifyLogToTab(entry.Category) != filterTab.Value)
                continue;

            var fg = GetLogCategoryColor(entry.Category);
            var safe = AsciiUiHelpers.ToSafeAscii(entry.Text).Trim();
            if (safe.Length == 0) continue;

            var pos = 0;
            while (pos < safe.Length)
            {
                var remaining = safe.Length - pos;
                if (remaining <= maxWidth)
                {
                    result.Add((safe[pos..], fg));
                    break;
                }

                var cut = safe.LastIndexOf(' ', pos + maxWidth, Math.Min(maxWidth, remaining));
                if (cut <= pos)
                {
                    result.Add((safe.Substring(pos, maxWidth), fg));
                    pos += maxWidth;
                }
                else
                {
                    result.Add((safe[pos..cut], fg));
                    pos = cut + 1;
                }
            }
        }

        if (result.Count > maxTotalLines)
        {
            result.RemoveRange(0, result.Count - maxTotalLines);
        }
        return result;
    }

    private static Color GetLogCategoryColor(string category) => category switch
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
        BiomeType.Plains => "Planicies",
        BiomeType.CherryBlossom => "Bosque de Cerejeiras",
        BiomeType.Forest => "Floresta Ancestral",
        BiomeType.Savanna => "Savana Dourada",
        BiomeType.Swamp => "Pantano Sombrio",
        BiomeType.MushroomGrove => "Bosque dos Cogumelos",
        BiomeType.Jungle => "Selva Tropical",
        BiomeType.Desert => "Deserto Escaldante",
        BiomeType.CursedGraveyard => "Cemiterio Amaldicoado",
        BiomeType.Tundra => "Tundra Glacial",
        BiomeType.CrystalCavern => "Cavernas de Cristal",
        BiomeType.FrozenPeaks => "Picos Congelados",
        BiomeType.Volcano => "Vulcao Ardente",
        BiomeType.Ashlands => "Terras de Cinzas",
        BiomeType.ArcaneRuins => "Ruinas Arcanas",
        BiomeType.CorruptedAbyss => "Abismo Corrompido",
        BiomeType.PvpFrontier => "Fronteira PvP",
        _ => "Slopia"
    };

    private static string FormatStatusShort(StatusEffectKind status) => PtBrLabels.FormatStatusShort(status);

    private void DrawSelectedItemSpritePreview(Microsoft.Xna.Framework.Graphics.SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        if (_previewItemSprite is null || pixelWidth <= 0 || pixelHeight <= 0)
            return;

        var bg = new Microsoft.Xna.Framework.Color(14, 20, 30, 240);
        var border = TibiaPixelCanvas.FromHex(_previewItemSprite.PrimaryColorHex, new Microsoft.Xna.Framework.Color(110, 180, 220));
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(0, 0, pixelWidth, pixelHeight), bg);
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(0, 0, pixelWidth, 2), border);
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(0, pixelHeight - 2, pixelWidth, 2), border);
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(0, 0, 2, pixelHeight), border);
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(pixelWidth - 2, 0, 2, pixelHeight), border);

        var tex = _tibiaGfx.ItemSprites.GetOrSynthesize(_previewItemSprite);
        var pad = 4;
        var dst = new Microsoft.Xna.Framework.Rectangle(pad, pad, Math.Max(8, pixelWidth - pad * 2), Math.Max(8, pixelHeight - pad * 2));
        sb.Draw(tex, dst, Microsoft.Xna.Framework.Color.White);
    }

    private void DrawSelectedSkillSpritePreview(Microsoft.Xna.Framework.Graphics.SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        if (_previewSkillBlueprint is null || pixelWidth <= 0 || pixelHeight <= 0)
            return;

        var bg = new Microsoft.Xna.Framework.Color(10, 14, 26, 245);
        var border = TibiaPixelCanvas.FromHex(_previewSkillBlueprint.PrimaryColorHex, new Microsoft.Xna.Framework.Color(170, 120, 255));
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(0, 0, pixelWidth, pixelHeight), bg);
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(0, 0, pixelWidth, 2), border);
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(0, pixelHeight - 2, pixelWidth, 2), border);
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(0, 0, 2, pixelHeight), border);
        sb.Draw(_tibiaGfx.Terrain.WhitePixelTexture, new Microsoft.Xna.Framework.Rectangle(pixelWidth - 2, 0, 2, pixelHeight), border);

        var sheetTex = _tibiaGfx.SkillSprites.GetOrSynthesize(_previewSkillBlueprint);
        var frameIdx = (int)(_elapsedSeconds * 9.0) % TibiaSkillSpriteSynthesizer.FrameCount;
        var src = TibiaSkillSpriteSynthesizer.GetFrameSourceRect(frameIdx);
        var pad = 3;
        var dst = new Microsoft.Xna.Framework.Rectangle(pad, pad, Math.Max(12, pixelWidth - pad * 2), Math.Max(12, pixelHeight - pad * 2));
        sb.Draw(sheetTex, dst, src, Microsoft.Xna.Framework.Color.White);
    }

    private void RenderWorldMapOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        var world = state.World!;
        var map = state.WorldMap;
        var floorLabel = TileGlyphs.FormatFloorLabel(_worldMapFloorZ);
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, $"MAPA DO MUNDO & NEVOA DE GUERRA [{floorLabel}]", QudTheme.BorderBright);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.WorldMap);

        // Barra de andares verticais Z = -3..+2
        this.Print(ox + 2, 2, "Andar:", QudTheme.TextMuted, QudTheme.PanelBg);
        var fx = ox + 9;
        for (var z = -3; z <= 2; z++)
        {
            var cz = z;
            var lbl = z == 0 ? "Z0" : (z > 0 ? $"Z+{z}" : $"Z{z}");
            AddButton(fx, 2, lbl, _worldMapFloorZ == cz ? QudTheme.AccentGold : QudTheme.AccentCyan, () =>
            {
                _worldMapFloorZ = cz;
                _network.EnqueueSend(new RequestWorldMapIntent(cz));
            }, isActive: _worldMapFloorZ == cz, fixedWidth: 5, tooltip: $"Visualizar andar {TileGlyphs.FormatFloorLabel(cz)}");
            fx += 6;
        }
        var exploredCount = map?.ExploredSectors.Count ?? 0;
        this.Print(ox + 46, 2, $"Setores:{exploredCount,3}", QudTheme.AccentEmerald, QudTheme.PanelBg);

        // Controles de zoom/centro/limpar rota
        AddButton(ox + 2, 3, "-", QudTheme.AccentCyan, () => _minimapRenderer.AdjustZoom(-0.25f), fixedWidth: 3);
        AddButton(ox + 6, 3, "+", QudTheme.AccentCyan, () => _minimapRenderer.AdjustZoom(0.25f), fixedWidth: 3);
        AddButton(ox + 10, 3, "[Home]Voce", QudTheme.AccentGold, () => _minimapRenderer.Recenter(), fixedWidth: 12);
        AddButton(ox + 23, 3, "[C]Limpar Rota", QudTheme.AccentCrimson, () => _minimapRenderer.MarkedDestination = null, fixedWidth: 16);
        this.Print(ox + 40, 3, $"Zoom:{(int)MathF.Round(_minimapRenderer.WorldMapZoom * 100),3}% | Esq:Rota", QudTheme.TextMuted, QudTheme.PanelBg);

        // Superfície GPU 60 FPS do Mapa do Mundo (expande automaticamente quando o chat está minimizado!)
        _worldMapSurface.IsVisible = !_chatMinimized;
        _worldMapSurfaceWide.IsVisible = _chatMinimized;

        // Rodapé: legenda + informações do POI sob o cursor ou destino marcado
        this.Print(ox + 2, 32, "Ouro:Cidade | Ciano:Waystone | Verde:Hunt | Roxo:Masmorra | Verm:Raide/Morte", QudTheme.TextDim, QudTheme.PanelBg);
        if (_minimapRenderer.HoveredPoi is { } poi)
        {
            var info = $"{poi.Name} (Nv.{poi.RecommendedLevel}) ({poi.X},{poi.Y}) — {poi.ExtraInfo}";
            this.Print(ox + 2, 33, AsciiUiHelpers.Truncate(info, 62).PadRight(62), QudTheme.AccentGold, QudTheme.HeaderBg);
            _hoverInfoText = $"{poi.Name} [{poi.Kind.ToUpperInvariant()}]\nNivel Recomendado: {poi.RecommendedLevel}\nCoordenadas: ({poi.X}, {poi.Y}, Z:{poi.Z})\n{poi.ExtraInfo}";
        }
        else if (_minimapRenderer.MarkedDestination is { } dest)
        {
            var dist = (int)Math.Round(Math.Sqrt(Math.Pow(dest.X - world.Self.X, 2) + Math.Pow(dest.Y - world.Self.Y, 2)));
            this.Print(ox + 2, 33, $"Destino Marcado: ({dest.X},{dest.Y},Z:{dest.Z}) | Distancia: {dist} tiles".PadRight(62)[..62], QudTheme.AccentGold, QudTheme.HeaderBg);
        }
        else
        {
            this.Print(ox + 2, 33, "Clique no mapa para marcar rota | Arraste p/ mover | Roda p/ zoom | [Tab/ESC] Sair".PadRight(62)[..62], QudTheme.TextMuted, QudTheme.PanelBg);
        }
    }

    private void RenderGrimoireOverlay(GrimoireInspectMessage grimoire)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, $"GRIMORIO DA INDIVIDUALIDADE - {AsciiUiHelpers.Truncate(grimoire.PlayerName, 20)}", QudTheme.BorderViolet);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.Grimoire);

        var ind = grimoire.Individuality;
        var y = 3;
        this.Print(ox + 3, y++, $"Portador: {grimoire.PlayerName} ({grimoire.BirthClassName} / {grimoire.SpecializedClassName})", QudTheme.AccentCyan, QudTheme.PanelBg);
        AsciiUiHelpers.DrawDivider(this, ox + 2, y++, 62);

        this.Print(ox + 3, y++, $"INDIVIDUALIDADE: {AsciiUiHelpers.ToSafeAscii(ind.Name)}", QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(ox + 3, y++, $"Titulo: {AsciiUiHelpers.ToSafeAscii(ind.Title)} | Estagio Despertar: Nv.{ind.AwakeningStage}", QudTheme.AccentMagenta, QudTheme.PanelBg);
        y += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, ox + 3, y, 60, 3, ind.ThemeSummary, QudTheme.TextPrimary, QudTheme.PanelBg));
        y++;

        this.Print(ox + 3, y++, $"Recurso Pessoal: {AsciiUiHelpers.ToSafeAscii(ind.ResourceName)} (Max {ind.MaxStacks} | Sobrecarga {ind.OverloadThreshold})", QudTheme.AccentEmerald, QudTheme.PanelBg);
        this.Print(ox + 3, y++, $"Fenomenos (Ressonancia Co-op): {string.Join(", ", ind.PhenomenonTags)}", QudTheme.AccentCyan, QudTheme.PanelBg);
        y += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, ox + 3, y, 60, 2, $"Restricao/Gatilho: {ind.BindingConditionText}", QudTheme.AccentAmber, QudTheme.PanelBg));
        y++;

        AsciiUiHelpers.DrawDivider(this, ox + 2, y++, 62);
        this.Print(ox + 3, y++, $"SKILL DO CENTRO (ANEL 0): {AsciiUiHelpers.ToSafeAscii(ind.CoreSkill.Name)}", QudTheme.AccentGold, QudTheme.PanelBg);
        y += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, ox + 3, y, 60, 2, ind.CoreSkill.Description, QudTheme.TextMuted, QudTheme.PanelBg));
        y++;

        this.Print(ox + 3, y++, "MARCOS DE DESPERTAR (Nv.30 / Nv.60 / Nv.90):", QudTheme.AccentCyan, QudTheme.PanelBg);
        var m30 = ind.DerivedTechnique is not null ? ind.DerivedTechnique.Name : "Bloqueado (Desperta no Nv.30)";
        var m60 = ind.AwakenedForm is not null ? ind.AwakenedForm.Name : "Bloqueado (Desperta no Nv.60)";
        var m90 = ind.PersonalDomain is not null ? ind.PersonalDomain.Name : "Bloqueado (Desperta no Nv.90)";
        this.Print(ox + 4, y++, AsciiUiHelpers.Truncate($"Nv.30 Tecnica Derivada: {m30}", 60), ind.DerivedTechnique is not null ? QudTheme.AccentEmerald : QudTheme.TextDim, QudTheme.PanelBg);
        this.Print(ox + 4, y++, AsciiUiHelpers.Truncate($"Nv.60 Forma Desperta:   {m60}", 60), ind.AwakenedForm is not null ? QudTheme.AccentGold : QudTheme.TextDim, QudTheme.PanelBg);
        this.Print(ox + 4, y++, AsciiUiHelpers.Truncate($"Nv.90 Dominio Pessoal:  {m90}", 60), ind.PersonalDomain is not null ? QudTheme.AccentMagenta : QudTheme.TextDim, QudTheme.PanelBg);
        y++;

        var vowsText = grimoire.ActiveBuildVows.Count > 0
            ? string.Join(" | ", grimoire.ActiveBuildVows.Select(v => BuildBindingVowCatalog.GetRequired(v).Name))
            : "Nenhum Voto Vinculativo ativo.";
        y += Math.Max(1, AsciiUiHelpers.PrintWrapped(this, ox + 3, y, 60, 2, $"Votos Vinculativos: {vowsText}", QudTheme.AccentCrimson, QudTheme.PanelBg));

        AddButton(ox + 20, 33, "[ESC / V] Fechar Grimorio", QudTheme.AccentGold, () =>
        {
            _network.ClearInspectedGrimoire();
            _overlay = ActiveOverlay.None;
        }, fixedWidth: 26);
    }

    private void RenderAwakeningModal(AwakeningProgressMessage awakening)
    {
        const int bx = 26;
        const int by = 9;
        const int bw = 76;
        const int bh = 16;
        var pulse = ((int)(_elapsedSeconds * 4)) % 2 == 0;
        var borderCol = awakening.Completed ? QudTheme.AccentGold : (pulse ? QudTheme.AccentMagenta : QudTheme.AccentCyan);
        AsciiUiHelpers.DrawBox(this, bx, by, bw, bh, "DESPERTANDO SUA INDIVIDUALIDADE...", borderCol, new Color(12, 10, 24));

        var pct = Math.Clamp(awakening.Percent, 0, 100);
        this.Print(bx + 3, by + 2, AsciiUiHelpers.Truncate($"ESTAGIO: {awakening.Stage.ToUpperInvariant()}", bw - 6), QudTheme.AccentGold, new Color(12, 10, 24));
        AsciiUiHelpers.PrintWrapped(this, bx + 3, by + 4, bw - 6, 3, awakening.Message, QudTheme.TextPrimary, new Color(12, 10, 24));

        AsciiUiHelpers.DrawBar(this, bx + 3, by + 8, bw - 14, pct, 100, awakening.Completed ? QudTheme.AccentGold : QudTheme.AccentMagenta, QudTheme.VoidBg);
        this.Print(bx + bw - 9, by + 8, $"{pct,3}%", QudTheme.AccentGold, new Color(12, 10, 24));

        if (awakening.Completed)
        {
            AddButton(bx + 22, by + 12, ">>> [ENTER] INICIAR JORNADA <<<", QudTheme.AccentEmerald, () => _network.DismissAwakening(), isActive: true, fixedWidth: 32);
        }
        else
        {
            var dots = new string('.', ((int)(_elapsedSeconds * 3) % 3) + 1).PadRight(3);
            this.Print(bx + 3, by + 11, $"Forjando habilidades unicas na IA local (Gerador -> Critico){dots}", QudTheme.AccentCyan, new Color(12, 10, 24));
            this.Print(bx + 3, by + 13, "Tick loop de 20 Hz do servidor segue 100% fluido em background.", QudTheme.TextDim, new Color(12, 10, 24));
        }
    }

    private static MusicContext ResolveAdaptiveMusicContext(ClientStateSnapshot state, bool inBattle)
    {
        if (inBattle && state.Battle is { } b)
        {
            if (b.Battle.BossState is not null || b.Battle.PvpMode != PvpMode.None)
                return MusicContext.BossRaid;
            return MusicContext.Battle;
        }
        if (state.World is { } w)
        {
            if (w.CurrentZoneType == ZoneType.SafeTown && w.CurrentZ >= 0)
                return MusicContext.Town;
            if (w.CurrentZoneType == ZoneType.OpenPvp)
                return MusicContext.PvpFrontier;
            if (w.CurrentZ < 0 || state.InstanceState?.Instance is not null)
                return MusicContext.Dungeon;
        }
        return MusicContext.Explore;
    }

    private static string FormatActionPtBr(BattleActionType action) => action switch
    {
        BattleActionType.Attack => "Atacar",
        BattleActionType.Defend => "Defender",
        BattleActionType.Flee => "Fugir",
        BattleActionType.UseSkill => "Habil.",
        BattleActionType.Interrupt => "Interromp",
        BattleActionType.UseItem => "Item",
        _ => "-"
    };
}
