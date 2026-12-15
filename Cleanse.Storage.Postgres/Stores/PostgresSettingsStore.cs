using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;
using Cleanse.Storage.Postgres.Schema;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cleanse.Storage.Postgres.Stores;

internal sealed class PostgresSettingsStore(CleanseDbContext db) : ISettingsStore
{
    public async Task<ServiceSettings?> GetAsync(CancellationToken cancellationToken = default)
    {
        var row = await db.ServiceSettings.AsNoTracking().FirstOrDefaultAsync(r => r.Id == 1, cancellationToken);
        return row is null
            ? null
            : new ServiceSettings(row.MinimumIssueAgeDays, row.Rule04IncludeSamKeepers, row.Rule04IncludeCtsLocationEmail);
    }

    /// <summary>An upsert, so two admins saving the first value at once cannot collide on the key.</summary>
    public async Task SaveAsync(ServiceSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await db.Database.ExecuteSqlRawAsync(
            $"""
             INSERT INTO {Db.ServiceSettings} (id, minimum_issue_age_days, rule04_include_sam_keepers, rule04_include_cts_location_email)
             VALUES (1, @minimum_issue_age_days, @rule04_include_sam_keepers, @rule04_include_cts_location_email)
             ON CONFLICT (id) DO UPDATE SET
                 minimum_issue_age_days = EXCLUDED.minimum_issue_age_days,
                 rule04_include_sam_keepers = EXCLUDED.rule04_include_sam_keepers,
                 rule04_include_cts_location_email = EXCLUDED.rule04_include_cts_location_email
             """,
            [
                new NpgsqlParameter("minimum_issue_age_days", settings.MinimumIssueAgeDays),
                new NpgsqlParameter("rule04_include_sam_keepers", settings.Rule04IncludeSamKeepers),
                new NpgsqlParameter("rule04_include_cts_location_email", settings.Rule04IncludeCtsLocationEmail)
            ],
            cancellationToken);
    }
}
