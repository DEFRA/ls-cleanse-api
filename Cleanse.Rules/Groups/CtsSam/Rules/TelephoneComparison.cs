using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// A CTS telephone number in national form, with the CtsOpenLocation field it is in and the type it
/// is compared as (<see cref="TelephoneComparison.KindOf"/>).
/// </summary>
public sealed record CtsTelephoneNumber(string Field, TelephoneKind Kind, string Number);

/// <summary>
/// The numbers rules 9 and 11 compare, gathered in one place so that the two rules cannot read them
/// differently: CTS's eight telephone and mobile fields, and every number of every SAM holder, each
/// typed by <see cref="KindOf"/>. Per type, rule 11 flags a type the SAM holders lack entirely and
/// rule 9 numbers they hold differently, so no type is flagged by both.
/// </summary>
internal static class TelephoneComparison
{
    public static readonly TelephoneKind[] Kinds = [TelephoneKind.Landline, TelephoneKind.Mobile];

    /// <summary>
    /// A number's type, as the rules compare it: a <c>07</c> number is a mobile and a <c>01</c>,
    /// <c>02</c> or <c>03</c> number a landline, wherever it is filed; any other number, such as an
    /// <c>08</c> one, takes the type it is filed as. CTS files thousands of mobiles in its telephone
    /// fields, while SAM files almost every number by what it looks like.
    /// </summary>
    public static TelephoneKind KindOf(string number, TelephoneKind filedAs)
    {
        ArgumentNullException.ThrowIfNull(number);
        return number.Length < 2 || number[0] != '0'
            ? filedAs
            : number[1] switch
            {
                '7' => TelephoneKind.Mobile,
                '1' or '2' or '3' => TelephoneKind.Landline,
                _ => filedAs
            };
    }

    public static IEnumerable<(string Field, string? Value, TelephoneKind Kind)> CtsFields(CtsSamRecord record)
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

    /// <summary>Each type's distinct CTS numbers, in field order, each credited to the first field it is in.</summary>
    public static Dictionary<TelephoneKind, List<CtsTelephoneNumber>> CtsNumbers(CtsSamRecord record)
    {
        var numbers = Kinds.ToDictionary(kind => kind, _ => new List<CtsTelephoneNumber>());
        foreach (var (field, value, filedAs) in CtsFields(record))
        {
            foreach (var number in TelephoneNumbers.In(value))
            {
                var kind = KindOf(number, filedAs);
                if (!numbers[kind].Exists(known => known.Number == number))
                {
                    numbers[kind].Add(new CtsTelephoneNumber(field, kind, number));
                }
            }
        }

        return numbers;
    }

    /// <summary>Each type's numbers across every SAM holder of the holding, in order.</summary>
    public static Dictionary<TelephoneKind, SortedSet<string>> SamHolderNumbers(CtsSamRecord record)
    {
        var numbers = Kinds.ToDictionary(kind => kind, _ => new SortedSet<string>(StringComparer.Ordinal));
        foreach (var telephone in record.SamPartyTelephones)
        {
            if (string.Equals(telephone.Role, SamPartyAddress.HolderRole, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var number in TelephoneNumbers.In(telephone.Number))
                {
                    numbers[KindOf(number, telephone.Kind)].Add(number);
                }
            }
        }

        return numbers;
    }

    /// <summary>The CTS number fields that have a value, as issue evidence.</summary>
    public static void AddCtsFields(IDictionary<string, string> values, CtsSamRecord record)
    {
        foreach (var (field, value, _) in CtsFields(record))
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                values[$"cts{field}"] = value.Trim();
            }
        }
    }

    /// <summary>The SAM holders' numbers of each type that they have, as issue evidence.</summary>
    public static void AddSamHolderNumbers(IDictionary<string, string> values, Dictionary<TelephoneKind, SortedSet<string>> sam)
    {
        if (sam[TelephoneKind.Landline].Count > 0)
        {
            values["samHolderLandlines"] = string.Join("; ", sam[TelephoneKind.Landline]);
        }

        if (sam[TelephoneKind.Mobile].Count > 0)
        {
            values["samHolderMobiles"] = string.Join("; ", sam[TelephoneKind.Mobile]);
        }
    }

    /// <summary>Numbers as evidence: <c>KeeperTelNumber: 01525716666; ...</c>.</summary>
    public static string Describe(IEnumerable<CtsTelephoneNumber> numbers) =>
        string.Join("; ", numbers.Select(number => $"{number.Field}: {number.Number}"));

    public static string Name(TelephoneKind kind) => kind == TelephoneKind.Landline ? "landline" : "mobile";

    public static TelephoneKind Other(TelephoneKind kind) =>
        kind == TelephoneKind.Landline ? TelephoneKind.Mobile : TelephoneKind.Landline;
}
