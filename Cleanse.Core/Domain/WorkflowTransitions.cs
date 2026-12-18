namespace Cleanse.Core.Domain;

/// <summary>
/// The legal human triage transitions. The machine-owned <see cref="IssueStatus"/> axis is
/// deliberately not modelled here: a re-detection never moves an issue along this axis. In
/// progress was retired, so nothing moves to it, and an issue still in it can move to any other.
/// </summary>
public static class WorkflowTransitions
{
    private static readonly Dictionary<WorkflowStatus, WorkflowStatus[]> Allowed = new()
    {
        [WorkflowStatus.Todo] =
        [
            WorkflowStatus.Resolved, WorkflowStatus.Suppressed, WorkflowStatus.Nonactionable
        ],
        [WorkflowStatus.InProgress] =
        [
            WorkflowStatus.Todo, WorkflowStatus.Resolved, WorkflowStatus.Suppressed,
            WorkflowStatus.Nonactionable
        ],
        [WorkflowStatus.Suppressed] =
        [
            WorkflowStatus.Todo, WorkflowStatus.Resolved, WorkflowStatus.Nonactionable
        ],
        [WorkflowStatus.Resolved] =
        [
            WorkflowStatus.Todo, WorkflowStatus.Nonactionable
        ],
        [WorkflowStatus.Nonactionable] =
        [
            WorkflowStatus.Todo
        ]
    };

    public static bool IsAllowed(WorkflowStatus from, WorkflowStatus to) =>
        from == to || Array.IndexOf(Allowed[from], to) >= 0;

    public static IReadOnlyList<WorkflowStatus> AllowedFrom(WorkflowStatus from) => Allowed[from];
}
