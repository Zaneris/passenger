using System.Buffers;

namespace Passenger.Dap;

/// <summary>What a program with .NET's logging writes twice, told apart by the entry: its log goes to its console ("info:
/// Shop.Orders[2]", then its message under it) and, as a debugger is attached, to that too ("Shop.Orders: Information: …").
/// The debugger's copy of an entry the console has is left out, whichever comes first: one that comes first is held until
/// the console's does, or until its time is up, when it is the debugger's alone and shown; from then on the entries of its
/// category and level are shown as they come. Read on whatever thread holds the console's gate.</summary>
public sealed class LoggedCopies
{
    /// <summary>How much of the console's last text a copy is looked for in, in characters.</summary>
    private const int Kept = 64 * 1024;

    /// <summary>How many copies shown last are still known by, should the console's come after all.</summary>
    private const int ShownKept = 32;

    private static readonly SearchValues<char> LineEnds = SearchValues.Create("\r\n");

    private readonly List<Copy> held = [];
    private readonly List<Copy> shown = [];

    /// <summary>The categories, with their levels, whose entries only the debugger was given.</summary>
    private readonly HashSet<(string Category, string Level)> debuggersAlone = [];

    /// <summary>Where the messages already taken for a copy's stand in the console's text, counted from its first character.</summary>
    private readonly HashSet<long> taken = [];

    /// <summary>Where the last message taken of a category's same words stands: every one before it is taken too, as each copy
    /// takes the first left, so a program logging the same words over and over has none of them walked again.</summary>
    private readonly Dictionary<(string Category, string Message), long> lastTaken = [];

    /// <summary>How many of the console's characters were looked at for copies, for a test of what many entries cost.</summary>
    public long Looked { get; private set; }

    private char[] text = [];
    private int length;

    /// <summary>How much of the console's text was dropped before what is kept.</summary>
    private long dropped;

    /// <summary>An entry the debugger was given: its lines as it came, and where the console's text is still to be looked at
    /// for it.</summary>
    private sealed record Copy(string Line, string Category, string Level, string Message, long Since)
    {
        public long From { get; set; }
    }

    /// <summary>When the first copy held came; null with none held.</summary>
    public long? HeldSince => held.Count > 0 ? held[0].Since : null;

    /// <summary>Text a program wrote to its console, as shown, after what it wrote before: the copies held that it holds
    /// the entries of are left out.</summary>
    public void Written(ReadOnlySpan<char> wrote)
    {
        Keep(wrote);
        held.RemoveAll(Find);
        shown.RemoveAll(ComesAfterAll);
    }

    /// <summary>A line the program gave its debugger, come at <paramref name="now"/>: whether it is shown now, as one that is no
    /// log's entry is and one only the debugger is given; else it is left out, or held (<see cref="HeldSince"/>).</summary>
    public bool Shows(string line, long now)
    {
        if (Entry(line) is not (string category, string level, string message))
        {
            return true;
        }
        Copy copy = new(line, category, level, message, now) { From = dropped };
        if (Find(copy))
        {
            debuggersAlone.Remove((category, level));
            return false;
        }
        if (debuggersAlone.Contains((category, level)))
        {
            Remember(copy);
            return true;
        }
        held.Add(copy);
        return false;
    }

    /// <summary>The copies held that came by <paramref name="until"/>, and the others of their categories and levels, which only the
    /// debugger was given: shown now, in the order they came.</summary>
    public IReadOnlyList<string> LetOut(long until)
    {
        foreach (Copy copy in held)
        {
            if (copy.Since <= until)
            {
                debuggersAlone.Add((copy.Category, copy.Level));
            }
        }
        List<string> lines = [];
        held.RemoveAll(copy =>
        {
            if (!debuggersAlone.Contains((copy.Category, copy.Level)))
            {
                return false;
            }
            lines.Add(copy.Line);
            Remember(copy);
            return true;
        });
        return lines;
    }

    /// <summary>Lets go of the copies held, for a console cleared.</summary>
    public void Clear() => held.Clear();

    /// <summary>Whether a copy shown as the debugger's alone is in the console after all, whose category's copies wait for theirs again.</summary>
    private bool ComesAfterAll(Copy late)
    {
        if (!Find(late))
        {
            return false;
        }
        debuggersAlone.Remove((late.Category, late.Level));
        return true;
    }

    private void Remember(Copy copy)
    {
        shown.Add(copy);
        if (shown.Count > ShownKept)
        {
            shown.RemoveAt(0);
        }
    }

