using System.Globalization;
using Cleanse.Core.Abstractions;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;
using Cleanse.Core.Domain.Imports;
using Cleanse.Core.Domain.Mi;
using Cleanse.Core.Users;

namespace Cleanse.Core.Commands.Imports;

/// <summary>
/// Applies one batch of an external extract. A batch holds every item of each holding in it, so
/// what is worked out for a holding here is the whole of it. Running the same rows again changes
/// nothing.
/// <list type="bullet">
/// <item>An item that matches an issue gives it the item's status, notes, priority and date received.</item>
/// <item>An item open in SPOL that matches no issue becomes an issue raised from SPOL.</item>
/// <item>An item closed in SPOL that matches no issue is ignored, and only counted.</item>
/// <item>Each holding takes its assignee, matched by email address then by unique name, and its
/// assisted digital flag from its items. Their contact dates become Phone call and Letter sent
/// actions, one of each a day, credited to the person SPOL had the item with.</item>
/// <item>A holding changed in Cleanse is locked: nothing about it or its issues changes, though
/// its SPOL actions are still added.</item>
/// <item>What became of each item, by its status in SPOL, and what the batch changed are added to
/// the job's <see cref="ImportStatistics"/>.</item>
/// </list>
/// <see cref="RegisterImportAssigneesCommand"/> adds the assignees Cleanse does not know before the
/// first batch. A holding SPOL gives to someone who can't be assigned holdings is left unassigned,
/// with a warning.
/// </summary>
public sealed record ApplyImportBatchCommand(
    Guid ImportJobId,
    IReadOnlyCollection<ExternalIssueRow> Rows,
    Actor Actor) : ICommand<ImportBatchResult>;

