using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;
using Cleanse.Storage.Sqlite.Schema;
using Microsoft.Data.Sqlite;

namespace Cleanse.Storage.Sqlite.Stores;

internal sealed class SqliteIssueStore(CleanseSqliteDatabase database, CleanseSqliteOptions options) : IIssueStore
{
    private const string Columns =
        "id, group_id, rule_id, run_id, status, workflow_status, assigned_to, notes, " +
        "external_notes, priority, external_received_at_utc, suppression_expires_at_utc, " +
        "context, created_at_utc, updated_at_utc, activated_at_utc, deactivated_at_utc, version, " +
        "assigned_user_id, assigned_user_full_name, assignment_detached_at_utc, outcome_reason_id, outcome_reason, " +
        "spol_exclusive";

    private const string Values = """
        ($id, $group_id, $rule_id, $run_id, $status, $workflow_status, $assigned_to, $notes,
         $external_notes, $priority, $external_received_at_utc, $suppression_expires_at_utc,
         $context, $created_at_utc, $updated_at_utc, $activated_at_utc,
         $deactivated_at_utc, $version, $assigned_user_id, $assigned_user_full_name,
         $assignment_detached_at_utc, $outcome_reason_id, $outcome_reason, $spol_exclusive)
        """;

    /// <summary>The CPH an issue belongs to, as the holding filters and lookups spell it.</summary>
    internal const string CphOfIssue = "COALESCE(json_extract(issues.context, '$.cph'), '')";

    private const string UpsertAssignments = """
            group_id = excluded.group_id,
            rule_id = excluded.rule_id,
            run_id = excluded.run_id,
            status = excluded.status,
            workflow_status = excluded.workflow_status,
            assigned_to = excluded.assigned_to,
            assigned_user_id = excluded.assigned_user_id,
            assigned_user_full_name = excluded.assigned_user_full_name,
            assignment_detached_at_utc = excluded.assignment_detached_at_utc,
            notes = excluded.notes,
            external_notes = excluded.external_notes,
            priority = excluded.priority,
            external_received_at_utc = excluded.external_received_at_utc,
            suppression_expires_at_utc = excluded.suppression_expires_at_utc,
            context = excluded.context,
            updated_at_utc = excluded.updated_at_utc,
            activated_at_utc = excluded.activated_at_utc,
            deactivated_at_utc = excluded.deactivated_at_utc,
            version = excluded.version,
            outcome_reason_id = excluded.outcome_reason_id,
            outcome_reason = excluded.outcome_reason,
            spol_exclusive = excluded.spol_exclusive
        """;

    public async Task<Issue?> GetAsync(IssueId id, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM issues WHERE id = $id";
        command.Bind("$id", id.Value);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? Issue.FromSnapshot(SqliteMappings.ReadIssue(reader))
            : null;
    }

    public async Task<IReadOnlyList<Issue>> GetManyAsync(
        IReadOnlyCollection<IssueId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        var names = new List<string>(ids.Count);
        var index = 0;
        foreach (var id in ids)
        {
            var name = $"$id{index++}";
            names.Add(name);
            command.Bind(name, id.Value);
        }

        command.CommandText = $"SELECT {Columns} FROM issues WHERE id IN ({string.Join(", ", names)})";

        var found = new List<Issue>(ids.Count);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            found.Add(Issue.FromSnapshot(SqliteMappings.ReadIssue(reader)));
        }

