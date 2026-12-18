using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;

namespace Cleanse.Core.Commands.Maintenance;

/// <summary>
/// Moves every issue still In progress to To do, now that In progress is retired, auditing each
/// move. Finds nothing once it has run, so it is safe to run at every start. An issue changed
/// meanwhile, by another instance's run say, is left for the next.
/// </summary>
public sealed record RetireInProgressCommand(Actor Actor) : ICommand<int>;

internal sealed class RetireInProgressCommandHandler(
    IIssueStore issues,
    IAuditStore audit,
    TimeProvider clock) : ICommandHandler<RetireInProgressCommand, int>
{
    public async Task<Result<int>> HandleAsync(
        RetireInProgressCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Actor);

        // Found first and moved after, because each move takes an issue out of what is being paged.
        var found = new List<Issue>();
        for (var page = 1; ; page++)
        {
            var result = await issues.SearchAsync(new IssueFilter
            {
                WorkflowStatuses = [WorkflowStatus.InProgress],
                SortBy = IssueSortField.Id,
                SortDirection = SortDirection.Ascending,
                Page = new PageRequest(page, PageRequest.MaxPageSize)
            }, cancellationToken);
            found.AddRange(result.Items);
            if (result.Items.Count == 0 || (long)page * PageRequest.MaxPageSize >= result.TotalCount)
            {
                break;
            }
        }

        var now = clock.GetUtcNow();
        var entries = new List<AuditEntry>(found.Count);
        foreach (var issue in found)
        {
            var loaded = issue.Version;
            var change = issue.ChangeWorkflowStatus(WorkflowStatus.Todo, now);
            if (change.IsSuccess && change.Value.IsMaterial && await issues.SaveAsync(issue, loaded, cancellationToken))
            {
                entries.Add(AuditEntry.ForIssue(issue.Id, change.Value, command.Actor, now));
            }
        }

        if (entries.Count > 0)
        {
            await audit.AppendBatchAsync(entries, cancellationToken);
        }

        return entries.Count;
    }
}
