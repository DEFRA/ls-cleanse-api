using Cleanse.Core.Domain;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

public class Rule06Tests
{
    private readonly Rule06InconsistentEmailAddresses _rule = new();

    private static SamPartyEmail Email(string address, string role = "holder", string party = "C100") => new(party, role, address);

    /// <summary>In both systems; CTS has the keeper's email and the SAM holder has another.</summary>
    private static CtsSamRecord Disagreeing() => Records.InBoth() with { SamPartyEmails = [Email("farm@woodfarm.example")] };

    /// <summary>As <see cref="Disagreeing"/>, but CTS has no keeper email.</summary>
    private static CtsSamRecord NoKeeperEmail() => Disagreeing() with { CtsKeeperEmailAddress = null };

    private static CtsSamRecord With(CtsSamRecord record, string field, string email) => field switch
    {
        "correspondence" => record with { CtsCorrespondenceEmailAddress = email },
        "contact" => record with { CtsContactEmailAddress = email },
        _ => record with { CtsLocationEmailAddress = email }
    };

    private static IReadOnlyList<string> Unmatched(CtsSamRecord record, CtsSamRuleSettings? settings = null) =>
        Rule06InconsistentEmailAddresses.UnmatchedCtsEmails(record, settings ?? CtsSamRuleSettings.Default);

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
    [InlineData("location")]
    public void Another_cts_email_sam_lacks_does_not_flag_a_holding_whose_keeper_email_it_has(string field)
    {
        var record = With(Records.InBoth(), field, "agent@example.test");

        Assert.Empty(Unmatched(record));
        Assert.Null(_rule.Evaluate(Records.Context(record)));
    }

    [Theory]
    [InlineData("correspondence")]
    [InlineData("contact")]
    [InlineData("location")]
    public void The_keepers_email_must_be_in_sam_even_when_another_cts_email_is(string field)
    {
        Assert.Equal(["office@woodfarm.example"], Unmatched(With(Disagreeing(), field, "farm@woodfarm.example")));
    }

    [Fact]
    public void Without_a_keeper_email_any_one_cts_email_in_sam_is_enough()
    {
        var record = NoKeeperEmail() with
        {
            CtsCorrespondenceEmailAddress = "agent@example.test",
            CtsContactEmailAddress = "farm@woodfarm.example"
        };

        Assert.Empty(Unmatched(record));
        Assert.Equal(
            ["agent@example.test", "accounts@example.test"],
            Unmatched(record with { CtsContactEmailAddress = "accounts@example.test" }));
    }

    [Fact]
    public void Counts_the_cts_locations_own_email_unless_the_setting_is_off()
    {
        var off = new CtsSamRuleSettings(Rule04IncludeCtsLocationEmail: false);
        var unheld = NoKeeperEmail() with { CtsLocationEmailAddress = "shop@woodfarm.example" };
        var held = NoKeeperEmail() with
        {
            CtsCorrespondenceEmailAddress = "agent@example.test",
            CtsLocationEmailAddress = "farm@woodfarm.example"
        };

        Assert.Equal(["shop@woodfarm.example"], Unmatched(unheld));
        Assert.Empty(Unmatched(unheld, off));
        Assert.Empty(Unmatched(held));
        Assert.Equal(["agent@example.test"], Unmatched(held, off));

        var finding = _rule.Evaluate(Records.Context(Disagreeing() with { CtsLocationEmailAddress = "shop@woodfarm.example" }, off));
        Assert.NotNull(finding);
        Assert.False(finding.Context.ContainsKey("ctsLocationEmailAddress"));
        Assert.Equal("office@woodfarm.example", finding.Context["ctsUnmatchedEmails"]);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("keeper")]
    public void Counts_only_the_emails_of_sam_holders(string role)
    {
        var record = Disagreeing() with { SamPartyEmails = [Email("farm@woodfarm.example"), Email("office@woodfarm.example", role, "C200")] };

        Assert.Equal(["office@woodfarm.example"], Unmatched(record));
    }

    [Fact]
    public void Compares_each_address_in_a_field_that_holds_several()
    {
        var record = Records.InBoth() with { CtsKeeperEmailAddress = "Office@woodfarm.example; accounts@woodfarm.example" };

        Assert.Equal(["accounts@woodfarm.example"], Unmatched(record));
    }

    [Fact]
    public void Compares_a_value_with_no_recognisable_address_whole()
    {
        var malformed = Records.InBoth() with { CtsKeeperEmailAddress = "office.woodfarm.example" };

        Assert.Equal(["office.woodfarm.example"], Unmatched(malformed));
        Assert.Empty(Unmatched(malformed with { SamPartyEmails = [Email("OFFICE.woodfarm.example")] }));
    }

    [Fact]
    public void Fires_with_the_emails_being_compared()
    {
        var record = Disagreeing() with
        {
            CtsCorrespondenceEmailAddress = "farm@woodfarm.example",
            CtsLocationEmailAddress = "shop@woodfarm.example"
        };

        var finding = _rule.Evaluate(Records.Context(record));

        Assert.NotNull(finding);
        Assert.Equal(IssueId.Derive("6", "01/036/8000"), finding.IssueId);
        Assert.Equal("office@woodfarm.example", finding.Context["ctsKeeperEmailAddress"]);
        Assert.Equal("farm@woodfarm.example", finding.Context["ctsCorrespondenceEmailAddress"]);
        Assert.False(finding.Context.ContainsKey("ctsContactEmailAddress"));
        Assert.Equal("shop@woodfarm.example", finding.Context["ctsLocationEmailAddress"]);
        Assert.Equal("office@woodfarm.example; shop@woodfarm.example", finding.Context["ctsUnmatchedEmails"]);
        Assert.Equal("farm@woodfarm.example", finding.Context["samHolderEmails"]);
        Assert.Equal(Records.InBoth().SamHoldingId, finding.Context["samHoldingId"]);
        Assert.Equal("Wood Farm", finding.Context["samFeatureName"]);
    }

    [Fact]
    public void Says_whether_sam_holds_any_of_the_cts_emails()
    {
        var some = _rule.Evaluate(Records.Context(Disagreeing() with { CtsCorrespondenceEmailAddress = "farm@woodfarm.example" }));
        var none = _rule.Evaluate(Records.Context(Disagreeing()));

        Assert.NotNull(some);
        Assert.NotNull(none);
        Assert.Equal("true", some.Context["samHoldsSomeCtsEmails"]);
        Assert.Equal("false", none.Context["samHoldsSomeCtsEmails"]);
    }
}
