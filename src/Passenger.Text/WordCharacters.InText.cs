namespace Passenger.Text;

/// <summary>The same asked of a place in a document's text; apart, as a Windows Forms app's windows carry the characters alone (Passenger.FormsWindows).</summary>
public static partial class WordCharacters
{
    /// <summary>Where the character stands whose kind the one at an offset takes: there, or for a mark or joiner the
    /// character it carries on, within <see cref="Reach"/> before it on its line; there again where none is.</summary>
    public static int Base(TextSnapshot text, int offset)
    {
        if (!Extends(text[offset]))
        {
            return offset;
        }
        for (int at = offset - 1; at >= Math.Max(0, offset - Reach); at--)
        {
            char c = text[at];
            if (!Extends(c))
            {
                return c is '\n' or '\r' ? offset : at;
            }
        }
        return offset;
    }

    /// <summary>Whether the character at an offset is a word's, a mark or joiner as the character it carries on.</summary>
    public static bool IsWordAt(TextSnapshot text, int offset)
    {
        char c = text[offset];
        return IsWord(Extends(c) ? text[Base(text, offset)] : c);
    }
}
