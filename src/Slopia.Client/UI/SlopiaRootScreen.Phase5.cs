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
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) { _raidCursor = (_raidCursor - 1 + count) % count; return true; }
            if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) { _raidCursor = (_raidCursor + 1) % count; return true; }
            if (keyboard.IsKeyPressed(Keys.Enter))
            {
                var raid = EndgameCatalog.Raids[_raidCursor];
                _network.EnqueueSend(new EnterRaidIntent(raid.Id));
                _overlay = ActiveOverlay.None;
                return true;
            }
        }
        else
        {
            var count = EndgameCatalog.DungeonTiers.Count;
            _dungeonCursor = Math.Clamp(_dungeonCursor, 0, count - 1);
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) { _dungeonCursor = (_dungeonCursor - 1 + count) % count; return true; }
            if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) { _dungeonCursor = (_dungeonCursor + 1) % count; return true; }
            if (keyboard.IsKeyPressed(Keys.Enter))
            {
                var tier = EndgameCatalog.DungeonTiers[_dungeonCursor];
                _network.EnqueueSend(new EnterDungeonIntent(tier.BracketMin, AsParty: true));
                _overlay = ActiveOverlay.None;
                return true;
            }
        }

        return false;
    }

    private void RenderDungeonsAndRaidsOverlay(ClientStateSnapshot state)
    {
        const int ox = MainPanelX;
        AsciiUiHelpers.DrawBox(this, ox, 0, 66, 36, "MASMORRAS TEMATICAS (Nv.1-100) & RAIDES DE CHEFES", QudTheme.BorderViolet);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.DungeonsAndRaids);

        if (state.InstanceState?.Instance is { } inst)
        {
            this.Print(ox + 2, 3, AsciiUiHelpers.Truncate($"INSTANCIA: {inst.Name} | Escala:{inst.DifficultyScale:F2}x | Inim:{inst.RemainingMonsters}", 62), QudTheme.AccentGold, QudTheme.PanelBg);
        }
        else
        {
            this.Print(ox + 2, 3, "Mundo aberto - clique numa Masmorra ou Raide (passe o mouse p/ ler tudo):", QudTheme.AccentCyan, QudTheme.PanelBg);
        }

        this.Print(ox + 2, 4, !_endgameFocusRaids ? "> MASMORRAS POR FAIXA DE 10 NIVEIS:" : "  MASMORRAS POR FAIXA DE 10 NIVEIS:", !_endgameFocusRaids ? QudTheme.AccentGold : QudTheme.TextMuted, QudTheme.PanelBg);
        for (var i = 0; i < EndgameCatalog.DungeonTiers.Count; i++)
        {
            var idx = i;
            var t = EndgameCatalog.DungeonTiers[idx];
            var hovered = AddRowHotspot(ox + 2, 5 + idx, 62, () =>
            {
                _endgameFocusRaids = false;
                _dungeonCursor = idx;
            }, $"[Masmorra Nv.{t.BracketMin}-{t.BracketMax}] {t.Name} | Chefe: {t.BossName} | {t.Lore}");
            var sel = !_endgameFocusRaids && idx == _dungeonCursor;
            var marker = sel ? ">" : " ";
            var line = $"{marker} Nv.{t.BracketMin,2}-{t.BracketMax,-3} {t.Name} ({t.BossName})";
            var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
            this.Print(ox + 2, 5 + idx, AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : QudTheme.TextPrimary, bg);
        }

        AsciiUiHelpers.DrawDivider(this, ox + 2, 16, 62);
        this.Print(ox + 2, 17, _endgameFocusRaids ? "> RAIDES DE CHEFES (4-8+ JOGADORES | TESOURO MITICO):" : "  RAIDES DE CHEFES (4-8+ JOGADORES | TESOURO MITICO):", _endgameFocusRaids ? QudTheme.AccentGold : QudTheme.AccentCrimson, QudTheme.PanelBg);

        for (var i = 0; i < EndgameCatalog.Raids.Count; i++)
        {
            var idx = i;
            var r = EndgameCatalog.Raids[idx];
            var prog = state.RaidProgress.FirstOrDefault(p => p.RaidId == r.Id);
            var clears = prog is { ClearsCount: > 0 } ? $" [Vit:{prog.ClearsCount}|{prog.BestClearSeconds}s]" : "";
            var hovered = AddRowHotspot(ox + 2, 19 + (idx * 2), 62, () =>
            {
                _endgameFocusRaids = true;
                _raidCursor = idx;
            }, $"[Raide Nv.{r.RecommendedLevel}] {r.Name} - Chefe: {r.BossName} ({r.Phases.Count} fases) | {r.Lore}");
            var sel = _endgameFocusRaids && idx == _raidCursor;
            var marker = sel ? ">" : " ";
            var line = $"{marker} [Nv.{r.RecommendedLevel,3}] {r.Name} - {r.BossName}{clears}";
            var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
            this.Print(ox + 2, 19 + (idx * 2), AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : QudTheme.AccentCrimson, bg);
            this.Print(ox + 4, 20 + (idx * 2), AsciiUiHelpers.Truncate($"Fases: {r.Phases.Count} | {r.Lore}", 60), QudTheme.TextDim, QudTheme.PanelBg);
        }

        // Descrição completa com Word-Wrap do item selecionado (sem "...")
        var selDesc = _endgameFocusRaids
            ? $"{EndgameCatalog.Raids[_raidCursor].Name}: {EndgameCatalog.Raids[_raidCursor].Lore}"
            : $"{EndgameCatalog.DungeonTiers[_dungeonCursor].Name}: {EndgameCatalog.DungeonTiers[_dungeonCursor].Lore}";
        AsciiUiHelpers.DrawDivider(this, ox + 2, 27, 62);
        AsciiUiHelpers.PrintWrapped(this, ox + 2, 28, 62, 2, selDesc, QudTheme.TextPrimary, QudTheme.PanelBg);

        // Botões de ação clicáveis
        AddButton(ox + 2, 31, _endgameFocusRaids ? "[ENTER] Entrar Raide" : "[ENTER] Entrar Masmorra", QudTheme.AccentEmerald, () =>
        {
            if (_endgameFocusRaids)
                _network.EnqueueSend(new EnterRaidIntent(EndgameCatalog.Raids[_raidCursor].Id));
            else
                _network.EnqueueSend(new EnterDungeonIntent(EndgameCatalog.DungeonTiers[_dungeonCursor].BracketMin, AsParty: true));
            _overlay = ActiveOverlay.None;
        });

        if (state.InstanceState?.Instance is not null)
        {
            AddButton(ox + 29, 31, "[X] Sair Instancia", QudTheme.AccentAmber, () =>
            {
                _network.EnqueueSend(new LeaveInstanceIntent());
                _overlay = ActiveOverlay.None;
            });
        }

        AddButton(ox + 52, 31, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
        this.Print(ox + 2, 34, "Em Raids: clique ou pressione [0] Interromper nos Telegraphs!", QudTheme.AccentGold, QudTheme.PanelBg);
    }
}
