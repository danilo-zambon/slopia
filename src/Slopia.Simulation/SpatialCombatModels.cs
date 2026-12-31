using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public sealed record PeriodicDotInstance(
    ulong SourceEntityId,
    int DamagePerTick,
    DamageElement Element,
    ushort IntervalTicks,
    ulong NextTick,
    ulong EndTick);

public sealed record TemporaryWallInstance(
    TileCoord Coord,
    TerrainTileKind OriginalTerrain,
    ulong ExpiresAtTick);

public sealed record GroundTrapInstance(
    ulong TrapId,
    ulong OwnerEntityId,
    bool OwnerIsMonster,
    TileCoord Coord,
    int Damage,
    DamageElement Element,
    ushort RootTicks,
    SkillVisualSpec Visual,
    ulong ExpiresAtTick);

public sealed class ActiveSpatialDomain
{
    public required ulong DomainId { get; init; }
    public required ulong OwnerEntityId { get; init; }
    public required bool OwnerIsMonster { get; init; }
    public required string SkillId { get; init; }
    public required TileCoord Center { get; init; }
    public required int RadiusSqm { get; init; }
    public required double RefinementScore { get; init; }
    public required int PulseDamage { get; init; }
    public required DamageElement Element { get; init; }
    public required bool SureHit { get; init; }
    public required ushort PulseIntervalTicks { get; init; }
    public required SkillVisualSpec Visual { get; init; }
    public bool IsOpenBarrier { get; init; }
    public ulong NextPulseTick { get; set; }
    public ulong ExpiresAtTick { get; set; }
    public bool IsClashing { get; set; }

    public const double CircleRadiusPadding = 0.24;

    public static bool IsOffsetInsideCircle(int dx, int dy, int radiusSqm)
    {
        var r = Math.Max(0, radiusSqm);
        var limit = r + CircleRadiusPadding;
        return ((long)dx * dx) + ((long)dy * dy) <= (limit * limit);
    }

    public static List<TileCoord> GetCircularAreaTiles(TileCoord center, int radiusSqm)
    {
        var r = Math.Max(0, radiusSqm);
        var tiles = new List<TileCoord>();
        for (var dy = -r; dy <= r; dy++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                if (IsOffsetInsideCircle(dx, dy, r))
                    tiles.Add(new TileCoord(center.X + dx, center.Y + dy, center.Z));
            }
        }
        return tiles;
    }

    public static List<TileCoord> GetCircularPerimeterTiles(TileCoord center, int radiusSqm)
    {
        var r = Math.Max(0, radiusSqm);
        var perimeter = new List<TileCoord>();
        for (var dy = -r; dy <= r; dy++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                if (!IsOffsetInsideCircle(dx, dy, r))
                    continue;
                if (!IsOffsetInsideCircle(dx + 1, dy, r) ||
                    !IsOffsetInsideCircle(dx - 1, dy, r) ||
                    !IsOffsetInsideCircle(dx, dy + 1, r) ||
                    !IsOffsetInsideCircle(dx, dy - 1, r))
                {
                    perimeter.Add(new TileCoord(center.X + dx, center.Y + dy, center.Z));
                }
            }
        }
        return perimeter;
    }

    public bool Contains(TileCoord c) =>
        c.Z == Center.Z && IsOffsetInsideCircle(c.X - Center.X, c.Y - Center.Y, RadiusSqm);

    public bool Overlaps(ActiveSpatialDomain other)
    {
        if (other.Center.Z != Center.Z)
            return false;
        long dx = Center.X - other.Center.X;
        long dy = Center.Y - other.Center.Y;
        var sumR = RadiusSqm + other.RadiusSqm + CircleRadiusPadding;
        return (dx * dx) + (dy * dy) <= (sumR * sumR);
    }
}

public enum DomainClashOutcome : byte
{
    NoOverlap = 0,
    NewDomainShatteredExisting = 1,
    ExistingDomainShatteredNew = 2,
    EnteredEvenClash = 3
}

/// <summary>
/// Regras determinísticas puras de resolução de Disputa de Domínio (Domain Clash) no mapa em tempo real.
/// </summary>
public static class SpatialDomainRules
{
    public const double DominanceRatioThreshold = 1.35;

    public static DomainClashOutcome ResolveOverlap(
        ActiveSpatialDomain incoming,
        List<ActiveSpatialDomain> activeDomains)
    {
        var overlappingHostile = activeDomains
            .Where(d => d.OwnerEntityId != incoming.OwnerEntityId && d.Overlaps(incoming))
            .ToList();

        if (overlappingHostile.Count == 0)
        {
            activeDomains.Add(incoming);
            return DomainClashOutcome.NoOverlap;
        }

        var strongestExisting = overlappingHostile.OrderByDescending(d => d.RefinementScore).First();

        // Novo domínio é >= 35% mais refinado -> estilhaça os domínios rivais sobrepostos!
        if (incoming.RefinementScore >= strongestExisting.RefinementScore * DominanceRatioThreshold)
        {
            foreach (var weak in overlappingHostile)
                activeDomains.Remove(weak);

            incoming.IsClashing = false;
            activeDomains.Add(incoming);
            return DomainClashOutcome.NewDomainShatteredExisting;
        }

        // Domínio existente é >= 35% mais refinado -> o novo domínio colapsa ao tentar abrir!
        if (strongestExisting.RefinementScore >= incoming.RefinementScore * DominanceRatioThreshold)
        {
            return DomainClashOutcome.ExistingDomainShatteredNew;
        }

        // Refinamento próximo (< 35% de diferença) -> Disputa de Domínio! Os acertos garantidos (sure-hit) se anulam mutuamente!
        incoming.IsClashing = true;
        foreach (var rival in overlappingHostile)
            rival.IsClashing = true;

        activeDomains.Add(incoming);
        return DomainClashOutcome.EnteredEvenClash;
    }

    public static void RefreshClashFlags(List<ActiveSpatialDomain> activeDomains)
    {
        foreach (var d in activeDomains)
        {
            d.IsClashing = activeDomains.Any(other =>
                other.DomainId != d.DomainId &&
                other.OwnerEntityId != d.OwnerEntityId &&
                d.Overlaps(other));
        }
    }

    public static bool BlocksStepAcrossPerimeter(
        TileCoord from,
        TileCoord to,
        IReadOnlyList<ActiveSpatialDomain> activeDomains)
    {
        if (activeDomains.Count == 0)
            return false;

        foreach (var domain in activeDomains)
        {
            if (domain.IsOpenBarrier || from.Z != domain.Center.Z)
                continue;

            var wasInside = domain.Contains(from);
            var willBeInside = domain.Contains(to);
            // A barreira física do domínio impede atravessar o perímetro (sair ou invadir a pé) enquanto ativo
            if (wasInside != willBeInside)
                return true;
        }

        return false;
    }
}
