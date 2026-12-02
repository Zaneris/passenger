using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Workspace;

/// <summary>A session's marks of one kind on files' lines (<see cref="ILineMark"/>: a step's run, a game's error pin), each
/// for as long as its line stands: carried by its file's text while it is open, it comes off where an edit changes its line,
/// and a file opened after the line changed on disk shows none there. A UI-thread object.</summary>
public abstract class LineMarks<T>
    where T : ILineMark
{
    /// <summary>Every mark, in the order made.</summary>
    protected List<T> Marks { get; } = [];

    /// <summary>A file's marks changed: came, moved, went, or changed what they say.</summary>
    public event EventHandler<string>? Changed;

    public IReadOnlyList<T> In(string path) => [.. Marks.Where(m => PathNames.Same(m.Path, path))];

    /// <summary>Says a file's marks changed.</summary>
    protected void Tell(string path) => Changed?.Invoke(this, path);

    /// <summary>A file opened: its marks carried by its text from now on, those whose line no longer reads as it did let go.</summary>
    public void Attach(string path, TextDocument text)
    {
        bool went = false;
        foreach (T mark in In(path))
        {
            if (!AnchoredLine.Reads(text.Snapshot, mark.At.Line, mark.LineText))
            {
                mark.At.Detach();
                Marks.Remove(mark);
                went = true;
                continue;
            }
            mark.At.Attach(text);
        }
        if (went)
        {
            Tell(path);
        }
    }

    /// <summary>A file closed: its marks stay where they were last read.</summary>
    public void Detach(string path)
    {
        foreach (T mark in In(path))
        {
            mark.At.Detach();
        }
    }

    /// <summary>An edit of an open file: the marks on a line whose text it changed come off, the rest follow their lines.</summary>
    public void Edited(string path, DocumentChangedEventArgs change)
    {
        if (AnchoredLine.Edited(Marks, path, change))
        {
            Tell(path);
        }
    }
}
