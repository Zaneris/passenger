using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Passenger.App;

/// <summary>How words whose end must be read give way to a row too narrow for them (<see cref="ListRow.CutOf"/>): their first
/// letters stay, no separator last among them, and as much of their end as fits after the ellipsis, from the start of a part
/// of a dotted name where that keeps most of the room (Contoso…Integration.Abstractions).</summary>
public sealed class MiddleTrimming : TextTrimming
{
    private const string Ellipsis = "…";

    /// <summary>The first letters kept.</summary>
    private const int First = 8;

    /// <summary>The least of the room after the ellipsis an end begun at a part takes; a shorter one begins inside a part.</summary>
    private const double Most = 0.6;

    public static MiddleTrimming Shared { get; } = new();

    private MiddleTrimming()
    {
    }

    public override TextCollapsingProperties CreateCollapsingProperties(TextCollapsingCreateInfo createInfo) =>
        new MiddleGivesWay(createInfo.Width, createInfo.TextRunProperties, createInfo.FlowDirection);

    private sealed class MiddleGivesWay(double width, TextRunProperties properties, FlowDirection direction) : TextCollapsingProperties
    {
        public override double Width => width;

        public override TextRun Symbol { get; } = new TextCharacters(Ellipsis, properties);

        public override FlowDirection FlowDirection => direction;

        public override TextRun[]? Collapse(TextLine textLine)
        {
            string text = PathTrimming.TextOf(textLine);
            int first = Math.Min(First, text.Length);
            while (first > 1 && Separates(text[first - 1]))
            {
                first--;
            }
            double whole = textLine.WidthIncludingTrailingWhitespace;
            double before = PathTrimming.At(textLine, first) + TextFormatter.CreateSymbol(Symbol, direction).Size.Width;
            double room = width - before;
            for (int at = first + 1; room > 0 && at < text.Length && whole - PathTrimming.At(textLine, at) is var end && end >= Most * room; at++)
            {
                if (end <= room && Separates(text[at - 1]) && !Separates(text[at]))
                {
                    // Room for just this end, that no letter of the part before it is kept.
                    return new TextLeadingPrefixCharacterEllipsis(Ellipsis, first, before + end + 0.001, properties, direction).Collapse(textLine);
                }
            }
            return new TextLeadingPrefixCharacterEllipsis(Ellipsis, first, width, properties, direction).Collapse(textLine);
        }

        private static bool Separates(char letter) => letter is '.' or '-' or '_' or ' ';
    }
}
