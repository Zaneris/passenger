using System.Runtime.InteropServices;
using System.Text;
using System.Text.Unicode;

namespace Passenger.Win32;

/// <summary>Texts as the functions of one byte a letter hand them over (their names end in A). What they give is of the page programs are told they have
/// (<see cref="LetterCalls.Western"/>), one byte for each letter; what they are given is that too, or UTF-8 where it reads as such, which is what .NET makes of a text for
/// them off Windows. Where .NET reads back itself what they give, that is UTF-8 as well.</summary>
internal static unsafe class OneByte
{
    /// <summary>The most letters asked for at once, whatever room a program says it has.</summary>
    private const int Most = 1 << 20;

    private static readonly UTF8Encoding Strict = new(false, throwOnInvalidBytes: true);

    private static readonly Encoding Page = LetterCalls.PageOf(LetterCalls.Western);

    /// <summary>The places of the call under way, two at most, whose texts .NET reads back itself, as the package's build step saw by the program's import.</summary>
    [ThreadStatic]
    private static (nint, nint) turned;

    public static (nint, nint) Turned { get => turned; set => turned = value; }

    public static bool IsTurned(void* place) => place != null && ((nint)place == turned.Item1 || (nint)place == turned.Item2);

    public static string Read(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return Strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Page.GetString(bytes);
        }
    }

    public static string? Read(byte* text) => text == null ? null : Read(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text));

    /// <summary>A text in a place of so many bytes, which it may fill with no end.</summary>
    public static string ReadIn(ReadOnlySpan<byte> place) => Read(place.IndexOf((byte)0) is >= 0 and int end ? place[..end] : place);

    /// <summary>Each letter as its byte, so that there are as many as a program was told there are.</summary>
    public static void Write(ReadOnlySpan<char> text, Span<byte> into)
    {
        for (int i = 0; i < text.Length; i++)
        {
            Page.GetBytes(text.Slice(i, 1), into.Slice(i, 1));
        }
    }

    /// <summary>Writes letters for .NET to read, which has made room for three bytes each; how many bytes they take.</summary>
    public static int Turn(ReadOnlySpan<char> text, byte* into) => Turn(text, new Span<byte>(into, checked(text.Length * 3)));

    /// <summary>As many whole letters for .NET to read as there is room for.</summary>
    public static int Turn(ReadOnlySpan<char> text, Span<byte> into)
    {
        Utf8.FromUtf16(text, into, out _, out int written);
        return written;
    }

    /// <summary>Writes as much of a text as there is room for, its end after it; how many letters of it.</summary>
    public static int Put(ReadOnlySpan<char> text, byte* into, int room)
    {
        if (into == null || room <= 0)
        {
            return 0;
        }
        int length = Math.Min(text.Length, room - 1);
        if (IsTurned(into))
        {
            into[Turn(text[..length], into)] = 0;
            return length;
        }
        Write(text[..length], new Span<byte>(into, length));
        into[length] = 0;
        return length;
    }

    public delegate int Fills(char* into, int room);

    /// <summary>Has a function of two bytes a letter fill a place of as many letters as the program's has, and gives the program what it wrote.</summary>
    public static int Fill(byte* into, int room, Fills asks)
    {
        if (into == null || room <= 0)
        {
            return asks(null, room);
        }
        // No text has this in it, so a place nothing was written to is known by it.
        const char Untouched = '\uFFFF';
        char[] letters = new char[Math.Min(room, Most)];
        letters[0] = Untouched;
        fixed (char* made = letters)
        {
            int told = asks(made, letters.Length);
            if (*made != Untouched)
            {
                Put(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(made), into, letters.Length);
            }
            return told;
        }
    }
}

/// <summary>A program's text of one byte a letter, lent to a function of two for a call. None stays none, and a number where a name could be stays that number.</summary>
internal readonly unsafe struct Lent : IDisposable
{
    private const nint MostNumber = ushort.MaxValue;

    private readonly bool isMade;

    public char* At { get; }

    private Lent(char* at, bool isMade)
    {
        At = at;
        this.isMade = isMade;
    }

    public static Lent Of(byte* text) => (nint)text is >= 0 and <= MostNumber ? new Lent((char*)text, false) : Of(OneByte.Read(text)!);

    /// <summary>A text given by its length, or to its end where that is less than none; how many letters it has is said.</summary>
    public static Lent Of(byte* text, ref int length)
    {
        if (text == null || length < 0)
        {
            return Of(text);
        }
        string read = OneByte.Read(new ReadOnlySpan<byte>(text, length));
        length = read.Length;
        return Of(read);
    }

    /// <summary>Texts one after the other, an empty one at their end.</summary>
    public static Lent OfList(byte* texts)
    {
        if (texts == null)
        {
            return default;
        }
        int length = 0;
        while (texts[length] != 0 || texts[length + 1] != 0)
        {
            length++;
        }
        return Of(OneByte.Read(new ReadOnlySpan<byte>(texts, length)) + '\0');
    }

    private static Lent Of(string text)
    {
        char* made = (char*)NativeMemory.Alloc((nuint)(text.Length + 1), sizeof(char));
        text.CopyTo(new Span<char>(made, text.Length));
        made[text.Length] = '\0';
        return new Lent(made, true);
    }

    public void Dispose()
    {
        if (isMade)
        {
            NativeMemory.Free(At);
        }
    }
}
