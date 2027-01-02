using Passenger.App.Database;
using Passenger.App.Docking;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>A question before the database or a migration's files change: its title and text, what it is about as rows, its
/// one answer, and whether what it does lasts past Undo, Cancel then the default.</summary>
public sealed record EfQuestion(Words Title, Words Text, IReadOnlyList<AskedRow> Rows, Words Yes, bool Lasting)
{
    /// <summary>What it offers to do first, ticked as it opens (a copy of the database's file kept); null for nothing.</summary>
    public Words? Offer { get; init; }
}

/// <summary>What the person answered an <see cref="EfQuestion"/>: whether they agreed, and to what it offered.</summary>
public readonly record struct EfAnswer(bool Agreed, bool Offered);

/// <summary>The database the app itself uses for a context a design-time factory makes for dotnet ef, where that is another
/// than the factory's: what it is, the connection string dotnet ef can be given to reach it (null where it holds a secret,
/// as dotnet ef takes one only on its command line), and the context's migrations as that database has them, once read.</summary>
public sealed record EfOwnDatabase(EfOpened Opened, string? Given, IReadOnlyList<MigrationRow>? Migrations)
{
    /// <summary>How many of the context's migrations it lacks; null where that was not read.</summary>
    public int? Lacks => Migrations?.Count(m => m.Applied != true);
}

/// <summary>How DB Deck holds a database: its connection to it, null where it lists none, and the person's mark on it.</summary>
public readonly record struct EfHeld(DatabaseSource? Source, DatabaseMark Mark);

/// <summary>The database a context's migrations go to, as EF Core itself says it, and its update: asked first wherever it is
/// not the person's own for development, or where data would go, naming what is changed.</summary>
public sealed partial class MigrationsController
{
    /// <summary>What an agent names the latest migration, before the database's name.</summary>
    public const string Latest = "latest";

    /// <summary>What dotnet ef is asked for the database a context opens.</summary>
    private static readonly string[] OpenedVerb = ["dbcontext", "info", "--json"];

    /// <summary>The database Update Database changes, by EF Core's own word of the chosen context; null until it was listed.</summary>
    public EfOpened? Opened { get; private set; }

    /// <summary>What <see cref="Opened"/> was read from (<see cref="ReadOf"/>).</summary>
    private string? openedRead;

    /// <summary>How DB Deck holds what runs on that database: marked production or read-only, or neither.</summary>
    public DatabaseMark Mark { get; private set; }

    /// <summary>The database the app itself uses, where a factory makes the context for dotnet ef and names another; null otherwise.</summary>
    public EfOwnDatabase? Own { get; private set; }

    /// <summary>The design-time factory dotnet ef makes the chosen context by; null where the app itself, or the context, gives it.</summary>
    public EfFactory? Factory => Context is { } context && Project is { } project && Startup is { } startup
        ? new[] { startup, project }.Distinct().SelectMany(p => bound?.EfProjects.Of(p)?.Factories ?? []).FirstOrDefault(f => f.Context == EfTargets.ContextName(context)) : null;

    /// <summary>Whether the environment chosen is one nothing names (no settings file, launch profile, run configuration or
    /// name of ASP.NET Core's own), so the app would read its plain settings: a slip in typing it, most likely.</summary>
    public bool EnvironmentUnknown => Startup is { } startup && EnvironmentOf(startup).Name is var name && environmentsNamed == startup.Path
        && !named.Append(DefaultOf(startup).Name).Concat(AspNetCoreVariables.Standard).Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The startup project whose files' environments were read (<see cref="named"/>), by path.</summary>
    private string? environmentsNamed;

    /// <summary>The database a context opens taken from what dotnet ef answered, with DB Deck's mark of it; none where it
    /// answered nothing.</summary>
    private async Task TakeOpenedAsync(EfSetting setting, EfOutcome info, string? read)
    {
        // Where dotnet ef reads a file's relative path, whatever folder the run works in.
        ProjectPlace startup = new(setting.Startup.Name, setting.Startup.Folder);
        string? open = parts.Session().Folder;
        EfOpened? now = info.Succeeded ? await BackgroundWork.Run(() => EfOpened.Read(info.Data, startup, open)) : null;
        DatabaseMark mark = now is null ? DatabaseMark.None : (await parts.Deck(now, setting.Context ?? Context)).Mark;
        HoldToPressed();
        (Opened, openedRead, Mark) = (now, now is null ? null : read, mark);
    }

