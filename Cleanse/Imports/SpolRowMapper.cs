using System.Globalization;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;
using Cleanse.Rules.Domain;

namespace Cleanse.Api.Imports;

/// <summary>
/// Turns raw rows into issue updates. The collapse rule is deterministic so that importing the
/// same extract twice produces identical state, which is the whole point of the exercise.
/// </summary>
public static class SpolRowMapper
{
    /// <summary>
    /// Most advanced human outcome wins. 18 keys in the source extract appear twice, and without
    /// a fixed precedence two runs of the same file could disagree.
    /// </summary>
    private static int Rank(WorkflowStatus? status) => status switch
    {
        WorkflowStatus.Resolved => 4,
        WorkflowStatus.Nonactionable => 3,
        WorkflowStatus.Todo => 1,
        _ => 0
    };

    /// <summary>Cleanse retired In progress, so SPOL's is imported as To do.</summary>
    public static WorkflowStatus? MapStatus(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "new" => WorkflowStatus.Todo,
        "in progress" => WorkflowStatus.Todo,
        "completed" => WorkflowStatus.Resolved,
        "unable to action" => WorkflowStatus.Nonactionable,
        _ => null
    };

    /// <summary>Source values carry a rank prefix, such as "4. Low"; only the word matters.</summary>
    public static IssuePriority? MapPriority(string? priority)
    {
        if (string.IsNullOrWhiteSpace(priority))
        {
            return null;
        }

        var word = priority.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[^1];
        return StatusNames.TryParsePriority(word, out var parsed) ? parsed : null;
    }

    /// <summary>
    /// Collapses rows sharing a key, then projects to the external state Core applies. Rows
    /// without a usable key are returned separately so they can be reported rather than dropped.
    /// The contact dates of every row sharing a key are kept, because they are the holding's.
    /// <paramref name="rules"/> describes a rule by its number, so an issue raised from SPOL is
    /// described as the rules would describe it.
    /// </summary>
    public static SpolBatch Project(IEnumerable<SpolRow> rows, Func<string, RuleDescriptor?>? rules = null)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var byKey = new Dictionary<string, SpolRow>(StringComparer.Ordinal);
        var contacts = new Dictionary<string, List<ExternalContactEvent>>(StringComparer.Ordinal);
        var invalid = new List<SpolRow>();
        var collapsed = 0;

        foreach (var row in rows)
        {
            if (!row.IsKeyed)
            {
                invalid.Add(row);
                continue;
            }

            var key = row.ToIssueId().Value;
            if (!contacts.TryGetValue(key, out var dated))
            {
                contacts[key] = dated = [];
            }

            dated.AddRange(row.Contacts.Where(contact => !dated.Contains(contact)));

            if (!byKey.TryGetValue(key, out var existing))
            {
                byKey[key] = row;
                continue;
            }

            collapsed++;
            if (Wins(row, existing))
            {
                byKey[key] = row;
            }
        }

        var carriers = new HashSet<long>();
        var conflicts = new List<AssigneeConflict>();
        foreach (var holding in byKey.Values.Where(row => row.HasAssignee).GroupBy(row => row.Cph!.Trim(), StringComparer.Ordinal))
        {
            var winner = AssigneeOf(holding);
            carriers.Add(winner.RowNumber);

            var named = holding.Where(row => row.AssigneeKey is not null).ToList();
            if (named.Select(row => row.AssigneeKey).Distinct(StringComparer.Ordinal).Count() > 1)
            {
                conflicts.Add(new AssigneeConflict(winner, [.. named.Select(row => row.RowNumber).Order()]));
            }
        }

        var projected = byKey.Values
            .Select(row => new ExternalIssueRow
            {
                RowNumber = row.RowNumber,
                IssueId = row.ToIssueId(),
                Cph = row.Cph!.Trim(),
                RuleId = row.RuleNo!.Trim(),
                WorkflowStatus = MapStatus(row.Status),
                SourceStatus = row.Status?.Trim(),
                ExternalNotes = row.Notes,
                // Assignment belongs to the holding, so only one row per CPH carries it.
                HasAssignee = row.HasAssignee && carriers.Contains(row.RowNumber),
                AssignedTo = row.AssignedTo,
                AssignedEmail = row.AssignedEmail,
                Priority = MapPriority(row.Priority),
                ReceivedAtUtc = row.DateReceived,
                AssistedDigital = row.AssistedDigital,
                Context = ContextOf(row, rules),
                Contacts = contacts[row.ToIssueId().Value]
            })
            .ToList();

