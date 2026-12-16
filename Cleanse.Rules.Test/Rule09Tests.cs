using Cleanse.Core.Domain;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

public class Rule09Tests
{
    private readonly Rule09InconsistentTelephoneNumbers _rule = new();

    private static SamPartyTelephone Landline(string number, string role = "holder", string party = "C100") =>
        new(party, role, number, TelephoneKind.Landline);

    private static SamPartyTelephone Mobile(string number, string role = "holder", string party = "C100") =>
        new(party, role, number, TelephoneKind.Mobile);

    private static IReadOnlyList<string> Unmatched(CtsSamRecord record) =>
        [.. Rule09InconsistentTelephoneNumbers.UnmatchedCtsNumbers(record).Select(number => $"{number.Field}: {number.Number}")];

    private static CtsSamRecord With(CtsSamRecord record, string field, string value) => field switch
    {
        "KeeperTelNumber" => record with { CtsKeeperTelNumber = value },
        "KeeperMobileNumber" => record with { CtsKeeperMobileNumber = value },
        "LocationTelNumber" => record with { CtsLocationTelNumber = value },
        "LocationMobileNumber" => record with { CtsLocationMobileNumber = value },
        "CorrespondenceTelNumber" => record with { CtsCorrespondenceTelNumber = value },
        "CorrespondenceMobileNumber" => record with { CtsCorrespondenceMobileNumber = value },
        "ContactTelNumber" => record with { CtsContactTelNumber = value },
        "ContactMobileNumber" => record with { CtsContactMobileNumber = value },
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
    };

    [Fact]
    public void Requires_the_holding_to_exist_in_sam()
    {
        Assert.False(_rule.AppliesTo(Records.Context(Records.CtsOnly())));
        Assert.True(_rule.AppliesTo(Records.Context(Records.InBoth())));
    }

    [Fact]
    public void Describes_itself_as_rule_9()
    {
        Assert.Equal("9", _rule.Descriptor.RuleNumber);
        Assert.Equal("09", _rule.Descriptor.ErrorCode);
        Assert.Equal("Inconsistent-telephone-numbers-in-CTS-and-Sam", _rule.Descriptor.ErrorDescription);
        Assert.Equal(9, _rule.Priority);
        Assert.Equal(RuleStatus.Active, _rule.Status);
    }

    [Theory]
    [InlineData("01525 000000")]
    [InlineData("+44 (0)1525 000000")]
    [InlineData("1525000000")]
    public void Is_silent_when_the_sam_holder_has_the_number_however_it_is_written(string samNumber)
    {
        Assert.Null(_rule.Evaluate(Records.Context(Records.InBoth() with { SamPartyTelephones = [Landline(samNumber)] })));
    }

    [Fact]
    public void Fires_when_a_cts_landline_is_not_among_the_sam_holders_landlines()
    {
        var record = Records.InBoth() with { CtsKeeperTelNumber = "01525 716666" };

        Assert.Equal(["KeeperTelNumber: 01525716666"], Unmatched(record));
        Assert.NotNull(_rule.Evaluate(Records.Context(record)));
    }

    [Theory]
    [InlineData("KeeperTelNumber")]
    [InlineData("KeeperMobileNumber")]
    [InlineData("LocationTelNumber")]
    [InlineData("LocationMobileNumber")]
    [InlineData("CorrespondenceTelNumber")]
    [InlineData("CorrespondenceMobileNumber")]
    [InlineData("ContactTelNumber")]
    [InlineData("ContactMobileNumber")]
    public void Each_cts_field_must_be_among_the_sam_holders_numbers_of_its_type(string field)
    {
        var isMobile = field.EndsWith("MobileNumber", StringComparison.Ordinal);
        var written = isMobile ? "07700 900222" : "01525 111111";
        var number = isMobile ? "07700900222" : "01525111111";

        // SAM holders have a landline (matching CTS's keeper number) and a mobile, so both types are compared.
        var record = With(
            Records.InBoth() with { SamPartyTelephones = [Landline("01525 000000"), Mobile("07700 900111")] },
            field,
            written);

        Assert.Equal([$"{field}: {number}"], Unmatched(record));

        // A number that shows its type is found however the SAM holder files it.
        var otherType = isMobile ? Landline(written, party: "C200") : Mobile(written, party: "C200");
        var sameType = isMobile ? Mobile(written, party: "C200") : Landline(written, party: "C200");
        Assert.Empty(Unmatched(record with { SamPartyTelephones = [.. record.SamPartyTelephones, otherType] }));
        Assert.Empty(Unmatched(record with { SamPartyTelephones = [.. record.SamPartyTelephones, sameType] }));
    }

    [Fact]
    public void Reports_a_number_in_two_fields_once_against_the_first()
    {
        var record = Records.InBoth() with
        {
            CtsKeeperTelNumber = "01525 716666",
            CtsCorrespondenceTelNumber = "01525716666"
        };

        Assert.Equal(["KeeperTelNumber: 01525716666"], Unmatched(record));
    }

