using System.Globalization;
using System.Text;

namespace Passenger.AotLinker.Build;

/// <summary>The objects in a static library (.lib), an archive as Microsoft's PE format documents it.</summary>
internal static class NativeLibrary
{
    private const int HeaderLength = 60;

    private static ReadOnlySpan<byte> Magic => "!<arch>\n"u8;

    /// <summary>Each object's bytes, in turn; none for a file that is no such library. The entry a DLL's import library has for a name is no object.</summary>
    public static IEnumerable<byte[]> Members(byte[] library)
    {
        if (!library.AsSpan().StartsWith(Magic))
        {
            yield break;
        }
        for (int at = Magic.Length; at + HeaderLength <= library.Length;)
        {
            string name = Encoding.ASCII.GetString(library, at, 16).Trim();
            int length = int.Parse(Encoding.ASCII.GetString(library, at + 48, 10).Trim(), CultureInfo.InvariantCulture);
            // "/", "//" and what begins "/<" are the archive's own lists; "/123" is a name kept in one of them.
            if (!name.StartsWith('/') || (name.Length > 1 && char.IsAsciiDigit(name[1])))
            {
                yield return library[(at + HeaderLength)..(at + HeaderLength + length)];
            }
            at += HeaderLength + length + (length & 1);
        }
    }
}
