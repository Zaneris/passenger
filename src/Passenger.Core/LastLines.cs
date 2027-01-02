namespace Passenger.Core;

/// <summary>The last lines a program wrote, and the exception named above the last stack trace among them, kept however many
/// frames follow it: what a .NET program's end says when an exception ends it, its report's first lines naming the exception
/// and each inner one, the rest frames. A stack overflow, whose report names no more than that, is told with where it
/// stands (<see cref="Overflow"/>). Read by one thread at a time.</summary>
/// <param name="kept">How many of the last lines are kept.</param>
public sealed class LastLines(int kept)
{
    private readonly Queue<string> lines = new();

    /// <summary>The lines naming an exception and its inner ones before a trace's first frame: those coming now, and those
    /// of the last trace to have come.</summary>
    private readonly List<string> naming = [];
    private List<string> thrown = [];

    /// <summary>Whether the last line written was a stack trace's.</summary>
    private bool inTrace;

    /// <summary>The stack overflow whose report the last line written is of; null for any other.</summary>
    private Overflow? overflow;

    public void Heard(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }
        lines.Enqueue(line);
        while (lines.Count > kept)
        {
            lines.Dequeue();
        }
        if (overflow?.Takes(line) == true)
        {
            inTrace = true;
            return;
        }
        overflow = Overflow.Begins(line) ? new Overflow() : null;
        inTrace = IsFrame(line);
        if (inTrace)
        {
            if (naming.Count > 0)
            {
                thrown = [.. naming];
                naming.Clear();
            }
        }
        else if (naming.Count > 0 && GoesOn(line))
        {
            if (naming.Count < MostNaming)
            {
                naming.Add(line);
            }
        }
        else
        {
            naming.Clear();
            naming.Add(line);
        }
    }

    /// <summary>The lines kept of what names an exception, whose message may have any number.</summary>
    private const int MostNaming = 5;

    /// <summary>Whether a line goes on naming the exception the lines before it began to: an inner one, the file one couldn't load,
    /// and, in the runtime's own report of what ended the program, whatever comes before its first frame (#4294).</summary>
    private bool GoesOn(string line)
    {
        ReadOnlySpan<char> trimmed = line.AsSpan().TrimStart();
        return trimmed.StartsWith("--->", StringComparison.Ordinal) || trimmed.StartsWith("File name: ", StringComparison.Ordinal)
            || naming[0].StartsWith(EndedBy, StringComparison.Ordinal) && !trimmed.StartsWith(EndedBy, StringComparison.Ordinal);
    }

    /// <summary>What the runtime's report of an exception that ended the program begins with.</summary>
    private const string EndedBy = "Unhandled exception.";

    /// <summary>The exception the program's writing ended on, its inner ones after it, where a stack trace was the last it
    /// wrote; null where it ended on anything else.</summary>
    public string? Thrown => Naming() is { Count: > 0 } named ? string.Join(" ", named.Select(t => t.Trim())) : null;

    /// <summary><see cref="Thrown"/> where it is the runtime's own word of what ended the program, rather than a trace the
    /// program wrote of something it caught.</summary>
    public string? Crash => overflow is not null || Thrown?.StartsWith(EndedBy, StringComparison.Ordinal) == true ? Thrown : null;

    /// <summary>What the program last said: <see cref="Thrown"/>, else its last line; null where it wrote nothing.</summary>
    public string? Last => Thrown ?? lines.LastOrDefault();

    /// <summary>The last lines, after the lines naming <see cref="Thrown"/> where its frames left them out.</summary>
    public IReadOnlyList<string> Kept => [.. Naming().Where(t => !lines.Contains(t)), .. lines];

    /// <summary>The lines naming what the program's writing ended on, where a trace was the last it wrote.</summary>
    private IReadOnlyList<string> Naming() => overflow is { } over ? [over.Said] : inTrace ? thrown : [];

    /// <summary>Whether a line is a stack trace's: a frame, or the end of an inner exception's frames.</summary>
    private static bool IsFrame(string line)
    {
        ReadOnlySpan<char> trimmed = line.AsSpan().TrimStart();
        return trimmed.StartsWith("at ", StringComparison.Ordinal) || trimmed.StartsWith("--- ", StringComparison.Ordinal);
    }

    /// <summary>A stack overflow as .NET reports it: "Stack overflow.", then its frames, innermost first, those that repeat once
    /// under how often they do, between two lines of dashes. Of those a person is told the one that says most
    /// (<see cref="Said"/>).</summary>
    private sealed class Overflow
    {
        private const string Report = "Stack overflow.";

        /// <summary>The frames kept of a report, which may have thousands that never repeat.</summary>
        private const int Most = 1000;

        /// <summary>The namespaces of code that is nobody's own here: .NET's, the frameworks' and Passenger's.</summary>
        private static readonly string[] Frameworks = ["System.", "Microsoft.", "Internal.", "Interop.", "Windows.", "WinRT.", "MS.", "Avalonia.", "Passenger."];

        /// <summary>The namespaces whose types are the frameworks' controls.</summary>
        private static readonly string[] Controls = ["System.Windows.Forms", "System.Windows.Controls", "Avalonia.Controls", "Microsoft.Maui.Controls", "Microsoft.UI.Xaml.Controls"];

        /// <summary>The types every control derives from, which name none.</summary>
        private static readonly string[] Bases = ["Control", "ScrollableControl", "ContainerControl", "NativeWindow"];

        private readonly List<(string Name, bool Repeats)> frames = [];
        private bool repeating;

        public static bool Begins(string line) => line.Trim() == Report;

        /// <summary>Whether a line goes on with the report, which then keeps it.</summary>
        public bool Takes(string line)
        {
            ReadOnlySpan<char> trimmed = line.AsSpan().Trim();
            if (trimmed.StartsWith("at ", StringComparison.Ordinal))
            {
                if (frames.Count < Most)
                {
                    int end = trimmed.IndexOfAny('(', '[');
                    frames.Add((trimmed[3..(end < 0 ? trimmed.Length : end)].ToString(), repeating));
                }
                return true;
            }
            if (!trimmed.ContainsAnyExcept('-'))
            {
                repeating = !repeating;
                return true;
            }
            // "Repeat 12 times:" before .NET 10, "Repeated 12 times:" since.
            return trimmed.StartsWith("Repeat", StringComparison.Ordinal) && trimmed.EndsWith(" times:", StringComparison.Ordinal);
        }

        /// <summary>The report's first line with the frame that says where: the program's own code among those that repeat, else a
        /// control there, else either among the rest; alone where none is.</summary>
        public string Said => (Of(repeats: true, IsOwn) ?? Of(repeats: true, IsControl) ?? Of(repeats: false, IsOwn) ?? Of(repeats: false, IsControl)) is { } place
            ? $"{Report} at {place}" : Report;

        private string? Of(bool repeats, Func<string, bool> says) => frames.Where(f => f.Repeats == repeats && says(f.Name)).Select(f => f.Name).FirstOrDefault();

        private static bool IsOwn(string frame) => !Frameworks.Any(f => frame.StartsWith(f, StringComparison.Ordinal)) && !frame.EndsWith(CompilerNames.TopLevel, StringComparison.Ordinal);

        private static bool IsControl(string frame)
        {
            string type = frame.LastIndexOf('.') is > 0 and var method ? frame[..method].TrimEnd('.') : frame;
            return type.LastIndexOf('.') is > 0 and var name && Controls.Contains(type[..name]) && !type.Contains('+', StringComparison.Ordinal) && !Bases.Contains(type[(name + 1)..]);
        }
    }
}
