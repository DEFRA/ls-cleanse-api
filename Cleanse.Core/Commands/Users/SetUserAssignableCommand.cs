using Cleanse.Core.Abstractions;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;

namespace Cleanse.Core.Commands.Users;

/// <summary>
/// Says whether holdings can be assigned to someone. Turned off for people who should not be given
/// casework, such as admins. It changes nothing else they can do, and holdings already theirs stay so.
/// </summary>
public sealed record SetUserAssignableCommand(Guid UserId, bool IsAssignable, Actor Actor) : ICommand<UserDto>;

internal sealed class SetUserAssignableCommandHandler(
    IUserStore users,
    IAuditStore audit,
    TimeProvider clock) : ICommandHandler<SetUserAssignableCommand, UserDto>
{
    public async Task<Result<UserDto>> HandleAsync(
        SetUserAssignableCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Actor);

        var user = await users.GetAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return DomainErrors.UserNotFound(command.UserId);
        }

        if (user.IsAssignable == command.IsAssignable)
        {
            return user.ToDto();
        }

        var updated = await users.SetAssignableAsync(user.Id, command.IsAssignable, cancellationToken);
        if (updated is null)
        {
            return DomainErrors.UserNotFound(command.UserId);
        }

        var change = new IssueChange(
            AuditEventKind.UserAssignableChanged,
            [new AuditChange(nameof(KnownUser.IsAssignable), user.IsAssignable.ToString(), command.IsAssignable.ToString())]);
        await audit.AppendAsync(AuditEntry.ForUser(user.Id, change, command.Actor, clock.GetUtcNow()), cancellationToken);
        return updated.ToDto();
    }
}
