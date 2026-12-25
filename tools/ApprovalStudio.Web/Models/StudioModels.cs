using System.Text.Json.Serialization;
using Slopia.Contracts;

namespace ApprovalStudio.Web.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReviewStatus : byte
{
    PendingReview = 0,
    Approved = 1,
    Rejected = 2,
    Deferred = 3,
    NeedsReformulation = 4,
    Published = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ApprovalCategory : byte
{
    ActiveSkill = 0,
    Keystone = 1,
    Ultimate = 2,
    Bridge = 3,
    ItemSkill = 4,
    PassiveOrModifier = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TreePositionBand : byte
{
    Beginning = 0,
    Middle = 1,
    End = 2,
    Standalone = 3
}

public sealed record PrivateSkillReference(
    string SkillId,
    string WorkCode,
    string AnimeTitle,
    string CharacterName,
    string CharacterRole,
    string TechniqueName,
    string Notes);

public sealed record SkillVersionRecord(
    long VersionId,
    string SkillId,
    int VersionNumber,
    ReviewStatus Status,
    ApprovalCategory ApprovalCategory,
    string SkillJson,
    string GlossaryJson,
    string VisualSignature,
    double PowerIndex,
    PowerGrade Grade,
    bool IsWithinBand,
    bool IsPublished,
    string? SuggestionText,
    long? ParentVersionId,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewNotes);

public sealed record ConstellationNodeReviewRecord(
    string NodeId,
    string? PowerSourceId,
    byte Ring,
    bool IsBridgeNode,
    string? GrantedSkillId,
    ApprovalCategory ApprovalCategory,
    ReviewStatus Status,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAtUtc);

public sealed record StudioReleaseRecord(
    long ReleaseId,
    int ReleaseNumber,
    string ContentHash,
    string PakFileName,
    int SkillCount,
    int NodeCount,
    string PublishedBy,
    DateTimeOffset PublishedAtUtc,
    string Summary,
    bool IsRollback,
    int? RolledBackFromRelease);

public sealed record StudioSessionInfo(
    long UserId,
    string Username,
    string Role,
    string CsrfToken,
    DateTimeOffset ExpiresAtUtc);

public sealed record AiIndividualityQueueRecord(
    long QueueId,
    string IndividualityId,
    string WorkCode,
    string CharacterName,
    ReviewStatus Status,
    int AttemptsUsed,
    int FunScore,
    int FidelityScore,
    int UnresolvedCriticalUncertainties,
    string DossierJson,
    string DraftJson,
    string StageReportsJson,
    DateTimeOffset CreatedAtUtc,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewNotes);

public sealed record StudioWebOptions(
    string DataDirectory,
    string PrivateReferencesDirectory,
    string PrivateStateDirectory,
    string BundleOutputPath,
    string ReleasesDirectory,
    string AdminUsername,
    string AdminPassword,
    string? OllamaBaseUrl = null,
    string OllamaModel = "qwen2.5:14b");
