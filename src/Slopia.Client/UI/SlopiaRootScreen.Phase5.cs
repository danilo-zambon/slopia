using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Networking;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.UI;

public sealed partial class SlopiaRootScreen
{
    private bool HandleDungeonsAndRaidsKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.M))
        {
            _overlay = ActiveOverlay.None;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Tab))
        {
            _endgameFocusRaids = !_endgameFocusRaids;
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.X) && state.InstanceState?.Instance is not null)
        {
            _network.EnqueueSend(new LeaveInstanceIntent());
            _overlay = ActiveOverlay.None;
            return true;
        }

        if (_endgameFocusRaids)
        {
            var count = EndgameCatalog.Raids.Count;
            _raidCursor = Math.Clamp(_raidCursor, 0, count - 1);
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
                _raidCursor = (_raidCursor - 1 + count) % count;
            else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
                _raidCursor = (_raidCursor + 1) % count;
            else if (keyboard.IsKeyPressed(Keys.Enter))
            {
                var raid = EndgameCatalog.Raids[_raidCursor];
                _network.EnqueueSend(new EnterRaidIntent(raid.Id));
                _overlay = ActiveOverlay.None;
            }
        }
        else
        {
            var count = EndgameCatalog.DungeonTiers.Count;
            _dungeonCursor = Math.Clamp(_dungeonCursor, 0, count - 1);
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
                _dungeonCursor = (_dungeonCursor - 1 + count) % count;
            else if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
                _dungeonCursor = (_dungeonCursor + 1) % count;
            else if (keyboard.IsKeyPressed(Keys.Enter))
            {
                var tier = EndgameCatalog.DungeonTiers[_dungeonCursor];
                _network.EnqueueSend(new EnterDungeonIntent(tier.BracketMin, AsParty: true));
                _overlay = ActiveOverlay.None;
            }
        }

        return true;
    }

    private void RenderDungeonsAndRaidsOverlay(ClientStateSnapshot state)
    {
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "MASMORRAS TEMATICAS (Lv 1-100) & RAIDS ENDGAME [TAB troca]", Color.MediumOrchid);

        if (state.InstanceState?.Instance is { } inst)
        {
            this.Print(2, 2, AsciiUiHelpers.Truncate($"INSTANCIA ATIVA: {inst.Name} | Escala:{inst.DifficultyScale:F2}x", 62), Color.Yellow);
            this.Print(2, 3, $"Inimigos restantes: {inst.RemainingMonsters} | Boss derrotado: {(inst.BossDefeated ? "SIM" : "NAO")} | [X] Sair", Color.LimeGreen);
        }
        else
        {
            this.Print(2, 2, "Voce esta no Overworld. Entre solo ou com sua Party inteira!", Color.LightSteelBlue);
        }

        this.Print(2, 5, !_endgameFocusRaids ? "> MASMORRAS POR FAIXA DE 10 NIVEIS ([ENTER] entrar):" : "  MASMORRAS POR FAIXA DE 10 NIVEIS:", !_endgameFocusRaids ? Color.Yellow : Color.Gray);
        for (var i = 0; i < EndgameCatalog.DungeonTiers.Count; i++)
        {
            var t = EndgameCatalog.DungeonTiers[i];
            var sel = !_endgameFocusRaids && i == _dungeonCursor;
            var marker = sel ? ">" : " ";
            var line = $"{marker} Lv.{t.BracketMin,2}-{t.BracketMax,-3} {t.Name} (Boss: {t.BossName})";
            this.Print(2, 6 + i, AsciiUiHelpers.Truncate(line, 62), sel ? Color.Yellow : Color.White);
        }

        this.Print(2, 17, new string('-', 62), Color.DarkGray);
        this.Print(2, 18, _endgameFocusRaids ? "> RAIDS ENDGAME (4-8+ JOGADORES | LOOT MITICO):" : "  RAIDS ENDGAME (4-8+ JOGADORES | LOOT MITICO):", _endgameFocusRaids ? Color.Yellow : Color.Crimson);

        for (var i = 0; i < EndgameCatalog.Raids.Count; i++)
        {
            var r = EndgameCatalog.Raids[i];
            var prog = state.RaidProgress.FirstOrDefault(p => p.RaidId == r.Id);
            var clears = prog is { ClearsCount: > 0 } ? $" [Clears:{prog.ClearsCount} | {prog.BestClearSeconds}s]" : "";
            var sel = _endgameFocusRaids && i == _raidCursor;
            var marker = sel ? ">" : " ";
            var line = $"{marker} [Lv.{r.RecommendedLevel,3}] {r.Name} - {r.BossName}{clears}";
            this.Print(2, 20 + (i * 2), AsciiUiHelpers.Truncate(line, 62), sel ? Color.Yellow : Color.Crimson);
            this.Print(4, 21 + (i * 2), AsciiUiHelpers.Truncate($"Fases: {r.Phases.Count} | {r.Lore}", 60), Color.DarkGray);
        }

        this.Print(2, 32, "Em Raids: use [0] Interromper durante Telegraphs [CONJURANDO]!", Color.Gold);
        this.Print(2, 34, "[TAB] Masmorras/Raids [ENTER] Entrar [X] Sair Instancia [ESC] Voltar", Color.Gray);
    }
}
