using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Debugging;

/// <summary>An expression pinned to a line (from zero) of a file, carried with the file's text while it is open: its value
/// is read again at each stop with a frame in the file and shown after the line.</summary>
public sealed class PinnedValue(string path, int line, string expression) : AnchoredMark(path, line)
{
    public string Expression { get; } = expression;
}

/// <summary>An expression pinned as kept: its file, its line from zero and the expression.</summary>
public sealed record KeptPin([property: KeptPath] string Path, int Line, string Expression);

/// <summary>A folder's pinned values: Pin to Line keeps an expression after a line of a file, read again at each stop. A pin
/// in an open file moves with its line, by an anchor in its text; one expression is pinned to a line once.</summary>
public sealed class PinnedValues : AnchoredMarks<PinnedValue>
{
    /// <summary>A file's pins moved with its text.</summary>
    public event EventHandler<string>? Moved;

    /// <summary>Every pin, in the order they were set.</summary>
    public IReadOnlyList<PinnedValue> All => Marks;

    public IReadOnlyList<PinnedValue> In(string path) => [.. Marks.Where(p => p.Path == path)];

    /// <summary>The pin of an expression on a line, if it is pinned there.</summary>
    public PinnedValue? At(string path, int line, string expression) =>
        Marks.FirstOrDefault(p => p.Path == path && p.Line == line && p.Expression == expression);

    /// <summary>Every pin as the folder keeps it, in the order they were set.</summary>
    public List<KeptPin> Capture() => [.. Marks.Select(p => new KeptPin(p.Path, p.Line, p.Expression))];

    /// <summary>Sets the pins a folder kept after those there are; one pinned already keeps its own.</summary>
    public void Restore(IEnumerable<KeptPin> kept)
    {
        HashSet<string> paths = [];
        foreach (KeptPin pin in kept.Where(k => At(k.Path, k.Line, k.Expression) is null))
        {
            Marks.Add(Made(pin.Path, pin.Line, pin.Expression));
            paths.Add(pin.Path);
        }
        foreach (string path in paths)
        {
            Tell(path);
        }
    }

    /// <summary>Takes away the pins given, as one command does: those there, their lines still carried with their files' text, for
    /// <see cref="PutBack"/> or <see cref="LetGo"/>.</summary>
    public IReadOnlyList<PinnedValue> Take(IReadOnlyList<PinnedValue> given)
    {
        List<PinnedValue> taken = [.. given.Where(Marks.Contains)];
        Marks.RemoveAll(taken.Contains);
        foreach (string path in taken.Select(p => p.Path).Distinct(StringComparer.Ordinal))
        {
            Tell(path);
        }
        return taken;
    }

    /// <summary>Pins again what <see cref="Take"/> took away, each to the line its text went to since; one pinned there since is
    /// kept, that taken away let go of. The pins put back.</summary>
    public IReadOnlyList<PinnedValue> PutBack(IReadOnlyList<PinnedValue> taken)
    {
        foreach (PinnedValue pin in taken)
        {
            pin.At.Follow();
        }
        LetGo(taken);
        List<KeptPin> kept = [.. taken.Select(p => new KeptPin(p.Path, p.Line, p.Expression))];
        List<KeptPin> missing = [.. kept.Where(k => At(k.Path, k.Line, k.Expression) is null)];
        Restore(kept);
        return [.. missing.Select(k => At(k.Path, k.Line, k.Expression)).OfType<PinnedValue>()];
    }

    /// <summary>No longer carries the lines of pins <see cref="Take"/> took away.</summary>
    public static void LetGo(IReadOnlyList<PinnedValue> taken)
    {
        foreach (PinnedValue pin in taken)
        {
            pin.At.Detach();
        }
    }

    /// <summary>Takes every pin away, as another folder opens: each folder's are its own.</summary>
    public void Clear()
    {
        List<string> paths = [.. Marks.Select(p => p.Path).Distinct(StringComparer.Ordinal)];
        foreach (PinnedValue pin in Marks)
        {
            pin.At.Detach();
        }
        Marks.Clear();
        foreach (string path in paths)
        {
            Tell(path);
        }
    }

    /// <summary>Pins an expression to a line, or takes away the pin of it there: whether it is pinned now.</summary>
    public bool Toggle(string path, int line, string expression)
    {
        if (At(path, line, expression) is { } there)
        {
            Remove(there);
            return false;
        }
        Marks.Add(Made(path, line, expression));
        Tell(path);
        return true;
    }

    /// <summary>Pins an expression to a line, where it is not pinned there already.</summary>
    public void Pin(string path, int line, string expression)
    {
        if (At(path, line, expression) is null)
        {
            Toggle(path, line, expression);
        }
    }

    public void Remove(PinnedValue pin)
    {
        if (Marks.Remove(pin))
        {
            pin.At.Detach();
            Tell(pin.Path);
        }
    }

    /// <summary>Reads the lines of a file's pins after an edit to it, their anchors having carried them; an expression
    /// pinned twice to one line (its lines joined) is pinned once.</summary>
    public void Follow(string path)
    {
        bool moved = false;
        foreach (PinnedValue pin in Marks.Where(p => p.Path == path))
        {
            moved |= pin.At.Follow();
        }
        if (!moved)
        {
            return;
        }
        List<PinnedValue> twice = [.. Marks.Where(p => p.Path == path).GroupBy(p => (p.Line, p.Expression)).SelectMany(g => g.Skip(1))];
        foreach (PinnedValue extra in twice)
        {
            Marks.Remove(extra);
            extra.At.Detach();
        }
        if (twice.Count > 0)
        {
            Tell(path);
        }
        Moved?.Invoke(this, path);
    }

    private PinnedValue Made(string path, int line, string expression)
    {
        PinnedValue made = new(path, line, expression);
        if (Open.TryGetValue(path, out TextDocument? text))
        {
            made.At.Attach(text);
        }
        return made;
    }
}