    /// <summary>The database the app itself connects the context to, where a factory makes it for dotnet ef and it is another:
    /// read from the app's code and settings, its migrations by dotnet ef given its connection string.</summary>
    private async Task ReadOwnAsync(EfSetting setting, string context, Working work)
    {
        EfOwnDatabase? own = null;
        if (Factory is not null && Opened is { } opened)
        {
            (EfConnection? found, _) = await ConnectedAsync(parts.Session(), setting.Project, setting.Startup, context, work, running: true);
            ProjectPlace startup = new(setting.Startup.Name, setting.Startup.Folder);
            string? open = parts.Session().Folder;
            if (found is not null && DatabaseDiscovery.Source(found.Name, found.Used, found.Value, found.Folder, found.Packages) is { } source
                && await BackgroundWork.Run(() => EfOpened.Of(source, startup, open)) is var runs && !runs.Same(opened))
            {
                string? given = KeptConnection.Split(source.Kind, source.ConnectionString).Secret.Length == 0 ? source.ConnectionString : null;
                EfOutcome? listed = given is null ? null : await RunAsync(setting with { Context = context }, ["migrations", "list", "--json", "--connection", given], work);
                own = new EfOwnDatabase(runs, given, listed?.Succeeded == true && ReadMigrations(listed.Data) is var rows && rows.All(r => r.Applied is not null) ? rows : null);
            }
        }
        Own = StillShown ? own : Own;
    }

    /// <summary>Updates the database to the latest migration, or to the one given ("0" for none), then lists again. Asked
    /// first, once the build says what would run, wherever that rolls migrations back, drops what holds data, or changes a
    /// database other than one of this machine's in Development. An agent is told the same and goes on by naming the
    /// database as <paramref name="agreed"/>. <paramref name="taking"/>: the migration whose files Undo or Redo is about to
    /// take away, which the question names as why.</summary>
    public Task<EfDone> UpdateAsync(string action, string? target, CancellationToken cancel = default, string? agreed = null, string? taking = null, EfPressed? pressed = null)
    {
        string to = Target(target);
        return CommandAsync(action, MigrationsWords.UpdatingStage(to, target ?? string.Empty), asks: true, cancel, async (setting, work) =>
        {
            (setting, EfDone? unread) = await ListedNowAsync(setting, work);
            if (unread is not null)
            {
                return unread;
            }
            (Words? stopped, string? copy) = await AgreedAsync(setting, Opened, ofContext: true, Migrations, target, agreed, work, taking);
            if (stopped is not null)
            {
                return new EfDone(false, stopped);
            }
            Act();
            EfOpened? changes = Opened;
            work.Say(MigrationsWords.UpdatingStage(to, target ?? string.Empty));
            EfOutcome updated = await RunAsync(setting, target is null ? ["database", "update"] : ["database", "update", target], work);
            if (!updated.Succeeded)
            {
                return await UpdateFailedAsync(setting, updated, copy, work);
            }
            // Its success says the database: the listed migrations up to the target applied, while the listing is of this build.
            if (Listed && setting.Context == Context && migrationsRead is { } listedFrom && UpdatedTo(target) is { } rows
                && await BackgroundWork.Run(() => ReadOf(setting)) == listedFrom && StillShown)
            {
                Migrations = rows;
                reached = true;
                then = Relist.Checked;
            }
            Words said = MigrationsWords.Updated(to, changes?.Named ?? MigrationsWords.ItsDatabase, setting.Context ?? setting.Project.Name, target ?? string.Empty);
            return Done(copy is null ? said : Clauses.Then(said, MigrationsWords.CopyKept(Path.GetFileName(copy))));
        }, Relist.Listed, build: !addingAgain, pressed: pressed);
    }

