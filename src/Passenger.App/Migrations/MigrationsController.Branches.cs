using Passenger.App.Editors;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>Two branches that each changed a context's model: its snapshot, which nobody writes, in conflict or merged line by
/// line, and what each side added. <paramref name="Yours"/> is the one migration of the person's to add again on top of
/// theirs, null where they have several; <paramref name="TheirsAt"/> the commit whose snapshot is theirs.</summary>
public sealed record EfBranched(ProjectModel Project, string Context, string Snapshot, bool InConflict, EfMigrationFile? Yours, IReadOnlyList<string> Names, string TheirsAt)
{
    /// <summary>By what each side added, not the list it is in, so a look that finds the same tells nobody.</summary>
    public bool Equals(EfBranched? other) => other is not null && Project == other.Project && Context == other.Context && Snapshot == other.Snapshot
        && InConflict == other.InConflict && Yours == other.Yours && TheirsAt == other.TheirsAt && Names.SequenceEqual(other.Names, StringComparer.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Snapshot, InConflict, TheirsAt);
}

/// <summary>Migrations two branches made apart: told in the window and over the snapshot in conflict, and put right in one step
/// that Undo takes back, as EF Core has it done: theirs taken, one's own migration added again on top. While code is in
/// conflict the window waits, starting no build.</summary>
public sealed partial class MigrationsController
{
    /// <summary>The files a build reads that are in conflict; a page of words in conflict stops none.</summary>
    private IReadOnlyList<string> conflicts = [];

    /// <summary>Whether what is in conflict is being put right by the step here, which works on the build before the merge.</summary>
    private bool addingAgain;

    /// <summary>What two branches did to a context's model, as last looked for; null where nothing is to be put right.</summary>
    public EfBranched? Branched { get; private set; }

    /// <summary>How many looks for <see cref="Branched"/> began: only the last one's answer stands.</summary>
    private int branchesLooked;

