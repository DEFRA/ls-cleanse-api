using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;
using Cleanse.Core.Domain.Imports;

namespace Cleanse.Core.Commands.Imports;

/// <summary>What became of one item, as an import's statistics count it.</summary>
internal enum ImportItemOutcome
{
    /// <summary>Applied to its issue, whose status it did not change.</summary>
    Applied,

    /// <summary>Applied to its issue, changing the issue's status.</summary>
    StatusChanged,

    /// <summary>Not applied, because its holding was changed in Cleanse.</summary>
    Locked,

    /// <summary>Raised as an issue from SPOL.</summary>
    Created,

    /// <summary>Closed in SPOL with no issue, so ignored.</summary>
    Ignored,

    /// <summary>Matched no issue in the group and could not become one.</summary>
    NotApplied
}

/// <summary>Counts what one batch of an import did. <see cref="Build"/> gives the batch's <see cref="ImportStatistics"/>.</summary>
internal sealed class ImportStatisticsBuilder
{
    private readonly Dictionary<string, ImportStatusOutcome> _statuses = new(StringComparer.Ordinal);
    private readonly Dictionary<(string From, string To), int> _changes = [];
    private readonly Dictionary<string, int> _actions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _reports = new(StringComparer.Ordinal);
    private readonly List<string> _actionTypesAdded = [];

    public int IssuesOtherwiseChanged { get; set; }

    public int IssuesUnchanged { get; set; }

    public int SpolIssuesMatched { get; set; }

    public int Holdings { get; set; }

    public int HoldingsLocked { get; set; }

    public int AssigneesChanged { get; set; }

    public int AssistedDigital { get; set; }

    public int NotAssistedDigital { get; set; }

    public int AssistedDigitalChanged { get; set; }

    public int ActionsAdded { get; set; }

    public int ActionsRemoved { get; set; }

    /// <summary>Counts the item under its status in SPOL.</summary>
    public void Item(ExternalIssueRow row, ImportItemOutcome outcome)
    {
        var status = row.SourceStatus?.Trim() ?? string.Empty;
        var counts = _statuses.GetValueOrDefault(status)
                     ?? new ImportStatusOutcome(status, row.WorkflowStatus?.ToWire(), 0, 0, 0, 0, 0, 0, 0);
        counts = counts with { Items = counts.Items + 1 };

        _statuses[status] = outcome switch
        {
            ImportItemOutcome.Applied => counts with { Applied = counts.Applied + 1 },
            ImportItemOutcome.StatusChanged => counts with { Applied = counts.Applied + 1, StatusChanged = counts.StatusChanged + 1 },
            ImportItemOutcome.Locked => counts with { Locked = counts.Locked + 1 },
            ImportItemOutcome.Created => counts with { Created = counts.Created + 1 },
            ImportItemOutcome.Ignored => counts with { Ignored = counts.Ignored + 1 },
            ImportItemOutcome.NotApplied => counts with { NotApplied = counts.NotApplied + 1 },
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null)
        };
    }

    public void StatusChange(string from, string to) => _changes[(from, to)] = _changes.GetValueOrDefault((from, to)) + 1;

    public void Action(string actionType) => _actions[actionType] = _actions.GetValueOrDefault(actionType) + 1;

    public void ActionTypesAdded(IEnumerable<string> names) => _actionTypesAdded.AddRange(names);

    public void Report(string reason) => _reports[reason] = _reports.GetValueOrDefault(reason) + 1;

    /// <summary>The counts, with their lists in the order every <see cref="ImportStatistics"/> keeps them.</summary>
    public ImportStatistics Build() => ImportStatistics.Empty.Add(new ImportStatistics
    {
        Statuses = [.. _statuses.Values],
        StatusChanges = [.. _changes.Select(change => new ImportStatusChange(change.Key.From, change.Key.To, change.Value))],
        IssuesOtherwiseChanged = IssuesOtherwiseChanged,
        IssuesUnchanged = IssuesUnchanged,
        SpolIssuesMatched = SpolIssuesMatched,
        Holdings = Holdings,
        HoldingsLocked = HoldingsLocked,
        AssigneesChanged = AssigneesChanged,
        AssistedDigital = AssistedDigital,
        NotAssistedDigital = NotAssistedDigital,
        AssistedDigitalChanged = AssistedDigitalChanged,
        ActionTypesAdded = [.. _actionTypesAdded],
        Actions = [.. _actions.Select(action => new ImportCount(action.Key, action.Value))],
        ActionsAdded = ActionsAdded,
        ActionsRemoved = ActionsRemoved,
        Reports = [.. _reports.Select(report => new ImportCount(report.Key, report.Value))]
    });
}
