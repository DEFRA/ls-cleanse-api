using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;
using Cleanse.Storage.Sqlite.Schema;

namespace Cleanse.Storage.Sqlite.Stores;

internal sealed class SqliteSettingsStore(CleanseSqliteDatabase database) : ISettingsStore
{
    public async Task<ServiceSettings?> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT minimum_issue_age_days, rule04_include_sam_keepers, rule04_include_cts_location_email
            FROM service_settings WHERE id = 1
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ServiceSettings(reader.GetInt32(0), reader.GetInt64(1) != 0, reader.GetInt64(2) != 0)
            : null;
    }

    public async Task SaveAsync(ServiceSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO service_settings (id, minimum_issue_age_days, rule04_include_sam_keepers, rule04_include_cts_location_email)
            VALUES (1, $minimum_issue_age_days, $rule04_include_sam_keepers, $rule04_include_cts_location_email)
            ON CONFLICT (id) DO UPDATE SET
                minimum_issue_age_days = excluded.minimum_issue_age_days,
                rule04_include_sam_keepers = excluded.rule04_include_sam_keepers,
                rule04_include_cts_location_email = excluded.rule04_include_cts_location_email
            """;
        command.Bind("$minimum_issue_age_days", settings.MinimumIssueAgeDays);
        command.Bind("$rule04_include_sam_keepers", settings.Rule04IncludeSamKeepers ? 1 : 0);
        command.Bind("$rule04_include_cts_location_email", settings.Rule04IncludeCtsLocationEmail ? 1 : 0);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
