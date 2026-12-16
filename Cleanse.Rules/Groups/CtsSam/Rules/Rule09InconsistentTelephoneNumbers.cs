using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// RULE 9, PRIORITY 9. CTS and SAM both hold landlines, or both hold mobiles, for the holding, but
/// not the same ones: some CTS number of that type is not among the SAM holders' numbers of it.
/// </summary>
/// <remarks>
/// Subordinate to rule 2 like the other comparison rules: it requires the CPH to exist on both sides.
/// <para>
/// CTS's numbers are the telephone and mobile fields of the keeper, location, correspondence and
/// contact blocks CtsOpenLocation shows; SAM's are every number of every party that holds the CPH
/// (<c>holder</c>). A number's type is what it looks like where that shows, otherwise the field it
/// is filed in (<see cref="TelephoneComparison.KindOf"/>): a <c>07</c> number in a CTS telephone
/// field is a mobile, and is found if SAM holds it, however SAM files it.
/// </para>
/// <para>
/// Landlines are compared only when both systems have one, and mobiles likewise; then every CTS
/// number of that type must be among SAM's, as rule 6 requires of emails. Values that are not real
/// numbers are ignored (<see cref="TelephoneNumbers"/>). A CPH with numbers on only one side, or
/// with no type in common, is not flagged: where CTS has a type the SAM holders lack entirely,
/// rule 11 flags it instead (<see cref="TelephoneComparison"/>).
/// </para>
/// <para>
/// Like rule 6, the finding carries the numbers: they are the discrepancy. It also says whether the
/// SAM holders hold any of the CTS numbers compared, so that the CPHs where they hold none can be
/// worked first.
/// </para>
/// </remarks>
public sealed class Rule09InconsistentTelephoneNumbers : ICleanseRule
{
    public static readonly RuleDescriptor Rule = new(
        ruleId: "9",
        ruleNumber: "9",
        name: "Inconsistent telephone numbers in CTS and Sam",
        errorCode: "09",
        errorDescription: "Inconsistent-telephone-numbers-in-CTS-and-Sam",
        summary: "CTS and SAM both hold landlines, or both hold mobiles, for the holding, but some CTS number of that type is not among the SAM holders' numbers of the same type. A 07 number is a mobile and a 01, 02 or 03 number a landline, wherever it is filed; any other number takes the type of its field.");

    public RuleDescriptor Descriptor => Rule;

    public int Priority => 9;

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
        var cts = TelephoneComparison.CtsNumbers(record);
        var sam = TelephoneComparison.SamHolderNumbers(record);
        var unmatched = Unmatched(cts, sam);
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

            TelephoneComparison.AddCtsFields(values, record);
            values["ctsUnmatchedNumbers"] = TelephoneComparison.Describe(unmatched);
            TelephoneComparison.AddSamHolderNumbers(values, sam);
            values["samHoldsSomeCtsNumbers"] = HoldsSome(cts, sam) ? "true" : "false";
        });
    }

    /// <summary>
    /// The whole decision for one record, exposed so that it can be tested and reconciled against
    /// a snapshot without going through the engine: the CTS numbers, in national form, that no SAM
    /// holder has under the same type. Empty when the rule is satisfied or has nothing to compare.
    /// </summary>
    public static IReadOnlyList<CtsTelephoneNumber> UnmatchedCtsNumbers(CtsSamRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Unmatched(TelephoneComparison.CtsNumbers(record), TelephoneComparison.SamHolderNumbers(record));
    }

    /// <summary>The CTS numbers of each type both systems have that the SAM holders do not hold.</summary>
    private static IReadOnlyList<CtsTelephoneNumber> Unmatched(
        Dictionary<TelephoneKind, List<CtsTelephoneNumber>> cts,
        Dictionary<TelephoneKind, SortedSet<string>> sam) =>
        [.. Compared(cts, sam).SelectMany(kind => cts[kind].Where(number => !sam[kind].Contains(number.Number)))];

    /// <summary>Whether the SAM holders hold any CTS number of a type both systems have.</summary>
    private static bool HoldsSome(
        Dictionary<TelephoneKind, List<CtsTelephoneNumber>> cts,
        Dictionary<TelephoneKind, SortedSet<string>> sam) =>
        Compared(cts, sam).Any(kind => cts[kind].Exists(number => sam[kind].Contains(number.Number)));

    private static IEnumerable<TelephoneKind> Compared(
        Dictionary<TelephoneKind, List<CtsTelephoneNumber>> cts,
        Dictionary<TelephoneKind, SortedSet<string>> sam) =>
        TelephoneComparison.Kinds.Where(kind => cts[kind].Count > 0 && sam[kind].Count > 0);
}