    /// <summary>A log's entry as .NET's logging writes one for a debugger, "category: Level: message"; null for any other line.</summary>
    private static (string Category, string Level, string Message)? Entry(string line)
    {
        int first = line.AsSpan().IndexOfAny(LineEnds);
        ReadOnlySpan<char> head = first < 0 ? line : line.AsSpan(0, first);
        (int at, string level) = (-1, string.Empty);
        foreach (string each in Levels)
        {
            // The first level named is the entry's, any other its message's.
            if (head.IndexOf($": {each}:", StringComparison.Ordinal) is > 0 and int found && (at < 0 || found < at))
            {
                (at, level) = (found, each);
            }
        }
        if (at < 0)
        {
            return null;
        }
        // Its message's first line may be empty, as an exception's logged with no words of its own.
        foreach (ReadOnlySpan<char> said in line.AsSpan(at + level.Length + 3).EnumerateLines())
        {
            if (!said.IsWhiteSpace())
            {
                return (head[..at].ToString(), level, said.Trim().ToString());
            }
        }
        return null;
    }

    /// <summary>The levels of .NET's logging, as an entry written for a debugger names them.</summary>
    private static readonly string[] Levels = ["Information", "Debug", "Warning", "Error", "Trace", "Critical"];

    /// <summary>Whether the console's text holds a copy's entry, that text then taken for it alone; what was looked through is
    /// passed over the next time.</summary>
    private bool Find(Copy copy)
    {
        long begins = lastTaken.TryGetValue((copy.Category, copy.Message), out long last) ? Math.Max(copy.From, last + 1) : copy.From;
        int from = (int)Math.Max(0, begins - dropped);
        ReadOnlySpan<char> all = text.AsSpan(0, length);
        while (true)
        {
            int at = all[from..].IndexOf(copy.Message, StringComparison.Ordinal);
            Looked += at < 0 ? all.Length - from : at + copy.Message.Length;
            if (at < 0)
            {
                break;
            }
            at += from;
            int end = at + copy.Message.Length;
            if (EndsThere(all, end) && Under(all[..at], copy.Category) && taken.Add(dropped + at))
            {
                lastTaken[(copy.Category, copy.Message)] = dropped + at;
                return true;
            }
            from = at + 1;
        }
        copy.From = dropped + Math.Max(0, all.LastIndexOf('\n') + 1);
        return false;
    }

    /// <summary>Whether a message ends where its line does, or a JSON text its quote.</summary>
    private static bool EndsThere(ReadOnlySpan<char> all, int end)
    {
        ReadOnlySpan<char> after = all[end..].TrimStart(' ');
        return after.IsEmpty || after[0] is '\r' or '\n' || end < all.Length && all[end] == '"';
    }

    /// <summary>Whether the text before a message is its entry's head: its category, as a whole name with the event's number or a quote
    /// after it, on the message's line or one above, every line between indented as an entry's own are.</summary>
    private static bool Under(ReadOnlySpan<char> before, string category)
    {
        while (true)
        {
            int start = before.LastIndexOf('\n') + 1;
            ReadOnlySpan<char> line = before[start..];
            if (line.IndexOf(category, StringComparison.Ordinal) is >= 0 and int at)
            {
                int end = at + category.Length;
                return (at == 0 || line[at - 1] is ' ' or '"' or '>') && end < line.Length && line[end] is '[' or '"';
            }
            if (start == 0 || line is not [' ', ..])
            {
                return false;
            }
            before = before[..(start - 1)];
        }
    }

    /// <summary>Puts text after what is kept, the oldest dropped once twice what is kept waits.</summary>
    private void Keep(ReadOnlySpan<char> wrote)
    {
        if (wrote.Length > Kept)
        {
            dropped += length + wrote.Length - Kept;
            length = 0;
            wrote = wrote[^Kept..];
            taken.Clear();
            lastTaken.Clear();
        }
        if (length + wrote.Length > 2 * Kept)
        {
            int going = length - Kept;
            text.AsSpan(going, Kept).CopyTo(text);
            length = Kept;
            dropped += going;
            taken.RemoveWhere(at => at < dropped);
            foreach ((string, string) gone in lastTaken.Where(last => last.Value < dropped).Select(last => last.Key).ToList())
            {
                lastTaken.Remove(gone);
            }
        }
        if (length + wrote.Length > text.Length)
        {
            Array.Resize(ref text, Math.Min(2 * Kept, Math.Max(2 * text.Length, Math.Max(1024, length + wrote.Length))));
        }
        wrote.CopyTo(text.AsSpan(length));
        length += wrote.Length;
    }
}
