using SadConsole;
using SadConsole.Host;
using SadRogue.Primitives;

namespace Slopia.Client.UI;

/// <summary>
/// Fornece uma SadFont ultraleve (16x16 de 1 glifo sólido) exclusivamente como base dimensional
/// das superfícies GPU renderizadas via <see cref="Graphics.TibiaSpriteRenderStep"/>.
/// Todo o atlas legado Qud de 512x512 foi removido para economizar RAM, VRAM e tempo de inicialização.
/// </summary>
public static class QudTilesetFactory
{
    public const int GlyphSize = 16;

    public static SadFont CreateQudFont()
    {
        var pixels = new Color[GlyphSize * GlyphSize];
        Array.Fill(pixels, Color.White);
        var texture = new GameTexture(GlyphSize, GlyphSize, pixels);
        return new SadFont(
            glyphWidth: GlyphSize,
            glyphHeight: GlyphSize,
            glyphPadding: 0,
            rows: 1,
            columns: 1,
            solidGlyphIndex: 0,
            image: texture,
            name: "SlopiaGpuCanvasBase16");
    }
}
