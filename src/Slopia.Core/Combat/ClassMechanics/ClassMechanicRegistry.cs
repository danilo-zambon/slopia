using Slopia.Core.Combat.ClassMechanics.Engines;

namespace Slopia.Core.Combat.ClassMechanics;

/// <summary>
/// Registro autoritativo dos 36 motores dedicados de combate (1 motor C# único por classe).
/// </summary>
public static class ClassMechanicRegistry
{
    private static readonly Dictionary<string, IClassMechanicEngine> Engines = BuildRegistry();

    public static IReadOnlyCollection<IClassMechanicEngine> All => Engines.Values;
    public static int Count => Engines.Count;

    public static IClassMechanicEngine? GetOrNull(string? classId)
    {
        if (string.IsNullOrWhiteSpace(classId))
            return null;
        return Engines.TryGetValue(classId.Trim(), out var engine) ? engine : null;
    }

    public static IClassMechanicEngine GetRequired(string classId) =>
        GetOrNull(classId) ?? throw new KeyNotFoundException($"Motor de classe não encontrado para '{classId}'.");

    private static Dictionary<string, IClassMechanicEngine> BuildRegistry()
    {
        IClassMechanicEngine[] all =
        [
            // Grupo A (1..9)
            new GuerreiroMechanicEngine(),
            new LadinoMechanicEngine(),
            new MagoMechanicEngine(),
            new ClerigoMechanicEngine(),
            new GuardiaoMechanicEngine(),
            new CacadorMechanicEngine(),
            new NecromanteMechanicEngine(),
            new CronomanteMechanicEngine(),
            new TreinadorBestasMechanicEngine(),
            // Grupo B (10..18)
            new PaladinoMechanicEngine(),
            new MongeMechanicEngine(),
            new FeiticeiroMechanicEngine(),
            new BardoMechanicEngine(),
            new ArqueiroMechanicEngine(),
            new AssassinoMechanicEngine(),
            new XamaMechanicEngine(),
            new IlusionistaMechanicEngine(),
            new NinjaMechanicEngine(),
            // Grupo C (19..27)
            new BarbaroMechanicEngine(),
            new PirataMechanicEngine(),
            new AlquimistaMechanicEngine(),
            new EspadachimEspiritualMechanicEngine(),
            new CavaleiroDraconicoMechanicEngine(),
            new InvocadorEspiritosMechanicEngine(),
            new GuerreiroKiMechanicEngine(),
            new CavaleiroAntimagiaMechanicEngine(),
            new CeifadorSerraMechanicEngine(),
            // Grupo D (28..36)
            new DuelistaArcanosMechanicEngine(),
            new BruxoRunicoMechanicEngine(),
            new AndarilhoVazioMechanicEngine(),
            new CacadorCinzasMechanicEngine(),
            new LancaAereaMechanicEngine(),
            new EngenheiroArcanoMechanicEngine(),
            new CampeaoOlimpoMechanicEngine(),
            new PsionicoEsperMechanicEngine(),
            new MestreAlmasMechanicEngine()
        ];

        var dict = new Dictionary<string, IClassMechanicEngine>(StringComparer.OrdinalIgnoreCase);
        foreach (var eng in all)
            dict[eng.ClassId] = eng;
        return dict;
    }
}
