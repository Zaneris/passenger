using SkiaSharp;

namespace Passenger.Win32;

/// <summary>How a rich text box lays out its text and draws it: each line as high as its largest letters, its words in the looks they have, wrapped in the
/// room its paragraph leaves.</summary>
internal sealed unsafe partial class RichBox
{
    /// <summary>So many twips are a pixel.</summary>
    private const int Pixel = 15;

    private const char Tab = '\t', Bullet = '\u2022';

    /// <summary>How many pixels so many twips are as large as the text is shown.</summary>
    private int Pixels(int twips) => (int)((long)twips * zoom.Over / (zoom.Under * (long)Pixel));

    private Face FaceOf(Look look) => Face.Of(look.Font, -Math.Max(1, Pixels(SizeDrawn(look) + (Pixel / 2 * zoom.Under / zoom.Over))), look.IsBold ? BoldWeight : PlainWeight, look.IsItalic);

    private const int PlainWeight = 400, BoldWeight = 700;

    /// <summary>Two thirds of its size, where it is set above or below the line.</summary>
    private static int SizeDrawn(Look look) => look.Script == 0 ? look.Size : look.Size * 2 / 3;

    /// <summary>How far above the line a look is drawn, in twips: small letters above it a third of their size higher still, those below it a sixth lower.</summary>
    private static int RaisedDrawn(Look look) => look.Raised + (look.Script > 0 ? look.Size / 3 : look.Script < 0 ? -look.Size / 6 : 0);

    /// <summary>A pixel in, and as many more as the text is shown larger.</summary>
    protected override Point Origin => ((2 * zoom.Over) + zoom.Under - 1) / (2 * zoom.Under) is var into ? new Point(into, into) : default;

    protected override string Break => "\n";

    private Stance StanceAt(int character) => stances.At(character);

    private int ParagraphOf(int character) => character <= 0 ? 0 : Text.LastIndexOf('\n', character - 1) + 1;

    /// <summary>How far in a line begins: its paragraph's first as that says, the others by so much more.</summary>
    private int IndentOf((int Start, int Length) line)
    {
        Stance stance = StanceAt(line.Start);
        bool isFirst = line.Start == ParagraphOf(line.Start);
        return stance.HasBullet ? Pixels(stance.Start) + BulletRoom(line.Start, stance) : Pixels(stance.Start + (isFirst ? 0 : stance.Hanging));
    }

    /// <summary>The room before a paragraph's text for its bullet: what the paragraph says, or what the bullet and a space take where that is less.</summary>
    private int BulletRoom(int start, Stance stance) => Math.Max(Pixels(stance.Hanging), FaceOf(looks.At(start)).Width($"{Bullet} ", kerned: false));

    protected override void Fold(int from, int until, List<(int Start, int Length)> made)
    {
        while (true)
        {
            // A line may end within its paragraph.
            int ends = Text.AsSpan(from).IndexOfAny('\n', '\v', '\f');
            int to = ends < 0 ? Text.Length : from + ends;
            if (from == to || !Wraps)
            {
                made.Add((from, to - from));
            }
            for (int at = from; Wraps && at < to;)
            {
                int fits = Fitting(at, to, Math.Max(1, Client.Width - (2 * Origin.X) - IndentOf((at, 0)) - Pixels(StanceAt(at).End)));
                made.Add((at, fits));
                at += fits;
            }
            from = to + 1;
            if (ends < 0 || from == until)
            {
                return;
            }
        }
    }

    /// <summary>How many characters fit in a line: whole words, or as much of one as there is room for.</summary>
    private int Fitting(int from, int to, int room)
    {
        (int width, int word) = (0, from);
        foreach ((int begins, int ends, Look look) in looks.Between(from, to))
        {
            Face face = FaceOf(look);
            for (int at = begins; at < ends && !look.IsHidden; at++)
            {
                width = Text[at] == Tab ? NextTab(width, StanceAt(from)) : width + face.Advance(Text[at]);
                if (width > room && Text[at] != ' ')
                {
                    return Math.Max(1, (word > from ? word : at) - from);
                }
                word = Text[at] is ' ' or Tab ? at + 1 : word;
            }
        }
        return to - from;
    }

    /// <summary>Where a tab goes to: the paragraph's next, or every half an inch.</summary>
    private int NextTab(int from, Stance stance)
    {
        int half = Math.Max(1, Pixels(48 * Pixel));
        foreach (int tab in stance.Tabs)
        {
            if (Pixels(tab) > from)
            {
                return Pixels(tab);
            }
        }
        return ((from / half) + 1) * half;
    }

