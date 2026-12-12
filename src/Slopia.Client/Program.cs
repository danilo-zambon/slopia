using SadConsole;
using SadConsole.Configuration;
using Slopia.Client.Networking;
using Slopia.Client.UI;
using Slopia.Core.Classes;

var playerName = "Heroi";
var serverUrl = "ws://127.0.0.1:5050/ws";
string? preferredClassId = null;
var autoConnect = false;
var uiScale = 2; // Padrão 2x (1600x1408 px) — nítido em monitores 4K e 1440p; ajustável via --scale 1|2|3 ou [F11]

for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--name" && i + 1 < args.Length)
        playerName = args[++i];
    else if (args[i] == "--server" && i + 1 < args.Length)
        serverUrl = args[++i];
    else if (args[i] == "--class" && i + 1 < args.Length)
        preferredClassId = args[++i];
    else if (args[i] == "--autoconnect")
        autoConnect = true;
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

Settings.WindowTitle = $"Slopia — RPG Tático Caves-of-Qud Style ({playerName})";
Settings.AllowWindowResize = true;
Settings.ResizeMode = Settings.WindowResizeOptions.Fit;
Settings.ClearColor = QudTheme.VoidBg;

var startup = new Builder()
    .ConfigureFonts(true)
    .SetDefaultFontSize(fontSizeEnum)
    .SetWindowSizeInCells(SlopiaRootScreen.ScreenWidth, SlopiaRootScreen.ScreenHeight)
    .SetStartingScreen(_ => new SlopiaRootScreen(networkClient, classCatalog, playerName, serverUrl, preferredClassId, autoConnect))
    .IsStartingScreenFocused(true);

Game.Create(startup);
Game.Instance.Run();
Game.Instance.Dispose();
