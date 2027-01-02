using System.Globalization;
using System.Text;

namespace Passenger.Win32;

/// <summary>A format of the clipboard's besides text, pictures and files, by its name and in the very bytes Windows has for it: rich text, HTML, or one of an
/// app's own. What other systems call each and hold it as is told here too.</summary>
internal sealed record ClippedFormat(string Name, byte[] Bytes)
{
    public const string Rich = "Rich Text Format", Html = "HTML Format";

    /// <summary>The first number of a format registered by its name; one below it is Windows' own, named by its number alone.</summary>
    public const ushort FirstNamed = 0xC000;

    private const string StartsFragment = "<!--StartFragment-->", EndsFragment = "<!--EndFragment-->", Unnamed = "#", Ahead = "x";

    /// <summary>A format's name: the one it was registered by, or its number for one of Windows' own (<c>#12</c>, a sound).</summary>
    public static string? NameOf(ushort number) => number < FirstNamed ? string.Create(CultureInfo.InvariantCulture, $"{Unnamed}{number}") : MessageCalls.NameOf(number);

    public ushort Number => Name.StartsWith(Unnamed, StringComparison.Ordinal) && ushort.TryParse(Name.AsSpan(Unnamed.Length), NumberStyles.None, CultureInfo.InvariantCulture, out ushort number)
        && number is > 0 and < FirstNamed ? number : (ushort)MessageCalls.NumberOf(Name);

    /// <summary>A name as one of ASCII letters, digits and hyphens that begins with a letter, which every system takes: any other sign is there by its number after a
    /// hyphen. macOS leaves out of a copy, saying nothing, a format with a part between dots that is empty or begins or ends with a hyphen.</summary>
    public static string Plain(string name) => Ahead + string.Concat(name.Select(each => char.IsAsciiLetterOrDigit(each) ? each.ToString() : $"-{(int)each:X4}"));

    /// <summary>The name <see cref="Plain"/> was made of; null for one it makes of none.</summary>
    public static string? Named(string plain)
    {
        const int Digits = 4;
        StringBuilder name = new();
        if (!plain.StartsWith(Ahead, StringComparison.Ordinal))
        {
            return null;
        }
        for (int i = Ahead.Length; i < plain.Length; i++)
        {
            if (plain[i] != '-')
            {
                name.Append(plain[i]);
            }
            else if (i + Digits < plain.Length && ushort.TryParse(plain.AsSpan(i + 1, Digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort letter))
            {
                name.Append((char)letter);
                i += Digits;
            }
            else
            {
                return null;
            }
        }
        return name.Length == 0 ? null : name.ToString();
    }

    /// <summary>Rich text or a page's part as other systems hold it: without the zero Windows ends it by, and HTML without the lines that say where in it the copied
    /// part is, but with its letters' kind, as a reader else guesses at it.</summary>
    public byte[] Outwards()
    {
        ReadOnlySpan<byte> all = Bytes.AsSpan().TrimEnd((byte)0);
        if (Name != Html)
        {
            return all.ToArray();
        }
        // A program that gives the page alone, or lines that lead nowhere, means all of the page.
        int starts = At(all, "StartHTML:") is int whole and > 0 ? whole : At(all, "StartFragment:") ?? -1;
        int ends = At(all, "EndHTML:") is int last and > 0 ? last : At(all, "EndFragment:") ?? all.Length;
        string page = Encoding.UTF8.GetString(starts >= 0 && ends <= all.Length && starts < ends ? all[starts..ends] : all[Math.Max(0, all.IndexOf((byte)'<'))..]);
        return Encoding.UTF8.GetBytes(page.Contains("charset", StringComparison.OrdinalIgnoreCase) ? page : "<meta charset=\"utf-8\">" + page);
    }

    /// <summary>The number one of the lines before a page gives; null for none.</summary>
    private static int? At(ReadOnlySpan<byte> all, string line)
    {
        int page = all.IndexOf((byte)'<');
        ReadOnlySpan<byte> head = page < 0 ? all : all[..page];
        int found = head.IndexOf(Encoding.ASCII.GetBytes(line));
        if (found < 0)
        {
            return null;
        }
        ReadOnlySpan<byte> rest = head[(found + line.Length)..];
        int ends = rest.IndexOfAny((byte)'\r', (byte)'\n');
        return int.TryParse(ends < 0 ? rest : rest[..ends], NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite, CultureInfo.InvariantCulture, out int at) ? at : null;
    }

    /// <summary>What another system holds as rich text or HTML as Windows has it: ended by a zero, and HTML with the lines that say where its copied part is, the whole
    /// of it where it marks none.</summary>
    public static ClippedFormat Inwards(string name, byte[] given) => new(name, name == Html ? Headed(TextOf(given)) : [.. given.AsSpan().TrimEnd((byte)0), 0]);

    private static string TextOf(byte[] given) => (given switch
    {
        [0xFF, 0xFE, ..] => Encoding.Unicode.GetString(given.AsSpan(2)),
        [0xFE, 0xFF, ..] => Encoding.BigEndianUnicode.GetString(given.AsSpan(2)),
        // Some programs give two bytes a letter without saying so.
        [(byte)'<', 0, ..] => Encoding.Unicode.GetString(given),
        [0xEF, 0xBB, 0xBF, ..] => Encoding.UTF8.GetString(given.AsSpan(3)),
        _ => Encoding.UTF8.GetString(given),
    }).TrimEnd('\0');

    private static byte[] Headed(string page)
    {
        if (!page.Contains(StartsFragment, StringComparison.Ordinal) || !page.Contains(EndsFragment, StringComparison.Ordinal))
        {
            page = $"{StartsFragment}{page}{EndsFragment}";
        }
        int starts = page.IndexOf(StartsFragment, StringComparison.Ordinal) + StartsFragment.Length, ends = page.LastIndexOf(EndsFragment, StringComparison.Ordinal);
        int head = Head(0, 0, 0, 0).Length, from = head + Encoding.UTF8.GetByteCount(page.AsSpan(0, starts));
        return Encoding.UTF8.GetBytes(Head(head, head + Encoding.UTF8.GetByteCount(page), from, from + Encoding.UTF8.GetByteCount(page.AsSpan(starts, Math.Max(0, ends - starts)))) + page + '\0');

        static string Head(int startsAt, int endsAt, int from, int to) => string.Create(CultureInfo.InvariantCulture,
            $"Version:0.9\r\nStartHTML:{startsAt:D10}\r\nEndHTML:{endsAt:D10}\r\nStartFragment:{from:D10}\r\nEndFragment:{to:D10}\r\n");
    }
}
