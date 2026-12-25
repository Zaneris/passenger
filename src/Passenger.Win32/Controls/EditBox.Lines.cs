namespace Passenger.Win32;

/// <summary>An edit box's lines, kept from change to change: one lays out only the paragraphs it touches, as a program's log grows by a line at a time and a
/// person types in a long text.</summary>
internal unsafe partial class EditBox
{
    private const int Unmeasured = -1;

    private List<(int Start, int Length)>? lines;

    /// <summary>What each line measures, as far as it was asked for: its height, how far down its letters stand, and its width.</summary>
    private readonly List<(int High, int Ascent, int Wide)> sizes = [];

    /// <summary>How many lines it has laid out or measured so far, each time it did one: what a change costs.</summary>
    internal int Steps { get; private set; }

    /// <summary>Its text's lines as it shows them.</summary>
    protected List<(int Start, int Length)> Lines
    {
        get
        {
            if (lines is null)
            {
                List<(int, int)> made = [];
                Fold(0, Unmeasured, made);
                lines = made;
                sizes.Clear();
                sizes.AddRange(Enumerable.Repeat((0, 0, Unmeasured), made.Count));
                Steps += made.Count;
            }
            return lines;
        }
    }

    protected (int High, int Ascent, int Wide) SizeOf(int line)
    {
        (int Start, int Length) held = Lines[line];
        if (sizes[line].Wide == Unmeasured)
        {
            sizes[line] = Measured(held);
            Steps++;
        }
        return sizes[line];
    }

    protected virtual (int High, int Ascent, int Wide) Measured((int Start, int Length) line) => (Face.Height, Face.Ascent, Along(line, line.Length));

    /// <summary>The line a character is in, the later of two where one wraps.</summary>
    protected int LineOf(int character)
    {
        (int low, int high) = (0, Lines.Count - 1);
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            (low, high) = Lines[middle].Start <= character ? (middle, high) : (low, middle - 1);
        }
        return low;
    }

    /// <summary>Lays out the paragraphs a change touched: at a place so many characters went and so many came. The others go on as they are, further on.</summary>
    protected void Lay(int at, int removed, int added)
    {
        if (lines is null)
        {
            return;
        }
        (string text, int more) = (Text, added - removed);
        int from = LineOf(at);
        // What begins a line may be one with the break before it now.
        from = from > 0 && lines[from].Start == at ? from - 1 : from;
        while (from > 0 && !IsBreak(text[lines[from].Start - 1]))
        {
            from--;
        }
        int next = from + 1;
        while (next < lines.Count && (lines[next].Start <= at + removed || !IsBreak(text[lines[next].Start + more - 1])))
        {
            next++;
        }
        List<(int, int)> made = [];
        Fold(lines[from].Start, next < lines.Count ? lines[next].Start + more : Unmeasured, made);
        Steps += made.Count;
        lines.RemoveRange(from, next - from);
        sizes.RemoveRange(from, next - from);
        lines.InsertRange(from, made);
        sizes.InsertRange(from, Enumerable.Repeat((0, 0, Unmeasured), made.Count));
        for (int i = from + made.Count; more != 0 && i < lines.Count; i++)
        {
            lines[i] = (lines[i].Start + more, lines[i].Length);
        }
    }
}