    [Fact]
    public void A_number_that_shows_its_type_is_compared_as_that_type_wherever_cts_files_it()
    {
        // A mobile filed as the keeper's landline is a mobile, and the SAM holder has it.
        Assert.Empty(Unmatched(Records.InBoth() with
        {
            CtsKeeperTelNumber = "07700 900000",
            SamPartyTelephones = [Landline("01525 000000"), Mobile("07700 900000")]
        }));

        // A landline filed as the keeper's mobile is a landline, compared with the SAM holders' landlines.
        Assert.Equal(
            ["KeeperMobileNumber: 01525716666"],
            Unmatched(Records.InBoth() with
            {
                CtsKeeperMobileNumber = "01525 716666",
                SamPartyTelephones = [Landline("01525 000000"), Mobile("07700 900111")]
            }));
    }

    [Fact]
    public void A_number_that_does_not_show_its_type_takes_its_field()
    {
        // An 08 number filed as the keeper's mobile is a mobile, so a SAM landline of it is not found.
        var record = Records.InBoth() with
        {
            CtsKeeperMobileNumber = "0845 600 0000",
            SamPartyTelephones = [Landline("01525 000000"), Landline("0845 600 0000"), Mobile("07700 900111")]
        };

        Assert.Equal(["KeeperMobileNumber: 08456000000"], Unmatched(record));
        Assert.Empty(Unmatched(record with
        {
            SamPartyTelephones = [Landline("01525 000000"), Mobile("0845 600 0000")]
        }));
    }

    [Fact]
    public void Compares_only_the_types_both_systems_have()
    {
        // CTS's mobile has no SAM mobile to compare with, and its landline matches.
        Assert.Empty(Unmatched(Records.InBoth() with { CtsKeeperMobileNumber = "07700 900000" }));

        // No type in common at all.
        Assert.Empty(Unmatched(Records.InBoth() with { SamPartyTelephones = [Mobile("07700 900000")] }));

        // Both have mobiles, and they differ.
        Assert.Equal(
            ["KeeperMobileNumber: 07700900000"],
            Unmatched(Records.InBoth() with
            {
                CtsKeeperMobileNumber = "07700 900000",
                SamPartyTelephones = [Landline("01525 000000"), Mobile("07700 900111")]
            }));
    }

    [Fact]
    public void Ignores_values_that_are_not_numbers()
    {
        Assert.Empty(Unmatched(Records.InBoth() with { CtsContactTelNumber = "NONE", CtsLocationTelNumber = "0" }));

        // A SAM landline that is not a number leaves SAM with no landline to compare against.
        Assert.Empty(Unmatched(Records.InBoth() with
        {
            CtsKeeperTelNumber = "01525 716666",
            SamPartyTelephones = [Landline("123456789")]
        }));
    }

    [Fact]
    public void Reads_each_number_in_a_field_that_holds_two()
    {
        Assert.Equal(
            ["KeeperTelNumber: 01525716666"],
            Unmatched(Records.InBoth() with { CtsKeeperTelNumber = "01525 000000 / 01525 716666" }));
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("keeper")]
    public void Counts_only_the_numbers_of_sam_holders(string role)
    {
        var record = Records.InBoth() with
        {
            CtsKeeperTelNumber = "01525 716666",
            SamPartyTelephones = [Landline("01525 000000"), Landline("01525 716666", role, "C200")]
        };

        Assert.Equal(["KeeperTelNumber: 01525716666"], Unmatched(record));
    }

    [Fact]
    public void Fires_with_the_numbers_being_compared()
    {
        var record = Records.InBoth() with
        {
            CtsKeeperMobileNumber = "07700 900000",
            CtsCorrespondenceTelNumber = "01525 716666",
            SamPartyTelephones = [Landline("01525 000000"), Landline("01234 567890"), Mobile("07700 900111")]
        };

        var finding = _rule.Evaluate(Records.Context(record));

        Assert.NotNull(finding);
        Assert.Equal(IssueId.Derive("9", "01/036/8000"), finding.IssueId);
        Assert.Equal("01525 000000", finding.Context["ctsKeeperTelNumber"]);
        Assert.Equal("07700 900000", finding.Context["ctsKeeperMobileNumber"]);
        Assert.Equal("01525 716666", finding.Context["ctsCorrespondenceTelNumber"]);
        Assert.False(finding.Context.ContainsKey("ctsLocationTelNumber"));
        Assert.Equal(
            "CorrespondenceTelNumber: 01525716666; KeeperMobileNumber: 07700900000",
            finding.Context["ctsUnmatchedNumbers"]);
        Assert.Equal("01234567890; 01525000000", finding.Context["samHolderLandlines"]);
        Assert.Equal("07700900111", finding.Context["samHolderMobiles"]);
        Assert.Equal(Records.InBoth().SamHoldingId, finding.Context["samHoldingId"]);
        Assert.Equal("Wood Farm", finding.Context["samFeatureName"]);
    }

    [Fact]
    public void Says_whether_sam_holds_any_of_the_cts_numbers_compared()
    {
        var some = _rule.Evaluate(Records.Context(Records.InBoth() with { CtsCorrespondenceTelNumber = "01525 716666" }));
        var none = _rule.Evaluate(Records.Context(Records.InBoth() with { SamPartyTelephones = [Landline("01234 567890")] }));

        Assert.NotNull(some);
        Assert.NotNull(none);
        Assert.Equal("true", some.Context["samHoldsSomeCtsNumbers"]);
        Assert.Equal("false", none.Context["samHoldsSomeCtsNumbers"]);
    }
}
