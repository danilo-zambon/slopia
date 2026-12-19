using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SadConsole;
using SadConsole.Host;
using SadConsole.Renderers;

namespace Slopia.Client.Graphics;

/// <summary>
/// Container central dos atlas e sintetizadores GPU RGBA 32-bit do estilo gráfico Tibia de Slopia.
/// </summary>
public sealed class TibiaGraphicsEngine : IDisposable
{
    public TibiaTerrainAtlas Terrain { get; }
    public TibiaCreatureAtlas Creatures { get; }
    public TibiaSkillSpriteSynthesizer SkillSprites { get; }
    public TibiaItemSpriteSynthesizer ItemSprites { get; }
    public TibiaPaperdollAtlas Paperdoll { get; }
    public TibiaMiniFont MiniFont { get; }
    public TibiaLightmapEngine Lightmap { get; }

    public TibiaGraphicsEngine(GraphicsDevice device)
    {
        Terrain = new TibiaTerrainAtlas(device);
        Creatures = new TibiaCreatureAtlas(device);
        SkillSprites = new TibiaSkillSpriteSynthesizer(device);
        ItemSprites = new TibiaItemSpriteSynthesizer(device);
        Paperdoll = new TibiaPaperdollAtlas(device);
        MiniFont = new TibiaMiniFont(device);
        Lightmap = new TibiaLightmapEngine(device);
    }

    public void Dispose()
    {
        Lightmap.Dispose();
        MiniFont.Dispose();
        Paperdoll.Dispose();
        ItemSprites.Dispose();
        SkillSprites.Dispose();
        Creatures.Dispose();
        Terrain.Dispose();
    }
}

/// <summary>
/// RenderStep customizado integrado ao ScreenSurfaceRenderer do SadConsole 10 (MonoGame):
/// desenha cenas 2D RGBA 32-bit em 60 FPS diretamente no RenderTarget da superfície com
/// SamplerState.PointClamp (pixel-art nítido em proporção Tibia 32×32).
/// </summary>
public sealed class TibiaSpriteRenderStep : IRenderStep
{
    private readonly Action<SpriteBatch, int, int> _drawAction;

    public string Name => "SlopiaTibiaSceneStep";
    public uint SortOrder { get; set; } = SadConsole.Renderers.Constants.RenderStepSortValues.Surface;

    public TibiaSpriteRenderStep(Action<SpriteBatch, int, int> drawAction)
    {
        _drawAction = drawAction;
    }

    public void SetData(object data) { }
    public void Reset() { }
    public void OnHostUpdated(IScreenObject host) { }

    public bool Refresh(IRenderer renderer, IScreenSurface screenObject, bool backingTextureChanged, bool isForced) =>
        screenObject.IsVisible;

    public void Composing(IRenderer renderer, IScreenSurface screenObject)
    {
        if (!screenObject.IsVisible)
            return;

        var width = screenObject.Surface.ViewWidth * screenObject.FontSize.X;
        var height = screenObject.Surface.ViewHeight * screenObject.FontSize.Y;
        if (width <= 0 || height <= 0)
            return;

        _drawAction(Global.SharedSpriteBatch, width, height);
    }

    public void Render(IRenderer renderer, IScreenSurface screenObject) { }

    public void Dispose() { }

    /// <summary>
    /// Substitui o passo padrão de texto de uma ScreenSurface pelo renderizador RGBA 32-bit estilo Tibia,
    /// preservando posicionamento, escala, redimensionamento e Z-order nativos do SadConsole.
    /// </summary>
    public static void AttachToSurface(ScreenSurface surface, Action<SpriteBatch, int, int> drawAction)
    {
        if (surface.Renderer is ScreenSurfaceRenderer ssr)
        {
            var existing = ssr.Steps.FirstOrDefault(s => s.Name == SadConsole.Renderers.Constants.RenderStepNames.Surface);
            if (existing is not null)
                ssr.Steps.Remove(existing);

            ssr.Steps.Add(new TibiaSpriteRenderStep(drawAction));
            ssr.Steps.Sort(CompareSteps);
        }
    }

    /// <summary>
    /// Insere um passo GPU RGBA 32-bit ANTES do passo de texto da ScreenSurface (para molduras, botões,
    /// barras e papel de parede de pedra estilo Tibia desenhados atrás do texto transparente a 60 FPS!).
    /// </summary>
    public static void InsertBeforeSurface(ScreenSurface surface, Action<SpriteBatch, int, int> drawAction)
    {
        if (surface.Renderer is ScreenSurfaceRenderer ssr)
        {
            var step = new TibiaSpriteRenderStep(drawAction)
            {
                SortOrder = SadConsole.Renderers.Constants.RenderStepSortValues.Surface > 0
                    ? SadConsole.Renderers.Constants.RenderStepSortValues.Surface - 1
                    : 0
            };
            ssr.Steps.Add(step);
            ssr.Steps.Sort(CompareSteps);
        }
    }

    private static int CompareSteps(IRenderStep a, IRenderStep b) => a.SortOrder.CompareTo(b.SortOrder);
}
