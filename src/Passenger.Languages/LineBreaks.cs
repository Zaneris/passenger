using System.Text;
using Passenger.Editor;

namespace Passenger.Languages;

/// <summary>Line breaks put into a card's code, each at an offset of the code as given in place of the spaces there, the
/// line after it indented: the one way code laid out to a card (<see cref="SignatureLines"/>, <see cref="CodeLines"/>)
/// writes its text and moves its colours with it.</summary>
internal sealed class LineBreaks((int At, int Spaces, int Indent)[] breaks)
{
    /// <summary>The code with the breaks put in.</summary>
    public string Laid(string code)
    {
        StringBuilder laid = new(code.Length + (breaks.Length * 8));
        int from = 0;
        foreach ((int at, int spaces, int indent) in breaks)
        {
            laid.Append(code, from, at - from).Append('\n').Append(' ', indent);
            from = at + spaces;
        }
        return laid.Append(code, from, code.Length - from).ToString();
    }

    /// <summary>Spans of the code as given moved to where their text stands once the breaks are in.</summary>
    public SyntaxSpan[] Map(IReadOnlyList<SyntaxSpan> spans)
    {
        SyntaxSpan[] moved = new SyntaxSpan[spans.Count];
        for (int i = 0; i < spans.Count; i++)
        {
            int start = Moved(spans[i].Start, end: false);
            moved[i] = new SyntaxSpan(start, Moved(spans[i].Start + spans[i].Length, end: true) - start, spans[i].Kind);
        }
        return moved;
    }

    /// <summary>Where an offset of the code as given stands once the breaks are in, a span's end at a break before it and a
    /// start after it; one among a break's spaces where they go.</summary>
    private int Moved(int offset, bool end)
    {
        int shift = 0;
        foreach ((int at, int spaces, int indent) in breaks)
        {
            if (offset < at || (end && offset == at))
            {
                break;
            }
            shift += 1 + indent - Math.Min(spaces, offset - at);
        }
        return offset + shift;
    }
}
