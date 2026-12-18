using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;
using Slopia.Client.Graphics;
using Slopia.Client.Networking;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Client.UI;

public sealed partial class SlopiaRootScreen
{
    private int _journalTab; // 0 = Missoes Ativas/Concluidas | 1 = Quadro de Cacadas das Hunts
    private int _journalCursor;
    private int _bestiaryCursor;
    private BestiaryEntryDto? _previewBestiaryEntry;

    private bool HandleJournalKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape) || keyboard.IsKeyPressed(Keys.J))
        {
            _overlay = ActiveOverlay.None;
            return true;
        }
        if (keyboard.IsKeyPressed(Keys.Tab) || keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.Right))
        {
            _journalTab = _journalTab == 0 ? 1 : 0;
            _journalCursor = 0;
            return true;
        }
        var count = _journalTab == 0
            ? (state.JournalState?.ActiveQuests.Count ?? 0)
            : (state.JournalState?.AvailableBounties.Count ?? 0);
        if (count > 0)
        {
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) _journalCursor = (_journalCursor - 1 + count) % count;
            if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) _journalCursor = (_journalCursor + 1) % count;
            if (keyboard.IsKeyPressed(Keys.Enter))
            {
                if (_journalTab == 1 && state.JournalState is { } js)
                {
                    var b = js.AvailableBounties[Math.Clamp(_journalCursor, 0, js.AvailableBounties.Count - 1)];
                    _network.EnqueueSend(new RequestJournalAndBountiesIntent("accept_bounty", b.ContractId));
                }
                else if (_journalTab == 0 && state.JournalState is { } js0 && js0.ActiveQuests.Count > 0)
                {
                    var q = js0.ActiveQuests[Math.Clamp(_journalCursor, 0, js0.ActiveQuests.Count - 1)];
                    if (q.IsBountyContract && q.IsCompleted && !q.IsClaimed)
                        _network.EnqueueSend(new RequestJournalAndBountiesIntent("claim_bounty", q.QuestId));
                }
            }
        }
        return true;
    }

    private bool HandleBestiaryKeyboard(Keyboard keyboard, ClientStateSnapshot state)
    {
        if (keyboard.IsKeyPressed(Keys.Escape) || keyboard.IsKeyPressed(Keys.B))
        {
            _overlay = ActiveOverlay.None;
            return true;
        }
        var count = state.BestiaryState?.Entries.Count ?? 0;
        if (count > 0)
        {
            if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W)) _bestiaryCursor = (_bestiaryCursor - 1 + count) % count;
            if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S)) _bestiaryCursor = (_bestiaryCursor + 1) % count;
        }
        return true;
    }

    private void RenderJournalOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        var j = state.JournalState;
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, "DIARIO DE MISSOES & QUADRO DE CACADAS [J]", QudTheme.BorderGold);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.Journal);

        AddButton(ox + 2, 3, $"[1] Missoes ({j?.ActiveQuests.Count ?? 0})", _journalTab == 0 ? QudTheme.AccentGold : QudTheme.TextMuted, () => { _journalTab = 0; _journalCursor = 0; }, isActive: _journalTab == 0, fixedWidth: 22);
        AddButton(ox + 26, 3, $"[2] Quadro de Cacadas ({j?.AvailableBounties.Count ?? 0})", _journalTab == 1 ? QudTheme.AccentEmerald : QudTheme.TextMuted, () => { _journalTab = 1; _journalCursor = 0; }, isActive: _journalTab == 1, fixedWidth: 28);
        AsciiUiHelpers.DrawDivider(this, ox + 2, 5, 62);

        if (j is null)
        {
            this.Print(ox + 3, 7, "Carregando Diario de Missoes...", QudTheme.TextMuted, QudTheme.PanelBg);
            return;
        }

        if (_journalTab == 0)
        {
            this.Print(ox + 3, 6, "MISSOES & CONTRATOS ATIVOS:", QudTheme.AccentCyan, QudTheme.PanelBg);
            if (j.ActiveQuests.Count == 0)
            {
                this.Print(ox + 3, 8, "Nenhuma missao ativa. Aceite contratos na aba [2] Quadro de Cacadas!", QudTheme.TextDim, QudTheme.PanelBg);
            }
            else
            {
                var y = 7;
                for (var i = 0; i < Math.Min(8, j.ActiveQuests.Count); i++)
                {
                    var q = j.ActiveQuests[i];
                    var idx = i;
                    var sel = idx == _journalCursor;
                    var statusTag = q.IsCompleted ? "[PRONTA!]" : $"[{q.Progress}/{q.Goal}]";
                    var floorTag = TileGlyphs.FormatFloorLabel(q.FloorZ);
                    var line = $"{(sel ? ">" : " ")}{AsciiUiHelpers.Truncate(q.Title, 32)} {statusTag} ({floorTag})";
                    var hov = AddRowHotspot(ox + 3, y, 48, () => _journalCursor = idx,
                        $"{q.Title}\nFonte: {q.SourceName} | Hunt: {q.LocationLabel} ({floorTag})\nProgresso: {q.Progress}/{q.Goal}\nRecompensa: {q.RewardGold}g + {q.RewardXp} XP");
                    this.Print(ox + 3, y, AsciiUiHelpers.Truncate(line, 48).PadRight(48), q.IsCompleted ? QudTheme.AccentEmerald : QudTheme.TextPrimary, hov ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg));
                    if (q.IsBountyContract && q.IsCompleted && !q.IsClaimed)
                    {
                        var qId = q.QuestId;
                        AddButton(ox + 52, y, "Resgatar", QudTheme.AccentGold, () => _network.EnqueueSend(new RequestJournalAndBountiesIntent("claim_bounty", qId)), isActive: true, fixedWidth: 11);
                    }
                    y += 2;
                }
            }

            if (j.CompletedQuests.Count > 0)
            {
                AsciiUiHelpers.DrawDivider(this, ox + 2, 24, 62);
                this.Print(ox + 3, 25, $"CONCLUIDAS ({j.CompletedQuests.Count}):", QudTheme.AccentEmerald, QudTheme.PanelBg);
                for (var c = 0; c < Math.Min(4, j.CompletedQuests.Count); c++)
                    this.Print(ox + 4, 26 + c, AsciiUiHelpers.Truncate($"* {j.CompletedQuests[c].Title} (+{j.CompletedQuests[c].RewardGold}g)", 58), QudTheme.TextMuted, QudTheme.PanelBg);
            }
        }
        else
        {
            this.Print(ox + 3, 6, "CONTRATOS ROTATIVOS DAS HUNTS (Superficie + Subsolos Z=-1..-3):", QudTheme.AccentGold, QudTheme.PanelBg);
            var y = 8;
            for (var i = 0; i < Math.Min(6, j.AvailableBounties.Count); i++)
            {
                var b = j.AvailableBounties[i];
                var idx = i;
                var sel = idx == _journalCursor;
                var floorTag = TileGlyphs.FormatFloorLabel(b.FloorZ);
                this.Print(ox + 3, y, AsciiUiHelpers.Truncate($"{(sel ? ">" : " ")}{b.HuntName} ({floorTag} | Nv.{b.RecommendedLevel})", 46), QudTheme.AccentGold, sel ? QudTheme.SelectedBg : QudTheme.PanelBg);
                this.Print(ox + 4, y + 1, AsciiUiHelpers.Truncate($"Cacar {b.Goal}x {b.TargetSpecies} -> {b.RewardGold}g, {b.RewardXp} XP, +{b.RewardMaterials} Mat", 46), QudTheme.TextPrimary, QudTheme.PanelBg);
                var cid = b.ContractId;
                AddButton(ox + 51, y, b.IsAccepted ? "Aceito" : "Aceitar", b.IsAccepted ? QudTheme.TextDim : QudTheme.AccentEmerald, () =>
                {
                    if (!b.IsAccepted)
                        _network.EnqueueSend(new RequestJournalAndBountiesIntent("accept_bounty", cid));
                }, isActive: !b.IsAccepted, fixedWidth: 11);
                y += 4;
            }
        }

        if (!string.IsNullOrWhiteSpace(j.StatusNote))
            this.Print(ox + 3, 31, AsciiUiHelpers.Truncate(j.StatusNote, 60), QudTheme.AccentEmerald, QudTheme.PanelBg);
        AddButton(ox + 2, 33, "[J / ESC] Fechar Diario", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 24);
    }

    private void RenderBestiaryOverlay(ClientStateSnapshot state)
    {
        var ox = OverlayOriginX;
        var pw = OverlayStandardWidth;
        _bestiaryPreviewSurface.Position = new Point(FontSize.X * (ox + pw - 11), FontSize.Y * 3);
        var best = state.BestiaryState;
        var entries = best?.Entries ?? [];
        AsciiUiHelpers.DrawBox(this, ox, 0, pw, 36, $"ENCICLOPEDIA / BESTIARIO VIVO [B] ({entries.Count} ESPECIES)", QudTheme.BorderViolet);
        RenderOverlayNavBar(ox + 2, 1, ActiveOverlay.Bestiary);

        if (entries.Count == 0)
        {
            this.Print(ox + 4, 6, "Nenhuma criatura registrada ainda. Derrote monstros nas Hunts!", QudTheme.TextMuted, QudTheme.PanelBg);
            AddButton(ox + 2, 33, "[B / ESC] Fechar", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 18);
            return;
        }

        _bestiaryCursor = Math.Clamp(_bestiaryCursor, 0, entries.Count - 1);

        // Lista de espécies encontradas (Esquerda)
        this.Print(ox + 2, 3, "ESPECIES ENCONTRADAS:", QudTheme.AccentCyan, QudTheme.PanelBg);
        for (var i = 0; i < Math.Min(26, entries.Count); i++)
        {
            var e = entries[i];
            var idx = i;
            var sel = idx == _bestiaryCursor;
            var star = e.MasteryTier >= 2 ? "**" : (e.MasteryTier == 1 ? "* " : "  ");
            var line = $"{(sel ? ">" : " ")}{star}{AsciiUiHelpers.Truncate(e.SpeciesName, 17),-17} ({e.KillCount})";
            var hov = AddRowHotspot(ox + 2, 4 + i, 27, () => _bestiaryCursor = idx, $"{e.SpeciesName} — {e.KillCount} abates (Maestria Grau {e.MasteryTier})");
            this.Print(ox + 2, 4 + i, AsciiUiHelpers.Truncate(line, 27).PadRight(27), e.MasteryTier > 0 ? QudTheme.AccentGold : QudTheme.TextPrimary, hov ? QudTheme.HoverBg : (sel ? QudTheme.SelectedBg : QudTheme.PanelBg));
        }

        // Detalhes + Sprite GPU Real do TibiaCreatureAtlas (Direita)
        var selected = entries[_bestiaryCursor];
        _previewBestiaryEntry = selected;
        _bestiaryPreviewSurface.IsVisible = true;

        var dx = ox + 31;
        this.Print(dx, 3, AsciiUiHelpers.Truncate(selected.SpeciesName, 22), QudTheme.AccentGold, QudTheme.PanelBg);
        this.Print(dx, 4, $"Bioma: {AsciiUiHelpers.Truncate(FormatBiomeLabel(selected.NativeBiome), 15)}", QudTheme.AccentCyan, QudTheme.PanelBg);
        this.Print(dx, 5, $"Hunt: {AsciiUiHelpers.Truncate(selected.HuntName, 16)}", QudTheme.TextMuted, QudTheme.PanelBg);

        AsciiUiHelpers.DrawDivider(this, dx, 8, 32);
        var nextGoal = selected.KillCount < 25 ? 25 : 100;
        this.Print(dx, 9, $"Abates: {selected.KillCount} | Maestria Grau {selected.MasteryTier}/2", QudTheme.AccentGold, QudTheme.PanelBg);
        AsciiUiHelpers.DrawBar(this, dx, 10, 26, Math.Min(selected.KillCount, nextGoal), nextGoal, QudTheme.AccentEmerald, QudTheme.VoidBg);
        this.Print(dx, 12, $"Bonus Atual: +{selected.BonusDamagePercent:F0}% Dano | +{selected.BonusLootPercent:F0}% Loot", selected.MasteryTier > 0 ? QudTheme.AccentEmerald : QudTheme.TextDim, QudTheme.PanelBg);
        this.Print(dx, 13, "Marcos: 25 abates (+5%) | 100 (+10%)", QudTheme.TextDim, QudTheme.PanelBg);

        AsciiUiHelpers.DrawDivider(this, dx, 15, 32);
        this.Print(dx, 16, "HABILIDADES CONHECIDAS:", QudTheme.AccentMagenta, QudTheme.PanelBg);
        for (var s = 0; s < Math.Min(5, selected.KnownSkills.Count); s++)
            this.Print(dx + 1, 17 + s, AsciiUiHelpers.Truncate($"* {selected.KnownSkills[s]}", 31), QudTheme.TextPrimary, QudTheme.PanelBg);

        this.Print(dx, 23, "TABELA DE DROPS:", QudTheme.AccentGold, QudTheme.PanelBg);
        AsciiUiHelpers.PrintWrapped(this, dx, 24, 32, 4, selected.DropSummary, QudTheme.TextMuted, QudTheme.PanelBg);

        AddButton(ox + 2, 33, "[B / ESC] Fechar Bestiario", QudTheme.TextMuted, () => _overlay = ActiveOverlay.None, fixedWidth: 26);
    }

    private void DrawBestiaryMonsterPreview(Microsoft.Xna.Framework.Graphics.SpriteBatch sb, int pixelWidth, int pixelHeight)
    {
        if (_previewBestiaryEntry is null || pixelWidth <= 0 || pixelHeight <= 0)
            return;

        var white = _tibiaGfx.Terrain.WhitePixelTexture;
        sb.Draw(white, new Microsoft.Xna.Framework.Rectangle(0, 0, pixelWidth, pixelHeight), new Microsoft.Xna.Framework.Color(14, 16, 28, 245));
        var kind = TibiaCreatureAtlas.PickMonsterSprite(_previewBestiaryEntry.SpeciesName, _previewBestiaryEntry.Glyph);
        var frame = (int)(_elapsedSeconds * 4.0) & 3;
        var (tex, src, fx) = _tibiaGfx.Creatures.GetMonsterDirectionalSprite(kind, FacingDirection.South, frame);
        var pad = 4;
        var dst = new Microsoft.Xna.Framework.Rectangle(pad, pad, Math.Max(16, pixelWidth - pad * 2), Math.Max(16, pixelHeight - pad * 2));
        sb.Draw(tex, dst, src, Microsoft.Xna.Framework.Color.White, 0f, Microsoft.Xna.Framework.Vector2.Zero, fx, 0f);
    }
}
