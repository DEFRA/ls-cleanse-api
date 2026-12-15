using System.Text.RegularExpressions;
using Cleanse.Rules.Domain;

namespace Cleanse.Rules.Groups.CtsSam.Rules;

/// <summary>
/// How emails are compared across CTS and SAM, for rules 6 and 12: the CTS keeper, correspondence
/// and contact emails against every email of every SAM holder of the holding.
/// </summary>
/// <remarks>
/// A field can hold several addresses (<c>a@x.com; b@y.com</c>), so each address in it is taken on
/// its own. A value with no recognisable address in it still counts as an email, as rule 4 counts
/// it, and is kept whole: it can only match an identical value. Letter case is ignored; nothing
/// else is repaired, so a mistyped address is a different address.
/// </remarks>
public static partial class EmailAddresses
{
    public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>The addresses in one value, distinct ignoring case, in the order they appear.</summary>
    public static IReadOnlyList<string> In(string? value)
    {
        var cleaned = value?.Trim().Trim('\'').Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            return [];
        }

        var found = Address().Matches(cleaned).Select(match => match.Value).Distinct(Comparer).ToList();
        return found.Count > 0 ? found : [cleaned];
    }

    /// <summary>The CTS keeper's, correspondence and contact emails; not the location's own.</summary>
    public static IReadOnlyList<string> Cts(CtsSamRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return [.. new[] { record.CtsKeeperEmailAddress, record.CtsCorrespondenceEmailAddress, record.CtsContactEmailAddress }
            .SelectMany(In)
            .Distinct(Comparer)];
    }

    /// <summary>Every email of every SAM party that holds the CPH (<c>holder</c>).</summary>
    public static IReadOnlyList<string> SamHolders(CtsSamRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return [.. record.SamPartyEmails
            .Where(email => string.Equals(email.Role, SamPartyAddress.HolderRole, StringComparison.OrdinalIgnoreCase))
            .SelectMany(email => In(email.Email))
            .Distinct(Comparer)];
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+'-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+")]
    private static partial Regex Address();
}