    /// <summary>The context's migrations and the database it opens as this build has them, read again where the list is of an earlier
    /// one or there is none; with why a command can't go on, null where it can.</summary>
    private async Task<(EfSetting Setting, EfDone? Unread)> ListedNowAsync(EfSetting setting, Working work)
    {
        bool named = setting.Context is not null;
        string? read = await BackgroundWork.Run(() => ReadOf(setting));
        HoldToPressed();
        if (Listed && setting.Context == Context && read is not null && migrationsRead == read && openedRead == read)
        {
            return (setting, null);
        }
        if (await ReadAsync(setting, read, work, contexts: !named, list: read is null || migrationsRead != read) is { } unread)
        {
            return (setting, unread);
        }
        HoldToPressed();
        if (!named && Contexts.Count > 1)
        {
            // Which of several was never chosen, so none is taken for the person.
            Failure = EfGaps.Several;
            return (setting, new EfDone(false, MigrationsWords.FailedFix(Failure.Said, Failure.Fixes[0].Title)));
        }
        return (setting with { Context = Context }, null);
    }

    /// <summary>Updates the database the app itself uses to the latest migration, where a factory has dotnet ef change another.</summary>
    private Task<EfDone> UpdateOwnAsync(EfOwnDatabase own) =>
        CommandAsync(AppActions.UpdateDatabase, MigrationsWords.UpdatingStage("latest", string.Empty), asks: true, CancellationToken.None, async (setting, work) =>
        {
            // The database the button named, and no other one the build since would give.
            if (own.Given is not { } given || Own?.Given != given)
            {
                return new EfDone(false, MigrationsWords.UpdateChangedSince);
            }
            (Words? stopped, string? copy) = await AgreedAsync(setting, own.Opened, ofContext: false, own.Migrations ?? [.. Migrations.Select(m => m with { Applied = null })], null, null, work);
            if (stopped is not null)
            {
                return new EfDone(false, stopped);
            }
            Act();
            work.Say(MigrationsWords.UpdatingStage("latest", string.Empty));
            EfOutcome updated = await RunAsync(setting, ["database", "update", "--connection", given], work);
            if (!updated.Succeeded)
            {
                // Its own migrations as it has them now, where the list is of the factory's database.
                await ReadOwnAsync(setting, setting.Context!, work);
                return Stopped(setting, updated, work.IsStopped ? null : EfGaps.Broken(updated), own.Migrations, Own?.Migrations, copy, inDeck: false);
            }
            Words said = MigrationsWords.Updated("latest", own.Opened.Named, setting.Context ?? setting.Project.Name, string.Empty);
            await ReadOwnAsync(setting, setting.Context!, work);
            return Done(copy is null ? said : Clauses.Then(said, MigrationsWords.CopyKept(Path.GetFileName(copy))));
        });

    private static string Target(string? target) => target is null ? "latest" : target == MigrationRange.BeforeFirst ? "none" : "other";