    private static bool IsBuilt(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".csproj" or ".props" or ".targets" or ".sln" or ".slnx" or RazorFiles.Component or RazorFiles.Page or ".json" or ".resx";

    /// <summary>Why the window waits: what is in conflict; null while nothing is, or the step here works.</summary>
    public Words? WhyConflictsWait => conflicts.Count == 0 || addingAgain ? null : MigrationsWords.WaitsForConflicts(conflicts.Count, FewNames.Of([.. conflicts.Select(c => Path.GetFileName(c))]));

    /// <summary>Follows what Git has in conflict, as its status was read: nothing is listed while code is, and once none is the
    /// window lists by itself again.</summary>
    public void FollowConflicts(IReadOnlyList<string> inConflict)
    {
        string[] now = [.. inConflict.Where(IsBuilt).Order(StringComparer.Ordinal)];
        if (now.SequenceEqual(conflicts, StringComparer.Ordinal))
        {
            return;
        }
        conflicts = now;
        if (now.Length == 0)
        {
            tried = false;
            Listed = false;
        }
        IdeErrors.Observe(LookForBranchesAsync());
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Looks whether two branches changed a model: each snapshot in conflict, else the listed context's where it holds
    /// more than the last migration's own model does.</summary>
    private async Task LookForBranchesAsync()
    {
        int looked = ++branchesLooked;
        EfBranched? found = null;
        if (bound is { } session && session.Vcs.Repository is not null)
        {
            if (!session.EfProjects.IsWholeOf(session.Projects))
            {
                await session.EfProjects.WholeAsync(() => session.Projects);
            }
            foreach ((ProjectModel project, EfMigrationFile snapshot) in session.EfProjects.Whole is { } read
                ? read.SelectMany(p => p.Migrations.Where(m => m.Id is null).Select(m => (Project: session.Projects.FirstOrDefault(s => PathNames.Same(s.Path, p.Path)), Snapshot: m)))
                    .Where(p => p.Project is not null).Select(p => (p.Project!, p.Snapshot)).ToArray() : [])
            {
                bool inConflict = conflicts.Any(c => PathNames.Same(c, snapshot.File));
                if (inConflict || conflicts.Count == 0 && Listed && PathNames.Same(project.Path, Project?.Path ?? string.Empty) && snapshot.Context == EfTargets.ContextName(Context ?? string.Empty))
                {
                    found ??= await BranchedAsync(session, project, snapshot, inConflict);
                }
            }
        }
        if (looked == branchesLooked && found != Branched)
        {
            Branched = found;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static async Task<EfBranched?> BranchedAsync(ProjectSession session, ProjectModel project, EfMigrationFile snapshot, bool inConflict)
    {
        EfMigrationFile[] migrations = [.. (session.EfProjects.Of(project)?.MigrationsOf(snapshot.Context) ?? []).Where(m => m.Id is not null).OrderBy(m => m.Id, StringComparer.Ordinal)];
        // Merged line by line, the snapshot says what no migration's own model does; where it says the same, nothing is wrong.
        if (migrations.Length < 2 || !inConflict && await BackgroundWork.Run(() => EfEntities.SameModel(CSharpParsing.Parse(Code(snapshot.File)).GetRoot(), CSharpParsing.Parse(Code(migrations[^1].File)).GetRoot()))
            || await session.Vcs.AddedApartAsync() is not { } apart)
        {
            return null;
        }
        HashSet<string> mine = new(apart.Yours, PathNames.Comparer);
        HashSet<string> others = new(apart.Theirs, PathNames.Comparer);
        EfMigrationFile[] yours = [.. migrations.Where(m => mine.Contains(m.File) && !others.Contains(m.File))];
        return yours.Length == 0 || !migrations.Any(m => others.Contains(m.File)) ? null
            : new EfBranched(project, snapshot.Context, snapshot.File, inConflict, yours is [var only] ? only : null, [.. yours.Select(m => EfMigrationSet.NameOf(m.Id!))], apart.TheirsAt);
    }

    /// <summary>What the window says of two branches' migrations, with the step that puts it right where one migration is the
    /// person's and nothing else is in conflict; null for none.</summary>
    public EfGap? BranchedGap => Branched is not { } branched ? null
        : new EfGap(branched.Yours is null ? MigrationsWords.TwoBranchesSeveral(FewNames.Of(branched.Names))
            : WaitsForOthers(branched) ? MigrationsWords.Sentences(MigrationsWords.TwoBranches(branched.Names[0]), MigrationsWords.OthersFirst) : MigrationsWords.TwoBranches(branched.Names[0]),
            branched.Yours is null || WaitsForOthers(branched) ? [] : [new EfFix(EfFixKind.AddAgain, MigrationsWords.AddAgain(branched.Names[0]))], Blocks: false);

    private bool WaitsForOthers(EfBranched branched) => conflicts.Any(c => !PathNames.Same(c, branched.Snapshot));

    /// <summary>Takes theirs and adds the person's migration again on top, as one command of Undo: the database is asked first
    /// and rolled back where it has the migration, by the build before the merge; then their snapshot is taken, the
    /// migration's files go to the Trash, the project is built and dotnet ef adds it anew.</summary>
    public async Task<EfDone> AddAgainAsync()
    {
        if (Branched is not { Yours: { Id: { } id } yours } branched || WaitsForOthers(branched))
        {
            return Said(new EfDone(false, WhyConflictsWait ?? MigrationsWords.NothingToFix));
        }
        string name = EfMigrationSet.NameOf(id);
        addingAgain = true;
        try
        {
            if (await WhyKeptAsync(branched.Project, branched.Context, id, name) is { } kept)
            {
                return Said(new EfDone(false, kept));
            }
            return await CommandAsync(AppActions.AddMigration, MigrationsWords.AddingAgainStage(name), asks: true, CancellationToken.None,
                (setting, work) => AddAgainAsync(setting with { Context = branched.Context }, work, branched, yours, name), Relist.Built | Relist.Listed, build: false);
        }
        finally
        {
            addingAgain = false;
            await LookForBranchesAsync();
        }
    }

    /// <summary>What an open file takes meanwhile, joined into one step of its Undo.</summary>
    private sealed class Joined(TextDocument text, long since) : IDisposable
    {
        public void Dispose() => text.JoinUndoSince(since);
    }

    private async Task<EfDone> AddAgainAsync(EfSetting setting, Working work, EfBranched branched, EfMigrationFile yours, string name)
    {
        VcsController vcs = parts.Session().Vcs;
        if (await vcs.TextAtAsync(branched.TheirsAt, branched.Snapshot) is not { } theirs)
        {
            return new EfDone(false, MigrationsWords.TheirsUnread(Path.GetFileName(branched.Snapshot)));
        }
        string written = EfMigrationFile.WrittenIn(yours.File);
        string? folder = Path.GetDirectoryName(written) is { } into ? PathNames.Relative(into, branched.Project.Folder) : null;
        using CommandHistory.Recording recording = parts.Editors.Commands.RecordWrites(MigrationsWords.AddAgain(name));
        recording.Watch(PathNames.Canonical(branched.Snapshot));
        // Open, it is written twice, by their text and by dotnet ef: one step of its own Undo, as the command takes back one.
        using IDisposable? oneStep = parts.Editors.Documents.FirstOrDefault(d => !d.OfNoFile && PathNames.Same(d.Path, branched.Snapshot)) is { } open ? new Joined(open.Text, open.Text.UndoPlace) : null;
        // What the merge's commit is to hold beside the snapshot, each as the disk has it: the files taken away and those made.
        List<string> merged = [.. new[] { written, yours.File }.Select(PathNames.Canonical).Distinct(PathNames.Comparer)];
        if (branched.InConflict)
        {
            VcsOutcome resolved = await vcs.ResolveAsync(branched.Snapshot, theirs);
            if (!resolved.Succeeded)
            {
                return new EfDone(false, resolved.Said);
            }
            // Undo puts Git's word on the files back with their text, the snapshot in conflict again, and Redo what the step made of them.
            recording.Also(new CommandHistory.Part(MigrationsWords.ConflictOf(Path.GetFileName(branched.Snapshot)), _ => null, async redo =>
            {
                VcsOutcome staged = await vcs.StageAsTheyStandAsync(redo ? [branched.Snapshot, .. merged] : merged);
                return !staged.Succeeded ? staged.Said : !redo && await vcs.ReopenConflictAsync(branched.Snapshot) is { Succeeded: false } refused ? refused.Said : null;
            }));
        }
        else if (await vcs.TakeTextAsync(branched.Snapshot, theirs) is { } unwritten)
        {
            return new EfDone(false, unwritten);
        }
        foreach (string file in merged.Where(File.Exists).ToArray())
        {
            recording.Deleted(file, await Trash.MoveAsync(file, () => work));
        }
        parts.FollowWritten([branched.Snapshot, written, yours.File]);
        ReadAgain();
        if (await BuildAsync(setting.Project, setting.Startup, setting.Framework, work) is { } unbuilt)
        {
            return new EfDone(false, MigrationsWords.NotAddedAgain(name, unbuilt));
        }
        EfDone added = await AddIntoAsync(recording, null, setting, name, folder, work, again: true);
        if (!added.Done)
        {
            return added with { Said = MigrationsWords.NotAddedAgain(name, added.Said) };
        }
        if (branched.InConflict && Told is { } told && Path.GetDirectoryName(written) is { } beside)
        {
            merged.AddRange(new[] { $"{told.Id}.cs", $"{told.Id}.Designer.cs" }.Select(made => Path.Combine(beside, made)));
            if (await vcs.StageAsTheyStandAsync([branched.Snapshot, .. merged]) is { Succeeded: false } unstaged)
            {
                return new EfDone(false, unstaged.Said);
            }
        }
        return added;
    }
}
