using SadConsole;
using SadConsole.Configuration;
using Slopia.Client.Audio;
using Slopia.Client.Networking;
using Slopia.Client.Services;
using Slopia.Client.UI;
using Slopia.Core.Classes;

NativeLibraryBootstrap.Initialize();

var serverHistory = new ServerHistoryStore();
var mostRecentServer = serverHistory.Entries.FirstOrDefault();

var playerName = !string.IsNullOrWhiteSpace(mostRecentServer?.LastUsername) ? mostRecentServer.LastUsername : "Heroi";
var password = string.Empty;
var serverUrl = mostRecentServer?.Url ?? "ws://127.0.0.1:5050/ws";
string? preferredClassId = null;
var autoConnect = false;
var startFullScreen = true; // Abre preenchendo a tela toda (16:9 borderless fullscreen); use --windowed ou [ESC] Opcoes para janela
var uiScale = 2; // 128×36 em escala 2x (2048×1152 — proporção exata 16:9) com sprites 32×32 nítidos

for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--name" && i + 1 < args.Length)
        playerName = args[++i];
    else if (args[i] == "--password" && i + 1 < args.Length)
        password = args[++i];
    else if (args[i] == "--server" && i + 1 < args.Length)
        serverUrl = args[++i];
    else if (args[i] == "--class" && i + 1 < args.Length)
        preferredClassId = args[++i];
    else if (args[i] == "--autoconnect")
        autoConnect = true;
    else if (args[i] == "--windowed")
        startFullScreen = false;
    else if (args[i] == "--fullscreen")
        startFullScreen = true;
    else if (args[i] == "--scale" && i + 1 < args.Length && int.TryParse(args[++i], out var parsedScale))
        uiScale = Math.Clamp(parsedScale, 1, 3);
}

var fontSizeEnum = uiScale switch
{
    1 => IFont.Sizes.One,
    3 => IFont.Sizes.Three,
    _ => IFont.Sizes.Two
};

var classCatalog = ClassCatalog.LoadDefault();
await using var networkClient = new GameNetworkClient();
using var audioEngine = new LoopHeroAudioEngine();

Settings.WindowTitle = $"Slopia — RPG Tático em Português ({playerName})";
Settings.AllowWindowResize = true;
Settings.ResizeMode = Settings.WindowResizeOptions.Stretch;
Settings.ClearColor = QudTheme.VoidBg;
SadConsole.Host.Settings.UseHardwareFullScreen = false; // Fullscreen sem bordas instantâneo (Windows + Linux)

var startup = new Builder()
    .ConfigureFonts(true)
    .SetDefaultFontSize(fontSizeEnum)
    .SetWindowSizeInCells(SlopiaRootScreen.ScreenWidth, SlopiaRootScreen.ScreenHeight)
    .SetStartingScreen(_ => new SlopiaRootScreen(networkClient, audioEngine, serverHistory, classCatalog, playerName, password, serverUrl, preferredClassId, autoConnect, startFullScreen))
    .IsStartingScreenFocused(true)
    .OnStart((_, _) =>
    {
        audioEngine.Initialize();
        audioEngine.UpdateMusic(inBattle: false);
        if (startFullScreen)
        {
            Game.Instance.ToggleFullScreen();
        }
    });

Game.Create(startup);
Game.Instance.Run();
Game.Instance.Dispose();
