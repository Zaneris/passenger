using System.Globalization;

namespace Passenger.Win32;

/// <summary>kernel32's files of settings (<see cref="ProfileFile"/>), which programs call by hand, in letters of two bytes and of one.</summary>
[Answers]
internal static unsafe class ProfileCalls
{
    private static string? TextOf(char* text) => text == null ? null : new string(text);

    private static string? TextOf(byte* text) => OneByte.Read(text);

    /// <summary>What is asked for: a value, or, where a key or a section isn't named, all the names there are, each with an end of its own.</summary>
    private static (string Text, bool IsList) Asked(string? section, string? key, string? otherwise, string? file)
    {
        const int NotThere = 2;
        ProfileFile read = ProfileFile.Of(file ?? string.Empty);
        if (section is null)
        {
            return (string.Concat(read.Sections().Select(name => name + '\0')), true);
        }
        if (key is null && read.Has(section))
        {
            return (string.Concat(read.Keys(section).Select(name => name + '\0')), true);
        }
        if (key is not null && read.Value(section, key) is { } value)
        {
            return (value, false);
        }
        LastError.Is(NotThere);
        return ((otherwise ?? string.Empty).TrimEnd(' '), false);
    }

    /// <summary>Gives as much of it as there is room for, with an end behind, two behind a list; how much that is without the last.</summary>
    private static uint Give<T>(ReadOnlySpan<T> text, bool isList, T* into, uint room) where T : unmanaged
    {
        int ends = isList ? 2 : 1;
        if (into == null || room == 0)
        {
            return 0;
        }
        bool isWhole = text.Length + ends <= room;
        int length = isWhole ? text.Length : (int)Math.Max(0, room - ends);
        text[..length].CopyTo(new Span<T>(into, (int)room));
        // A list that is whole ends in its last name's own end already.
        new Span<T>(into + length, (int)Math.Min(isWhole ? 1 : ends, room - length)).Clear();
        return (uint)length;
    }

    public static uint GetPrivateProfileStringW(char* section, char* key, char* otherwise, char* into, uint room, char* file)
    {
        (string text, bool isList) = Asked(TextOf(section), TextOf(key), TextOf(otherwise), TextOf(file));
        return Give(text.AsSpan(), isList, into, room);
    }

    public static uint GetPrivateProfileStringA(byte* section, byte* key, byte* otherwise, [GivesText] byte* into, uint room, byte* file)
    {
        (string text, bool isList) = Asked(TextOf(section), TextOf(key), TextOf(otherwise), TextOf(file));
        return Give(text, isList, into, room);
    }

    private static uint Give(string text, bool isList, byte* into, uint room)
    {
        if (OneByte.IsTurned(into))
        {
            // No more than it takes: a room may be said that nobody has.
            char[] made = new char[Math.Min(room, text.Length + 2)];
            fixed (char* letters = made)
            {
                uint given = Give(text.AsSpan(), isList, letters, (uint)made.Length);
                OneByte.Turn(made, into);
                return given;
            }
        }
        byte[] bytes = new byte[text.Length];
        OneByte.Write(text, bytes);
        return Give<byte>(bytes, isList, into, room);
    }

    public static uint GetPrivateProfileIntW(char* section, char* key, int otherwise, char* file) => Number(TextOf(section), TextOf(key), otherwise, TextOf(file));

    public static uint GetPrivateProfileIntA(byte* section, byte* key, int otherwise, byte* file) => Number(TextOf(section), TextOf(key), otherwise, TextOf(file));

    private static uint Number(string? section, string? key, int otherwise, string? file)
    {
        if (ProfileFile.Of(file ?? string.Empty).Value(section ?? string.Empty, key ?? string.Empty) is not { Length: > 0 } text)
        {
            return (uint)otherwise;
        }
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            int last = 2;
            while (last < text.Length && char.IsAsciiHexDigit(text[last]))
            {
                last++;
            }
            return uint.TryParse(text.AsSpan(2, last - 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint sixteens) ? sixteens : 0;
        }
        int digits = text.StartsWith('-') ? 1 : 0, ends = digits;
        while (ends < text.Length && char.IsAsciiDigit(text[ends]))
        {
            ends++;
        }
        return ends == digits || !long.TryParse(text.AsSpan(0, ends), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) ? 0 : (uint)number;
    }

    public static uint GetPrivateProfileSectionW(char* section, char* into, uint room, char* file) => Give(LinesOf(TextOf(section), TextOf(file)).AsSpan(), true, into, room);

    public static uint GetPrivateProfileSectionA(byte* section, [GivesText] byte* into, uint room, byte* file) => Give(LinesOf(TextOf(section), TextOf(file)), true, into, room);

    private static string LinesOf(string? section, string? file) => string.Concat(ProfileFile.Of(file ?? string.Empty).Lines(section ?? string.Empty).Select(line => line + '\0'));

    public static uint GetPrivateProfileSectionNamesW(char* into, uint room, char* file) => Give(Asked(null, null, null, TextOf(file)).Text.AsSpan(), true, into, room);

    public static uint GetPrivateProfileSectionNamesA([GivesText] byte* into, uint room, byte* file) => Give(Asked(null, null, null, TextOf(file)).Text, true, into, room);

    public static int WritePrivateProfileStringW(char* section, char* key, char* value, char* file) => Write(TextOf(section), TextOf(key), TextOf(value), TextOf(file));

    public static int WritePrivateProfileStringA(byte* section, byte* key, byte* value, byte* file) => Write(TextOf(section), TextOf(key), TextOf(value), TextOf(file));

    private static int Write(string? section, string? key, string? value, string? file) => section is not null && ProfileFile.Change(file ?? string.Empty, read => read.Set(section, key, value)) ? 1 : 0;

    public static int WritePrivateProfileSectionW(char* section, char* lines, char* file)
    {
        List<string>? with = lines == null ? null : [];
        for (char* at = lines; with is not null && *at != '\0'; at += with[^1].Length + 1)
        {
            with.Add(new string(at));
        }
        return ProfileFile.Change(TextOf(file) ?? string.Empty, read => read.SetSection(new string(section), with?.ToArray())) ? 1 : 0;
    }

    public static int WritePrivateProfileSectionA(byte* section, byte* lines, byte* file)
    {
        using Lent name = Lent.Of(section), with = Lent.OfList(lines), into = Lent.Of(file);
        return WritePrivateProfileSectionW(name.At, with.At, into.At);
    }
}
