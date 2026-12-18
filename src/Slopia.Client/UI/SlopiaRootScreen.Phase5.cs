using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Networking;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.UI;

public sealed partial class SlopiaRootScreen
{
    private int _waystoneCursor;
    private int _deathRespawnCursor;

    // ===================== TELA DE WAYSTONES (TELEPORTE ESTILO MINECRAFT) =====================

    private bool HandleWaystonesKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.M))
        {
            _overlay = ActiveOverlay.None;
            return true;
        }

        var list = state.DiscoveredWaystones;
        if (list.Count == 0)
            return false;

        _waystoneCursor = Math.Clamp(_waystoneCursor, 0, list.Count - 1);
        if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
        {
            _waystoneCursor = (_waystoneCursor - 1 + list.Count) % list.Count;
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
        {
            _waystoneCursor = (_waystoneCursor + 1) % list.Count;
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.E))
        {
            var ws = list[_waystoneCursor];
            _network.EnqueueSend(new TeleportWaystoneIntent(ws.Id));
            _overlay = ActiveOverlay.None;
            return true;
        }

        return false;
    }

    private void RenderWaystonesOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, "WAYSTONES - PEDRAS DE TELEPORTE DESCOBERTAS", QudTheme.BorderBright);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.Waystones);

        var list = state.DiscoveredWaystones;
        var nearWs = state.NearWaystone;
        var costText = nearWs
            ? "SINTONIZADO A UMA WAYSTONE: Teleporte GRATUITO (0g)!"
            : "Viagem rapida remota: 25g (ou encoste numa Waystone para viajar gratis!)";
        this.Print(ox + 2, 3, AsciiUiHelpers.Truncate(costText, 62), nearWs ? QudTheme.AccentEmerald : QudTheme.AccentGold, QudTheme.PanelBg);

        var cityCount = list.Count(w => w.Kind == WaystoneKind.City);
        var dngCount = list.Count(w => w.Kind == WaystoneKind.Dungeon);
        var raidCount = list.Count(w => w.Kind == WaystoneKind.Raid);
        var lmCount = list.Count(w => w.Kind == WaystoneKind.Landmark);
        this.Print(ox + 2, 4, $"Descobertas: {list.Count} (Cid:{cityCount} | Masm:{dngCount} | Raides:{raidCount} | Marcos:{lmCount})", QudTheme.AccentCyan, QudTheme.PanelBg);
        AsciiUiHelpers.DrawDivider(this, ox + 2, 5, 62);

        if (list.Count == 0)
        {
            this.Print(ox + 4, 8, "Explore o mundo para descobrir Pedras de Teleporte (W)!", QudTheme.TextMuted, QudTheme.PanelBg);
        }
        else
        {
            _waystoneCursor = Math.Clamp(_waystoneCursor, 0, list.Count - 1);
            const int visibleRows = 17;
            var start = Math.Max(0, _waystoneCursor - (visibleRows / 2));
            if (start + visibleRows > list.Count)
                start = Math.Max(0, list.Count - visibleRows);
            var end = Math.Min(list.Count, start + visibleRows);

            for (var i = start; i < end; i++)
            {
                var idx = i;
                var ws = list[idx];
                var rowY = 6 + (i - start);
                var (tag, kindCol) = ws.Kind switch
                {
                    WaystoneKind.City => ("[CID]", QudTheme.AccentEmerald),
                    WaystoneKind.Dungeon => ("[MAS]", QudTheme.AccentMagenta),
                    WaystoneKind.Raid => ("[RAI]", QudTheme.AccentCrimson),
                    _ => ("[MRC]", QudTheme.AccentGold)
                };

                var sel = idx == _waystoneCursor;
                var tip = $"{tag} {ws.Name} | Coord: ({ws.X},{ws.Y},Z:{ws.Z}) | Nv.Rec: {ws.RecommendedLevel} — Clique para selecionar ou [ENTER] para teleportar";
                var hovered = AddRowHotspot(ox + 2, rowY, 62, () =>
                {
                    if (_waystoneCursor == idx)
                    {
                        _network.EnqueueSend(new TeleportWaystoneIntent(ws.Id));
                        _overlay = ActiveOverlay.None;
                    }
                    else
                    {
                        _waystoneCursor = idx;
                    }
                }, tip);

                var bg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
                var line = $"{(sel ? ">" : " ")}{tag} {AsciiUiHelpers.Truncate(ws.Name, 36),-36} ({ws.X,4},{ws.Y,4}) Nv.{ws.RecommendedLevel,-3}";
                this.Print(ox + 2, rowY, AsciiUiHelpers.Truncate(line, 62).PadRight(62), sel ? QudTheme.AccentGold : kindCol, bg);
            }

            var selected = list[_waystoneCursor];
            AsciiUiHelpers.DrawDivider(this, ox + 2, 24, 62);
            this.Print(ox + 2, 25, AsciiUiHelpers.Truncate($"Destino: {selected.Name}", 62), QudTheme.AccentGold, QudTheme.PanelBg);
            this.Print(ox + 2, 26, $"Posicao: ({selected.X}, {selected.Y}) | {TileGlyphs.FormatFloorLabel(selected.Z)} | Nv.Rec: {selected.RecommendedLevel}", QudTheme.AccentCyan, QudTheme.PanelBg);
            AsciiUiHelpers.PrintWrapped(
                this, ox + 2, 28, 62, 2,
                "Cidades, Masmorras e Raides estao integradas ao mapa aberto. Aproxime-se de uma Waystone (W) para sintoniza-la!",
                QudTheme.TextMuted, QudTheme.PanelBg);

            AddButton(ox + 2, 31, nearWs ? "[ENTER] Teleportar (Gratis)" : "[ENTER] Teleportar (25g)", QudTheme.AccentEmerald, () =>
            {
                _network.EnqueueSend(new TeleportWaystoneIntent(selected.Id));
                _overlay = ActiveOverlay.None;
            }, fixedWidth: 32);
        }

        AddButton(ox + 52, 31, "[ESC] Sair", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None);
        this.Print(ox + 2, 34, "[Setas/Scroll] Escolher | [ENTER/2x Clique] Teleportar | [M/ESC] Fechar", QudTheme.TextDim, QudTheme.PanelBg);
    }

    // ===================== TELA DE MORTE (DEDICADA) =====================

    private bool HandleDeathScreenKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        var death = state.PendingDeath;
        if (death is null)
        {
            _overlay = ActiveOverlay.None;
            return true;
        }

        var options = death.RespawnOptions;
        if (options.Count > 0)
        {
            _deathRespawnCursor = Math.Clamp(_deathRespawnCursor, 0, options.Count - 1);
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
            {
                _deathRespawnCursor = (_deathRespawnCursor - 1 + options.Count) % options.Count;
                return true;
            }
            if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
            {
                _deathRespawnCursor = (_deathRespawnCursor + 1) % options.Count;
                return true;
            }
        }

        if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.Space) || keyboard.IsKeyPressed(Keys.R))
        {
            var chosenId = options.Count > 0 ? options[_deathRespawnCursor].Id : null;
            _network.EnqueueSend(new RespawnIntent(chosenId));
            return true;
        }

        return true;
    }

    private void RenderDeathScreenOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        var death = state.PendingDeath;
        if (death is null)
        {
            _overlay = ActiveOverlay.None;
            return;
        }

        var bg = new Color(18, 8, 12);
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, "VOCE MORREU - TELA DE MORTE", QudTheme.BorderCrimson, bg);

        this.Print(ox + 4, 2, " __   __ ___   ___ ___   __  __  ___  ___  ___  ___ _   _ ", QudTheme.AccentCrimson, bg);
        this.Print(ox + 4, 3, " \\ \\ / // _ \\ / __| __| |  \\/  |/ _ \\| _ \\| _ \\| __| | | |", QudTheme.AccentCrimson, bg);
        this.Print(ox + 4, 4, "  \\ V /| (_) | (__| _|  | |\\/| | (_) |   /|   /| _|| |_| |", QudTheme.BorderCrimson, bg);
        this.Print(ox + 4, 5, "   \\_/  \\___/ \\___|___| |_|  |_|\\___/|_|_\\|_|_\\|___|\\___/ ", QudTheme.AccentAmber, bg);
        this.Print(ox + 16, 7, "===  SUA JORNADA FOI INTERROMPIDA  ===", QudTheme.AccentGold, bg);

        AsciiUiHelpers.DrawDivider(this, ox + 2, 9, 62);

        this.Print(ox + 4, 10, $"Causa:   {AsciiUiHelpers.Truncate(death.CauseOfDeath, 50)}", QudTheme.TextPrimary, bg);
        this.Print(ox + 4, 11, $"Algoz:   {AsciiUiHelpers.Truncate(death.KillerName, 50)}", QudTheme.AccentCrimson, bg);
        this.Print(ox + 4, 12, $"Local:   {AsciiUiHelpers.Truncate(death.DeathRegionName, 34)} ({death.DeathX},{death.DeathY},Z:{death.DeathZ})", QudTheme.AccentCyan, bg);

        AsciiUiHelpers.DrawDivider(this, ox + 2, 14, 62);
        this.Print(ox + 4, 15, "PENALIDADES DA MORTE:", QudTheme.AccentGold, bg);

        if (death.IsPvpDeath)
        {
            this.Print(ox + 6, 16, $"- Ouro deixado no Corpse Container (%): -{death.GoldLost}g", QudTheme.AccentCrimson, bg);
            this.Print(ox + 6, 17, $"- Itens deixados no Corpse Container (%): {death.ItemsDroppedCount} item(ns)", QudTheme.AccentCrimson, bg);
            if (death.AmuletSavedEquipment)
            {
                this.Print(ox + 6, 18, "* Amuleto de Protecao salvou 100% dos seus equipamentos!", QudTheme.AccentEmerald, bg);
            }
        }
        else
        {
            this.Print(ox + 6, 16, $"- Experiencia perdida (20% do nivel atual): -{death.XpLost} EXP", QudTheme.AccentAmber, bg);
            this.Print(ox + 6, 17, $"- Ouro perdido (15% carregado):             -{death.GoldLost}g", QudTheme.AccentAmber, bg);
            this.Print(ox + 6, 18, "* Seus equipamentos e mochila permaneceram intactos!", QudTheme.AccentEmerald, bg);
        }

        AsciiUiHelpers.DrawDivider(this, ox + 2, 20, 62);
        this.Print(ox + 4, 21, "ESCOLHA ONDE REVIVER (CIDADES DESCOBERTAS):", QudTheme.AccentCyan, bg);

        var options = death.RespawnOptions;
        if (options.Count > 0)
        {
            _deathRespawnCursor = Math.Clamp(_deathRespawnCursor, 0, options.Count - 1);
            for (var i = 0; i < Math.Min(5, options.Count); i++)
            {
                var idx = i;
                var opt = options[idx];
                var sel = idx == _deathRespawnCursor;
                var rowY = 23 + i;
                var hovered = AddRowHotspot(ox + 4, rowY, 58, () => _deathRespawnCursor = idx, $"Reviver na cidade segura {opt.Name} com 50% de Vida e Mana");
                var rowBg = hovered ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : bg);
                var line = $"{(sel ? ">" : " ")} [CIDADE] {opt.Name} ({opt.X},{opt.Y})";
                this.Print(ox + 4, rowY, AsciiUiHelpers.Truncate(line, 58).PadRight(58), sel ? QudTheme.AccentGold : QudTheme.TextPrimary, rowBg);
            }
        }

        var chosen = options.Count > 0 ? options[_deathRespawnCursor] : null;
        var reviveLabel = chosen is not null ? $"[ENTER] REVIVER EM {AsciiUiHelpers.Truncate(chosen.Name.ToUpperInvariant(), 24)}" : "[ENTER] REVIVER NA VILA DE SLOPIA";
        AddButton(ox + 10, 30, reviveLabel, QudTheme.AccentEmerald, () =>
        {
            _network.EnqueueSend(new RespawnIntent(chosen?.Id));
        }, isActive: true, fixedWidth: 46, tooltip: "Reviver com 50% de Vida e Mana na cidade segura selecionada");

        this.Print(ox + 4, 33, "[Setas] Escolher cidade | [ENTER / R / Clique] Reviver em seguranca", QudTheme.TextMuted, bg);
    }
}
