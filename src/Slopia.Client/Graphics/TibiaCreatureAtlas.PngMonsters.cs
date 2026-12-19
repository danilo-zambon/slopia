using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Slopia.Client.Graphics;

/// <summary>
/// Carregador 100% cross-platform (MonoGame Texture2D.FromStream — Windows & Linux, ZERO System.Drawing!)
/// das sprite-sheets pixel-art reais 4-direcionais (256×256 = 4 colunas × 4 linhas de 64×64:
/// Sul, Norte, Leste, Oeste × 4 quadros de caminhada) em <c>data/sprites/monsters/*.png</c>.
/// Cobre todas as 19 espécies de monstros sem outfit nativo em otsp.dat, com recoloração de paleta
/// preservando 100% do sombreamento pixel-art para variantes elementais (Lobo Glacial, 6 Slimes, Aranhas de Lava/Gelo)!
/// </summary>
public sealed partial class TibiaCreatureAtlas
{
    private sealed record PngMonsterSheet(int Width, int Height, int CellSize, Color[] Pixels);

    private readonly Dictionary<string, PngMonsterSheet> _pngMonsterSheets = new(StringComparer.OrdinalIgnoreCase);

    private static string? ResolveCustomMonstersDirectory()
    {
        var baseDir = AppContext.BaseDirectory;
        string[] directCandidates =
        [
            Path.Combine(baseDir, "arquivos", "data", "sprites", "monsters"),
            Path.Combine(baseDir, "data", "sprites", "monsters"),
            Path.Combine(Directory.GetCurrentDirectory(), "data", "sprites", "monsters"),
            Path.Combine(Directory.GetCurrentDirectory(), "arquivos", "data", "sprites", "monsters")
        ];
        foreach (var cand in directCandidates)
        {
            if (Directory.Exists(cand))
                return cand;
        }

        var probe = new DirectoryInfo(baseDir);
        for (var depth = 0; depth < 7 && probe is not null; depth++)
        {
            var rel = Path.Combine(probe.FullName, "data", "sprites", "monsters");
            if (Directory.Exists(rel))
                return rel;
            probe = probe.Parent;
        }

        return null;
    }

    private void LoadCustomMonsterPngs(GraphicsDevice device)
    {
        var dir = ResolveCustomMonstersDirectory();
        if (dir is null)
            return;

        foreach (var file in Directory.GetFiles(dir, "*.png"))
        {
            try
            {
                using var fs = File.OpenRead(file);
                using var tex = Texture2D.FromStream(device, fs);
                if (tex.Width < 256 || tex.Height < 256)
                    continue;

                var pixels = new Color[tex.Width * tex.Height];
                tex.GetData(pixels);
                var id = Path.GetFileNameWithoutExtension(file);
                _pngMonsterSheets[id] = new PngMonsterSheet(tex.Width, tex.Height, tex.Width / 4, pixels);
            }
            catch
            {
                // Fallback gracioso caso algum arquivo esteja ausente ou bloqueado
            }
        }
    }

