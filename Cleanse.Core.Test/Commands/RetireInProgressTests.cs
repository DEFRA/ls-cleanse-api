using Cleanse.Core.Abstractions;
using Cleanse.Core.Commands.Issues;
using Cleanse.Core.Commands.Maintenance;
using Cleanse.Core.Commands.Runs;
using Cleanse.Core.Domain;
using Cleanse.Core.Test.Support;

namespace Cleanse.Core.Test.Commands;

public sealed class RetireInProgressTests
{
    [Fact]
    public async Task Issues_left_In_progress_move_to_To_do_once_and_each_move_is_audited()
    {
        using var harness = new CleanseHarness();
        await harness.SendAsync(new StartRunCommand(TestData.Group, Actor.System, "run-1"));
        await harness.SendAsync(new UpsertDetectionsCommand(
            "run-1", [TestData.Detection("a"), TestData.Detection("b")], Actor.System));
        Assert.True(await harness.Issues.SaveAsync(
            TestData.LeftInProgress((await harness.Issues.GetAsync(TestData.Key("a")))!), null));
        var mover = Actor.Machine("cleanse", "Cleanse");

        Assert.Equal(1, await harness.SendAsync(new RetireInProgressCommand(mover)));
        Assert.Equal(0, await harness.SendAsync(new RetireInProgressCommand(mover)));

        var moved = (await harness.Issues.GetAsync(TestData.Key("a")))!;
        Assert.Equal(WorkflowStatus.Todo, moved.WorkflowStatus);
        var entry = Assert.Single(
            (await harness.Audit.GetForIssueAsync(moved.Id, PageRequest.Default)).Items,
            e => e.Kind == AuditEventKind.IssueWorkflowStatusChanged);
        Assert.Equal("cleanse", entry.Actor.Id);
        Assert.Equal(new AuditChange(nameof(Issue.WorkflowStatus), "in-progress", "todo"), Assert.Single(entry.Changes));
    }
}
