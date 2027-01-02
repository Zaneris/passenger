using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Passenger.Core;

namespace Passenger.App.State;

/// <summary>Joins what the person arranged for a folder in the state folder with what its .passenger holds, each kind of
/// document by its own rule (<see cref="IStateDocument{TSelf}.Joined"/>), and says what it could not join. Of three: the
/// person's own, the .passenger's (shared) and the person's own as it last moved in (last, the defaults before the first):
/// what stands as it did then is no change of the person's, and what they took away since goes from the .passenger too,
/// where nobody changed it there. Any thread.</summary>
public sealed class Joining
{
    private readonly List<(Words Name, Words Put)> beside = [];
    private readonly List<Words> stays = [];

    /// <summary>The names of the .passenger's run configurations put beside the person's, each with the one it goes by there.</summary>
    public Dictionary<string, string> Renamed { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What a window says of it: the .passenger's put beside the person's of the same name, then what stays as the
    /// person has it; none where all joined.</summary>
    public IReadOnlyList<Words> Said =>
    [
        .. beside.Count == 0 ? (Words[])[] : [StateWords.PutBeside(names: Plural.Listed([.. beside.Select(b => b.Name)]), put: Plural.Listed([.. beside.Select(b => b.Put)]), count: beside.Count)],
        .. stays.Count == 0 ? (Words[])[] : [StateWords.StaysYours(Plural.Listed(stays))],
    ];

    /// <summary>The name the .passenger's entry of a name the person has too goes by beside it, none of <paramref name="taken"/>,
    /// which it joins.</summary>
    public string PutBeside(string name, ISet<string> taken)
    {
        string wanted = StateWords.SharedName(Words.Verbatim(name)).Shown;
        string put = wanted;
        for (int number = 2; !taken.Add(put); number++)
        {
            put = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{wanted} {number}");
        }
        beside.Add((Words.Verbatim(name), Words.Verbatim(put)));
        return put;
    }

    /// <summary>What the .passenger has otherwise and could not be put beside the person's, which stays.</summary>
    public void Stays(Words what) => stays.Add(what);

    /// <summary>Whether two values are kept alike.</summary>
    public static bool Same<T>(T one, T other) =>
        JsonNode.DeepEquals(JsonSerializer.SerializeToNode(one, StateFile.Options), JsonSerializer.SerializeToNode(other, StateFile.Options));

    /// <summary>One value: the person's where they changed it, else the .passenger's.</summary>
    public static T Value<T>(T own, T shared, T last) => Same(own, last) ? shared : own;

    /// <summary>Entries told apart by a key: the person's in their order, then those the .passenger alone has. One both changed
    /// is the person's, <paramref name="both"/> told of the two.</summary>
    public static List<T> Entries<T, TKey>(IEnumerable<T> own, IEnumerable<T> shared, IEnumerable<T> last, Func<T, TKey> key,
        IEqualityComparer<TKey>? comparer = null, Action<T, T>? both = null)
        where TKey : notnull
    {
        Dictionary<TKey, T> theirs = ByKey(shared);
        Dictionary<TKey, T> before = ByKey(last);
        HashSet<TKey> mine = new(comparer);
        List<T> joined = [];
        foreach (T entry in own.Where(e => mine.Add(key(e))))
        {
            bool there = theirs.TryGetValue(key(entry), out T? their);
            bool was = before.TryGetValue(key(entry), out T? moved);
            if (was && Same(entry, moved))
            {
                if (there)
                {
                    joined.Add(their!);
                }
                continue;
            }
            joined.Add(entry);
            if (there && !Same(entry, their) && !(was && Same(their, moved)))
            {
                both?.Invoke(entry, their!);
            }
        }
        foreach (T entry in theirs.Values.Where(e => mine.Add(key(e))))
        {
            if (!before.TryGetValue(key(entry), out T? taken) || !Same(entry, taken))
            {
                joined.Add(entry);
            }
        }
        return joined;

        Dictionary<TKey, T> ByKey(IEnumerable<T> entries)
        {
            Dictionary<TKey, T> found = new(comparer);
            foreach (T entry in entries)
            {
                found.TryAdd(key(entry), entry);
            }
            return found;
        }
    }

    /// <summary>A set's members, as <see cref="Entries{T, TKey}(IEnumerable{T}, IEnumerable{T}, IEnumerable{T}, Func{T, TKey}, IEqualityComparer{TKey}?, Action{T, T}?)"/> joins entries.</summary>
    public static List<string> Members(IEnumerable<string> own, IEnumerable<string> shared, IEnumerable<string> last) =>
        Entries(own, shared, last, m => m, StringComparer.Ordinal);

    /// <summary>A dictionary's entries, each value whole.</summary>
    public static Dictionary<string, T> Entries<T>(Dictionary<string, T> own, Dictionary<string, T> shared, Dictionary<string, T> last, Action<string, T, T>? both = null) =>
        Entries(own, shared, last, e => e.Key, own.Comparer, both is null ? null : (mine, theirs) => both(mine.Key, mine.Value, theirs.Value))
            .ToDictionary(e => e.Key, e => e.Value, own.Comparer);

    /// <summary>A document no rule of its own joins: each member by itself, a dictionary's entries and a set's members
    /// (<see cref="IStateDocument{TSelf}.Sets"/>) apart, any other whole.</summary>
    public static T Whole<T>(T own, T shared, T last) where T : class, IStateDocument<T>, new()
    {
        JsonObject mine = Node(own);
        JsonObject theirs = Node(shared);
        JsonObject before = Node(last);
        HashSet<string> sets = [.. T.Sets.Select(s => StateFile.Options.PropertyNamingPolicy?.ConvertName(s) ?? s)];
        JsonObject joined = [];
        foreach (JsonPropertyInfo member in StateFile.Options.GetTypeInfo(typeof(T)).Properties)
        {
            (JsonNode? own, JsonNode? shared, JsonNode? last) at = (mine[member.Name], theirs[member.Name], before[member.Name]);
            joined[member.Name] = at.own is JsonArray ours && at.shared is JsonArray others && sets.Contains(member.Name)
                    ? new JsonArray([.. Entries(ours, others, at.last as JsonArray ?? [], m => m?.ToJsonString() ?? string.Empty).Select(m => m?.DeepClone())])
                : at.own is JsonObject entries && at.shared is JsonObject their && IsDictionary(member.PropertyType)
                    ? new JsonObject(Entries(entries, their, at.last as JsonObject ?? [], e => e.Key).Select(e => KeyValuePair.Create(e.Key, e.Value?.DeepClone())))
                : (JsonNode.DeepEquals(at.own, at.last) ? at.shared : at.own)?.DeepClone();
        }
        return (joined.Deserialize<T>(StateFile.Options) ?? new T()).Clamped();

        static JsonObject Node(T value) => (JsonObject)JsonSerializer.SerializeToNode(value, StateFile.Options)!;

        static bool IsDictionary(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>);
    }
}
