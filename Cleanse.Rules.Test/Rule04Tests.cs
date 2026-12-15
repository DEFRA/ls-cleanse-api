using Cleanse.Core.Domain;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

public class Rule04Tests
{
    private readonly Rule04NoEmailAddress _rule = new();

    /// <summary>In both systems, with no email anywhere.</summary>
    private static CtsSamRecord Unreachable() => Records.InBoth() with { CtsKeeperEmailAddress = null, SamPartyEmails = [] };

    private static SamPartyEmail Email(string role, string email = "keeper@example.test") => new("C100", role, email);

    [Fact]
    public void Requires_the_holding_to_exist_in_sam()
    {
        Assert.False(_rule.AppliesTo(Records.Context(Records.CtsOnly())));
        Assert.True(_rule.AppliesTo(Records.Context(Records.InBoth())));
    }

    [Fact]
    public void Describes_itself_as_rule_4()
    {
        Assert.Equal("4", _rule.Descriptor.RuleId);
        Assert.Equal("4", _rule.Descriptor.RuleNumber);
        Assert.Equal("04", _rule.Descriptor.ErrorCode);
        Assert.Equal("No-email-address-in-CTS-or-Sam", _rule.Descriptor.ErrorDescription);
        Assert.Equal(5, _rule.Priority);
        Assert.Equal(RuleStatus.Active, _rule.Status);
    }

    [Theory]
    [InlineData("keeper")]
    [InlineData("correspondence")]
    [InlineData("contact")]
    public void Is_silent_when_a_cts_party_has_an_email(string party)
    {
        var record = party switch
        {
            "keeper" => Unreachable() with { CtsKeeperEmailAddress = "a@example.test" },
            "correspondence" => Unreachable() with { CtsCorrespondenceEmailAddress = "a@example.test" },
            _ => Unreachable() with { CtsContactEmailAddress = "a@example.test" }
        };

        Assert.Null(_rule.Evaluate(Records.Context(record)));
    }

    [Theory]
    [InlineData("holder")]
    [InlineData("owner")]
    [InlineData("Holder")]
    public void Is_silent_when_a_sam_holder_or_owner_has_an_email(string role)
    {
        var record = Unreachable() with { SamPartyEmails = [Email(role)] };

        Assert.Null(_rule.Evaluate(Records.Context(record)));
    }

    [Fact]
    public void Fires_when_neither_system_has_an_email_and_carries_only_the_holding()
    {
        var finding = _rule.Evaluate(Records.Context(Unreachable()));

        Assert.NotNull(finding);
        Assert.Equal(IssueId.Derive("4", "01/036/8000"), finding.IssueId);
        Assert.Equal(
            ["ctsCountyName", "ctsKeeperPostCode", "ctsKeeperSurname", "ctsLocationNumber", "ctsPremisesType", "samFeatureName", "samHoldingId"],
            finding.Context.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("a8c4dd20-10ad-5f1e-86b3-9b0fdc54db57", finding.Context["samHoldingId"]);
        Assert.Equal("Wood Farm", finding.Context["samFeatureName"]);
    }

    [Fact]
    public void A_blank_value_is_not_an_email()
    {
        var record = Unreachable() with
        {
            CtsCorrespondenceEmailAddress = "   ",
            SamPartyEmails = [Email("holder", " ")]
        };

        Assert.NotNull(_rule.Evaluate(Records.Context(record)));
    }

    [Fact]
    public void A_sam_keepers_email_counts_only_when_the_setting_is_on()
    {
        var record = Unreachable() with { SamPartyEmails = [Email("keeper")] };

        Assert.NotNull(_rule.Evaluate(Records.Context(record)));
        Assert.Null(_rule.Evaluate(Records.Context(record, new CtsSamRuleSettings(Rule04IncludeSamKeepers: true))));
    }

    [Fact]
    public void The_cts_location_email_counts_only_when_the_setting_is_on()
    {
        var record = Unreachable() with { CtsLocationEmailAddress = "farm@example.test" };

        Assert.NotNull(_rule.Evaluate(Records.Context(record)));
        Assert.Null(_rule.Evaluate(Records.Context(record, new CtsSamRuleSettings(Rule04IncludeCtsLocationEmail: true))));
    }
}
