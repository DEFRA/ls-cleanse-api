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
/// (<c>holder</c>). The field a number is filed in decides its type, as the rule was agreed: a
/// number in a CTS telephone field is a landline even when it looks like a mobile, so it is not
/// found if SAM files it as a mobile.
/// </para>
/// <para>
/// Landlines are compared only when both systems have one, and mobiles likewise; then every CTS
/// number of that type must be among SAM's, as rule 6 requires of emails. Values that are not real
/// numbers are ignored (<see cref="TelephoneNumbers"/>). A CPH with numbers on only one side, or
/// with no type in common, is not flagged.
/// </para>
/// <para>
/// Like rule 6, the finding carries the numbers: they are the discrepancy.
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
        summary: "CTS and SAM both hold landlines, or both hold mobiles, for the holding, but some CTS number of that type is not among the SAM holders' numbers of the same type. The field a number is filed in decides its type.");

    private static readonly TelephoneKind[] Kinds = [TelephoneKind.Landline, TelephoneKind.Mobile];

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
        var sam = SamHolderNumbers(record);
        var unmatched = Unmatched(CtsNumbers(record), sam);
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

            foreach (var (field, value, _) in CtsFields(record))
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    values[$"cts{field}"] = value.Trim();
                }
            }

            values["ctsUnmatchedNumbers"] = string.Join("; ", unmatched.Select(number => $"{number.Field}: {number.Number}"));

            if (sam[TelephoneKind.Landline].Count > 0)
            {
                values["samHolderLandlines"] = string.Join("; ", sam[TelephoneKind.Landline]);
            }

            if (sam[TelephoneKind.Mobile].Count > 0)
            {
                values["samHolderMobiles"] = string.Join("; ", sam[TelephoneKind.Mobile]);
            }
        });
    }

    /// <summary>
    /// The whole decision for one record, exposed so that it can be tested and reconciled against
    /// a snapshot without going through the engine: the CTS numbers, in national form, that no SAM
    /// holder has under the same type. Empty when the rule is satisfied or has nothing to compare.
    /// </summary>
    public static IReadOnlyList<UnmatchedNumber> UnmatchedCtsNumbers(CtsSamRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Unmatched(CtsNumbers(record), SamHolderNumbers(record));
    }

    /// <summary>A CTS number SAM does not hold, with the CtsOpenLocation field it is in.</summary>
    public sealed record UnmatchedNumber(string Field, TelephoneKind Kind, string Number);

    private static IEnumerable<(string Field, string? Value, TelephoneKind Kind)> CtsFields(CtsSamRecord record)
    {
        yield return ("KeeperTelNumber", record.CtsKeeperTelNumber, TelephoneKind.Landline);
        yield return ("KeeperMobileNumber", record.CtsKeeperMobileNumber, TelephoneKind.Mobile);
        yield return ("LocationTelNumber", record.CtsLocationTelNumber, TelephoneKind.Landline);
        yield return ("LocationMobileNumber", record.CtsLocationMobileNumber, TelephoneKind.Mobile);
        yield return ("CorrespondenceTelNumber", record.CtsCorrespondenceTelNumber, TelephoneKind.Landline);
        yield return ("CorrespondenceMobileNumber", record.CtsCorrespondenceMobileNumber, TelephoneKind.Mobile);
        yield return ("ContactTelNumber", record.CtsContactTelNumber, TelephoneKind.Landline);
        yield return ("ContactMobileNumber", record.CtsContactMobileNumber, TelephoneKind.Mobile);
    }

    /// <summary>Each type's distinct CTS numbers, in field order, with the first field each is in.</summary>
    private static Dictionary<TelephoneKind, List<(string Field, string Number)>> CtsNumbers(CtsSamRecord record)
    {
        var numbers = Kinds.ToDictionary(kind => kind, _ => new List<(string Field, string Number)>());
        foreach (var (field, value, kind) in CtsFields(record))
        {
            foreach (var number in TelephoneNumbers.In(value))
            {
                if (!numbers[kind].Exists(known => known.Number == number))
                {
                    numbers[kind].Add((field, number));
                }
            }
        }

        return numbers;
    }

    private static Dictionary<TelephoneKind, SortedSet<string>> SamHolderNumbers(CtsSamRecord record)
    {
        var numbers = Kinds.ToDictionary(kind => kind, _ => new SortedSet<string>(StringComparer.Ordinal));
        foreach (var telephone in record.SamPartyTelephones)
        {
            if (string.Equals(telephone.Role, SamPartyAddress.HolderRole, StringComparison.OrdinalIgnoreCase))
            {
                numbers[telephone.Kind].UnionWith(TelephoneNumbers.In(telephone.Number));
            }
        }

        return numbers;
    }

    private static IReadOnlyList<UnmatchedNumber> Unmatched(
        Dictionary<TelephoneKind, List<(string Field, string Number)>> cts,
        Dictionary<TelephoneKind, SortedSet<string>> sam)
    {
        var unmatched = new List<UnmatchedNumber>();
        foreach (var kind in Kinds)
        {
            if (cts[kind].Count == 0 || sam[kind].Count == 0)
            {
                continue;
            }

            unmatched.AddRange(cts[kind]
                .Where(number => !sam[kind].Contains(number.Number))
                .Select(number => new UnmatchedNumber(number.Field, kind, number.Number)));
        }

        return unmatched;
    }
}
