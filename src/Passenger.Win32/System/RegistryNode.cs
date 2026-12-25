using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>A key of the registry with its values and the keys below it. Letters' case tells no two names apart; keys are listed by their names, values as they
/// were first written.</summary>
internal sealed class RegistryNode(string name)
{
    public string Name { get; } = name;

    /// <summary>Whether it is kept in no file (REG_OPTION_VOLATILE): it is gone once the program ends.</summary>
    public bool IsPassing { get; init; }

    public SortedDictionary<string, RegistryNode> Below { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<RegistryValue> Values { get; } = [];

    public RegistryNode? Find(ReadOnlySpan<string> path)
    {
        RegistryNode? at = this;
        for (int i = 0; at is not null && i < path.Length; i++)
        {
            at = at.Below.GetValueOrDefault(path[i]);
        }
        return at;
    }

    /// <summary>Writes a value over the one of its name, which keeps its place and its letters.</summary>
    public void Put(RegistryValue value)
    {
        int at = IndexOf(value.Name);
        if (at < 0)
        {
            Values.Add(value);
        }
        else
        {
            Values[at] = value with { Name = Values[at].Name };
        }
    }

    public bool Remove(string value)
    {
        int at = IndexOf(value);
        if (at >= 0)
        {
            Values.RemoveAt(at);
        }
        return at >= 0;
    }

    private int IndexOf(string value) => Values.FindIndex(each => each.IsNamed(value));

    /// <summary>Takes over the keys kept in no file from what it was before it was read again.</summary>
    public void TakePassing(RegistryNode before)
    {
        foreach (RegistryNode each in before.Below.Values)
        {
            if (Below.TryGetValue(each.Name, out RegistryNode? here))
            {
                here.TakePassing(each);
            }
            else if (each.IsPassing)
            {
                Below[each.Name] = each;
            }
        }
    }
}

/// <summary>A value of a key: its name, empty for the key's own; its kind, as Windows numbers them; and its bytes as the program gave them.</summary>
internal sealed record RegistryValue(string Name, int Kind, byte[] Bytes)
{
    public const int Text = 1, Expands = 2, Binary = 3, Number = 4, Texts = 7;

    public static RegistryValue Of(string name, string text) => new(name, Text, MemoryMarshal.AsBytes((text + '\0').AsSpan()).ToArray());

    public static RegistryValue Of(string name, int number) => new(name, Number, BitConverter.GetBytes(number));

    public bool IsNamed(string name) => string.Equals(Name, name, StringComparison.OrdinalIgnoreCase);
}
