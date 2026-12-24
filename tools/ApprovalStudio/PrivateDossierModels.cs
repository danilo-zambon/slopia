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
