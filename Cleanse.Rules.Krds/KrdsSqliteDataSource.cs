using System.Runtime.CompilerServices;
using Cleanse.Rules.Abstractions;
using Cleanse.Rules.Domain;
using Cleanse.Rules.Krds.Snapshots;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cleanse.Rules.Krds;

/// <summary>
/// Reads CTS open locations and their SAM holdings from a KRDS SQLite snapshot.
/// </summary>
/// <remarks>
/// One query does the whole primary pass. The SAM holding is a left join so that its absence —
/// which is what rule 2 detects — arrives as a null rather than a missing row, and the species
/// codes, party addresses, emails and telephone numbers come from correlated subqueries rather than
/// a second round trip per record, so the pass costs one scan instead of one query per holding.
/// </remarks>
internal sealed class KrdsSqliteDataSource : ICtsSamDataSource
{
    /// <summary>
    /// Restricts the pass to real CPHs. CTS files slaughterhouses in the same dataset under a
    /// bare number, so this pattern is also the slaughterhouse exclusion.
    /// </summary>
    internal const string CphPattern = "[0-9][0-9]/[0-9][0-9][0-9]/[0-9][0-9][0-9][0-9]";

    /// <summary>Separate the parties of a holding, and the fields of a party, in the packed column.</summary>
    private const char PartySeparator = '\u001e';
    private const char FieldSeparator = '\u001f';

    private const string CountSql = $"""
        SELECT COUNT(*) FROM CtsOpenLocation WHERE Cph GLOB '{CphPattern}'
        """;

    private const string HasPartyContactSql = """
        SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'PartyContact'
        """;

    /// <summary>
    /// Every email of every party with a role on the holding. The unary plus keeps SQLite from
    /// driving the subquery from the (Type, Value) index, which scans every email in SAM for each
    /// CTS location; this way it looks the party's emails up by its key.
    /// </summary>
    private const string PartyContactEmailsSql = """
        (SELECT GROUP_CONCAT(email, char(30))
                  FROM (SELECT DISTINCT COALESCE(p.SourcePartyId, p.Id) || char(31) || pr.Role || char(31)
                                        || pc.Value AS email
                          FROM PartyRole pr
                          JOIN Party p ON p.Id = pr.PartyId
                          JOIN PartyContact pc ON pc.PartyId = p.Id AND +pc.Type = 'email'
                         WHERE pr.HoldingId = h.Id))
        """;

    /// <summary>The first email of each party, for snapshots that predate <c>PartyContact</c>.</summary>
    private const string FirstEmailSql = """
        (SELECT GROUP_CONCAT(email, char(30))
                  FROM (SELECT DISTINCT COALESCE(p.SourcePartyId, p.Id) || char(31) || pr.Role || char(31)
                                        || p.Email AS email
                          FROM PartyRole pr
                          JOIN Party p ON p.Id = pr.PartyId
                         WHERE pr.HoldingId = h.Id
                           AND p.Email IS NOT NULL))
        """;

    /// <summary>
    /// Every telephone and mobile number of every party with a role on the holding, with the type
    /// SAM files it under. The unary plus is there for the same reason as in the email query.
    /// </summary>
    private const string PartyContactTelephonesSql = """
        (SELECT GROUP_CONCAT(phone, char(30))
                  FROM (SELECT DISTINCT COALESCE(p.SourcePartyId, p.Id) || char(31) || pr.Role || char(31)
                                        || pc.Type || char(31) || pc.Value AS phone
                          FROM PartyRole pr
                          JOIN Party p ON p.Id = pr.PartyId
                          JOIN PartyContact pc ON pc.PartyId = p.Id AND +pc.Type IN ('telephone', 'mobile')
                         WHERE pr.HoldingId = h.Id))
        """;

