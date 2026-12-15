using Cleanse.Core.Domain;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

public class Rule06Tests
{
    private readonly Rule06InconsistentEmailAddresses _rule = new();

    private static SamPartyEmail Email(string address, string role = "holder", string party = "C100") => new(party, role, address);

    /// <summary>In both systems; CTS has the keeper's email and the SAM holder has another.</summary>
    private static CtsSamRecord Disagreeing() => Records.InBoth() with { SamPartyEmails = [Email("farm@woodfarm.example")] };

    [Fact]
    public void Requires_the_holding_to_exist_in_sam()
    {
        Assert.False(_rule.AppliesTo(Records.Context(Records.CtsOnly())));
        Assert.True(_rule.AppliesTo(Records.Context(Records.InBoth())));
    }

    [Fact]
    public void Describes_itself_as_rule_6()
    {
        Assert.Equal("6", _rule.Descriptor.RuleNumber);
        Assert.Equal("06", _rule.Descriptor.ErrorCode);
        Assert.Equal("Inconsistent-email-addresses-in-CTS-and-Sam", _rule.Descriptor.ErrorDescription);
        Assert.Equal(7, _rule.Priority);
        Assert.Equal(RuleStatus.Active, _rule.Status);
    }

    [Fact]
    public void Is_silent_when_the_sam_holder_has_the_cts_email_in_any_case()
    {
        Assert.Null(_rule.Evaluate(Records.Context(Records.InBoth() with { SamPartyEmails = [Email("Office@WoodFarm.example")] })));
    }

    [Fact]
    public void Is_silent_when_either_side_has_no_email()
    {
        Assert.Null(_rule.Evaluate(Records.Context(Disagreeing() with { CtsKeeperEmailAddress = null })));
        Assert.Null(_rule.Evaluate(Records.Context(Records.InBoth() with { SamPartyEmails = [] })));
    }

    [Theory]
    [InlineData("correspondence")]
    [InlineData("contact")]
    public void Every_cts_email_must_be_in_sam_not_just_the_keepers(string field)
    {
        var record = field == "correspondence"
            ? Records.InBoth() with { CtsCorrespondenceEmailAddress = "agent@example.test" }
            : Records.InBoth() with { CtsContactEmailAddress = "agent@example.test" };

        Assert.Equal(["agent@example.test"], Rule06InconsistentEmailAddresses.UnmatchedCtsEmails(record));
        Assert.Null(_rule.Evaluate(Records.Context(record with
        {
            SamPartyEmails = [.. record.SamPartyEmails, Email("agent@example.test", party: "C200")]
        })));
    }

    [Fact]
    public void Ignores_the_cts_locations_own_email()
    {
        Assert.Null(_rule.Evaluate(Records.Context(Records.InBoth() with { CtsLocationEmailAddress = "farm@woodfarm.example" })));
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("keeper")]
    public void Counts_only_the_emails_of_sam_holders(string role)
    {
        var record = Disagreeing() with { SamPartyEmails = [Email("farm@woodfarm.example"), Email("office@woodfarm.example", role, "C200")] };

        Assert.Equal(["office@woodfarm.example"], Rule06InconsistentEmailAddresses.UnmatchedCtsEmails(record));
    }

    [Fact]
    public void Compares_each_address_in_a_field_that_holds_several()
    {
        var record = Records.InBoth() with { CtsKeeperEmailAddress = "Office@woodfarm.example; accounts@woodfarm.example" };

        Assert.Equal(["accounts@woodfarm.example"], Rule06InconsistentEmailAddresses.UnmatchedCtsEmails(record));
    }

    [Fact]
    public void Compares_a_value_with_no_recognisable_address_whole()
    {
        var malformed = Records.InBoth() with { CtsKeeperEmailAddress = "office.woodfarm.example" };

        Assert.Equal(["office.woodfarm.example"], Rule06InconsistentEmailAddresses.UnmatchedCtsEmails(malformed));
        Assert.Empty(Rule06InconsistentEmailAddresses.UnmatchedCtsEmails(
            malformed with { SamPartyEmails = [Email("OFFICE.woodfarm.example")] }));
    }

    [Fact]
    public void Fires_with_the_emails_being_compared()
    {
        var record = Disagreeing() with { CtsCorrespondenceEmailAddress = "farm@woodfarm.example" };

        var finding = _rule.Evaluate(Records.Context(record));

        Assert.NotNull(finding);
        Assert.Equal(IssueId.Derive("6", "01/036/8000"), finding.IssueId);
        Assert.Equal("office@woodfarm.example", finding.Context["ctsKeeperEmailAddress"]);
        Assert.Equal("farm@woodfarm.example", finding.Context["ctsCorrespondenceEmailAddress"]);
        Assert.False(finding.Context.ContainsKey("ctsContactEmailAddress"));
        Assert.Equal("office@woodfarm.example", finding.Context["ctsUnmatchedEmails"]);
        Assert.Equal("farm@woodfarm.example", finding.Context["samHolderEmails"]);
        Assert.Equal(Records.InBoth().SamHoldingId, finding.Context["samHoldingId"]);
        Assert.Equal("Wood Farm", finding.Context["samFeatureName"]);
    }
}
