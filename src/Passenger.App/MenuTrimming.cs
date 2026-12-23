using System.Text;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Core;

namespace Passenger.App;

/// <summary>How a menu item's words give way to a menu too narrow for them (<see cref="MenuRows"/>): words naming something
/// (Run 'name' Until Failure) give way inside the name, which keeps its start and its end either side of an ellipsis, so the
/// words round it stay whole and items naming one long name stay told apart; other words end in an ellipsis. The name is
/// known by where it stands in the words (<see cref="Words.NameIn"/>), never by the quotes a language writes round it.</summary>
public sealed class MenuTrimming : TextTrimming, IEquatable<MenuTrimming>
{
    private const string Ellipsis = "…";

    private readonly (int Start, int Length) name;

    private MenuTrimming((int Start, int Length) name) => this.name = name;

    /// <summary>How these words give way as they are shown now.</summary>
    public static TextTrimming Of(Words? words) => words?.NameIn(UiLanguage.InForce) is { } name ? new MenuTrimming(name) : CharacterEllipsis;

    public bool Equals(MenuTrimming? other) => other is not null && other.name == name;

    public override bool Equals(object? obj) => Equals(obj as MenuTrimming);

    public override int GetHashCode() => name.GetHashCode();

    public override TextCollapsingProperties CreateCollapsingProperties(TextCollapsingCreateInfo createInfo) =>
        new NameGivesWay(name, createInfo.Width, createInfo.TextRunProperties, createInfo.FlowDirection);

    /// <summary>A line's words cut to a width inside the name, half its room for its start and half for its end.</summary>
    private sealed class NameGivesWay((int Start, int Length) name, double width, TextRunProperties properties, FlowDirection direction) : TextCollapsingProperties
    {
        public override double Width => width;

        public override TextRun Symbol { get; } = new TextCharacters(Ellipsis, properties);

        public override FlowDirection FlowDirection => direction;

        public override TextRun[]? Collapse(TextLine textLine)
        {
            string text = TextOf(textLine);
            int end = Math.Min(name.Start + name.Length, text.Length);
            if (name.Start >= end)
            {
                return new TextTrailingCharacterEllipsis(Ellipsis, width, properties, direction).Collapse(textLine);
            }
            double before = At(textLine, name.Start);
            double after = textLine.WidthIncludingTrailingWhitespace - At(textLine, end);
            double room = width - TextFormatter.CreateSymbol(Symbol, direction).Size.Width - before - after;
            double half = before + (Math.Max(0, room) / 2);
            int start = name.Start;
            while (start < end && At(textLine, start + 1) <= half)
            {
                start++;
            }
            // A character of two halves is kept whole or not at all.
            if (start < text.Length && char.IsLowSurrogate(text[start]))
            {
                start--;
            }
            return new TextLeadingPrefixCharacterEllipsis(Ellipsis, start, width, properties, direction).Collapse(textLine);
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
