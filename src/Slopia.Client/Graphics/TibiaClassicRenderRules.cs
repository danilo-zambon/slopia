using Slopia.Contracts;

namespace Slopia.Client.Graphics;

public enum TibiaRenderLayer : byte
{
    Floor = 0,
    TerrainBorderTransition = 1,
    WorldObject = 2,
    StackedItems = 3,
    Creature = 4,
    SkillVfxEffect = 5
}

public enum CorpseDecayStage : byte
{
    Fresh = 0,
    Decaying = 1,
    SkeletalRemains = 2
}

/// <summary>
/// Regras visuais do cliente estilo clássico do Tibia:
/// - Grade 32×32 em área visível 15×11 com ampliação exclusivamente por fatores inteiros;
/// - Ciclo de dia/noite na superfície e escuridão de cavernas (Z < 0) iluminadas por tochas e magias;
/// - 3 estágios de decomposição de corpos;
/// - Cobertura de andares superiores (oculta quando o jogador entra em interior coberto).
/// </summary>
public static class TibiaClassicRenderRules
{
    public const int BaseTileSize = 32;
    public const int ViewportColumns = 15;
    public const int ViewportRows = 11;

    public static int ComputeScaledTilePixels(int integerZoom) =>
        BaseTileSize * Math.Clamp(integerZoom, 1, 4);

    public static CorpseDecayStage ComputeCorpseDecayStage(ulong elapsedTicks, ulong totalLifetimeTicks)
    {
        if (totalLifetimeTicks == 0)
            return CorpseDecayStage.SkeletalRemains;

        var ratio = (double)elapsedTicks / totalLifetimeTicks;
        return ratio switch
        {
            < 0.34 => CorpseDecayStage.Fresh,
            < 0.72 => CorpseDecayStage.Decaying,
            _ => CorpseDecayStage.SkeletalRemains
        };
    }

    /// <summary>
    /// Retorna a luminosidade ambiente [0.14..1.0] conforme o andar Z e o horário do dia (0..24h).
    /// Cavernas (Z &lt; 0) são sempre escuras (0.14) exigindo tochas ou magias.
    /// </summary>
    public static float ComputeAmbientLight(sbyte floorZ, double dayHour0To24)
    {
        if (floorZ < 0)
            return 0.14f;

        var h = ((dayHour0To24 % 24.0) + 24.0) % 24.0;
        if (h is >= 7.0 and <= 17.0)
            return 1.0f;
        if (h is >= 5.0 and < 7.0)
            return 0.35f + (float)((h - 5.0) / 2.0 * 0.65);
        if (h is > 17.0 and <= 19.5)
            return 1.0f - (float)((h - 17.0) / 2.5 * 0.65);
        return 0.35f;
    }

    public static float ComputeTileLightLevel(
        TileCoord tile,
        double dayHour0To24,
        IReadOnlyList<(TileCoord Origin, int RadiusSqm)> activeLightSources)
    {
        var light = ComputeAmbientLight(tile.Z, dayHour0To24);
        foreach (var (origin, radius) in activeLightSources)
        {
            if (origin.Z != tile.Z || radius <= 0)
                continue;
            var dist = tile.ChebyshevDistance2D(origin);
            if (dist <= radius)
            {
                var contribution = 1.0f - ((dist / (float)(radius + 1)) * 0.85f);
                light = Math.Max(light, Math.Clamp(contribution, 0f, 1f));
            }
        }
        return Math.Clamp(light, 0.14f, 1.0f);
    }

    /// <summary>
    /// Andares superiores (Z &gt; playerZ) cobrem os inferiores, mas somem quando o jogador está sob teto ou no subterrâneo.
    /// </summary>
    public static bool ShouldRenderUpperFloor(sbyte candidateFloorZ, sbyte playerFloorZ, bool playerIsUnderRoof)
    {
        if (candidateFloorZ <= playerFloorZ)
            return true;
        if (playerFloorZ < 0 || playerIsUnderRoof)
            return false;
        return candidateFloorZ <= playerFloorZ + 2;
    }
}
