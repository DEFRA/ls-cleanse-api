namespace Cleanse.Rules.Domain;

/// <summary>
/// A telephone or mobile number SAM holds for a party involved with a holding, as KRDS shapes it.
/// </summary>
/// <remarks>
/// <see cref="Role"/> is the KRDS party role, as on <see cref="SamPartyAddress"/>. <see cref="Kind"/>
/// is how SAM files the number: <c>TELEPHONE_NUMBER</c> is a landline and <c>MOBILE_NUMBER</c> a
/// mobile. A party appears once for each role and number (<c>PartyContact</c>), and the number is as
/// SAM holds it, formatting and all. A snapshot from before <c>PartyContact</c> gives only the first
/// number of each kind (<c>Party.Telephone</c>, <c>Party.Mobile</c>), which are set exactly when the
/// party has a number of that kind.
/// </remarks>
public sealed record SamPartyTelephone(string SourcePartyId, string Role, string Number, TelephoneKind Kind);
