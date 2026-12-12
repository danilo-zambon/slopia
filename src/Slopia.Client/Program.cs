using SadConsole;
using SadConsole.Configuration;
using Slopia.Client.Networking;
using Slopia.Client.UI;

var playerName = "Heroi";
var serverUrl = "ws://127.0.0.1:5050/ws";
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
    else if (args[i] == "--autoconnect")
    {
        autoConnect = true;
    }
}

await using var networkClient = new GameNetworkClient();

Settings.WindowTitle = $"Slopia — Cliente ASCII ({playerName})";

var startup = new Builder()
    .SetWindowSizeInCells(SlopiaRootScreen.ScreenWidth, SlopiaRootScreen.ScreenHeight)
    .SetStartingScreen(_ => new SlopiaRootScreen(networkClient, playerName, serverUrl, autoConnect))
    .IsStartingScreenFocused(true)
    .ConfigureFonts(true);

Game.Create(startup);
Game.Instance.Run();
Game.Instance.Dispose();
