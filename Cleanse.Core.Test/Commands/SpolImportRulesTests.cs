using Cleanse.Core.Abstractions;
using Cleanse.Core.Commands.Holdings;
using Cleanse.Core.Commands.History;
using Cleanse.Core.Commands.Imports;
using Cleanse.Core.Commands.Issues;
using Cleanse.Core.Commands.Runs;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;
using Cleanse.Core.Domain.Imports;
using Cleanse.Core.Test.Support;

namespace Cleanse.Core.Test.Commands;

/// <summary>
/// What a SPOL import does with each item: it depends on whether the item has an issue, whether
/// SPOL has it open or closed, and whether its holding has been changed in Cleanse. Running an
/// import again changes nothing.
/// </summary>
public sealed class SpolImportRulesTests
{
    private const string Cph = "01/036/8000";
    private static readonly Actor Spol = Actor.Machine("spol", "SPOL");
    private static readonly HoldingKey Holding = new(TestData.Group, Cph);

    private static ExternalIssueRow Item(long rowNumber, string cph, WorkflowStatus? status, string ruleId = TestData.Rule2) => new()
    {
        RowNumber = rowNumber,
        IssueId = TestData.Key(cph, ruleId),
        Cph = cph,
        RuleId = ruleId,
        WorkflowStatus = status,
        ExternalNotes = $"SPOL notes for item {rowNumber}",
        Priority = IssuePriority.Medium,
        ReceivedAtUtc = TestData.Night1.AddDays(-60),
        Context = new Dictionary<string, string> { ["cph"] = cph, ["spolItemId"] = $"{rowNumber}" }
    };

    private static ExternalContactEvent Called(DateTimeOffset at) => new("1st Contact Date", HistoryActionType.PhoneCall, at);

    private static ExternalContactEvent Wrote(DateTimeOffset at) => new("Letter/email sent", HistoryActionType.LetterSent, at);

    /// <summary>What a whole import did: its one batch's result, its report, and its statistics once finished.</summary>
    private sealed record Imported(ImportBatchResult Result, IReadOnlyList<ImportJobRejection> Report, ImportStatistics Statistics)
    {
        public void Deconstruct(out ImportBatchResult result, out IReadOnlyList<ImportJobRejection> report) =>
            (result, report) = (Result, Report);
    }

    /// <summary>Applies the items as a whole import, and finishes it as the processor does.</summary>
    private static async Task<Imported> ImportAsync(CleanseHarness harness, params ExternalIssueRow[] items)
    {
        var now = harness.Clock.GetUtcNow();
        Assert.True(await harness.Imports.TryCreateAsync(
            ImportJob.Create(Guid.NewGuid(), TestData.Group, "SPOL export", Guid.NewGuid(), "service", items.Length, now)));
        var job = (await harness.Imports.LeaseNextPendingAsync(now))!;

        var result = await harness.SendAsync(new ApplyImportBatchCommand(job.Id, items, Spol));

        // Finished, so the group can be imported into again.
        await harness.SendAsync(new CompleteImportJobCommand(job.Id));
        return new Imported(
            result,
            (await harness.Imports.GetRejectionsAsync(job.Id, new PageRequest(1, PageRequest.MaxPageSize))).Items,
            (await harness.Imports.GetAsync(job.Id))!.Statistics!);
    }

    [Fact]
    public async Task Closed_items_with_no_issue_are_only_counted_and_open_ones_become_issues_raised_from_SPOL()
    {
        using var harness = new CleanseHarness();
        var called = TestData.Night1.AddDays(-30);

        var (result, report) = await ImportAsync(harness,
            Item(1, "01/036/8001", WorkflowStatus.Resolved) with { Contacts = [Called(called)] },
            Item(2, "01/036/8001", WorkflowStatus.Nonactionable, TestData.Rule5),
            Item(3, Cph, WorkflowStatus.Todo) with { Contacts = [Called(called)] },
            Item(4, "C3161", WorkflowStatus.Todo) with { Context = null },
            Item(5, "01/036/8002", null));

        Assert.Equal((5, 0, 2, 1, 2, 1), (result.RowsProcessed, result.Matched, result.Unmatched, result.IssuesCreated,
            result.ClosedUnmatched, result.ActionsRecorded));
        Assert.Equal([ImportRejectionReasons.InvalidRow, ImportRejectionReasons.UnknownStatus], report.Select(r => r.Reason));
        Assert.Empty(await harness.Issues.GetManyAsync(
            [TestData.Key("01/036/8001"), TestData.Key("01/036/8001", TestData.Rule5), TestData.Key("C3161"), TestData.Key("01/036/8002")]));
        Assert.Empty(await harness.Activity.GetActionsAsync(new HoldingKey(TestData.Group, "01/036/8001"), 10));

        var raised = (await harness.Issues.GetAsync(TestData.Key(Cph)))!;
        Assert.True(raised.SpolExclusive);
        Assert.Equal(
            (IssueStatus.Active, WorkflowStatus.Todo, Issue.SpolRunId, "SPOL notes for item 3", (IssuePriority?)IssuePriority.Medium, "3"),
            (raised.Status, raised.WorkflowStatus, raised.RunId, raised.ExternalNotes, raised.Priority, raised.Context["spolItemId"]));
        Assert.Single(await harness.Activity.GetActionsAsync(Holding, 10));

        // Imported again, the item matches the issue it raised, and nothing changes.
        var (again, _) = await ImportAsync(harness, Item(3, Cph, WorkflowStatus.Todo) with { Contacts = [Called(called)] });

        Assert.Equal((1, 0), (again.Matched, again.IssuesCreated));
        Assert.Equal(raised.ToSnapshot(), (await harness.Issues.GetAsync(raised.Id))!.ToSnapshot());
        Assert.Single(await harness.Activity.GetActionsAsync(Holding, 10));
    }

