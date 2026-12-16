using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// RULE 11, PRIORITY 10. CTS holds a landline, or a mobile, for the holding, but no SAM holder has
/// any number of that type.
/// </summary>
/// <remarks>
/// Subordinate to rule 2 like the other comparison rules: it requires the CPH to exist on both sides.
/// <para>
/// The other half of <see cref="Rule09InconsistentTelephoneNumbers"/>, reading the same numbers
/// (<see cref="TelephoneComparison"/>): landlines and mobiles are checked separately, and a type
/// CTS has is either missing in SAM (this rule), held differently (rule 9) or consistent. No type is
/// flagged by both rules, though a CPH can be flagged by each for a different type. Values that are
/// not real numbers are ignored on both sides, so a SAM holder whose only mobile is malformed has no
/// mobile. Owners' and keepers' numbers do not count, as the rule was agreed.
/// </para>
/// <para>
/// A number's type is what it looks like where that shows, otherwise the field it is filed in
/// (<see cref="TelephoneComparison.KindOf"/>), so a mobile CTS files as a landline is still a mobile.
/// Only a number that doesn't show its type, such as an <c>08</c> one, can be missing under the type
/// its CTS field gives it while SAM holds it under the other. The finding says so
/// (<c>samHoldsAsOtherType</c>), because only fixing one system's filing can clear it.
/// </para>
/// <para>
/// Like rule 9, the finding carries the numbers.
/// </para>
/// </remarks>
public sealed class Rule11TelephoneNumberMissingInSam : ICleanseRule
{
    public static readonly RuleDescriptor Rule = new(
        ruleId: "11",
        ruleNumber: "11",
        name: "Telephone number in CTS, missing in Sam",
        errorCode: "11",
        errorDescription: "Telephone-number-in-CTS-missing-in-Sam",
        summary: "CTS holds a landline, or a mobile, for the holding, but no SAM holder has any number of that type. A 07 number is a mobile and a 01, 02 or 03 number a landline, wherever it is filed; any other number takes the type of its field.");

    public RuleDescriptor Descriptor => Rule;

    public int Priority => 10;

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
        var sam = TelephoneComparison.SamHolderNumbers(record);
        var missing = Missing(TelephoneComparison.CtsNumbers(record), sam);
        if (missing.Count == 0)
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
            values["ctsMissingNumbers"] = TelephoneComparison.Describe(missing);
            values["samMissingTypes"] = string.Join(", ", missing.Select(number => number.Kind).Distinct().Select(TelephoneComparison.Name));
            TelephoneComparison.AddSamHolderNumbers(values, sam);

            var asOtherType = missing
                .Where(number => sam[TelephoneComparison.Other(number.Kind)].Contains(number.Number))
                .Select(number => $"{number.Number} ({TelephoneComparison.Name(TelephoneComparison.Other(number.Kind))})")
                .ToList();
            if (asOtherType.Count > 0)
            {
                values["samHoldsAsOtherType"] = string.Join("; ", asOtherType);
            }
        });
    }

    /// <summary>
    /// The whole decision for one record, exposed so that it can be tested and reconciled against
    /// a snapshot without going through the engine: every CTS number, in national form, of each type
    /// the SAM holders have no number of. Empty when the rule is satisfied.
    /// </summary>
    public static IReadOnlyList<CtsTelephoneNumber> MissingCtsNumbers(CtsSamRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Missing(TelephoneComparison.CtsNumbers(record), TelephoneComparison.SamHolderNumbers(record));
    }

    private static IReadOnlyList<CtsTelephoneNumber> Missing(
        Dictionary<TelephoneKind, List<CtsTelephoneNumber>> cts,
        Dictionary<TelephoneKind, SortedSet<string>> sam) =>
        [.. TelephoneComparison.Kinds
            .Where(kind => cts[kind].Count > 0 && sam[kind].Count == 0)
            .SelectMany(kind => cts[kind])];
}
