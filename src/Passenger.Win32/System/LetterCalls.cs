using System.Text;

namespace Passenger.Win32;

/// <summary>kernel32's ways between a system's old sets of letters, each a page by its number, and two bytes a letter. The page every program is told it has
/// is the Western one, as with an English Windows.</summary>
[Answers]
internal static unsafe class LetterCalls
{
    public const int Western = 1252;

    /// <summary>The page a number names, the system's own by any of its names (CP_ACP, CP_OEMCP, CP_THREAD_ACP); the Western for one there is none of.</summary>
    internal static Encoding PageOf(int number)
    {
        const int Own = 0, OwnToPrinters = 1, OwnToMacs = 2, OwnToThreads = 3, Utf8 = 65001, Utf7 = 65000;
        number = number is Own or OwnToPrinters or OwnToMacs or OwnToThreads or Utf7 ? Western : number;
        try
        {
            return number == Utf8 ? new UTF8Encoding(false) : CodePagesEncodingProvider.Instance.GetEncoding(number) ?? Encoding.GetEncoding(number);
        }
        catch (Exception unknown) when (unknown is ArgumentException or NotSupportedException)
        {
            return number == Western ? Encoding.Latin1 : PageOf(Western);
        }
    }

    /// <summary>How many bytes were written, or would be where no room is given; 0 where there is too little.</summary>
    public static int WideCharToMultiByte(uint page, uint flags, char* text, int length, byte* into, int room, byte* standsIn, int* stoodIn)
    {
        byte[] bytes = PageOf((int)page).GetBytes(new string(text, 0, LengthOf(text, length)));
        if (stoodIn != null)
        {
            *stoodIn = 0;
        }
        return Given(bytes, into, room);
    }

    public static int MultiByteToWideChar(uint page, uint flags, byte* text, int length, char* into, int room)
    {
        if (length < 0)
        {
            for (length = 0; text[length] != 0; length++)
            {
            }
            length++;
        }
        return Given<char>(PageOf((int)page).GetString(text, length).AsSpan().ToArray(), into, room);
    }

    private static int LengthOf(char* text, int length)
    {
        if (length >= 0)
        {
            return length;
        }
        for (length = 0; text[length] != '\0'; length++)
        {
        }
        return length + 1;
    }

    private static int Given<T>(T[] made, T* into, int room) where T : unmanaged
    {
        if (room == 0)
        {
            return made.Length;
        }
        if (made.Length > room)
        {
            return 0;
        }
        made.CopyTo(new Span<T>(into, room));
        return made.Length;
    }
}
