using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>Texts and the bytes they go in, each 16-bit unit kept: an nvarchar holds any, half of a letter's pair among them, for which
/// .NET's encodings put another letter without a word. In the store such a half has the three bytes UTF-8 would give it, as the
/// halves of old "encrypted" texts have no other place there.</summary>
internal static class Units
{
    private const byte Leads = 0xED, Low = 0xA0;
    private const int HalfLength = 3;

    /// <summary>A text's units as SQL Server and its clients pass them, two bytes each.</summary>
    public static byte[] Wide(string text) => MemoryMarshal.AsBytes(text.AsSpan()).ToArray();

    /// <summary>The text of such bytes; a last one alone is a unit whose other half is nothing.</summary>
    public static string Wide(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length % 2 == 0 ? new string(MemoryMarshal.Cast<byte, char>(bytes)) : new string([.. MemoryMarshal.Cast<byte, char>(bytes[..^1]), (char)bytes[^1]]);
    }

    /// <summary>A text as the store holds it.</summary>
    public static byte[] Stored(string text)
    {
        if (!text.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF'))
        {
            return Encoding.UTF8.GetBytes(text);
        }
        List<byte> all = new(text.Length * HalfLength);
        Span<byte> one = stackalloc byte[4];
        for (int at = 0; at < text.Length;)
        {
            if (Rune.TryGetRuneAt(text, at, out Rune letter))
            {
                all.AddRange(one[..letter.EncodeToUtf8(one)]);
                at += letter.Utf16SequenceLength;
                continue;
            }
            int half = text[at++];
            all.AddRange([Leads, (byte)(0x80 | half >> 6 & 0x3F), (byte)(0x80 | half & 0x3F)]);
        }
        return [.. all];
    }

    /// <summary>The text the store holds in some bytes.</summary>
    public static string Stored(ReadOnlySpan<byte> bytes)
    {
        int at = Half(bytes);
        if (at < 0)
        {
            return Encoding.UTF8.GetString(bytes);
        }
        StringBuilder all = new(bytes.Length);
        for (; at >= 0; at = Half(bytes))
        {
            all.Append(Encoding.UTF8.GetString(bytes[..at])).Append((char)(0xD000 | (bytes[at + 1] & 0x3F) << 6 | bytes[at + 2] & 0x3F));
            bytes = bytes[(at + HalfLength)..];
        }
        return all.Append(Encoding.UTF8.GetString(bytes)).ToString();
    }

    /// <summary>Where the first half stands by itself; -1 for none. Korean letters begin alike, and go on lower.</summary>
    private static int Half(ReadOnlySpan<byte> bytes)
    {
        for (int from = 0; bytes[from..].IndexOf(Leads) is >= 0 and var next; from += next + 1)
        {
            if (from + next + 2 < bytes.Length && bytes[from + next + 1] >= Low)
            {
                return from + next;
            }
        }
        return -1;
    }
}
