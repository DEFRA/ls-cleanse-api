using System.Text;
using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;
using Cleanse.Storage.Sqlite.Schema;
using Microsoft.Data.Sqlite;

namespace Cleanse.Storage.Sqlite.Stores;

/// <summary>
/// The SQLite rendering of <see cref="IssueFilter"/>. Context lookups go through the JSON1
/// functions rather than a jsonb operator, and the key itself is parameterised so a context key
/// can never reach the JSON path parser.
/// </summary>
internal static class SqliteIssueFilter
{
    private static readonly string Whitespace = string.Concat(
        Enumerable.Range(char.MinValue, char.MaxValue + 1).Select(value => (char)value).Where(char.IsWhiteSpace));

    internal sealed record Clause(string Sql, IReadOnlyList<(string Name, object Value)> Parameters)
    {
        public void Bind(SqliteCommand command)
        {
            foreach (var (name, value) in Parameters)
            {
                command.Bind(name, value);
            }
        }
    }

    public static Clause Build(IssueFilter filter)
    {
        var predicates = new List<string>();
        var parameters = new List<(string, object)>();

        void Add(string sql, string name, object value)
        {
            predicates.Add(sql);
            parameters.Add((name, value));
        }

        if (filter.GroupId is { } group)
        {
            Add("group_id = $f_group", "$f_group", group);
        }

        if (filter.RuleId is { } rule)
        {
            Add("rule_id = $f_rule", "$f_rule", rule);
        }

        if (filter.RunId is { } run)
        {
            Add("run_id = $f_run", "$f_run", run);
        }

        if (filter.Status is { } status)
        {
            Add("status = $f_status", "$f_status", status.ToWire());
        }

        if (filter.WorkflowStatuses is { Count: > 0 } workflow)
        {
            // SQLite has no array parameter, so the list is expanded into placeholders.
            var names = new List<string>(workflow.Count);
            var index = 0;
            foreach (var value in workflow)
            {
                var name = $"$f_workflow{index++}";
                names.Add(name);
                parameters.Add((name, value.ToWire()));
            }

            predicates.Add($"workflow_status IN ({string.Join(", ", names)})");
        }

        // Assignment belongs to the holding: an issue matches through the holding its CPH names.
        if (filter.AssignedTo is { } assignee)
        {
            Add(HoldingExists("LOWER(h.assigned_to) = LOWER($f_assignee)"), "$f_assignee", assignee);
        }

        if (filter.AssignedUserId is { } userId)
        {
            Add(HoldingExists("h.assigned_user_id = $f_user"), "$f_user", userId.ToString());
        }

        if (filter.Unassigned is { } unassigned)
        {
            parameters.Add(("$f_whitespace", Whitespace));
            var assigned = HoldingExists("(h.assigned_user_id IS NOT NULL OR TRIM(h.assigned_to, $f_whitespace) <> '')");
            predicates.Add(unassigned ? $"NOT {assigned}" : assigned);
        }

        if (filter.AssistedDigital is { } assistedDigital)
        {
            var marked = HoldingExists("h.assisted_digital = 1");
            predicates.Add(assistedDigital ? marked : $"NOT {marked}");
        }

        if (filter.SpolExclusive is { } spolExclusive)
        {
            predicates.Add(spolExclusive ? "spol_exclusive = 1" : "spol_exclusive = 0");
        }

        if (filter.CreatedAfterUtc is { } createdAfter)
        {
            Add("created_at_utc >= $f_created_after", "$f_created_after", createdAfter.ToText());
        }

        if (filter.CreatedBeforeUtc is { } createdBefore)
        {
            Add("created_at_utc <= $f_created_before", "$f_created_before", createdBefore.ToText());
        }

        if (filter.UpdatedAfterUtc is { } updatedAfter)
        {
            Add("updated_at_utc >= $f_updated_after", "$f_updated_after", updatedAfter.ToText());
        }

        if (filter.UpdatedBeforeUtc is { } updatedBefore)
        {
            Add("updated_at_utc <= $f_updated_before", "$f_updated_before", updatedBefore.ToText());
        }

        if (filter.MinimumAge is { } minimumAge)
        {
            // An issue raised from SPOL is always old enough: SPOL had it first.
            predicates.Add("""
                (spol_exclusive = 1 OR (
                    created_at_utc <= $f_raised_by
                    AND (deactivated_at_utc IS NULL OR julianday(deactivated_at_utc) - julianday(created_at_utc) >= $f_minimum_age_days)
                ))
                """);
            parameters.Add(("$f_raised_by", minimumAge.RaisedByUtc.ToText()));
            parameters.Add(("$f_minimum_age_days", minimumAge.Age.TotalDays));
        }

        if (filter.ContextMatches is { Count: > 0 } context)
        {
            var index = 0;
            foreach (var (key, value) in context)
            {
                var keyName = $"$f_ctx_k{index}";
                var valueName = $"$f_ctx_v{index}";
                index++;

                predicates.Add($"""
                    EXISTS (
                        SELECT 1 FROM json_each(issues.context) AS ctx
                        WHERE ctx.key = {keyName} AND ctx.value = {valueName}
                    )
                    """);
                parameters.Add((keyName, key));
                parameters.Add((valueName, value));
            }
        }

        if (filter.SearchTerm is { } term && !string.IsNullOrWhiteSpace(term))
        {
            // SQLite LIKE is already case-insensitive for ASCII, so no ILIKE equivalent is needed.
            predicates.Add("""
                (
                    id LIKE $f_term ESCAPE '\'
                    OR notes LIKE $f_term ESCAPE '\'
                    OR EXISTS (
                        SELECT 1 FROM json_each(issues.context) AS ctx
                        WHERE ctx.value LIKE $f_term ESCAPE '\'
                    )
                )
                """);
            parameters.Add(("$f_term", $"%{EscapeLike(term.Trim())}%"));
        }

        var sql = predicates.Count == 0 ? string.Empty : "WHERE " + string.Join("\n  AND ", predicates);
        return new Clause(sql, parameters);
    }

    /// <summary>Orders the grouped query, which exposes issue_count and latest_updated_at_utc.</summary>
    public static string GroupOrderBy(IssueFilter filter)
    {
        var direction = filter.GroupSortDirection == SortDirection.Descending ? "DESC" : "ASC";
        var leading = filter.GroupSortBy == IssueGroupSortField.IssueCount
            ? $"issue_count {direction}, latest_updated_at_utc DESC"
            : $"latest_updated_at_utc {direction}";

        return $"{leading}, group_key ASC";
    }

    public static string OrderBy(IssueFilter filter)
    {
        var direction = filter.SortDirection == SortDirection.Descending ? "DESC" : "ASC";
        var column = filter.SortBy switch
        {
            IssueSortField.CreatedAtUtc => "created_at_utc",
            IssueSortField.Id => "id",
            IssueSortField.RuleId => "rule_id",
            IssueSortField.WorkflowStatus => "workflow_status",
            _ => "updated_at_utc"
        };

        return column == "id" ? $"id {direction}" : $"{column} {direction}, id ASC";
    }

    /// <summary>A predicate on the issue's holding row, found through its primary key.</summary>
    private static string HoldingExists(string condition) => $"""
        EXISTS (
            SELECT 1 FROM holdings h
            WHERE h.group_id = issues.group_id
              AND h.cph = {SqliteIssueStore.CphOfIssue}
              AND {condition}
        )
        """;

    private static string EscapeLike(string term)
    {
        var builder = new StringBuilder(term.Length);
        foreach (var c in term)
        {
            if (c is '%' or '_' or '\\')
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }
}