    [Fact]
    public async Task An_open_item_puts_its_issue_back_to_do_without_reopening_one_the_rules_no_longer_find()
    {
        using var harness = new CleanseHarness();
        var resolved = TestData.NewIssue(Cph);
        Assert.True(resolved.ChangeWorkflowStatus(WorkflowStatus.Resolved, TestData.Night1).IsSuccess);
        var gone = TestData.NewIssue(Cph, ruleId: TestData.Rule5);
        gone.Deactivate(TestData.Night1);
        await harness.Issues.SaveBatchAsync([resolved, gone]);

        var (result, _) = await ImportAsync(harness,
            Item(1, Cph, WorkflowStatus.Todo),
            Item(2, Cph, WorkflowStatus.Todo, TestData.Rule5));

        Assert.Equal((2, 1, 0), (result.Matched, result.NoLongerFound, result.IssuesCreated));
        Assert.Equal(WorkflowStatus.Todo, (await harness.Issues.GetAsync(resolved.Id))!.WorkflowStatus);
        var stillGone = (await harness.Issues.GetAsync(gone.Id))!;
        Assert.Equal((IssueStatus.Inactive, WorkflowStatus.Todo), (stillGone.Status, stillGone.WorkflowStatus));
    }

    [Fact]
    public async Task A_holding_changed_in_Cleanse_keeps_its_changes_but_is_still_given_its_SPOL_actions()
    {
        using var harness = new CleanseHarness();
        var issue = TestData.NewIssue(Cph);
        await harness.Issues.SaveBatchAsync([issue]);
        var alice = await harness.AddUserAsync("Alice Smith");
        await harness.SendAsync(new AddHoldingNoteCommand(Holding, "Spoke to the keeper", TestData.Alice));
        var locked = (await harness.Holdings.GetAsync(Holding))!;
        var called = TestData.Night1.AddDays(-3);

        var (result, report) = await ImportAsync(harness, Item(1, Cph, WorkflowStatus.Resolved) with
        {
            HasAssignee = true,
            AssignedTo = alice.FullName,
            AssignedEmail = alice.Email,
            AssistedDigital = true,
            Contacts = [Called(called)]
        });

        Assert.Equal((0, 1, 1), (result.Matched, result.Locked, result.ActionsRecorded));
        var rejection = Assert.Single(report);
        Assert.Equal(ImportRejectionReasons.HoldingLocked, rejection.Reason);
        Assert.EndsWith("SPOL has Resolved; Cleanse has To do.", rejection.Detail, StringComparison.Ordinal);
        Assert.Equal(issue.ToSnapshot(), (await harness.Issues.GetAsync(issue.Id))!.ToSnapshot());
        Assert.Equal(locked.ToSnapshot(), (await harness.Holdings.GetAsync(Holding))!.ToSnapshot());
        var action = Assert.Single(await harness.Activity.GetActionsAsync(Holding, 10));
        Assert.Equal((called, (Guid?)alice.Id), (action.CreatedAtUtc, action.CreditedUserId));

        // Gone from SPOL since, the action stays: nothing is taken away from a locked holding.
        var (again, _) = await ImportAsync(harness, Item(1, Cph, WorkflowStatus.Resolved));

        Assert.Equal(0, again.ActionsRecorded);
        Assert.Single(await harness.Activity.GetActionsAsync(Holding, 10));
    }

