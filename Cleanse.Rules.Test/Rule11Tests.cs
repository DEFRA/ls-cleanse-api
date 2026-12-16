using Cleanse.Core.Domain;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Groups.CtsSam.Rules;
using Cleanse.Rules.Test.Support;

namespace Cleanse.Rules.Test;

public class Rule11Tests
{
    private readonly Rule11TelephoneNumberMissingInSam _rule = new();

    private static SamPartyTelephone Landline(string number, string role = "holder", string party = "C100") =>
        new(party, role, number, TelephoneKind.Landline);

    private static SamPartyTelephone Mobile(string number, string role = "holder", string party = "C100") =>
        new(party, role, number, TelephoneKind.Mobile);

    private static IReadOnlyList<string> Missing(CtsSamRecord record) =>
        [.. Rule11TelephoneNumberMissingInSam.MissingCtsNumbers(record).Select(number => $"{number.Field}: {number.Number}")];

    [Fact]
    public void Requires_the_holding_to_exist_in_sam()
    {
        Assert.False(_rule.AppliesTo(Records.Context(Records.CtsOnly())));
        Assert.True(_rule.AppliesTo(Records.Context(Records.InBoth())));
    }

    [Fact]
    public void Describes_itself_as_rule_11()
    {
        Assert.Equal("11", _rule.Descriptor.RuleNumber);
        Assert.Equal("11", _rule.Descriptor.ErrorCode);
        Assert.Equal("Telephone-number-in-CTS-missing-in-Sam", _rule.Descriptor.ErrorDescription);
        Assert.Equal(10, _rule.Priority);
        Assert.Equal(RuleStatus.Active, _rule.Status);
    }

    [Fact]
    public void Is_silent_when_the_sam_holders_have_a_number_of_every_type_cts_has()
    {
        Assert.Null(_rule.Evaluate(Records.Context(Records.InBoth())));

        // A different landline is rule 9's to report, not this rule's.
        Assert.Null(_rule.Evaluate(Records.Context(Records.InBoth() with { CtsKeeperTelNumber = "01525 716666" })));
    }

    [Fact]
    public void Fires_for_a_type_the_sam_holders_lack()
    {
        var record = Records.InBoth() with { CtsLocationMobileNumber = "07700 900000" };

        Assert.Equal(["LocationMobileNumber: 07700900000"], Missing(record));
    }

    [Fact]
    public void Fires_for_both_types_when_the_sam_holders_have_no_number()
    {
        var record = Records.InBoth() with { CtsKeeperMobileNumber = "07700 900000", SamPartyTelephones = [] };

        Assert.Equal(["KeeperTelNumber: 01525000000", "KeeperMobileNumber: 07700900000"], Missing(record));
    }

    [Fact]
    public void Lists_every_cts_number_of_a_missing_type_once()
    {
        var record = Records.InBoth() with
        {
            CtsKeeperMobileNumber = "07700 900000",
            CtsCorrespondenceMobileNumber = "07700900000",
            CtsContactMobileNumber = "07700 900111"
        };

        Assert.Equal(["KeeperMobileNumber: 07700900000", "ContactMobileNumber: 07700900111"], Missing(record));
    }

    [Fact]
    public void A_sam_value_that_is_not_a_number_does_not_count()
    {
        var record = Records.InBoth() with
        {
            CtsKeeperMobileNumber = "07700 900000",
            SamPartyTelephones = [Landline("01525 000000"), Mobile("123456789")]
        };

        Assert.Equal(["KeeperMobileNumber: 07700900000"], Missing(record));
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("keeper")]
    public void Counts_only_the_numbers_of_sam_holders(string role)
    {
        var record = Records.InBoth() with
        {
            CtsKeeperMobileNumber = "07700 900000",
            SamPartyTelephones = [Landline("01525 000000"), Mobile("07700 900000", role, "C200")]
        };

        Assert.Equal(["KeeperMobileNumber: 07700900000"], Missing(record));
    }

