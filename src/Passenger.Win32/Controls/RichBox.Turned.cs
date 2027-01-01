namespace Passenger.Win32;

/// <summary>A rich text box's lines in which something reads from the right: cut where the look or the direction changes and laid in the order they are read, and
/// paragraphs that begin at the right where the whole box is read from there.</summary>
internal sealed unsafe partial class RichBox
{
    /// <summary>A part of a line of one look and one direction, and where it begins across.</summary>
    private readonly record struct Segment(int From, int To, Look Look, bool IsTurned, int Left, int Right);

    /// <summary>How a paragraph stands that says nothing of it.</summary>
    private Stance Unsaid => new() { Side = FromRight ? Stance.Right : Stance.Left };

    /// <summary>A line's segments from the left; null for one that nothing in reads from the right.</summary>
    private List<Segment>? SegmentsOf((int Start, int Length) line)
    {
        ReadOnlySpan<char> text = Text.AsSpan(line.Start, line.Length);
        if (!ReadingOrder.Turns(text, FromRight))
        {
            return null;
        }
        byte[] levels = ReadingOrder.Levels(text, FromRight);
        List<(Segment Of, byte Level)> cut = [];
        foreach ((int from, int to, Look look, int left, int right) in Pieces(line, line.Length))
        {
            for (int at = from; at < to;)
            {
                int next = at + 1;
                while (next < to && levels[next - line.Start] == levels[at - line.Start])
                {
                    next++;
                }
                bool isTurned = (levels[at - line.Start] & 1) != 0;
                int wide = look.IsHidden ? 0 : Text[at] == Tab ? right - left : Rounded(Shaped.Of(Text.AsSpan(at, next - at), FaceOf(look), fromRight: isTurned).Width);
                cut.Add((new Segment(at, next, look, isTurned, 0, wide), levels[at - line.Start]));
                at = next;
            }
        }
        List<Segment> placed = [];
        int x = 0;
        foreach (int which in ReadingOrder.FromLeft([.. cut.Select(each => each.Level)]))
        {
            Segment segment = cut[which].Of;
            placed.Add(segment with { Left = x, Right = x + segment.Right });
            x += segment.Right;
        }
        return placed;
    }

    protected override Shaped.Reach[]? ReachesOf((int Start, int Length) line)
    {
        if (SegmentsOf(line) is not { } segments)
        {
            return null;
        }
        Shaped.Reach[] reaches = new Shaped.Reach[line.Length];
        foreach (Segment segment in segments)
        {
            Shaped.Reach[] own = segment.Look.IsHidden ? [.. Enumerable.Repeat(new Shaped.Reach(0, 0, segment.IsTurned), segment.To - segment.From)] : Text[segment.From] == Tab ? [new Shaped.Reach(0, segment.Right - segment.Left, segment.IsTurned)]
                : Shaped.Of(Text.AsSpan(segment.From, segment.To - segment.From), FaceOf(segment.Look), fromRight: segment.IsTurned).Reaches;
            for (int i = 0; i < own.Length; i++)
            {
                reaches[segment.From - line.Start + i] = own[i] with { Left = own[i].Left + segment.Left, Right = own[i].Right + segment.Left };
            }
        }
        return reaches;
    }

    /// <summary>Where a character begins as a rich text box tells it: at its left, whichever way it reads.</summary>
    private int LeftIn((int Start, int Length) line, int character) => ReachesOf(line) is not { } reaches ? Along(line, character) : character < reaches.Length && (character > 0 || FromRight) ? Rounded(reaches[character].Left) : 0;

    /// <summary>A point beside such a line brought to its nearer edge, as the letter that stands outermost is the nearest to it here.</summary>
    private Point Beside(Point point)
    {
        (int Start, int Length) line = Lines[LineAt(point.Y)];
        int left = LeftOf(line);
        return ReachesOf(line) is null ? point : point with { X = Math.Clamp(point.X, left, Math.Max(left, left + WideOf(line) - 1)) };
    }

    /// <summary>Draws such a line: each segment in its look, and once more in the colors of what is chosen where some of it is.</summary>
    private void Turned(DeviceContext context, (int Start, int Length) line, List<Segment> segments, int left, int y, int high, int ascent, (int From, int To) chosen, Func<int, bool> isLink)
    {
        foreach (Segment segment in segments.Where(each => each.Look.Back is not null))
        {
            context.Fill(new Rect(left + segment.Left, y, left + segment.Right, y + high), Contexts.ColorOf(segment.Look.Back!.Value));
        }
        Put(ink: null);
        foreach ((int from, int to) in Parts(ReachesOf(line)!, chosen.From - line.Start, chosen.To - line.Start))
        {
            int saved = context.Save();
            Rect part = new(left + from, y, left + to, y + high);
            context.Fill(part, SystemColors.Of(SystemColor.Highlight));
            context.ClipTo(part);
            Put(SystemColors.Of(SystemColor.HighlightText));
            context.Restore(saved);
        }

        void Put(SkiaSharp.SKColor? ink)
        {
            foreach (Segment segment in segments.Where(each => Text[each.From] != Tab && !each.Look.IsHidden))
            {
                bool leads = isLink(segment.From);
                RichBox.Put(context, Text[segment.From..segment.To], leads ? segment.Look with { IsUnderlined = true } : segment.Look, left + segment.Left, y + ascent,
                    ink ?? (leads ? SystemColors.Of(SystemColor.HotTrack) : ColorOf(segment.Look)), segment.IsTurned);
            }
        }
    }
}
