namespace Cleanse.Rules.Domain;

/// <summary>How a system files a telephone number: as a landline or as a mobile.</summary>
/// <remarks>
/// The filing decides, not the number: rule 9 compares a number filed as a landline only with
/// numbers filed as landlines, even where it looks like a mobile.
/// </remarks>
public enum TelephoneKind
{
    Landline,
    Mobile
}
