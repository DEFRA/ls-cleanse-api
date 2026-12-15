namespace Cleanse.Rules.Domain;

/// <summary>
/// A telephone or mobile number SAM holds for a party involved with a holding, as KRDS shapes it.
/// </summary>
/// <remarks>
/// <see cref="Role"/> is the KRDS party role, as on <see cref="SamPartyAddress"/>. The number is
/// the first of the party's telephone numbers (<c>Party.Telephone</c>) or of its mobile numbers
/// (<c>Party.Mobile</c>), so a party has at most two. Each is set exactly when the party has a
/// number of that kind, and both are in every snapshot.
/// </remarks>
public sealed record SamPartyTelephone(string SourcePartyId, string Role, string Number);