        return new SpolBatch(
            projected,
            invalid,
            collapsed,
            FindSuspectDates(byKey.Values),
            [.. conflicts.OrderBy(c => c.Row.RowNumber)],
            [.. byKey.Values.Where(row => row.Assignees.Count > 1).OrderBy(row => row.RowNumber)]);
    }

    /// <summary>
    /// The rows in batches of about <paramref name="size"/>, never splitting a holding's rows
    /// between batches, because a holding's assignee, flag and actions come from all of them.
    /// </summary>
    public static IEnumerable<ExternalIssueRow[]> ByHolding(IEnumerable<ExternalIssueRow> rows, int size)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);

        var batch = new List<ExternalIssueRow>(size);
        foreach (var holding in rows.GroupBy(row => row.Cph ?? string.Empty, StringComparer.Ordinal))
        {
            var items = holding.ToList();
            if (batch.Count > 0 && batch.Count + items.Count > size)
            {
                yield return [.. batch];
                batch.Clear();
            }

            batch.AddRange(items);
        }

        if (batch.Count > 0)
        {
            yield return [.. batch];
        }
    }

    /// <summary>
    /// The context an issue raised from the item takes: its CPH and rule as the rules write them,
    /// the SharePoint item ID and SPOL's details. Null when its CPH is not a CPH, as an issue's
    /// holding must be one.
    /// </summary>
    private static Dictionary<string, string>? ContextOf(SpolRow row, Func<string, RuleDescriptor?>? rules)
    {
        if (!Cph.TryParse(row.Cph, out var cph))
        {
            return null;
        }

        var number = row.RuleNo!.Trim();
        var rule = rules?.Invoke(number);
        var context = new Dictionary<string, string>(row.Details, StringComparer.Ordinal)
        {
            [HoldingKey.CphContextKey] = cph.Value,
            ["ruleNumber"] = rule?.RuleNumber ?? number,
            ["spolItemId"] = row.RowNumber.ToString(CultureInfo.InvariantCulture)
        };

        if ((rule?.ErrorCode ?? row.ErrorCode) is { } code)
        {
            context["errorCode"] = code;
        }

        if ((rule?.ErrorDescription ?? row.ErrorDescription ?? row.RuleName) is { } description)
        {
            context["errorDescription"] = description;
        }

        return context;
    }

    /// <summary>
    /// The row whose assignee the holding takes. Someone named beats nobody, then a New or In
    /// progress row beats a closed one, then the highest item ID wins.
    /// </summary>
    private static SpolRow AssigneeOf(IEnumerable<SpolRow> rows) => rows
        .OrderByDescending(row => row.AssigneeKey is not null)
        .ThenByDescending(row => MapStatus(row.Status) is WorkflowStatus.Todo)
        .ThenByDescending(row => row.RowNumber)
        .First();

    /// <summary>How far behind the newest received date a row may be before it is called out.</summary>
    private static readonly TimeSpan MaxReceivedAge = TimeSpan.FromDays(3 * 365);

    /// <summary>
    /// Dates are reported, never altered: the source is authoritative, but a received date years
    /// before the rest of the extract, or after its own completion, is almost certainly a typo.
    /// </summary>
    private static List<SuspectDate> FindSuspectDates(IEnumerable<SpolRow> rows)
    {
        var kept = rows.ToList();
        var newest = kept.Max(r => r.DateReceived);
        var suspects = new List<SuspectDate>();

        foreach (var row in kept.OrderBy(r => r.RowNumber))
        {
            if (row.DateReceived is not { } received)
            {
                continue;
            }

            if (row.DateComplete is { } complete && complete < received)
            {
                suspects.Add(new SuspectDate(row, $"Date Complete {UkTime.Day(complete)} is before Date Received {UkTime.Day(received)}."));
            }
            else if (newest is { } latest && latest - received > MaxReceivedAge)
            {
                suspects.Add(new SuspectDate(row, $"Date Received {UkTime.Day(received)} is over 3 years older than the newest item's."));
            }
        }

        return suspects;
    }

    private static bool Wins(SpolRow candidate, SpolRow incumbent)
    {
        var byStatus = Rank(MapStatus(candidate.Status)).CompareTo(Rank(MapStatus(incumbent.Status)));
        if (byStatus != 0)
        {
            return byStatus > 0;
        }

        var byCompletion = Nullable.Compare(candidate.DateComplete, incumbent.DateComplete);
        if (byCompletion != 0)
        {
            return byCompletion > 0;
        }

        // Last tie-break is the item ID, so the outcome never depends on dictionary ordering.
        return candidate.RowNumber > incumbent.RowNumber;
    }
}

public sealed record SpolBatch(
    IReadOnlyList<ExternalIssueRow> Rows,
    IReadOnlyList<SpolRow> Invalid,
    int DuplicatesCollapsed,
    IReadOnlyList<SuspectDate> SuspectDates,
    IReadOnlyList<AssigneeConflict> AssigneeConflicts,
    IReadOnlyList<SpolRow> SeveralAssignees);

public sealed record SuspectDate(SpolRow Row, string Detail);

/// <summary>A CPH whose items name different people. <see cref="Row"/> is the one whose assignee was used.</summary>
public sealed record AssigneeConflict(SpolRow Row, IReadOnlyList<long> NamingRows);
