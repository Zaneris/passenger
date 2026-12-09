using System.Collections;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A file's annotations as the gutter reads them, line by line, with no list of every line made: each commit's block
/// named at its first line, its commit's label read from the blame as the row is drawn, and the longest label a line shows,
/// counted by commit (<see cref="CarriedBlame.Labels"/>), so a pause in typing costs what the edits changed.</summary>
public sealed class BlameLabels : IReadOnlyList<string?>
{
    /// <summary>No annotations: no column.</summary>
    public static readonly BlameLabels None = new([], static _ => string.Empty, 0, []);

    private readonly IReadOnlyList<BlameLine> lines;
    private readonly Func<BlameLine, string> label;

    internal BlameLabels(IReadOnlyList<BlameLine> lines, Func<BlameLine, string> label, int longest, IReadOnlyList<string> distinct)
    {
        this.lines = lines;
        this.label = label;
        Longest = longest;
        Distinct = distinct;
    }

    public int Count => lines.Count;

    /// <summary>How many characters the longest label a line shows has.</summary>
    public int Longest { get; }

    /// <summary>Each distinct label shown by at least one line.</summary>
    public IReadOnlyList<string> Distinct { get; }

    /// <summary>A line's label (from zero): its commit's, where its commit's block begins; null below that, in the block.</summary>
    public string? this[int index] => index > 0 && lines[index - 1].Hash == lines[index].Hash ? null : label(lines[index]);

    public IEnumerator<string?> GetEnumerator()
    {
        for (int i = 0; i < lines.Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
