namespace Cleanse.Core.Domain;

/// <summary>
/// The settings an admin changes for the whole service, rather than for one group. Who changed
/// them and when is in the audit log.
/// </summary>
/// <param name="Rule04IncludeSamKeepers">
/// Whether rule 4 counts the emails of SAM keepers, as well as those of holders and owners.
/// </param>
/// <param name="Rule04IncludeCtsLocationEmail">
/// Whether rules 4, 6 and 12 count the CTS location's own email, as well as those of its keeper,
/// correspondence and contact parties. On until an admin turns it off; the name is rule 4's
/// because rule 4 had the setting first.
/// </param>
public sealed record ServiceSettings(
    int MinimumIssueAgeDays,
    bool Rule04IncludeSamKeepers = false,
    bool Rule04IncludeCtsLocationEmail = true)
{
    public const int DefaultMinimumIssueAgeDays = 14;

    public const int MaxMinimumIssueAgeDays = 365;

    /// <summary>How an audit entry names the minimum issue age.</summary>
    public const string MinimumIssueAgeDaysName = "minimum-issue-age-days";

    /// <summary>How an audit entry names whether rule 4 counts SAM keepers' emails.</summary>
    public const string Rule04IncludeSamKeepersName = "rule-04-include-sam-keepers";

    /// <summary>How an audit entry names whether rules 4, 6 and 12 count the CTS location email.</summary>
    public const string Rule04IncludeCtsLocationEmailName = "rule-04-include-cts-location-email";

    /// <summary>What applies until an admin first saves.</summary>
    public static ServiceSettings Default { get; } = new(DefaultMinimumIssueAgeDays);

    public static Result<ServiceSettings> Create(
        int minimumIssueAgeDays,
        bool rule04IncludeSamKeepers = false,
        bool rule04IncludeCtsLocationEmail = true) =>
        minimumIssueAgeDays is < 0 or > MaxMinimumIssueAgeDays
            ? DomainErrors.Validation(
                $"The minimum issue age must be a whole number of days from 0 to {MaxMinimumIssueAgeDays}.")
            : new ServiceSettings(minimumIssueAgeDays, rule04IncludeSamKeepers, rule04IncludeCtsLocationEmail);
}