    /// <summary>The pieces of a line of one look each, tabs apart, and where each begins and ends across from the line's beginning.</summary>
    private IEnumerable<(int From, int To, Look Look, int Left, int Right)> Pieces((int Start, int Length) line, int count)
    {
        int left = 0;
        Stance stance = StanceAt(line.Start);
        foreach ((int begins, int ends, Look look) in looks.Between(line.Start, line.Start + Math.Clamp(count, 0, line.Length)))
        {
            for (int at = begins; at < ends;)
            {
                int tab = Text.AsSpan(at, ends - at).IndexOf(Tab), to = tab == 0 ? at + 1 : tab > 0 ? at + tab : ends;
                int right = look.IsHidden ? left : tab == 0 ? NextTab(left, stance) : left + FaceOf(look).Width(Text.AsSpan(at, to - at), kerned: true);
                yield return (at, to, look, left, right);
                (at, left) = (to, right);
            }
        }
    }

    protected override int Along((int Start, int Length) line, int count) => Pieces(line, count).Select(piece => piece.Right).LastOrDefault();

    protected override int LeftOf((int Start, int Length) line)
    {
        Stance stance = StanceAt(line.Start);
        int indent = IndentOf(line), spare = Client.Width - (2 * Origin.X) - indent - Pixels(stance.End) - WideWith(line);
        return Origin.X - across + indent + (stance.Side switch { Stance.Center => Math.Max(0, spare / 2), Stance.Right => Math.Max(0, spare), _ => 0 });
    }

    /// <summary>How wide a line is less the spaces it ends with; one with something read from the right whole.</summary>
    private int WideWith((int Start, int Length) line) =>
        ReadingOrder.Turns(Text.AsSpan(line.Start, line.Length), FromRight) ? WideOf(line) : Along(line, Text.AsSpan(line.Start, line.Length).TrimEnd(' ').Length);

    /// <summary>How high a line is, how far down in it its letters stand, as its largest need, or where it is empty as one typed there would, and how far across
    /// it reaches.</summary>
    protected override (int High, int Ascent, int Wide) Measured((int Start, int Length) line)
    {
        (int start, int length) = line;
        (int ascent, int descent) = (0, 0);
        foreach ((_, _, Look look) in looks.Between(start, start + Math.Max(1, length)))
        {
            Face face = FaceOf(look);
            (ascent, descent) = look.IsHidden && ascent > 0 ? (ascent, descent) : (Math.Max(ascent, face.Ascent), Math.Max(descent, face.Height - face.Ascent));
        }
        int text = WideWith(line);
        return (ascent + descent, ascent, StanceAt(start).Side is Stance.Left or Stance.Both ? IndentOf(line) + text : LeftOf(line) + across + text);
    }

    protected override int HeightOf(int line) => SizeOf(line).High;

    protected override int TopOf(int line)
    {
        int top = Origin.Y;
        for (int i = Math.Min(first, line); i < Math.Max(first, line); i++)
        {
            top += line > first ? HeightOf(i) : -HeightOf(i);
        }
        return top;
    }

    protected override int LineAt(int y)
    {
        int line = first;
        for (int top = Origin.Y; line < Lines.Count - 1 && y >= top + HeightOf(line); line++)
        {
            top += HeightOf(line);
        }
        return line;
    }

    /// <summary>How many whole lines there is room for from the first that shows.</summary>
    protected override int RowsIn(int height)
    {
        int rows = 0;
        for (int room = height - Origin.Y; first + rows < Lines.Count && (room -= HeightOf(first + rows)) >= 0;)
        {
            rows++;
        }
        return first + rows < Lines.Count || rows == 0 ? Math.Max(1, rows) : Math.Max(rows, height / Math.Max(1, FaceOf(own).Height));
    }

    protected override int LastFirst
    {
        get
        {
            int line = Lines.Count - 1;
            for (int room = Client.Height - Origin.Y - HeightOf(line); line > 0 && (room -= HeightOf(line - 1)) >= 0;)
            {
                line--;
            }
            return line;
        }
    }

