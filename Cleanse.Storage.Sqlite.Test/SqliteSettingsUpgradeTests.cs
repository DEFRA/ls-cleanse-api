using Cleanse.Core.Domain;
using Cleanse.Storage.Sqlite.Schema;
using Cleanse.Storage.Sqlite.Stores;
using Microsoft.Data.Sqlite;

namespace Cleanse.Storage.Sqlite.Test;

public sealed class SqliteSettingsUpgradeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Settings_saved_before_rule_4_existed_read_with_sam_keepers_off_and_the_location_email_on()
    {
        await WithDatabaseAsync("""
            CREATE TABLE service_settings (
                id                      INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
                minimum_issue_age_days  INTEGER NOT NULL CHECK (minimum_issue_age_days >= 0));
            INSERT INTO service_settings (id, minimum_issue_age_days) VALUES (1, 7);
            """, async options =>
        {
            Assert.Equal(new ServiceSettings(7, false, true), await RestartAndReadAsync(options));
            Assert.Equal(new ServiceSettings(7, false, true), await RestartAndReadAsync(options));

            await SaveAsync(options, new ServiceSettings(7, true, false));
            Assert.Equal(new ServiceSettings(7, true, false), await RestartAndReadAsync(options));
        });
    }

    [Fact]
    public async Task A_location_email_switch_saved_while_it_was_rule_4s_opt_in_is_turned_on_once()
    {
        await WithDatabaseAsync("""
            CREATE TABLE service_settings (
                id                                  INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
                minimum_issue_age_days              INTEGER NOT NULL CHECK (minimum_issue_age_days >= 0),
                rule04_include_sam_keepers          INTEGER NOT NULL DEFAULT 0,
                rule04_include_cts_location_email   INTEGER NOT NULL DEFAULT 0);
            INSERT INTO service_settings (id, minimum_issue_age_days, rule04_include_sam_keepers) VALUES (1, 7, 1);
            """, async options =>
        {
            Assert.Equal(new ServiceSettings(7, true, true), await RestartAndReadAsync(options));

            await SaveAsync(options, new ServiceSettings(7, true, false));
            Assert.Equal(new ServiceSettings(7, true, false), await RestartAndReadAsync(options));
        });
    }

    private static async Task<ServiceSettings?> RestartAndReadAsync(CleanseSqliteOptions options)
    {
        await using var database = new CleanseSqliteDatabase(options);
        await database.InitialiseAsync(Ct);
        return await new SqliteSettingsStore(database).GetAsync(Ct);
    }

    private static async Task SaveAsync(CleanseSqliteOptions options, ServiceSettings settings)
    {
        await using var database = new CleanseSqliteDatabase(options);
        await new SqliteSettingsStore(database).SaveAsync(settings, Ct);
    }

    /// <summary>Runs against a database file that starts with the given, older schema.</summary>
    private static async Task WithDatabaseAsync(string olderSchema, Func<CleanseSqliteOptions, Task> test)
    {
        Directory.CreateDirectory("artifacts");
        var path = Path.GetFullPath(Path.Combine("artifacts", $"settings-{Guid.NewGuid():N}.sqlite"));
        var options = new CleanseSqliteOptions { DataSource = path };
        try
        {
            await using (var connection = new SqliteConnection(options.BuildConnectionString()))
            {
                await connection.OpenAsync(Ct);
                await using var create = connection.CreateCommand();
                create.CommandText = olderSchema;
                await create.ExecuteNonQueryAsync(Ct);
            }

            await test(options);
        }
        finally
        {
            using var connection = new SqliteConnection(options.BuildConnectionString());
            SqliteConnection.ClearPool(connection);
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                File.Delete(path + suffix);
            }
        }
    }
}
