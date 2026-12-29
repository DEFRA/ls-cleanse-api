using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;
using Cleanse.Core.Domain.Datasets;
using Cleanse.Core.Domain.Imports;

namespace Cleanse.Core.Contracts;

internal static class DtoMappings
{
    /// <summary>
    /// The issue as the API reports it: with its holding's assignment, which is the only one that
    /// counts now. Pass null for an issue whose holding has nothing recorded.
    /// </summary>
    public static IssueDto ToDto(this Issue issue, Holding? holding) => new(
        issue.Id.Value,
        issue.GroupId,
        issue.RuleId,
        issue.RunId,
        issue.Status.ToWire(),
        issue.WorkflowStatus.ToWire(),
        holding?.AssignedTo,
        issue.Notes,
        issue.ExternalNotes,
        issue.Priority?.ToWire(),
        issue.ExternalReceivedAtUtc,
        issue.SuppressionExpiresAtUtc,
        issue.Context,
        issue.CreatedAtUtc,
        issue.UpdatedAtUtc,
        issue.ActivatedAtUtc,
        issue.DeactivatedAtUtc,
        issue.Version,
        holding?.AssignedUserId,
        holding?.AssignedUserFullName,
        holding?.AssignmentDetachedAtUtc,
        issue.OutcomeReasonId,
        issue.OutcomeReasonName,
        issue.SpolExclusive,
        holding?.AssistedDigital);

    public static HoldingDto ToDto(this Holding holding) => new(
        holding.Key.GroupId,
        holding.Key.Cph,
        holding.AssignedTo,
        holding.AssignedUserId,
        holding.AssignedUserFullName,
        holding.AssignmentDetachedAtUtc,
        holding.Version,
        holding.AssistedDigital,
        holding.SpolLockedAtUtc);

    public static HoldingNoteDto ToDto(this HoldingNote note) => new(
        note.Id,
        note.Text,
        note.Context,
        null,
        note.CreatedAtUtc,
        note.CreatedBy.Id,
        note.CreatedBy.DisplayName);

    public static CodedValueDto ToDto(this CodedValue value) => new(
        value.Id,
        value.List.ToWire(),
        value.Name,
        value.IsActive,
        value.CreatedAtUtc,
        value.UpdatedAtUtc,
        value.CategoryId);

    public static SettingsDto ToDto(this ServiceSettings settings) => new(
        settings.MinimumIssueAgeDays,
        settings.Rule04IncludeSamKeepers,
        settings.Rule04IncludeCtsLocationEmail);

    public static UserDto ToDto(this KnownUser user) => new(
        user.Id, user.Issuer, user.Subject, user.TenantId, user.ObjectId, user.ClientId,
        user.FullName, user.FirstLoggedInAtUtc, user.LastLoggedInAtUtc, user.Email, user.IsAssignable);

    public static RuleRunDto ToDto(this RuleRun run, DateTimeOffset now) => new(
        run.RunId,
        run.GroupId,
        run.State.ToString().ToLowerInvariant(),
        run.StartedAtUtc,
        run.FinishedAtUtc,
        run.AbandonReason,
        run.Counters.DetectionsProcessed,
        run.Counters.IssuesCreated,
        run.Counters.IssuesReactivated,
        run.Counters.IssuesUpdated,
        run.Counters.IssuesUnchanged,
        run.Counters.IssuesDeactivated,
        run.Progress.CurrentStage,
        run.Progress.RecordsProcessed,
        run.Progress.RecordsTotal,
        run.ProgressPercent,
        run.Elapsed(now).TotalSeconds,
        run.EstimatedCompletionAtUtc(now),
        run.HeartbeatAtUtc,
        run.CancellationRequested,
        run.Failure?.Message,
        run.Failure?.Detail);

    public static RuleRunSummaryDto ToSummaryDto(this RuleRun run, DateTimeOffset now) => new(
        run.RunId,
        run.GroupId,
        run.State.ToString().ToLowerInvariant(),
        run.StartedAtUtc,
        run.FinishedAtUtc,
        run.AbandonReason,
        run.Counters.DetectionsProcessed,
        run.Counters.IssuesCreated,
        run.Counters.IssuesReactivated,
        run.Counters.IssuesUpdated,
        run.Counters.IssuesUnchanged,
        run.Counters.IssuesDeactivated,
        run.Progress.CurrentStage,
        run.Progress.RecordsProcessed,
        run.Progress.RecordsTotal,
        run.ProgressPercent,
        run.Elapsed(now).TotalSeconds,
        run.EstimatedCompletionAtUtc(now),
        run.HeartbeatAtUtc,
        run.CancellationRequested,
        run.Failure?.Message);

