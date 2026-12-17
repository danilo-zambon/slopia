using Slopia.Core.World.ClassWorldMechanics.Engines;

namespace Slopia.Core.World.ClassWorldMechanics;

/// <summary>
/// Registro autoritativo das 36 mecânicas exclusivas de gameplay fora de combate (1 por classe).
/// </summary>
public static class WorldClassMechanicRegistry
{
    private static readonly Dictionary<string, IWorldClassMechanic> Mechanics = BuildRegistry();

    public static IReadOnlyCollection<IWorldClassMechanic> All => Mechanics.Values;
    public static int Count => Mechanics.Count;

    public static IWorldClassMechanic? GetOrNull(string? classId)
    {
        if (string.IsNullOrWhiteSpace(classId))
            return null;
        return Mechanics.TryGetValue(classId.Trim(), out var mech) ? mech : null;
    }

    public static IWorldClassMechanic GetRequired(string classId) =>
        GetOrNull(classId) ?? throw new KeyNotFoundException($"Mecânica de mundo não encontrada para '{classId}'.");

    private static Dictionary<string, IWorldClassMechanic> BuildRegistry()
    {
        IWorldClassMechanic[] all =
        [
            new GuerreiroWorldMechanic(),
            new LadinoWorldMechanic(),
            new MagoWorldMechanic(),
            new ClerigoWorldMechanic(),
            new GuardiaoWorldMechanic(),
            new CacadorWorldMechanic(),
            new NecromanteWorldMechanic(),
            new CronomanteWorldMechanic(),
            new TreinadorBestasWorldMechanic(),
            new PaladinoWorldMechanic(),
            new MongeWorldMechanic(),
            new FeiticeiroWorldMechanic(),
            new BardoWorldMechanic(),
            new ArqueiroWorldMechanic(),
            new AssassinoWorldMechanic(),
            new XamaWorldMechanic(),
            new IlusionistaWorldMechanic(),
            new NinjaWorldMechanic(),
            new BarbaroWorldMechanic(),
            new PirataWorldMechanic(),
            new AlquimistaWorldMechanic(),
            new EspadachimEspiritualWorldMechanic(),
            new CavaleiroDraconicoWorldMechanic(),
            new InvocadorEspiritosWorldMechanic(),
            new GuerreiroKiWorldMechanic(),
            new CavaleiroAntimagiaWorldMechanic(),
            new CeifadorSerraWorldMechanic(),
            new DuelistaArcanosWorldMechanic(),
            new BruxoRunicoWorldMechanic(),
            new AndarilhoVazioWorldMechanic(),
            new CacadorCinzasWorldMechanic(),
            new LancaAereaWorldMechanic(),
            new EngenheiroArcanoWorldMechanic(),
            new CampeaoOlimpoWorldMechanic(),
            new PsionicoEsperWorldMechanic(),
            new MestreAlmasWorldMechanic()
        ];

        var dict = new Dictionary<string, IWorldClassMechanic>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in all)
            dict[m.ClassId] = m;
        return dict;
    }
}
