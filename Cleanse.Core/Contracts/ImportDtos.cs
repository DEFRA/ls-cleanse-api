using Cleanse.Core.Domain;
using Cleanse.Core.Domain.Imports;

namespace Cleanse.Core.Contracts;

/// <summary>
/// One row of an external extract, already parsed and normalised. Carries only human-axis state,
/// the contact dates and what the holding takes from it, so an import can never disturb what the
/// rules engine owns.
/// </summary>
public sealed record ExternalIssueRow
{
    /// <summary>The SharePoint item ID, or an earlier upload's row in its file.</summary>
    public required long RowNumber { get; init; }

    public required IssueId IssueId { get; init; }

    /// <summary>
    /// The CPH the item names, which is its holding. Null for an earlier upload's row, whose
    /// holding is its issue's.
    /// </summary>
    public string? Cph { get; init; }

    /// <summary>The rule the item names, the rule an issue made from it is for.</summary>
    public string? RuleId { get; init; }

    /// <summary>Null when the source's status is blank or one Cleanse does not know.</summary>
    public WorkflowStatus? WorkflowStatus { get; init; }

    /// <summary>The status as the source wrote it, which the import's report counts items by.</summary>
    public string? SourceStatus { get; init; }

    public string? ExternalNotes { get; init; }

    public bool HasAssignee { get; init; }

    /// <summary>The assignee as SPOL names them, or their email address when that is all it gives.</summary>
    public string? AssignedTo { get; init; }

    /// <summary>Matched before <see cref="AssignedTo"/>, which is then matched by name only.</summary>
    public string? AssignedEmail { get; init; }

    public IssuePriority? Priority { get; init; }

    public DateTimeOffset? ReceivedAtUtc { get; init; }

    /// <summary>Whether SPOL says the keeper is assisted digital. Null when it does not say.</summary>
    public bool? AssistedDigital { get; init; }

    /// <summary>
    /// The context an issue made from the item takes, and an issue SPOL raised keeps current.
    /// Null when the item cannot become an issue, such as one whose CPH is not a CPH.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Context { get; init; }

    /// <summary>Dated contact events, mapped straight from the source columns with no inference
    /// about what the contact actually was.</summary>
    public IReadOnlyList<ExternalContactEvent> Contacts { get; init; } = [];

    internal ExternalIssueState ToState() => new()
    {
        WorkflowStatus = WorkflowStatus,
        ExternalNotes = ExternalNotes,
        Priority = Priority,
        ReceivedAtUtc = ReceivedAtUtc,
        Context = Context
    };
}

public sealed record ExternalContactEvent(string Column, HistoryActionType ActionType, DateTimeOffset AtUtc);

/// <summary>Someone an extract assigns work to. One with no email address is matched by name only.</summary>
public sealed record ExternalAssignee(string? Email, string? Name);

/// <summary>What one batch did, counted as <see cref="ImportJobCounters"/> counts it.</summary>
public sealed record ImportBatchResult(
    int RowsProcessed,
    int Matched,
    int Unmatched,
    int ActionsRecorded,
    int IssuesCreated = 0,
    int ClosedUnmatched = 0,
    int Locked = 0,
    int NoLongerFound = 0)
{
    public static readonly ImportBatchResult Empty = new(0, 0, 0, 0);
}

/// <summary>
/// An import job, with what it has done so far: see <see cref="ImportJobCounters"/> for what each
/// count means. Jobs from before a count was kept report 0 for it.
/// </summary>
public sealed record ImportJobDto(
    Guid Id,
    string GroupId,
    string FileName,
    string Status,
    int TotalRows,
    int ProcessedRows,
    int PercentComplete,
    int Matched,
    int Unmatched,
    int DuplicatesCollapsed,
    int Invalid,
    string RequestedBy,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? FinishedAtUtc,
    string? FailureReason,
    Guid? DatasetId,
    int UsersCreated,
    string Source,
    int IssuesCreated = 0,
    int ClosedUnmatched = 0,
    int Locked = 0,
    int NoLongerFound = 0,
    int ActionsRecorded = 0,
    ImportStatisticsDto? Statistics = null)
{
    /// <summary>A dataset's job, whose report names items by SharePoint item ID.</summary>
    public const string DatasetSource = "dataset";

    /// <summary>An earlier upload's job, whose report names rows in the file.</summary>
    public const string FileSource = "file";
}

/// <summary>
/// What an import did in detail, for its report; see <see cref="ImportStatistics"/>. Statuses are
/// in the order Cleanse lists workflow statuses, with SPOL's unknown ones last; status changes,
/// action types and report reasons come most first. Null for an import from before these were kept.
/// </summary>
public sealed record ImportStatisticsDto(
    IReadOnlyList<ImportStatusOutcomeDto> Statuses,
    IReadOnlyList<ImportStatusChangeDto> StatusChanges,
    int IssuesOtherwiseChanged,
    int IssuesUnchanged,
    int SpolIssuesMatched,
    int? SpolIssuesAtEnd,
    int Holdings,
    int HoldingsLocked,
    int AssigneesChanged,
    int AssistedDigital,
    int NotAssistedDigital,
    int AssistedDigitalChanged,
    int PeopleNamed,
    IReadOnlyList<string> ActionTypesAdded,
    IReadOnlyList<ImportCountDto> Actions,
    int ActionsAdded,
    int ActionsRemoved,
    IReadOnlyList<ImportCountDto> Reports);

/// <summary>What became of the items with one status in SPOL; see <see cref="ImportStatusOutcome"/>.</summary>
public sealed record ImportStatusOutcomeDto(
    string SpolStatus,
    string? CleanseStatus,
    int Items,
    int Applied,
    int StatusChanged,
    int Locked,
    int Created,
    int Ignored,
    int NotApplied);

public sealed record ImportStatusChangeDto(string From, string To, int Issues);

public sealed record ImportCountDto(string Name, int Count);

public sealed record ImportRejectionDto(long RowNumber, string? IssueId, string Reason, string Detail);
