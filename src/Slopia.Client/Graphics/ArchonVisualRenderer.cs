using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.UI;
using Slopia.Contracts;

namespace Slopia.Client.Graphics;

/// <summary>
/// Renderizador dedicado do Arconte da Origem (Soberano Primordial):
/// - Identidade visual multicromática, halo rúnico mandala, 9 Gudōdama orbitais, película Existência Inviolável, contorno fantasma Véu do Inexistente;
/// - Buracos negros (Horizonte de Eventos), Ninhos de Micélio, Chuva de Dragões Celestiais, 10 Calamidades, Retaliação x7;
/// - Fios de marionete & banner "SUA VONTADE PERTENCE AO ARCONTE", Sentença Absoluta (cadeado + contador 60s), 5 estágios da Chama Eterna;
/// - Tempo Zero (tela cinza-azul + relógio gigante + selo de dano acumulado), Reversão (sépia), Big Bang (colapso -> branco -> onda multicromática);
/// - Roleta do Destino rápida (0,35s), barra dourada 5:00 da Bênção dos Panteões e Barra Condicional Seis Caminhos (Alt+1..9).
/// </summary>
public static class ArchonVisualRenderer
{
    public static readonly (ArchonSubActionKind Action, string ShortLabel, string Tooltip, Color Accent)[] SixPathsBarButtons =
    [
        (ArchonSubActionKind.SixPathsYangHealTouch,    "1:SOL",    "Alt+1 Toque Solar (Yang): cura 100%, limpa debuffs e salva/revive", new Color(250, 204, 21)),
        (ArchonSubActionKind.SixPathsAmenotejikaraSwap,"2:TROCA",  "Alt+2 Amenotejikara: troca espaco-tempo instantanea", new Color(192, 132, 252)),
        (ArchonSubActionKind.SixPathsRinneganGenjutsu, "3:ILUSAO", "Alt+3 Genjutsu dos Seis Aneis: paralisa alvo (incl. chefes)", new Color(168, 85, 247)),
        (ArchonSubActionKind.SixPathsDevaShinraTensei, "4:REPELE", "Alt+4 Caminho Deva (Shinra): repele tudo em area", new Color(249, 115, 22)),
        (ArchonSubActionKind.SixPathsDevaBanshoTenin,  "5:PUXA",   "Alt+5 Caminho Deva (Bansho): puxa alvo ate voce", new Color(251, 146, 60)),
        (ArchonSubActionKind.SixPathsPretaAbsorb,      "6:ABSORV", "Alt+6 Caminho Preta: absorve qualquer energia/skill", new Color(56, 189, 248)),
        (ArchonSubActionKind.SixPathsFourPathsPulse,   "7:4CAM",   "Alt+7 Naraka/Humano/Animal/Asura: cura, alma, besta e barragem", new Color(74, 222, 128)),
        (ArchonSubActionKind.SixPathsSusanooIndraArrow,"8:COLOSS", "Alt+8 Colosso Purpura + Flecha Relampago (ataque maximo Yin)", new Color(139, 92, 246)),
        (ArchonSubActionKind.SixPathsChibakuTensei,    "9:SELO",   "Alt+9 Selo Planetario Sol-Lua (Chibaku Tensei): sela alvo/chefe!", new Color(244, 63, 94))
    ];

    public static Color SampleMultichromaticEnergy(double tSec, double phaseOffset = 0.0)
    {
        // Alterna entre azul, roxo-escuro, dourado, verde, vermelho e branco puro
        Color[] palette =
        [
            new(56, 189, 248),  // Azul
            new(147, 51, 234),  // Roxo-escuro
            new(250, 204, 21),  // Dourado
            new(74, 222, 128),  // Verde vital
            new(239, 68, 68),   // Vermelho
            new(255, 255, 255)  // Branco puro
        ];
        var v = ((tSec * 1.4) + phaseOffset) % palette.Length;
        if (v < 0) v += palette.Length;
        var idx = (int)v;
        var next = (idx + 1) % palette.Length;
        return Color.Lerp(palette[idx], palette[next], (float)(v - idx));
    }

