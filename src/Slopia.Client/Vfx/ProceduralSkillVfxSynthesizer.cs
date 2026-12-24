using Slopia.Contracts;
using SharedVfx = Slopia.Simulation.Vfx.ProceduralSkillVfxSynthesizer;
using SharedPhase = Slopia.Simulation.Vfx.SkillVfxRenderPhase;

namespace Slopia.Client.Vfx;

public enum SkillVfxRenderPhase : byte
{
    Combined = 0,
    Projectile = 1,
    Impact = 2,
    AreaField = 3
}

public sealed record SynthesizedVfxSheet(int Width, int Height, int FrameSize, int FrameCount, byte[] RgbaPixels);

/// <summary>
/// Fachada compatível do cliente MonoGame delegando diretamente ao sintetizador procedural compartilhado em Slopia.Simulation.Vfx.
/// </summary>
public static class ProceduralSkillVfxSynthesizer
{
    public const int DefaultFrameSize = SharedVfx.DefaultFrameSize;

    public static SynthesizedVfxSheet SynthesizeSheet(SkillVisualSpec spec, int frameSize = DefaultFrameSize) =>
        SynthesizePhaseSheet(spec, SkillVfxRenderPhase.Combined, frameSize);

    public static SynthesizedVfxSheet SynthesizeProjectileSheet(SkillVisualSpec spec, int frameSize = 32) =>
        SynthesizePhaseSheet(spec, SkillVfxRenderPhase.Projectile, frameSize);

    public static SynthesizedVfxSheet SynthesizeImpactSheet(SkillVisualSpec spec, int frameSize = DefaultFrameSize) =>
        SynthesizePhaseSheet(spec, SkillVfxRenderPhase.Impact, frameSize);

    public static SynthesizedVfxSheet SynthesizeAreaSheet(SkillVisualSpec spec, int frameSize = 32) =>
        SynthesizePhaseSheet(spec, SkillVfxRenderPhase.AreaField, frameSize);

    public static SynthesizedVfxSheet SynthesizePhaseSheet(
        SkillVisualSpec spec,
        SkillVfxRenderPhase phase,
        int frameSize = DefaultFrameSize)
    {
        var shared = SharedVfx.SynthesizePhaseSheet(spec, (SharedPhase)(byte)phase, frameSize);
        return new SynthesizedVfxSheet(shared.Width, shared.Height, shared.FrameSize, shared.FrameCount, shared.RgbaPixels);
    }
}
