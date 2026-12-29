using System.Text.RegularExpressions;
using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;
using Cleanse.Core.Domain.Imports;
using Cleanse.Storage.Sqlite.Schema;
using Cleanse.Storage.Sqlite.Stores;
using Microsoft.Data.Sqlite;

namespace Cleanse.Storage.Sqlite.Test;

public sealed class SqliteUserPersistenceTests
{
    private static readonly Guid LegacyUserId = Guid.Parse("33333333-3333-4333-8333-333333333333");

    [Fact]
    public async Task Existing_local_database_is_upgraded_idempotently_and_users_survive_reopening()
    {
        Directory.CreateDirectory("artifacts");
        var path = Path.GetFullPath(Path.Combine("artifacts", $"users-{Guid.NewGuid():N}.sqlite"));
        var options = new CleanseSqliteOptions { DataSource = path };
        try
        {
            await using (var connection = new SqliteConnection(options.BuildConnectionString()))
            {
                await connection.OpenAsync();
                await using var stream = typeof(CleanseSqliteDatabase).Assembly.GetManifestResourceStream(
                    "Cleanse.Storage.Sqlite.Schema.schema.sql")!;
                using var reader = new StreamReader(stream);
                var schema = await reader.ReadToEndAsync();
                schema = schema[..schema.IndexOf("CREATE TABLE IF NOT EXISTS users (", StringComparison.Ordinal)];
                schema = Regex.Replace(schema, @"^\s*assign(ed_user_(id|full_name)|ment_detached_at_utc).*\r?\n", "", RegexOptions.Multiline);
                schema = Regex.Replace(schema, @"^\s*(tenant_id|client_id).*\r?\n", "", RegexOptions.Multiline);
                // As the release before holdings: no outcome reasons or audit subjects, and Ignored allowed.
                schema = Regex.Replace(schema, @"^\s*(outcome_reason(_id)?|subject)\s.*\r?\n", "", RegexOptions.Multiline);
                schema = schema.Replace("'resolved', 'nonactionable'", "'resolved', 'ignored', 'nonactionable'", StringComparison.Ordinal);
                // And before SPOL items could raise issues, or import jobs count what that does.
                schema = Regex.Replace(schema, @",\s*-- 1 for an issue raised from the SPOL dataset[^\n]*\n\s*spol_exclusive[^\n]*", "");
                schema = Regex.Replace(schema, @",\s*issues_created\s+INTEGER NOT NULL DEFAULT 0,\s*closed_unmatched[\s\S]*?actions_recorded\s+INTEGER NOT NULL DEFAULT 0,\s*statistics\s+TEXT\s+NULL", "");
                Assert.DoesNotContain("spol_exclusive", schema, StringComparison.Ordinal);
                Assert.DoesNotContain("actions_recorded", schema, StringComparison.Ordinal);
                // The users table as the first release of the directory created it.
                schema += """
                    CREATE TABLE users (
                        id TEXT NOT NULL PRIMARY KEY, issuer TEXT NOT NULL, subject TEXT NOT NULL,
                        tenant_id TEXT NOT NULL, object_id TEXT NOT NULL, client_id TEXT NOT NULL,
                        full_name TEXT NOT NULL, first_logged_in_at_utc TEXT NOT NULL,
                        last_logged_in_at_utc TEXT NOT NULL);
                    CREATE UNIQUE INDEX ux_users_identity ON users (issuer, client_id, subject);
                    CREATE INDEX ix_users_scope ON users (tenant_id, client_id, id);
                    """;
                await using var create = connection.CreateCommand();
                create.CommandText = schema;
                await create.ExecuteNonQueryAsync();
                create.CommandText = """
                    INSERT INTO issues
                        (id, group_id, rule_id, run_id, status, workflow_status, assigned_to,
                         created_at_utc, updated_at_utc, activated_at_utc, version)
                    VALUES ('rule:legacy', 'group', 'rule', 'run', 'active', 'todo', 'legacy-name',
                            $now, $now, $now, 1);
                    INSERT INTO issues
                        (id, group_id, rule_id, run_id, status, workflow_status, assigned_to, context,
                         created_at_utc, updated_at_utc, activated_at_utc, version)
                    VALUES ('rule:ignored', 'group', 'rule', 'run', 'active', 'ignored', 'Closed Owner',
                            '{"cph":"01/001/0001"}', $now, $now, $now, 1),
                           ('rule2:open', 'group', 'rule2', 'run', 'active', 'in-progress', 'Open Owner',
                            '{"cph":"01/001/0001"}', $now, $now, $now, 1);
                    INSERT INTO users VALUES
                        ($legacy, 'https://issuer.example.test', 'legacy-subject', 'tenant', 'legacy-object',
                         'client', 'Legacy Person', $now, $now);
                    """;
                create.Parameters.AddWithValue("$now", DateTimeOffset.UnixEpoch.ToText());
                create.Parameters.AddWithValue("$legacy", LegacyUserId.ToString());
                await create.ExecuteNonQueryAsync();
            }

            var login = new KnownUser(Guid.NewGuid(), "https://issuer.example.test", "subject", "tenant", "object",
                "client", "Alex Example", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "alex@example.test");
            await using (var database = new CleanseSqliteDatabase(options))
            {
                await database.InitialiseAsync();
                await database.InitialiseAsync();
                var issues = new SqliteIssueStore(database, options);
                var legacy = await issues.GetAsync(IssueId.From("rule:legacy"));
                Assert.Equal("legacy-name", legacy!.AssignedTo);
                Assert.Null(legacy.AssignedUserId);
                Assert.Null(legacy.AssignmentDetachedAtUtc);
                Assert.False(legacy.SpolExclusive);

                var jobs = new SqliteImportJobStore(database);
                var upload = ImportJob.FromSnapshot(new ImportJobSnapshot(Guid.NewGuid(), "group", "extract.csv", "imports/extract.csv",
                    ImportJobStatus.Pending, ImportJobCounters.Empty with { TotalRows = 1 }, "alice", DateTimeOffset.UnixEpoch,
                    null, null, null, null, 1));
                Assert.True(await jobs.TryCreateAsync(upload));
                Assert.Equal(upload.ToSnapshot(), (await jobs.GetAsync(upload.Id))!.ToSnapshot());

                // Ignored merged into Can't resolve, and the holding took the open issue's assignee.
                Assert.Equal(WorkflowStatus.Nonactionable, (await issues.GetAsync(IssueId.From("rule:ignored")))!.WorkflowStatus);
                var holding = await new SqliteHoldingStore(database).GetAsync(new HoldingKey("group", "01/001/0001"));
                Assert.Equal("Open Owner", holding!.AssignedTo);
                Assert.Equal(1, holding.Version);
                var users = new SqliteUserStore(database);
                var legacyUser = (await users.GetAsync(LegacyUserId))!;
                Assert.Equal("Legacy Person", legacyUser.FullName);
                Assert.Null(legacyUser.Email);
                Assert.True((await users.RegisterAsync([KnownUser.Unclaimed("alex@example.test", "Alex")]))[0].Created);
                login = await users.UpsertLoginAsync(login, ["alex@example.test"]);
                legacy.AssignKnownUser(login, DateTimeOffset.UnixEpoch);
                await issues.SaveAsync(legacy, 1);
            }

            await using (var reopened = new CleanseSqliteDatabase(options))
            {
                await reopened.InitialiseAsync();
                var users = new SqliteUserStore(reopened);
                Assert.Equal(login, await users.GetAsync(login.Id));
                var issue = await new SqliteIssueStore(reopened, options).GetAsync(IssueId.From("rule:legacy"));
                Assert.Equal(login.Id, issue!.AssignedUserId);
                Assert.Equal(login.FullName, issue.AssignedUserFullName);
                Assert.Equal(DateTimeOffset.UnixEpoch, issue.AssignmentDetachedAtUtc);
                var relogin = await users.UpsertLoginAsync(login with
                {
                    Id = Guid.NewGuid(), LastLoggedInAtUtc = DateTimeOffset.UnixEpoch.AddDays(1)
                }, []);
                Assert.Equal(login.Id, relogin.Id);
                Assert.Equal(login.FirstLoggedInAtUtc, relogin.FirstLoggedInAtUtc);
                await new SqliteDataResetStore(reopened).ResetAsync(null, "test", DateTimeOffset.UnixEpoch);
                Assert.Equal(2, (await users.SearchAsync(PageRequest.Default)).TotalCount);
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
