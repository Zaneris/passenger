using Passenger.Text;

namespace Passenger.App.Workspace;

/// <summary>A mark on a file's line (a step's run, a game's error pin), carried by its text while it is open, which comes off
/// once that line's text changes (<see cref="AnchoredLine.Edited"/>).</summary>
public interface ILineMark
{
    string Path { get; }

    /// <summary>The line's text as the mark found it.</summary>
    string LineText { get; }

    AnchoredLine At { get; }
}

/// <summary>A line (from zero) of a file, or a place on it given its column, carried with the file's text while it is open
/// (<see cref="Attach"/>) by an anchor there. A line's anchor is at its first character: text inserted before it or at its
/// very start pushes it along, so a line broken at its start goes down with its code, and a line removed lands where the
/// removal did. An edit that leaves the anchor inside its line puts it back at the line's start, so the line keeps its own
/// first character. A place's anchor stays before text inserted at it and moves with what is around it, on its line or
/// another. Closed, it stays where it was.</summary>
public sealed class AnchoredLine(int line, int? column = null)
{
    private Anchor? anchor;
    private TextDocument? text;

    /// <summary>The line as last read from its anchor (<see cref="Follow"/>), or as given.</summary>
    public int Line { get; private set; } = line;

    /// <summary>The place's column (from zero) on its line as last read from its anchor, or as given; null for the line.</summary>
    public int? Column { get; private set; } = column;

    /// <summary>Carries the line with the text of its file, opened.</summary>
    public void Attach(TextDocument document)
    {
        Detach();
        text = document;
        TextSnapshot now = document.Snapshot;
        LineSpan span = now.GetLine(Math.Clamp(Line, 0, now.LineCount - 1));
        anchor = Column is int at
            ? document.AnchorAt(span.Start + Math.Clamp(at, 0, span.Length), AnchorGravity.Before)
            : document.AnchorAt(span.Start, AnchorGravity.After);
    }

    /// <summary>Makes the place its line's, anchored from now on as a line is.</summary>
    public void ToLine()
    {
        if (Column is null)
        {
            return;
        }
        Column = null;
        if (text is { } document)
        {
            Attach(document);
        }
    }

    /// <summary>Its file closed: the line stays where it was last read.</summary>
    public void Detach()
    {
        anchor?.Remove();
        anchor = null;
        text = null;
    }

    /// <summary>An edit of an open file over marks on its lines: those on a line whose text it changed come off, the rest follow
    /// their lines; whether any moved or came off. A file with none costs a look at each mark's path, and a line still read
    /// is compared where it stands.</summary>
    public static bool Edited<T>(List<T> marks, string path, DocumentChangedEventArgs change)
        where T : ILineMark
    {
        bool moved = false;
        for (int i = marks.Count - 1; i >= 0; i--)
        {
            T mark = marks[i];
            if (!Passenger.Core.PathNames.Same(mark.Path, path))
            {
                continue;
            }
            bool followed = mark.At.Follow();
            if (!Reads(change.After, mark.At.Line, mark.LineText))
            {
                marks.RemoveAt(i);
                mark.At.Detach();
                moved = true;
                continue;
            }
            moved |= followed;
        }
        return moved;
    }

    /// <summary>Reads the line, and the place's column, from its anchor after a change, a line's anchor put back at the
    /// line's start; true when either moved.</summary>
    public bool Follow()
    {
        if (anchor is null || text is null)
        {
            return false;
        }
        TextSnapshot now = text.Snapshot;
        int offset = anchor.Offset;
        int line = now.GetLineFromOffset(offset);
        int start = now.GetLineStart(line);
        int? column = Column is null ? null : offset - start;
        if (Column is null && start != offset)
        {
            anchor.MoveTo(start);
        }
        if (line == Line && column == Column)
        {
            return false;
        }
        (Line, Column) = (line, column);
        return true;
    }

    /// <summary>The longest line compared on the stack.</summary>
    private const int OnStack = 256;

    /// <summary>Whether a text's line (from zero) reads as <paramref name="was"/>, compared where it stands: what an edit
    /// checks of each line kept, at no cost of its own for a line no longer than <see cref="OnStack"/>.</summary>
    public static bool Reads(TextSnapshot text, int line, string was)
    {
        if (line >= text.LineCount)
        {
            return false;
        }
        LineSpan span = text.GetLine(line);
        if (span.Length != was.Length)
        {
            return false;
        }
        if (span.Length > OnStack)
        {
            return text.GetText(span.Start, span.Length) == was;
        }
        Span<char> read = stackalloc char[OnStack];
        text.CopyTo(span.Start, read[..span.Length]);
        return read[..span.Length].SequenceEqual(was);
    }
}