    public static TheoryData<string> ChangesMadeInCleanse =>
    [
        "issue status", "suppression", "issue notes", "issue priority", "issue history",
        "holding status", "holding note", "actions", "assignee", "assisted digital"
    ];

    [Theory]
    [MemberData(nameof(ChangesMadeInCleanse))]
    public async Task Any_change_made_in_Cleanse_locks_the_holding(string change)
    {
        using var harness = new CleanseHarness();
        var issue = TestData.NewIssue(Cph);
        await harness.Issues.SaveBatchAsync([issue]);
        var at = harness.Clock.AdvanceDays(1);

        async Task RecordActionAsync()
        {
            var phoned = await harness.AddCodedValueAsync(CodedList.ActionType, "Phoned the keeper");
            await harness.SendAsync(new RecordHoldingActionsCommand(Holding, [phoned], null, TestData.Alice));
        }

        async Task AssignAsync() =>
            await harness.SendAsync(new AssignHoldingCommand(Holding, (await harness.AddUserAsync("Bob Jones")).Id, TestData.Alice));

        await (change switch
        {
            "issue status" => harness.SendAsync(new SetIssueWorkflowStatusCommand(issue.Id, WorkflowStatus.Resolved, TestData.Alice)),
            "suppression" => harness.SendAsync(new SuppressIssueCommand(issue.Id, at.AddDays(30), TestData.Alice)),
            "issue notes" => harness.SendAsync(new SetIssueNotesCommand(issue.Id, "Chased", TestData.Alice)),
            "issue priority" => harness.SendAsync(new SetIssuePriorityCommand(issue.Id, IssuePriority.High, TestData.Alice)),
            "issue history" => harness.SendAsync(new AddIssueHistoryCommand(issue.Id, HistoryActionType.PhoneCall, "Chased", TestData.Alice)),
            "holding status" => harness.SendAsync(new UpdateHoldingIssuesCommand(
                Holding, [new IssueVersion(issue.Id, issue.Version)], WorkflowStatus.Resolved, TestData.Alice)),
            "holding note" => harness.SendAsync(new AddHoldingNoteCommand(Holding, "Chased", TestData.Alice)),
            "actions" => RecordActionAsync(),
            "assignee" => AssignAsync(),
            "assisted digital" => harness.SendAsync(new SetHoldingAssistedDigitalCommand(Holding, true, TestData.Alice)),
            _ => Task.FromException(new ArgumentOutOfRangeException(nameof(change), change, null))
        });

        Assert.Equal(at, (await harness.Holdings.GetAsync(Holding))!.SpolLockedAtUtc);
    }

    [Fact]
    public async Task Neither_the_rules_nor_an_import_lock_a_holding()
    {
        using var harness = new CleanseHarness();
        await harness.SendAsync(new StartRunCommand(TestData.Group, Actor.System, "run-1"));
        await harness.SendAsync(new UpsertDetectionsCommand("run-1", [TestData.Detection(Cph)], Actor.System));
        await harness.SendAsync(new CompleteRunCommand("run-1", Actor.System));
        var alice = await harness.AddUserAsync("Alice Smith");

        await ImportAsync(harness, Item(1, Cph, WorkflowStatus.Resolved) with
        {
            HasAssignee = true,
            AssignedEmail = alice.Email,
            AssistedDigital = true
        });

        var holding = (await harness.Holdings.GetAsync(Holding))!;
        Assert.Equal((alice.Id, (bool?)true), (holding.AssignedUserId!.Value, holding.AssistedDigital));
        Assert.Null(holding.SpolLockedAtUtc);
        Assert.Equal(WorkflowStatus.Resolved, (await harness.Issues.GetAsync(TestData.Key(Cph)))!.WorkflowStatus);
    }

    [Fact]
    public async Task The_rules_leave_an_issue_raised_from_SPOL_alone()
    {
        using var harness = new CleanseHarness();
        await ImportAsync(harness, Item(1, Cph, WorkflowStatus.Todo));
        var raised = (await harness.Issues.GetAsync(TestData.Key(Cph)))!;

        // A run that finds the same anomaly, then one that finds nothing.
        await harness.SendAsync(new StartRunCommand(TestData.Group, Actor.System, "run-1"));
        var found = await harness.SendAsync(new UpsertDetectionsCommand(
            "run-1", [TestData.Detection(Cph, TestData.Rule2, ("samEmail", "keeper@example.com"))], Actor.System));
        await harness.SendAsync(new CompleteRunCommand("run-1", Actor.System));
        await harness.SendAsync(new StartRunCommand(TestData.Group, Actor.System, "run-2"));
        await harness.SendAsync(new CompleteRunCommand("run-2", Actor.System));

        Assert.Equal((0, 0, 1), (found.Created, found.Updated, found.Unchanged));
        Assert.Equal(raised.ToSnapshot(), (await harness.Issues.GetAsync(raised.Id))!.ToSnapshot());
    }

