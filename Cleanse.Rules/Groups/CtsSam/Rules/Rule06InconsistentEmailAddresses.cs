using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// RULE 6, PRIORITY 7. CTS and SAM both hold emails for the holding, but not the same ones: some
/// CTS email is not among the SAM holders' emails.
/// </summary>
/// <remarks>
/// Subordinate to rule 2 like rules 1, 3, 4, 5 and 10: it requires the CPH to exist on both sides.
/// <para>
/// Rule 6 and rule 12 share their comparison (<see cref="EmailAddresses"/>) and divide the CPHs
/// where CTS has an email between them: rule 12 when no SAM holder has one, rule 6 when SAM holders
/// do but not every CTS email is among theirs. Rule 4 has the CPHs where CTS has none, so no CPH is
/// flagged by more than one of the three.
/// </para>
/// <para>
/// Every CTS email must be in SAM, not just one: a correspondence or contact email SAM does not
/// have is as much a discrepancy as the keeper's. Owners' and keepers' emails in SAM do not count,
/// as the rule was agreed.
/// </para>
/// <para>
/// Unlike rules 4 and 5, the finding carries the emails: they are the discrepancy, and the
/// caseworker needs them to resolve it.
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
        summary: "CTS and SAM both hold emails for the holding, but some CTS keeper, correspondence or contact email is not among the SAM holders' emails. Letter case is ignored.");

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
        var sam = EmailAddresses.SamHolders(record);
        var unmatched = Unmatched(EmailAddresses.Cts(record), sam);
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
            values["ctsUnmatchedEmails"] = string.Join("; ", unmatched);
            values["samHolderEmails"] = string.Join("; ", sam);
        });
    }

    /// <summary>
    /// The whole decision for one record, exposed so that it can be tested and reconciled against
    /// a snapshot without going through the engine: the CTS emails no SAM holder has, or none when
    /// either side has no email at all.
    /// </summary>
    public static IReadOnlyList<string> UnmatchedCtsEmails(CtsSamRecord record) =>
        Unmatched(EmailAddresses.Cts(record), EmailAddresses.SamHolders(record));

    private static IReadOnlyList<string> Unmatched(IReadOnlyList<string> cts, IReadOnlyList<string> sam)
    {
        if (cts.Count == 0 || sam.Count == 0)
        {
            return [];
        }

        var held = sam.ToHashSet(EmailAddresses.Comparer);
        return [.. cts.Where(address => !held.Contains(address))];
    }

    private static void AddIfPresent(IDictionary<string, string> values, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            values[key] = value.Trim();
        }
    }
}