    /// <summary>What an update would do asked of the person where it is not theirs alone to lose: null once it may go on, with
    /// the copy kept of the database's file where they took it, else why not. An agent never updates a database the person
    /// marked, whatever it names. <paramref name="ofContext"/>: the database is the one the context's migrations go to;
    /// <paramref name="removing"/>: the migration removed once it is rolled back, which the question is of. A list forgotten meanwhile is
    /// none to decide by, never one with nothing to do.</summary>
    private async Task<(Words? Stopped, string? Copy)> AgreedAsync(EfSetting setting, EfOpened? opened, bool ofContext, IReadOnlyList<MigrationRow> rows, string? target,
        string? agreed, Working work, string? taking = null, string? removing = null)
    {
        HoldToPressed();
        if (ofContext && !Listed)
        {
            return (MigrationsWords.ChosenSince, null);
        }
        MigrationRange range = MigrationRange.Of(rows, target);
        if (range.Empty)
        {
            return (null, null);
        }
        (IReadOnlyList<MigrationRow> applying, IReadOnlyList<MigrationRow> undone) = range;
        EfHeld held = opened is null ? default : await parts.Deck(opened, ofContext ? setting.Context : null);
        bool asksNoOne = parts.AsksNoOne() || Mcp.AgentCall.Current is not null;
        if (asksNoOne && held.Mark != DatabaseMark.None)
        {
            return (MigrationsWords.MarkedForThePerson(held.Mark == DatabaseMark.Production ? MigrationsWords.MarkedProduction(opened!.Named) : MigrationsWords.MarkedReadOnly(opened!.Named),
                AppActions.ScriptMigrations), null);
        }
        IReadOnlyList<EfAtStake> lost = await AtStakeAsync(setting, opened, held.Source, applying, undone, work);
        // The one dotnet ef is given, which the question names.
        string environment = setting.Environment.GetValueOrDefault(AspNetCoreVariables.AspNetCoreEnvironment) ?? EnvironmentOf(setting.Startup).Name;
        bool elsewhere = opened?.Here != true || held.Mark != DatabaseMark.None || !environment.Equals("Development", StringComparison.OrdinalIgnoreCase);
        if (undone.Count == 0 && lost.Count == 0 && !elsewhere)
        {
            return (null, null);
        }
        EfQuestion question = QuestionOf(setting, opened, held.Mark, environment, range, lost, target, taking, removing);
        if (asksNoOne)
        {
            string named = opened?.Database ?? environment;
            return (named.Equals(agreed, StringComparison.OrdinalIgnoreCase) ? null : Words.Joined("\n", [question.Text,
                .. question.Rows.Select(r => Words.Joined(": ", r.Label, r.Words)), MigrationsWords.AgentNames(target: Words.Code(target ?? Latest), database: named)]), null);
        }
        string? copy = question.Offer is null ? null : EfStakes.CopyOf(opened!.File!, (undone.Count > 0 ? undone : applying)[0].Name);
        EfAnswer answer = await parts.Confirm(question);
        if (work.IsStopped || !answer.Agreed)
        {
            return (removing is null ? MigrationsWords.UpdateCancelled : MigrationsWords.RemoveCancelled, null);
        }
        HoldToPressed();
        if (copy is null || !answer.Offered)
        {
            return (null, null);
        }
        work.Say(MigrationsWords.KeepingCopy(Path.GetFileName(copy)));
        Words? uncopied = await BackgroundWork.Run(() => WhyNotCopied(opened!.Kind!.Value.Engine, opened.File!, copy));
        return uncopied is null ? (null, copy) : (MigrationsWords.NotCopied(Path.GetFileName(copy), uncopied), null);
    }

    private static Words? WhyNotCopied(DatabaseEngine engine, string file, string copy)
    {
        try
        {
            engine.CopyFile!(file, copy);
            return null;
        }
        catch (Exception failed) when (DatabaseController.Fails(failed))
        {
            return DatabaseController.Failure(failed, null);
        }
    }

    /// <summary>What the update's migrations may lose of what the database holds, read from their code and counted in it.</summary>
    private async Task<IReadOnlyList<EfAtStake>> AtStakeAsync(EfSetting setting, EfOpened? opened, DatabaseSource? deck, IReadOnlyList<MigrationRow> applying,
        IReadOnlyList<MigrationRow> undone, Working work)
    {
        IReadOnlyList<EfSteps> steps = await StepsAsync(setting.Project, setting.Context, [.. undone.Select(m => (m.Id, EfLosses.Down)), .. applying.Select(m => (m.Id, EfLosses.Up))]);
        if (steps.All(s => s.Losses.Count == 0))
        {
            return [];
        }
        work.Say(MigrationsWords.CountingStage(opened?.Named ?? MigrationsWords.ItsDatabase));
        DatabaseSource? source = deck ?? (opened is { File: { } file, Kind: { } kind } ? DatabaseFiles.Source(setting.Startup.Folder, file, kind) : null);
        if (source is null && opened is not null && setting.Context is { } context
            && (await ConnectedAsync(parts.Session(), setting.Project, setting.Startup, context, work)).Found is { } found
            && DatabaseDiscovery.Source(found.Name, found.Used, found.Value, found.Folder, found.Packages) is { } read
            && EfOpened.Of(read, new ProjectPlace(setting.Startup.Name, setting.Startup.Folder), null).Same(opened))
        {
            source = read;
        }
        return await BackgroundWork.Run(() => EfStakes.ReadAsync(source, steps, work.Stopping), work.Stopping);
    }

    /// <summary>The migrations EF Core warned of as it added them, by id: they may lose data, whatever their code tells.</summary>
    private readonly HashSet<string> warned = new(StringComparer.Ordinal);