    /// <summary>The first number of each type per party, for snapshots that predate <c>PartyContact</c>.</summary>
    private const string FirstTelephonesSql = """
        (SELECT GROUP_CONCAT(phone, char(30))
                  FROM (SELECT COALESCE(p.SourcePartyId, p.Id) || char(31) || pr.Role || char(31)
                               || 'telephone' || char(31) || p.Telephone AS phone
                          FROM PartyRole pr
                          JOIN Party p ON p.Id = pr.PartyId
                         WHERE pr.HoldingId = h.Id
                           AND p.Telephone IS NOT NULL
                        UNION
                        SELECT COALESCE(p.SourcePartyId, p.Id) || char(31) || pr.Role || char(31)
                               || 'mobile' || char(31) || p.Mobile
                          FROM PartyRole pr
                          JOIN Party p ON p.Id = pr.PartyId
                         WHERE pr.HoldingId = h.Id
                           AND p.Mobile IS NOT NULL))
        """;

    private const string StreamSqlTemplate = $"""
        SELECT c.LocationNumber,
               c.Cph,
               c.PremisesType,
               c.CountyName,
               c.KeeperSurname,
               c.KeeperPostCode,
               h.Id,
               h.FeatureName,
               (SELECT GROUP_CONCAT(DISTINCT p.AnimalSpeciesCode)
                  FROM HoldingAnimalProfile p
                 WHERE p.HoldingId = h.Id),
               c.LocationAddressName,
               c.LocationAddress2,
               h.PaonDescription,
               h.Street,
               h.Town,
               h.Locality,
               h.Postcode,
               c.LocationAddress3,
               c.LocationAddress4,
               c.LocationAddress5,
               c.LocationPostCode,
               c.CorrespondenceAddressName,
               c.CorrespondenceAddress2,
               c.CorrespondenceAddress3,
               c.CorrespondenceAddress4,
               c.CorrespondenceAddress5,
               c.CorrespondencePostCode,
               c.ContactPostCode,
               (SELECT GROUP_CONCAT(party, char(30))
                  FROM (SELECT DISTINCT COALESCE(p.SourcePartyId, p.Id) || char(31) || pr.Role || char(31)
                                        || COALESCE(p.AddressLine1, '') || char(31) || COALESCE(p.AddressStreet, '') || char(31)
                                        || COALESCE(p.AddressLocality, '') || char(31) || COALESCE(p.AddressTown, '') || char(31)
                                        || COALESCE(p.AddressPostcode, '') AS party
                          FROM PartyRole pr
                          JOIN Party p ON p.Id = pr.PartyId
                         WHERE pr.HoldingId = h.Id)),
               c.KeeperEmailAddress,
               c.CorrespondenceEmailAddress,
               c.ContactEmailAddress,
               c.LocationEmailAddress,
               /*sam-emails*/,
               c.KeeperTelNumber,
               c.KeeperMobileNumber,
               c.LocationTelNumber,
               c.LocationMobileNumber,
               c.CorrespondenceTelNumber,
               c.CorrespondenceMobileNumber,
               c.ContactTelNumber,
               c.ContactMobileNumber,
               /*sam-telephones*/
          FROM CtsOpenLocation c
          LEFT JOIN Holding h ON h.Cph = c.Cph
         WHERE c.Cph GLOB '{CphPattern}'
         ORDER BY c.LocationNumber
        """;

    private readonly KrdsSnapshot _snapshot;
    private readonly string _connectionString;
    private readonly ILogger _logger;

    public KrdsSqliteDataSource(KrdsSnapshot snapshot, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;
        _logger = logger ?? NullLogger.Instance;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = snapshot.FilePath,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public async Task<int> CountRecordsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = CountSql;

        var value = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(value ?? 0);
    }

    public async IAsyncEnumerable<CtsSamRecord> StreamRecordsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = await StreamSqlAsync(connection, cancellationToken);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var raw = reader.GetString(1);
            if (!Cph.TryParse(raw, out var cph))
            {
                // The GLOB already excluded these; belt and braces against a schema change.
                continue;
            }

