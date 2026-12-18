using Cleanse.Core.Abstractions;
using Cleanse.Core.Commands.Holdings;
using Cleanse.Core.Commands.Issues;
using Cleanse.Core.Commands.Runs;
using Cleanse.Core.Commands.Users;
using Cleanse.Core.Domain;
using Cleanse.Core.Test.Support;

namespace Cleanse.Core.Test.Commands;

public sealed class UserCommandTests
{
    [Fact]
    public async Task Switching_whether_someone_can_be_assigned_is_audited_against_the_admin()
    {
        using var harness = new CleanseHarness();
        var jen = await harness.AddUserAsync("Jen Graham");

        var off = await harness.SendAsync(new SetUserAssignableCommand(jen.Id, false, TestData.Alice));
        var again = await harness.SendAsync(new SetUserAssignableCommand(jen.Id, false, TestData.Alice));

        Assert.False(off.IsAssignable);
        Assert.False(again.IsAssignable);
        var entry = Assert.Single(
            (await harness.Audit.GetForSubjectAsync(AuditSubjects.User(jen.Id), PageRequest.Default)).Items);
        Assert.Equal(AuditEventKind.UserAssignableChanged, entry.Kind);
        Assert.Equal(TestData.Alice.Id, entry.Actor.Id);
        Assert.Equal(new AuditChange(nameof(KnownUser.IsAssignable), "True", "False"), Assert.Single(entry.Changes));

        var missing = await harness.TrySendAsync(new SetUserAssignableCommand(Guid.NewGuid(), false, TestData.Alice));
        Assert.Equal(ErrorCodes.UserNotFound, missing.Error.Code);
    }

    [Fact]
    public async Task Someone_who_cant_be_assigned_is_refused_unless_the_holding_is_already_theirs()
    {
        using var harness = new CleanseHarness();
        await harness.SendAsync(new StartRunCommand(TestData.Group, Actor.System, "run-1"));
        await harness.SendAsync(new UpsertDetectionsCommand(
            "run-1", [TestData.Detection("a"), TestData.Detection("b")], Actor.System));
        var kris = await harness.AddUserAsync("Kris Dyson");
        var theirs = new HoldingKey(TestData.Group, "a");
        var other = new HoldingKey(TestData.Group, "b");
        await harness.SendAsync(new AssignHoldingCommand(theirs, kris.Id, TestData.Alice));
        await harness.SendAsync(new SetUserAssignableCommand(kris.Id, false, TestData.Alice));

        var refused = await harness.TrySendAsync(new AssignHoldingCommand(other, kris.Id, TestData.Alice));
        var unchanged = await harness.SendAsync(new AssignHoldingCommand(theirs, kris.Id, TestData.Alice));

        Assert.Equal(ErrorCodes.UserNotAssignable, refused.Error.Code);
        Assert.Null(await harness.Holdings.GetAsync(other));
        Assert.Equal(kris.Id, unchanged.AssignedUserId);
        Assert.Equal(1, unchanged.Version);
    }
}
