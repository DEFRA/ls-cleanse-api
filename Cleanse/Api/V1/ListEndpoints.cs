using Cleanse.Api.Contracts;
using Cleanse.Auth;
using Cleanse.Core.Abstractions;
using Cleanse.Core.Commands.CodedValues;
using Cleanse.Core.Contracts;
using Cleanse.Core.Domain;
using Cleanse.Core.Queries.CodedValues;

namespace Cleanse.Api.V1;

/// <summary>
/// The admin-maintained lists: action-types, resolved-reasons, cant-resolve-reasons and
/// action-categories, which action types are grouped under. Entries are added and switched on or
/// off, never renamed or deleted, so what was recorded against one keeps its meaning. Only
/// ls-cleanse-ui may change them; it decides who counts as an admin.
/// </summary>
public static class ListEndpoints
{
    public static RouteGroupBuilder MapListEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/lists").WithTags("Lists");

        group.MapGet("/{list}", List)
            .WithName("ListCodedValues")
            .WithSummary("Every entry in a list, ordered by name.")
            .WithDescription("activeOnly=true leaves out entries that are switched off, which is what a form offers, and action types whose category is switched off.")
            .Produces<IReadOnlyList<CodedValueDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{list}", Add)
            .WithName("AddCodedValue")
            .WithSummary("Add an entry to a list.")
            .WithDescription("New entries are active. An action type may take the categoryId of an action category that is switched on. 409 when the list, or for an action type its category, already has an entry of that name, ignoring case and surrounding spaces. Send x-cleanse-user-id to record the admin who added it.")
            .RequireAuthorization(CleansePolicies.UserDirectory)
            .Produces<CodedValueDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{list}/{id:guid}/active", SetActive)
            .WithName("SetCodedValueActive")
            .WithSummary("Switch a list entry on or off.")
            .WithDescription("An entry switched off is no longer offered, but stays on everything it was recorded against. A category switched off stops its action types being offered. Send x-cleanse-user-id to record the admin who changed it.")
            .RequireAuthorization(CleansePolicies.UserDirectory)
            .Produces<CodedValueDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{list}/{id:guid}/category", SetCategory)
            .WithName("SetCodedValueCategory")
            .WithSummary("Put an action type in a category, or take it out of one.")
            .WithDescription("categoryId is an action category that is switched on, or null for none. Actions already recorded keep their type. 409 when the category already has an action type of that name. Send x-cleanse-user-id to record the admin who changed it.")
            .RequireAuthorization(CleansePolicies.UserDirectory)
            .Produces<CodedValueDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return group;
    }

    private static IResult UnknownList(string list) =>
        TypedResults.Problem(
            title: "Not found",
            detail: $"'{list}' is not a list. Use {CodedLists.ActionTypes}, {CodedLists.ResolvedReasons}, {CodedLists.CantResolveReasons} or {CodedLists.ActionCategories}.",
            statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> List(
        string list,
        ICleanseDispatcher dispatcher,
        CancellationToken cancellationToken,
        bool activeOnly = false)
    {
        if (!CodedLists.TryParse(list, out var parsed))
        {
            return UnknownList(list);
        }

        var result = await dispatcher.QueryAsync(new ListCodedValuesQuery(parsed, activeOnly), cancellationToken);
        return result.ToHttpResult();
    }

    private static async Task<IResult> Add(
        string list,
        AddCodedValueRequest request,
        HttpContext context,
        ICleanseDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (!CodedLists.TryParse(list, out var parsed))
        {
            return UnknownList(list);
        }

        var actor = await ActingUser.ResolveAsync(context, cancellationToken);
        if (actor.IsFailure)
        {
            return actor.Error.ToProblem();
        }

        var result = await dispatcher.SendAsync(
            new AddCodedValueCommand(parsed, request.Name, actor.Value, request.CategoryId), cancellationToken);
        return result.ToHttpResult(value => TypedResults.Created($"/v1/lists/{value.List}", value));
    }

    private static async Task<IResult> SetActive(
        string list,
        Guid id,
        SetCodedValueActiveRequest request,
        HttpContext context,
        ICleanseDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (!CodedLists.TryParse(list, out var parsed))
        {
            return UnknownList(list);
        }

        var actor = await ActingUser.ResolveAsync(context, cancellationToken);
        if (actor.IsFailure)
        {
            return actor.Error.ToProblem();
        }

        var result = await dispatcher.SendAsync(
            new SetCodedValueActiveCommand(parsed, id, request.IsActive!.Value, actor.Value), cancellationToken);
        return result.ToHttpResult();
    }

    private static async Task<IResult> SetCategory(
        string list,
        Guid id,
        SetCodedValueCategoryRequest request,
        HttpContext context,
        ICleanseDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (!CodedLists.TryParse(list, out var parsed))
        {
            return UnknownList(list);
        }

        var actor = await ActingUser.ResolveAsync(context, cancellationToken);
        if (actor.IsFailure)
        {
            return actor.Error.ToProblem();
        }

        var result = await dispatcher.SendAsync(
            new SetCodedValueCategoryCommand(parsed, id, request.CategoryId, actor.Value), cancellationToken);
        return result.ToHttpResult();
    }
}
