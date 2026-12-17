using Cleanse.Core.Abstractions;
using Cleanse.Core.Commands.CodedValues;
using Cleanse.Core.Commands.Holdings;
using Cleanse.Core.Commands.Issues;
using Cleanse.Core.Commands.Runs;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;
using Cleanse.Core.Queries.CodedValues;
using Cleanse.Core.Queries.Holdings;
using Cleanse.Core.Test.Support;

namespace Cleanse.Core.Test.Commands;

public sealed class ActionCategoryTests
{
    private static readonly HoldingKey Holding = new(TestData.Group, "a");

    private static async Task<CleanseHarness> HarnessWithHoldingAsync()
    {
        var harness = new CleanseHarness();
        await harness.SendAsync(new StartRunCommand(TestData.Group, Actor.System, "run-1"));
        await harness.SendAsync(new UpsertDetectionsCommand("run-1", [TestData.Detection("a")], Actor.System));
        return harness;
    }

    private static async Task<Guid> AddTypeAsync(CleanseHarness harness, string name, Guid? category) =>
        (await harness.SendAsync(new AddCodedValueCommand(CodedList.ActionType, name, TestData.Alice, category))).Id;

    [Fact]
    public async Task The_same_action_can_be_in_several_categories_and_is_named_with_its_category()
    {
        using var harness = await HarnessWithHoldingAsync();
        var email = await harness.AddCodedValueAsync(CodedList.ActionCategory, "Email");
        var telephone = await harness.AddCodedValueAsync(CodedList.ActionCategory, "Telephone");
        var emailCorrect = await AddTypeAsync(harness, "SAM record correct - NFA", email);
        var phoneCorrect = await AddTypeAsync(harness, "SAM record correct - NFA", telephone);
        var duplicate = await harness.TrySendAsync(
            new AddCodedValueCommand(CodedList.ActionType, " sam record correct - nfa ", TestData.Alice, email));

        var recorded = await harness.SendAsync(
            new RecordHoldingActionsCommand(Holding, [phoneCorrect, emailCorrect], null, TestData.Alice));
        var holding = await harness.QueryAsync(new GetHoldingQuery(Holding));

        Assert.Equal(ErrorCodes.CodedValueDuplicateName, duplicate.Error!.Code);
        Assert.Equal(["Email: SAM record correct - NFA", "Telephone: SAM record correct - NFA"], recorded.Actions);
        Assert.Equal(recorded.Actions, Assert.Single(holding.History, e => e.Kind == HoldingEventKinds.ActionsRecorded).Actions);
    }

    [Fact]
    public async Task A_category_must_be_an_action_category_that_is_switched_on()
    {
        using var harness = new CleanseHarness();
        var email = await harness.AddCodedValueAsync(CodedList.ActionCategory, "Email");
        var reason = await harness.AddCodedValueAsync(CodedList.ResolvedReason, "Fixed in SAM");
        await harness.SendAsync(new SetCodedValueActiveCommand(CodedList.ActionCategory, email, false, TestData.Alice));

        foreach (var category in new[] { reason, Guid.NewGuid(), email })
        {
            var refused = await harness.TrySendAsync(
                new AddCodedValueCommand(CodedList.ActionType, "Email added", TestData.Alice, category));
            Assert.Equal(ErrorCodes.ValidationFailed, refused.Error!.Code);
        }

        var notAnActionType = await harness.TrySendAsync(
            new AddCodedValueCommand(CodedList.ResolvedReason, "Customer request", TestData.Alice, email));
        Assert.Equal(ErrorCodes.ValidationFailed, notAnActionType.Error!.Code);
        Assert.Empty(await harness.QueryAsync(new ListCodedValuesQuery(CodedList.ActionType)));
    }

    [Fact]
    public async Task Moving_an_action_type_is_audited_and_refused_where_its_name_is_taken()
    {
        using var harness = new CleanseHarness();
        var email = await harness.AddCodedValueAsync(CodedList.ActionCategory, "Email");
        var telephone = await harness.AddCodedValueAsync(CodedList.ActionCategory, "Telephone");
        var loose = await AddTypeAsync(harness, "Record updated", null);
        await AddTypeAsync(harness, "Record updated", telephone);
        var reason = await harness.AddCodedValueAsync(CodedList.ResolvedReason, "Fixed in SAM");

        var moved = await harness.SendAsync(new SetCodedValueCategoryCommand(CodedList.ActionType, loose, email, TestData.Alice));
        var taken = await harness.TrySendAsync(new SetCodedValueCategoryCommand(CodedList.ActionType, loose, telephone, TestData.Alice));
        var notAnActionType = await harness.TrySendAsync(
            new SetCodedValueCategoryCommand(CodedList.ResolvedReason, reason, email, TestData.Alice));

        Assert.Equal(email, moved.CategoryId);
        Assert.Equal(ErrorCodes.CodedValueDuplicateName, taken.Error!.Code);
        Assert.Equal(ErrorCodes.ValidationFailed, notAnActionType.Error!.Code);
        var entry = Assert.Single(
            (await harness.Audit.GetForSubjectAsync(AuditSubjects.CodedValue(loose), PageRequest.Default)).Items,
            e => e.Kind == AuditEventKind.CodedValueRecategorised);
        Assert.Equal(new AuditChange(nameof(CodedValue.CategoryId), null, email.ToString()), Assert.Single(entry.Changes));
    }

    [Fact]
    public async Task Switching_a_category_off_stops_offering_its_action_types()
    {
        using var harness = await HarnessWithHoldingAsync();
        var email = await harness.AddCodedValueAsync(CodedList.ActionCategory, "Email");
        var added = await AddTypeAsync(harness, "Email added", email);
        var phoned = await AddTypeAsync(harness, "Phoned the keeper", null);
        await harness.SendAsync(new SetCodedValueActiveCommand(CodedList.ActionCategory, email, false, TestData.Alice));

        var offered = await harness.QueryAsync(new ListCodedValuesQuery(CodedList.ActionType, ActiveOnly: true));
        var refused = await harness.TrySendAsync(new RecordHoldingActionsCommand(Holding, [added], null, TestData.Alice));

        Assert.Equal(phoned, Assert.Single(offered).Id);
        Assert.Equal(2, (await harness.QueryAsync(new ListCodedValuesQuery(CodedList.ActionType))).Count);
        Assert.Equal(ErrorCodes.ValidationFailed, refused.Error!.Code);
        Assert.Contains("Email: Email added", refused.Error.Message, StringComparison.Ordinal);
    }
}
