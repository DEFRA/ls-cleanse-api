using Cleanse.Core.Domain;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

public class Rule12Tests
{
    private readonly Rule12EmailAddressMissingInSam _rule = new();

    /// <summary>In both systems; CTS has the keeper's email and SAM has none.</summary>
    private static CtsSamRecord Missing() => Records.InBoth() with { SamPartyEmails = [] };

    [Fact]
    public void Requires_the_holding_to_exist_in_sam()
    {
        Assert.False(_rule.AppliesTo(Records.Context(Records.CtsOnly())));
        Assert.True(_rule.AppliesTo(Records.Context(Records.InBoth())));
    }

    [Fact]
    public void Describes_itself_as_rule_12()
    {
        Assert.Equal("12", _rule.Descriptor.RuleNumber);
        Assert.Equal("12", _rule.Descriptor.ErrorCode);
        Assert.Equal("Email-address-in-CTS-missing-in-Sam", _rule.Descriptor.ErrorDescription);
        Assert.Equal(8, _rule.Priority);
        Assert.Equal(RuleStatus.Active, _rule.Status);
    }

    [Fact]
    public void Is_silent_when_a_sam_holder_has_any_email()
    {
        Assert.Null(_rule.Evaluate(Records.Context(Missing() with
        {
            SamPartyEmails = [new SamPartyEmail("C100", "Holder", "someone.else@example.test")]
        })));
    }

    [Fact]
    public void Is_silent_when_cts_has_no_email()
    {
        Assert.Null(_rule.Evaluate(Records.Context(Missing() with { CtsKeeperEmailAddress = "  " })));
    }

    [Fact]
    public void Counts_the_cts_locations_own_email_unless_the_setting_is_off()
    {
        var record = Missing() with { CtsKeeperEmailAddress = null, CtsLocationEmailAddress = "farm@woodfarm.example" };

        var finding = _rule.Evaluate(Records.Context(record));

        Assert.NotNull(finding);
        Assert.Equal("farm@woodfarm.example", finding.Context["ctsLocationEmailAddress"]);
        Assert.Null(_rule.Evaluate(Records.Context(record, new CtsSamRuleSettings(Rule04IncludeCtsLocationEmail: false))));
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("keeper")]
    public void Fires_when_only_a_sam_owner_or_keeper_has_the_email(string role)
    {
        Assert.True(Rule12EmailAddressMissingInSam.IsMissingInSam(Missing() with
        {
            SamPartyEmails = [new SamPartyEmail("C200", role, "office@woodfarm.example")]
        }, CtsSamRuleSettings.Default));
    }

    [Fact]
    public void Fires_with_the_cts_emails()
    {
        var finding = _rule.Evaluate(Records.Context(Missing() with { CtsContactEmailAddress = "agent@example.test" }));

        Assert.NotNull(finding);
        Assert.Equal(IssueId.Derive("12", "01/036/8000"), finding.IssueId);
        Assert.Equal("office@woodfarm.example", finding.Context["ctsKeeperEmailAddress"]);
        Assert.Equal("agent@example.test", finding.Context["ctsContactEmailAddress"]);
        Assert.False(finding.Context.ContainsKey("ctsCorrespondenceEmailAddress"));
        Assert.False(finding.Context.ContainsKey("samHolderEmails"));
        Assert.Equal(Records.InBoth().SamHoldingId, finding.Context["samHoldingId"]);
    }
}
