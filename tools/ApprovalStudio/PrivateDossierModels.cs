namespace ApprovalStudio;

public sealed record CharacterAbilityReference(
    string CharacterRole, // "Principal" | "Secundario"
    string OriginalCharacterAndTechnique,
    string MechanicFantasyAndRules,
    string SuggestedGrade);

/// <summary>
/// Modelo estritamente privado (lido apenas de tools/ApprovalStudio/private-references/, ignorado no Git)
/// que orienta o curador e o LLM local sobre o funcionamento original da obra sem jamais ir para o bundle público.
/// </summary>
public sealed record PrivateWorkReferenceDossier(
    string WorkCode,
    int PriorityOrder,
    string OriginalWorkTitle,
    string PowerSystemRules,
    IReadOnlyList<CharacterAbilityReference> Abilities);

/// <summary>
/// Incerteza explícita marcada na Etapa 1 (Ficha do Personagem) para revisão humana ou pesquisa adicional.
/// </summary>
public sealed record DossierUncertainty(
    string Topic,
    string Description,
    bool IsCritical,
    bool Resolved = false);

/// <summary>
/// Etapa 1 do Pipeline de IA Offline: Ficha estruturada do personagem (estritamente privada no ApprovalStudio).
/// Jamais incluída no bundle público (.pak).
/// </summary>
public sealed record CharacterDossierSheet(
    string DossierId,
    string WorkCode,
    string OriginalWorkTitle,
    string CharacterName,
    string CharacterRole, // "Principal" | "Secundario"
    string PowerSystemFantasy,
    IReadOnlyList<string> CorePowers,
    IReadOnlyList<string> ActivationRulesAndCosts,
    IReadOnlyList<string> HardLimitsAndWeaknesses,
    string EvolutionEarlyMidLate,
    string VisualIdentityNotes,
    IReadOnlyList<string> ExpectedMechanicTags,
    IReadOnlyList<string> Sources,
    IReadOnlyList<DossierUncertainty> Uncertainties);
