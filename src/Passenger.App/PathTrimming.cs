using System.Text;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>How a path gives way to a row too narrow for it, every path's one rule: it keeps as many of its last names as fit
/// after an ellipsis (…/themes/dark), so two paths differing only before their ends read apart and the whole is in the
/// label's tip (<see cref="TrimmedTip"/>); a last name too long for the row keeps its end. An address (https://…), which
/// its host tells from another and whose last names every feed shares, keeps its start and ends in an ellipsis, as words
/// of no path do; a Godot project's path (res://scenes/levels/) is a path, its names those after its scheme.</summary>
public sealed class PathTrimming : TextTrimming
{
    private const string Ellipsis = "…";

    public static PathTrimming LastNames { get; } = new();

    private PathTrimming()
    {
    }

    public override TextCollapsingProperties CreateCollapsingProperties(TextCollapsingCreateInfo createInfo) =>
        new NamesGiveWay(createInfo.Width, createInfo.TextRunProperties, createInfo.FlowDirection);

    /// <summary>A line's words cut to a width: from the first separator whose names after it fit beside the ellipsis.</summary>
    private sealed class NamesGiveWay(double width, TextRunProperties properties, FlowDirection direction) : TextCollapsingProperties
    {
        public override double Width => width;

        public override TextRun Symbol { get; } = new TextCharacters(Ellipsis, properties);

        public override FlowDirection FlowDirection => direction;

        public override TextRun[]? Collapse(TextLine textLine)
        {
            string text = TextOf(textLine);
            int names = text.StartsWith(GodotResPaths.Scheme, StringComparison.Ordinal) ? GodotResPaths.Scheme.Length : 0;
            if (text.IndexOfAny(['/', '\\'], names) < 0 || (names == 0 && text.Contains("://", StringComparison.Ordinal)))
            {
                return new TextTrailingCharacterEllipsis(Ellipsis, width, properties, direction).Collapse(textLine);
            }
            double room = width - TextFormatter.CreateSymbol(Symbol, direction).Size.Width;
            double whole = textLine.WidthIncludingTrailingWhitespace;
            // A folder's closing separator starts no last name.
            for (int at = Math.Max(1, names); at < text.Length - 1; at++)
            {
                if (text[at] is '/' or '\\' && whole - At(textLine, at) <= room)
                {
                    // Room for just these names, that no letter of the name before them is kept.
                    double kept = width - room + whole - At(textLine, at) + 0.001;
                    return new TextLeadingPrefixCharacterEllipsis(Ellipsis, 0, kept, properties, direction).Collapse(textLine);
                }
            }
            return new TextLeadingPrefixCharacterEllipsis(Ellipsis, 0, width, properties, direction).Collapse(textLine);
        }

        /// <summary>How far into the line a character of it starts.</summary>
        private static double At(TextLine line, int index) => line.GetDistanceFromCharacterHit(new CharacterHit(line.FirstTextSourceIndex + index));

        private static string TextOf(TextLine line)
        {
            StringBuilder text = new();
            foreach (TextRun run in line.TextRuns)
            {
                text.Append(run.Text.Span);
            }
            return text.ToString();
        }
    }
}