    /// <summary>What a migration may lose, as its row says it: what its code drops or narrows, else that EF Core warned of it;
    /// null for nothing.</summary>
    private Words? LosesOf(string id, EfSteps steps)
    {
        EfLoss[] losses = [.. steps.Losses.Where(l => !l.OfType || Opened?.Kind is not { } kind || kind.Engine.HoldsTypes)];
        return losses switch
        {
            [] => warned.Contains(id) ? MigrationsWords.MayLose : null,
            [var only] => only.Said,
            [var first, ..] => MigrationsWords.AndMore(first.Said, losses.Length - 1),
        };
    }

    /// <summary>The listed migrations marked with what each does, and those the database lacks with what they may lose, as
    /// their files now stand.</summary>
    private async Task MarkStepsAsync()
    {
        if (Project is not { } project || Context is not { } context || Migrations.Select(m => m.Id).ToArray() is not { Length: > 0 } listed)
        {
            return;
        }
        IReadOnlyList<EfSteps> steps = await StepsAsync(project, context, [.. listed.Select(id => (id, EfLosses.Up))]);
        if (project != Project || context != Context)
        {
            return;
        }
        Dictionary<string, EfSteps> does = listed.Zip(steps).ToDictionary(m => m.First, m => m.Second, StringComparer.Ordinal);
        MigrationRow[] marked = [.. Migrations.Select(m => does.TryGetValue(m.Id, out EfSteps? of) ? Marked(m, of) : m)];
        if (!marked.SequenceEqual(Migrations))
        {
            Migrations = marked;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A migration with what it does, and what it may lose where the database lacks it, said once.</summary>
    private MigrationRow Marked(MigrationRow migration, EfSteps steps)
    {
        Words? loses = migration.Applied == true ? null : LosesOf(migration.Id, steps);
        return migration with { Loses = loses, Does = EfStep.Summary(steps, lossesApart: loses is not null) };
    }

    /// <summary>What an update of the database to a listed migration does, as its menu item and action say it: a roll back
    /// with how many it takes back, where the database was read to have them.</summary>
    public Words UpdateToTitle(MigrationRow migration) =>
        MigrationRange.Of(Migrations, migration.Id) is { Unread: false, Undone.Count: > 0 and var back } ? ActionTitles.RollBackToNamed(migration.Name, back) : ActionTitles.UpdateDatabaseToNamed(migration.Name);

    /// <summary>Why an update of the database to a listed migration does nothing: the database stands there; null where it does
    /// something, or that was not read.</summary>
    public Words? WhyNotUpdateTo(MigrationRow migration) => Listed && MigrationRange.Of(Migrations, migration.Id).Empty ? MigrationsWords.StandsThere(migration.Name) : null;

    /// <summary>Opens a listed migration's file, never its designer file.</summary>
    public void Open(MigrationRow migration)
    {
        if (FileOf(migration.Id) is { } file)
        {
            parts.OpenFile(file);
        }
    }

    /// <summary>What a migration's Up does as its file last stood, by the file, so a listing of many reads only what changed.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (FileStamp Stamp, EfSteps Up)> stepsRead = new(PathNames.Comparer);

    private EfSteps UpOf(string file)
    {
        if (FileStamp.Of(file) is not { } stamp)
        {
            return EfSteps.None;
        }
        return (stepsRead.TryGetValue(file, out (FileStamp Stamp, EfSteps Up) kept) && kept.Stamp == stamp ? kept : stepsRead[file] = (stamp, StepsIn(file, EfLosses.Up))).Up;
    }

    private static EfSteps StepsIn(string file, string method) => EfLosses.Of(CSharpParsing.Parse(VisualBasicNames.IsFile(file) ? Ef6VisualBasic.AsCSharp(Code(file)) : Code(file), CSharpParsing.Default, file).GetRoot(), method);

    /// <summary>What each of a context's migrations does by the method given, from its file as it now stands.</summary>
    private async Task<IReadOnlyList<EfSteps>> StepsAsync(ProjectModel project, string? context, IReadOnlyList<(string Id, string Method)> asked)
    {
        // The files of a migration added or written since are read before its steps are.
        if (bound is { } session && !session.EfProjects.IsWholeOf(session.Projects))
        {
            await session.EfProjects.WholeAsync(() => session.Projects);
        }
        Dictionary<string, string> files = context is null ? [] : (bound?.EfProjects.Of(project)?.MigrationsOf(context) ?? []).Where(m => m.Id is not null)
            .GroupBy(m => m.Id!).ToDictionary(m => m.Key, m => m.First().File, StringComparer.Ordinal);
        return await BackgroundWork.Run(() => (IReadOnlyList<EfSteps>)[.. asked.Select(a => files.GetValueOrDefault(a.Id) is { } file
            ? a.Method == EfLosses.Up ? UpOf(EfMigrationFile.WrittenIn(file)) : StepsIn(EfMigrationFile.WrittenIn(file), a.Method) : EfSteps.None)]);
    }

    /// <summary>The question before an update: what goes to which database, in which environment, and what is lost.</summary>
    private EfQuestion QuestionOf(EfSetting setting, EfOpened? opened, DatabaseMark mark, string environment, MigrationRange range,
        IReadOnlyList<EfAtStake> lost, string? target, string? taking, string? removing)
    {
        (IReadOnlyList<MigrationRow> applying, IReadOnlyList<MigrationRow> undone) = range;
        Words database = opened?.Named ?? MigrationsWords.DatabaseUnknown;
        List<AskedRow> rows =
        [
            new(MigrationsWords.DatabaseLabel, mark switch
            {
                DatabaseMark.Production => MigrationsWords.MarkedProduction(database),
                DatabaseMark.ReadOnly => MigrationsWords.MarkedReadOnly(database),
                _ => database,
            }, StyleClasses.Strong),
            new(MigrationsWords.EnvironmentLabel, EnvironmentUnknown ? MigrationsWords.EnvironmentUnnamed(environment) : Words.Verbatim(environment)),
            new(MigrationsWords.ContextLabel, Words.Verbatim(setting.Context ?? setting.Project.Name)),
        ];
        if (removing is not null)
        {
            rows.Insert(0, new(MigrationsWords.MigrationLabel, Words.Verbatim(removing)));
        }
        if (applying.Count > 0)
        {
            rows.Add(new(MigrationsWords.AppliesLabel, FewNames.Of([.. applying.Select(m => m.Name)])));
        }
        if (lost.Count > 0)
        {
            rows.Add(new(MigrationsWords.LosesLabel, Words.Joined("\n", [.. lost.Select(l => l.Said)]), StyleClasses.Error));
        }
        Words text = removing is not null ? MigrationsWords.RemoveAppliedQuestion
            : undone.Count > 0 && taking is not null ? MigrationsWords.TakingApplied(taking)
            : undone.Count > 0
            ? MigrationsWords.RollBackQuestion(Target(target), string.Join(", ", undone.Select(m => m.Name)), target ?? string.Empty)
            : lost.Count > 0 ? MigrationsWords.UpdateLosesQuestion(applying.Count) : MigrationsWords.UpdateQuestion(applying.Count);
        if (range.Unread)
        {
            text = MigrationsWords.Sentences(text, MigrationsWords.UpdateUnread);
        }
        (Words title, Words goes) = removing is not null ? (ActionTitles.RemoveLastMigration, MigrationsWords.RollBackAndRemove)
            : undone.Count > 0 ? (MigrationsWords.RollBackTitle(undone.Count), MigrationsWords.RollBack) : (ActionTitles.UpdateDatabase, ActionTitles.UpdateDatabase);
        return new EfQuestion(title, text, rows, goes, Lasting: true)
        {
            Offer = (undone.Count > 0 || lost.Count > 0) && opened is { File: { } file, Kind.Engine.CopyFile: not null } && File.Exists(file)
                ? MigrationsWords.KeepCopy(Path.GetFileName(EfStakes.CopyOf(file, (undone.Count > 0 ? undone : applying)[0].Name))) : null,
        };
    }

    /// <summary>A failed update read into why, and how far it came, the list read again: the migrations before the one that
    /// failed stay applied.</summary>
    private async Task<EfDone> UpdateFailedAsync(EfSetting setting, EfOutcome outcome, string? copy, Working work)
    {
        IReadOnlyList<MigrationRow>? before = StillShown ? Migrations : null;
        EfBroken? broken = work.IsStopped ? null : EfGaps.Broken(outcome);
        bool again = broken is not null && await ReadAfterAsync(async () => await ReadAsync(setting, await BackgroundWork.Run(() => ReadOf(setting)), work, contexts: false));
        EfTable? table = broken is null ? null : (await StepsAsync(setting.Project, setting.Context, [(broken.Id, broken.Undoing ? EfLosses.Down : EfLosses.Up)]))[0].FailedAt(broken.Statement);
        EfDone failed = Stopped(setting, outcome, broken, before, again ? Migrations : null, copy, inDeck: true, table);
        if (broken is not null && again)
        {
            Migrations = [.. Migrations.Select(m => m with { Failed = m.Id == broken.Id })];
            Told = new MigrationTold(broken.Id);
        }
        return failed;
    }

    /// <summary>What a failed update says: the migration it stopped at with the database's own reason, how far it came by the
    /// migrations it had <paramref name="before"/> and has <paramref name="after"/> (where both were read), and where the copy
    /// kept first is; one that began none says why alone. With <paramref name="inDeck"/>, a button opens the
    /// <paramref name="table"/> it stopped at in the context's database, which is the one that failed, else that database.</summary>
    private EfDone Stopped(EfSetting setting, EfOutcome outcome, EfBroken? broken, IReadOnlyList<MigrationRow>? before, IReadOnlyList<MigrationRow>? after, string? copy, bool inDeck,
        EfTable? table = null)
    {
        if (broken is null)
        {
            EfDone plain = Failed(setting, outcome);
            if (copy is null)
            {
                return plain;
            }
            Failure = Failure! with { Said = MigrationsWords.Sentences(MigrationsWords.FailedSentence(Failure.Said.WithoutFullStop()), MigrationsWords.CopyStands(Path.GetFileName(copy))) };
            return new EfDone(false, Failure.Said);
        }
        string name = (after ?? before)?.FirstOrDefault(m => m.Id == broken.Id)?.Name ?? broken.Id;
        Words said = broken.Undoing ? MigrationsWords.RollBackBroke(name, broken.Why) : MigrationsWords.MigrationBroke(name, broken.Why);
        if (before is not null && after is not null && before.Concat(after).All(m => m.Applied is not null))
        {
            HashSet<string> had = [.. before.Where(m => m.Applied == true).Select(m => m.Id)];
            string[] applied = [.. after.Where(m => m.Applied == true && !had.Contains(m.Id)).Select(m => m.Name)];
            string[] undone = [.. after.Where(m => m.Applied == false && had.Contains(m.Id)).Reverse().Select(m => m.Name)];
            said = MigrationsWords.Sentences(said, applied.Length > 0 ? MigrationsWords.AppliedBefore(applied.Length, FewNames.Of(applied))
                : undone.Length > 0 ? MigrationsWords.UndoneBefore(undone.Length, FewNames.Of(undone)) : MigrationsWords.NothingBefore);
        }
        if (copy is not null)
        {
            said = MigrationsWords.Sentences(said, MigrationsWords.CopyStands(Path.GetFileName(copy)));
        }
        List<EfFix> fixes = [new(EfFixKind.OpenMigration, MigrationsWords.OpenMigration(name)) { On = broken.Id }];
        if (inDeck)
        {
            fixes.Add(table is not null ? new EfFix(EfFixKind.OpenTable, MigrationsWords.OpenTable(table.Place)) { Table = table }
                : new EfFix(EfFixKind.OpenDatabase, setting.Context is { } context ? ActionTitles.MigrationsDatabaseOf(context) : ActionTitles.MigrationsDatabase));
        }
        Failure = new EfGap(said, [.. fixes, new EfFix(EfFixKind.ShowOutput, MigrationsWords.ShowOutput)]) { Broke = broken.Id };
        return new EfDone(false, Failure.Said);
    }

    /// <summary>The table a failed migration stopped at asked for in DB Deck, by its row's button.</summary>
    public event EventHandler<EfTable>? TableAsked;

    /// <summary>What the window's own rows lead to: the file a migration or a factory is in, dotnet ef's output, the
    /// context's database, the environments, or the app's own database updated.</summary>
    private void Follow(EfFix fix)
    {
        switch (fix.Kind)
        {
            case EfFixKind.OpenMigration when fix.On is { } id && FileOf(id) is { } file:
                parts.OpenFile(file);
                break;
            case EfFixKind.OpenFactory when Factory is { } factory:
                parts.GoTo(factory.File, factory.At);
                break;
            case EfFixKind.ShowListed when Elsewhere?.Listed is { } listed:
                ChooseProject(listed.Project.Path);
                break;
            case EfFixKind.AddAgain:
                IdeErrors.Observe(AddAgainAsync());
                break;
            case EfFixKind.CompareBefore when rewritten is { } anew:
                CompareAsked?.Invoke(this, anew);
                break;
            case EfFixKind.ResolveConflicts:
                ActionAsked?.Invoke(this, AppActions.ResolveConflicts);
                break;
            case EfFixKind.ShowOutput:
                parts.Dock.Show(ToolWindowIds.Build);
                break;
            case EfFixKind.OpenTable when fix.Table is { } table:
                TableAsked?.Invoke(this, table);
                break;
            case EfFixKind.OpenDatabase:
                ActionAsked?.Invoke(this, AppActions.MigrationsDatabase);
                break;
            case EfFixKind.UpdateOwn when Own is { } own:
                IdeErrors.Observe(UpdateOwnAsync(own));
                break;
            case EfFixKind.AddMigration:
                ActionAsked?.Invoke(this, AppActions.AddMigration);
                break;
            case EfFixKind.ChooseStartup or EfFixKind.ChooseContext or EfFixKind.ChooseEnvironment:
                ChoiceAsked?.Invoke(this, fix.Kind);
                break;
        }
    }

    /// <summary>The file a migration of the chosen context is written in, its designer file aside; null where none is known.</summary>
    public string? FileOf(string id) => Project is { } project && Context is { } context
        && bound?.EfProjects.Of(project)?.MigrationsOf(context).FirstOrDefault(m => m.Id == id) is { } migration ? EfMigrationFile.WrittenIn(migration.File) : null;

    /// <summary>What the window tells beside the gaps, none of which keeps dotnet ef from working: an environment nothing
    /// names, and an app that uses another database than the factory's, with what to do about each.</summary>
    public IReadOnlyList<EfGap> Notices
    {
        get
        {
            List<EfGap> notices = [];
            if (WhyConflictsWait is { } waits && (BranchedGap is not { Fixes.Count: > 0 }))
            {
                notices.Add(new EfGap(waits, [new EfFix(EfFixKind.ResolveConflicts, ActionTitles.ResolveConflicts)]));
            }
            if (BranchedGap is { } branched)
            {
                notices.Add(branched);
            }
            if (RewrittenGap is { } anew)
            {
                notices.Add(anew);
            }
            if (Elsewhere is { } elsewhere)
            {
                notices.Add(new EfGap(elsewhere.Said, elsewhere.Listed is { } uses ? [new EfFix(EfFixKind.ShowListed, MigrationsWords.ShowSet(uses.Named))] : [], Blocks: false));
            }
            if (EnvironmentUnknown && Startup is { } startup)
            {
                notices.Add(new EfGap(MigrationsWords.EnvironmentUnknown(project: startup.Name, environment: EnvironmentOf(startup).Name),
                    [new EfFix(EfFixKind.ChooseEnvironment, ActionTitles.MigrationsEnvironment)], Blocks: false));
            }
            if (Own is { } own && Factory is { } factory)
            {
                Words said = own.Lacks switch
                {
                    null => MigrationsWords.OwnElsewhere(own.Opened.Named, factory.Name),
                    0 => MigrationsWords.OwnUpToDate(own.Opened.Named, factory.Name),
                    { } lacks => MigrationsWords.OwnLacks(database: own.Opened.Named, count: lacks, factory: factory.Name),
                };
                notices.Add(new EfGap(own.Given is null ? SharedWords.Sentences(said, MigrationsWords.OwnHoldsSecret) : said,
                    own.Given is null || own.Lacks == 0 ? [] : [new EfFix(EfFixKind.UpdateOwn, MigrationsWords.UpdateOwnFix(own.Opened.Named))], Blocks: false));
            }
            return notices;
        }
    }
}
