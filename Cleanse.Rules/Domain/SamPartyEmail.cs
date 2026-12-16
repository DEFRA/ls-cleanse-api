namespace Cleanse.Rules.Domain;

/// <summary>
/// An email SAM holds for a party involved with a holding, as KRDS shapes it.
/// </summary>
/// <remarks>
/// <see cref="Role"/> is the KRDS party role, as on <see cref="SamPartyAddress"/>: <c>holder</c>,
/// <c>keeper</c> or <c>owner</c>. A party with several roles appears once for each, and a party with
/// several emails once for each email (<c>PartyContact</c>). KRDS has merged the emails from both
/// SAM extracts and lower-cased them. A snapshot from before <c>PartyContact</c> gives only the
/// first email of each party (<c>Party.Email</c>). A party with no email does not appear.
/// </remarks>
public sealed record SamPartyEmail(string SourcePartyId, string Role, string Email);