    private bool TryPaintPngMonster(TibiaPixelCanvas dst, MonsterSpriteKind kind, FacingDirection dir, int frame)
    {
        var mapping = kind switch
        {
            MonsterSpriteKind.Wolf => ("wolf", "none"),
            MonsterSpriteKind.WolfFrost => ("wolf", "frost"),
            MonsterSpriteKind.Kitsune => ("kitsune", "none"),
            MonsterSpriteKind.SlimeGreen => ("slime", "none"),
            MonsterSpriteKind.SlimeSnow => ("slime", "snow"),
            MonsterSpriteKind.SlimeMagma => ("slime", "magma"),
            MonsterSpriteKind.SlimeMushroom => ("slime", "mushroom"),
            MonsterSpriteKind.SlimeCrystal => ("slime", "crystal"),
            MonsterSpriteKind.SlimeSakura => ("slime", "sakura"),
            MonsterSpriteKind.Spider => ("spider", "none"),
            MonsterSpriteKind.SpiderLava => ("spider", "lava"),
            MonsterSpriteKind.SpiderIce => ("spider", "ice"),
            MonsterSpriteKind.Serpent => ("serpent", "none"),
            MonsterSpriteKind.Bat => ("bat", "none"),
            MonsterSpriteKind.Phoenix => ("phoenix", "none"),
            MonsterSpriteKind.Hydra => ("hydra", "none"),
            MonsterSpriteKind.Ent => ("ent", "none"),
            MonsterSpriteKind.Golem => ("golem", "none"),
            MonsterSpriteKind.Mushroom => ("mushroom", "none"),
            MonsterSpriteKind.Plant => ("plant", "none"),
            MonsterSpriteKind.FireBeast => ("firebeast", "none"),
            _ => ((string?)null, "none")
        };

        if (mapping.Item1 is null || !_pngMonsterSheets.TryGetValue(mapping.Item1, out var sheet))
            return false;

        var row = dir switch
        {
            FacingDirection.South => 0,
            FacingDirection.North => 1,
            FacingDirection.East => 2,
            FacingDirection.West => 3,
            _ => 0
        };
        var col = ((frame % 4) + 4) % 4;
        var cs = sheet.CellSize;
        var ox = col * cs;
        var oy = row * cs;

        var rgba = new byte[cs * cs * 4];
        var paletteMode = mapping.Item2;
        var curMaxY = -1;

        for (var y = 0; y < cs; y++)
        {
            var srcRow = (oy + y) * sheet.Width + ox;
            for (var x = 0; x < cs; x++)
            {
                var colPx = sheet.Pixels[srcRow + x];
                if (colPx.A < 32)
                    continue;

                if (y > curMaxY)
                    curMaxY = y;

                if (paletteMode != "none")
                    colPx = RemapVariantPixel(colPx, paletteMode);

                var di = (y * cs + x) * 4;
                rgba[di] = colPx.R;
                rgba[di + 1] = colPx.G;
                rgba[di + 2] = colPx.B;
                rgba[di + 3] = colPx.A;
            }
        }

        // Ancora a base real da criatura (pés/patas/base) rente ao chão (dst.Height - 1) para NUNCA parecer flutuar!
        var bottomGapSrc = curMaxY >= 0 ? (cs - 1 - curMaxY) : 0;
        var shiftY = bottomGapSrc > 0 ? (int)MathF.Round(bottomGapSrc * (dst.Height / (float)cs)) : 0;
        dst.BlitRgba(rgba, cs, cs, 0, shiftY, dst.Width, dst.Height);
        // Harmoniza com a mesma grade crocante 32×32→64×64 (ou 48×48→96×96), paleta e contorno 1px das criaturas Tibia/OTSP!
        dst.SnapAndOutlineTibiaSprite(nativeCellSize: Math.Max(32, dst.Width / 2));
        return true;
    }

    private static Color RemapVariantPixel(Color p, string mode)
    {
        var luma = (0.299f * p.R + 0.587f * p.G + 0.114f * p.B) / 255f;
        // Preserva contornos escuros e brilhos brancos puros!
        if (luma < 0.14f)
            return p;
        if (luma > 0.93f && Math.Abs(p.R - p.G) < 20 && Math.Abs(p.G - p.B) < 20)
            return p;

        static Color Ramp(float t, Color dk, Color mid, Color hi) =>
            t < 0.52f
                ? TibiaPixelCanvas.LerpColor(dk, mid, t / 0.52f)
                : TibiaPixelCanvas.LerpColor(mid, hi, (t - 0.52f) / 0.48f);

        return mode switch
        {
            "frost" => Ramp(luma, new Color(46, 82, 132), new Color(138, 198, 238), new Color(242, 252, 255)),
            "snow" => Ramp(luma, new Color(46, 108, 168), new Color(132, 212, 248), new Color(244, 253, 255)),
            "magma" => Ramp(luma, new Color(124, 24, 14), new Color(242, 98, 24), new Color(255, 232, 104)),
            "mushroom" => Ramp(luma, new Color(68, 22, 118), new Color(164, 68, 218), new Color(242, 174, 255)),
            "crystal" => Ramp(luma, new Color(22, 94, 152), new Color(66, 218, 248), new Color(226, 255, 255)),
            "sakura" => Ramp(luma, new Color(142, 42, 98), new Color(242, 122, 186), new Color(255, 228, 244)),
            "lava" => p.R > p.G + 35 && p.R > 140
                ? new Color(255, 228, 72) // Olhos dourados brilhantes na aranha de lava!
                : Ramp(luma, new Color(48, 18, 16), new Color(168, 52, 24), new Color(255, 146, 52)),
            "ice" => p.R > p.G + 35 && p.R > 140
                ? new Color(220, 252, 255) // Olhos gelados brilhantes na aranha de gelo!
                : Ramp(luma, new Color(32, 66, 116), new Color(96, 174, 226), new Color(216, 246, 255)),
            _ => p
        };
    }
}
