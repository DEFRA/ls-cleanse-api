using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// RULE 4, PRIORITY 5. Neither CTS nor SAM holds an email address for the holding.
/// </summary>
/// <remarks>
/// Subordinate to rule 2 like rules 1, 3 and 10: it requires the CPH to exist on both sides.
/// <para>
/// CTS's emails are those of the keeper, correspondence and contact parties CtsOpenLocation
/// shows, and the location's own. SAM's are every address of every party that holds the CPH
/// (<c>holder</c>) or owns a herd on it (<c>owner</c>). Two admin settings change that:
/// <see cref="CtsSamRuleSettings.Rule04IncludeSamKeepers"/>, off until an admin turns it on, counts
/// SAM keepers too, and <see cref="CtsSamRuleSettings.Rule04IncludeCtsLocationEmail"/>, on until an
/// admin turns it off, decides whether the location's email counts, for rules 6 and 12 as well.
/// Counting more closes the issues it accounts for at the next run, and counting less reopens them.
/// </para>
/// <para>
/// Any non-blank value counts: the rule asks whether an address is recorded, not whether it
/// works. CtsOpenLocation shows one keeper, the latest, so a co-keeper's email is not seen; that
/// was accepted when the rule was agreed.
/// </para>
/// <para>
/// The finding carries only the SAM holding. Who to contact, and how, is for the caseworker to look
/// up in CTS and SAM: the issue does not copy anyone's contact details.
/// </para>
/// </remarks>
public sealed class Rule04NoEmailAddress : ICleanseRule
{
    public static readonly RuleDescriptor Rule = new(
        ruleId: "4",
        ruleNumber: "4",
        name: "No email address in CTS or Sam",
        errorCode: "04",
        errorDescription: "No-email-address-in-CTS-or-Sam",
        summary: "Neither CTS nor SAM holds an email address for the holding: CTS has none for its keeper, correspondence or contact party or for the location itself, and SAM has none for a holder or owner. Admin settings can also count SAM keepers, and can stop the location's email counting.");

    public RuleDescriptor Descriptor => Rule;

    public int Priority => 5;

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
        if (HasEmail(record, context.Settings))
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
    public static bool HasEmail(CtsSamRecord record, CtsSamRuleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(settings);

        return CtsEmails(record, settings).Any(Present)
            || record.SamPartyEmails.Any(email => Counts(email.Role, settings) && Present(email.Email));
    }

    private static IEnumerable<string?> CtsEmails(CtsSamRecord record, CtsSamRuleSettings settings)
    {
        yield return record.CtsKeeperEmailAddress;
        yield return record.CtsCorrespondenceEmailAddress;
        yield return record.CtsContactEmailAddress;

        if (settings.Rule04IncludeCtsLocationEmail)
        {
            yield return record.CtsLocationEmailAddress;
        }
    }

    private static bool Counts(string role, CtsSamRuleSettings settings) =>
        IsRole(role, SamPartyAddress.HolderRole)
        || IsRole(role, SamPartyAddress.OwnerRole)
        || (settings.Rule04IncludeSamKeepers && IsRole(role, SamPartyAddress.KeeperRole));

    private static bool IsRole(string role, string expected) =>
        string.Equals(role, expected, StringComparison.OrdinalIgnoreCase);

    private static bool Present(string? value) => !string.IsNullOrWhiteSpace(value);
}
