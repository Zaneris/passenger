using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Workspace;

/// <summary>A mark on a line (from zero) of a file, carried with the file's text while it is open by an anchor in it: a
/// bookmark, a value pinned to a line.</summary>
public abstract class AnchoredMark(string path, int line)
{
    public string Path { get; internal set; } = path;

    public int Line => At.Line;

    internal AnchoredLine At { get; } = new(line);
}

/// <summary>A folder's marks of one kind on files' lines: each in an open file moves with its line, by an anchor in its
/// text, and stays where it was carried as the file closes; a file moved, or a folder of them, takes its marks along.</summary>
public abstract class AnchoredMarks<T>
    where T : AnchoredMark
{
    /// <summary>Every mark, in the order made.</summary>
    protected List<T> Marks { get; } = [];

    /// <summary>The text of each file open, whose marks it carries.</summary>
    protected Dictionary<string, TextDocument> Open { get; } = new(StringComparer.Ordinal);

    /// <summary>The marks of a file changed (made, removed or moved), by its path.</summary>
    public event EventHandler<string>? Changed;

    /// <summary>Says the marks of a file changed.</summary>
    protected void Tell(string path) => Changed?.Invoke(this, path);

    /// <summary>A file opened: its marks move with its text until it closes.</summary>
    public void Attach(string path, TextDocument text)
    {
        Open[path] = text;
        foreach (T mark in Marks.Where(m => m.Path == path))
        {
            mark.At.Attach(text);
        }
    }

    /// <summary>A file closed: its marks stay on the lines they were carried to.</summary>
    public void Detach(string path)
    {
        Open.Remove(path);
        foreach (T mark in Marks.Where(m => m.Path == path))
        {
            mark.At.Detach();
        }
    }

    /// <summary>Carries the marks of a file, or of every file in a folder, to where it moved.</summary>
    public void Move(string from, string to)
    {
        HashSet<string> changed = [];
        foreach (T mark in Marks.Where(m => PathNames.Within(m.Path, from)))
        {
            changed.Add(mark.Path);
            mark.Path = PathNames.Moved(mark.Path, from, to);
            changed.Add(mark.Path);
        }
        foreach (string path in Open.Keys.Where(p => PathNames.Within(p, from)).ToList())
        {
            Open.Remove(path, out TextDocument? text);
            Open[PathNames.Moved(path, from, to)] = text!;
        }
        foreach (string path in changed)
        {
            Tell(path);
        }
    }
}
