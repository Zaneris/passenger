using System.Text;

namespace Passenger.Win32;

/// <summary>The kinds of letters a text lies on the clipboard in. Given one of them, the system has it in the others too, and says which language it is in.</summary>
internal static unsafe class ClippedTexts
{
    /// <summary>A console's letters where Windows is American, whose language the text is said to be in as well.</summary>
    private const int OemPage = 437, Language = 0x409;

    /// <summary>In the order the system adds them in to those that are there.</summary>
    public static readonly ushort[] Kinds = [ClipFormat.Locale, ClipFormat.Text, ClipFormat.OemText, ClipFormat.UnicodeText];

    private static Encoding LettersOf(ushort kind) => kind == ClipFormat.UnicodeText ? Encoding.Unicode : LetterCalls.PageOf(kind == ClipFormat.OemText ? OemPage : LetterCalls.Western);

    /// <summary>A text up to its first zero. Of a console's letters Windows makes the others by way of its own one-byte ones, so what those have no sign for is the nearest they have.</summary>
    public static string Read(ushort kind, byte[] bytes)
    {
        string all = LettersOf(kind).GetString(bytes);
        if (kind == ClipFormat.OemText)
        {
            Encoding western = LettersOf(ClipFormat.Text);
            all = western.GetString(western.GetBytes(all));
        }
        int ends = all.IndexOf('\0', StringComparison.Ordinal);
        return ends < 0 ? all : all[..ends];
    }

    public static nint Written(ushort kind, string text) => ClippedData.Written(kind == ClipFormat.Locale ? BitConverter.GetBytes(Language) : LettersOf(kind).GetBytes(text + '\0'));

    /// <summary>Formats with those the system makes of a text among them, made once they are asked for.</summary>
    public static IReadOnlyList<(ushort Format, uint Kind, Func<nint> Make)> Whole(IReadOnlyList<(ushort Format, uint Kind, Func<nint> Make)> formats)
    {
        (ushort kind, _, Func<nint>? make) = formats.FirstOrDefault(each => each.Format != ClipFormat.Locale && Kinds.Contains(each.Format));
        return make is null ? formats : [.. formats, .. Kinds.Where(other => !formats.Any(each => each.Format == other)).Select(other => (other, ClipFormat.InMemory, (Func<nint>)(() => Of(kind, make, other))))];
    }

    /// <summary>A text in letters of one kind, as UTF-8.</summary>
    public static nint InUtf8(ushort kind, Func<nint> make) => Made(kind, make, text => ClippedData.Written(Encoding.UTF8.GetBytes(text + '\0')));

    private static nint Of(ushort kind, Func<nint> make, ushort other) => Made(kind, make, text => Written(other, text));

    private static nint Made(ushort kind, Func<nint> make, Func<string, nint> of)
    {
        nint there = make();
        if (there == 0)
        {
            return 0;
        }
        string text = Read(kind, new ReadOnlySpan<byte>((void*)KernelCalls.GlobalLock(there), (int)KernelCalls.GlobalSize(there)).ToArray());
        KernelCalls.GlobalFree(there);
        return of(text);
    }
}
