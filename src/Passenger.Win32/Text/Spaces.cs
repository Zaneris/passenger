namespace Passenger.Win32;

/// <summary>The characters that only take room, as wide as Windows has them (tests/Win32Asks' spaces): a language writes a no-break or a narrow one in each of its
/// thousands and before AM, and the faces carried for Windows' own have a glyph for none but the ordinary space.</summary>
internal static class Spaces
{
    public static bool Is(char character) => char.IsWhiteSpace(character) || character is '\u200B' or '\u200C' or '\u200D' or '\u2060' or '\uFEFF';

    /// <summary>How wide one is, in the face's ems, by how wide an ordinary character is there: some are a space, a figure or a point by their name, the rest a part of an em.</summary>
    public static float Ems(char space, Func<char, float> ordinary) => space switch
    {
        '\u2000' or '\u2002' => 0.5f,
        '\u2001' or '\u2003' => 1,
        '\u2004' => 1 / 3f,
        '\u2005' => 1 / 4f,
        '\u2006' => 1 / 6f,
        '\u2007' => ordinary('0'),
        '\u2008' => ordinary('.'),
        '\u2009' => 0.2f,
        '\u200A' => 0.125f,
        '\u202F' => 0.1367f,
        '\u205F' => 4 / 18f,
        '\u3000' => 0.6953f,
        '\u200B' or '\u200C' or '\u200D' or '\u2060' or '\uFEFF' => 0,
        _ => ordinary(' '),
    };
}
