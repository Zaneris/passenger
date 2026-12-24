using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>One thing a step changes in a project, said before anything is written: what, and why where that isn't plain. One
/// that may be left out (<paramref name="Optional"/>) is named by its id in what a look is given to leave out, and is taken
/// as <paramref name="Chosen"/> says until the person decides.</summary>
public sealed record PlannedChange(string Id, Words What, Words? Why = null, bool Optional = false, bool Chosen = true);

/// <summary>What a person has to look at in a project, with its file and line (from 1): nothing a step changes.</summary>
public sealed record PlannedNote(string Path, int Line, Words What);

/// <summary>A file a step writes: its text as the look read it (null for one it makes) and as it leaves it (null for one it
/// deletes), so what is agreed to is what is written, and only over what was looked at.</summary>
public sealed record PlannedWrite(string Path, string? Before, string? After);

/// <summary>What a step makes of one project: its changes and the files they write, what a person has to look at, or why the
/// project is left whole (<see cref="Left"/>, with the line of its file where one says it), which writes nothing.</summary>
public sealed record ProjectPlan(string Project)
{
    public IReadOnlyList<PlannedChange> Changes { get; init; } = [];

    public IReadOnlyList<PlannedNote> Notes { get; init; } = [];

    public IReadOnlyList<PlannedWrite> Writes { get; init; } = [];

    public Words? Left { get; init; }

    public int? LeftLine { get; init; }

    public string Name => Path.GetFileNameWithoutExtension(Project);

    /// <summary>The project left whole, for this reason, said at a line of its file where one says it.</summary>
    public static ProjectPlan LeftWhole(string project, Words why, int? line = null) => new(project) { Left = why, LeftLine = line };
}

/// <summary>What a person decided of a look: the projects left out, and the changes that may be left out (a project's path
/// and a change's id) each taken or not, where that is other than the look proposed.</summary>
public sealed record PlanChoices(IReadOnlySet<string> LeftOut, IReadOnlyDictionary<(string Project, string Change), bool> Changes)
{
    public static PlanChoices Proposed { get; } = new(new HashSet<string>(), new Dictionary<(string, string), bool>());

    public bool Takes(string project, string change, bool proposed) => Changes.TryGetValue((project, change), out bool taken) ? taken : proposed;
}
