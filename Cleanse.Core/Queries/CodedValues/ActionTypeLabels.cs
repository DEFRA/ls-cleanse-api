using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;

namespace Cleanse.Core.Queries.CodedValues;

/// <summary>Action types as people see them, named with their category where they have one.</summary>
internal static class ActionTypeLabels
{
    /// <summary>Every action type's label, by id, such as "Email: Email added".</summary>
    public static async Task<Dictionary<Guid, string>> LoadAsync(ICodedValueStore store, CancellationToken cancellationToken) =>
        Of(await store.ListAsync(CodedList.ActionType, cancellationToken),
            await store.ListAsync(CodedList.ActionCategory, cancellationToken));

    public static Dictionary<Guid, string> Of(IEnumerable<CodedValue> types, IEnumerable<CodedValue> categories)
    {
        var byId = categories.ToDictionary(category => category.Id);
        return types.ToDictionary(
            type => type.Id,
            type => CodedValue.ActionLabel(type, type.CategoryId is { } id ? byId.GetValueOrDefault(id) : null));
    }

    /// <summary>
    /// The category an action type is to go in: none for null, otherwise an action category that
    /// is switched on, so nothing is put where caseworkers are not offered it.
    /// </summary>
    public static async Task<Result<CodedValue?>> CategoryAsync(
        ICodedValueStore store, Guid? categoryId, CancellationToken cancellationToken)
    {
        if (categoryId is not { } id)
        {
            return Result<CodedValue?>.Success(null);
        }

        var category = await store.GetAsync(id, cancellationToken);
        if (category is null || category.List != CodedList.ActionCategory)
        {
            return DomainErrors.Validation($"'{id}' is not an action category.");
        }

        if (!category.IsActive)
        {
            return DomainErrors.Validation($"The category '{category.Name}' is switched off.");
        }

        return category;
    }
}