    public static void DrawUnderEntities(
        SpriteBatch sb,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int selfZ,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        int tilePx,
        double nowSec)
    {
        var st = hud.ArchonState;
        if (st is null) return;

        // 1. Ninhos fúngicos bioluminescentes (Skill 5 — Micélio Primordial)
        foreach (var nest in st.MyceliumNests)
        {
            if (nest.Position.Z != selfZ) continue;
            var cx = (nest.Position.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (nest.Position.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            if (cx < -tilePx || cy < -tilePx || cx > mapW + tilePx || cy > mapH + tilePx) continue;

            var pulse = 0.72f + (0.28f * MathF.Sin((float)(nowSec * 3.8 + nest.Position.X)));
            var rad = (int)(tilePx * (0.65f + (nest.Stage * 0.18f)));
            sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - rad), (int)(cy - rad), rad * 2, rad * 2), new Color(108, 43, 217) * (0.34f * pulse));
            sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - rad), (int)(cy - rad), rad * 2, rad * 2), new Color(74, 222, 128) * (0.72f * pulse));
        }

        // 2. Aura de Decreto de Submissão (ondas douradas concêntricas) e Chama Eterna (chão aquecido)
        if (hud.Entities.TryGetValue(hud.SelfEntityId, out var self) && self.LogicalPos.Z == selfZ)
        {
            var sx = (self.RenderPos.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var sy = (self.RenderPos.Y * tilePx) - camTopPx + (tilePx * 0.5f);

            if (st.SelfHasSubmissionAuraActive)
            {
                for (var r = 0; r < 3; r++)
                {
                    var waveT = (float)((nowSec * 0.55 + r * 0.33) % 1.0);
                    var rad = (int)((1.2f + waveT * 11.0f) * tilePx);
                    var alpha = (1f - waveT) * 0.45f;
                    sb.Draw(sprites.CircleRing, new Rectangle((int)(sx - rad), (int)(sy - rad), rad * 2, rad * 2), new Color(253, 224, 71) * alpha);
                }
            }
            if (st.SelfHasEternalFlameAuraActive)
            {
                var rad = (int)(9.8f * tilePx);
                var p = 0.20f + 0.08f * MathF.Sin((float)nowSec * 5f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(sx - rad), (int)(sy - rad), rad * 2, rad * 2), new Color(249, 115, 22) * p);
            }
        }

        // 3. Buracos Negros (Skill 15 — Horizonte de Eventos)
        foreach (var bh in st.BlackHoles)
        {
            if (bh.Center.Z != selfZ) continue;
            var cx = (bh.Center.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (bh.Center.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            if (cx < -tilePx * 4 || cy < -tilePx * 4 || cx > mapW + tilePx * 4 || cy > mapH + tilePx * 4) continue;

            // Lente gravitacional + disco de acreção giratório (laranja, branco, roxo)
            var outerR = (int)(tilePx * 2.4f);
            var midR = (int)(tilePx * 1.55f);
            var coreR = (int)(tilePx * 0.85f);
            var pulse = 0.90f + (0.10f * MathF.Sin((float)nowSec * 8f));
            sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - outerR), (int)(cy - outerR), outerR * 2, outerR * 2), new Color(192, 132, 252) * (0.65f * pulse));
            sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - midR), (int)(cy - midR), midR * 2, midR * 2), new Color(249, 115, 22) * (0.90f * pulse));
            sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - coreR), (int)(cy - coreR), coreR * 2, coreR * 2), Color.Black * 0.98f);
            sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - coreR - 2), (int)(cy - coreR - 2), (coreR + 2) * 2, (coreR + 2) * 2), Color.White * 0.90f);
        }
    }

    public static void DrawOverEntitiesAndWorld(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int selfZ,
        int camLeftPx,
        int camTopPx,
        int mapW,
        int mapH,
        int tilePx,
        double nowSec)
    {
        var st = hud.ArchonState;
        if (st is null) return;

        // 1. Pulsos ativos: 10 Calamidades (0..9), Dragões Celestiais (10), Retaliação x7 (11), Biomassa (12)
        foreach (var pulse in st.ActivePulses)
        {
            if (pulse.Target.Z != selfZ) continue;
            var tx = (pulse.Target.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var ty = (pulse.Target.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            var ox = (pulse.Origin.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var oy = (pulse.Origin.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            var col = NpcShopModalController.ParseHexColor(pulse.ColorHex ?? "#FACC15", new Color(250, 204, 21));

            if (pulse.Kind == 10) // Chuva de Dragões Celestiais (mergulho diagonal dourado!)
            {
                var start = new Vector2(tx - tilePx * 1.4f, ty - tilePx * 3.0f);
                var end = new Vector2(tx, ty);
                DrawGlowingBeam(sb, sprites, start, end, new Color(250, 204, 21), 7f);
                var r = (int)(tilePx * 0.7f);
                sb.Draw(sprites.CircleFilled, new Rectangle((int)(tx - r), (int)(ty - r), r * 2, r * 2), new Color(254, 240, 138) * 0.65f);
            }
            else if (pulse.Kind == 11) // Retaliação x7
            {
                DrawGlowingBeam(sb, sprites, new Vector2(ox, oy), new Vector2(tx, ty), new Color(239, 68, 68), 6f);
                font.DrawOutlined(sb, "x7", (int)tx - 10, (int)ty - tilePx, new Color(250, 204, 21), scale: 2);
            }
            else if (pulse.Kind == 12) // Esfera verde de Biomassa voando ao ninho
            {
                var mid = Vector2.Lerp(new Vector2(ox, oy), new Vector2(tx, ty), 0.5f);
                sb.Draw(sprites.CircleFilled, new Rectangle((int)mid.X - 8, (int)mid.Y - 8, 16, 16), new Color(74, 222, 128) * 0.90f);
            }
            else // 10 Calamidades do Juízo dos Céus
            {
                var start = new Vector2(tx - tilePx * 0.8f, ty - tilePx * 2.6f);
                DrawGlowingBeam(sb, sprites, start, new Vector2(tx, ty), col, 8f);
                var r = (int)(tilePx * 0.95f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(tx - r), (int)(ty - r), r * 2, r * 2), col * 0.85f);
            }
        }

        // 2. Marcas por entidade (Halo Mandala, 9 Gudōdama, Película Inviolável, Ajoelhado, Micélio, Marionetes, Sentença 60s, Chama Eterna 5 estágios, Dano Tempo Zero)
        var selfCenter = Vector2.Zero;
        if (hud.Entities.TryGetValue(hud.SelfEntityId, out var selfEnt) && selfEnt.LogicalPos.Z == selfZ)
            selfCenter = new Vector2((selfEnt.RenderPos.X * tilePx) - camLeftPx + (tilePx * 0.5f), (selfEnt.RenderPos.Y * tilePx) - camTopPx + (tilePx * 0.5f));

        foreach (var em in st.MarkedEntities)
        {
            if (!hud.Entities.TryGetValue(em.EntityId, out var ent) || ent.LogicalPos.Z != selfZ)
                continue;

            var cx = (ent.RenderPos.X * tilePx) - camLeftPx + (tilePx * 0.5f);
            var cy = (ent.RenderPos.Y * tilePx) - camTopPx + (tilePx * 0.5f);
            if (cx < -tilePx * 2 || cy < -tilePx * 2 || cx > mapW + tilePx * 2 || cy > mapH + tilePx * 2)
                continue;

            var flags = (ArchonEntityMarkFlags)em.Flags;

            // Identidade visual do Arconte: halo rúnico mandala + aura multicromática
            if ((flags & ArchonEntityMarkFlags.ArchonIdentityActive) != 0)
            {
                var rainbow = SampleMultichromaticEnergy(nowSec, em.EntityId * 0.13);
                var haloR = (int)(tilePx * 0.62f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - haloR), (int)(cy - tilePx * 0.72f - haloR * 0.4f), haloR * 2, haloR * 2), rainbow * 0.78f);
                if ((flags & ArchonEntityMarkFlags.InfiniteSourceActive) != 0)
                {
                    var beat = 0.70f + (0.30f * MathF.Abs(MathF.Sin((float)nowSec * 4.5f)));
                    var aR = (int)(tilePx * 0.85f);
                    sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - aR), (int)(cy - aR), aR * 2, aR * 2), rainbow * beat);
                    font.DrawOutlined(sb, "INF", (int)cx - 10, (int)(cy - tilePx * 1.15f), new Color(250, 204, 21), scale: 1);
                }
            }

            // Skill 3: 9 Gudōdama (esferas negras em semicírculo atrás das costas)
            if ((flags & ArchonEntityMarkFlags.SixPathsActive) != 0)
            {
                for (var g = 0; g < 9; g++)
                {
                    var ang = -MathF.PI * 0.88f + (g / 8.0f) * MathF.PI * 0.76f + MathF.Sin((float)nowSec * 2.2f + g) * 0.06f;
                    var gx = cx + MathF.Cos(ang) * (tilePx * 0.78f);
                    var gy = cy - (tilePx * 0.18f) + MathF.Sin(ang) * (tilePx * 0.65f);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)gx - 5, (int)gy - 5, 10, 10), Color.Black * 0.96f);
                    sb.Draw(sprites.CircleRing, new Rectangle((int)gx - 6, (int)gy - 6, 12, 12), (g % 2 == 0 ? new Color(251, 146, 60) : new Color(168, 85, 247)) * 0.85f);
                }
            }

            // Skill 9: Película translúcida branco-dourada
            if ((flags & ArchonEntityMarkFlags.InviolableFilm) != 0)
            {
                var r = (int)(tilePx * 0.68f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - r), (int)(cy - r), r * 2, r * 2), new Color(255, 251, 235) * 0.82f);
            }

            // Skill 17: Anéis orbitais da Bênção de Todos os Panteões
            if ((flags & ArchonEntityMarkFlags.PantheonBlessed) != 0)
            {
                for (var b = 0; b < 6; b++)
                {
                    var ang = (float)(nowSec * 2.6 + b * (Math.PI / 3.0));
                    var bx = cx + MathF.Cos(ang) * (tilePx * 0.82f);
                    var by = cy + MathF.Sin(ang) * (tilePx * 0.45f);
                    sb.Draw(sprites.CircleFilled, new Rectangle((int)bx - 4, (int)by - 4, 8, 8), SampleMultichromaticEnergy(nowSec, b) * 0.9f);
                }
            }

            // Skill 3: Percepção Absoluta — contorno vermelho de hostilidade
            if ((flags & ArchonEntityMarkFlags.HostileIntentOutline) != 0)
            {
                var r = (int)(tilePx * 0.56f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - r), (int)(cy - r), r * 2, r * 2), new Color(239, 68, 68) * 0.72f);
            }

            // Skill 2: Ajoelhado sob Decreto de Submissão
            if ((flags & ArchonEntityMarkFlags.Kneeling) != 0)
            {
                var r = (int)(tilePx * 0.58f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - r), (int)(cy + tilePx * 0.15f - r * 0.4f), r * 2, (int)(r * 0.8f)), new Color(250, 204, 21) * 0.9f);
                font.DrawOutlined(sb, "SUBMISSO", (int)cx - 24, (int)(cy - tilePx * 0.9f), new Color(253, 224, 71), scale: 1);
            }

            // Skill 5: Contaminado pelo Micélio Primordial
            if ((flags & ArchonEntityMarkFlags.MyceliumInfected) != 0)
            {
                var r = (int)(tilePx * 0.62f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - r), (int)(cy - r), r * 2, r * 2), new Color(74, 222, 128) * 0.88f);
                font.DrawOutlined(sb, "MICELIO", (int)cx - 20, (int)(cy - tilePx * 0.9f), new Color(134, 239, 172), scale: 1);
            }

            // Skill 13: Vontade Soberana — fios roxos de marionete + linha vermelha ao alvo + coroa roxa
            if ((flags & ArchonEntityMarkFlags.SovereignWillControlled) != 0)
            {
                if (selfCenter != Vector2.Zero)
                    DrawGlowingBeam(sb, sprites, new Vector2(cx, cy - tilePx * 0.5f), new Vector2(selfCenter.X, selfCenter.Y - tilePx), new Color(192, 132, 252) * 0.75f, 2f);
                if (em.SovereignTargetEntityId != 0 && hud.Entities.TryGetValue(em.SovereignTargetEntityId, out var sTgt) && sTgt.LogicalPos.Z == selfZ)
                {
                    var tx = (sTgt.RenderPos.X * tilePx) - camLeftPx + (tilePx * 0.5f);
                    var ty = (sTgt.RenderPos.Y * tilePx) - camTopPx + (tilePx * 0.5f);
                    DrawGlowingBeam(sb, sprites, new Vector2(cx, cy), new Vector2(tx, ty), new Color(239, 68, 68) * 0.85f, 2f);
                }
                font.DrawOutlined(sb, "MARIONETE", (int)cx - 26, (int)(cy - tilePx * 1.0f), new Color(216, 180, 254), scale: 1);
            }

            // Skill 14: Sentença Absoluta — correntes vermelhas + cadeado dourado + contador 60s
            if ((flags & ArchonEntityMarkFlags.AbsoluteSentence) != 0)
            {
                var r = (int)(tilePx * 0.65f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - r), (int)(cy - r), r * 2, r * 2), new Color(220, 38, 38) * 0.92f);
                font.DrawOutlined(sb, $"SENTENCA {em.SentenceRemainingSec}s", (int)cx - 32, (int)(cy - tilePx * 1.1f), new Color(252, 165, 165), scale: 1);
            }

            // Skill 16: Chama Eterna — 5 estágios visuais de cor!
            if (em.EternalFlameStage > 0)
            {
                var flameCol = em.EternalFlameStage switch
                {
                    1 => new Color(249, 115, 22),   // Laranja
                    2 => new Color(220, 38, 38),    // Vermelho intenso
                    3 => new Color(56, 189, 248),   // Azul
                    4 => new Color(255, 255, 255),  // Branco incandescente
                    _ => new Color(18, 12, 24)      // Negro com bordas douradas
                };
                var r = (int)(tilePx * (0.42f + em.EternalFlameStage * 0.08f));
                sb.Draw(sprites.CircleFilled, new Rectangle((int)(cx - r), (int)(cy - r), r * 2, r * 2), flameCol * 0.45f);
                sb.Draw(sprites.CircleRing, new Rectangle((int)(cx - r), (int)(cy - r), r * 2, r * 2),
                    em.EternalFlameStage >= 5 ? new Color(250, 204, 21) : flameCol);
            }

            // Skill 18: Selo de dano acumulado durante Tempo Zero
            if (em.TimeStopAccumulatedDamage > 0)
            {
                font.DrawOutlined(sb, $"ACUM: {em.TimeStopAccumulatedDamage}", (int)cx - 28, (int)(cy - tilePx * 1.25f), new Color(248, 113, 113), scale: 1);
            }

            // Skill 4 & 8: Emblema flutuante de Criatura da Criação / Brasão de Clone
            if (!string.IsNullOrWhiteSpace(em.EmblemLabel) && ((flags & ArchonEntityMarkFlags.CreationCreature) != 0 || (flags & ArchonEntityMarkFlags.ReflectionClone) != 0))
            {
                var eCol = NpcShopModalController.ParseHexColor(em.AccentHex ?? "#FDE047", new Color(253, 224, 71));
                var ew = font.MeasureWidth(em.EmblemLabel, 1);
                font.DrawOutlined(sb, em.EmblemLabel, (int)(cx - ew * 0.5f), (int)(cy - tilePx * 1.15f), eCol, scale: 1);
            }
        }
    }

    public static void DrawScreenOverlaysAndSixPathsBar(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        TibiaClientHudState hud,
        int mapW,
        int mapH,
        double nowSec,
        MouseState mouse,
        out Rectangle[] sixPathsButtonRects)
    {
        sixPathsButtonRects = [];
        var st = hud.ArchonState;
        if (st is null) return;

        // 1. Skill 18 — Tempo Zero: tela em tons de cinza e azul-gelo + relógio gigante translúcido
        if (st.WorldTimeStopRemainingMs > 0)
        {
            sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, mapW, mapH), new Color(28, 52, 86) * 0.34f);
            var clockR = Math.Min(mapW, mapH) / 3;
            sb.Draw(sprites.CircleRing, new Rectangle((mapW / 2) - clockR, (mapH / 2) - clockR, clockR * 2, clockR * 2), new Color(147, 197, 253) * 0.25f);
            var sec = st.WorldTimeStopRemainingMs / 1000.0;
            var lbl = $"TEMPO ZERO: {sec:0.0}s";
            var lw = font.MeasureWidth(lbl, 2);
            font.DrawOutlined(sb, lbl, (mapW - lw) / 2, 16, new Color(186, 230, 253), scale: 2);
        }

        // 2. Skill 19 — Reversão: filtro sépia com linhas de imagem antiga
        if (st.RewindFxRemainingMs > 0)
        {
            sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, mapW, mapH), new Color(146, 98, 42) * 0.28f);
            for (var y = 0; y < mapH; y += 8)
                sb.Draw(sprites.WhitePixel, new Rectangle(0, y, mapW, 1), Color.Black * 0.18f);
            var lbl = "<< REVERSAO TEMPORAL (-10s) <<";
            var lw = font.MeasureWidth(lbl, 2);
            font.DrawOutlined(sb, lbl, (mapW - lw) / 2, 46, new Color(254, 243, 199), scale: 2);
        }

        // 3. Skill 20 — Juízo Final: Big Bang (colapso -> branco -> onda multicromática)
        if (st.BigBangFxRemainingMs > 0)
        {
            var ratio = Math.Clamp(st.BigBangFxRemainingMs / 2200f, 0f, 1f);
            if (ratio > 0.72f)
            {
                sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, mapW, mapH), Color.Black * 0.85f);
                sb.Draw(sprites.CircleFilled, new Rectangle((mapW / 2) - 10, (mapH / 2) - 10, 20, 20), Color.White);
            }
            else if (ratio > 0.48f)
            {
                sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, mapW, mapH), Color.White * 0.90f);
            }
            else
            {
                var exp = (0.48f - ratio) / 0.48f;
                var r = (int)(Math.Max(mapW, mapH) * exp);
                var col = SampleMultichromaticEnergy(nowSec, 0.0);
                sb.Draw(sprites.CircleRing, new Rectangle((mapW / 2) - r, (mapH / 2) - r, r * 2, r * 2), col * (1f - exp * 0.6f));
            }
        }

        // 4. Skill 13 — Tela do player controlado pela Vontade Soberana
        if (st.SelfIsUnderSovereignWill)
        {
            var pulse = 0.55f + 0.35f * MathF.Sin((float)nowSec * 7f);
            var border = 8;
            var pCol = new Color(168, 85, 247) * pulse;
            sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, mapW, border), pCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(0, mapH - border, mapW, border), pCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(0, 0, border, mapH), pCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(mapW - border, 0, border, mapH), pCol);
            var msg = "SUA VONTADE PERTENCE AO ARCONTE";
            var mw = font.MeasureWidth(msg, 2);
            font.DrawOutlined(sb, msg, (mapW - mw) / 2, 74, new Color(233, 213, 255), scale: 2);
        }

        // 5. Skill 12 — Indicador de olho fechado (invisibilidade real ativa)
        if (st.SelfIsTrueInvisible)
        {
            var txt = "[OLHO FECHADO] VEU DO INEXISTENTE ATIVO";
            var tw = font.MeasureWidth(txt, 1);
            sb.Draw(sprites.WhitePixel, new Rectangle(mapW - tw - 24, 10, tw + 16, 20), new Color(15, 23, 42) * 0.85f);
            font.DrawOutlined(sb, txt, mapW - tw - 16, 15, new Color(226, 232, 240), scale: 1);
        }

        // 6. Skill 17 — Barra dourada regressiva 5:00 da Bênção de Todos os Panteões
        if (st.SelfPantheonBlessingRemainingMs > 0)
        {
            var totSec = (int)(st.SelfPantheonBlessingRemainingMs / 1000u);
            var mm = totSec / 60;
            var ss = totSec % 60;
            var barW = 240;
            var bx = (mapW - barW) / 2;
            var by = 12;
            sb.Draw(sprites.WhitePixel, new Rectangle(bx - 2, by - 2, barW + 4, 18), Color.Black * 0.85f);
            var fill = (int)(barW * Math.Clamp(st.SelfPantheonBlessingRemainingMs / 300_000f, 0f, 1f));
            sb.Draw(sprites.WhitePixel, new Rectangle(bx, by, fill, 14), new Color(250, 204, 21));
            var txt = $"BENCAO DOS PANTEOES  {mm:0}:{ss:00}";
            var tw = font.MeasureWidth(txt, 1);
            font.DrawOutlined(sb, txt, bx + (barW - tw) / 2, by + 2, Color.White, scale: 1);
        }

        // 7. Skill 11 — Roleta do Destino visual rápida (0,35s em paralelo sem atraso)
        if (st.RouletteRemainingMs > 0 && !string.IsNullOrWhiteSpace(st.RouletteSkillName))
        {
            var boxW = 300;
            var boxH = 54;
            var rx = (mapW - boxW) / 2;
            var ry = (mapH / 2) - 110;
            sb.Draw(sprites.WhitePixel, new Rectangle(rx, ry, boxW, boxH), new Color(18, 12, 34) * 0.90f);
            sb.Draw(sprites.WhitePixel, new Rectangle(rx, ry, boxW, 2), new Color(250, 204, 21));
            sb.Draw(sprites.WhitePixel, new Rectangle(rx, ry + boxH - 2, boxW, 2), new Color(250, 204, 21));
            font.DrawOutlined(sb, $"ROLETA: {st.RouletteSkillName}", rx + 12, ry + 8, new Color(254, 240, 138), scale: 1);
            font.DrawOutlined(sb, $"Classe: {st.RouletteClassName ?? "Todas"}", rx + 12, ry + 28, new Color(186, 230, 253), scale: 1);
        }

        // 8. Barra Condicional "SEIS CAMINHOS" (Alt+1..9) — visível SOMENTE enquanto Skill 3 estiver ligada!
        if (st.SelfHasSixPathsActive)
        {
            var count = SixPathsBarButtons.Length;
            sixPathsButtonRects = new Rectangle[count];
            const int btnW = 68;
            const int btnH = 26;
            const int gap = 4;
            var totalW = (count * btnW) + ((count - 1) * gap);
            var startX = Math.Max(8, (mapW - totalW) / 2);
            var barY = mapH - btnH - 12;

            sb.Draw(sprites.WhitePixel, new Rectangle(startX - 8, barY - 18, totalW + 16, btnH + 24), new Color(14, 12, 24) * 0.88f);
            font.DrawOutlined(sb, "SEIS CAMINHOS (ALT+1..9 ou Clique)", startX, barY - 14, new Color(253, 224, 71), scale: 1);

            for (var i = 0; i < count; i++)
            {
                var b = SixPathsBarButtons[i];
                var rect = new Rectangle(startX + i * (btnW + gap), barY, btnW, btnH);
                sixPathsButtonRects[i] = rect;
                var hov = rect.Contains(mouse.X, mouse.Y);
                sb.Draw(sprites.WhitePixel, rect, hov ? b.Accent * 0.45f : new Color(26, 22, 40) * 0.92f);
                sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Y, rect.Width, 2), b.Accent);
                sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, rect.Bottom - 2, rect.Width, 2), b.Accent);
                var lw = font.MeasureWidth(b.ShortLabel, 1);
                font.DrawOutlined(sb, b.ShortLabel, rect.X + (rect.Width - lw) / 2, rect.Y + 8, Color.White, scale: 1);
                if (hov)
                {
                    var tipW = font.MeasureWidth(b.Tooltip, 1) + 14;
                    var tipX = Math.Clamp(rect.X, 8, Math.Max(8, mapW - tipW - 8));
                    sb.Draw(sprites.WhitePixel, new Rectangle(tipX, barY - 40, tipW, 18), new Color(10, 10, 18) * 0.94f);
                    font.DrawOutlined(sb, b.Tooltip, tipX + 7, barY - 36, new Color(254, 240, 138), scale: 1);
                }
            }
        }
    }

    private static void DrawGlowingBeam(SpriteBatch sb, GpuSpriteCache sprites, Vector2 p0, Vector2 p1, Color col, float thickness)
    {
        var delta = p1 - p0;
        var len = delta.Length();
        if (len < 1f) return;
        var ang = MathF.Atan2(delta.Y, delta.X);
        sb.Draw(sprites.WhitePixel, p0, null, col * 0.45f, ang, new Vector2(0f, 0.5f), new Vector2(len, thickness * 1.8f), SpriteEffects.None, 0f);
        sb.Draw(sprites.WhitePixel, p0, null, col * 0.92f, ang, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);
        sb.Draw(sprites.WhitePixel, p0, null, Color.White * 0.85f, ang, new Vector2(0f, 0.5f), new Vector2(len, Math.Max(1.5f, thickness * 0.35f)), SpriteEffects.None, 0f);
    }
}
