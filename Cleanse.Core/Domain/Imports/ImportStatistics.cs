namespace Cleanse.Core.Domain.Imports;

/// <summary>
/// What an import did, in more detail than its counters. Each batch adds what it did and the job
/// keeps the sum, with its lists in a fixed order, so that equal sums compare equal however they
/// were reached or stored. Statuses are the wire names, such as <c>todo</c>.
/// </summary>
public sealed record ImportStatistics
{
    public static readonly ImportStatistics Empty = new();

    /// <summary>What became of the items, by their status in SPOL, once duplicates were collapsed.</summary>
    public IReadOnlyList<ImportStatusOutcome> Statuses { get; init; } = [];

    /// <summary>The issues whose workflow status the import changed, by their status before and after.</summary>
    public IReadOnlyList<ImportStatusChange> StatusChanges { get; init; } = [];

    /// <summary>Issues whose status stayed the same but whose SPOL notes, priority, date received or details changed.</summary>
    public int IssuesOtherwiseChanged { get; init; }

    /// <summary>Issues an item matched that the import left exactly as they were.</summary>
    public int IssuesUnchanged { get; init; }

    /// <summary>Items that matched an issue an earlier import raised from SPOL.</summary>
    public int SpolIssuesMatched { get; init; }

    /// <summary>How many issues raised from SPOL the group had when the import finished. Null until it has.</summary>
    public int? SpolIssuesAtEnd { get; init; }

    /// <summary>Holdings with an issue in the import.</summary>
    public int Holdings { get; init; }

    /// <summary>Holdings left as they were, because they had been changed in Cleanse.</summary>
    public int HoldingsLocked { get; init; }

    /// <summary>Holdings whose assignee the import changed.</summary>
    public int AssigneesChanged { get; init; }

    /// <summary>Holdings the import updated whose items say the keeper is assisted digital.</summary>
    public int AssistedDigital { get; init; }

    /// <summary>Holdings the import updated whose items all say the keeper is not assisted digital.</summary>
    public int NotAssistedDigital { get; init; }

    /// <summary>Holdings whose assisted digital flag the import changed.</summary>
    public int AssistedDigitalChanged { get; init; }

    /// <summary>The people Assigned to names by email address, whether or not they were users already.</summary>
    public int PeopleNamed { get; init; }

    /// <summary>The action types the import added to the list. Only the first import adds any.</summary>
    public IReadOnlyList<string> ActionTypesAdded { get; init; } = [];

    /// <summary>The actions recorded from SPOL's contact dates, by action type.</summary>
    public IReadOnlyList<ImportCount> Actions { get; init; } = [];

    /// <summary>Of the actions recorded, those no earlier import had recorded.</summary>
    public int ActionsAdded { get; init; }

    /// <summary>Actions an earlier import recorded whose date has gone from SPOL, so were removed.</summary>
    public int ActionsRemoved { get; init; }

    /// <summary>The report's entries by reason, counting those past the number the report keeps.</summary>
    public IReadOnlyList<ImportCount> Reports { get; init; } = [];

