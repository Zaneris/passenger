using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>FORMATETC: a format of the clipboard's by its number, and in what it is wanted.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ClipFormat
{
    public const ushort Text = 1, Bitmap = 2, OemText = 7, UnicodeText = 13, Files = 15, Locale = 16;
    public const uint InMemory = 1, AsPicture = 16, Content = 1;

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

/// <summary>What lies on the clipboard, as every system has it: text, a picture, files by where they are on this system; and what else, format by format.</summary>
internal sealed record Clipped(string? Text, SKBitmap? Picture = null, IReadOnlyList<string>? Files = null, IReadOnlyList<ClippedFormat>? Formats = null)
{
    public bool IsEmpty => this is { Text: null, Picture: null, Files: null, Formats: null };
}

/// <summary>The clipboard, which every program shares: what the program puts there goes to the system's, and what another put there since is what the
/// program gets. Without a system it is the program's own. What stands on it is never said to a log.</summary>
internal static unsafe class Clip
{
    private static readonly Lock Gate = new();

    /// <summary>The object the program put there last, and what of it the system was given.</summary>
    private static nint held;
    private static Clipped? given;

    /// <summary>What is there now: the program's own, or what another put there since, its text alone where nothing else is asked for.</summary>
    private static (bool IsOurs, Clipped? Now) Now(bool textAlone) => WindowSystem.It is { } system ? system.Clip(textAlone) : (true, given);

    /// <summary>The text there now; null where there is none.</summary>
    public static string? Text
    {
        get
        {
            lock (Gate)
            {
                return Now(textAlone: true) is { IsOurs: false } others ? others.Now?.Text : given?.Text;
            }
        }
    }

    /// <summary>The rich text (RTF) there now; null where there is none.</summary>
    public static string? Rich
    {
        get
        {
            lock (Gate)
            {
                IReadOnlyList<ClippedFormat>? all = Now(textAlone: false) is { IsOurs: false } others ? others.Now?.Formats : given?.Formats;
                return all?.FirstOrDefault(each => each.Name == ClippedFormat.Rich) is { } rich ? System.Text.Encoding.Latin1.GetString(rich.Bytes).TrimEnd('\0') : null;
            }
        }
    }

    public static void Put(string text) => Put(new Clipped(text));

    public static void Put(Clipped holds)
    {
        nint made;
        if (ComCalls.Made(new ClippedData(holds), typeof(IDataHeld).GUID, &made) == Results.Ok)
        {
            Hold(made, holds);
            Marshal.Release(made);
        }
    }

    /// <summary>Holds an object of the program's from now on, or nothing.</summary>
    public static void Hold(nint data, Clipped? holds)
    {
        nint before;
        lock (Gate)
        {
            if (data != 0)
            {
                Marshal.AddRef(data);
            }
            (before, held, given) = (held, data, holds);
            WindowSystem.It?.PutClip(holds);
        }
        if (before != 0)
        {
            Marshal.Release(before);
        }
        ClipboardCalls.Changed();
    }

    /// <summary>One format of what is there, in memory or as a picture; whether there is such a one.</summary>
    public static bool Give(ushort format, ClipMedium* medium)
    {
        nint data;
        *medium = default;
        if (Get(&data) != Results.Ok)
        {
            return false;
        }
        bool gave = Asks(data, format, format == ClipFormat.Bitmap ? ClipFormat.AsPicture : ClipFormat.InMemory, medium);
        if (!gave && ClippedTexts.Kinds.Contains(format) && Text is { } text)
        {
            (medium->Kind, medium->Memory, gave) = (ClipFormat.InMemory, ClippedTexts.Written(format, text), true);
        }
        Marshal.Release(data);
        return gave;
    }

    /// <summary>Every format there, by its number, and how a copy of it is made.</summary>
    public static List<(ushort Format, uint Kind, Func<nint> Make)> Copied()
    {
        nint data;
        if (Get(&data) != Results.Ok)
        {
            return [];
        }
        List<(ushort, uint, Func<nint>)> all = CopyOf(data);
        Marshal.Release(data);
        return all;
    }

    /// <summary>The formats there by their numbers, and those the system makes of a text by itself.</summary>
    public static IEnumerable<uint> Formats() => ClippedTexts.Whole(Copied()).Select(each => (uint)each.Format).Distinct();

    /// <summary>The object there, to be let go of: the program's own while the system still has what that gave it.</summary>
    public static int Get(nint* data)
    {
        Clipped? others;
        lock (Gate)
        {
            (bool isOurs, others) = Now(textAlone: false);
            if (isOurs && held != 0)
            {
                Marshal.AddRef(held);
                *data = held;
                return Results.Ok;
            }
        }
        return ComCalls.Made(others is null ? new NothingClipped() : new ClippedData(others), typeof(IDataHeld).GUID, data);
    }

    public static bool IsHeld(nint data)
    {
        lock (Gate)
        {
            return data != 0 && data == held && Now(textAlone: true).IsOurs;
        }
    }

    /// <summary>What is there stays as it is now, whatever becomes of the program's object: a copy of all it gives takes its place. An app copies a picture
    /// so, and lets go of that.</summary>
    public static void Flush()
    {
        nint copied, before;
        lock (Gate)
        {
            before = held;
        }
        if (before == 0 || ComCalls.Made(new ClippedData(CopyOf(before), saysAll: false), typeof(IDataHeld).GUID, &copied) != Results.Ok)
        {
            return;
        }
        lock (Gate)
        {
            // Another thread of the program's may have put something else there meanwhile.
            (held, copied) = held == before ? (copied, before) : (held, copied);
        }
        Marshal.Release(copied);
    }

    /// <summary>Each format an object of the program's has in memory or as a picture, made now.</summary>
    private static List<(ushort, uint, Func<nint>)> CopyOf(nint data)
    {
        List<(ushort, uint, Func<nint>)> all = [];
        ClipMedium medium;
        foreach (ClipFormat format in FormatsOf(data))
        {
            ushort number = format.Format;
            if ((format.Kinds & ClipFormat.InMemory) != 0 && Asks(data, number, ClipFormat.InMemory, &medium))
            {
                byte[] bytes = BytesIn(&medium);
                all.Add((number, ClipFormat.InMemory, () => ClippedData.Written(bytes)));
                Release(&medium);
            }
            else if ((format.Kinds & ClipFormat.AsPicture) != 0 && Asks(data, number, ClipFormat.AsPicture, &medium))
            {
                if (Handles.Of<GdiBitmap>(medium.Memory) is { } drawn)
                {
                    SKBitmap picture = ImageCalls.Upright(drawn).Bitmap;
                    all.Add((number, ClipFormat.AsPicture, () => ClippedData.Pictured(picture)));
                }
                Release(&medium);
            }
            else if ((format.Kinds & (ClipFormat.InMemory | ClipFormat.AsPicture)) != 0)
            {
                // What an object says it has and then doesn't give is still said to be there, as an app's sound of no length.
                all.Add((number, ClipFormat.InMemory, () => 0));
            }
        }
        return all;
    }

    /// <summary>The formats an object says it has.</summary>
    private static List<ClipFormat> FormatsOf(nint data)
    {
        const int EnumFormats = 8, Next = 3, Get = 1;
        List<ClipFormat> all = [];
        nint formats;
        if (((delegate* unmanaged<nint, uint, nint*, int>)(*(nint**)data)[EnumFormats])(data, Get, &formats) != Results.Ok)
        {
            return all;
        }
        ClipFormat format;
        uint got;
        while (((delegate* unmanaged<nint, uint, ClipFormat*, uint*, int>)(*(nint**)formats)[Next])(formats, 1, &format, &got) == Results.Ok && got == 1)
        {
            all.Add(format);
        }
        Marshal.Release(formats);
        return all;
    }

    /// <summary>What an object of the program's gives of all the system can take, asked as another program would.</summary>
    /// <param name="own">Whether formats of the program's own are read as well as those every program knows: while something is dragged they are not, as most
    /// of that never leaves the program and is an object of its own no other could be given.</param>
    public static Clipped Read(nint data, bool own = true)
    {
        string? text = null;
        SKBitmap? picture = null;
        string[]? files = null;
        ClipMedium medium;
        if (Asks(data, ClipFormat.UnicodeText, ClipFormat.InMemory, &medium))
        {
            text = TextIn((char*)KernelCalls.GlobalLock(medium.Memory), (int)KernelCalls.GlobalSize(medium.Memory) / sizeof(char));
            Release(&medium);
        }
        foreach (ushort narrow in new[] { ClipFormat.Text, ClipFormat.OemText })
        {
            if (text is null && Asks(data, narrow, ClipFormat.InMemory, &medium))
            {
                text = ClippedTexts.Read(narrow, BytesIn(&medium));
                Release(&medium);
            }
        }
        if (Asks(data, ClipFormat.Bitmap, ClipFormat.AsPicture, &medium))
        {
            picture = Handles.Of<GdiBitmap>(medium.Memory) is { } drawn ? ImageCalls.Upright(drawn).Bitmap : null;
            Release(&medium);
        }
        if (Asks(data, ClipFormat.Files, ClipFormat.InMemory, &medium))
        {
            files = [.. Dropped.In(medium.Memory).Select(Answers.PathAt)];
            Release(&medium);
        }
        List<ClippedFormat> others = Others(data, own, picture is not null);
        return new Clipped(text, picture, files is { Length: > 0 } ? files : null, others.Count > 0 ? others : null);
    }

    /// <summary>What else an object has than text, a picture and files, in memory; what it has as something else stays the program's own, which is told.</summary>
    private static List<ClippedFormat> Others(nint data, bool own, bool pictured)
    {
        List<ClippedFormat> all = [];
        ClipMedium medium;
        foreach (ClipFormat format in FormatsOf(data))
        {
            ushort number = format.Format;
            if (IsCarried(number, pictured) || ClippedFormat.NameOf(number) is not { } name || SaidAlready.Contains(name) || (!own && name is not (ClippedFormat.Rich or ClippedFormat.Html)))
            {
                continue;
            }
            if ((format.Kinds & ClipFormat.InMemory) != 0 && Asks(data, number, ClipFormat.InMemory, &medium))
            {
                all.Add(new ClippedFormat(name, BytesIn(&medium)));
                Release(&medium);
            }
            else if (own)
            {
                Failures.Tell($"what the program copies as {(number < ClippedFormat.FirstNamed ? $"the clipboard's format {number}" : $"\"{name}\"")} is not in memory, so it stays within the program: other programs don't get it");
            }
        }
        return all;
    }

    /// <summary>Whether a format of Windows' own is one the text, the picture or the files stand for already.</summary>
    private static bool IsCarried(ushort number, bool pictured)
    {
        const ushort Palette = 9, Bits = 8, NewerBits = 17;
        return number is ClipFormat.Text or ClipFormat.OemText or ClipFormat.UnicodeText or ClipFormat.Bitmap or ClipFormat.Files or ClipFormat.Locale or Palette || (pictured && number is Bits or NewerBits);
    }

    /// <summary>Names Windows Forms gives a text, a picture and a file a second time by.</summary>
    private static readonly HashSet<string> SaidAlready = new(StringComparer.OrdinalIgnoreCase) { "System.String", "System.Drawing.Bitmap", "FileName", "FileNameW" };

    private static byte[] BytesIn(ClipMedium* medium) => new ReadOnlySpan<byte>((void*)KernelCalls.GlobalLock(medium->Memory), (int)KernelCalls.GlobalSize(medium->Memory)).ToArray();

    /// <summary>Whether it is the clipboard itself that asks an object on this thread, and not the app.</summary>
    [field: ThreadStatic]
    internal static bool IsAsking { get; private set; }

    private static bool Asks(nint data, ushort format, uint kind, ClipMedium* medium)
    {
        const int GetData = 3, QueryGetData = 5;
        ClipFormat wanted = new() { Format = format, Aspect = ClipFormat.Content, Index = -1, Kinds = kind };
        nint* table = *(nint**)data;
        *medium = default;
        IsAsking = true;
        bool gave = ((delegate* unmanaged<nint, ClipFormat*, int>)table[QueryGetData])(data, &wanted) == Results.Ok
            && ((delegate* unmanaged<nint, ClipFormat*, ClipMedium*, int>)table[GetData])(data, &wanted, medium) == Results.Ok && medium->Kind == kind && medium->Memory != 0;
        IsAsking = false;
        return gave;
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
        else if (medium->Memory != 0)
        {
            _ = medium->Kind switch { ClipFormat.InMemory => KernelCalls.GlobalFree(medium->Memory), ClipFormat.AsPicture => Contexts.DeleteObject(medium->Memory), _ => 0 };
        }
        *medium = default;
    }
}

/// <summary>Files handed over as Windows does (DROPFILES): where their names begin, and each name, the last followed by an empty one.</summary>
internal static unsafe class Dropped
{
    /// <summary>The names' beginning first, and last whether they are in two bytes a letter.</summary>
    private const int Header = 20, WideAt = 16;

    public static nint Of(IReadOnlyList<string> files)
    {
        const uint Zeroed = 0x40;
        string names = string.Concat(files.Select(file => file + '\0')) + '\0';
        nint made = KernelCalls.GlobalAlloc(Zeroed, (nuint)(Header + (names.Length * sizeof(char))));
        (*(int*)made, *(int*)(made + WideAt)) = (Header, 1);
        names.CopyTo(new Span<char>((void*)(made + Header), names.Length));
        return made;
    }

    public static List<string> In(nint memory)
    {
        List<string> files = [];
        nint at = KernelCalls.GlobalLock(memory);
        if (at == 0 || *(int*)(at + WideAt) == 0)
        {
            return files;
        }
        for (char* name = (char*)(at + *(int*)at); *name != '\0'; name += files[^1].Length + 1)
        {
            files.Add(new string(name));
        }
        return files;
    }
}

/// <summary>What lies on the clipboard as an object of COM's, each format by its number, in what it is handed over and how that is made: what another program
/// put there, or a copy of all a program's own object gave. It has a text in every kind of letters, which a copy gives but doesn't list (<c>saysAll</c>).</summary>
[GeneratedComClass]
internal sealed unsafe partial class ClippedData(IReadOnlyList<(ushort Format, uint Kind, Func<nint> Make)> formats, bool saysAll = true) : IDataHeld
{
    private readonly IReadOnlyList<(ushort Format, uint Kind, Func<nint> Make)> whole = ClippedTexts.Whole(formats);

    /// <summary>Text in every kind of letters, a picture as GDI has it, and files.</summary>
    public ClippedData(Clipped holds) : this(
    [
        .. holds.Text is not { } text ? [] : ((ushort, uint, Func<nint>)[])[(ClipFormat.UnicodeText, ClipFormat.InMemory, () => ClippedTexts.Written(ClipFormat.UnicodeText, text))],
        .. holds.Picture is not { } picture ? [] : ((ushort, uint, Func<nint>)[])[(ClipFormat.Bitmap, ClipFormat.AsPicture, () => Pictured(picture))],
        .. holds.Files is not { } files ? [] : ((ushort, uint, Func<nint>)[])[(ClipFormat.Files, ClipFormat.InMemory, () => Dropped.Of([.. files.Select(Answers.PathShown)]))],
        .. (holds.Formats ?? []).Select(each => (each.Number, ClipFormat.InMemory, (Func<nint>)(() => Written(each.Bytes)))),
    ])
    {
    }

    private (ushort Format, uint Kind, Func<nint> Make)? Of(ClipFormat* asked)
    {
        (ushort format, uint kinds) = (asked->Format, asked->Kinds);
        return whole.Where(each => each.Format == format && (kinds & each.Kind) != 0).Select(each => ((ushort, uint, Func<nint>)?)each).FirstOrDefault();
    }

    public int GetData(nint format, nint into)
    {
        ClipMedium* medium = (ClipMedium*)into;
        *medium = default;
        if (Of((ClipFormat*)format) is not ({ } asked, uint kind, { } make))
        {
            return Results.NoFormat;
        }
        // Windows Forms reads letters of one byte as .NET does here, as UTF-8, and a call of the clipboard's own functions in Windows' page.
        bool isForApp = !Clip.IsAsking && asked is ClipFormat.Text or ClipFormat.OemText;
        nint made = isForApp ? ClippedTexts.InUtf8(asked, make) : make();
        if (made == 0)
        {
            return Results.BadClip;
        }
        (medium->Kind, medium->Memory) = (kind, made);
        return Results.Ok;
    }

    public static nint Pictured(SKBitmap picture)
    {
        Surface surface = Surface.Of(picture.Width, picture.Height, 1, opaque: true);
        surface.Canvas.Clear(SKColors.White);
        surface.Lay(picture, 0, 0);
        return Handles.Add(new GdiBitmap(surface));
    }

    public static nint Written(byte[] bytes)
    {
        nint memory = KernelCalls.GlobalAlloc(0, (nuint)bytes.Length);
        bytes.CopyTo(new Span<byte>((void*)memory, bytes.Length));
        return memory;
    }

    public int GetDataHere(nint format, nint into) => Results.NoFormat;

    public int QueryGetData(nint format) => Of((ClipFormat*)format) is not null ? Results.Ok : Results.NoFormat;

    public int GetCanonicalFormat(nint format, nint into) => Results.NotImplemented;

    public int SetData(nint format, nint data, int release) => Results.NotImplemented;

    public int EnumFormats(uint direction, out nint enumerated)
    {
        const uint Get = 1;
        nint made = 0;
        int came = direction == Get ? ComCalls.Made(new ClipFormats([.. (saysAll ? whole : formats).Select(each => (each.Format, each.Kind))], 0), typeof(IClipFormats).GUID, &made) : Results.NotImplemented;
        enumerated = made;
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
internal sealed unsafe partial class ClipFormats((ushort Format, uint Kind)[] formats, int at) : IClipFormats
{
    private int next = at;

    public int Next(uint count, ClipFormat* into, uint* got)
    {
        uint given = 0;
        for (; given < count && next < formats.Length; given++, next++)
        {
            into[given] = new ClipFormat { Format = formats[next].Format, Aspect = ClipFormat.Content, Index = -1, Kinds = formats[next].Kind };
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