    [Fact]
    public async Task Contact_dates_become_one_action_of_each_kind_a_day_credited_to_whom_SPOL_had_the_item_with()
    {
        using var harness = new CleanseHarness();
        await harness.Issues.SaveBatchAsync([TestData.NewIssue(Cph), TestData.NewIssue(Cph, ruleId: TestData.Rule5)]);
        var alice = await harness.AddUserAsync("Alice Smith");
        var bob = await harness.AddUserAsync("Bob Jones");
        var phoneCall = await harness.AddCodedValueAsync(CodedList.ActionType, "Phone call");
        var day1 = new DateTimeOffset(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);
        var day2 = day1.AddDays(1);
        var day3 = day1.AddDays(2);

        // Alice's item carries the holding's assignee, so a date both items carry is hers.
        ExternalIssueRow[] items =
        [
            Item(1, Cph, WorkflowStatus.Todo) with
            {
                AssignedTo = bob.FullName, AssignedEmail = bob.Email, Contacts = [Called(day1.AddHours(5)), Called(day3)]
            },
            Item(2, Cph, WorkflowStatus.Todo, TestData.Rule5) with
            {
                HasAssignee = true, AssignedTo = alice.FullName, AssignedEmail = alice.Email, Contacts = [Called(day1), Wrote(day2)]
            }
        ];

        var (result, _) = await ImportAsync(harness, items);

        Assert.Equal(3, result.ActionsRecorded);
        Assert.Equal(
            [("Phone call", day3, bob.Id), ("Letter sent", day2, alice.Id), ("Phone call", day1, alice.Id)],
            (await harness.Activity.GetActionsAsync(Holding, 10)).Select(a => (a.ActionTypeName, a.CreatedAtUtc, a.CreditedUserId!.Value)));
        Assert.All(
            (await harness.Activity.GetActionsAsync(Holding, 10)).Where(a => a.ActionTypeName == "Phone call"),
            a => Assert.Equal(phoneCall, a.ActionTypeId));

        // The third date is gone from SPOL, so its action goes too; the action types are not added again.
        var (again, _) = await ImportAsync(harness, items[0] with { Contacts = [Called(day1.AddHours(5))] }, items[1]);

        Assert.Equal(2, again.ActionsRecorded);
        Assert.Equal([day2, day1], (await harness.Activity.GetActionsAsync(Holding, 10)).Select(a => a.CreatedAtUtc));
        Assert.Equal(
            ["Letter sent", "Phone call"],
            (await harness.CodedValues.ListAsync(CodedList.ActionType)).Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_holding_is_assisted_digital_when_any_of_its_items_says_so_and_a_disagreement_is_reported()
    {
        using var harness = new CleanseHarness();
        const string saysNo = "01/036/8001";
        const string saysNothing = "01/036/8002";
        await harness.Issues.SaveBatchAsync(
        [
            TestData.NewIssue(Cph), TestData.NewIssue(Cph, ruleId: TestData.Rule5), TestData.NewIssue(Cph, ruleId: "rule9"),
            TestData.NewIssue(saysNo), TestData.NewIssue(saysNothing)
        ]);

        var (_, report) = await ImportAsync(harness,
            Item(1, Cph, WorkflowStatus.Todo) with { AssistedDigital = false },
            Item(2, Cph, WorkflowStatus.Todo, TestData.Rule5) with { AssistedDigital = true },
            Item(3, Cph, WorkflowStatus.Todo, "rule9"),
            Item(4, saysNo, WorkflowStatus.Todo) with { AssistedDigital = false },
            Item(5, saysNothing, WorkflowStatus.Todo));

        Assert.True((await harness.Holdings.GetAsync(Holding))!.AssistedDigital);
        Assert.False((await harness.Holdings.GetAsync(new HoldingKey(TestData.Group, saysNo)))!.AssistedDigital);
        Assert.Null((await harness.Holdings.GetAsync(new HoldingKey(TestData.Group, saysNothing)))?.AssistedDigital);
        var conflict = Assert.Single(report);
        Assert.Equal((ImportRejectionReasons.AssistedDigitalConflict, 2L), (conflict.Reason, conflict.RowNumber));
    }

    [Fact]
    public async Task The_import_counts_what_became_of_each_item_by_its_SPOL_status_and_what_it_changed()
    {
        using var harness = new CleanseHarness();
        const string locked = "01/036/8001";
        var resolvedAlready = TestData.NewIssue(Cph, ruleId: TestData.Rule5);
        Assert.True(resolvedAlready.ChangeWorkflowStatus(WorkflowStatus.Resolved, TestData.Night1).IsSuccess);
        await harness.Issues.SaveBatchAsync([TestData.NewIssue(Cph), resolvedAlready, TestData.NewIssue(locked)]);
        await harness.SendAsync(new AddHoldingNoteCommand(new HoldingKey(TestData.Group, locked), "Spoke to the keeper", TestData.Alice));
        var alice = await harness.AddUserAsync("Alice Smith");
        ExternalIssueRow Spol(ExternalIssueRow item, string status) => item with { SourceStatus = status };
        ExternalIssueRow[] items =
        [
            Spol(Item(1, Cph, WorkflowStatus.Resolved) with
            {
                HasAssignee = true, AssignedEmail = alice.Email, AssistedDigital = true,
                Contacts = [Called(TestData.Night1.AddDays(-9)), Wrote(TestData.Night1.AddDays(-8))]
            }, "Completed"),
            Spol(Item(2, Cph, WorkflowStatus.Resolved, TestData.Rule5), "Completed"),
            Spol(Item(3, "01/036/8002", WorkflowStatus.Resolved), "Completed"),
            Spol(Item(4, locked, WorkflowStatus.Nonactionable), "Unable to Action"),
            Spol(Item(5, "01/036/8003", WorkflowStatus.Todo), "New"),
            Spol(Item(6, "01/036/8004", null), "Archived")
        ];

        var first = (await ImportAsync(harness, items)).Statistics;

        Assert.Equal(
            [
                new ImportStatusOutcome("Archived", null, 1, 0, 0, 0, 0, 0, 1),
                new ImportStatusOutcome("Completed", "resolved", 3, 2, 1, 0, 0, 1, 0),
                new ImportStatusOutcome("New", "todo", 1, 0, 0, 0, 1, 0, 0),
                new ImportStatusOutcome("Unable to Action", "nonactionable", 1, 0, 0, 1, 0, 0, 0)
            ],
            first.Statuses);
        Assert.Equal([new ImportStatusChange("todo", "resolved", 1)], first.StatusChanges);
        Assert.Equal((1, 0, 0, (int?)1), (first.IssuesOtherwiseChanged, first.IssuesUnchanged, first.SpolIssuesMatched, first.SpolIssuesAtEnd));
        Assert.Equal((3, 1, 1), (first.Holdings, first.HoldingsLocked, first.AssigneesChanged));
        Assert.Equal((1, 0, 1), (first.AssistedDigital, first.NotAssistedDigital, first.AssistedDigitalChanged));
        Assert.Equal(["Letter sent", "Phone call"], first.ActionTypesAdded);
        Assert.Equal([new ImportCount("Letter sent", 1), new ImportCount("Phone call", 1)], first.Actions);
        Assert.Equal((2, 0), (first.ActionsAdded, first.ActionsRemoved));
        Assert.Equal(
            [new ImportCount(ImportRejectionReasons.HoldingLocked, 1), new ImportCount(ImportRejectionReasons.UnknownStatus, 1)],
            first.Reports);

        // The same again: the issue raised from SPOL is matched now, and nothing changes or is added.
        var again = (await ImportAsync(harness, items)).Statistics;

        Assert.Equal(
            [
                new ImportStatusOutcome("Archived", null, 1, 0, 0, 0, 0, 0, 1),
                new ImportStatusOutcome("Completed", "resolved", 3, 2, 0, 0, 0, 1, 0),
                new ImportStatusOutcome("New", "todo", 1, 1, 0, 0, 0, 0, 0),
                new ImportStatusOutcome("Unable to Action", "nonactionable", 1, 0, 0, 1, 0, 0, 0)
            ],
            again.Statuses);
        Assert.Empty(again.StatusChanges);
        Assert.Equal((0, 3, 1, (int?)1), (again.IssuesOtherwiseChanged, again.IssuesUnchanged, again.SpolIssuesMatched, again.SpolIssuesAtEnd));
        Assert.Equal((0, 0), (again.AssigneesChanged, again.AssistedDigitalChanged));
        Assert.Empty(again.ActionTypesAdded);
        Assert.Equal((2, 0, 0), (again.Actions.Sum(action => action.Count), again.ActionsAdded, again.ActionsRemoved));
    }
}
