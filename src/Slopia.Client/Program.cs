using SadConsole;
using SadConsole.Configuration;
using Slopia.Client.Networking;
using Slopia.Client.UI;
using Slopia.Core.Classes;

var playerName = "Heroi";
var serverUrl = "ws://127.0.0.1:5050/ws";
string? preferredClassId = null;
var autoConnect = false;

for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--name" && i + 1 < args.Length)
    {
        playerName = args[++i];
    }
    else if (args[i] == "--server" && i + 1 < args.Length)
    {
        serverUrl = args[++i];
    }
    else if (args[i] == "--class" && i + 1 < args.Length)
    {
        preferredClassId = args[++i];
    }
    else if (args[i] == "--autoconnect")
    {
        autoConnect = true;
    }
}

var classCatalog = ClassCatalog.LoadDefault();
await using var networkClient = new GameNetworkClient();

Settings.WindowTitle = $"Slopia — RPG Tático Caves-of-Qud Style ({playerName})";

var startup = new Builder()
    .SetWindowSizeInCells(SlopiaRootScreen.ScreenWidth, SlopiaRootScreen.ScreenHeight)
    .SetStartingScreen(_ => new SlopiaRootScreen(networkClient, classCatalog, playerName, serverUrl, preferredClassId, autoConnect))
    .IsStartingScreenFocused(true)
    .ConfigureFonts(true);

Game.Create(startup);
Game.Instance.Run();
Game.Instance.Dispose();