        return found;
    }

    public async Task<bool> SaveAsync(
        Issue issue,
        int? expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(issue);

        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        // SQLite's UPSERT accepts a WHERE on the DO UPDATE, so a stale caller changes no rows
        // and learns it lost the race, matching the Postgres provider exactly.
        var guard = expectedVersion is null ? string.Empty : "WHERE issues.version = $expected_version";
        command.CommandText = $"""
            INSERT INTO issues ({Columns})
            VALUES {Values}
            ON CONFLICT (id) DO UPDATE SET
            {UpsertAssignments}
            {guard}
            """;

        Bind(command, issue.ToSnapshot());
        if (expectedVersion is { } expected)
        {
            command.Bind("$expected_version", expected);
        }

        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> SaveAllAsync(
        IReadOnlyCollection<(Issue Issue, int ExpectedVersion)> issues,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(issues);
        if (issues.Count == 0)
        {
            return true;
        }

        await using var connection = await database.OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            INSERT INTO issues ({Columns})
            VALUES {Values}
            ON CONFLICT (id) DO UPDATE SET
            {UpsertAssignments}
            WHERE issues.version = $expected_version
            """;

        foreach (var (issue, expected) in issues)
        {
            command.Parameters.Clear();
            Bind(command, issue.ToSnapshot());
            command.Bind("$expected_version", expected);

            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<Issue>> GetForHoldingsAsync(
        string groupId,
        IReadOnlyCollection<string> cphs,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentNullException.ThrowIfNull(cphs);
        if (cphs.Count == 0)
        {
            return [];
        }

        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        var names = new List<string>(cphs.Count);
        foreach (var cph in cphs.Distinct(StringComparer.Ordinal))
        {
            var name = $"$cph{names.Count}";
            names.Add(name);
            command.Bind(name, cph);
        }

        command.CommandText = $"""
            SELECT {Columns} FROM issues
            WHERE group_id = $group_id AND {CphOfIssue} IN ({string.Join(", ", names)})
            ORDER BY id
            """;
        command.Bind("$group_id", groupId);

        var found = new List<Issue>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            found.Add(Issue.FromSnapshot(SqliteMappings.ReadIssue(reader)));
        }

        return found;
    }

    public async Task SaveBatchAsync(
        IReadOnlyCollection<Issue> issues,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(issues);
        if (issues.Count == 0)
        {
            return;
        }

        await using var connection = await database.OpenAsync(cancellationToken);

        foreach (var chunk in issues.Chunk(options.BatchSize))
        {
            // One transaction per chunk. SQLite commits per statement otherwise, which turns a
            // batch into one fsync per row.
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;

            // A rules write never replaces an issue raised from SPOL.
            command.CommandText = $"""
                INSERT INTO issues ({Columns})
                VALUES {Values}
                ON CONFLICT (id) DO UPDATE SET
                {UpsertAssignments}
                WHERE excluded.spol_exclusive = 1 OR issues.spol_exclusive = 0
                """;

            foreach (var issue in chunk)
            {
                command.Parameters.Clear();
                Bind(command, issue.ToSnapshot());
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
    }

    public async Task<int> DeactivateStaleAsync(
        string groupId,
        string currentRunId,
        DateTimeOffset at,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentRunId);

        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        // Mirrors Issue.Deactivate: status, both timestamps and version move together.
        command.CommandText = """
            UPDATE issues
            SET status = $inactive,
                updated_at_utc = $at,
                deactivated_at_utc = $at,
                version = version + 1
            WHERE group_id = $group_id
              AND status = $active
              AND run_id <> $run_id
              AND spol_exclusive = 0
            """;

        command.Bind("$inactive", StatusNames.Inactive);
        command.Bind("$active", StatusNames.Active);
        command.Bind("$at", at.ToText());
        command.Bind("$group_id", groupId);
        command.Bind("$run_id", currentRunId);

        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Issue>> FindExpiredSuppressionsAsync(
        DateTimeOffset at,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {Columns} FROM issues
            WHERE workflow_status = $suppressed
              AND suppression_expires_at_utc IS NOT NULL
              AND suppression_expires_at_utc <= $at
            ORDER BY suppression_expires_at_utc ASC, id ASC
            LIMIT $limit
            """;

        command.Bind("$suppressed", StatusNames.Suppressed);
        command.Bind("$at", at.ToText());
        command.Bind("$limit", limit);

        var matches = new List<Issue>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            matches.Add(Issue.FromSnapshot(SqliteMappings.ReadIssue(reader)));
        }

        return matches;
    }

    public async Task<PagedResult<Issue>> SearchAsync(
        IssueFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var clause = SqliteIssueFilter.Build(filter);
        await using var connection = await database.OpenAsync(cancellationToken);

        await using var countCommand = connection.CreateCommand();
        countCommand.CommandText = $"SELECT COUNT(*) FROM issues {clause.Sql}";
        clause.Bind(countCommand);
        var total = Convert.ToInt64(await countCommand.ExecuteScalarAsync(cancellationToken));

        if (total == 0)
        {
            return PagedResult<Issue>.Empty(filter.Page);
        }

        await using var pageCommand = connection.CreateCommand();
        pageCommand.CommandText = $"""
            SELECT {Columns} FROM issues
            {clause.Sql}
            ORDER BY {SqliteIssueFilter.OrderBy(filter)}
            LIMIT $limit OFFSET $offset
            """;
        clause.Bind(pageCommand);
        pageCommand.Bind("$limit", filter.Page.PageSize);
        pageCommand.Bind("$offset", filter.Page.Skip);

        var items = new List<Issue>(filter.Page.PageSize);
        await using var reader = await pageCommand.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(Issue.FromSnapshot(SqliteMappings.ReadIssue(reader)));
        }

        return new PagedResult<Issue>(items, filter.Page.PageNumber, filter.Page.PageSize, total);
    }

    public async Task<PagedResult<IssueGrouping>> SearchGroupedAsync(
        IssueFilter filter,
        string contextKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentException.ThrowIfNullOrEmpty(contextKey);

        var clause = SqliteIssueFilter.Build(filter);
        const string groupKey =
            "COALESCE((SELECT ctx.value FROM json_each(issues.context) AS ctx WHERE ctx.key = $g_key), '')";
        await using var connection = await database.OpenAsync(cancellationToken);

        await using var countCommand = connection.CreateCommand();
        countCommand.CommandText = $"SELECT COUNT(DISTINCT {groupKey}) FROM issues {clause.Sql}";
        clause.Bind(countCommand);
        countCommand.Bind("$g_key", contextKey);
        var total = Convert.ToInt64(await countCommand.ExecuteScalarAsync(cancellationToken));

        if (total == 0)
        {
            return PagedResult<IssueGrouping>.Empty(filter.Page);
        }

        await using var groupCommand = connection.CreateCommand();
        groupCommand.CommandText = $"""
            SELECT {groupKey} AS group_key, COUNT(*) AS issue_count, MAX(updated_at_utc) AS latest_updated_at_utc
            FROM issues
            {clause.Sql}
            GROUP BY group_key
            ORDER BY {SqliteIssueFilter.GroupOrderBy(filter)}
            LIMIT $limit OFFSET $offset
            """;
        clause.Bind(groupCommand);
        groupCommand.Bind("$g_key", contextKey);
        groupCommand.Bind("$limit", filter.Page.PageSize);
        groupCommand.Bind("$offset", filter.Page.Skip);

        var groups = new List<(string Key, int Count, DateTimeOffset Latest)>(filter.Page.PageSize);
        await using (var reader = await groupCommand.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                groups.Add((reader.GetString(0), reader.GetInt32(1), SqliteMappings.ToTimestamp(reader.GetString(2))));
            }
        }

        await using var issueCommand = connection.CreateCommand();
        var keyNames = new List<string>(groups.Count);
        for (var i = 0; i < groups.Count; i++)
        {
            var name = $"$g_key{i}";
            keyNames.Add(name);
            issueCommand.Bind(name, groups[i].Key);
        }

        issueCommand.CommandText = $"""
            SELECT {Columns}, {groupKey} FROM issues
            {(clause.Sql.Length == 0 ? "WHERE" : clause.Sql + "\n  AND")} {groupKey} IN ({string.Join(", ", keyNames)})
            ORDER BY {SqliteIssueFilter.OrderBy(filter)}
            """;
        clause.Bind(issueCommand);
        issueCommand.Bind("$g_key", contextKey);

        var issuesByKey = new Dictionary<string, List<Issue>>(StringComparer.Ordinal);
        await using (var reader = await issueCommand.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var key = reader.GetString(reader.FieldCount - 1);
                if (!issuesByKey.TryGetValue(key, out var list))
                {
                    issuesByKey[key] = list = [];
                }

                list.Add(Issue.FromSnapshot(SqliteMappings.ReadIssue(reader)));
            }
        }

        return new PagedResult<IssueGrouping>(
            [.. groups.Select(g => new IssueGrouping(g.Key, g.Count, g.Latest, issuesByKey.GetValueOrDefault(g.Key) ?? []))],
            filter.Page.PageNumber,
            filter.Page.PageSize,
            total);
    }

    public async Task<IReadOnlyList<IssueStatusCount>> CountByStatusAsync(
        string? groupId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT status, workflow_status, COUNT(*)
            FROM issues
            {(groupId is null ? string.Empty : "WHERE group_id = $group_id")}
            GROUP BY status, workflow_status
            """;

        if (groupId is not null)
        {
            command.Bind("$group_id", groupId);
        }

        var counts = new List<IssueStatusCount>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                counts.Add(new IssueStatusCount(
                    SqliteMappings.ParseIssueStatus(reader.GetString(0)),
                    SqliteMappings.ParseWorkflowStatus(reader.GetString(1)),
                    reader.GetInt32(2)));
            }
        }

        return [.. counts.OrderBy(c => c.Status).ThenBy(c => c.WorkflowStatus)];
    }

    private static void Bind(SqliteCommand command, IssueSnapshot snapshot)
    {
        command.Bind("$id", snapshot.Id);
        command.Bind("$group_id", snapshot.GroupId);
        command.Bind("$rule_id", snapshot.RuleId);
        command.Bind("$run_id", snapshot.RunId);
        command.Bind("$status", snapshot.Status.ToWire());
        command.Bind("$workflow_status", snapshot.WorkflowStatus.ToWire());
        command.Bind("$assigned_to", snapshot.AssignedTo);
        command.Bind("$assigned_user_id", snapshot.AssignedUserId?.ToString());
        command.Bind("$assigned_user_full_name", snapshot.AssignedUserFullName);
        command.Bind("$assignment_detached_at_utc", snapshot.AssignmentDetachedAtUtc?.ToText());
        command.Bind("$notes", snapshot.Notes);
        command.Bind("$external_notes", snapshot.ExternalNotes);
        command.Bind("$priority", snapshot.Priority?.ToWire());
        command.Bind("$external_received_at_utc", snapshot.ExternalReceivedAtUtc?.ToText());
        command.Bind("$suppression_expires_at_utc", snapshot.SuppressionExpiresAtUtc?.ToText());
        command.Bind("$context", SqliteMappings.SerialiseContext(snapshot.Context));
        command.Bind("$created_at_utc", snapshot.CreatedAtUtc.ToText());
        command.Bind("$updated_at_utc", snapshot.UpdatedAtUtc.ToText());
        command.Bind("$activated_at_utc", snapshot.ActivatedAtUtc.ToText());
        command.Bind("$deactivated_at_utc", snapshot.DeactivatedAtUtc?.ToText());
        command.Bind("$version", snapshot.Version);
        command.Bind("$outcome_reason_id", snapshot.OutcomeReasonId?.ToString());
        command.Bind("$outcome_reason", snapshot.OutcomeReasonName);
        command.Bind("$spol_exclusive", snapshot.SpolExclusive ? 1 : 0);
    }
}