    public static AuditEntryDto ToDto(this AuditEntry entry) => new(
        entry.Id,
        entry.IssueId?.Value,
        entry.RunId,
        entry.Kind.ToString(),
        entry.Actor.Id,
        entry.Actor.DisplayName,
        entry.Actor.Kind.ToString().ToLowerInvariant(),
        entry.AtUtc,
        [.. entry.Changes.Select(c => new AuditChangeDto(c.Field, c.From, c.To))]);

    public static IssueHistoryEntryDto ToDto(this IssueHistoryEntry entry) => new(
        entry.Id,
        entry.IssueId.Value,
        entry.ActionType.ToString(),
        entry.Comments,
        entry.CreatedAtUtc,
        entry.CreatedBy.Id,
        entry.CreatedBy.DisplayName);

    public static IssueStatusCountDto ToDto(this IssueStatusCount count) =>
        new(count.Status.ToWire(), count.WorkflowStatus.ToWire(), count.Count);

    public static PagedResult<TDto> MapToDto<TSource, TDto>(
        this PagedResult<TSource> source,
        Func<TSource, TDto> selector) => source.Map(selector);

    public static ImportJobDto ToDto(this ImportJob job) => new(
        job.Id,
        job.GroupId,
        job.FileName,
        job.Status.ToString().ToLowerInvariant(),
        job.Counters.TotalRows,
        job.Counters.ProcessedRows,
        job.Counters.PercentComplete,
        job.Counters.Matched,
        job.Counters.Unmatched,
        job.Counters.DuplicatesCollapsed,
        job.Counters.Invalid,
        job.RequestedBy,
        job.CreatedAtUtc,
        job.StartedAtUtc,
        job.FinishedAtUtc,
        job.FailureReason,
        job.DatasetId,
        job.Counters.UsersCreated,
        // A dataset's job has no file, and keeps that once its dataset is deleted.
        job.BlobKey is null ? ImportJobDto.DatasetSource : ImportJobDto.FileSource,
        job.Counters.IssuesCreated,
        job.Counters.ClosedUnmatched,
        job.Counters.Locked,
        job.Counters.NoLongerFound,
        job.Counters.ActionsRecorded,
        job.Statistics?.ToDto());

    public static ImportStatisticsDto ToDto(this ImportStatistics statistics) => new(
        [
            .. statistics.Statuses
                .OrderBy(status => StatusNames.TryParseWorkflowStatus(status.CleanseStatus, out var mapped) ? (int)mapped : int.MaxValue)
                .ThenByDescending(status => status.Items)
                .ThenBy(status => status.SpolStatus, StringComparer.Ordinal)
                .Select(status => new ImportStatusOutcomeDto(
                    status.SpolStatus, status.CleanseStatus, status.Items, status.Applied, status.StatusChanged,
                    status.Locked, status.Created, status.Ignored, status.NotApplied))
        ],
        [
            .. statistics.StatusChanges
                .OrderByDescending(change => change.Issues)
                .ThenBy(change => change.From, StringComparer.Ordinal)
                .ThenBy(change => change.To, StringComparer.Ordinal)
                .Select(change => new ImportStatusChangeDto(change.From, change.To, change.Issues))
        ],
        statistics.IssuesOtherwiseChanged,
        statistics.IssuesUnchanged,
        statistics.SpolIssuesMatched,
        statistics.SpolIssuesAtEnd,
        statistics.Holdings,
        statistics.HoldingsLocked,
        statistics.AssigneesChanged,
        statistics.AssistedDigital,
        statistics.NotAssistedDigital,
        statistics.AssistedDigitalChanged,
        statistics.PeopleNamed,
        statistics.ActionTypesAdded,
        [.. MostFirst(statistics.Actions)],
        statistics.ActionsAdded,
        statistics.ActionsRemoved,
        [.. MostFirst(statistics.Reports)]);

    private static IEnumerable<ImportCountDto> MostFirst(IEnumerable<ImportCount> counts) => counts
        .OrderByDescending(count => count.Count)
        .ThenBy(count => count.Name, StringComparer.Ordinal)
        .Select(count => new ImportCountDto(count.Name, count.Count));

    /// <summary>Pass the dataset's newest import job, or null when it has never been processed.</summary>
    public static SpolDatasetDto ToDto(this SpolDataset dataset, ImportJob? lastProcessing) => new(
        dataset.Id,
        dataset.Name,
        dataset.Status.ToString().ToLowerInvariant(),
        dataset.RowCount,
        dataset.ExpectedRows,
        dataset.CreatedByName,
        dataset.CreatedAtUtc,
        dataset.UpdatedAtUtc,
        dataset.LoadStartedAtUtc,
        dataset.LastLoadedAtUtc,
        lastProcessing is null
            ? null
            : new SpolDatasetProcessingDto(
                lastProcessing.Id,
                lastProcessing.Status.ToString().ToLowerInvariant(),
                lastProcessing.CreatedAtUtc,
                lastProcessing.FinishedAtUtc),
        dataset.Version);
}
