using System.Globalization;
using Cleanse.Core.Abstractions;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;

namespace Cleanse.Core.Commands.Settings;

/// <summary>
/// Sets how many days old an issue must be before the triage lists show it, and which emails rule 4
/// counts. A switch left out keeps the value it has.
/// </summary>
public sealed record UpdateSettingsCommand(
    int MinimumIssueAgeDays,
    Actor Actor,
    bool? Rule04IncludeSamKeepers = null,
    bool? Rule04IncludeCtsLocationEmail = null) : ICommand<SettingsDto>;

internal sealed class UpdateSettingsCommandHandler(
    ISettingsStore store,
    IAuditStore audit,
    TimeProvider clock) : ICommandHandler<UpdateSettingsCommand, SettingsDto>
{
    public async Task<Result<SettingsDto>> HandleAsync(
        UpdateSettingsCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Actor);

        var current = await store.GetAsync(cancellationToken) ?? ServiceSettings.Default;
        var updated = ServiceSettings.Create(
            command.MinimumIssueAgeDays,
            command.Rule04IncludeSamKeepers ?? current.Rule04IncludeSamKeepers,
            command.Rule04IncludeCtsLocationEmail ?? current.Rule04IncludeCtsLocationEmail);
        if (updated.IsFailure)
        {
            return updated.ToFailure<SettingsDto>();
        }

        if (current == updated.Value)
        {
            return current.ToDto();
        }

        var now = clock.GetUtcNow();
        await store.SaveAsync(updated.Value, cancellationToken);

        // One entry per setting, each under its own name, so a setting's history reads on its own.
        foreach (var (name, field, before, after) in Changes(current, updated.Value))
        {
            await audit.AppendAsync(
                AuditEntry.ForSetting(
                    name,
                    new IssueChange(AuditEventKind.SettingChanged, [new AuditChange(field, before, after)]),
                    command.Actor,
                    now),
                cancellationToken);
        }

        return updated.Value.ToDto();
    }

    private static IEnumerable<(string Name, string Field, string Before, string After)> Changes(
        ServiceSettings current,
        ServiceSettings updated)
    {
        if (current.MinimumIssueAgeDays != updated.MinimumIssueAgeDays)
        {
            yield return (
                ServiceSettings.MinimumIssueAgeDaysName,
                nameof(ServiceSettings.MinimumIssueAgeDays),
                current.MinimumIssueAgeDays.ToString(CultureInfo.InvariantCulture),
                updated.MinimumIssueAgeDays.ToString(CultureInfo.InvariantCulture));
        }

        if (current.Rule04IncludeSamKeepers != updated.Rule04IncludeSamKeepers)
        {
            yield return (
                ServiceSettings.Rule04IncludeSamKeepersName,
                nameof(ServiceSettings.Rule04IncludeSamKeepers),
                Flag(current.Rule04IncludeSamKeepers),
                Flag(updated.Rule04IncludeSamKeepers));
        }

        if (current.Rule04IncludeCtsLocationEmail != updated.Rule04IncludeCtsLocationEmail)
        {
            yield return (
                ServiceSettings.Rule04IncludeCtsLocationEmailName,
                nameof(ServiceSettings.Rule04IncludeCtsLocationEmail),
                Flag(current.Rule04IncludeCtsLocationEmail),
                Flag(updated.Rule04IncludeCtsLocationEmail));
        }
    }

    private static string Flag(bool value) => value ? "true" : "false";
}
