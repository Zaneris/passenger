using System.Text;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>How a path gives way to a row too narrow for it, every path's one rule: it keeps as many of its last names as fit
/// after an ellipsis (…/themes/dark), so two paths differing only before their ends read apart and the whole is in the
/// label's tip (<see cref="TrimmedTip"/>); a last name too long for the row keeps its end. An address (https://…), which
/// its host tells from another and whose last names every feed shares, keeps its start and ends in an ellipsis, as words
/// of no path do; a Godot project's path (res://scenes/levels/) is a path, its names those after its scheme. Words round
/// a path (<see cref="InWords"/>) stay whole.</summary>
public sealed class PathTrimming : TextTrimming
{
    private const string Ellipsis = "…";

    public static PathTrimming LastNames { get; } = new();

    private readonly Func<(int Start, int Length)?>? place;

    private PathTrimming(Func<(int Start, int Length)?>? place = null) => this.place = place;

    /// <summary>How a label's words naming a path (Clones into …/shop) give way: inside the path, known by where it stands in
    /// them (<see cref="Words.NameIn"/>); words that are a path alone as any path.</summary>
    public static PathTrimming InWords(TextBlock label) => new(() => ShownWords.Of(label, TextBlock.TextProperty)?.NameIn(UiLanguage.InForce));

    public override TextCollapsingProperties CreateCollapsingProperties(TextCollapsingCreateInfo createInfo) =>
        new NamesGiveWay(place?.Invoke(), createInfo.Width, createInfo.TextRunProperties, createInfo.FlowDirection);

    /// <summary>A line's words cut to a width: from the path's first separator whose names after it fit beside the ellipsis.</summary>
    private sealed class NamesGiveWay((int Start, int Length)? place, double width, TextRunProperties properties, FlowDirection direction) : TextCollapsingProperties
    {
        public override double Width => width;

        public override TextRun Symbol { get; } = new TextCharacters(Ellipsis, properties);

        public override FlowDirection FlowDirection => direction;

        public override TextRun[]? Collapse(TextLine textLine)
        {
            string text = TextOf(textLine);
            int start = Math.Min(place?.Start ?? 0, text.Length);
            int end = Math.Min(start + (place?.Length ?? text.Length), text.Length);
            ReadOnlySpan<char> path = text.AsSpan(start, end - start);
            int names = path.StartsWith(GodotResPaths.Scheme, StringComparison.Ordinal) ? GodotResPaths.Scheme.Length : 0;
            if (path[names..].IndexOfAny('/', '\\') < 0 || (names == 0 && path.Contains("://", StringComparison.Ordinal)))
            {
                return new TextTrailingCharacterEllipsis(Ellipsis, width, properties, direction).Collapse(textLine);
            }
            double room = width - TextFormatter.CreateSymbol(Symbol, direction).Size.Width - (start > 0 ? At(textLine, start) : 0);
            double whole = textLine.WidthIncludingTrailingWhitespace;
            // A folder's closing separator starts no last name.
            for (int at = start + Math.Max(1, names); at < end - 1; at++)
            {
                if (text[at] is '/' or '\\' && whole - At(textLine, at) <= room)
                {
                    // Room for just these names, that no letter of the name before them is kept.
                    double kept = width - room + whole - At(textLine, at) + 0.001;
                    return new TextLeadingPrefixCharacterEllipsis(Ellipsis, start, kept, properties, direction).Collapse(textLine);
                }
            }
            return new TextLeadingPrefixCharacterEllipsis(Ellipsis, start, width, properties, direction).Collapse(textLine);
        }

    }

    /// <summary>How far into a line a character of it starts.</summary>
    internal static double At(TextLine line, int index) => line.GetDistanceFromCharacterHit(new CharacterHit(line.FirstTextSourceIndex + index));

    /// <summary>A line's text, its runs' together.</summary>
    internal static string TextOf(TextLine line)
    {
        StringBuilder text = new();
        foreach (TextRun run in line.TextRuns)
        {
            text.Append(run.Text.Span);
        }
        return text.ToString();
    }
}
