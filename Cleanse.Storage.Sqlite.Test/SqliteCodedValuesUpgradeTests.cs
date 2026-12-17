using Cleanse.Core.Domain;
using Cleanse.Storage.Sqlite.Schema;
using Cleanse.Storage.Sqlite.Stores;
using Microsoft.Data.Sqlite;

namespace Cleanse.Storage.Sqlite.Test;

public sealed class SqliteCodedValuesUpgradeTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid Phoned = Guid.Parse("44444444-4444-4444-8444-444444444444");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_from_before_action_categories_keep_their_entries_and_the_actions_recorded_against_them()
    {
        Directory.CreateDirectory("artifacts");
        var path = Path.GetFullPath(Path.Combine("artifacts", $"coded-values-{Guid.NewGuid():N}.sqlite"));
        var options = new CleanseSqliteOptions { DataSource = path };
        try
        {
            await using (var connection = new SqliteConnection(options.BuildConnectionString()))
            {
                await connection.OpenAsync(Ct);
                await using var create = connection.CreateCommand();

                // As the release before action categories: no category_id, and no such list allowed.
                create.CommandText = """
                    CREATE TABLE coded_values (
                        id TEXT NOT NULL PRIMARY KEY,
                        list TEXT NOT NULL CHECK (list IN ('action-types', 'resolved-reasons', 'cant-resolve-reasons')),
                        name TEXT NOT NULL, name_key TEXT NOT NULL, is_active INTEGER NOT NULL,
                        created_at_utc TEXT NOT NULL, updated_at_utc TEXT NOT NULL);
                    CREATE UNIQUE INDEX ux_coded_values_list_name ON coded_values (list, name_key);
                    CREATE TABLE holding_actions (
                        sequence INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE,
                        batch_id TEXT NOT NULL, group_id TEXT NOT NULL, cph TEXT NOT NULL,
                        action_type_id TEXT NOT NULL REFERENCES coded_values(id) ON DELETE RESTRICT,
                        action_type_name TEXT NOT NULL, created_at_utc TEXT NOT NULL, created_by_id TEXT NOT NULL,
                        created_by_display_name TEXT NOT NULL, created_by_kind TEXT NOT NULL);
                    INSERT INTO coded_values VALUES
                        ($phoned, 'action-types', 'Phoned the keeper', 'phoned the keeper', 1, $now, $now);
                    INSERT INTO holding_actions
                        (id, batch_id, group_id, cph, action_type_id, action_type_name, created_at_utc,
                         created_by_id, created_by_display_name, created_by_kind)
                    VALUES ($action, $action, 'cts-sam', '01/001/0001', $phoned, 'Phoned the keeper', $now,
                            'alice', 'Alice', 'Human');
                    """;
                create.Parameters.AddWithValue("$phoned", Phoned.ToString());
                create.Parameters.AddWithValue("$action", Guid.NewGuid().ToString());
                create.Parameters.AddWithValue("$now", Now.ToText());
                await create.ExecuteNonQueryAsync(Ct);
            }

            for (var start = 0; start < 2; start++)
            {
                await using var database = new CleanseSqliteDatabase(options);
                await database.InitialiseAsync(Ct);
            }

            await using (var database = new CleanseSqliteDatabase(options))
            {
                var store = new SqliteCodedValueStore(database);
                Assert.Equal("Phoned the keeper", (await store.GetAsync(Phoned, Ct))!.Name);

                var email = CodedValue.Create(CodedList.ActionCategory, "Email", Now).Value;
                Assert.True(await store.AddAsync(email, Ct));
                Assert.True(await store.AddAsync(CodedValue.Create(CodedList.ActionType, "Phoned the keeper", Now, email.Id).Value, Ct));
                Assert.False(await store.AddAsync(CodedValue.Create(CodedList.ActionType, "phoned the keeper ", Now).Value, Ct));
            }

            await using (var connection = new SqliteConnection(options.BuildConnectionString()))
            {
                await connection.OpenAsync(Ct);
                await using var check = connection.CreateCommand();
                check.CommandText = "PRAGMA foreign_key_check";
                await using var reader = await check.ExecuteReaderAsync(Ct);
                Assert.False(await reader.ReadAsync(Ct));
            }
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
