using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Editors;

/// <summary>A long block as a screen reader reads it (<see cref="AccessibleText"/>): its words whole, whatever parts of its
/// lines are laid out, read from the block's words as asked; its lines those its words break (a line break written in
/// them), as the editor's are its file's whatever soft wrap draws; made the first time a reader asks, so a block no reader
/// reads tells nothing as it changes.</summary>
public sealed partial class LongMarkdownText
{
    private BlockText? accessibleText;

    /// <summary>The words as each system's screen-reader bridge reads them.</summary>
    public AccessibleText AccessibleText => accessibleText ??= new BlockText(this);

    protected override AutomationPeer OnCreateAutomationPeer() => AccessibleTextPeer.For(this, AccessibleText);

    /// <summary>Tells a reader what a change of the words changed.</summary>
    private void Told(int start, int removed, int inserted) => accessibleText?.Tell(start, removed, inserted);

    /// <summary>Tells a reader that what is selected moved.</summary>
    private void CaretMoved() => accessibleText?.Moved();

    /// <summary>Where a place in the words is drawn down the block: in a part laid out, at its line; past them, as far down
    /// the height thought theirs as it is among the words.</summary>
    private Rect PlaceOf(int offset)
    {
        double y = 0;
        foreach (Part part in parts)
        {
            if (offset < part.End)
            {
                double down = part.Lines is { } lines
                    ? lines.TextLayout.HitTestTextPosition(Math.Max(0, offset - part.Start)).Top
                    : part.Height * (offset - part.Start) / Math.Max(1, part.End - part.Start);
                return new Rect(0, y + down, Bounds.Width, 21);
            }
            y += part.Height;
        }
        int laid = parts.Count == 0 ? 0 : parts[^1].End;
        double rest = Rest(y);
        return new Rect(0, y + (rest * (offset - laid) / Math.Max(1, words.Text.Length - laid)), Bounds.Width, 21);
    }

    private sealed class BlockText(LongMarkdownText block) : AccessibleText
    {
        /// <summary>Each line's start, found for the words they were found in.</summary>
        private (MarkdownWords? Of, int[] Starts) breaks = (null, [0]);

        private string Text => block.words.Text;

        public override int Length => Text.Length;

        public override int LineCount => Starts().Length;

        public override LineSpan Line(int line)
        {
            int[] starts = Starts();
            int at = Math.Clamp(line, 0, starts.Length - 1);
            bool last = at == starts.Length - 1;
            int end = last ? Text.Length : starts[at + 1] - 1;
            return new LineSpan(at, starts[at], end - starts[at], last ? 0 : 1);
        }

        public override int LineOf(int offset)
        {
            int[] starts = Starts();
            return Math.Clamp(Sorted.FirstAfter(starts.AsSpan(), offset) - 1, 0, starts.Length - 1);
        }

        public override string Read(int start, int length)
        {
            int from = Math.Clamp(start, 0, Text.Length);
            return Text.Substring(from, Math.Clamp(length, 0, Text.Length - from));
        }

        protected override void CopyTo(int start, Span<char> into) => Text.AsSpan(start, into.Length).CopyTo(into);

        public override int Caret => Selection()?.End ?? 0;

        public override IReadOnlyList<TextRange> Selected => Selection() is { Length: > 0 } selected ? [selected] : [];

        /// <summary>What is selected of the block: across its parts, else in the part that has the keys or a selection.</summary>
        private TextRange? Selection()
        {
            if (block.across is (int from, int to))
            {
                return TextRange.FromBounds(from, to);
            }
            foreach (Part part in block.parts)
            {
                if (part.Lines is { } lines && (lines.SelectionStart != lines.SelectionEnd || lines.IsKeyboardFocusWithin))
                {
                    return TextRange.FromBounds(part.Start + Math.Min(lines.SelectionStart, lines.SelectionEnd), part.Start + Math.Max(lines.SelectionStart, lines.SelectionEnd));
                }
            }
            return null;
        }

        /// <summary>A preview shows its file's words, which only the file's editor changes.</summary>
        public override bool IsReadOnly => true;

        [VerbatimWords("a screen reader's call refused, which UI Automation or AppKit carries to the reader as an error code, never as words")]
        public override void Replace(TextRange range, string text) => throw new InvalidOperationException("A Markdown preview's words are its file's to change");

        /// <summary>A rectangle for each line a part laid out draws a piece of the range on; none for words not laid out.</summary>
        public override IReadOnlyList<Rect> BoundsOf(TextRange range)
        {
            List<Rect> drawn = [];
            foreach (Part part in block.parts)
            {
                if (part.Lines is not { } lines || part.End <= range.Start || part.Start >= Math.Max(range.End, range.Start + 1))
                {
                    continue;
                }
                int from = Math.Max(range.Start, part.Start) - part.Start;
                int to = Math.Min(range.End, part.End) - part.Start;
                foreach (Rect run in lines.TextLayout.HitTestTextRange(from, Math.Max(0, to - from)))
                {
                    drawn.Add(run.Translate(new Vector(lines.Bounds.X, lines.Bounds.Y)));
                }
            }
            return drawn;
        }

        public override int OffsetAt(Point point)
        {
            Part? over = null;
            foreach (Part part in block.parts)
            {
                if (part.Lines is { } lines && (over is null || lines.Bounds.Top <= point.Y))
                {
                    over = part;
                }
            }
            return over?.Lines is { } at ? over.Start + at.TextLayout.HitTestPoint(point - at.Bounds.Position).TextPosition : 0;
        }

        /// <summary>The words of the parts laid out in sight.</summary>
        public override TextRange Shown
        {
            get
            {
                int? first = null;
                int last = 0;
                foreach (Part part in block.parts)
                {
                    if (part.Lines is { } lines && block.sighted && lines.Bounds.Intersects(block.sight))
                    {
                        first ??= part.Start;
                        last = part.End;
                    }
                }
                return first is { } start ? TextRange.FromBounds(start, last) : new TextRange(0, 0);
            }
        }

        /// <summary>Selects a range as a drag across the parts does, and scrolls it into view.</summary>
        public override void Select(TextRange range)
        {
            block.Select(range.Length > 0 ? (range.Start, range.End) : null);
            block.anchor = range.Start;
            Moved();
            Show(range);
        }

        public override void Show(TextRange range) =>
            block.RaiseEvent(new RequestBringIntoViewEventArgs { RoutedEvent = RequestBringIntoViewEvent, TargetObject = block, TargetRect = block.PlaceOf(range.Start) });

        public void Tell(int start, int removed, int inserted) => OnChanged(start, removed, inserted);

        public void Moved() => OnCaretMoved();

        /// <summary>Each line's start, found again once the words changed.</summary>
        private int[] Starts()
        {
            if (!ReferenceEquals(breaks.Of, block.words))
            {
                List<int> starts = [0];
                for (int at = Text.IndexOf('\n', StringComparison.Ordinal); at >= 0; at = Text.IndexOf('\n', at + 1))
                {
                    starts.Add(at + 1);
                }
                breaks = (block.words, [.. starts]);
            }
            return breaks.Starts;
        }
    }
}