    [Fact]
    public void Never_flags_a_type_rule_9_compares()
    {
        // The landlines differ (rule 9); SAM holders have no mobile (rule 11).
        var record = Records.InBoth() with
        {
            CtsKeeperTelNumber = "01525 716666",
            CtsKeeperMobileNumber = "07700 900000"
        };

        var rule09 = Rule09InconsistentTelephoneNumbers.UnmatchedCtsNumbers(record).Select(number => number.Kind).ToList();
        var rule11 = Rule11TelephoneNumberMissingInSam.MissingCtsNumbers(record).Select(number => number.Kind).ToList();

        Assert.Equal([TelephoneKind.Landline], rule09);
        Assert.Equal([TelephoneKind.Mobile], rule11);
    }

    [Fact]
    public void A_mobile_cts_files_as_a_landline_is_not_missing_when_the_sam_holder_has_it()
    {
        var record = Records.InBoth() with
        {
            CtsKeeperTelNumber = "07700 900000",
            SamPartyTelephones = [Mobile("07700 900000")]
        };

        Assert.Empty(Missing(record));
        Assert.Null(_rule.Evaluate(Records.Context(record)));
    }

    [Fact]
    public void The_issue_says_when_sam_holds_a_number_that_does_not_show_its_type_as_the_other_type()
    {
        // An 08 number filed as the keeper's landline; the SAM holder has it, but filed as a mobile.
        var record = Records.InBoth() with
        {
            CtsKeeperTelNumber = "0845 600 0000",
            SamPartyTelephones = [Mobile("0845 600 0000")]
        };

        var finding = _rule.Evaluate(Records.Context(record));

        Assert.NotNull(finding);
        Assert.Equal("KeeperTelNumber: 08456000000", finding.Context["ctsMissingNumbers"]);
        Assert.Equal("landline", finding.Context["samMissingTypes"]);
        Assert.Equal("08456000000 (mobile)", finding.Context["samHoldsAsOtherType"]);
    }

    [Fact]
    public void Notes_only_the_missing_numbers_sam_holds_and_under_which_type()
    {
        // Two 08 numbers filed as mobiles, with SAM holders holding only landlines: both are missing
        // mobiles, but only the first is held, as a landline.
        var record = Records.InBoth() with
        {
            CtsKeeperMobileNumber = "0845 600 0000",
            CtsLocationMobileNumber = "0800 123 4567",
            SamPartyTelephones = [Landline("01525 000000"), Landline("0845 600 0000")]
        };

        var finding = _rule.Evaluate(Records.Context(record));

        Assert.NotNull(finding);
        Assert.Equal("KeeperMobileNumber: 08456000000; LocationMobileNumber: 08001234567", finding.Context["ctsMissingNumbers"]);
        Assert.Equal("mobile", finding.Context["samMissingTypes"]);
        Assert.Equal("01525000000; 08456000000", finding.Context["samHolderLandlines"]);
        Assert.False(finding.Context.ContainsKey("samHolderMobiles"));
        Assert.Equal("08456000000 (landline)", finding.Context["samHoldsAsOtherType"]);
    }

    [Fact]
    public void Fires_with_the_numbers_sam_is_missing()
    {
        var record = Records.InBoth() with
        {
            CtsKeeperMobileNumber = "07700 900000",
            CtsCorrespondenceTelNumber = "01525 716666",
            SamPartyTelephones = []
        };

        var finding = _rule.Evaluate(Records.Context(record));

        Assert.NotNull(finding);
        Assert.Equal(IssueId.Derive("11", "01/036/8000"), finding.IssueId);
        Assert.Equal("01525 000000", finding.Context["ctsKeeperTelNumber"]);
        Assert.Equal("07700 900000", finding.Context["ctsKeeperMobileNumber"]);
        Assert.Equal("01525 716666", finding.Context["ctsCorrespondenceTelNumber"]);
        Assert.Equal(
            "KeeperTelNumber: 01525000000; CorrespondenceTelNumber: 01525716666; KeeperMobileNumber: 07700900000",
            finding.Context["ctsMissingNumbers"]);
        Assert.Equal("landline, mobile", finding.Context["samMissingTypes"]);
        Assert.False(finding.Context.ContainsKey("samHolderLandlines"));
        Assert.False(finding.Context.ContainsKey("samHolderMobiles"));
        Assert.False(finding.Context.ContainsKey("samHoldsAsOtherType"));
        Assert.Equal(Records.InBoth().SamHoldingId, finding.Context["samHoldingId"]);
        Assert.Equal("Wood Farm", finding.Context["samFeatureName"]);
    }
}
