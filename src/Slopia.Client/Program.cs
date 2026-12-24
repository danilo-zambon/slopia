using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.Services;
using Slopia.Client.Sprites;
using Slopia.Client.Vfx;
using Slopia.Contracts;

namespace Slopia.Client;

public sealed class SlopiaRealtimeGame : Game
{
    private readonly GraphicsDeviceManager _graphics;

    public SlopiaRealtimeGame()
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720,
            SynchronizeWithVerticalRetrace = true
        };
        IsMouseVisible = true;
        Window.Title = "Slopia — MMORPG 2D Tempo Real";
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(new Color(18, 20, 26));
        base.Draw(gameTime);
    }
}

public static class Program
{
    public static int Main(string[] args)
    {
        NativeLibraryBootstrap.Initialize();

        if (args.Contains("--verify-assets", StringComparer.OrdinalIgnoreCase))
        {
            var pack = SpritePackLoader.Preferred;
            if (pack is null)
            {
                Console.Error.WriteLine("[Slopia.Client] Nenhum pacote de sprites encontrado em PixelArt/ ou data/sprites/otsp/.");
                return 1;
            }

            var vfx = ProceduralSkillVfxSynthesizer.SynthesizeSheet(
                new SkillVisualSpec(ProceduralVfxArchetype.SlashArc, "#FF5722", "#FFC107", "#FFFFFF", 1337));

            Console.WriteLine($"[Slopia.Client] Assets OK | Items={pack.ItemCount} | Outfits={pack.OutfitCount} | Sprites={pack.SpriteCount} | ProceduralVfx={vfx.Width}x{vfx.Height}");
            return 0;
        }

        using var game = new SlopiaRealtimeGame();
        game.Run();
        return 0;
    }
}
