using Cleanse.Core.Domain;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

public class Rule05Tests
{
    private readonly Rule05NoTelephoneNumber _rule = new();

    /// <summary>In both systems, with no telephone number anywhere.</summary>
    private static CtsSamRecord Unreachable() => Records.InBoth() with { CtsKeeperTelNumber = null, SamPartyTelephones = [] };

    private static SamPartyTelephone Number(string role, string number = "01234 567890") => new("C100", role, number, TelephoneKind.Landline);

    [Fact]
    public void Requires_the_holding_to_exist_in_sam()
    {
        Assert.False(_rule.AppliesTo(Records.Context(Records.CtsOnly())));
        Assert.True(_rule.AppliesTo(Records.Context(Records.InBoth())));
    }

    [Fact]
    public void Describes_itself_as_rule_5()
    {
        Assert.Equal("5", _rule.Descriptor.RuleId);
        Assert.Equal("5", _rule.Descriptor.RuleNumber);
        Assert.Equal("05", _rule.Descriptor.ErrorCode);
        Assert.Equal("No-telephone-number-in-CTS-or-Sam", _rule.Descriptor.ErrorDescription);
        Assert.Equal(6, _rule.Priority);
        Assert.Equal(RuleStatus.Active, _rule.Status);
    }

    public static TheoryData<string> CtsColumns =>
    [
        "KeeperTel", "KeeperMobile", "LocationTel", "LocationMobile",
        "CorrespondenceTel", "CorrespondenceMobile", "ContactTel", "ContactMobile"
    ];

    [Theory]
    [MemberData(nameof(CtsColumns))]
    public void Is_silent_when_any_cts_number_is_recorded(string column)
    {
        const string number = "07700 900000";
        var record = column switch
        {
            "KeeperTel" => Unreachable() with { CtsKeeperTelNumber = number },
            "KeeperMobile" => Unreachable() with { CtsKeeperMobileNumber = number },
            "LocationTel" => Unreachable() with { CtsLocationTelNumber = number },
            "LocationMobile" => Unreachable() with { CtsLocationMobileNumber = number },
            "CorrespondenceTel" => Unreachable() with { CtsCorrespondenceTelNumber = number },
            "CorrespondenceMobile" => Unreachable() with { CtsCorrespondenceMobileNumber = number },
            "ContactTel" => Unreachable() with { CtsContactTelNumber = number },
            _ => Unreachable() with { CtsContactMobileNumber = number }
        };

        Assert.Null(_rule.Evaluate(Records.Context(record)));
    }

    [Theory]
    [InlineData("holder")]
    [InlineData("Holder")]
    public void Is_silent_when_a_sam_holder_has_a_number(string role)
    {
        Assert.Null(_rule.Evaluate(Records.Context(Unreachable() with { SamPartyTelephones = [Number(role)] })));
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("keeper")]
    public void Ignores_the_numbers_of_sam_owners_and_keepers(string role)
    {
        Assert.NotNull(_rule.Evaluate(Records.Context(Unreachable() with { SamPartyTelephones = [Number(role)] })));
    }

    [Fact]
    public void A_blank_value_is_not_a_number()
    {
        var record = Unreachable() with { CtsLocationTelNumber = "  ", SamPartyTelephones = [Number("holder", " ")] };

        Assert.NotNull(_rule.Evaluate(Records.Context(record)));
    }

    [Fact]
    public void Fires_when_neither_system_has_a_number_and_carries_only_the_holding()
    {
        var finding = _rule.Evaluate(Records.Context(Unreachable()));

        Assert.NotNull(finding);
        Assert.Equal(IssueId.Derive("5", "01/036/8000"), finding.IssueId);
        Assert.Equal(
            ["ctsCountyName", "ctsKeeperPostCode", "ctsKeeperSurname", "ctsLocationNumber", "ctsPremisesType", "samFeatureName", "samHoldingId"],
            finding.Context.Keys.Order(StringComparer.Ordinal));
    }
}
