using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// RULE 12, PRIORITY 8. CTS holds an email for the holding, but no SAM holder has any.
/// </summary>
/// <remarks>
/// Subordinate to rule 2 like the other rules: it requires the CPH to exist on both sides.
/// <para>
/// The other half of <see cref="Rule06InconsistentEmailAddresses"/>: the same CTS and SAM emails
/// (<see cref="EmailAddresses"/>), but here the SAM holders have none at all, so the CPH is never
/// flagged by both. CTS's emails include the location's own unless an admin turns
/// <see cref="CtsSamRuleSettings.Rule04IncludeCtsLocationEmail"/> off, as for rules 4 and 6.
/// Owners' and keepers' emails in SAM do not count, as the rule was agreed, so a CPH whose email
/// SAM holds against an owner is still flagged: the holder lacks it.
/// </para>
/// <para>
/// The finding carries the CTS emails, which are what SAM is missing.
/// </para>
/// </remarks>
public sealed class Rule12EmailAddressMissingInSam : ICleanseRule
{
    public static readonly RuleDescriptor Rule = new(
        ruleId: "12",
        ruleNumber: "12",
        name: "Email address in CTS, missing in Sam",
        errorCode: "12",
        errorDescription: "Email-address-in-CTS-missing-in-Sam",
        summary: "CTS holds a keeper, correspondence, contact or location email for the holding, but no SAM holder has any email. An admin setting can stop the location's email counting.");

    public RuleDescriptor Descriptor => Rule;

    public int Priority => 8;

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
        if (!IsMissingInSam(record, context.Settings))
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

            AddIfPresent(values, "ctsKeeperEmailAddress", record.CtsKeeperEmailAddress);
            AddIfPresent(values, "ctsCorrespondenceEmailAddress", record.CtsCorrespondenceEmailAddress);
            AddIfPresent(values, "ctsContactEmailAddress", record.CtsContactEmailAddress);
            if (context.Settings.Rule04IncludeCtsLocationEmail)
            {
                AddIfPresent(values, "ctsLocationEmailAddress", record.CtsLocationEmailAddress);
            }
        });
    }

    /// <summary>
    /// The whole decision for one record, exposed so that it can be tested and reconciled against
    /// a snapshot without going through the engine.
    /// </summary>
    public static bool IsMissingInSam(CtsSamRecord record, CtsSamRuleSettings settings) =>
        EmailAddresses.Cts(record, settings).Count > 0 && EmailAddresses.SamHolders(record).Count == 0;

    private static void AddIfPresent(IDictionary<string, string> values, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            values[key] = value.Trim();
        }
    }
}
