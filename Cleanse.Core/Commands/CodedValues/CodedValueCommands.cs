using Cleanse.Core.Abstractions;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;
using Cleanse.Core.Queries.CodedValues;

namespace Cleanse.Core.Commands.CodedValues;

/// <summary>
/// Adds an entry to an admin-maintained list. New entries are active. An action type may go in a
/// category that is switched on, and its name need only be unique there.
/// </summary>
public sealed record AddCodedValueCommand(CodedList List, string Name, Actor Actor, Guid? CategoryId = null)
    : ICommand<CodedValueDto>;

internal sealed class AddCodedValueCommandHandler(
    ICodedValueStore store,
    IAuditStore audit,
    TimeProvider clock) : ICommandHandler<AddCodedValueCommand, CodedValueDto>
{
    public async Task<Result<CodedValueDto>> HandleAsync(
        AddCodedValueCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Actor);

        var now = clock.GetUtcNow();
        var created = CodedValue.Create(command.List, command.Name, now, command.CategoryId);
        if (created.IsFailure)
        {
            return created.ToFailure<CodedValueDto>();
        }

        var category = await ActionTypeLabels.CategoryAsync(store, command.CategoryId, cancellationToken);
        if (category.IsFailure)
        {
            return category.ToFailure<CodedValueDto>();
        }

        var value = created.Value;
        var existing = await store.ListAsync(command.List, cancellationToken);
        if (existing.Any(entry => entry.NameKey == value.NameKey && entry.CategoryId == value.CategoryId) ||
            !await store.AddAsync(value, cancellationToken))
        {
            return DomainErrors.CodedValueDuplicateName(command.List.ToWire(), value.Name, category.Value?.Name);
        }

        List<AuditChange> changes =
        [
            new AuditChange(nameof(CodedValue.List), null, value.List.ToWire()),
            new AuditChange(nameof(CodedValue.Name), null, value.Name)
        ];
        if (value.CategoryId is { } categoryId)
        {
            changes.Add(new AuditChange(nameof(CodedValue.CategoryId), null, categoryId.ToString()));
        }

        await audit.AppendAsync(
            AuditEntry.ForCodedValue(value.Id, new IssueChange(AuditEventKind.CodedValueAdded, changes), command.Actor, now),
            cancellationToken);

        return value.ToDto();
    }
}

/// <summary>Switches an entry on or off. An entry switched off is no longer offered, but stays where it was used.</summary>
public sealed record SetCodedValueActiveCommand(
    CodedList List,
    Guid Id,
    bool IsActive,
    Actor Actor) : ICommand<CodedValueDto>;

internal sealed class SetCodedValueActiveCommandHandler(
    ICodedValueStore store,
    IAuditStore audit,
    TimeProvider clock) : ICommandHandler<SetCodedValueActiveCommand, CodedValueDto>
{
    public async Task<Result<CodedValueDto>> HandleAsync(
        SetCodedValueActiveCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Actor);

        var value = await store.GetAsync(command.Id, cancellationToken);
        if (value is null || value.List != command.List)
        {
            return DomainErrors.CodedValueNotFound(command.Id);
        }

        var now = clock.GetUtcNow();
        var change = value.SetActive(command.IsActive, now);
        if (change.IsMaterial)
        {
            await store.SaveAsync(value, cancellationToken);
            await audit.AppendAsync(AuditEntry.ForCodedValue(value.Id, change, command.Actor, now), cancellationToken);
        }

        return value.ToDto();
    }
}

/// <summary>
/// Puts an action type in a category that is switched on, or with null takes it out of one. The
/// actions already recorded keep their type, and are named with its category wherever it is now.
/// </summary>
public sealed record SetCodedValueCategoryCommand(
    CodedList List,
    Guid Id,
    Guid? CategoryId,
    Actor Actor) : ICommand<CodedValueDto>;

internal sealed class SetCodedValueCategoryCommandHandler(
    ICodedValueStore store,
    IAuditStore audit,
    TimeProvider clock) : ICommandHandler<SetCodedValueCategoryCommand, CodedValueDto>
{
    public async Task<Result<CodedValueDto>> HandleAsync(
        SetCodedValueCategoryCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Actor);

        var value = await store.GetAsync(command.Id, cancellationToken);
        if (value is null || value.List != command.List)
        {
            return DomainErrors.CodedValueNotFound(command.Id);
        }

        if (value.List != CodedList.ActionType)
        {
            return DomainErrors.Validation("Only action types have a category.");
        }

        if (value.CategoryId == command.CategoryId)
        {
            return value.ToDto();
        }

        var category = await ActionTypeLabels.CategoryAsync(store, command.CategoryId, cancellationToken);
        if (category.IsFailure)
        {
            return category.ToFailure<CodedValueDto>();
        }

        var siblings = await store.ListAsync(CodedList.ActionType, cancellationToken);
        if (siblings.Any(entry => entry.Id != value.Id && entry.CategoryId == command.CategoryId && entry.NameKey == value.NameKey))
        {
            return DomainErrors.CodedValueDuplicateName(value.List.ToWire(), value.Name, category.Value?.Name);
        }

        var now = clock.GetUtcNow();
        var change = value.SetCategory(command.CategoryId, now);
        await store.SaveAsync(value, cancellationToken);
        await audit.AppendAsync(AuditEntry.ForCodedValue(value.Id, change, command.Actor, now), cancellationToken);
        return value.ToDto();
    }
}