internal sealed class ApplyImportBatchCommandHandler(
    IImportJobStore imports,
    IIssueStore issues,
    IHoldingStore holdings,
    IHoldingActivityStore activity,
    ICodedValueStore codedValues,
    IAuditStore audit,
    IUserStore users,
    TimeProvider clock)
    : ICommandHandler<ApplyImportBatchCommand, ImportBatchResult>
{
    private static readonly IReadOnlyList<AuditChange> CreationChanges =
    [
        new(nameof(Issue.Status), null, StatusNames.Active),
        new(nameof(Issue.WorkflowStatus), null, StatusNames.Todo),
        new(nameof(Issue.SpolExclusive), null, bool.TrueString)
    ];

    /// <summary>What an item's changes are called when the report says they were not applied.</summary>
    private static readonly Dictionary<string, string> FieldNames = new(StringComparer.Ordinal)
    {
        [nameof(Issue.WorkflowStatus)] = "status",
        [nameof(Issue.ExternalNotes)] = "notes",
        [nameof(Issue.Priority)] = "priority",
        [nameof(Issue.ExternalReceivedAtUtc)] = "date received"
    };

    // Excel exports carry non-breaking and doubled spaces that a typed name would not.
    private static string NameKey(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task<Result<ImportBatchResult>> HandleAsync(
        ApplyImportBatchCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Rows);
        ArgumentNullException.ThrowIfNull(command.Actor);

        var job = await imports.GetAsync(command.ImportJobId, cancellationToken);
        if (job is null)
        {
            return DomainErrors.ImportNotFound(command.ImportJobId);
        }

        if (job.Status != ImportJobStatus.Processing)
        {
            return DomainErrors.ImportNotProcessing(job.Id, job.Status.ToString().ToLowerInvariant());
        }

        if (command.Rows.Count == 0)
        {
            return ImportBatchResult.Empty;
        }

        var now = clock.GetUtcNow();
        var groupId = job.GroupId;
        var runId = job.Id.ToString();
        var rows = command.Rows.ToList();

        var existing = (await issues.GetManyAsync([.. rows.Select(r => r.IssueId)], cancellationToken))
            .ToDictionary(issue => issue.Id.Value, StringComparer.Ordinal);

        var directory = await LoadDirectoryAsync(cancellationToken);
        var byEmail = directory.Where(user => user.Email is not null)
            .ToDictionary(user => user.Email!, StringComparer.Ordinal);
        var byName = directory.GroupBy(user => NameKey(user.FullName), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);

        // The person an item names, by email address if it has one, or else by a name only one user has.
        (KnownUser? User, string? Warning) Match(ExternalIssueRow row)
        {
            var named = Text(row.AssignedTo);
            if (EmailAddress.TryNormalise(Text(row.AssignedEmail) ?? named, out var email))
            {
                return byEmail.TryGetValue(email, out var user) ? (user, null) : (null, ImportRejectionReasons.AssigneeUnmatched);
            }

            if (named is null)
            {
                return (null, null);
            }

            byName.TryGetValue(NameKey(named), out var candidates);
            return candidates is { Count: 1 }
                ? (candidates[0], null)
                : (null, candidates is { Count: > 1 } ? ImportRejectionReasons.AssigneeAmbiguous : ImportRejectionReasons.AssigneeUnmatched);
        }

        // An item's holding is its issue's, or for an item with no issue the CPH it names.
        HoldingKey? KeyOf(ExternalIssueRow row) =>
            existing.TryGetValue(row.IssueId.Value, out var issue)
                ? string.Equals(issue.GroupId, groupId, StringComparison.Ordinal) ? HoldingKey.For(issue) : null
                : Text(row.Cph) is { } cph ? new HoldingKey(groupId, cph) : null;

        var keys = rows.Select(KeyOf).OfType<HoldingKey>().Distinct().ToList();
        var stored = keys.Count == 0
            ? []
            : (await holdings.GetManyAsync(groupId, [.. keys.Select(key => key.Cph)], cancellationToken))
                .ToDictionary(holding => holding.Key);
        var loadedVersions = keys.ToDictionary(key => key, key => stored.GetValueOrDefault(key)?.Version ?? 0);
        var touched = new Dictionary<HoldingKey, Holding>();

        Holding HoldingAt(HoldingKey key) =>
            touched.GetValueOrDefault(key) ?? stored.GetValueOrDefault(key) ?? Holding.New(key, now);

        bool IsLocked(HoldingKey key) => stored.GetValueOrDefault(key)?.IsLockedFromSpol == true;

        var auditEntries = new List<AuditEntry>();
        var rejections = new List<ImportJobRejection>();
        int matched = 0, unmatched = 0, created = 0, closedUnmatched = 0, locked = 0, noLongerFound = 0;

        // The items whose issue there is now. Their holdings take their assignee, flag and actions.
        var applied = new List<(ExternalIssueRow Row, HoldingKey Key)>();
        var statistics = new ImportStatisticsBuilder();

        foreach (var row in rows)
        {
            if (existing.TryGetValue(row.IssueId.Value, out var issue))
            {
                if (!string.Equals(issue.GroupId, groupId, StringComparison.Ordinal))
                {
                    unmatched++;
                    statistics.Item(row, ImportItemOutcome.NotApplied);
                    rejections.Add(new ImportJobRejection(job.Id, row.RowNumber, row.IssueId.Value,
                        ImportRejectionReasons.IssueNotFound, "No issue exists in the import group."));
                    continue;
                }

                var key = HoldingKey.For(issue);
                if (key is { } holdingKey)
                {
                    applied.Add((row, holdingKey));
                }

                if (issue.SpolExclusive)
                {
                    statistics.SpolIssuesMatched++;
                }

                if (key is { } lockedKey && IsLocked(lockedKey))
                {
                    locked++;
                    statistics.Item(row, ImportItemOutcome.Locked);
                    if (NotApplied(issue, row, stored[lockedKey].SpolLockedAtUtc!.Value, now) is { } detail)
                    {
                        rejections.Add(new ImportJobRejection(job.Id, row.RowNumber, issue.Id.Value,
                            ImportRejectionReasons.HoldingLocked, detail));
                    }

                    continue;
                }

                matched++;
                if (row.WorkflowStatus == WorkflowStatus.Todo && issue.Status == IssueStatus.Inactive)
                {
                    noLongerFound++;
                }

                var expectedVersion = issue.Version;
                var change = issue.ApplyExternalState(row.ToState(), now);
                if (change.Changes.FirstOrDefault(c => c.Field == nameof(Issue.WorkflowStatus)) is { } statusChange)
                {
                    statistics.Item(row, ImportItemOutcome.StatusChanged);
                    statistics.StatusChange(statusChange.From ?? string.Empty, statusChange.To ?? string.Empty);
                }
                else
                {
                    statistics.Item(row, ImportItemOutcome.Applied);
                    if (change.IsMaterial)
                    {
                        statistics.IssuesOtherwiseChanged++;
                    }
                    else
                    {
                        statistics.IssuesUnchanged++;
                    }
                }

                if (change.IsMaterial)
                {
                    if (!await issues.SaveAsync(issue, expectedVersion, cancellationToken))
                    {
                        return DomainErrors.ConcurrencyConflict(issue.Id.Value, expectedVersion, expectedVersion + 1);
                    }

                    auditEntries.Add(AuditEntry.ForIssue(issue.Id, change, command.Actor, now, runId));
                }

                continue;
            }

            if (row.WorkflowStatus is WorkflowStatus.Resolved or WorkflowStatus.Nonactionable)
            {
                closedUnmatched++;
                statistics.Item(row, ImportItemOutcome.Ignored);
                continue;
            }

            if (row.WorkflowStatus is null)
            {
                unmatched++;
                statistics.Item(row, ImportItemOutcome.NotApplied);
                rejections.Add(new ImportJobRejection(job.Id, row.RowNumber, row.IssueId.Value,
                    ImportRejectionReasons.UnknownStatus,
                    "No issue matches the item, and its status is blank or not one Cleanse knows, so no issue was made from it."));
                continue;
            }

            if (row.Context is null || Text(row.Cph) is not { } itemCph || Text(row.RuleId) is not { } ruleId)
            {
                unmatched++;
                statistics.Item(row, ImportItemOutcome.NotApplied);
                rejections.Add(new ImportJobRejection(job.Id, row.RowNumber, row.IssueId.Value,
                    ImportRejectionReasons.InvalidRow,
                    $"No issue matches the item, and its CPH '{row.Cph?.Trim()}' is not in the form 12/345/6789, so no issue was made from it."));
                continue;
            }

            var raised = Issue.FromSpol(row.IssueId, groupId, ruleId, row.ToState(), now);

            // Version 0 only inserts, so an issue the rules raised meanwhile is never replaced.
            if (!await issues.SaveAsync(raised, 0, cancellationToken))
            {
                return DomainErrors.ConcurrencyConflict(raised.Id.Value, 0, 1);
            }

            created++;
            statistics.Item(row, ImportItemOutcome.Created);
            existing[raised.Id.Value] = raised;
            auditEntries.Add(AuditEntry.ForIssue(
                raised.Id, new IssueChange(AuditEventKind.IssueCreated, CreationChanges), command.Actor, now, runId));
            applied.Add((row, new HoldingKey(groupId, itemCph)));
        }

        var holdingsInBatch = applied.Select(entry => entry.Key).Distinct().ToList();
        statistics.Holdings = holdingsInBatch.Count;
        statistics.HoldingsLocked = holdingsInBatch.Count(IsLocked);

        foreach (var holding in applied.GroupBy(entry => entry.Key))
        {
            var key = holding.Key;
            if (IsLocked(key))
            {
                continue;
            }

            // The extract was reduced to one item per CPH carrying the holding's assignee.
            foreach (var row in holding.Select(entry => entry.Row).Where(row => row.HasAssignee))
            {
                var current = HoldingAt(key);
                if (current.AssignmentDetachedAtUtc is not null)
                {
                    continue;
                }

                // Kept as text when no single user matches: the name SPOL gives, or else the address.
                var assignee = Text(row.AssignedTo) ?? Text(row.AssignedEmail);
                var (user, warning) = Match(row);
                var detail = "Assignment warning: kept as text, because no single known user has that name.";
                if (user is { IsAssignable: false })
                {
                    warning = ImportRejectionReasons.AssigneeNotAssignable;
                    detail = $"Assignment warning: left unassigned, because {user.FullName} can't be assigned holdings.";
                    user = null;
                    assignee = null;
                }

                var assignment = current.SyncAssignment(user, assignee, now);
                if (assignment.IsMaterial)
                {
                    touched[key] = current;
                    statistics.AssigneesChanged++;
                    auditEntries.Add(AuditEntry.ForHolding(key, assignment, command.Actor, now, runId));
                }

                if (warning is not null)
                {
                    rejections.Add(new ImportJobRejection(job.Id, row.RowNumber, row.IssueId.Value, warning, detail));
                }
            }

            var yes = holding.Select(entry => entry.Row).Where(row => row.AssistedDigital == true).ToList();
            var no = holding.Select(entry => entry.Row).Where(row => row.AssistedDigital == false).ToList();
            if (yes.Count > 0 || no.Count > 0)
            {
                if (yes.Count > 0 && no.Count > 0)
                {
                    rejections.Add(new ImportJobRejection(job.Id, yes[0].RowNumber, yes[0].IssueId.Value,
                        ImportRejectionReasons.AssistedDigitalConflict,
                        $"Items {Items(yes)} for CPH {key.Cph} say the keeper is assisted digital and items {Items(no)} say not. " +
                        "The holding is marked assisted digital."));
                }

                var current = HoldingAt(key);
                var flagged = current.SyncAssistedDigital(yes.Count > 0, now);
                if (yes.Count > 0)
                {
                    statistics.AssistedDigital++;
                }
                else
                {
                    statistics.NotAssistedDigital++;
                }

                if (flagged.IsMaterial)
                {
                    touched[key] = current;
                    statistics.AssistedDigitalChanged++;
                    auditEntries.Add(AuditEntry.ForHolding(key, flagged, command.Actor, now, runId));
                }
            }
        }

        var actions = await SpolActionsAsync(applied, Match, statistics, command.Actor, now, cancellationToken);
        var replacing = keys.Where(key => !IsLocked(key)).Select(key => key.Cph).ToList();
        if (actions.Count > 0 || replacing.Count > 0)
        {
            var saved = await activity.SaveSpolActionsAsync(groupId, actions, replacing, cancellationToken);
            statistics.ActionsAdded = saved.Added;
            statistics.ActionsRemoved = saved.Removed;
        }

        foreach (var action in actions)
        {
            statistics.Action(action.ActionTypeName);
        }

        foreach (var (key, holding) in touched)
        {
            if (!await holdings.SaveAsync(holding, loadedVersions[key], cancellationToken))
            {
                return DomainErrors.HoldingConcurrencyConflict(key.Cph, loadedVersions[key], loadedVersions[key] + 1);
            }
        }

        if (auditEntries.Count > 0)
        {
            await audit.AppendBatchAsync(auditEntries, cancellationToken);
        }

        if (rejections.Count > 0)
        {
            await imports.AddRejectionsAsync(rejections, cancellationToken);
        }

        foreach (var rejection in rejections)
        {
            statistics.Report(rejection.Reason);
        }

        var result = new ImportBatchResult(
            rows.Count, matched, unmatched, actions.Count, created, closedUnmatched, locked, noLongerFound);
        var progress = job.RecordProgress(
            ImportJobCounters.Empty with
            {
                ProcessedRows = result.RowsProcessed,
                Matched = result.Matched,
                Unmatched = result.Unmatched,
                IssuesCreated = result.IssuesCreated,
                ClosedUnmatched = result.ClosedUnmatched,
                Locked = result.Locked,
                NoLongerFound = result.NoLongerFound,
                ActionsRecorded = result.ActionsRecorded
            },
            now,
            statistics.Build());

        if (progress.IsFailure)
        {
            return progress.ToFailure<ImportBatchResult>();
        }

        await imports.SaveAsync(job, cancellationToken);
        return result;
    }

    /// <summary>
    /// The holdings' contact dates as actions: one of each kind a day at a holding, however many
    /// items carry the date. Each is credited to the person SPOL had it with: the holding's
    /// assignee if their item carries the date, or else whoever the lowest item carrying it names.
    /// </summary>
    private async Task<List<HoldingAction>> SpolActionsAsync(
        IReadOnlyList<(ExternalIssueRow Row, HoldingKey Key)> applied,
        Func<ExternalIssueRow, (KnownUser? User, string? Warning)> match,
        ImportStatisticsBuilder statistics,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var dated = applied
            .SelectMany(entry => entry.Row.Contacts.Select(contact => (entry.Key, entry.Row, Contact: contact)))
            .GroupBy(entry => (entry.Key, entry.Contact.ActionType, Day: MiCalendar.UkDay(entry.Contact.AtUtc)))
            .ToList();
        if (dated.Count == 0)
        {
            return [];
        }

        var (types, added) = await SpolActionTypes.EnsureAsync(codedValues, audit, actor, now, cancellationToken);
        statistics.ActionTypesAdded(added);
        var actions = new List<HoldingAction>(dated.Count);
        foreach (var same in dated)
        {
            var (key, kind, day) = same.Key;
            var credited = same
                .Select(entry => entry.Row)
                .OrderByDescending(row => row.HasAssignee)
                .ThenBy(row => row.RowNumber)
                .First();
            var user = match(credited).User;

            actions.Add(HoldingAction.FromSpol(
                DeterministicId.ForSpolAction(key, kind.ToString(), day),
                DeterministicId.ForSpolActionBatch(key, day, user?.Id),
                key,
                types[kind],
                same.Min(entry => entry.Contact.AtUtc),
                actor,
                user));
        }

        return actions;
    }

    /// <summary>
    /// What the report says about an item at a locked holding, or null when applying it would
    /// have changed nothing anyway. Worked out on a copy, so the issue itself is untouched.
    /// </summary>
    private static string? NotApplied(Issue issue, ExternalIssueRow row, DateTimeOffset lockedAt, DateTimeOffset now)
    {
        var change = Issue.FromSnapshot(issue.ToSnapshot()).ApplyExternalState(row.ToState(), now);
        if (!change.IsMaterial)
        {
            return null;
        }

        var fields = change.Changes
            .Select(c => FieldNames.GetValueOrDefault(c.Field) ?? (c.Field.StartsWith("context.", StringComparison.Ordinal) ? "details" : null))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var status = change.Changes.FirstOrDefault(c => c.Field == nameof(Issue.WorkflowStatus));
        var what = fields.Count switch
        {
            0 => "changes",
            1 => fields[0],
            _ => $"{string.Join(", ", fields.Take(fields.Count - 1))} and {fields[^1]}"
        };

        var detail = $"The holding was changed in Cleanse on {UkTime.Day(lockedAt)}, so SPOL's {what} for this item {(fields.Count > 1 ? "were" : "was")} not applied.";
        return status is null
            ? detail
            : $"{detail} SPOL has {Label(status.To)}; Cleanse has {Label(status.From)}.";
    }

    private static string Label(string? status) =>
        StatusNames.TryParseWorkflowStatus(status, out var parsed) ? parsed.ToLabel() : status ?? "none";

    private static string Items(IEnumerable<ExternalIssueRow> rows) =>
        string.Join(", ", rows.Select(row => row.RowNumber.ToString(CultureInfo.InvariantCulture)));

    private async Task<List<KnownUser>> LoadDirectoryAsync(CancellationToken cancellationToken)
    {
        var directory = new List<KnownUser>();
        for (var pageNumber = 1; ; pageNumber++)
        {
            var page = await users.SearchAsync(new PageRequest(pageNumber, PageRequest.MaxPageSize), cancellationToken);
            directory.AddRange(page.Items.Where(user => !string.IsNullOrWhiteSpace(user.FullName)));
            if ((long)pageNumber * PageRequest.MaxPageSize >= page.TotalCount)
            {
                return directory;
            }
        }
    }
}
