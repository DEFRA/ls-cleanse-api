namespace Cleanse.Rules.Domain;

/// <summary>
/// One CTS open location joined to its SAM holding, if SAM has one.
/// </summary>
/// <remarks>
/// This is the unit of work for the CTS primary pass: the adapter produces it, and every rule in
/// the pass sees exactly this and nothing else. The SAM side is nullable because its absence is
/// itself what rule 2 detects.
/// </remarks>
public sealed record CtsSamRecord
{
    public required string CtsLocationNumber { get; init; }

    public required Cph Cph { get; init; }

    public string? CtsPremisesType { get; init; }

    public string? CtsCountyName { get; init; }

    public string? CtsKeeperSurname { get; init; }

    public string? CtsKeeperPostCode { get; init; }

    /// <summary>The CTS location's name line (<c>LocationAddressName</c>). Upper case in the source.</summary>
    public string? CtsLocationName { get; init; }

    /// <summary>
    /// The second line of the CTS location address. CTS often files the holding name here when
    /// the name line is a trading name, a care-of line or a building.
    /// </summary>
    public string? CtsLocationAddress2 { get; init; }

    /// <summary>
    /// The whole CTS location address group. <see cref="CtsLocationName"/> and
    /// <see cref="CtsLocationAddress2"/> are its first two lines, kept as they are for rule 3.
    /// </summary>
    public CtsAddress? CtsLocationAddress { get; init; }

    /// <summary>
    /// The CTS correspondence address group: where CTS sends mail when that is not the location.
    /// Null for three records in four, which is when the location address is the correspondence
    /// address.
    /// </summary>
    public CtsAddress? CtsCorrespondenceAddress { get; init; }

    /// <summary>The postcode of the CTS contact group, the rarest of the four.</summary>
    public string? CtsContactPostCode { get; init; }

    /// <summary>
    /// The email of the CTS keeper party (<c>KeeperEmailAddress</c>). CtsOpenLocation shows one
    /// keeper, the latest, so a co-keeper's email is not here.
    /// </summary>
    public string? CtsKeeperEmailAddress { get; init; }

    /// <summary>The email of the CTS correspondence party (<c>CorrespondenceEmailAddress</c>).</summary>
    public string? CtsCorrespondenceEmailAddress { get; init; }

    /// <summary>The email of the CTS other-contact party (<c>ContactEmailAddress</c>).</summary>
    public string? CtsContactEmailAddress { get; init; }

    /// <summary>
    /// The CTS location's own email (<c>LocationEmailAddress</c>), from CT_LOCATIONS rather than
    /// from any party.
    /// </summary>
    public string? CtsLocationEmailAddress { get; init; }

    /// <summary>The CTS keeper party's telephone number (<c>KeeperTelNumber</c>).</summary>
    public string? CtsKeeperTelNumber { get; init; }

    /// <summary>The CTS keeper party's mobile number (<c>KeeperMobileNumber</c>).</summary>
    public string? CtsKeeperMobileNumber { get; init; }

    /// <summary>The CTS location's own telephone number (<c>LocationTelNumber</c>), from CT_LOCATIONS.</summary>
    public string? CtsLocationTelNumber { get; init; }

    /// <summary>The CTS location's own mobile number (<c>LocationMobileNumber</c>), from CT_LOCATIONS.</summary>
    public string? CtsLocationMobileNumber { get; init; }

    /// <summary>The CTS correspondence party's telephone number (<c>CorrespondenceTelNumber</c>).</summary>
    public string? CtsCorrespondenceTelNumber { get; init; }

    /// <summary>The CTS correspondence party's mobile number (<c>CorrespondenceMobileNumber</c>).</summary>
    public string? CtsCorrespondenceMobileNumber { get; init; }

    /// <summary>The CTS other-contact party's telephone number (<c>ContactTelNumber</c>).</summary>
    public string? CtsContactTelNumber { get; init; }

    /// <summary>The CTS other-contact party's mobile number (<c>ContactMobileNumber</c>).</summary>
    public string? CtsContactMobileNumber { get; init; }

    /// <summary>Null when SAM holds no holding for this CPH.</summary>
    public string? SamHoldingId { get; init; }

    public string? SamFeatureName { get; init; }

    /// <summary>
    /// SAM's address building name (<c>PaonDescription</c>), as distinct from the holding's
    /// <see cref="SamFeatureName"/>. Null when SAM records none.
    /// </summary>
    public string? SamAddressName { get; init; }

    public string? SamStreet { get; init; }

    public string? SamTown { get; init; }

    public string? SamLocality { get; init; }

    /// <summary>The postcode of SAM's holding (feature) address. Null for one holding in forty.</summary>
    public string? SamHoldingPostcode { get; init; }

    /// <summary>
    /// The contact addresses of every party SAM involves with the holding, one entry per party
    /// and role. Empty when SAM holds no holding, or no parties for it.
    /// </summary>
    public IReadOnlyList<SamPartyAddress> SamPartyAddresses { get; init; } = [];

    /// <summary>
    /// The email of every party involved with the holding that has one, one entry per party and
    /// role. Empty when SAM holds no holding, or no email for any of its parties.
    /// </summary>
    public IReadOnlyList<SamPartyEmail> SamPartyEmails { get; init; } = [];

    /// <summary>
    /// The telephone and mobile numbers of every party involved with the holding that has one, one
    /// entry per party, role and number. Empty when SAM holds no holding, or no number for any of
    /// its parties.
    /// </summary>
    public IReadOnlyList<SamPartyTelephone> SamPartyTelephones { get; init; } = [];

    /// <summary>The distinct animal species codes SAM records against the holding.</summary>
    public IReadOnlySet<string> SamSpeciesCodes { get; init; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