    /// <summary>The room all of it needs: as wide as its widest line, and as high as they all are.</summary>
    private (int Wide, int High) Needed()
    {
        (int wide, int high) = (0, 0);
        for (int i = 0; i < Lines.Count; i++)
        {
            (int line, _, int across) = SizeOf(i);
            (wide, high) = (Math.Max(wide, across), high + line);
        }
        return (wide, high);
    }

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context));
        bool shows = end > start && (Desk.Focus == Window.Handle || !hidesSelection);
        // Those that begin or end in what shows: a log may have thousands.
        (int shownFrom, int shownTo) = (Lines[first].Start, Lines[Math.Min(Lines.Count - 1, first + Client.Height)] is var (last, reach) ? last + reach : 0);
        List<(int From, int To)> near = [.. links.Where(link => link.To > shownFrom && link.From < shownTo)];
        (SKColor lit, SKColor litInk) = (SystemColors.Of(SystemColor.Highlight), SystemColors.Of(SystemColor.HighlightText));
        for (int i = first, y = TopOf(first); i < Lines.Count && y < Client.Height; i++)
        {
            (int high, int ascent, _) = SizeOf(i);
            (int Start, int Length) line = Lines[i];
            int left = LeftOf(line);
            if (StanceAt(line.Start).HasBullet && line.Start == ParagraphOf(line.Start))
            {
                Look look = looks.At(line.Start);
                Put(context, Bullet.ToString(), look, left - BulletRoom(line.Start, StanceAt(line.Start)), y + ascent, ColorOf(look));
            }
            List<Segment>? segments = Composing is { Length: > 0 } && i == CaretLine ? null : SegmentsOf(line);
            if (segments is not null)
            {
                Turned(context, line, segments, left, y, high, ascent, shows ? (start, end) : (0, 0), at => looks.At(at).Address is not null || near.Any(link => at >= link.From && at < link.To));
            }
            foreach ((int from, int to, Look look, int begins, int ends) in segments is null ? Pieces(line, line.Length).Where(piece => !piece.Look.IsHidden) : [])
            {
                for (int at = from; at < to;)
                {
                    // Cut where the choice begins or ends, and where a link does.
                    int next = new[] { start, end }.Concat(near.SelectMany(link => new[] { link.From, link.To })).Where(cut => cut > at && cut < to).DefaultIfEmpty(to).Min();
                    Face face = FaceOf(look);
                    int x = left + begins + (at == from ? 0 : face.Width(Text.AsSpan(from, at - from), kerned: true)), x2 = left + (next == to ? ends : begins + face.Width(Text.AsSpan(from, next - from), kerned: true));
                    bool isLit = shows && at >= start && at < end, isLink = look.Address is not null || near.Any(link => at >= link.From && at < link.To);
                    if (isLit || look.Back is not null)
                    {
                        context.Fill(new Rect(x, y, x2, y + high), isLit ? lit : Contexts.ColorOf(look.Back!.Value));
                    }
                    if (Text[at] != Tab)
                    {
                        Put(context, Text[at..next], isLink ? look with { IsUnderlined = true } : look, x, y + ascent, isLit ? litInk : isLink ? SystemColors.Of(SystemColor.HotTrack) : ColorOf(look));
                    }
                    at = next;
                }
            }
            if (Composing is { Length: > 0 } composed && i == CaretLine)
            {
                Look look = TypingLook;
                (int from, int to) = GivesWay(line);
                int x = left + Along(line, from), wide = FaceOf(look).Width(composed, kerned: true);
                context.Fill(new Rect(x, y, Math.Max(x + wide, left + Along(line, to)), y + high), Ground(context).Color);
                Put(context, composed, look with { IsUnderlined = true }, x, y + ascent, ColorOf(look));
            }
            y += high;
        }
    }

    private SKColor ColorOf(Look look) => !Window.IsEnabled ? SystemColors.Of(SystemColor.GrayText) : look.Color is { } color ? Contexts.ColorOf(color) : SystemColors.Of(SystemColor.WindowText);

    /// <summary>Words of one look on their line, with what is drawn under or through them.</summary>
    private void Put(DeviceContext context, string words, Look look, int x, int foot, SKColor color, bool isTurned = false)
    {
        Face face = FaceOf(look);
        int top = foot - face.Ascent - Pixels(RaisedDrawn(look)), wide = face.Width(words, kerned: true);
        SKColor before = context.State.TextColor;
        context.State.TextColor = color;
        new Lines(face, words, new Rect(x, top, x + 1, top + face.Height), TextFormat.SingleLine | TextFormat.NoPrefix | TextFormat.NoClip | (isTurned ? TextFormat.FromRight : 0)).Draw(context);
        context.State.TextColor = before;
        if (look.IsUnderlined)
        {
            context.Fill(new Rect(x, top + face.Ascent + 1, x + wide, top + face.Ascent + 2), color);
        }
        if (look.IsStruck)
        {
            const int Third = 3;
            context.Fill(new Rect(x, top + face.Ascent - (face.Ascent / Third), x + wide, top + face.Ascent - (face.Ascent / Third) + 1), color);
        }
    }
}
