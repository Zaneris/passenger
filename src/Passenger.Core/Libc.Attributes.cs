using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Passenger.Core;

/// <summary>A file's extended attributes on macOS, where codesign keeps the signature of a file that is no Mach-O.</summary>
public static partial class Libc
{
    /// <summary>XATTR_NOFOLLOW: of a link itself, never of what it leads to.</summary>
    private const int OfTheLink = 1;

    /// <summary>The names of a file's or folder's extended attributes; a <see cref="Win32Exception"/> where they can't be read.</summary>
    [SupportedOSPlatform("macos")]
    public static unsafe IReadOnlyList<string> Attributes(string path)
    {
        nint length = Took(ListAttributes(path, null, 0, OfTheLink));
        if (length == 0)
        {
            return [];
        }
        byte[] names = new byte[length];
        fixed (byte* into = names)
        {
            length = Took(ListAttributes(path, into, (nuint)names.Length, OfTheLink));
        }
        return Encoding.UTF8.GetString(names, 0, (int)length).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>The value of a file's extended attribute; a <see cref="Win32Exception"/> where it has none or it can't be read.</summary>
    [SupportedOSPlatform("macos")]
    public static unsafe byte[] Attribute(string path, string name)
    {
        byte[] value;
        fixed (byte* named = (byte[])[.. Encoding.UTF8.GetBytes(name), 0])
        {
            value = new byte[Took(MacExtendedAttribute(path, named, null, 0, 0, OfTheLink))];
            fixed (byte* into = value)
            {
                nint length = Took(MacExtendedAttribute(path, named, into, (nuint)value.Length, 0, OfTheLink));
                return length == value.Length ? value : value[..(int)length];
            }
        }
    }

    /// <summary>Gives a file an extended attribute; a <see cref="Win32Exception"/> where it is refused.</summary>
    [SupportedOSPlatform("macos")]
    public static unsafe void SetAttribute(string path, string name, ReadOnlySpan<byte> value)
    {
        fixed (byte* from = value)
        {
            Took(SetAttribute(path, name, from, (nuint)value.Length, 0, OfTheLink));
        }
    }

    private static nint Took(nint answered) => answered >= 0 ? answered : throw new Win32Exception(Marshal.GetLastPInvokeError());

    [LibraryImport("libc", EntryPoint = "listxattr", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static unsafe partial nint ListAttributes(string path, byte* names, nuint size, int options);

    [LibraryImport("libc", EntryPoint = "setxattr", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static unsafe partial int SetAttribute(string path, string name, byte* value, nuint size, uint position, int options);
}
