using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Passenger.Debugger.ExpressionEvaluator.Compiler;

/// <summary>The names the Visual Basic compiler makes that begin with a sign C# reads in none, spelled so an expression can
/// hold them: <c>$VB$Local_amount</c> as <c>_VB_Local_amount</c>. The compiler an expression goes to is given a copy of the
/// module's metadata that spells them so, each as long as it was, and what it emits names the module's own again.</summary>
internal static class SpelledNames
{
    private static readonly string[] Prefixes = ["$VB$", "$STATIC$"];

    /// <summary>A name as an expression holds it; any but such a one as it is.</summary>
    public static string Of(string name) => Prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)) ? name.Replace('$', '_') : name;

    /// <summary>A module's metadata with such names spelled so, in an array that stays where it is; null where it holds none.</summary>
    public static unsafe byte[]? In(nint metadata, int size)
    {
        ReadOnlySpan<byte> read = new((void*)metadata, size);
        MetadataReader reader = new((byte*)metadata, size);
        int heap = reader.GetHeapMetadataOffset(HeapIndex.String);
        ReadOnlySpan<byte> names = read.Slice(heap, reader.GetHeapSize(HeapIndex.String));
        if (names.IndexOf("\0$VB$"u8) < 0 && names.IndexOf("\0$STATIC$"u8) < 0)
        {
            return null;
        }
        byte[] spelled = GC.AllocateUninitializedArray<byte>(size, pinned: true);
        read.CopyTo(spelled);
        for (int at = 0; at < names.Length;)
        {
            int length = names[at..].IndexOf((byte)0) is >= 0 and int end ? end : names.Length - at;
            ReadOnlySpan<byte> name = names.Slice(at, length);
            if (name.StartsWith("$VB$"u8) || name.StartsWith("$STATIC$"u8))
            {
                spelled.AsSpan(heap + at, length).Replace((byte)'$', (byte)'_');
            }
            at += length + 1;
        }
        return spelled;
    }
}

/// <summary>The metadata modules changed by Hot Reload are compiled against, one copy for each update however many modules are evaluated
/// in: compilations kept hold bare pointers into it.</summary>
internal sealed class SpelledUpdates
{
    private readonly Dictionary<byte[], byte[]> held = new(ReferenceEqualityComparer.Instance);

    /// <summary>An updated module's metadata, pinned, as <see cref="SpelledNames"/> spells it, held until <see cref="Clear"/>.</summary>
    public byte[] Of(byte[] updated)
    {
        if (!held.TryGetValue(updated, out byte[]? spelled))
        {
            held.Add(updated, spelled = SpelledNames.In(System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(updated, 0), updated.Length) ?? updated);
        }
        return spelled;
    }

    public void Clear() => held.Clear();
}
