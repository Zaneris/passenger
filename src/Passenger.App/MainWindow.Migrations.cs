using Avalonia.Controls;
using Passenger.App.Database;
using Passenger.App.Migrations;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The window's Migrations: its tool window over the folder's EF Core contexts (<see cref="MigrationsController"/>),
/// the commands it runs as the window's actions, and the questions they ask (a migration's name, a script's range, a gap's
/// fix before a command goes on).</summary>
public partial class MainWindow
{
    private MigrationsController? migrations;
    private MigrationsView? migrationsView;

    /// <summary>The Migrations window's model, which its actions, fixes and an agent's ide_action read and drive.</summary>
    public MigrationsController Migrations => migrations!;

    /// <summary>The Migrations window's view, built as it is first shown or asked for (a gap's Choose fix opening its chooser).</summary>
    public MigrationsView MigrationsView => migrationsView ?? (MigrationsView)Dock[ToolWindowIds.Migrations].Content;

    private void AddMigrations()
    {
        MigrationsController controller = migrations = new MigrationsController(new MigrationsParts(Editors, Bottom, Dock, work, Say, () => session, () => buildRun,
            AskAsync, AskOverAsync, (project, id, version, recording) => session.Packages.InstallAsync(project, id, version, recording),
            (project, packages, recording, alongside) => session.Packages.InstallSetAsync(project, packages, recording, alongside),
            () => session.Packages.FeedAsync(null), FollowWritten, OpenFile, (file, at) => navigator.NavigateTo(file, at), DeckOfAsync,
            () => StateFolder, ShowPendingModelChanges)
        {
            AsksNoOne = () => AgentsOwn,
            IntoProjects = IntoProjects,
            OutOfProjects = OutOfProjects,
        });
        // The NuGet window's update of an EF Core package moves its set, weighed against the project's provider first.
        if (nuget is { } built)
        {
            built.BeforeInstall = controller.WeighUpdateAsync;
        }
        controller.ActionAsked += (_, action) => Request(action);
        // A gap's Choose fix opens the chooser it names, the window shown for it when it is hidden.
        controller.ChoiceAsked += (_, kind) =>
        {
            if (!Dock.IsShown(ToolWindowIds.Migrations))
            {
                ShowToolWindow(ToolWindowIds.Migrations);
            }
            MigrationsView.OpenChooser(kind);
        };
        Docking.ToolWindow shown = new(ToolWindowIds.Migrations, ToolWindowTitles.Migrations, IconKeys.Migrations, () =>
        {
            MigrationsView view = migrationsView = new MigrationsView(controller);
            view.ActionRequested += (_, action) => Request(action);
            // Added after the window marks its tool windows' buttons (ShowActionWork): its own marked as it is built.
            ActionButtons.ShowMarked(view, actions!);
            ActionButtons.Greys(view.Add, A.AddMigration, actions!);
            return view;
        }, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Migrations,
            Serves = ToolWindowServes.EfCore,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = A.ShowMigrations,
            Menus = [new MenuPlace("Tools", 0, 8)],
            Chosen = () => migrationsView?.Chosen,
        };
        Dock.Add(shown);
        // Shown however it is (its action, its stripe button, a layout), it reads every project and lists what it can at once.
        shown.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Docking.ToolWindow.IsSeen) && shown.IsSeen)
            {
                FollowMigrations(session);
                UiThread.Post(ListMigrationsIfShown);
            }
        };
        controller.Changed += (_, _) =>
        {
            ListMigrationsIfShown();
            FollowActionButtons();
            Explorer.Tree.SetWaiting(controller.WaitingFiles, controller.Opened?.Named);
            FollowBranches();
        };
        controller.TableAsked += (_, table) => IdeErrors.Observe(OpenMigrationsTableAsync(table));
        controller.CompareAsked += (_, anew) => IdeErrors.Observe(CompareWithTextAsync(anew.Before.Text, anew.Before.Named, anew.File));
        // dotnet ef builds the project and runs its code.
        Func<ActionContext, Words?> none = _ => Folder is null ? Refusals.NoFolder : Untrusted() ?? (controller.Projects.Count == 0 ? Refusals.NoEfCore : null);
        actions!.Add(new IdeAction(A.MigrationsRefresh, ActionTitles.MigrationsRefresh, ActionGroups.Migrations, c => IdeErrors.Observe(controller.ListAsync(A.MigrationsRefresh)))
        {
            WhyNot = none,
            Menus = [new MenuPlace("Tools/Migrations", 0, 0)],
            Words = ["dotnet ef migrations list", "Entity Framework Core", "EF Core"],
        });
        actions.Add(new IdeAction(A.AddMigration, ActionTitles.AddMigration, ActionGroups.Migrations, c => IdeErrors.Observe(AddMigrationAsync()))
        {
            WhyNot = context => none(context) ?? controller.WhyNotAdd,
            Menus = [new MenuPlace("Tools/Migrations", 0, 1)],
            Words = ["dotnet ef migrations add", "Entity Framework Core", "EF Core"],
        });
        actions.Add(new IdeAction(A.RemoveLastMigration, ActionTitles.RemoveLastMigration, ActionGroups.Migrations, c => IdeErrors.Observe(controller.RemoveLastAsync(A.RemoveLastMigration)))
        {
            WhyNot = none,
            Menus = [new MenuPlace("Tools/Migrations", 0, 2)],
            Words = ["dotnet ef migrations remove"],
        });
        actions.Add(new IdeAction(A.UpdateDatabase, ActionTitles.UpdateDatabase, ActionGroups.Migrations, c => IdeErrors.Observe(controller.UpdateAsync(A.UpdateDatabase, null)))
        {
            WhyNot = none,
            TitleIn = _ => controller.Opened is { } opened ? ActionTitles.UpdateDatabaseOf(opened.Named) : ActionTitles.UpdateDatabase,
            Menus = [new MenuPlace("Tools/Migrations", 1, 0)],
            Words = ["dotnet ef database update", "Apply Migrations"],
        });
        actions.Add(new IdeAction(A.UpdateDatabaseTo, ActionTitles.UpdateDatabaseTo, ActionGroups.Migrations, c =>
        {
            if (migrationsView?.Chosen is { } chosen)
            {
                IdeErrors.Observe(controller.UpdateAsync(A.UpdateDatabaseTo, chosen.Id));
            }
        })
        {
            WhyNot = context => none(context) ?? (migrationsView?.Chosen is { } chosen ? controller.WhyNotUpdateTo(chosen) : MigrationsWords.NoMigrationChosen),
            TitleIn = _ => migrationsView?.Chosen is { } chosen ? controller.UpdateToTitle(chosen) : ActionTitles.UpdateDatabaseTo,
            Menus = [new MenuPlace("Tools/Migrations", 1, 1)],
            Words = ["Roll Back Migration", "dotnet ef database update"],
        });
        actions.Add(new IdeAction(A.ScriptMigrations, ActionTitles.ScriptMigrations, ActionGroups.Migrations, c => IdeErrors.Observe(ScriptMigrationsAsync()))
        {
            WhyNot = none,
            Menus = [new MenuPlace("Tools/Migrations", 2, 0)],
            Words = ["dotnet ef migrations script", "SQL Script"],
        });
        actions.Add(new IdeAction(A.BundleMigrations, ActionTitles.BundleMigrations, ActionGroups.Migrations, c => IdeErrors.Observe(controller.BundleAsync(A.BundleMigrations)))
        {
            WhyNot = none,
            Menus = [new MenuPlace("Tools/Migrations", 2, 1)],
            Words = ["dotnet ef migrations bundle", "efbundle"],
        });
        actions.Add(new IdeAction(A.MigrationsEnvironment, ActionTitles.MigrationsEnvironment, ActionGroups.Migrations, c =>
        {
            ShowToolWindow(ToolWindowIds.Migrations);
            MigrationsView.OpenEnvironments();
        })
        {
            WhyNot = context => none(context) ?? (controller.Startup is null ? Refusals.NoEfCore : null),
            Menus = [new MenuPlace("Tools/Migrations", 3, 0)],
            Words = [Core.AspNetCoreVariables.AspNetCoreEnvironment, Core.AspNetCoreVariables.DotnetEnvironment, "appsettings", "Staging", "Production"],
        });
        actions.Add(new IdeAction(A.MigrationsDatabase, ActionTitles.MigrationsDatabase, ActionGroups.Migrations, c => IdeErrors.Observe(OpenMigrationsDatabaseAsync()))
        {
            WhyNot = context => none(context) ?? (controller.Startup is null ? Refusals.NoEfCore : null),
            TitleIn = _ => controller.Context is { } context ? ActionTitles.MigrationsDatabaseOf(context) : ActionTitles.MigrationsDatabase,
            Menus = [new MenuPlace("Tools/Migrations", 1, 2)],
            Words = ["DB Deck", "Database window", "connection string", "query console"],
        });
        actions.Add(new IdeAction(A.MigrationsFix, ActionTitles.MigrationsFix, ActionGroups.Migrations, c =>
        {
            if (FixMeant(c.ByAgent) is { } fix)
            {
                IdeErrors.Observe(controller.FixAsync(fix));
            }
        })
        {
            WhyNot = context => none(context) ?? (FixMeant(context.ByAgent) is null ? MigrationsWords.NothingToFix : null),
            TitleIn = context => FixMeant(context.ByAgent)?.Title ?? ActionTitles.MigrationsFix,
            Words = ["dotnet tool install dotnet-ef", "Microsoft.EntityFrameworkCore.Design"],
        });
    }

    /// <summary>The fix the action runs, which its title names: the first the window shows that puts something right; for an
    /// agent, the first of those that asks nothing of the person in the window.</summary>
    private EfFix? FixMeant(bool agent) =>
        migrations?.Missing.SelectMany(g => g.Fixes).FirstOrDefault(f => agent ? !f.WindowsAlone : !f.OnlyShows);

    /// <summary>The chosen context's database, by the connection its migrations use, opened in DB Deck: what came
    /// of it.</summary>
    private async Task<EfDone> OpenMigrationsDatabaseAsync() => (await ShowMigrationsDatabaseAsync()).Done;

    /// <summary>The table a failed migration stopped at, opened in DB Deck as a double click on its row would; one the
    /// database does not have is said.</summary>
    private async Task OpenMigrationsTableAsync(EfTable table)
    {
        if ((await ShowMigrationsDatabaseAsync()).Used is not { } used
            || await Database.ReadAsync(used, DatabaseWords.ReadingTableNamed(table.Place), cancel => EfStakes.FindAsync(used, table, cancel)) is not { } found)
        {
            return;
        }
        if (found.Columns.Count == 0)
        {
            Refuse(MigrationsWords.NoSuchTable(database: used.Named, table: table.Place));
            return;
        }
        await OpenTableAsync(used, used.Database, found.Table);
    }

    /// <summary>The chosen context's database shown in DB Deck, its connection there (null where it could not be), and what
    /// came of it.</summary>
    private async Task<(DatabaseSource? Used, EfDone Done)> ShowMigrationsDatabaseAsync()
    {
        (EfConnection? connection, Words? unfound) = await Migrations.ConnectionAsync(A.MigrationsDatabase);
        if (connection is null)
        {
            return (null, new EfDone(false, unfound!));
        }
        if (Passenger.App.Database.DatabaseDiscovery.Source(connection.Name, connection.Used, connection.Value, connection.Folder, connection.Packages) is not { } wanted)
        {
            Refuse(Refusals.NoDatabaseOf(connection.Name));
            return (null, new EfDone(false, Refusals.NoDatabaseOf(connection.Name)));
        }
        // A factory's own database goes by its own name, apart from the app's, which the context's name is.
        if (Migrations.Factory is not null && connection.Assumed && wanted.Database.Length > 0)
        {
            wanted = wanted with { Name = wanted.Database };
        }
        (Passenger.App.Database.DatabaseSource? used, Words? why) = await ShowDatabaseOfAsync(wanted with
        {
            FoundAs = new Passenger.App.Database.FoundString(connection.Value, connection.FoundIn),
            FoundBefore = connection.Environment is null ? null : connection.Used.English,
            FoundWhere = connection.Environment is { } environment ? DatabaseWords.Apart(connection.Used, environment) : connection.Used,
        }, lasting: !connection.Running);
        return used is null ? (null, new EfDone(false, why!))
            : (used, new EfDone(true, MigrationsWords.DatabaseShown(Migrations.Context ?? Migrations.Contexts.FirstOrDefault()?.Name ?? string.Empty, connection.Name, used.Named)));
    }

    /// <summary>The session's projects as the Migrations window follows them, from the session's first moment: what they
    /// declare read again after a build, which may have come with a context written since.</summary>
    private void BindMigrations(ProjectSession next)
    {
        migrations?.Bind(next);
        next.WorkspaceChanged += (_, _) => FollowMigrations(next);
        // A landing changes no file the tool's defaults are read from.
        next.ProjectsEvaluated += (_, _) => FollowMigrations(next, defaultsStand: true);
        next.EfProjects.Landed += (_, _) => FollowMigrations(next, defaultsStand: true);
        buildRun.BuildFinished += (_, built) =>
        {
            if (session == next && !next.IsEnded)
            {
                migrations?.ReadAgain();
            }
            FollowMigrations(next);
            if (session == next)
            {
                migrations?.AfterBuild(built);
            }
        };
    }

    /// <summary>The contexts whose model has changes no migration covers, in Problems' Build tab beside the build's own, each
    /// at its class, where Show Fixes and Refactorings offers Add Migration… (<see cref="MigrationFixes"/>).</summary>
    private void ShowPendingModelChanges(IReadOnlyList<Run.Problem> pending)
    {
        session.Problems.RemoveAll(p => p.Code == MigrationsController.PendingCode);
        session.Problems.AddRange(pending);
        buildRun.ShowProblems();
    }

    /// <summary>Passenger's own fixes of the Migrations window, where Show Fixes and Refactorings and an agent's code_actions find
    /// them: on a context's declaration, Add Migration… when its model has changes no migration covers; there and on the
    /// startup project's file, the fixes of what keeps dotnet ef from working (the choosers' aside, which are the window's).</summary>
    private IReadOnlyList<CSharp.EditorFix> MigrationFixes(Workspace.OpenDocument file, int offset)
    {
        if (migrations is not { } controller || controller.Projects.Count == 0)
        {
            return [];
        }
        int line = file.Text.Snapshot.GetPosition(offset).Line;
        bool startup = controller.Startup is { } project && Core.PathNames.Same(project.Path, file.Path);
        bool declared = controller.Declared.Any(d => d.File is { } at && Core.PathNames.Same(at, file.Path) && d.Position.Line == line);
        List<CSharp.EditorFix> fixes = [.. controller.Pending.Where(p => p.File is { } at && Core.PathNames.Same(at, file.Path) && p.Position.Line == line)
            .Select(p => new CSharp.EditorFix(ActionTitles.AddMigration, MigrationsWords.ForModelChanges(p.Context), new Text.TextRange(offset, 0), string.Empty)
            {
                Elsewhere = (_, _) =>
                {
                    if (Mcp.AgentCall.Current is not null)
                    {
                        return Task.FromResult(CSharp.RefactorOutcome.Refused(MigrationsWords.AddTakesName(A.AddMigration)));
                    }
                    controller.ChooseContext(p.Context);
                    // Not awaited: its name is asked of the person, which no fix's own work waits on.
                    IdeErrors.Observe(AddMigrationAsync());
                    return Task.FromResult(new CSharp.RefactorOutcome(MigrationsWords.AddAsksName(p.Context), null, [], []));
                },
            })];
        if (startup || declared)
        {
            foreach (EfGap gap in controller.Missing)
            {
                foreach (EfFix fix in gap.Fixes.Where(f => !f.WindowsAlone && f.Kind != EfFixKind.ScriptPlain))
                {
                    fixes.Add(new CSharp.EditorFix(fix.Title, gap.Said, new Text.TextRange(offset, 0), string.Empty)
                    {
                        Elsewhere = async (_, _) => await controller.FixAsync(fix) is { } why ? CSharp.RefactorOutcome.Refused(why)
                            : new CSharp.RefactorOutcome(MigrationsWords.FixDone(fix.Title), null, [.. controller.Touched.Select(t => new CSharp.RefactoredFile(t, CSharp.RefactoredChange.Changed, []))], []),
                    });
                }
            }
        }
        return fixes;
    }

    private void FollowMigrations(ProjectSession next, bool defaultsStand = false)
    {
        if (session == next && migrations is { Busy: null } shown)
        {
            shown.Follow(defaultsStand);
        }
    }

    /// <summary>The snapshot whose banner tells of two branches' migrations, and what it says.</summary>
    private (OpenDocument Document, Words Said)? branchesTold;

    /// <summary>A model snapshot in conflict, open, says over its text what is better done than merging it line by line, with
    /// that step as its link; one being opened is in no list of the open files yet.</summary>
    private void FollowBranches(OpenDocument? opening = null)
    {
        EfGap? gap = migrations?.BranchedGap;
        OpenDocument? shown = gap is not null && migrations!.Branched is { InConflict: true } branched ? Editors.Documents.Append(opening).OfType<OpenDocument>().FirstOrDefault(d => !d.OfNoFile && PathNames.Same(d.Path, branched.Snapshot)) : null;
        if (branchesTold is { } told && ReferenceEquals(told.Document.Notice, told.Said) && (shown != told.Document || !Equals(gap?.Said, told.Said)))
        {
            told.Document.Notice = null;
            told.Document.NoticeAction = null;
        }
        if (shown is null || shown.Notice is not null)
        {
            return;
        }
        branchesTold = (shown, gap!.Said);
        shown.Notice = gap.Said;
        shown.NoticeAction = gap.Fixes is [var fix, ..] ? new NoticeAction(fix.Title, () => IdeErrors.Observe(migrations!.FixAsync(fix))) : null;
    }

    /// <summary>The Migrations window, shown, lists its context's migrations by itself once for the choices as they stand,
    /// as soon as the projects are read and nothing it shows stops dotnet ef: what is missing is said first, never asked.</summary>
    private void ListMigrationsIfShown()
    {
        if (migrations is { WantsListing: true } controller && Dock.IsSeen(ToolWindowIds.Migrations) && !IsBuilding)
        {
            controller.ListingTried();
            UiThread.Post(() => Request(A.MigrationsRefresh));
        }
    }

    /// <summary>Add Migration…: its name and output folder asked (<see cref="AddMigrationDialog"/>), then added to the chosen
    /// context; the context and the folders its migrations are in are read first where the window has not listed them, so
    /// the question names them however it was opened.</summary>
    private async Task AddMigrationAsync()
    {
        MigrationsController controller = migrations!;
        if (await ListedForAsync(controller, A.MigrationsRefresh) is not null || controller.Project is not { } project)
        {
            return;
        }
        if (controller.Elsewhere is { } elsewhere)
        {
            Refuse(elsewhere.Refused);
            return;
        }
        EfPressed pressed = controller.Pressed();
        AddMigrationDialog dialog = new(project, controller.Context ?? project.Name, controller.AddsTo, controller.OutputFolders, controller.LastFolder, controller.FolderOffered,
            () => PickFolder(MigrationsWords.OutputFolder, project.Folder), controller.OtherSets);
        if (await dialog.ShowDialog<MigrationAdd?>(this) is { } asked)
        {
            await controller.AddAsync(A.AddMigration, asked.Name, asked.Folder, pressed: pressed);
        }
    }

    /// <summary>Script Migrations…: its range and idempotence asked, then scripted into an editor tab.</summary>
    private async Task ScriptMigrationsAsync()
    {
        MigrationsController controller = migrations!;
        if (!controller.Listed && !(await controller.ListAsync(A.MigrationsRefresh)).Done)
        {
            return;
        }
        EfPressed pressed = controller.Pressed();
        MigrationScriptDialog dialog = new(controller.Migrations, (controller.Context ?? controller.Project?.Name) is { } named ? Words.Verbatim(named) : MigrationsWords.TheContext);
        if (await dialog.ShowDialog<MigrationScript?>(this) is not { } asked)
        {
            return;
        }
        EfDone done = await controller.ScriptAsync(A.ScriptMigrations, asked.From, asked.To, asked.Idempotent, pressed: pressed);
        if (!done.Done && controller.Failure?.Fixes.Any(f => f.Kind == EfFixKind.ScriptPlain) == true
            && await AskAsync(MigrationsWords.ScriptPlainTitle, MigrationsWords.ScriptPlainQuestion(controller.Failure.Said), [MigrationsWords.ScriptPlainFix], MigrationsWords.ScriptPlainFix) is not null)
        {
            await controller.ScriptAsync(A.ScriptMigrations, asked.From, asked.To, idempotent: false, pressed: pressed);
        }
    }

    /// <summary>The chosen context and its migrations made known for a question about them: listed first (as
    /// <paramref name="action"/>'s work) where the window has not and nothing dotnet ef lacks is to be fixed first (the
    /// command asks that), the project's migrations then read wherever they are kept. Null once known, else the listing that failed.</summary>
    private async Task<EfDone?> ListedForAsync(MigrationsController controller, string action, CancellationToken cancel = default)
    {
        if (!controller.Listed && controller.Gaps.Count == 0 && await controller.ListAsync(action, cancel) is { Done: false } failed)
        {
            return failed;
        }
        await session.EfProjects.WholeAsync(() => session.Projects);
        return null;
    }

    /// <summary>A Migrations action an agent runs (ide_action), with what it would ask the person as <paramref name="input"/>:
    /// Refresh's context, Add's name (then its output folder), Update's or Update to's migration (0 for none), Script's
    /// FROM..TO, the environment's name (none answering the one in force and those offered). Answers what it came to with
    /// the context's migrations and what keeps dotnet ef from working, each with where its fixes are; refused, says why and
    /// where the fix is.</summary>
    [VerbatimWords("an agent's answer, English in every language")]
    public async Task<string> MigrationsForAgentAsync(string action, string? input, CancellationToken cancel)
    {
        MigrationsController controller = migrations!;
        if (actions![A.MigrationsRefresh]!.WhyNot(actions.Context()) is { } why)
        {
            throw new InvalidOperationException($"{action} did not run: {why.English}");
        }
        string? given = input?.Trim() is { Length: > 0 } words ? words : null;
        Mcp.AgentCall.Follow(actions.Work, action);
        EfDone done;
        switch (action)
        {
            case A.MigrationsRefresh:
                if (given is not null)
                {
                    controller.ChooseContext(given);
                }
                done = await controller.ListAsync(action, cancel);
                break;
            case A.AddMigration:
                if (await ListedForAsync(controller, action, cancel) is { } unlisted)
                {
                    throw new InvalidOperationException($"{action} did not run: {unlisted.Said.English}\n{MigrationsShown(controller)}");
                }
                // Its name, then the folder its files go in, else the one the question fills in.
                string[] named = given?.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
                (string? folder, EfFolderUnfit? unfit) = named.Length > 1 && controller.Project is { } project
                    ? EfOutputFolders.Read(named[1], project) : (controller.FolderOffered, null);
                done = named.Length == 0 || MigrationsController.WhyNotNamed(named[0]) is not null
                    ? throw new InvalidOperationException($"{action} takes the migration's name as input, a C# name, then its output folder where it is not the one last given")
                    : unfit is not null ? throw new InvalidOperationException($"{action} did not run: {MigrationsController.WhyNotInto(unfit, controller.Project!).English}")
                    : await controller.AddAsync(action, named[0], folder, cancel);
                break;
            case A.RemoveLastMigration:
                done = await controller.RemoveLastAsync(action, cancel);
                break;
            case A.UpdateDatabase or A.UpdateDatabaseTo:
                // The migration, then the database's name where the update is one the person would be asked about.
                string[] asked = given?.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
                done = action == A.UpdateDatabaseTo && given is null
                    ? throw new InvalidOperationException($"{action} takes the migration to update to as input: its name or id, or 0 for none")
                    : await controller.UpdateAsync(action, asked is [var until, ..] && !until.Equals(MigrationsController.Latest, StringComparison.OrdinalIgnoreCase) ? until : null, cancel, asked.ElementAtOrDefault(1));
                break;
            case A.ScriptMigrations:
                string[] range = (given ?? "..").Split("..", 2);
                done = await controller.ScriptAsync(action, range[0].Trim() is { Length: > 0 } from ? from : null,
                    range.Length > 1 && range[1].Trim() is { Length: > 0 } to ? to : null, idempotent: false, cancel);
                break;
            case A.BundleMigrations:
                done = await controller.BundleAsync(action, cancel);
                break;
            case A.MigrationsEnvironment:
                done = given is null ? new EfDone(true, MigrationsWords.EnvironmentsOffered(Core.Plural.Listed(Words.Names(controller.Environments.Select(e => e.Name)))))
                    : controller.ChooseEnvironment(given) is { } unchosen ? new EfDone(false, unchosen)
                    : new EfDone(true, MigrationsWords.RunsIn(controller.Startup?.Name ?? string.Empty, controller.Environment?.Name ?? string.Empty));
                break;
            case A.MigrationsDatabase:
                done = await OpenMigrationsDatabaseAsync();
                break;
            case A.MigrationsFix:
                EfFix fix = FixMeant(agent: true)
                    ?? throw new InvalidOperationException($"{action} did not run: the Migrations window shows nothing to fix");
                done = await controller.FixAsync(fix) is { } unfixed ? new EfDone(false, unfixed) : new EfDone(true, MigrationsWords.FixDone(fix.Title));
                break;
            default:
                return actions.Run(action) is { } refused ? throw new InvalidOperationException($"{action} did not run: {refused.English}") : $"Ran {action}";
        }
        // The folders holding the context's migrations as the command left them, which its build has read again.
        await session.EfProjects.WholeAsync(() => session.Projects);
        string shown = MigrationsShown(controller);
        return done.Done ? $"{done.Said.English}\n{shown}" : throw new InvalidOperationException($"{done.Said.English}\n{shown}");
    }

    /// <summary>The Migrations window as an agent reads it: the context and its migrations, then what keeps dotnet ef from
    /// working with the titles of its fixes and where code_actions finds them.</summary>
    private string MigrationsShown(MigrationsController controller)
    {
        List<string> lines = [];
        if (controller.Project is { } project)
        {
            lines.Add($"{controller.Context ?? "Its context"} of {project.Name}, started from {controller.Startup?.Name ?? project.Name}"
                + (controller.Environment is { } environment ? $" in {environment.Name}{(environment.Note is { } note ? $" ({note.English})" : string.Empty)}" : string.Empty)
                + (controller.Contexts.Count > 1 ? $" (contexts: {string.Join(", ", controller.Contexts.Select(c => c.Name))})" : string.Empty)
                + (controller.Listed ? $": {Core.Plural.Of(controller.Migrations.Count, "migration")}" : ": not listed yet")
                + (controller.OutputFolders is { Count: > 0 } folders ? $" in {string.Join(", ", folders)}" : string.Empty)
                + (controller.FolderOffered is { } kept ? $"; Add Migration's output folder {kept}" : string.Empty)
                + (controller.Opened is { } opened ? $", in {opened.Named.English}" : string.Empty)
                + (controller.Mark is not Passenger.App.Database.DatabaseMark.None and var mark ? $", marked {mark} in DB Deck" : string.Empty)
                + (controller.Factory is { } factory ? $", as {factory.Name} makes the context" : string.Empty)
                + (controller.Database is { } database ? $", against {database.English}" : string.Empty));
        }
        lines.AddRange(controller.Migrations.Select(m => $"- {m.Id}: {m.Applied switch { true => "applied", false => "pending", null => "not read" }}{(m is { Applied: not true, Loses: { } loses } ? $", {loses.English}" : string.Empty)}{(m.Failed ? ", failed" : string.Empty)}{(m.Does is { } does ? $" ({does.English})" : string.Empty)}"));
        lines.AddRange(controller.SetsApart.Select(apart => $"~ {apart.English}"));
        IEnumerable<EfGap> gaps = controller.Gaps.Concat(controller.Notices).Concat(controller.Pending.Select(p => new EfGap(MigrationsWords.ModelChanged(p.Context),
            [new EfFix(EfFixKind.AddMigration, ActionTitles.AddMigration)], Blocks: false)));
        string where = controller.Startup is { } startup ? $"{Mcp.McpTools.CodeActions} on {Path.GetFileName(startup.Path)}:1:1" : Mcp.McpTools.CodeActions;
        foreach (EfGap gap in gaps.Concat(controller.Missing).DistinctBy(g => g.Said))
        {
            string[] titles = [.. gap.Fixes.Where(f => !f.WindowsAlone && f.Kind != EfFixKind.ScriptPlain)
                .Select(f => f.Kind == EfFixKind.AddMigration ? $"{A.AddMigration} with the name as input" : f.Title.English)];
            lines.Add($"! {gap.Said.English}{(titles.Length == 0 ? string.Empty : gap.Fixes[0].Kind == EfFixKind.AddMigration ? $" (fix: {titles[0]})" : $" (fix: {string.Join("; ", titles)}, by {where})")}");
        }
        return string.Join('\n', lines);
    }

    /// <summary>Asks which of several ways to go on in the person's language (<see cref="ChoiceDialog"/>): the words of the
    /// one chosen, or null.</summary>
    private Task<Words?> AskAsync(Words title, Words text, IReadOnlyList<Words> choices, Words? chosen) =>
        new ChoiceDialog(title, text, choices, chosen).ShowDialog<Words?>(this);

    /// <summary>Asks whether to do it, what it is about given as a question's rows under it where there are any
    /// (<see cref="FormRows.Asked"/>), then what it offers to do first, Cancel the default for what lasts past Undo (a
    /// database changed).</summary>
    private async Task<EfAnswer> AskOverAsync(EfQuestion question)
    {
        CheckBox? offer = question.Offer is { } offered ? new CheckBox { [ShownWords.ContentProperty] = offered, IsChecked = true } : null;
        Control? detail = question.Rows.Count == 0 ? offer : FormRows.Asked(question.Rows);
        if (detail is StackPanel rows && offer is not null)
        {
            detail = new StackPanel { Spacing = FormRows.Between, Children = { rows, offer } };
        }
        bool agreed = await new ConfirmDialog(question.Title, question.Text, question.Yes, detail: detail) { Lasting = question.Lasting }.AskAsync(this);
        return new EfAnswer(agreed, agreed && offer?.IsChecked == true);
    }

    /// <summary>How DB Deck holds a context's database: its connection to it, and the person's mark, the folder's connections
    /// found first where any is marked. A window keeping none of the folder's state reads the marks where the person's keep
    /// them, and one on a connection "used by <paramref name="context"/>'s migrations" holds before DB Deck lists it again.</summary>
    private async Task<EfHeld> DeckOfAsync(EfOpened opened, string? context)
    {
        ProjectSession asked = session;
        if (database is not { } deck || asked.Folder is not { } folder)
        {
            return default;
        }
        DatabaseState keeping = deck.KeepsState ? deck.Holding : await BackgroundWork.Run(() => State.ProjectState.DatabasesOf(StateFolder, folder)) ?? deck.Holding;
        if (keeping.Marks)
        {
            await DatabasesFoundAsync();
        }
        if (session != asked)
        {
            return default;
        }
        DatabaseSource[] kin = [.. deck.MarkedBy(deck.KeepsState ? deck.Holding : keeping).Where(s => s.Kind == opened.Kind && !s.LedAway)];
        DatabaseSource? source = await BackgroundWork.Run(() =>
            kin.Where(s => EfOpened.Of(s, new ProjectPlace(string.Empty, s.Folder), null).Same(opened)).MaxBy(s => s.Mark != DatabaseMark.None));
        DatabaseMark mark = source?.Mark ?? DatabaseMark.None;
        return new EfHeld(source, mark != DatabaseMark.None || context is null || opened.Kind is not { } kind ? mark
            : keeping.MarkOfFound(kind, MigrationsWords.UsedBy(context).English));
    }
}
