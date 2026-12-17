using Cleanse.Core.Abstractions;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;

namespace Cleanse.Core.Queries.CodedValues;

/// <summary>
/// An admin-maintained list, ordered by name. Pickers ask for the active entries only, which
/// leaves out action types whose category is switched off.
/// </summary>
public sealed record ListCodedValuesQuery(CodedList List, bool ActiveOnly = false) : IQuery<IReadOnlyList<CodedValueDto>>;

internal sealed class ListCodedValuesQueryHandler(ICodedValueStore store)
    : IQueryHandler<ListCodedValuesQuery, IReadOnlyList<CodedValueDto>>
{
    public async Task<Result<IReadOnlyList<CodedValueDto>>> HandleAsync(
        ListCodedValuesQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var values = await store.ListAsync(query.List, cancellationToken);
        if (!query.ActiveOnly)
        {
            return Result<IReadOnlyList<CodedValueDto>>.Success([.. values.Select(value => value.ToDto())]);
        }

        var switchedOff = query.List == CodedList.ActionType
            ? (await store.ListAsync(CodedList.ActionCategory, cancellationToken))
                .Where(category => !category.IsActive).Select(category => category.Id).ToHashSet()
            : [];
        return Result<IReadOnlyList<CodedValueDto>>.Success(
        [
            .. values
                .Where(value => value.IsActive && !(value.CategoryId is { } id && switchedOff.Contains(id)))
                .Select(value => value.ToDto())
        ]);
    }
}