            yield return new CtsSamRecord
            {
                CtsLocationNumber = reader.GetString(0),
                Cph = cph,
                CtsPremisesType = Text(reader, 2),
                CtsCountyName = Text(reader, 3),
                CtsKeeperSurname = Text(reader, 4),
                CtsKeeperPostCode = Text(reader, 5),
                SamHoldingId = Text(reader, 6),
                SamFeatureName = Text(reader, 7),
                SamSpeciesCodes = SpeciesCodes(Text(reader, 8)),
                CtsLocationName = Text(reader, 9),
                CtsLocationAddress2 = Text(reader, 10),
                SamAddressName = Text(reader, 11),
                SamStreet = Text(reader, 12),
                SamTown = Text(reader, 13),
                SamLocality = Text(reader, 14),
                SamHoldingPostcode = Text(reader, 15),
                CtsLocationAddress = CtsAddress.FromLines(
                    Text(reader, 9), Text(reader, 10), Text(reader, 16), Text(reader, 17), Text(reader, 18), Text(reader, 19)),
                CtsCorrespondenceAddress = CtsAddress.FromLines(
                    Text(reader, 20), Text(reader, 21), Text(reader, 22), Text(reader, 23), Text(reader, 24), Text(reader, 25)),
                CtsContactPostCode = Text(reader, 26),
                SamPartyAddresses = PartyAddresses(reader.IsDBNull(27) ? null : reader.GetString(27)),
                CtsKeeperEmailAddress = Text(reader, 28),
                CtsCorrespondenceEmailAddress = Text(reader, 29),
                CtsContactEmailAddress = Text(reader, 30),
                CtsLocationEmailAddress = Text(reader, 31),
                SamPartyEmails = PartyEmails(reader.IsDBNull(32) ? null : reader.GetString(32)),
                CtsKeeperTelNumber = Text(reader, 33),
                CtsKeeperMobileNumber = Text(reader, 34),
                CtsLocationTelNumber = Text(reader, 35),
                CtsLocationMobileNumber = Text(reader, 36),
                CtsCorrespondenceTelNumber = Text(reader, 37),
                CtsCorrespondenceMobileNumber = Text(reader, 38),
                CtsContactTelNumber = Text(reader, 39),
                CtsContactMobileNumber = Text(reader, 40),
                SamPartyTelephones = PartyTelephones(reader.IsDBNull(41) ? null : reader.GetString(41))
            };
        }
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearPool(new SqliteConnection(_connectionString));
        return _snapshot.DisposeAsync();
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>
    /// The primary query, reading every SAM email and telephone number from <c>PartyContact</c>
    /// where the snapshot has it. Snapshots from before Data Bridge 0.502.0 do not, and fall back to
    /// <c>Party.Email</c>, <c>Party.Telephone</c> and <c>Party.Mobile</c>, the first of each party's
    /// values: enough for rules 4, 5 and 12, which ask whether a party has one, but rules 6 and 9
    /// then see only one of a party's values and overstate.
    /// </summary>
    private async Task<string> StreamSqlAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = HasPartyContactSql;
        var hasPartyContact = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken) ?? 0) > 0;

        if (!hasPartyContact)
        {
            _logger.LogWarning(
                "KRDS snapshot {Snapshot} has no PartyContact table, so only the first email, telephone and mobile of each SAM party are read. Rules 6 and 9 will flag CPHs whose CTS value is a party's second.",
                _snapshot.Description);
        }

        return StreamSqlTemplate
            .Replace("/*sam-emails*/", hasPartyContact ? PartyContactEmailsSql : FirstEmailSql, StringComparison.Ordinal)
            .Replace("/*sam-telephones*/", hasPartyContact ? PartyContactTelephonesSql : FirstTelephonesSql, StringComparison.Ordinal);
    }

    /// <summary>
    /// Trims, and strips the literal quote characters the upstream export wraps some values in.
    /// </summary>
    private static string? Text(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Clean(reader.GetString(ordinal));

    private static string? Clean(string value)
    {
        var cleaned = value.Trim().Trim('\'').Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>
    /// Unpacks the party column: one party per record separator, fields in query order. Sorted
    /// here because SQLite promises no order inside an aggregate.
    /// </summary>
    private static IReadOnlyList<SamPartyAddress> PartyAddresses(string? packed)
    {
        if (string.IsNullOrEmpty(packed))
        {
            return [];
        }

        var parties = new List<SamPartyAddress>();
        foreach (var entry in packed.Split(PartySeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = entry.Split(FieldSeparator);
            if (fields.Length != 7 || Clean(fields[0]) is not { } partyId || Clean(fields[1]) is not { } role)
            {
                // Not something this adapter wrote; belt and braces against a schema change.
                continue;
            }

            parties.Add(new SamPartyAddress(
                partyId,
                role,
                Clean(fields[2]),
                Clean(fields[3]),
                Clean(fields[4]),
                Clean(fields[5]),
                Clean(fields[6])));
        }

        return [.. parties
            .OrderBy(party => party.SourcePartyId, StringComparer.Ordinal)
            .ThenBy(party => party.Role, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Unpacks the email column: one party, role and address per record separator. Sorted here for
    /// the same reason as the party addresses.
    /// </summary>
    /// <remarks>
    /// The addresses are every <c>PartyContact</c> email, or <c>Party.Email</c> on an older
    /// snapshot (see <see cref="StreamSqlAsync"/>). A party has a <c>Party.Email</c> exactly when
    /// it has a <c>PartyContact</c> email, so rule 4's answer is the same either way.
    /// </remarks>
    private static IReadOnlyList<SamPartyEmail> PartyEmails(string? packed) =>
        [.. Entries(packed, 3)
            .Select(fields => new SamPartyEmail(fields[0], fields[1], fields[2]))
            .Distinct()
            .OrderBy(email => email.SourcePartyId, StringComparer.Ordinal)
            .ThenBy(email => email.Role, StringComparer.Ordinal)
            .ThenBy(email => email.Email, StringComparer.Ordinal)];

    /// <summary>
    /// Unpacks the telephone column the same way, with the type SAM files each number under. A
    /// party has a <c>Party.Telephone</c> or <c>Party.Mobile</c> exactly when it has a
    /// <c>PartyContact</c> number of that type, so rule 5's answer is the same on any snapshot.
    /// </summary>
    private static IReadOnlyList<SamPartyTelephone> PartyTelephones(string? packed) =>
        [.. Entries(packed, 4)
            .Select(fields => KindOf(fields[2]) is { } kind ? new SamPartyTelephone(fields[0], fields[1], fields[3], kind) : null)
            .OfType<SamPartyTelephone>()
            .Distinct()
            .OrderBy(telephone => telephone.SourcePartyId, StringComparer.Ordinal)
            .ThenBy(telephone => telephone.Role, StringComparer.Ordinal)
            .ThenBy(telephone => telephone.Kind)
            .ThenBy(telephone => telephone.Number, StringComparer.Ordinal)];

    private static TelephoneKind? KindOf(string type) => type switch
    {
        "telephone" => TelephoneKind.Landline,
        "mobile" => TelephoneKind.Mobile,
        _ => null
    };

    /// <summary>
    /// The entries of a packed column, one per record separator, each with every field cleaned.
    /// An entry with a missing or blank field is skipped.
    /// </summary>
    private static IEnumerable<string[]> Entries(string? packed, int fieldCount)
    {
        if (string.IsNullOrEmpty(packed))
        {
            yield break;
        }

        foreach (var entry in packed.Split(PartySeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = entry.Split(FieldSeparator);
            if (fields.Length != fieldCount)
            {
                // Not something this adapter wrote; belt and braces against a schema change.
                continue;
            }

            var cleaned = new string[fieldCount];
            var complete = true;
            for (var i = 0; i < fieldCount && complete; i++)
            {
                if (Clean(fields[i]) is { } value)
                {
                    cleaned[i] = value;
                }
                else
                {
                    complete = false;
                }
            }

            if (complete)
            {
                yield return cleaned;
            }
        }
    }

    private static IReadOnlySet<string> SpeciesCodes(string? concatenated)
    {
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(concatenated))
        {
            return codes;
        }

        foreach (var code in concatenated.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            codes.Add(code);
        }

        return codes;
    }
}
