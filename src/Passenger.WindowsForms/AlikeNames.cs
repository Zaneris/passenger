using System.Diagnostics;

namespace Passenger.WindowsForms;

/// <summary>A folder's names, each found by one in any letter case; of several alike always the first by ordinal.</summary>
[DebuggerNonUserCode]
internal sealed class AlikeNames
{
    private readonly Dictionary<string, string> first = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names that are not the only one of theirs.</summary>
    private readonly Dictionary<string, SortedSet<string>> several = new(StringComparer.OrdinalIgnoreCase);

    public string? Alike(string name) => first.GetValueOrDefault(name);

    public void Add(string name)
    {
        if (first.TryAdd(name, name) || first[name] == name)
        {
            return;
        }
        if (!several.TryGetValue(name, out SortedSet<string>? all))
        {
            several[name] = all = new SortedSet<string>(StringComparer.Ordinal) { first[name] };
        }
        all.Add(name);
        first[name] = all.Min!;
    }

    public void Remove(string name)
    {
        if (several.TryGetValue(name, out SortedSet<string>? all))
        {
            all.Remove(name);
            first[name] = all.Min!;
            if (all.Count == 1)
            {
                several.Remove(name);
            }
        }
        else if (first.GetValueOrDefault(name) == name)
        {
            first.Remove(name);
        }
    }
}
