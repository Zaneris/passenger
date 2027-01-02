using System.Buffers;
using System.Text;

namespace Passenger.Workspace;

/// <summary>The names the native AOT compiler gives what its graph tells of ("Dapper_Dapper_SqlMapper__Query_1&lt;App_Plant&gt;"):
/// an assembly's, then a type's and a member's with '_' for whatever isn't a letter or a digit, a type's own between them
/// only where a type is meant. A name is held as a key of what stays the same however it is written: without its assembly,
/// its type arguments and the number that tells it from another of the name, so overloads share one.</summary>
internal static class AotNames
{
    private static readonly SearchValues<byte> Ends = SearchValues.Create(" ,)"u8);

    /// <summary>What stands before the name of the type or member a node is of: its code, its dictionary of type arguments, its
    /// statics, a call through an interface.</summary>
    private static readonly byte[][] Before =
        [.. new[] { "Tentative instance method: ", "Tentative method: ", "__GenericDict_", "__DispatchCell_", "__RuntimeMethodHandle_", "__fatpointer_", "__GetGCStaticBase_", "__GetNonGCStaticBase_",
            "__NONGCSTATICS", "__GCSTATICS", "__DelegateCtor_S_P_CoreLib_System_Delegate__InitializeClosedInstance__" }.Select(Encoding.UTF8.GetBytes)];

    /// <summary>What begins a call of a virtual member, whose name is written as a finding's is, its assembly in brackets.</summary>
    private static readonly byte[] Virtual = "VirtualMethodUse ["u8.ToArray();

    /// <summary>A node's label from its assembly's name on.</summary>
    public static ReadOnlySpan<byte> Named(ReadOnlySpan<byte> label)
    {
        foreach (byte[] before in Before)
        {
            if (label.StartsWith(before))
            {
                label = label[before.Length..];
                break;
            }
        }
        return label.StartsWith("_ZTV"u8) ? label[4..].TrimStart("0123456789"u8) : label;
    }

    /// <summary>The key of the member a call of a virtual one names; null for any other node.</summary>
    public static ulong? VirtualCall(ReadOnlySpan<byte> label)
    {
        if (!label.StartsWith(Virtual) || label.IndexOf((byte)']') is not (> 0 and int assembly))
        {
            return null;
        }
        string name = Encoding.UTF8.GetString(label[(assembly + 1)..]);
        name = name[..(name.IndexOf('(', StringComparison.Ordinal) is >= 0 and int end ? end : name.Length)];
        int depth = 0, dot = -1;
        for (int i = 0; i < name.Length; i++)
        {
            depth += name[i] == '<' ? 1 : name[i] == '>' ? -1 : 0;
            dot = depth == 0 && name[i] == '.' ? i : dot;
        }
        return dot <= 0 ? null : OfMember(Bare(name[..dot]), Bare(name[(dot + 1)..]));
    }

    /// <summary>A name without the type arguments in it.</summary>
    private static string Bare(string name)
    {
        StringBuilder bare = new(name.Length);
        int depth = 0;
        foreach (char each in name)
        {
            depth += each == '<' ? 1 : 0;
            if (depth == 0)
            {
                bare.Append(each);
            }
            depth -= each == '>' ? 1 : 0;
        }
        return bare.ToString();
    }

    /// <summary>A name as the compiler writes it.</summary>
    public static string Written(string name) => string.Create(name.Length, name, static (written, from) =>
    {
        for (int i = 0; i < written.Length; i++)
        {
            written[i] = char.IsAsciiLetterOrDigit(from[i]) ? from[i] : '_';
        }
    });

    /// <summary>An assembly's name as the compiler writes it, which cuts .NET's own private ones short.</summary>
    public static string OfAssembly(string name) => Written(name.StartsWith("System.Private.", StringComparison.Ordinal) ? "S.P." + name["System.Private.".Length..] : name);

    /// <summary>A member's key, by its type's full name, nested types apart by any sign, and its own.</summary>
    public static ulong OfMember(string type, string member) => Key(Encoding.UTF8.GetBytes($"{Written(type)}__{Written(member)}"));

    /// <summary>A type's key.</summary>
    public static ulong OfType(string type) => Key(Encoding.UTF8.GetBytes(Written(type)));

    /// <summary>The key of a name without its assembly, up to its end or what is said after it: FNV-1a, a type's arguments and
    /// the last number passed over.</summary>
    public static ulong Key(ReadOnlySpan<byte> name)
    {
        const ulong Prime = 1099511628211;
        ulong hash = 14695981039346656037, beforeNumber = hash;
        int depth = 0;
        // What the name's end is, once a '_' came and nothing but digits since.
        bool numbered = false;
        foreach (byte each in name)
        {
            if (each == (byte)'<')
            {
                depth++;
            }
            else if (each == (byte)'>')
            {
                depth--;
            }
            else if (depth == 0)
            {
                if (Ends.Contains(each))
                {
                    break;
                }
                if (each == (byte)'_')
                {
                    (beforeNumber, numbered) = (hash, true);
                }
                else if (!char.IsAsciiDigit((char)each))
                {
                    numbered = false;
                }
                hash = (hash ^ each) * Prime;
            }
        }
        return numbered ? beforeNumber : hash;
    }
}
