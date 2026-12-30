using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Lines of a text box in which something reads from the right: where the caret stands in one, what a press is nearest to, and how one is drawn with a part of it
/// chosen, which may lie in several places. Any other line is counted from its left (<see cref="Along"/>).</summary>
internal unsafe partial class EditBox
{
    /// <summary>Whether its lines are read from the right, as the program says.</summary>
    protected bool FromRight => Window.HasExtended(ExtendedStyle.RightToLeft);

    /// <summary>From where to where each character of such a line reaches; null for any other.</summary>
    protected virtual Shaped.Reach[]? ReachesOf((int Start, int Length) line)
    {
        ReadOnlySpan<char> text = Shown.AsSpan(line.Start, line.Length);
        return ReadingOrder.Turns(text, FromRight) ? Shaped.Of(text, Face, fromRight: FromRight).Reaches : null;
    }

    /// <summary>How wide a line is.</summary>
    protected int WideOf((int Start, int Length) line) => ReachesOf(line) is { } reaches ? Rounded(reaches.Max(each => each.Right)) : Along(line, line.Length);

    /// <summary>Where the caret stands before a character of a line: at the end of the one before it, as that reads.</summary>
    protected int CaretIn((int Start, int Length) line, int before)
    {
        if (ReachesOf(line) is not { } reaches)
        {
            return Along(line, before);
        }
        Shaped.Reach at = reaches[Math.Max(0, before - 1)];
        return Rounded(before == 0 == at.IsTurned ? at.Right : at.Left);
    }

    protected static int Rounded(float at) => (int)MathF.Round(at);

    /// <summary>The place in a line nearest to one across it: beside the line its beginning or its end, as it reads.</summary>
    private int NearestTo((int Start, int Length) line, Shaped.Reach[] reaches, int x)
    {
        float wide = reaches.Max(each => each.Right);
        if (x < 0 || x >= wide)
        {
            return x < 0 == FromRight ? line.Start + line.Length : line.Start;
        }
        for (int i = 0; i < reaches.Length; i++)
        {
            (float left, float right, bool isTurned) = reaches[i];
            if (x >= left && x < right)
            {
                bool isPast = isTurned ? x < (left + right) / 2 : x >= (left + right) / 2;
                return isPast ? Math.Min(line.Start + line.Length, Following(line.Start + i)) : line.Start + i;
            }
        }
        return line.Start;
    }

    /// <summary>Draws such a line, those characters chosen in their own colors.</summary>
    private void Turned(DeviceContext context, (int Start, int Length) line, Shaped.Reach[] reaches, int x, int y, (int From, int To) chosen, SKColor color)
    {
        string text = Shown.Substring(line.Start, line.Length);
        Put(color);
        foreach ((int from, int to) in Parts(reaches, chosen.From, chosen.To))
        {
            int saved = context.Save();
            Rect part = new(x + from, y, x + to, y + Face.Height);
            context.Fill(part, SystemColors.Of(SystemColor.Highlight));
            context.ClipTo(part);
            Put(SystemColors.Of(SystemColor.HighlightText));
            context.Restore(saved);
        }

        void Put(SKColor ink) => Write(context, text, new Rect(x, y, x + 1, y + Face.Height), TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.NoClip | (FromRight ? TextFormat.FromRight : 0), ink);
    }

    /// <summary>The parts of a line some of its characters lie in, those beside each other as one.</summary>
    protected static IEnumerable<(int From, int To)> Parts(Shaped.Reach[] reaches, int first, int end)
    {
        const float Hair = 0.01f;
        (float From, float To)? part = null;
        foreach (Shaped.Reach each in reaches[Math.Clamp(first, 0, reaches.Length)..Math.Clamp(Math.Max(first, end), 0, reaches.Length)].OrderBy(each => each.Left))
        {
            if (part is { } before && each.Left <= before.To + Hair)
            {
                part = (before.From, Math.Max(before.To, each.Right));
                continue;
            }
            if (part is { } done)
            {
                yield return (Rounded(done.From), Rounded(done.To));
            }
            part = (each.Left, each.Right);
        }
        if (part is { } last)
        {
            yield return (Rounded(last.From), Rounded(last.To));
        }
    }
}
