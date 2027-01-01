using Passenger.App.Editors;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>Two branches that each changed a context's model: its snapshot, which nobody writes, in conflict or merged line by
/// line, and what each side added. One side's stays, others having it: <paramref name="BaseAt"/> is the commit whose snapshot
/// it is, <paramref name="KeepsYours"/> whether that side is yours. The other's is to be added again on top:
/// <paramref name="Again"/>, null where it has several. <paramref name="MergedOn"/>: the remote's branch that has the merge
/// already, whose migrations are nobody's to change; null for none.</summary>
public sealed record EfBranched(ProjectModel Project, string Context, string Snapshot, bool InConflict, EfMigrationFile? Again, IReadOnlyList<string> Names, string BaseAt,
    bool KeepsYours, string? MergedOn)
{
    /// <summary>By what each side added, not the list it is in nor the project as it was read then, so a look that finds the
    /// same tells nobody.</summary>
    public bool Equals(EfBranched? other) => other is not null && PathNames.Same(Project.Path, other.Project.Path) && Context == other.Context && Snapshot == other.Snapshot
        && InConflict == other.InConflict && Again == other.Again && BaseAt == other.BaseAt && KeepsYours == other.KeepsYours && MergedOn == other.MergedOn && Names.SequenceEqual(other.Names, StringComparer.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Snapshot, InConflict, BaseAt);
}

/// <summary>A migration's file as it was before the migration was added again: its text and its file's name.</summary>
public sealed record EfBefore(string Text, string Named);

/// <summary>A migration dotnet ef wrote anew without what was written by hand in the file it had, which its new one could not
/// take over: to be compared with it.</summary>
public sealed record EfRewritten(string Id, string Name, string File, EfBefore Before);

