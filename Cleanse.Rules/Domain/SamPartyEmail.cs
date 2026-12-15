namespace Cleanse.Rules.Domain;

/// <summary>
/// The email SAM holds for a party involved with a holding, as KRDS shapes it.
/// </summary>
/// <remarks>
/// <see cref="Role"/> is the KRDS party role, as on <see cref="SamPartyAddress"/>: <c>holder</c>,
/// <c>keeper</c> or <c>owner</c>. A party with several roles appears once for each. The address is
/// the first of the party's addresses, which KRDS has merged from both SAM extracts and
/// lower-cased; a party with none does not appear.
/// </remarks>
public sealed record SamPartyEmail(string SourcePartyId, string Role, string Email);
