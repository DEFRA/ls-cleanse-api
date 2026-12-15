using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// RULE 5, PRIORITY 6. Neither CTS nor SAM holds a telephone number for the holding.
/// </summary>
/// <remarks>
/// Subordinate to rule 2 like rules 1, 3, 4 and 10: it requires the CPH to exist on both sides.
/// <para>
/// CTS's numbers are the telephone and mobile numbers of the keeper, location, correspondence and
/// contact blocks CtsOpenLocation shows: eight columns, the location's own included. Fax numbers do
/// not count. SAM's are the telephone and mobile numbers of every party that holds the CPH
/// (<c>holder</c>); owners' and keepers' do not count, as the rule was agreed.
/// </para>
/// <para>
/// Any non-blank value counts: the rule asks whether a number is recorded, not whether it works,
/// and the extracts carry no end date for a number. CtsOpenLocation shows one keeper, the latest,
/// so a co-keeper's number is not seen; that was accepted when the rule was agreed.
/// </para>
/// <para>
/// The finding carries only the SAM holding, as rule 4's does.
/// </para>
/// </remarks>
public sealed class Rule05NoTelephoneNumber : ICleanseRule
{
    public static readonly RuleDescriptor Rule = new(
        ruleId: "5",
        ruleNumber: "5",
        name: "No telephone number in CTS or Sam",
        errorCode: "05",
        errorDescription: "No-telephone-number-in-CTS-or-Sam",
        summary: "Neither CTS nor SAM holds a telephone number for the holding: CTS has no telephone or mobile number for its keeper, location, correspondence or contact, and SAM has none for a holder.");

    public RuleDescriptor Descriptor => Rule;

    public int Priority => 6;

    public RuleStatus Status => RuleStatus.Active;

    public bool AppliesTo(CtsSamRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.ExistsInSam;
    }

    public RuleFinding? Evaluate(CtsSamRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var record = context.Record;
        if (HasTelephoneNumber(record))
        {
            return null;
        }

        return context.Issue(Descriptor, values =>
        {
            values["samHoldingId"] = record.SamHoldingId!;

            if (!string.IsNullOrWhiteSpace(record.SamFeatureName))
            {
                values["samFeatureName"] = record.SamFeatureName.Trim();
            }
        });
    }

    /// <summary>
    /// The whole decision for one record, exposed so that it can be tested and reconciled against
    /// a snapshot without going through the engine.
    /// </summary>
    public static bool HasTelephoneNumber(CtsSamRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return CtsNumbers(record).Any(Present)
            || record.SamPartyTelephones.Any(number =>
                string.Equals(number.Role, SamPartyAddress.HolderRole, StringComparison.OrdinalIgnoreCase)
                && Present(number.Number));
    }

    private static IEnumerable<string?> CtsNumbers(CtsSamRecord record)
    {
        yield return record.CtsKeeperTelNumber;
        yield return record.CtsKeeperMobileNumber;
        yield return record.CtsLocationTelNumber;
        yield return record.CtsLocationMobileNumber;
        yield return record.CtsCorrespondenceTelNumber;
        yield return record.CtsCorrespondenceMobileNumber;
        yield return record.CtsContactTelNumber;
        yield return record.CtsContactMobileNumber;
    }

    private static bool Present(string? value) => !string.IsNullOrWhiteSpace(value);
}
