namespace Cleanse.Rules.Groups.CtsSam;

/// <summary>
/// The admin settings a <c>cts-sam</c> rule reads. The engine reads them once when a run starts, so
/// every record in a run is judged by the same settings, even if an admin changes them mid-run.
/// </summary>
/// <param name="Rule04IncludeSamKeepers">Rule 4 also counts the emails of SAM keepers.</param>
/// <param name="Rule04IncludeCtsLocationEmail">Rule 4 also counts the CTS location's own email.</param>
public sealed record CtsSamRuleSettings(
    bool Rule04IncludeSamKeepers = false,
    bool Rule04IncludeCtsLocationEmail = false)
{
    /// <summary>What applies until an admin changes anything.</summary>
    public static CtsSamRuleSettings Default { get; } = new();
}
