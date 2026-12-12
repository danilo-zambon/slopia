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
        AsciiUiHelpers.DrawBox(this, 0, 0, 66, 36, "MASMORRAS TEMATICAS (Nv.1-100) & RAIDES DE CHEFES", QudTheme.BorderViolet);

        if (state.InstanceState?.Instance is { } inst)
        {
            this.Print(2, 2, AsciiUiHelpers.Truncate($"INSTANCIA ATIVA: {inst.Name} | Escala:{inst.DifficultyScale:F2}x", 62), QudTheme.AccentGold, QudTheme.PanelBg);
            this.Print(2, 3, $"Inimigos: {inst.RemainingMonsters} | Chefe derrotado: {(inst.BossDefeated ? "SIM" : "NAO")}", QudTheme.AccentEmerald, QudTheme.PanelBg);
        }
        else
        {
            this.Print(2, 2, "Mundo aberto ativo - clique numa Masmorra ou Raide para entrar!", QudTheme.AccentCyan, QudTheme.PanelBg);
        }

        this.Print(2, 5, !_endgameFocusRaids ? "> MASMORRAS POR FAIXA DE 10 NIVEIS:" : "  MASMORRAS POR FAIXA DE 10 NIVEIS:", !_endgameFocusRaids ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        for (var i = 0; i < EndgameCatalog.DungeonTiers.Count; i++)
        {
            var idx = i;
            var t = EndgameCatalog.DungeonTiers[idx];
            var hovered = AddRowHotspot(2, 6 + idx, 62, () =>
            {
                _endgameFocusRaids = false;
                _dungeonCursor = idx;
            }, $"{t.Lore} (Chefe: {t.BossName})");
            var sel = !_endgameFocusRaids && idx == _dungeonCursor;
            var marker = sel ? ">" : " ";
            var line = $"{marker} Nv.{t.BracketMin,2}-{t.BracketMax,-3} {t.Name} ({t.BossName})";
            var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
            this.Print(2, 6 + idx, AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : QudTheme.TextPrimary, bg);
        }

        AsciiUiHelpers.DrawDivider(this, 2, 17, 62);
        this.Print(2, 18, _endgameFocusRaids ? "> RAIDES DE CHEFES (4-8+ JOGADORES | TESOURO MITICO):" : "  RAIDES DE CHEFES (4-8+ JOGADORES | TESOURO MITICO):", _endgameFocusRaids ? QudTheme.AccentGold : QudTheme.AccentCrimson, QudTheme.PanelBg);

        for (var i = 0; i < EndgameCatalog.Raids.Count; i++)
        {
            var idx = i;
            var r = EndgameCatalog.Raids[idx];
            var prog = state.RaidProgress.FirstOrDefault(p => p.RaidId == r.Id);
            var clears = prog is { ClearsCount: > 0 } ? $" [Vitorias:{prog.ClearsCount}|{prog.BestClearSeconds}s]" : "";
            var hovered = AddRowHotspot(2, 20 + (idx * 2), 62, () =>
            {
                _endgameFocusRaids = true;
                _raidCursor = idx;
            }, $"{r.Lore}");
            var sel = _endgameFocusRaids && idx == _raidCursor;
            var marker = sel ? ">" : " ";
            var line = $"{marker} [Nv.{r.RecommendedLevel,3}] {r.Name} - {r.BossName}{clears}";
            var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
            this.Print(2, 20 + (idx * 2), AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : QudTheme.AccentCrimson, bg);
            this.Print(4, 21 + (idx * 2), AsciiUiHelpers.Truncate($"Fases: {r.Phases.Count} | {r.Lore}", 60), QudTheme.TextDim, QudTheme.PanelBg);
        }

        // Botões de ação clicáveis
        AddButton(2, 31, _endgameFocusRaids ? "[ENTER] Entrar Raide" : "[ENTER] Entrar Masmorra", QudTheme.AccentEmerald, () =>
        {
            if (_endgameFocusRaids)
                _network.EnqueueSend(new EnterRaidIntent(EndgameCatalog.Raids[_raidCursor].Id));
            else
                _network.EnqueueSend(new EnterDungeonIntent(EndgameCatalog.DungeonTiers[_dungeonCursor].BracketMin, AsParty: true));
            _overlay = ActiveOverlay.None;
        });

        if (state.InstanceState?.Instance is not null)
        {
            AddButton(29, 31, "[X] Sair Instancia", QudTheme.AccentAmber, () =>
            {
                _network.EnqueueSend(new LeaveInstanceIntent());
                _overlay = ActiveOverlay.None;
            });
        }

        AddButton(52, 31, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
        this.Print(2, 34, "Em Raids: clique ou pressione [0] Interromper nos Telegraphs!", QudTheme.AccentGold, QudTheme.PanelBg);
    }
}
