using Cleanse.Core.Abstractions;
using Cleanse.Core.Domain;

namespace Cleanse.Core.Commands.Imports;

/// <summary>
/// The action types SPOL's contact dates are recorded as: Phone call for the 1st, 2nd and 3rd
/// contact dates, and Letter sent for the letter or email date. An import adds either one that is
/// missing, with no category, and never renames one or switches it on or off.
/// </summary>
internal static class SpolActionTypes
{
    public const string PhoneCall = "Phone call";

    public const string LetterSent = "Letter sent";

    public static string NameOf(HistoryActionType type) => type switch
    {
        HistoryActionType.PhoneCall => PhoneCall,
        HistoryActionType.LetterSent => LetterSent,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "SPOL records only calls and letters.")
    };

    /// <summary>
    /// Finds each type, adding any that is missing, and audits the adding against <paramref name="actor"/>.
    /// Returns the types, and the names of those it added.
    /// </summary>
    public static async Task<(IReadOnlyDictionary<HistoryActionType, CodedValue> Types, IReadOnlyList<string> Added)> EnsureAsync(
        ICodedValueStore store,
        IAuditStore audit,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var types = await store.ListAsync(CodedList.ActionType, cancellationToken);
        var found = new Dictionary<HistoryActionType, CodedValue>();
        var added = new List<string>();

        foreach (var kind in new[] { HistoryActionType.PhoneCall, HistoryActionType.LetterSent })
        {
            var name = NameOf(kind);
            var type = Pick(types, name);
            if (type is null)
            {
                var created = CodedValue.Create(CodedList.ActionType, name, now).Value;
                if (await store.AddAsync(created, cancellationToken))
                {
                    type = created;
                    added.Add(created.Name);
                    await audit.AppendAsync(
                        AuditEntry.ForCodedValue(
                            created.Id,
                            new IssueChange(
                                AuditEventKind.CodedValueAdded,
                                [
                                    new AuditChange(nameof(CodedValue.List), null, created.List.ToWire()),
                                    new AuditChange(nameof(CodedValue.Name), null, created.Name)
                                ]),
                            actor,
                            now),
                        cancellationToken);
                }
                else
                {
                    // Added by someone else since the list was read.
                    type = Pick(await store.ListAsync(CodedList.ActionType, cancellationToken), name)
                           ?? throw new InvalidOperationException($"The action type '{name}' could not be added.");
                }
            }

            found[kind] = type;
        }

        return (found, added);
    }

    /// <summary>The one with no category if there is one, as a name is unique among those; otherwise the oldest.</summary>
    private static CodedValue? Pick(IEnumerable<CodedValue> types, string name)
    {
        var key = CodedValue.KeyOf(name);
        var named = types.Where(type => type.NameKey == key).ToList();
        return named.FirstOrDefault(type => type.CategoryId is null)
               ?? named.OrderBy(type => type.CreatedAtUtc).ThenBy(type => type.Id).FirstOrDefault();
    }
}