    /// <summary>The two added together. The count of issues raised from SPOL is the latest given.</summary>
    public ImportStatistics Add(ImportStatistics other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return new ImportStatistics
        {
            Statuses =
            [
                .. Statuses.Concat(other.Statuses)
                    .GroupBy(outcome => outcome.SpolStatus, StringComparer.Ordinal)
                    .Select(same => same.Aggregate((sum, next) => sum.Add(next)))
                    .OrderBy(outcome => outcome.SpolStatus, StringComparer.Ordinal)
            ],
            StatusChanges =
            [
                .. StatusChanges.Concat(other.StatusChanges)
                    .GroupBy(change => (change.From, change.To))
                    .Select(same => new ImportStatusChange(same.Key.From, same.Key.To, same.Sum(change => change.Issues)))
                    .OrderBy(change => change.From, StringComparer.Ordinal)
                    .ThenBy(change => change.To, StringComparer.Ordinal)
            ],
            IssuesOtherwiseChanged = IssuesOtherwiseChanged + other.IssuesOtherwiseChanged,
            IssuesUnchanged = IssuesUnchanged + other.IssuesUnchanged,
            SpolIssuesMatched = SpolIssuesMatched + other.SpolIssuesMatched,
            SpolIssuesAtEnd = other.SpolIssuesAtEnd ?? SpolIssuesAtEnd,
            Holdings = Holdings + other.Holdings,
            HoldingsLocked = HoldingsLocked + other.HoldingsLocked,
            AssigneesChanged = AssigneesChanged + other.AssigneesChanged,
            AssistedDigital = AssistedDigital + other.AssistedDigital,
            NotAssistedDigital = NotAssistedDigital + other.NotAssistedDigital,
            AssistedDigitalChanged = AssistedDigitalChanged + other.AssistedDigitalChanged,
            PeopleNamed = PeopleNamed + other.PeopleNamed,
            ActionTypesAdded = [.. ActionTypesAdded.Union(other.ActionTypesAdded, StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            Actions = Sum(Actions, other.Actions),
            ActionsAdded = ActionsAdded + other.ActionsAdded,
            ActionsRemoved = ActionsRemoved + other.ActionsRemoved,
            Reports = Sum(Reports, other.Reports)
        };
    }

    public bool Equals(ImportStatistics? other) =>
        other is not null &&
        Statuses.SequenceEqual(other.Statuses) &&
        StatusChanges.SequenceEqual(other.StatusChanges) &&
        IssuesOtherwiseChanged == other.IssuesOtherwiseChanged &&
        IssuesUnchanged == other.IssuesUnchanged &&
        SpolIssuesMatched == other.SpolIssuesMatched &&
        SpolIssuesAtEnd == other.SpolIssuesAtEnd &&
        Holdings == other.Holdings &&
        HoldingsLocked == other.HoldingsLocked &&
        AssigneesChanged == other.AssigneesChanged &&
        AssistedDigital == other.AssistedDigital &&
        NotAssistedDigital == other.NotAssistedDigital &&
        AssistedDigitalChanged == other.AssistedDigitalChanged &&
        PeopleNamed == other.PeopleNamed &&
        ActionTypesAdded.SequenceEqual(other.ActionTypesAdded, StringComparer.Ordinal) &&
        Actions.SequenceEqual(other.Actions) &&
        ActionsAdded == other.ActionsAdded &&
        ActionsRemoved == other.ActionsRemoved &&
        Reports.SequenceEqual(other.Reports);

    public override int GetHashCode() =>
        HashCode.Combine(Statuses.Count, StatusChanges.Count, Holdings, SpolIssuesAtEnd, Actions.Count, ActionsAdded, Reports.Count);

    private static ImportCount[] Sum(IEnumerable<ImportCount> first, IEnumerable<ImportCount> second) =>
    [
        .. first.Concat(second)
            .GroupBy(count => count.Name, StringComparer.Ordinal)
            .Select(same => new ImportCount(same.Key, same.Sum(count => count.Count)))
            .OrderBy(count => count.Name, StringComparer.Ordinal)
    ];
}

/// <summary>
/// What became of the items with one status in SPOL, blank being the empty string.
/// <see cref="CleanseStatus"/> is the workflow status it maps to, or null for one Cleanse does not
/// know. Each item is counted once: applied to its issue (<see cref="StatusChanged"/> of them
/// changing the issue's status), not applied because its holding was changed in Cleanse, raised
/// as an issue, ignored as closed with no issue, or not applied at all.
/// </summary>
public sealed record ImportStatusOutcome(
    string SpolStatus,
    string? CleanseStatus,
    int Items,
    int Applied,
    int StatusChanged,
    int Locked,
    int Created,
    int Ignored,
    int NotApplied)
{
    internal ImportStatusOutcome Add(ImportStatusOutcome other) => this with
    {
        CleanseStatus = CleanseStatus ?? other.CleanseStatus,
        Items = Items + other.Items,
        Applied = Applied + other.Applied,
        StatusChanged = StatusChanged + other.StatusChanged,
        Locked = Locked + other.Locked,
        Created = Created + other.Created,
        Ignored = Ignored + other.Ignored,
        NotApplied = NotApplied + other.NotApplied
    };
}

/// <summary>The issues an import moved from one workflow status to another.</summary>
public sealed record ImportStatusChange(string From, string To, int Issues);

/// <summary>How many of something an import recorded, such as actions of one type.</summary>
public sealed record ImportCount(string Name, int Count);
