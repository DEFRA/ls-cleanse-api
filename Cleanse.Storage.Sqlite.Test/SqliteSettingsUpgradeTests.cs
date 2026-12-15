using Cleanse.Core.Domain;
using Cleanse.Storage.Sqlite.Schema;
using Cleanse.Storage.Sqlite.Stores;
using Microsoft.Data.Sqlite;

namespace Cleanse.Storage.Sqlite.Test;

public sealed class SqliteSettingsUpgradeTests
{
    [Fact]
    public async Task Settings_saved_before_rule_4_existed_read_with_both_switches_off()
    {
        Directory.CreateDirectory("artifacts");
        var path = Path.GetFullPath(Path.Combine("artifacts", $"settings-{Guid.NewGuid():N}.sqlite"));
        var options = new CleanseSqliteOptions { DataSource = path };
        try
        {
            await using (var connection = new SqliteConnection(options.BuildConnectionString()))
            {
                await connection.OpenAsync(TestContext.Current.CancellationToken);
                await using var create = connection.CreateCommand();
                create.CommandText = """
                    CREATE TABLE service_settings (
                        id                      INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
                        minimum_issue_age_days  INTEGER NOT NULL CHECK (minimum_issue_age_days >= 0));
                    INSERT INTO service_settings (id, minimum_issue_age_days) VALUES (1, 7);
                    """;
                await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }

            await using var database = new CleanseSqliteDatabase(options);
            await database.InitialiseAsync(TestContext.Current.CancellationToken);
            await database.InitialiseAsync(TestContext.Current.CancellationToken);
            var store = new SqliteSettingsStore(database);

            Assert.Equal(new ServiceSettings(7), await store.GetAsync(TestContext.Current.CancellationToken));

            await store.SaveAsync(new ServiceSettings(7, true, true), TestContext.Current.CancellationToken);
            Assert.Equal(new ServiceSettings(7, true, true), await store.GetAsync(TestContext.Current.CancellationToken));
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
