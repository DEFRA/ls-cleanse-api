using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// RULE 6, PRIORITY 7. CTS and SAM both hold emails for the holding, but not the ones that matter:
/// the CTS keeper's email is not among the SAM holders' emails, or, where CTS has no keeper email,
/// none of its emails is.
/// </summary>
/// <remarks>
/// Subordinate to rule 2 like rules 1, 3, 4, 5 and 10: it requires the CPH to exist on both sides.
/// <para>
/// Rule 6 and rule 12 share their comparison (<see cref="EmailAddresses"/>) and divide the CPHs
/// where CTS has an email between them: rule 12 when no SAM holder has one, rule 6 when SAM holders
/// do but not the right ones. Rule 4 has the CPHs where CTS has none, so no CPH is flagged by more
/// than one of the three. All three count the CTS location's own email unless an admin turns
/// <see cref="CtsSamRuleSettings.Rule04IncludeCtsLocationEmail"/> off.
/// </para>
/// <para>
/// The CTS keeper is the CPH holder SAM should have, so every address in the keeper's email must
/// be in SAM; another CTS email that SAM lacks does not flag the CPH on its own. Where CTS has no
/// keeper email, any one of its emails in SAM is enough. SPOL did not flag a holding whose SAM
/// holder already had one of its CTS emails, and this reading still flags the keeper emails SAM
/// lacks. Owners' and keepers' emails in SAM do not count, as the rule was agreed.
/// </para>
/// <para>
/// Unlike rules 4 and 5, the finding carries the emails: they are the discrepancy, and the
/// caseworker needs them to resolve it. It lists every CTS email SAM lacks, and says whether SAM
/// holds any of them, so that the CPHs where it holds none can be worked first.
/// </para>
/// </remarks>
public sealed class Rule06InconsistentEmailAddresses : ICleanseRule
{
    public static readonly RuleDescriptor Rule = new(
        ruleId: "6",
        ruleNumber: "6",
        name: "Inconsistent email addresses in CTS and Sam",
        errorCode: "06",
        errorDescription: "Inconsistent-email-addresses-in-CTS-and-Sam",
        summary: "CTS and SAM both hold emails for the holding, but the CTS keeper's email is not among the SAM holders' emails, or, where CTS has no keeper email, none of its correspondence, contact or location emails is. Letter case is ignored. An admin setting can stop the location's email counting.");

    public RuleDescriptor Descriptor => Rule;

    public int Priority => 7;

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
        var cts = EmailAddresses.Cts(record, context.Settings);
        var sam = EmailAddresses.SamHolders(record);
        var unmatched = Unmatched(record, cts, sam);
        if (unmatched.Count == 0)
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

            values["ctsUnmatchedEmails"] = string.Join("; ", unmatched);
            values["samHolderEmails"] = string.Join("; ", sam);
            values["samHoldsSomeCtsEmails"] = unmatched.Count < cts.Count ? "true" : "false";
        });
    }

    /// <summary>
    /// The whole decision for one record, exposed so that it can be tested and reconciled against
    /// a snapshot without going through the engine: when the rule fires, every CTS email no SAM
    /// holder has; otherwise none, including when either side has no email at all.
    /// </summary>
    public static IReadOnlyList<string> UnmatchedCtsEmails(CtsSamRecord record, CtsSamRuleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Unmatched(record, EmailAddresses.Cts(record, settings), EmailAddresses.SamHolders(record));
    }

    private static IReadOnlyList<string> Unmatched(CtsSamRecord record, IReadOnlyList<string> cts, IReadOnlyList<string> sam)
    {
        if (cts.Count == 0 || sam.Count == 0)
        {
            return [];
        }

        var held = sam.ToHashSet(EmailAddresses.Comparer);
        var unmatched = cts.Where(address => !held.Contains(address)).ToList();
        var keeper = EmailAddresses.CtsKeeper(record);
        var consistent = keeper.Count > 0 ? keeper.All(held.Contains) : unmatched.Count < cts.Count;
        return consistent ? [] : unmatched;
    }

    private static void AddIfPresent(IDictionary<string, string> values, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            values[key] = value.Trim();
        }
    }
}
