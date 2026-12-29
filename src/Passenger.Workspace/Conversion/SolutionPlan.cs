using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>One thing a step changes in a project, said before anything is written: what, and why where that isn't plain. One
/// that may be left out (<paramref name="Optional"/>) is named by its id in what a look is given to leave out, and is taken
/// as <paramref name="Chosen"/> says until the person decides.</summary>
public sealed record PlannedChange(string Id, Words What, Words? Why = null, bool Optional = false, bool Chosen = true)
{
    /// <summary>The project whose choice of this change it follows, where several projects take it together or not at all; null
    /// for its own.</summary>
    public string? With { get; init; }
}

/// <summary>What a person has to look at in a project, with its file and line (from 1): nothing a step changes.</summary>
public sealed record PlannedNote(string Path, int Line, Words What)
{
    public int Column { get; init; } = 1;

    /// <summary>The words of the file it is about, by which it is found again as the file changes; null for its line's place
    /// alone.</summary>
    public string? Named { get; init; }

    /// <summary>Whether the project surely doesn't build, or its program doesn't open, until it is seen to.</summary>
    public bool Breaks { get; init; }

    /// <summary>Whether it is only to be known, of what works another way there, with nothing for the person to do.</summary>
    public bool IsTold { get; init; }

    /// <summary>Whether it is a place in the code that works on Windows alone.</summary>
    public bool IsWindowsOnly { get; init; }

    /// <summary>The line and column, from 1, nearest a line where words stand by themselves in a text, no part of a longer name;
    /// null once they stand nowhere.</summary>
    public static (int Line, int Column)? PlaceOf(string text, string named, int line)
    {
        TextSnapshot lines = new TextDocument(text).Snapshot;
        (int Line, int Column)? nearest = null;
        for (int at = text.IndexOf(named, StringComparison.Ordinal); at >= 0; at = text.IndexOf(named, at + 1, StringComparison.Ordinal))
        {
            if ((at > 0 && Joins(text[at - 1])) || (at + named.Length < text.Length && Joins(text[at + named.Length])))
            {
                continue;
            }
            TextPosition place = lines.GetPosition(at);
            if (nearest is not { } had || Math.Abs(place.Line + 1 - line) < Math.Abs(had.Line - line))
            {
                nearest = (place.Line + 1, place.Column + 1);
            }
        }
        return nearest;

        static bool Joins(char c) => c == '_' || char.IsLetterOrDigit(c);
    }
}

/// <summary>A file a step writes: its text as the look read it (null for one it makes) and as it leaves it (null for one it
/// deletes), so what is agreed to is what is written, and only over what was looked at.</summary>
public sealed record PlannedWrite(string Path, string? Before, string? After);

/// <summary>What a step makes of one project: its changes and the files they write, what a person has to look at, or why the
/// project is left whole (<see cref="Left"/>, with the line of its file where one says it), which writes nothing.</summary>
public sealed record ProjectPlan(string Project)
{
    public IReadOnlyList<PlannedChange> Changes { get; init; } = [];

    public IReadOnlyList<PlannedNote> Notes { get; init; } = [];

    /// <summary>What the step does to code that a person may want otherwise, by where its writes leave it, to be listed once written.</summary>
    public IReadOnlyList<PlannedNote> Done { get; init; } = [];

    public IReadOnlyList<PlannedWrite> Writes { get; init; } = [];

    public Words? Left { get; init; }

    /// <summary>The target framework the project moves to; null where it stays on its own.</summary>
    public string? Target { get; init; }

    public int? LeftLine { get; init; }

    /// <summary>The .NET Framework version it is left whole for want of, which a person can have it take.</summary>
    public string? Wants { get; init; }

    public string Name => Path.GetFileNameWithoutExtension(Project);

    /// <summary>The project left whole, for this reason, said at a line of its file where one says it.</summary>
    public static ProjectPlan LeftWhole(string project, Words why, int? line = null) => new(project) { Left = why, LeftLine = line };
}

/// <summary>What a step makes of a solution: each project's plan, in the order they depend on each other, and the .NET releases
/// it can move them to, the one proposed first; none for a step that moves none.</summary>
public sealed record SolutionPlan(IReadOnlyList<ProjectPlan> Projects)
{
    /// <summary>Each as its writes leave it, whichever steps had a part in them.</summary>
    public IReadOnlyList<ProjectPlan> Projects { get; init; } = [.. Projects.Select(ClassicConversion.Counted)];

    public IReadOnlyList<int> Offered { get; init; } = [];

    /// <summary>The release its plans are for.</summary>
    public int? Major { get; init; }
}

/// <summary>What a person decided of a look: the projects left out, and the changes that may be left out (a project's path
/// and a change's id) each taken or not, where that is other than the look proposed.</summary>
public sealed record PlanChoices(IReadOnlySet<string> LeftOut, IReadOnlyDictionary<(string Project, string Change), bool> Changes)
{
    /// <summary>The .NET chosen to move to (10), of those the look offers; null for the first of them.</summary>
    public int? Major { get; init; }

    public static PlanChoices Proposed { get; } = new(new HashSet<string>(), new Dictionary<(string, string), bool>());

    public bool Takes(string project, string change, bool proposed) => Changes.TryGetValue((project, change), out bool taken) ? taken : proposed;
}
