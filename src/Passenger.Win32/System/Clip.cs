using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>FORMATETC: a format of the clipboard's by its number, and in what it is wanted.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ClipFormat
{
    public const ushort Text = 1, OemText = 7, UnicodeText = 13;
    public const uint InMemory = 1, Content = 1;

    public ushort Format;
    public nint Device;
    public uint Aspect;
    public int Index;
    public uint Kinds;
}

/// <summary>STGMEDIUM: what an object hands over, and who lets go of it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ClipMedium
{
    public uint Kind;
    public nint Memory;
    public nint Holder;
}

/// <summary>The clipboard, which every program shares: what the program puts there goes to the system's as its text, and what another put there since
/// is what the program gets. Without a system it is the program's own. What stands on it is never said to a log.</summary>
internal static unsafe class Clip
{
    private static readonly Lock Gate = new();

    /// <summary>The object the program put there last, and the text of it the system was given.</summary>
    private static nint held;
    private static string? given;

    /// <summary>The text there now; null where there is none.</summary>
    public static string? Text
    {
        get
        {
            lock (Gate)
            {
                return WindowSystem.It is { } system ? system.ClipText() : given;
            }
        }
    }

    public static void Put(string text)
    {
        nint made;
        if (ComCalls.Made(new ClippedText(text), typeof(IDataHeld).GUID, &made) == Results.Ok)
        {
            Hold(made, text);
            Marshal.Release(made);
        }
    }

    /// <summary>Holds an object of the program's from now on, or nothing.</summary>
    public static void Hold(nint data, string? text)
    {
        nint before;
        lock (Gate)
        {
            if (data != 0)
            {
                Marshal.AddRef(data);
            }
            (before, held, given) = (held, data, text);
            WindowSystem.It?.PutClip(text);
        }
        if (before != 0)
        {
            Marshal.Release(before);
        }
    }

    /// <summary>The object there, to be let go of: the program's own while the system still has what that gave it.</summary>
    public static int Get(nint* data)
    {
        string? now = Text;
        lock (Gate)
        {
            if (held != 0 && now == given)
            {
                Marshal.AddRef(held);
                *data = held;
                return Results.Ok;
            }
        }
        return ComCalls.Made(now is null ? new NothingClipped() : new ClippedText(now), typeof(IDataHeld).GUID, data);
    }

    public static bool IsHeld(nint data)
    {
        string? now = Text;
        lock (Gate)
        {
            return data != 0 && data == held && now == given;
        }
    }

    /// <summary>The text an object of the program's gives, asked as another program would.</summary>
    public static string? TextOf(nint data)
    {
        const int GetData = 3, QueryGetData = 5;
        ClipFormat wanted = new() { Format = ClipFormat.UnicodeText, Aspect = ClipFormat.Content, Index = -1, Kinds = ClipFormat.InMemory };
        nint* table = *(nint**)data;
        ClipMedium medium = default;
        if (((delegate* unmanaged<nint, ClipFormat*, int>)table[QueryGetData])(data, &wanted) != Results.Ok
            || ((delegate* unmanaged<nint, ClipFormat*, ClipMedium*, int>)table[GetData])(data, &wanted, &medium) != Results.Ok)
        {
            return null;
        }
        string? text = medium.Kind == ClipFormat.InMemory && medium.Memory != 0 ? TextIn((char*)KernelCalls.GlobalLock(medium.Memory), (int)KernelCalls.GlobalSize(medium.Memory) / sizeof(char)) : null;
        Release(&medium);
        return text;
    }

    private static string TextIn(char* from, int most)
    {
        ReadOnlySpan<char> all = new(from, most);
        int ends = all.IndexOf('\0');
        return new string(ends < 0 ? all : all[..ends]);
    }

    public static void Release(ClipMedium* medium)
    {
        if (medium->Holder != 0)
        {
            Marshal.Release(medium->Holder);
        }
        else if (medium->Kind == ClipFormat.InMemory && medium->Memory != 0)
        {
            KernelCalls.GlobalFree(medium->Memory);
        }
        *medium = default;
    }
}

/// <summary>Text on the clipboard, as an object of COM's: in two bytes a letter, or in one for programs that ask for that.</summary>
[GeneratedComClass]
internal sealed unsafe partial class ClippedText(string text) : IDataHeld
{
    private static readonly ushort[] Formats = [ClipFormat.UnicodeText, ClipFormat.Text, ClipFormat.OemText];

    private static bool Has(ClipFormat* asked) => (asked->Kinds & ClipFormat.InMemory) != 0 && Formats.Contains(asked->Format);

    public int GetData(nint format, nint into)
    {
        const uint Zeroed = 0x40;
        ClipFormat* asked = (ClipFormat*)format;
        ClipMedium* medium = (ClipMedium*)into;
        *medium = default;
        if (!Has(asked))
        {
            return Results.NoFormat;
        }
        bool isWide = asked->Format == ClipFormat.UnicodeText;
        byte[] bytes = (isWide ? System.Text.Encoding.Unicode : System.Text.Encoding.Latin1).GetBytes(text);
        medium->Memory = KernelCalls.GlobalAlloc(Zeroed, (nuint)(bytes.Length + sizeof(char)));
        bytes.CopyTo(new Span<byte>((void*)medium->Memory, bytes.Length));
        medium->Kind = ClipFormat.InMemory;
        return Results.Ok;
    }

    public int GetDataHere(nint format, nint into) => Results.NoFormat;

    public int QueryGetData(nint format) => Has((ClipFormat*)format) ? Results.Ok : Results.NoFormat;

    public int GetCanonicalFormat(nint format, nint into) => Results.NotImplemented;

    public int SetData(nint format, nint data, int release) => Results.NotImplemented;

    public int EnumFormats(uint direction, out nint formats)
    {
        const uint Get = 1;
        nint made = 0;
        int came = direction == Get ? ComCalls.Made(new ClipFormats(Formats, 0), typeof(IClipFormats).GUID, &made) : Results.NotImplemented;
        formats = made;
        return came;
    }

    public int Advise(nint format, uint flags, nint sink, out uint connection)
    {
        connection = 0;
        return Results.NoAdvise;
    }

    public int Unadvise(uint connection) => Results.NoAdvise;

    public int EnumAdvise(out nint advised)
    {
        advised = 0;
        return Results.NoAdvise;
    }
}

/// <summary>IEnumFORMATETC, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("00000103-0000-0000-C000-000000000046")]
internal unsafe partial interface IClipFormats
{
    [PreserveSig]
    int Next(uint count, ClipFormat* into, uint* got);

    [PreserveSig]
    int Skip(uint count);

    [PreserveSig]
    int Reset();

    [PreserveSig]
    int Clone(nint* made);
}

[GeneratedComClass]
internal sealed unsafe partial class ClipFormats(ushort[] formats, int at) : IClipFormats
{
    private int next = at;

    public int Next(uint count, ClipFormat* into, uint* got)
    {
        uint given = 0;
        for (; given < count && next < formats.Length; given++, next++)
        {
            into[given] = new ClipFormat { Format = formats[next], Aspect = ClipFormat.Content, Index = -1, Kinds = ClipFormat.InMemory };
        }
        if (got != null)
        {
            *got = given;
        }
        return given == count ? Results.Ok : Results.False;
    }

    public int Skip(uint count)
    {
        next = (int)Math.Min(formats.Length, next + (long)count);
        return next < formats.Length ? Results.Ok : Results.False;
    }

    public int Reset()
    {
        next = 0;
        return Results.Ok;
    }

    public int Clone(nint* made) => ComCalls.Made(new ClipFormats(formats, next), typeof(IClipFormats).GUID, made);
}