/// <summary>Migrations two branches made apart: told in the window and over the snapshot in conflict, and put right in one step
/// that Undo takes back, as EF Core has it done: the side others have stays, the other's migration added again on top. While
/// code is in conflict the window waits, starting no build.</summary>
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
        HashSet<string> onTop = new(apart.OnTop, PathNames.Comparer);
        HashSet<string> stays = new(apart.Base, PathNames.Comparer);
        EfMigrationFile[] again = [.. migrations.Where(m => onTop.Contains(m.File) && !stays.Contains(m.File))];
        return again.Length == 0 || !migrations.Any(m => stays.Contains(m.File)) ? null
            : new EfBranched(project, snapshot.Context, snapshot.File, inConflict, again is [var only] ? only : null, [.. again.Select(m => EfMigrationSet.NameOf(m.Id!))], apart.BaseAt,
                apart.KeepsYours, apart.MergedOn);
    }

    /// <summary>What the window says of two branches' migrations, with the step that puts it right where one migration is to be
    /// added again and nothing else is in conflict. Merged where others have it, a migration on top is what is left to do.
    /// Null for none.</summary>
    public EfGap? BranchedGap
    {
        get
        {
            if (Branched is not { } branched)
            {
                return null;
            }
            if (branched.MergedOn is { } on)
            {
                return new EfGap(MigrationsWords.TwoBranchesMerged(on), [new EfFix(EfFixKind.AddMigration, ActionTitles.AddMigration)], Blocks: false);
            }
            if (branched.Again is null)
            {
                Words names = FewNames.Of(branched.Names);
                return new EfGap(branched.KeepsYours ? MigrationsWords.TwoBranchesYoursSeveral(names) : MigrationsWords.TwoBranchesSeveral(names), [], Blocks: false);
            }
            Words said = branched.KeepsYours ? MigrationsWords.TwoBranchesYours(branched.Names[0]) : MigrationsWords.TwoBranches(branched.Names[0]);
            return WaitsForOthers(branched) ? new EfGap(SharedWords.Sentences(said, MigrationsWords.OthersFirst), [], Blocks: false)
                : new EfGap(said, [new EfFix(EfFixKind.AddAgain, AgainTitle(branched))], Blocks: false);
        }
    }

    private static Words AgainTitle(EfBranched branched) => branched.KeepsYours ? MigrationsWords.AddAgainOnYours(branched.Names[0]) : MigrationsWords.AddAgain(branched.Names[0]);

    private bool WaitsForOthers(EfBranched branched) => conflicts.Any(c => !PathNames.Same(c, branched.Snapshot));

    /// <summary>What dotnet ef wrote anew without what was written by hand before, until it is applied or gone; null for none.</summary>
    private EfRewritten? rewritten;

    /// <summary>A migration written anew and its file from before asked to be compared, by the row's button.</summary>
    public event EventHandler<EfRewritten>? CompareAsked;

    private EfGap? RewrittenGap => rewritten is { } anew && Migrations.Any(m => m.Id == anew.Id && m.Applied != true)
        ? new EfGap(MigrationsWords.WrittenAnew(anew.Name), [new EfFix(EfFixKind.CompareBefore, MigrationsWords.CompareBefore)], Blocks: false) : null;

    /// <summary>Whether a migration's file from before now stands in the place of the one dotnet ef wrote (<see cref="EfCarry"/>).</summary>
    private async Task<bool> CarriedAsync(EfBefore before, string file) =>
        await BackgroundWork.Run(() => EfCarry.StandsFor(CSharpParsing.Parse(before.Text).GetRoot(), CSharpParsing.Parse(Code(file)).GetRoot()))
        && await parts.Session().Vcs.TakeTextAsync(file, before.Text) is null;

    /// <summary>Takes the model of the side that stays and adds the other's migration again on top, as one command of Undo: the
    /// database is asked first and rolled back where it has the migration, by the build before the merge; then the snapshot is
    /// taken, the migration's files go to the Trash, the project is built and dotnet ef adds it anew.</summary>
    public async Task<EfDone> AddAgainAsync()
    {
        EfBranched? offered = Branched;
        // Looked at again, as the merge may have been pushed since.
        await LookForBranchesAsync();
        if (Branched is not { Again: { Id: { } id } again, MergedOn: null } branched || branched != offered || WaitsForOthers(branched))
        {
            return Said(new EfDone(false, WhyConflictsWait ?? BranchedGap?.Said ?? MigrationsWords.NothingToFix));
        }
        string name = EfMigrationSet.NameOf(id);
        EfQuestion unread = new(AgainTitle(branched), MigrationsWords.AddAgainUnread(name), [], MigrationsWords.AddAgainAnswer, Lasting: false);
        EfPressed pressed = Pressed();
        addingAgain = true;
        try
        {
            TakenOut taken = await TakenOutAsync(branched.Project, branched.Context, id, name, unread, fromElsewhere: true, pressed);
            if (taken.Kept is { } kept)
            {
                return Said(new EfDone(false, kept));
            }
            Words? without = taken.RolledBack.Count == 0 ? null : MigrationsWords.DatabaseStays(FewNames.Of(taken.RolledBack));
            EfDone added = await CommandAsync(AppActions.AddMigration, MigrationsWords.AddingAgainStage(name), asks: true, CancellationToken.None, async (setting, work) =>
            {
                Act();
                EfDone done = await AddAgainAsync(setting with { Context = branched.Context }, work, branched, again, name, without);
                Words said = done.Done && rewritten is not null ? SharedWords.Sentences(done.Said, MigrationsWords.WrittenAnew(name)) : done.Said;
                return done with { Said = without is null ? said : SharedWords.Sentences(said, without.WithoutFullStop()) };
            }, Relist.Built | Relist.Listed, build: false, pressed: pressed);
            // Stopped before it began, it still rolled the database back.
            return without is not null && added.Said.Equals(MigrationsWords.ChosenSince) ? Said(added with { Said = SharedWords.Sentences(added.Said, without.WithoutFullStop()) }) : added;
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

    /// <param name="without">What the database lacks since it was rolled back for this, which Undo leaves so; null for nothing.</param>
    private async Task<EfDone> AddAgainAsync(EfSetting setting, Working work, EfBranched branched, EfMigrationFile again, string name, Words? without)
    {
        VcsController vcs = parts.Session().Vcs;
        string file = Path.GetFileName(branched.Snapshot);
        if (await vcs.TextAtAsync(branched.BaseAt, branched.Snapshot) is not { } stays)
        {
            return new EfDone(false, branched.KeepsYours ? MigrationsWords.YoursUnread(file) : MigrationsWords.TheirsUnread(file));
        }
        string written = EfMigrationFile.WrittenIn(again.File);
        EfBefore before = new(await BackgroundWork.Run(() => Code(written)), Path.GetFileName(written));
        string? folder = Path.GetDirectoryName(written) is { } into ? PathNames.Relative(into, branched.Project.Folder) : null;
        using CommandHistory.Recording recording = parts.Editors.Commands.RecordWrites(AgainTitle(branched));
        recording.Leaves = without;
        recording.Watch(PathNames.Canonical(branched.Snapshot));
        // Open, it is written twice, by the side's text and by dotnet ef: one step of its own Undo, as the command takes back one.
        using IDisposable? oneStep = parts.Editors.Documents.FirstOrDefault(d => !d.OfNoFile && PathNames.Same(d.Path, branched.Snapshot)) is { } open ? new Joined(open.Text, open.Text.UndoPlace) : null;
        // What the merge's commit is to hold beside the snapshot, each as the disk has it: the files taken away and those made.
        List<string> merged = [.. new[] { written, again.File }.Select(PathNames.Canonical).Distinct(PathNames.Comparer)];
        bool merging = vcs.Merge.Operation is not MergeOperation.None;
        if (branched.InConflict && await vcs.ResolveAsync(branched.Snapshot, stays) is { Succeeded: false } unresolved)
        {
            return new EfDone(false, unresolved.Said);
        }
        if (!branched.InConflict && await vcs.TakeTextAsync(branched.Snapshot, stays) is { } unwritten)
        {
            return new EfDone(false, unwritten);
        }
        if (merging)
        {
            // Undo puts Git's word on the files back with their text, a snapshot in conflict so again, and Redo what the step made of them.
            recording.Also(new CommandHistory.Part(branched.InConflict ? MigrationsWords.ConflictOf(file) : VcsWords.IndexPart, _ => null, async redo =>
            {
                VcsOutcome staged = await vcs.StageAsTheyStandAsync(redo || !branched.InConflict ? [branched.Snapshot, .. merged] : merged);
                return !staged.Succeeded ? staged.Said : !redo && branched.InConflict && await vcs.ReopenConflictAsync(branched.Snapshot) is { Succeeded: false } refused ? refused.Said : null;
            }));
        }
        foreach (string gone in merged.Where(File.Exists).ToArray())
        {
            recording.Deleted(gone, await Trash.MoveAsync(gone, () => work));
        }
        parts.FollowWritten([branched.Snapshot, written, again.File]);
        ReadAgain();
        if (await BuildAsync(setting.Project, setting.Startup, setting.Framework, work) is { } unbuilt)
        {
            return new EfDone(false, MigrationsWords.NotAddedAgain(name, unbuilt));
        }
        EfDone added = await AddIntoAsync(recording, null, setting, name, folder, work, before);
        if (!added.Done)
        {
            return added with { Said = MigrationsWords.NotAddedAgain(name, added.Said) };
        }
        if (merging && Told is { } told && Path.GetDirectoryName(written) is { } beside)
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
