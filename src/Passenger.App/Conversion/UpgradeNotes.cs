using Passenger.App.Run;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Conversion;

/// <summary>What a look at a step left for a person, kept by the folder: the file and line (from 1; 0 for the file alone), the words
/// of the file it is about, by which it is found again, what is said, its project, and whether the project surely doesn't
/// build until it is seen to, which it does while it stays on .NET Framework.</summary>
public sealed record KeptUpgradeNote([property: KeptPath] string Path, int Line, int Column, string? Named, KeptWords Said, [property: KeptPath] string Project, bool Breaks);

/// <summary>The notes of the folder's last looks at upgrading, listed in Problems' Upgrade tab until each is seen to: one whose
/// words are gone from its file goes by itself, the rest move with the words they are about, and any goes as the person
/// says. Kept with the folder (<see cref="Workspace.WorkspaceState.UpgradeNotes"/>), so they are there at the next start.</summary>
public sealed class UpgradeNotes
{
    /// <summary>The most kept.</summary>
    public const int Limit = 2000;

    public IReadOnlyList<KeptUpgradeNote> All { get; private set; } = [];

    /// <summary>The notes changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The notes as the folder kept them.</summary>
    public void Restore(IReadOnlyList<KeptUpgradeNote> kept) => Take(kept);

    /// <summary>What a look found of its projects, in place of what an earlier one had of them.</summary>
    public void Keep(IReadOnlyList<ProjectPlan> plans)
    {
        HashSet<string> looked = [.. plans.Select(p => p.Name)];
        Take([.. All.Where(n => !looked.Contains(n.Project)),
            .. plans.SelectMany(p => p.Notes.Select(n => Kept(n, p, moved: false)))]);
    }

    /// <summary>These projects written: what is left of them, which on modern .NET they don't build for, and what was written for the
    /// person in their code.</summary>
    public void Add(IReadOnlyList<ProjectPlan> made)
    {
        HashSet<string> written = [.. made.Select(p => p.Name)];
        Take([.. All.Where(n => !written.Contains(n.Project)), .. made.SelectMany(p => p.Notes.Concat(p.Done).Select(n => Kept(n, p, moved: p.Target is not null)))]);
    }

    private static KeptUpgradeNote Kept(PlannedNote note, ProjectPlan plan, bool moved) => new(note.Path, note.Line, note.Column, note.Named, note.What.Keep(), plan.Name, note.Breaks && moved);

    /// <summary>A note the person has seen to.</summary>
    public void Remove(Problem listed) => Take([.. All.Where(n => Of(n) != listed)]);

    public IReadOnlyList<Problem> Problems => [.. All.Select(Of)];

    /// <summary>Where the notes about these files (all for null) are in their text as it now stands, those whose words are gone
    /// left out. It reads each file once, off the window's thread.</summary>
    public async Task LocateAsync(Func<string, string?> read, IReadOnlyCollection<string>? files = null)
    {
        IReadOnlyList<KeptUpgradeNote> asked = All;
        IReadOnlyList<KeptUpgradeNote> found = await BackgroundWork.Run(() =>
        {
            Dictionary<string, string?> texts = new(PathNames.Comparer);
            return (IReadOnlyList<KeptUpgradeNote>)[.. asked.Select(n => files is not null && !files.Contains(n.Path, PathNames.Comparer) ? n
                : Located(n, texts.TryGetValue(n.Path, out string? text) ? text : texts[n.Path] = read(n.Path))).OfType<KeptUpgradeNote>()];
        });
        // Another look's notes came meanwhile, with places of their own.
        if (ReferenceEquals(asked, All) && !found.SequenceEqual(asked))
        {
            Take(found);
        }
    }

    /// <summary>A note at the place nearest its line where its words stand by themselves; null once they stand nowhere.</summary>
    internal static KeptUpgradeNote? Located(KeptUpgradeNote note, string? text)
    {
        if (text is null)
        {
            return null;
        }
        if (note.Named is not { } named)
        {
            return note;
        }
        return PlannedNote.PlaceOf(text, named, note.Line) is (int line, int column) ? note with { Line = line, Column = column } : null;
    }

    private void Take(IReadOnlyList<KeptUpgradeNote> notes)
    {
        All = [.. notes.Take(Limit)];
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static Problem Of(KeptUpgradeNote note)
    {
        Words said = Words.Of(note.Said, typeof(ConversionWords).Assembly);
        return new Problem(note.Breaks ? ProblemSeverity.Error : ProblemSeverity.Warning, said.English, null, note.Path, new TextPosition(Math.Max(note.Line - 1, 0), Math.Max(note.Column - 1, 0)), note.Project)
        {
            Worded = said, Unplaced = note.Line <= 0,
        };
    }
}
