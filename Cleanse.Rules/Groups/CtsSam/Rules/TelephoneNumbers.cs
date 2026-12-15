using System.Text;
using System.Text.RegularExpressions;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// How rule 9 reads telephone numbers: the real UK numbers in a value, in national form, so that
/// formatting never makes two numbers differ.
/// </summary>
/// <remarks>
/// Spaces, brackets, dashes and words are ignored, and a digit in another script counts as the digit
/// it is; <c>+44</c> and <c>0044</c> become <c>0</c>, and a
/// leading <c>0</c> the source dropped is put back. A value can hold several numbers: digit groups are
/// joined until they make a number, then the next number starts, so <c>01234 567890 07700 900000</c>
/// is two numbers and <c>01234 567890 ext 23</c> is one. A real number has 10 or 11 digits, starts
/// with <c>0</c> and then a digit other than <c>0</c>, and is not one digit repeated. Anything else,
/// such as <c>NONE</c>, <c>0</c>, a number too short or one with a digit too many, is ignored, as the
/// rule was agreed.
/// </remarks>
public static partial class TelephoneNumbers
{
    /// <summary>The longest run of digits that can still become a number: <c>0044</c> and ten more.</summary>
    private const int LongestRun = 14;

    /// <summary>The real numbers in one value, distinct, in the order they appear.</summary>
    public static IReadOnlyList<string> In(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var found = new List<string>();
        var run = new StringBuilder();
        foreach (Match group in DigitGroup().Matches(AsciiDigits(value)))
        {
            if (run.Length > 0)
            {
                var candidate = Normalise(run.ToString());
                if (IsNumber(candidate))
                {
                    found.Add(candidate);
                    run.Clear();
                }
                else if (run.Length + group.Length > LongestRun)
                {
                    run.Clear();
                }
            }

            run.Append(group.Value);
        }

        if (run.Length > 0 && Normalise(run.ToString()) is var last && IsNumber(last))
        {
            found.Add(last);
        }

        return [.. found.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>UK national form: <c>+44</c> and <c>0044</c> become <c>0</c>, and a dropped leading <c>0</c> is put back.</summary>
    internal static string Normalise(string digits)
    {
        if (digits.StartsWith("0044", StringComparison.Ordinal))
        {
            return "0" + digits[4..];
        }

        if (digits.Length == 13 && digits.StartsWith("440", StringComparison.Ordinal))
        {
            return "0" + digits[3..];
        }

        if (digits.Length == 12 && digits.StartsWith("44", StringComparison.Ordinal))
        {
            return "0" + digits[2..];
        }

        return digits.Length == 10 && digits[0] != '0' ? "0" + digits : digits;
    }

    internal static bool IsNumber(string digits) =>
        (digits.Length is 10 or 11)
        && digits[0] == '0'
        && digits[1] != '0'
        && digits.AsSpan(1).ContainsAnyExcept(digits[1]);

    /// <summary>
    /// The value with every decimal digit in ASCII, so that a digit typed in another script, such
    /// as a fullwidth <c>７</c>, reads as the digit it is rather than as a separator.
    /// </summary>
    private static string AsciiDigits(string value)
    {
        if (Ascii.IsValid(value))
        {
            return value;
        }

        var ascii = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            if (!rune.IsAscii && Rune.IsDigit(rune))
            {
                ascii.Append((char)('0' + (int)Rune.GetNumericValue(rune)));
            }
            else
            {
                ascii.Append(rune.ToString());
            }
        }

        return ascii.ToString();
    }

    [GeneratedRegex("[0-9]+")]
    private static partial Regex DigitGroup();
}
