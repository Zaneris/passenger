using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Passenger.App.Database;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

public partial class MainWindow
{
    private DatabaseController? database;
    private DatabaseExplorer? databaseExplorer;
    private SqlConsoleChecks? sqlChecks;
    private sealed record DdlTab(DatabaseSource Source, string Database, DatabaseObjectRef Target)
    {
        /// <summary>Keep the connection's current protections, but never follow a definition to a changed server or login.</summary>
        public DatabaseSource? Current(DatabaseController controller) =>
            controller.Find(Source.Id) is { } source && source.GoesAs(Source) ? source : null;
    }
    private readonly Dictionary<OpenDocument, DdlTab> definitions = [];

    public DatabaseController Database => database!;
    public DatabaseExplorer DatabaseExplorer => databaseExplorer ?? (DatabaseExplorer)Dock[ToolWindowIds.Database].Content;

    /// <summary>The Database window, its controller and its actions, each action registered on a line of its own: lines alike
    /// only in shape, each a different action's, so kept apart.</summary>
    private void AddDatabase()
    {
        DatabaseController controller = database = new DatabaseController(work, said => status.Text = said, why => Refuse(why))
        {
            ByAgent = () => AgentActs,
            AskServer = AskLoginServerAsync,
            SignInToEntra = AskForDatabaseTokenAsync,
            HoldsEdits = connection => Editors.TabDocuments.Any(d => d.DatabaseTable is { HoldsConnection: true } table && table.Connection == connection),
        };
        Docking.ToolWindow shown = new(ToolWindowIds.Database, ToolWindowTitles.Database, IconKeys.Database, () =>
        {
            DatabaseExplorer view = databaseExplorer = new DatabaseExplorer(controller, WhyNotOpened, source => WhyNotTrusted(source) ?? controller.WhyWaits(source), id => RowMenuItem(id, DatabaseContext),
                id => actions!.WhyNot(id, DatabaseContext()));
            view.ActionRequested += (_, action) => Request(action, DatabaseContext());
            ActionButtons.ShowMarked(view, actions!);
            work.Changed += (_, change) =>
            {
                if (change.Work.Id is AppActions.DatabaseImport or AppActions.DatabaseExport)
                {
                    view.GreyStop();
                }
            };
            return view;
        }, Docking.ToolAnchor.RightTop)
        {
            Action = AppActions.ShowDatabase,
            ActionWords = ["Database"],
            Purpose = ToolWindowPurposes.Database,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Menus = [new MenuPlace("Tools", 0, 6)],
            Renames = () => new RowAct(() => Request(AppActions.DatabaseConnectionRename, DatabaseContext()),
                databaseExplorer?.Chosen?.Kind == DatabaseNodeKind.Connection ? actions!.WhyNot(AppActions.DatabaseConnectionRename, DatabaseContext()) : Refusals.NoDatabaseConnection),
        };
        Dock.Add(shown);
        Editors.ConsoleOf = document => controller.ConsoleOf(document.Path);
        Editors.Moved += (_, move) => FollowConsoles(move);
        Editors.Followed += (_, move) => FollowConsoles(move);
        Editors.ActiveChanged += (_, _) =>
        {
            if (!Editors.ClosingAll && Editors.ActiveFile is { } file && SqlConsole.Speaks(file.Language))
            {
                controller.UsedConsole(file.Path);
            }
        };
        SqlConsoleChecks checks = sqlChecks = new SqlConsoleChecks(ConsoleCatalog);
        Editors.StaysWithoutFile = document => controller.StaysWithoutFile(document.Path);
        Editors.Opened += (_, document) =>
        {
            checks.Attach(document);
            controller.FileBack(document.Path);
            document.Saved += (_, _) => controller.FileBack(document.Path);
        };
        Editors.Closed += (_, document) =>
        {
            checks.Detach(document);
            definitions.Remove(document);
            // One whose file was deleted closes unasked, its connection with it.
            if (controller.ConsoleOf(document.Path) is { InTransaction: false } console && (console.Running || console.Session is not null))
            {
                controller.Close(console);
            }
        };
        controller.Changed += (_, _) => checks.SchemaChanged();
        Editors.ConnectionOf = document => ConsoleNames(controller, document);
        Editors.MarkOf = document => document.DatabaseTab is { } table ? controller.Find(table.Connection)?.Mark ?? DatabaseMark.None
            : SqlConsole.Speaks(document.Language) && controller.ConsoleOf(document.Path) is { Connection: { } id } ? controller.Find(id)?.Mark ?? DatabaseMark.None
            : DatabaseMark.None;
        Editors.AsksBeforeClosing = (group, document) => ClosesOnceTyped(group, document) || AsksBeforeClosingDatabase(group, document);
        Editors.MakeConsoleView = () =>
        {
            SqlConsoleView view = new(() => controller.Sources, console => console.Connection is { } id && controller.Find(id) is { } source ? controller.HistoryOf(source) : [],
                action => Request(action), new MarkNotice(controller, "ConsoleMarkGone"))
            {
                DatabasesOf = controller.DatabasesOf,
            };
            view.DatabasesWanted += (_, source) =>
            {
                if (WhyNotOpened(source) is null)
                {
                    IdeErrors.Observe(controller.LoadDatabasesAsync(source));
                }
            };
            view.FileWanted += (_, console) =>
            {
                if (Editors.Find(console.Path) is { } document)
                {
                    TakeUnsavedOnceGone(document);
                    Editors.SaveAsked(document);
                }
            };
            view.DatabaseChosen += (_, chosen) =>
            {
                if (controller.SetDatabase(chosen.Console, chosen.Database) is { } why)
                {
                    Refuse(why);
                    view.Refresh();
                }
            };
            view.HistoryChosen += (_, chosen) => WriteIntoConsole(chosen.Console, SqlConsole.Ended(chosen.Ran.Statement));
            view.ConnectionChosen += (_, chosen) =>
            {
                if (WhyNotConsoleOf(chosen.Console.Path, chosen.Source) is { } other)
                {
                    Refuse(other);
                    view.Refresh();
                    return;
                }
                if (controller.Bind(chosen.Console.Path, chosen.Source) is null)
                {
                    view.Refresh();
                    return;
                }
                Editors.FollowSidePanes();
            };
            view.CommitChosen += (_, chosen) =>
            {
                if (controller.SetManual(chosen.Console, chosen.Manual) is { } why)
                {
                    Refuse(why);
                }
            };
            ActionButtons.ShowMarked(view, actions!);
            return view;
        };
        controller.Changed += (_, _) =>
        {
            foreach (Editors.EditorGroup group in Editors.Groups)
            {
                group.Console?.Refresh();
            }
            foreach (OpenDocument sql in Editors.TabDocuments.Where(d => SqlConsole.Speaks(d.Language) && controller.ConsoleOf(d.Path) is not null).ToList())
            {
                sql.TitleChanged();
            }
        };
        shown.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(Docking.ToolWindow.IsSeen) && shown.IsSeen)
            {
                UiThread.Post(DiscoverDatabasesIfShown);
            }
        };
        Closed += (_, _) => controller.Stop();
        actions!.Add(new IdeAction(AppActions.DatabaseCancel, ActionTitles.DatabaseCancel, ActionGroups.Database, _ => controller.CancelOperation())
        {
            WhyNot = _ => controller.CanCancel ? null : Refusals.NoDatabaseOperation,
        });
        Add(AppActions.DatabaseAdd, ActionTitles.DatabaseAdd, () => EditDatabaseConnectionAsync(null), () => Folder is null ? Refusals.NoFolder : PersonsOwn(), menu: new MenuPlace("Tools/Database", 0, 0));
        Add(AppActions.DatabaseConnectionEdit, ActionTitles.DatabaseConnectionEdit, () => EditDatabaseConnectionAsync(ChosenConnection()),
            () => ChosenConnection() is not { } chosen ? Refusals.NoDatabaseConnection : controller.InTransaction(chosen) ? Refusals.TransactionOpen : PersonsOwn(),
            menu: new MenuPlace("Tools/Database", 0, 6));
        Add(AppActions.DatabaseConnectionRename, ActionTitles.DatabaseConnectionRename, RenameDatabaseConnectionAsync,
            () => ChosenConnection() is null ? Refusals.NoDatabaseConnection : PersonsOwn(), menu: new MenuPlace("Tools/Database", 0, 7));
        Add(AppActions.DatabaseConnectionRemove, ActionTitles.DatabaseConnectionRemove, RemoveDatabaseConnectionAsync,
            () => ChosenConnection() is not { } chosen ? Refusals.NoDatabaseConnection : controller.InTransaction(chosen) ? Refusals.TransactionOpen : PersonsOwn(),
            menu: new MenuPlace("Tools/Database", 0, 8));
        // Opening shows what a connection holds and asks nothing of itself: a question on the way (a tunnel's host key) is the person's (AgentAsks).
        Add(AppActions.DatabaseOpenTable, ActionTitles.DatabaseOpenTable, OpenDatabaseTableAsync,
            () => databaseExplorer?.Chosen is not { Table: not null } chosen ? Refusals.NoDatabaseTable : WhyNotOpened(chosen.Source),
            new MenuPlace("Tools/Database", 0, 5),
            // What a table holds, by the kind of its database: a Redis key's value, a collection's documents.
            titled: _ => databaseExplorer?.Chosen is { Table: not null } chosen ? chosen.Source.Engine.OpensTableAs ?? ActionTitles.DatabaseOpenTable : ActionTitles.DatabaseOpenTable);
        Add(AppActions.DatabaseRefresh, ActionTitles.DatabaseRefresh, controller.RefreshAsync, () => Folder is null ? Refusals.NoFolder : null, new MenuPlace("Tools/Database", 0, 1));
        Add(AppActions.DatabaseConnect, ActionTitles.DatabaseConnect, OpenChosenConnectionAsync,
            () => ChosenConnection() is not { } chosen ? Refusals.NoDatabaseConnection : WhyNotOpened(chosen), new MenuPlace("Tools/Database", 0, 2));
        Add(AppActions.DatabaseConsole, ActionTitles.DatabaseConsole, () => OpenSqlConsoleAsync(), WhyNotConsole, new MenuPlace("Tools/Database", 0, 3));
        Add(AppActions.DatabaseNewConsole, ActionTitles.DatabaseNewConsole, () => OpenSqlConsoleAsync(fresh: true), WhyNotConsole, new MenuPlace("Tools/Database", 0, 4));
        Add(AppActions.DatabaseShowDdl, ActionTitles.DatabaseShowDdl, ShowDdlAsync, WhyNotShown, menu: new MenuPlace("Tools/Database", 4, 0));
        Add(AppActions.DatabaseScriptCreate, ActionTitles.DatabaseScriptCreate, () => ScriptIntoConsoleAsync(DdlScript.Create), WhyNotObject, menu: new MenuPlace("Tools/Database", 4, 1));
        actions!.Add(new IdeAction(AppActions.DatabaseScriptAlter, ActionTitles.DatabaseScriptAlter, ActionGroups.Database,
            context => IdeErrors.Observe(ScriptIntoConsoleAsync(DdlScript.Alter, DefinitionOf(context))))
        {
            WhyNot = context => controller.Busy ? Refusals.DatabaseBusy : DefinitionOf(context) is not { } shown ? WhyNotObject()
                : shown.Current(controller) is not { } source ? DatabaseWords.ConnectionChanged
                : WhyNotOpened(source) ?? PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 4, 2)],
        });
        Add(AppActions.DatabaseScriptDrop, ActionTitles.DatabaseScriptDrop, () => ScriptIntoConsoleAsync(DdlScript.Drop), WhyNotObject, menu: new MenuPlace("Tools/Database", 4, 3));
        // Drawn from the schema alone, read and never changed, so it asks nothing, as a table's data opening does.
        Add(AppActions.DatabaseDiagram, ActionTitles.DatabaseDiagram, ShowDiagramAsync, WhyNotSchemaRead, menu: new MenuPlace("Tools/Database", 6, 0));
        Add(AppActions.DatabaseCompare, ActionTitles.DatabaseCompare, CompareSchemasAsync, WhyNotSchema, menu: new MenuPlace("Tools/Database", 6, 1));
        // The diagram as drawn, for a document: Mermaid's entity-relationship diagram, which renders where Markdown does.
        actions!.Add(new IdeAction(AppActions.DatabaseDiagramMermaid, ActionTitles.DatabaseDiagramMermaid, ActionGroups.Database, _ =>
        {
            if (Editors.Active?.DatabaseTab is SchemaDiagramTab diagram)
            {
                IdeErrors.Observe(CopyAsync(DiagramLayout.MermaidOf(diagram.Schema), DatabaseWords.CopiedDiagram(diagram.Schema.Tables.Count)));
            }
        })
        {
            WhyNot = _ => Editors.Active?.DatabaseTab is SchemaDiagramTab ? null : Refusals.NoSchemaDiagram,
            Menus = [new MenuPlace("Tools/Database", 6, 2)],
            Words = ["Export Schema Diagram as Mermaid", "erDiagram", "ER diagram"],
        });
        actions!.Add(new IdeAction(AppActions.DatabaseRun, ActionTitles.DatabaseRun, ActionGroups.Database, _ => IdeErrors.Observe(RunSqlAsync()))
        {
            WhyNot = _ => Editors.Active is not { Language: var language } || !SqlConsole.Speaks(language) ? Refusals.NoSqlFile
                : controller.ConsoleOf(Editors.Active.Path) is { Running: true } ? Refusals.SqlRunning : PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 1, 0)],
            KeysOf = () => AppActions.KeysIn(AppActions.DatabaseRun) is var keys && keys != AppActions.DatabaseRun ? keys : null,
        });
        actions!.Add(new IdeAction(AppActions.DatabaseRunFile, ActionTitles.DatabaseRunFile, ActionGroups.Database, context => IdeErrors.Observe(RunSqlFileAsync(SqlFileOf(context))))
        {
            WhyNot = context => SqlFileOf(context) is not { } file ? Refusals.NoSqlFile : controller.ConsoleOf(file) is { Running: true } ? Refusals.SqlRunning : PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 1, 4)],
        });
        actions!.Add(new IdeAction(AppActions.DatabaseExplain, ActionTitles.DatabaseExplain, ActionGroups.Database, _ => IdeErrors.Observe(ExplainSqlAsync()))
        {
            WhyNot = _ => Editors.Active is not { Language: var language } || !SqlConsole.Speaks(language) ? Refusals.NoSqlFile
                : controller.ConsoleOf(Editors.Active.Path) is { Running: true } ? Refusals.SqlRunning
                : controller.ConsoleOf(Editors.Active.Path) is { Connection: { } id } && controller.Find(id) is { } explained && !explained.Engine.SpeaksSql
                    ? Refusals.NotSql(explained.Engine.Title) : PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 1, 6)],
        });
        actions!.Add(new IdeAction(AppActions.DatabaseHistory, ActionTitles.DatabaseHistory, ActionGroups.Database, _ => Editors.ActiveGroup.Console?.ShowHistory())
        {
            WhyNot = _ => Editors.Active is not { Language: var language } file || !SqlConsole.Speaks(language) || controller.ConsoleOf(file.Path) is not { Connection: not null }
                || Editors.ActiveGroup.Console is null ? Refusals.NoSqlConsole : null,
            Menus = [new MenuPlace("Tools/Database", 1, 5)],
        });
        actions!.Add(new IdeAction(AppActions.DatabaseRunStop, ActionTitles.DatabaseRunStop, ActionGroups.Database, _ => (Editors.Active is { } file ? controller.ConsoleOf(file.Path) : null)?.Stop())
        {
            WhyNot = _ => Editors.Active is { } file && controller.ConsoleOf(file.Path) is { Running: true } ? null : Refusals.NoSqlRunning,
            Menus = [new MenuPlace("Tools/Database", 1, 1)],
            KeysOf = () => AppActions.KeysIn(AppActions.DatabaseRunStop) is var keys && keys != AppActions.DatabaseRunStop ? keys : null,
        });
        Transaction(AppActions.DatabaseCommit, ActionTitles.DatabaseCommit, commit: true, 2);
        Transaction(AppActions.DatabaseRollback, ActionTitles.DatabaseRollback, commit: false, 3);
        Table(AppActions.DatabaseSubmit, ActionTitles.DatabaseSubmit, table => IdeErrors.Observe(table.SubmitAsync()), table => table.WhyNotSubmit, 0);
        Table(AppActions.DatabaseRevert, ActionTitles.DatabaseRevert, table => table.Revert(), table => table.WhyNotRevert, 1);
        Table(AppActions.DatabaseAddRow, ActionTitles.DatabaseAddRow, table => table.AddRow(), table => table.WhyNotAddRow, 2, noun => ActionTitles.DatabaseAddNamedRow(noun));
        Table(AppActions.DatabaseDeleteRows, ActionTitles.DatabaseDeleteRows, table => table.DeleteRows(), table => table.WhyNotDeleteRows, 3, noun => ActionTitles.DatabaseDeleteNamedRows(noun));
        // Reading a table's rows asks the person nothing, so an agent's call runs it too.
        Reading(AppActions.DatabaseTableReadAgain, ActionTitles.DatabaseTableReadAgain, table => table.ReadAgain(), table => table.WhyNotRead, 0);
        Reading(AppActions.DatabaseTableFirstPage, ActionTitles.DatabaseTableFirstPage, table => table.FirstPage(), table => table.WhyNotFirst, 1);
        Reading(AppActions.DatabaseTablePreviousPage, ActionTitles.DatabaseTablePreviousPage, table => table.PreviousPage(), table => table.WhyNotPrevious, 2);
        Reading(AppActions.DatabaseTableNextPage, ActionTitles.DatabaseTableNextPage, table => table.NextPage(), table => table.WhyNotNext, 3);
        Reading(AppActions.DatabaseTableLastPage, ActionTitles.DatabaseTableLastPage, table => table.LastPage(), table => table.WhyNotLast, 4);
        Reading(AppActions.DatabaseTableCount, ActionTitles.DatabaseTableCount, table => table.CountRows(), table => table.WhyNotCount, 5);
        Reading(AppActions.DatabaseTableStop, ActionTitles.DatabaseTableStop, table => table.Stop(), table => table.WhyNotStop, 6);
        Reading(AppActions.DatabaseTableFilter, ActionTitles.DatabaseTableFilter, table => table.ApplyFilter(), table => table.WhyNotFilter, 7);
        Reading(AppActions.DatabaseTableClearFilter, ActionTitles.DatabaseTableClearFilter, table => table.ClearFilter(), table => table.WhyNotFilter, 8);
        Diagram(AppActions.DatabaseDiagramReadAgain, ActionTitles.DatabaseDiagramReadAgain, diagram => IdeErrors.Observe(diagram.ReadAgainAsync()), 3);
        Diagram(AppActions.DatabaseDiagramLayOut, ActionTitles.DatabaseDiagramLayOut, diagram => diagram.LayOutAgain(), 4);
        actions!.Add(new IdeAction(AppActions.DatabaseExpire, ActionTitles.DatabaseExpire, ActionGroups.Database, _ => IdeErrors.Observe(ExpireKeyAsync()))
        {
            WhyNot = _ => controller.Busy ? Refusals.DatabaseBusy : ChosenKey() is not { } chosen ? Refusals.NoRedisKey
                : chosen.Source.Mark == DatabaseMark.ReadOnly ? Refusals.ReadOnlyConnection(chosen.Source.Named) : WhyNotOpened(chosen.Source) ?? PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 2, 4)],
            Words = ["TTL", "EXPIRE", "PERSIST", "Redis"],
        });
        actions!.Add(new IdeAction(AppActions.DatabaseSignIn, ActionTitles.DatabaseSignIn, ActionGroups.Database, _ => IdeErrors.Observe(SignInToCloudAsync()))
        {
            WhyNot = _ => ChosenConnection() is not { } chosen ? Refusals.NoDatabaseConnection
                : !CloudSignIns.SignsInToEntra(chosen) && (CloudSignIns.ProfileOf(chosen) is not { } profile || !AwsProfiles.SignsInThroughIdentityCenter(profile))
                    ? Refusals.NoBrowserSignIn
                : actions!.Work.Of(AppActions.DatabaseSignIn) is { } under ? ActionWork.Busy(under) : PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 3, 2)],
            Words = ["AWS", "IAM Identity Center", "SSO", "aws sso login", "Azure", "Microsoft Entra ID", "az login"],
        });
        actions!.Add(new IdeAction(AppActions.DatabaseSignOut, ActionTitles.DatabaseSignOut, ActionGroups.Database, _ => IdeErrors.Observe(SignOutOfCloudAsync()))
        {
            WhyNot = _ => ChosenConnection() is not { } chosen ? Refusals.NoDatabaseConnection
                : !CloudSignIns.SignsInToEntra(chosen) && (CloudSignIns.ProfileOf(chosen) is not { } profile || !AwsProfiles.SignsInThroughIdentityCenter(profile))
                    ? Refusals.NoBrowserSignIn
                : actions!.Work.Of(AppActions.DatabaseSignIn) is { } under ? ActionWork.Busy(under) : PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 3, 3)],
            Words = ["Log Out", "Sign Off", "AWS", "IAM Identity Center", "SSO", "aws sso logout", "Azure", "Microsoft Entra ID", "az logout"],
        });
        Mark(AppActions.DatabaseReadOnly, ActionTitles.DatabaseReadOnly, DatabaseMark.ReadOnly);
        Mark(AppActions.DatabaseProduction, ActionTitles.DatabaseProduction, DatabaseMark.Production);
        actions!.Add(new IdeAction(AppActions.DatabaseExport, ActionTitles.DatabaseExport, ActionGroups.Database, context => IdeErrors.Observe(ExportDataAsync(context)))
        {
            WhyNot = context => WhyNotExport(context) ?? PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 5, 0)],
            Words = ["CSV", "JSON", "SQL inserts", "Save Rows"],
        });
        actions!.Add(new IdeAction(AppActions.DatabaseImport, ActionTitles.DatabaseImport, ActionGroups.Database, context => IdeErrors.Observe(ImportDataAsync(context)))
        {
            WhyNot = context => WhyNotImport(context) ?? PersonsOwn(),
            Menus = [new MenuPlace("Tools/Database", 5, 1)],
            Words = ["CSV", "JSON", "Load Rows"],
        });
        foreach ((string id, Words _) in Tables.CellGrid.CopyFormats)
        {
            Words title = id switch
            {
                AppActions.CopyAsCsv => ActionTitles.CopyAsCsv,
                AppActions.CopyAsTsv => ActionTitles.CopyAsTsv,
                AppActions.CopyAsJson => ActionTitles.CopyAsJson,
                AppActions.CopyAsInserts => ActionTitles.CopyAsInserts,
                _ => throw new UnreachableException($"No title for the copy {id}"),
            };
            actions!.Add(new IdeAction(id, title, ActionGroups.Edit, context =>
            {
                if (context.Focused is Tables.CellGrid grid)
                {
                    grid.Execute(id);
                }
            })
            {
                WhyNot = context => context.Focused is Tables.CellGrid grid ? grid.WhyNotCopy(id) : Refusals.NoTableCells,
                Words = ["Copy Rows", "Copy Cells"],
            });
        }

        void Transaction(string id, Words title, bool commit, int at)
        {
            actions!.Add(new IdeAction(id, title, ActionGroups.Database, _ =>
            {
                if (Editors.Active is { } file && controller.ConsoleOf(file.Path) is { } console)
                {
                    IdeErrors.Observe(controller.EndTransactionAsync(console, commit));
                }
            })
            {
                WhyNot = _ => Editors.Active is not { Language: var language } file || !SqlConsole.Speaks(language) || controller.ConsoleOf(file.Path) is not { } console
                    ? Refusals.NoSqlFile : !console.Manual ? Refusals.AutoCommits : console.Running ? Refusals.SqlRunning : !console.InTransaction ? Refusals.NoTransaction : PersonsOwn(),
                Menus = [new MenuPlace("Tools/Database", 1, at)],
            });
        }

        // A collection's tab names its rows as the documents (DynamoDB's items) they are.
        void Table(string id, Words title, Action<DatabaseTableTab> run, Func<DatabaseTableTab, Words?> why, int at, Func<string, Words>? named = null)
        {
            actions!.Add(new IdeAction(id, title, ActionGroups.Database, _ =>
            {
                if (Editors.Active?.DatabaseTable is { } table)
                {
                    run(table);
                }
            })
            {
                WhyNot = _ => Editors.Active?.DatabaseTable is not { } table ? Refusals.NoDatabaseTable : why(table) ?? PersonsOwn(),
                Menus = [new MenuPlace("Tools/Database", 2, at)],
                TitleIn = named is null ? null : context => context.Shown?.DatabaseTable is { HoldsDocuments: true } tab ? named(tab.Noun) : title,
            });
        }

        void Reading(string id, Words title, Action<DatabaseTableTab> run, Func<DatabaseTableTab, Words?> why, int at)
        {
            actions!.Add(new IdeAction(id, title, ActionGroups.Database, _ =>
            {
                if (Editors.Active?.DatabaseTable is { } table)
                {
                    run(table);
                }
            })
            {
                WhyNot = _ => Editors.Active?.DatabaseTable is not { } table ? Refusals.NoDatabaseTable : why(table),
                Menus = [new MenuPlace("Tools/Database", 7, at)],
            });
        }

        void Diagram(string id, Words title, Action<SchemaDiagramTab> run, int at)
        {
            actions!.Add(new IdeAction(id, title, ActionGroups.Database, _ =>
            {
                if (Editors.Active?.DatabaseTab is SchemaDiagramTab diagram)
                {
                    run(diagram);
                }
            })
            {
                WhyNot = _ => Editors.Active?.DatabaseTab is SchemaDiagramTab ? null : Refusals.NoSchemaDiagram,
                Menus = [new MenuPlace("Tools/Database", 6, at)],
            });
        }

        void Mark(string id, Words title, DatabaseMark mark)
        {
            actions!.Add(new IdeAction(id, title, ActionGroups.Database, _ =>
            {
                if (ChosenConnection() is { } chosen)
                {
                    IdeErrors.Observe(MarkAsync(controller, chosen, chosen.Mark == mark ? DatabaseMark.None : mark));
                }
            })
            {
                WhyNot = _ => ChosenConnection() is not { } chosen ? Refusals.NoDatabaseConnection
                    : AgentActs && controller.MarkGone(chosen) != DatabaseMark.None ? Refusals.MarkByThePerson : PersonsOwn(),
                IsChecked = _ => ChosenConnection()?.Mark == mark,
                Menus = [new MenuPlace("Tools/Database", 3, mark == DatabaseMark.ReadOnly ? 0 : 1)],
            });
        }

        void Add(string id, Words title, Func<Task> run, Func<Words?> why, MenuPlace menu, Func<ActionContext, Words>? titled = null)
        {
            actions!.Add(new IdeAction(id, title, ActionGroups.Database, _ => IdeErrors.Observe(run()))
            {
                WhyNot = _ => controller.Busy ? Refusals.DatabaseBusy : why(),
                Menus = [menu],
                TitleIn = titled,
            });
        }

        Words? WhyNotConsole() => ChosenConnection() is not { } chosen ? Refusals.NoDatabaseConnection : WhyNotOpened(chosen) ?? PersonsOwn();

        Words? WhyNotObject() => WhyNotShown() ?? PersonsOwn();

        // An object's DDL opens read-only, asking nothing, as a table's data does.
        Words? WhyNotShown() => databaseExplorer?.Chosen is not { Target: not null } chosen ? Refusals.NoDatabaseObject
            : !chosen.Source.Engine.SpeaksSql ? Refusals.NotSql(chosen.Source.Engine.Title)
            : WhyNotOpened(chosen.Source);

        Words? WhyNotSchema() => WhyNotSchemaRead() ?? PersonsOwn();

        Words? WhyNotSchemaRead() => databaseExplorer?.Chosen is not { Kind: not DatabaseNodeKind.Note } chosen ? Refusals.NoDatabaseConnection
            : chosen.Source.Engine is not SqlEngine { Shapes: not null }
                ? Refusals.NoSchemaReads(chosen.Source.Engine.Title)
            : WhyNotOpened(chosen.Source);

        Words? PersonsOwn() => AgentsOwn || Mcp.AgentCall.Current is not null ? Refusals.AsksThePerson : null;
    }

    /// <summary>What a console DB Deck made says of its connection beside its file's name: what tells that apart from another of
    /// its name, or its name where the file is called otherwise, as one renamed since; null where the file's name says it.</summary>
    private static Words? ConsoleNames(DatabaseController controller, OpenDocument document) =>
        SqlConsole.Speaks(document.Language) && controller.IsOwnConsole(document.Path) && controller.ConsoleOf(document.Path)?.Connection is { } id && controller.Find(id) is { } source
            ? source.Apart ?? (SqlConsole.IsNamedFor(document.Path, source) ? null : source.Named) : null;

    /// <summary>The action of a table's data whose keys (<see cref="AppActions.KeysIn"/>) a key the keymap read as
    /// <paramref name="action"/> presses, or null.</summary>
    private static string? TableTakes(string action) =>
        new[] { AppActions.DatabaseSubmit, AppActions.DatabaseAddRow, AppActions.DatabaseDeleteRows, AppActions.DatabaseRevert }
            .FirstOrDefault(own => AppActions.KeysIn(own) == action);

    /// <summary>Only consoles ask for completion's catalog. Navigation can also follow references inside a definition.</summary>
    private void FollowSqlConsoles()
    {
        assist.Sql.Connection = SqlSource;
        assist.Sql.ShowDefinition = ShowSqlDefinitionAsync;
        assist.SqlLive = ConsoleCatalog;
    }

    /// <summary>A console's text is unsaved once its file is gone, for the person's Save to write it, changed or not.</summary>
    private void TakeUnsavedOnceGone(OpenDocument document)
    {
        if (SavesGone(document))
        {
            document.TakeUnsaved();
        }
    }

    /// <summary>Whether Save writes a file with no changes, as the console it shows has lost it.</summary>
    private bool SavesGone(OpenDocument? shown) => shown?.Saves is { IsModified: false } file && database?.ConsoleOf(file.Path) is { FileGone: true };

    private void FollowConsoles(Editors.FileMove move)
    {
        if (Database.Follow(move))
        {
            // Its tab looked for it by its new path before it was there.
            Editors.FollowSidePanes();
        }
    }

    private DatabaseSource? ConsoleSource(OpenDocument document) =>
        database?.ConsoleOf(document.Path)?.Connection is { } id ? database.Find(id) : null;

    private (DatabaseKind Kind, Task<SqlCatalog?> Catalog)? ConsoleCatalog(OpenDocument document) =>
        ConsoleSource(document) is { } source && Database.ConsoleOf(document.Path) is { } console ? (source.Kind, Database.CatalogOf(console, source)) : null;

    private DatabaseSource? SqlSource(OpenDocument document) =>
        definitions.TryGetValue(document, out DdlTab? tab) ? tab.Current(Database) : ConsoleSource(document);

    private DdlTab? DefinitionOf(ActionContext context) => context.ToolWindow?.Id != ToolWindowIds.Database && context.File is { } file
        ? definitions.GetValueOrDefault(file) : null;

    /// <summary>Why a connection may not be opened: one the folder's own files name waits for the folder to be trusted
    /// (<see cref="WhyNotTrusted"/>), and an agent connects one only where <see cref="WhyNotAgentsConnection"/> lets it.</summary>
    internal Words? WhyNotOpened(DatabaseSource source) => WhyNotTrusted(source) ?? (AgentActs ? WhyNotAgentsConnection(source) : null);

    /// <summary>Why a connection the folder's own files name (its settings, a database file it holds) waits: the folder is
    /// not trusted yet, which DB Deck's row says greyed.</summary>
    private Words? WhyNotTrusted(DatabaseSource source) => source.Found is not null && session.Folder is not null && !session.Trusted ? Refusals.Untrusted : null;

    /// <summary>Why an agent may not connect a connection: one an agent's call wrote into the file it was found in
    /// (<see cref="Mcp.AgentReach.WroteAnew"/>) may reach a server the agent chose with the person's credentials, so it waits
    /// for the person to have connected it (<see cref="DatabaseController.PersonConnected"/>); a database file Passenger opens
    /// itself reaches no server.</summary>
    internal Words? WhyNotAgentsConnection(DatabaseSource source) =>
        !source.Engine.IsFile && source.FoundAs is { } found && Mcp.AgentReach.WroteAnew(found.Value, found.Files) && !Database.PersonConnected(source)
            ? Refusals.AgentWroteConnection(source.Named) : null;

    /// <summary>Whether the work in this flow is an agent's: in its own Passenger, its tool call, an action it runs or its input
    /// into the window.</summary>
    private bool AgentActs => AgentsOwn || Mcp.AgentCall.Current is not null || AgentAsks.Beside || AgentAsks.Inputting;

    /// <summary>Opens the chosen row's connection in the explorer, reading its databases, as its chevron does.</summary>
    private async Task OpenChosenConnectionAsync()
    {
        if (ChosenConnection() is { } source && DatabaseExplorer.Rows.FirstOrDefault(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == source.Id) is { IsExpanded: false } row)
        {
            DatabaseExplorer.Choose(row);
            await DatabaseExplorer.ToggleAsync(row);
        }
    }

    /// <summary>Sign In: an account signed in to Microsoft Entra ID for a connection that signs in by it, else the chosen
    /// connection's AWS profile signed in through IAM Identity Center, each page opened in the browser for the person there
    /// and any code it shows said meanwhile; then the connections read again.</summary>
    private async Task SignInToCloudAsync()
    {
        if (ChosenConnection() is { } entra && CloudSignIns.SignsInToEntra(entra))
        {
            await SignInToEntraAsync();
            return;
        }
        if (ChosenConnection() is not { } source || CloudSignIns.ProfileOf(source) is not { } profile || database is not { } controller
            || actions!.Work.Begin(AppActions.DatabaseSignIn, DatabaseWords.SigningInToAws(profile)) is not { } work)
        {
            return;
        }
        using (work)
        {
            try
            {
                await AwsSso.SignInAsync(profile, Browse, code => UiThread.Post(() => SayCode(work, DatabaseWords.ApproveAwsSignIn(code), code)), work.Stopping);
                work.Tell(true, DatabaseWords.SignedInToAws(profile));
            }
            catch (Exception failed) when (failed is InvalidOperationException or IOException or Amazon.Runtime.AmazonServiceException or Amazon.Runtime.AmazonClientException)
            {
                work.Tell(false, RefusedException.Of(failed));
                return;
            }
            catch (OperationCanceledException) when (work.IsStopped)
            {
                work.Tell(false, DatabaseWords.StoppedAwsSignIn(profile));
                return;
            }
            finally
            {
                databaseExplorer?.SayCode(null, null);
            }
        }
        await controller.RefreshAsync();
    }

    /// <summary>A code a sign-in's page asks of the person, said as the work's stage and over DB Deck's tree, to copy.</summary>
    private void SayCode(Working work, Words asked, string code)
    {
        work.Say(asked);
        if (!work.IsStopped)
        {
            ShowToolWindow(ToolWindowIds.Database);
            DatabaseExplorer.SayCode(asked, code);
        }
    }

    /// <summary>A database's token asked of the person by the work opening it, which says so as its stage and whose Stop ends
    /// the sign-in.</summary>
    private async Task<string> AskForDatabaseTokenAsync(Working working, string? account, string? tenant, string scope, CancellationToken cancel)
    {
        try
        {
            return await AzureSignIn.SignInTokenAsync(account, tenant, scope, page =>
            {
                working.Say(DatabaseWords.SignInOnPage);
                Browse(page);
            }, code => SayCode(working, DatabaseWords.EnterEntraCode(code), code), cancel);
        }
        finally
        {
            UiThread.Post(() => databaseExplorer?.SayCode(null, null));
        }
    }

    /// <summary>Sign In for an Entra ID connection: Entra's page opened in the browser for the person to sign in there, a
    /// device's code said where that page cannot answer this machine; then the connections read again.</summary>
    private async Task SignInToEntraAsync()
    {
        if (database is not { } controller || actions!.Work.Begin(AppActions.DatabaseSignIn, DatabaseWords.SigningInToEntra) is not { } work)
        {
            return;
        }
        using (work)
        {
            try
            {
                DatabaseSource source = ChosenConnection()!;
                CloudSignIn signIn = source.SignIn!;
                // Not held: it waits on the person at Entra's page, for as long as they take.
                string account = await BackgroundWork.Unheld(() => AzureSignIn.SignInAsync(signIn.Account, signIn.Tenant, AzureSignIn.ScopeOf(source.Kind), Browse,
                    code => SayCode(work, DatabaseWords.EnterEntraCode(code), code), work.Stopping), work.Stopping);
                work.Tell(true, DatabaseWords.SignedInToEntra(account));
            }
            catch (IOException failed)
            {
                work.Tell(false, RefusedException.Of(failed));
                return;
            }
            catch (OperationCanceledException)
            {
                work.Tell(false, DatabaseWords.StoppedEntraSignIn);
                return;
            }
            finally
            {
                databaseExplorer?.SayCode(null, null);
            }
        }
        await controller.RefreshAsync();
    }

    /// <summary>Where DB Deck's buttons, row menu and keys ask for an action: on its chosen row, wherever the keys are.</summary>
    private ActionContext DatabaseContext() => ToolContext(ToolWindowIds.Database, databaseExplorer);

    /// <summary>Sign Out: the sign-in Passenger keeps for the chosen connection forgotten, its Entra ID account's (every
    /// account's where it names none) or its AWS profile's IAM Identity Center session's, so it asks the person again; the
    /// connections read again, those found through the sign-in going with it, and what came of it said.</summary>
    private async Task SignOutOfCloudAsync()
    {
        if (ChosenConnection() is not { } source || database is not { } controller)
        {
            return;
        }
        Words said;
        if (CloudSignIns.SignsInToEntra(source))
        {
            IReadOnlyList<string> forgot = await BackgroundWork.Run(() => AzureSignIn.SignOutAsync(source.SignIn?.Account));
            said = forgot.Count == 0 ? DatabaseWords.NoEntraSignIn : DatabaseWords.SignedOutOfEntra(Plural.Listed([.. forgot.Select(Words.Verbatim)]));
        }
        else if (CloudSignIns.ProfileOf(source) is { } profile && AwsProfiles.IdentityCenterOf(profile) is { } session)
        {
            (bool forgot, bool cliStays) = AwsSso.SignOut(profile, session);
            Words own = forgot ? DatabaseWords.SignedOutOfAws(profile) : DatabaseWords.NoAwsSignIn(profile);
            said = cliStays ? DatabaseWords.AwsCliSignInStays(own) : own;
        }
        else
        {
            return;
        }
        await controller.RefreshAsync();
        controller.Tell(said);
    }

    /// <summary>The connection of the explorer's chosen row.</summary>
    private DatabaseSource? ChosenConnection() => databaseExplorer?.Chosen?.Source is { } source ? database?.Find(source.Id) : null;

    /// <summary>The Redis key Set Time to Live acts on: the explorer's key chosen, else the value shown among the editors; its
    /// connection as it stands, opening the key's database.</summary>
    private (DatabaseSource Source, string Key)? ChosenKey() =>
        databaseExplorer?.Chosen is { Table: { } table, Source.Engine.HoldsKeys: true } node && database?.Find(node.Source.Id) is { } source
            ? (source.In(node.Database), table.Name)
        : Editors.Active?.DatabaseTable is { } tab && tab.Source.Engine.HoldsKeys ? (tab.Source, tab.Table.Name) : null;

    /// <summary>Set Time to Live: a Redis key's seconds to live asked of the person, its own given first, none taking its
    /// time away; asked first on a production connection; the explorer then reads the key's database again.</summary>
    private async Task ExpireKeyAsync()
    {
        if (ChosenKey() is not { } chosen || database is not { } controller)
        {
            return;
        }
        (DatabaseSource source, string key) = chosen;
        if (await controller.ReadAsync(source, DatabaseWords.ReadingTimeToLive(key), async cancel => (object)(await RedisClient.LifeAsync(source, key, cancel) ?? TimeSpan.Zero))
            is not TimeSpan now)
        {
            return;
        }
        string? asked = await AskNameAsync(DatabaseWords.TimeToLiveOf(key),
            now > TimeSpan.Zero ? ((long)Math.Ceiling(now.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty,
            text => (text.Trim().Length == 0 || long.TryParse(text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long seconds)
                && seconds > 0 ? null : Refusals.NoTimeToLive));
        if (asked is null)
        {
            return;
        }
        TimeSpan? life = asked.Trim().Length == 0 ? null : TimeSpan.FromSeconds(long.Parse(asked.Trim(), System.Globalization.CultureInfo.InvariantCulture));
        if (source.Mark == DatabaseMark.Production && !await AskProductionAsync(DatabaseWords.ExpireOnProduction,
            life is null ? DatabaseWords.ExpireOnProductionKept(source.Named, key) : DatabaseWords.ExpireOnProductionIn(source.Named, key, Durations.Words(life.Value)), DatabaseWords.SetTimeToLive))
        {
            return;
        }
        if (await controller.ReadAsync(source, DatabaseWords.SettingTimeToLive(key), async cancel => (object)await RedisClient.ExpireAsync(source, key, life, cancel)) is bool done)
        {
            if (done)
            {
                controller.Tell(DatabaseWords.KeyLife(key, RedisClient.LifeSaid(life)));
                // The key's own tab reads it again, its header saying its time to live as it now stands.
                foreach (DatabaseTableTab tab in Editors.TabDocuments.Select(d => d.DatabaseTable).OfType<DatabaseTableTab>()
                    .Where(t => t.Connection == source.Id && t.Database == source.Database && t.Table.Name == key).ToList())
                {
                    await tab.ReadAgainAsync();
                }
            }
            else
            {
                controller.Refuse(Refusals.KeyGone(key));
            }
            if (databaseExplorer is { } explorer)
            {
                await explorer.ReadAgainAsync(source, source.Database);
            }
        }
    }

    /// <summary>Asks the person whether a connection's login goes where it names now: its server listed over the one the login
    /// belongs to where that is another, then each other thing that changed, as it is and as it was.</summary>
    private Task<bool> AskLoginServerAsync(LoginElsewhere asked)
    {
        (DatabaseSource source, LoginServer now, LoginServer? was, _) = asked;
        // Each server whole, as its name's end says whose it is: the one it would go to strong, the one before muted.
        bool moved = was is not null && !was.SameServer(now);
        List<AskedRow> rows = [new(moved ? DatabaseWords.SignInServerNew : DatabaseWords.ServerLabel, now.Shown, StyleClasses.Strong)];
        if (moved)
        {
            rows.Add(new(DatabaseWords.SignInServerChosen, was!.Shown, StyleClasses.Muted));
        }
        rows.AddRange((was?.Changes(now) ?? []).Select(change => new AskedRow(change.Label, DatabaseWords.ChangedFrom(now: change.Now, was: change.Was), null)));
        (Words title, Words question) = was is null ? (DatabaseWords.SignInServerTitleFirst, DatabaseWords.SignInServerFirst(source.Named))
            : moved ? (DatabaseWords.SignInServerTitle, DatabaseWords.SignInServerAsked(source.Named)) : (DatabaseWords.LoginChangedTitle, DatabaseWords.LoginChangedAsked(source.Named));
        return new ConfirmDialog(title, source.SignIn is not { } cloud || LoginServers.IsClouds(source) ? question : DatabaseWords.SignInServerNotClouds(question, LoginServers.CloudOf(cloud)),
            DatabaseWords.SendSignIn, detail: FormRows.Asked(rows))
        {
            Lasting = true, EnterAgrees = false, PersonsAlone = Refusals.SignInServerByThePerson,
        }.AskAsync(Frontmost);
    }

    private async Task EditDatabaseConnectionAsync(DatabaseSource? original)
    {
        ProjectSession current = session;
        if (current.Folder is not { } folder)
        {
            return;
        }
        DatabaseConnectionDialog dialog = new(folder, original, Browse, WhyNotOpened, AskLoginServerAsync);
        if (await dialog.ShowDialog<DatabaseSource?>(this) is not { } source || session != current)
        {
            return;
        }
        if (original is null)
        {
            database!.Add(source);
        }
        else
        {
            database!.Replace(original, source);
            DatabaseExplorer.Forget(original);
        }
        ShowToolWindow(ToolWindowIds.Database);
        if (DatabaseExplorer.Rows.FirstOrDefault(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == source.Id) is { } root)
        {
            DatabaseExplorer.Choose(root);
            await DatabaseExplorer.ToggleAsync(root);
        }
    }

    /// <summary>Rename Database Connection…: the chosen connection named anew in the naming popup every rename of a name in
    /// place takes, as the connection stands once the name is taken; one found in the folder's files takes Passenger's own
    /// name for it, the files as they were.</summary>
    private Task RenameDatabaseConnectionAsync()
    {
        if (ChosenConnection() is { } source)
        {
            AskName(DatabaseWords.RenameConnectionTitle, source.Name, name =>
            {
                if (name.Trim().Length == 0)
                {
                    return WindowWords.NameNeeded;
                }
                if (database?.Find(source.Id) is { } now)
                {
                    database.Replace(now, now with { Name = name.Trim() });
                }
                return null;
            });
        }
        return Task.CompletedTask;
    }

    private async Task RemoveDatabaseConnectionAsync()
    {
        if (ChosenConnection() is not { } source)
        {
            return;
        }
        Words asked = source.Found is null ? DatabaseWords.RemoveMadeAsked(source.Named) : DatabaseWords.RemoveFoundAsked(source.Named);
        if (await new ConfirmDialog(DatabaseWords.RemoveConnectionTitle, asked, DatabaseWords.Remove) { Lasting = true }.AskAsync(this))
        {
            database!.Remove(source);
        }
    }

    private Task OpenDatabaseTableAsync() =>
        databaseExplorer?.Chosen is { Table: { } table } node ? OpenTableAsync(node.Source, node.Database, table) : Task.CompletedTask;

    /// <summary>Opens a table's rows among the editors, or the tab already showing them.</summary>
    private async Task OpenTableAsync(DatabaseSource source, string within, DatabaseTable table)
    {
        if (database is not { } controller)
        {
            return;
        }
        Workspace.OpenDocument? existing = Editors.Groups.SelectMany(g => g.Tabs).Select(t => t.Document)
            .FirstOrDefault(d => d.DatabaseTable?.Matches(source, within, table) == true);
        if (existing is not null)
        {
            Editors.Activate(existing);
            return;
        }
        DatabaseTableTab tab = new(controller, work, source, within, table, action => Request(action), AskProductionAsync, said => Say(said), why => Refuse(why));
        Editors.Activate(tab.Document);
        await tab.LoadAsync();
    }

    /// <summary>Follows each reference in the database of the document it came from, even if the explorer now shows another.</summary>
    private async Task ShowSqlDefinitionAsync(OpenDocument document, DatabaseSource source, SqlChecks.ObjectName name)
    {
        if (WhyNotOpened(source) is { } why)
        {
            Refuse(why);
            return;
        }
        string? chosen = definitions.ContainsKey(document) ? null : Database.ConsoleOf(document.Path)?.Database;
        string within = definitions.GetValueOrDefault(document)?.Database ?? DatabaseController.Within(chosen, source).Database;
        if (name.OtherDatabase(within, source.Kind) is { } other)
        {
            // An alter script from the definition must also be able to target that database in a fresh console.
            if (other != source.Database && source.Engine.UsingDatabase(other) is null)
            {
                Refuse(Refusals.DefinitionInAnotherDatabase(other));
                return;
            }
            within = other;
        }
        SqlCatalog? catalog = Database.KnownCatalog(source, within);
        TextSnapshot asked = document.Text.Snapshot;
        bool Current() => Editors.ActiveFile == document && document.Text.Snapshot == asked && SqlSource(document)?.OpensAs(source) == true
            && (chosen is null || Database.ConsoleOf(document.Path)?.Database == chosen);
        if (await Database.ReadAsync(source, DatabaseWords.ReadingDefinition(name.Name),
            cancel => DatabaseDdl.MatchesAsync(source.In(within), name, catalog, cancel)) is not { } matches || !Current())
        {
            return;
        }
        if (matches.Count == 0)
        {
            Refuse(Refusals.NoDefinition(name.Name));
            return;
        }
        if (matches.Count == 1)
        {
            await ShowDefinitionAsync(new DdlTab(source, within, matches[0]), Current);
            return;
        }
        if (AgentActs)
        {
            Refuse(Refusals.AsksThePerson);
            return;
        }
        Vcs.ChoicePopup choose = new(ActionTitles.GoToDeclaration, DatabaseWords.FilterObjects,
            [.. matches.Select(m => new Vcs.Choice(m.ToString(), m.Detail, m))], SharedWords.NothingMatches);
        popups.Show(choose, chosen =>
        {
            if (chosen?.Value is DatabaseObjectRef target && Current())
            {
                IdeErrors.Observe(ShowDefinitionAsync(new DdlTab(source, within, target), Current));
            }
        });
    }

    /// <summary>Shows the chosen object's definition, as its database gives it, in a read-only tab of its own, read anew each time.</summary>
    private async Task ShowDdlAsync()
    {
        if (databaseExplorer?.Chosen is not { Target: { } chosen } node || database is null)
        {
            return;
        }
        // A column's definition is its table's.
        DatabaseObjectRef target = chosen.Kind == DatabaseObjectKind.Column ? chosen with { Kind = DatabaseObjectKind.Table, Name = chosen.Table, Table = string.Empty } : chosen;
        await ShowDefinitionAsync(new DdlTab(node.Source, node.Database, target));
    }

    private async Task ShowDefinitionAsync(DdlTab tab, Func<bool>? current = null)
    {
        DatabaseSource within = tab.Source.In(tab.Database);
        if (await Database.ReadAsync(tab.Source, DatabaseWords.ReadingDefinition(tab.Target.ToString()),
            cancel => DatabaseDdl.ReadAsync(within, tab.Target, cancel)) is not { } text || current?.Invoke() == false)
        {
            return;
        }
        string path = DatabaseDdl.CopyOf(tab.Source, tab.Database, tab.Target);
        await OpenSqlCopyAsync(path, text, Words.Verbatim(tab.Target.ToString()), current);
        if (Editors.Find(path) is { } shown)
        {
            definitions[shown] = tab;
            shown.NoticeAction = new NoticeAction(ActionTitles.DatabaseScriptAlter, () => Request(AppActions.DatabaseScriptAlter, ContextAt(Editors.CodeEditor, null)));
        }
    }

    /// <summary>SQL opened whole in a read-only tab from its copy in the state's cache (a definition's, a running program's
    /// command's), written off the window's thread as a file only the person may read, a tab showing the copy read again;
    /// why it was not written or opened said.</summary>
    private async Task OpenSqlCopyAsync(string path, string text, Words what, Func<bool>? current = null)
    {
        try
        {
            await BackgroundWork.Run(() =>
            {
                Containers.OwnFiles.Made(Path.GetDirectoryName(path)!);
                Containers.OwnFiles.Write(path, text);
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Refuse(WindowWords.NotOpened(what, RefusedException.Of(error)));
            return;
        }
        if (current?.Invoke() == false)
        {
            return;
        }
        Editors.Find(path)?.Reload(overUnsaved: true);
        if (current is not null)
        {
            navigator.NavigateTo(path, default);
        }
        else if (Editors.Open(path) is { } failed)
        {
            Refuse(failed);
        }
    }

    /// <summary>Writes a script that makes, changes or drops the chosen object at the end of its connection's console,
    /// chosen there and never run, so the person reads it before running it.</summary>
    private async Task ScriptIntoConsoleAsync(DdlScript script, DdlTab? from = null)
    {
        DdlTab? tab = from ?? (databaseExplorer?.Chosen is { Target: { } selected } node ? new DdlTab(node.Source, node.Database, selected) : null);
        if (tab is null || database is not { } controller || tab.Current(controller) is not { } source)
        {
            return;
        }
        DatabaseObjectRef target = tab.Target;
        DatabaseSource within = source.In(tab.Database);
        Words writing = script switch
        {
            DdlScript.Create => DatabaseWords.WritingCreateScript(target.ToString()),
            DdlScript.Alter => DatabaseWords.WritingAlterScript(target.ToString()),
            _ => DatabaseWords.WritingDropScript(target.ToString()),
        };
        if (await controller.ReadAsync(source, writing,
            cancel => DatabaseDdl.ScriptAsync(within, target, script, cancel)) is not { } text)
        {
            return;
        }
        await IntoConsoleAsync(source, tab.Database, text, fresh: from is not null);
    }

    /// <summary>Writes a script at the end of a connection's console, opened, chosen there and never run, so the person reads
    /// it before running it: into another database than the connection's after its USE, or a comment saying so.</summary>
    private async Task IntoConsoleAsync(DatabaseSource source, string within, string text, bool fresh = false)
    {
        if (await OpenSqlConsoleAsync(source, fresh) is not { } shown || database is null || shown.Connection != source.Id
            || AgentActs && database.ConsoleOf(Editors.ActiveFile?.Path ?? string.Empty) != shown)
        {
            return;
        }
        if (fresh && within != source.Database && source.Engine.PicksDatabase && source.Engine.UsingDatabase(within) is null)
        {
            // PostgreSQL has no USE to write: the console, made for the script, is given its database.
            database.SetDatabase(shown, within);
        }
        string elsewhere = within == DatabaseController.Within(shown, source).Database || source.Engine.IsFile ? string.Empty
            : source.Engine.UsingDatabase(within) ?? $"-- Of database {within}, which this console's connection does not open\n";
        WriteIntoConsole(shown, elsewhere + text);
    }

    /// <summary>The database and schema a chosen row stands in: its own, else its connection's database and that database's
    /// usual schema (PostgreSQL's public, SQL Server's dbo, MySQL's the database itself, SQLite's file its one schema).</summary>
    private static (string Database, string Schema) SchemaOf(DatabaseNode node)
    {
        string within = node.Database is { Length: > 0 } named ? named : node.Source.Database;
        string schema = node.Source.Engine.SchemaOf(within) ?? (node.Schema is { Length: > 0 } own ? own : node.Source.Engine.UsualSchema);
        return (within, schema);
    }

    /// <summary>Shows the chosen schema's tables and foreign keys as a diagram among the editors, read anew each time.</summary>
    private async Task ShowDiagramAsync()
    {
        if (databaseExplorer?.Chosen is not { } node || database is not { } controller)
        {
            return;
        }
        (string within, string schema) = SchemaOf(node);
        DatabaseSource source = node.Source;
        string named = schema.Length > 0 ? schema : within;
        Func<Task<SchemaShape?>> read = () => controller.ReadAsync(source, DatabaseWords.ReadingTables(named), cancel => SchemaReads.ReadAsync(source.In(within), schema, cancel));
        if (Editors.TabDocuments.FirstOrDefault(d => d.DatabaseTab is SchemaDiagramTab diagram && diagram.Matches(source, within, source.Engine.NamesSchemas ? schema : string.Empty))
            is { DatabaseTab: SchemaDiagramTab open })
        {
            Editors.Activate(open.Document);
            await open.ReadAgainAsync();
            return;
        }
        if (await read() is not { } shape)
        {
            return;
        }
        string key = DatabaseController.DiagramKey(source, within, shape.Schema);
        SchemaDiagramTab tab = new(source, within, shape, read, table => IdeErrors.Observe(OpenTableAsync(source, within, new DatabaseTable(shape.Schema, table.Name))),
            () => controller.DiagramPlaces(source, within, shape.Schema), places => controller.KeepDiagramPlaces(key, places), action => Request(action));
        Editors.Activate(tab.Document);
    }

    /// <summary>Compares the chosen schema with one the person picks of the same kind of database, and writes the script that
    /// makes that one as the chosen one is into its connection's console, chosen and never run.</summary>
    private async Task CompareSchemasAsync()
    {
        if (databaseExplorer?.Chosen is not { } node || database is not { } controller)
        {
            return;
        }
        (string within, string schema) = SchemaOf(node);
        DatabaseSource source = node.Source;
        SchemaCompareDialog dialog = new(source, within, schema, [.. controller.Sources.Where(s => s.Kind == source.Kind)]);
        if (await dialog.ShowDialog<SchemaCompareDialog.Answer?>(this) is not { } answer
            || await controller.CompareAsync(source.In(within), schema, answer.Target.In(answer.Database), answer.Schema) is not { Count: > 0 } differences)
        {
            return;
        }
        string from = $"{(schema.Length > 0 && schema != within ? $"{within}.{schema}" : within)} of {source.Named.English}";
        string to = $"{(answer.Schema.Length > 0 && answer.Schema != answer.Database ? $"{answer.Database}.{answer.Schema}" : answer.Database)} of {answer.Target.Named.English}";
        await IntoConsoleAsync(answer.Target, answer.Database, SchemaCompare.Script(source.Kind, differences, from, to));
    }

    /// <summary>Opens the chosen connection's last console, or a fresh one, kept with the folder's state: in front, or in a tab
    /// behind where the person went to another as its file was made, so what they choose or type stays where they went.</summary>
    private async Task<SqlConsole?> OpenSqlConsoleAsync(DatabaseSource? of = null, bool fresh = false)
    {
        OpenDocument? stood = Editors.Active;
        if ((of ?? ChosenConnection()) is not { } source || database is not { } controller || await controller.OpenConsoleAsync(source, fresh) is not { } console)
        {
            return null;
        }
        bool wentOn = Editors.Active != stood;
        if (Editors.Open(console.Path, focus: !wentOn, behind: wentOn) is { } failed)
        {
            Refuse(failed);
            return null;
        }
        Editors.FollowSidePanes();
        return console;
    }

    /// <summary>Runs the SQL file's chosen statements, or the one the caret stands in, or <paramref name="whole"/> every
    /// statement in turn, against its console's connection, asking which connection where it has none yet, and the
    /// values of their parameters where they have any.</summary>
    private async Task RunSqlAsync(bool whole = false)
    {
        if (await ConsoleToRunAsync() is not ({ } console, { } source, { } controller, { } text, Selection chosen))
        {
            return;
        }
        IReadOnlyList<string> runs = whole ? SqlText.Runs(text, source.Kind)
            : !chosen.IsEmpty ? SqlText.Runs(text[chosen.Start..chosen.End], source.Kind)
            : SqlText.At(text, source.Kind, chosen.Caret) is { } at ? SqlText.Runs(text[at.Start..at.End], source.Kind) : [];
        if (runs.Count == 0)
        {
            Refuse(Refusals.NoSqlStatement);
            return;
        }
        // A read-only MySQL connection's text is read in the usual mode, its session held to it as it runs (DatabaseClient.RunOnAsync).
        bool usual = source is { Engine: SqlEngine { HasSqlModes: true }, Mark: DatabaseMark.ReadOnly };
        string[] changing = [.. runs.Where(r => SqlText.EffectOf(r, source.Kind, usual) >= SqlEffect.ChangesData)];
        if (changing.Length > 0 && source.Mark == DatabaseMark.ReadOnly)
        {
            console.Ran(console.Results, Refusals.ReadOnlyConnection(source.Named));
            Refuse(Refusals.ReadOnlyConnection(source.Named));
            return;
        }
        if (!console.Manual && SqlText.Unheld(runs, source.Kind) is { } unheld && !await HoldsAskedAsync(console, controller, runs, unheld, source.Kind))
        {
            return;
        }
        bool production = source.Mark == DatabaseMark.Production;
        (Words Said, bool Deletes)? every = changing.Length > 0 && (production || !console.ReachesEveryRow) ? await EveryRowSaidAsync(console, source, controller, runs) : null;
        if (changing.Length > 0 && production)
        {
            Words asked = DatabaseWords.RunOnProductionAsked(source.Named, changing.Length, string.Join("\n\n", changing.Select(Shortened)));
            if (!await AskProductionAsync(DatabaseWords.RunOnProduction, every is null ? asked : Words.Joined("\n\n", asked, every.Value.Said), DatabaseWords.Run))
            {
                console.Ran(console.Results, DatabaseWords.NotRun);
                return;
            }
        }
        else if (every is { } reached && !await AskEveryRowAsync(console, source.Chosen is { } chose ? DatabaseWords.EveryRowWithin(reached.Said, chose) : reached.Said, reached.Deletes))
        {
            console.Ran(console.Results, DatabaseWords.NotRun);
            return;
        }
        if (await ValuesAsync(console, runs, source.Kind) is not { } values)
        {
            console.Ran(console.Results, DatabaseWords.NotRun);
            return;
        }
        if (Editors.Groups.Select(g => g.Console).OfType<SqlConsoleView>().FirstOrDefault(v => v.Console == console && v.SaysManual != console.Manual) is { } otherwise)
        {
            // What a person reads there decides whether a statement can be taken back: nothing runs while it is not so.
            otherwise.Refresh();
            Words why = Refusals.CommitShownOtherwise(console.Manual ? DatabaseWords.ManualCommit : DatabaseWords.AutoCommit);
            console.Ran(console.Results, why);
            Refuse(why);
            return;
        }
        if (Editors.Groups.Select(g => g.Console).OfType<SqlConsoleView>().FirstOrDefault(v => v.Console == console && !v.SaysConnection) is { } another)
        {
            another.Refresh();
            Words why = Refusals.ConnectionMoved(source.Named);
            console.Ran(console.Results, why);
            Refuse(why);
            return;
        }
        if (Editors.Groups.Select(g => g.Console).OfType<SqlConsoleView>().FirstOrDefault(v => v.Console == console && !v.SaysDatabase) is { } elsewhere)
        {
            elsewhere.Refresh();
            Words why = Refusals.DatabaseShownOtherwise(console.Database ?? source.Database);
            console.Ran(console.Results, why);
            Refuse(why);
            return;
        }
        await controller.RunAsync(console, source, runs, values.Count == 0 ? null : values);

        static string Shortened(string statement) => Containers.ContainerSecrets.InSaid(TextCuts.To(statement, 401));
    }

    /// <summary>Asks before a run in automatic commit whose transaction would hold nothing (<see cref="SqlText.Unheld"/>) whether it
    /// goes in manual commit, which the console then stays in, or as it is; true to run it. A lone BEGIN has nothing to run, and a lone ROLLBACK
    /// nothing to take back in either. Never run for an agent, which is told why.</summary>
    private async Task<bool> HoldsAskedAsync(SqlConsole console, DatabaseController controller, IReadOnlyList<string> runs, SqlTransaction unheld, DatabaseKind kind)
    {
        bool begins = unheld == SqlTransaction.Begin;
        bool lone = runs is [string one] && SqlText.TransactionOf(one, kind) is not null;
        Words why = begins ? DatabaseWords.BeginUnheld : lone ? Refusals.AutoCommits : DatabaseWords.RollbackUnheld;
        if (lone && !begins || Unseen || AgentsOwn || Mcp.AgentCall.Current is not null)
        {
            console.Ran(console.Results, why);
            Refuse(why);
            return false;
        }
        Words? chosen = await new ChoiceDialog(DatabaseWords.AutoCommit, why, lone ? [DatabaseWords.ToManualCommit] : [DatabaseWords.RunInManualCommit, DatabaseWords.RunAsItIs], null)
            .ShowDialog<Words?>(this);
        if (chosen is null)
        {
            console.Ran(console.Results, DatabaseWords.NotRun);
            return false;
        }
        if (chosen == DatabaseWords.RunAsItIs)
        {
            return true;
        }
        if (controller.SetManual(console, true) is { } refused)
        {
            Refuse(refused);
            return false;
        }
        if (lone)
        {
            console.Ran(console.Results, DatabaseWords.NowInManualCommit);
        }
        return !lone;
    }

    /// <summary>The most tables a question names whose every row a run reaches.</summary>
    private const int MostTablesNamed = 5;

    /// <summary>What of a run's statements reaches every row of a table and lasts as it runs, a line each, with the number of
    /// rows where one alone is asked about, it is surely that table's and known at once; null for none: a table with no rows, or a
    /// console in manual commit whose run doesn't commit, which Rollback takes back.</summary>
    private async Task<(Words Said, bool Deletes)?> EveryRowSaidAsync(SqlConsole console, DatabaseSource source, DatabaseController controller, IReadOnlyList<string> runs)
    {
        if (console.Manual && !runs.Any(run => SqlText.Commits(run, source.Kind)))
        {
            return null;
        }
        SqlWholeTable[] whole = [.. runs.SelectMany(run => SqlWholeTables.Of(run, source.Kind))];
        // What ran before a statement may change its table, or which one its name means, in a session held from an earlier run too.
        long? rows = whole is [{ Counts: true } one] && runs.Count == 1 && console.Session is null ? await controller.RowsAtOnceAsync(source, one.Named) : null;
        return whole.Length == 0 || rows == 0 ? null : (Words.Joined("\n", [.. whole.Take(MostTablesNamed).Select(w => w.Said(rows))]), whole.All(w => w.Deletes));
    }

    /// <summary>Asks before a console's run reaches every row of a table, Cancel the default; never for an agent. An answer that
    /// is to hold does for the console.</summary>
    private async Task<bool> AskEveryRowAsync(SqlConsole console, Words said, bool deletes)
    {
        if (AgentsOwn || Mcp.AgentCall.Current is not null)
        {
            return false;
        }
        ConfirmDialog dialog = new(DatabaseWords.EveryRowTitle(deletes ? "true" : "false"), DatabaseWords.EveryRowAsked(said), DatabaseWords.Run, notAgainHere: DatabaseWords.NotAgainInConsole) { Lasting = true };
        bool agreed = await dialog.ShowDialog<bool>(this);
        console.ReachesEveryRow |= agreed && dialog.NotAgain;
        return agreed;
    }

    /// <summary>The SQL file Run SQL File runs where it is asked: the Explorer's row (its menu's, or the row chosen while it
    /// has the keys), else the file shown; null where that is no SQL file.</summary>
    private string? SqlFileOf(ActionContext context) => RowOf(context) is { } row
        ? row is { Kind: Passenger.App.Explorer.NodeKind.File, Path: { } path } && SqlConsole.Speaks(Languages.Language.ForPath(path)) ? path : null
        : Editors.Active is { } shown && SqlConsole.Speaks(shown.Language) ? shown.Path : null;

    /// <summary>Run SQL File: the file opened where it is not shown, then every statement of it run in turn.</summary>
    private async Task RunSqlFileAsync(string? path)
    {
        if (path is null)
        {
            return;
        }
        if (Editors.Active is not { } shown || !PathNames.Same(shown.Path, path))
        {
            if (Editors.Open(path) is { } failed)
            {
                Refuse(failed);
                return;
            }
            Editors.FollowSidePanes();
        }
        await RunSqlAsync(whole: true);
    }

    /// <summary>Explains the SQL file's statement the caret stands in, or the first chosen, as a plan's tree under it, never
    /// running it, asking its parameters' values where it has any.</summary>
    private async Task ExplainSqlAsync()
    {
        if (await ConsoleToRunAsync() is not ({ } console, { } source, { } controller, { } text, Selection chosen))
        {
            return;
        }
        (int Start, int End)? at = SqlText.At(text, source.Kind, chosen.IsEmpty ? chosen.Caret : chosen.Start);
        string? statement = at is { } found ? SqlText.Runs(text[found.Start..found.End], source.Kind).FirstOrDefault() : null;
        if (statement is null || !SqlPlans.Explains(statement, source.Kind))
        {
            Refuse(statement is null ? Refusals.NoSqlStatement : Refusals.NoPlan);
            return;
        }
        if (await ValuesAsync(console, [statement], source.Kind) is not { } values)
        {
            return;
        }
        await controller.ExplainAsync(console, source, statement, values.Count == 0 ? null : values);
    }

    /// <summary>The values of what runs' parameters, asked of the person; empty where it has none, null where the person
    /// cancelled.</summary>
    private async Task<IReadOnlyDictionary<string, string>?> ValuesAsync(SqlConsole console, IReadOnlyList<string> runs, DatabaseKind kind) =>
        SqlParameters.Asked(SqlParameters.Of(runs, kind)) is { Count: > 0 } asked ? await AskParametersAsync(console, asked, runs.Count) : new Dictionary<string, string>();

    /// <summary>Why a file may not run against a connection (<see cref="SqlConsole.RunsOn"/>).</summary>
    private static Words? WhyNotConsoleOf(string path, DatabaseSource source) =>
        SqlConsole.RunsOn(path, source.Kind) ? null
            : Refusals.ConsoleOfAnother(Languages.Language.ForPath(path).Name, source.Engine.Title);

    /// <summary>The SQL file shown as a console and its connection, asking which connection where it has none yet, with the
    /// file's text and its editor's selection; null where none is chosen or it may not be opened, said.</summary>
    private async Task<(SqlConsole Console, DatabaseSource Source, DatabaseController Controller, string Text, Selection Chosen)?> ConsoleToRunAsync()
    {
        if (Editors.Active is not { } file || !SqlConsole.Speaks(file.Language) || database is not { } controller)
        {
            return null;
        }
        SqlConsole? console = controller.ConsoleOf(file.Path);
        if (console?.Connection is not { } id || controller.Find(id) is not { } bound || WhyNotConsoleOf(file.Path, bound) is not null)
        {
            IReadOnlyList<DatabaseSource> sources = [.. controller.Sources.Where(s => WhyNotConsoleOf(file.Path, s) is null)];
            if (sources.Count == 0)
            {
                Refuse(Refusals.NoDatabaseConnection);
                return null;
            }
            Words[] labels = [.. sources.Select(s => s.Choice)];
            Words? name = await new ChoiceDialog(DatabaseWords.RunStatement, DatabaseWords.WhichConnectionAsked(file.Name), labels, null).ShowDialog<Words?>(this);
            if (name is null || Array.IndexOf(labels, name) is not (>= 0 and int at))
            {
                return null;
            }
            if (controller.Find(sources[at].Id) is not { } chosen || !chosen.GoesAs(sources[at]))
            {
                Refuse(Refusals.ConnectionMoved(sources[at].Named));
                return null;
            }
            if (controller.Bind(file.Path, chosen) is not { } picked)
            {
                return null;
            }
            console = picked;
            Editors.FollowSidePanes();
        }
        DatabaseSource source = DatabaseController.Within(console, controller.Find(console.Connection!.Value)!);
        if (WhyNotOpened(source) is { } why)
        {
            Refuse(why);
            return null;
        }
        Passenger.Editor.CodeEditor editor = Editors.CodeEditor;
        return (console, source, controller, editor.Document.Snapshot.ToString(), editor.Selections.Primary);
    }

    /// <summary>Asks the values of a run's parameters, each given the value the console last gave it, and keeps them for
    /// the console; null where the person cancelled, or an agent asked, which the person alone answers.</summary>
    private async Task<IReadOnlyDictionary<string, string>?> AskParametersAsync(SqlConsole console, IReadOnlyList<string> asked, int statements)
    {
        if (AgentsOwn || Mcp.AgentCall.Current is not null || database is not { } controller)
        {
            Refuse(Refusals.AsksThePerson);
            return null;
        }
        IReadOnlyDictionary<string, string> last = controller.ParametersOf(console);
        Avalonia.Controls.StackPanel rows = new() { Spacing = FormRows.Between };
        FormRows.Scope(rows);
        List<(string Name, Avalonia.Controls.TextBox Box)> boxes = [];
        foreach (string name in asked)
        {
            Avalonia.Controls.TextBox box = new() { Name = $"SqlParameter{boxes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)}", Text = last.GetValueOrDefault(name, string.Empty) };
            boxes.Add((name, box));
            rows.Children.Add(FormRows.Of(name, box));
        }
        ConfirmDialog dialog = new(DatabaseWords.RunWithParameters, DatabaseWords.ParametersAsked(statements, asked.Count), DatabaseWords.Run, detail: rows) { Lasting = false };
        if (!await dialog.ShowDialog<bool>(this))
        {
            return null;
        }
        Dictionary<string, string> values = boxes.ToDictionary(b => b.Name, b => b.Box.Text ?? string.Empty, StringComparer.Ordinal);
        controller.KeepParameters(console, values);
        return values;
    }

    /// <summary>What Export Data writes, by where it is asked: a table or view DB Deck chooses (while it has the
    /// keys, or nothing else is shown), the table shown, or the console's result shown.</summary>
    private sealed record ExportFrom(DatabaseNode? Node, DatabaseTableTab? Table, SqlConsoleView? Console);

    /// <summary>The choice the last export of the window made, which the next one offers again.</summary>
    private ExportChoice? lastExport;

    private ExportFrom? ExportOf(ActionContext context)
    {
        DatabaseNode? chosen = databaseExplorer?.Chosen is { Table: not null } node ? node : null;
        if (context.ToolWindow?.Id == ToolWindowIds.Database && chosen is not null)
        {
            return new ExportFrom(chosen, null, null);
        }
        if (context.Shown?.DatabaseTable is { } table)
        {
            return new ExportFrom(null, table, null);
        }
        if (SqlConsole.Speaks(context.File?.Language) && Editors.ActiveGroup.Console is { ChosenResult: not null, Console.Connection: not null } console)
        {
            return new ExportFrom(null, null, console);
        }
        return chosen is null ? null : new ExportFrom(chosen, null, null);
    }

    private Words? WhyNotExport(ActionContext context) => ExportOf(context) switch
    {
        null => Refusals.NothingToExport,
        { Table: { } table } => !table.Source.Engine.SpeaksSql ? Refusals.NotSql(table.Source.Engine.Title)
            : table.Exported() is null ? Refusals.DatabaseBusy : null,
        { Node: { } node } => !node.Source.Engine.SpeaksSql ? Refusals.NotSql(node.Source.Engine.Title)
            : WhyNotOpened(node.Source) ?? (database?.Busy == true ? Refusals.DatabaseBusy : null),
        { Console.Console.RanOn: { } ranOn } => database?.Find(ranOn.Id) is { } source ? WhyNotOpened(source) : Refusals.NoDatabaseConnection,
        _ => null,
    };

    /// <summary>Export Data: what it writes asked of the person with the format and file (<see cref="DatabaseExportDialog"/>),
    /// then written there row by row (<see cref="DatabaseController.ExportAsync"/>), once the file may be written.</summary>
    private async Task ExportDataAsync(ActionContext context)
    {
        if (ExportOf(context) is not { } from || database is not { } controller || session.Folder is not { } folder)
        {
            return;
        }
        ExportSource? source = null;
        string stem = "result";
        if (from.Node is { Table: { } table } node)
        {
            DatabaseSource within = node.Source.In(node.Database);
            if (await controller.ReadAsync(node.Source, DatabaseWords.ReadingWhat(table.ToString()), cancel => DatabaseClient.SchemaAsync(within, table, cancel)) is not { } schema)
            {
                return;
            }
            (string sql, List<(string Name, object? Value)> parameters) = DatabaseClient.Selecting(within, schema, null, null);
            source = new ExportSource(within, table.ToString(), new InsertTarget(within.Kind, DatabaseClient.Full(within, table)))
            {
                Sql = sql,
                Parameters = parameters,
                Said = DatabaseWords.ExportsTable(table.ToString(), within.Named),
            };
            stem = table.Name;
        }
        else if (from.Table is { } shown)
        {
            source = shown.Exported();
            stem = shown.Table.Name;
        }
        else if (from.Console is { ChosenResult: { } result, Console: { RanOn: { } ranOn } console })
        {
            source = Exported(console, ranOn, result.Result, result.Rows, result.Title);
            stem = source.Into.Table == "result" ? "result" : string.Concat(source.Into.Table.Where(c => c is not ('"' or '`' or '[' or ']')));
        }
        if (source is null)
        {
            return;
        }
        if (await new DatabaseExportDialog(source, folder, stem, lastExport).ShowDialog<ExportChoice?>(this) is not { } choice)
        {
            return;
        }
        lastExport = choice;
        await controller.ExportAsync(source, choice, fill => ExportAsync(DatabaseWords.ExportCommand, choice.Path, RowExport.Encoding, fill));

        // A result read whole is written as held; one cut short is run again where its statement only reads and its connection opens what it did.
        ExportSource Exported(SqlConsole console, DatabaseSource connection, SqlResult run, DatabaseRows rows, Words title)
        {
            bool again = rows.More && SqlText.EffectOf(run.Statement, connection.Kind) == SqlEffect.Reads
                && controller.Find(connection.Id) is { } now && DatabaseController.Within(connection.Chosen, now).GoesAs(connection);
            bool asks = SqlParameters.Of([run.Statement], connection.Kind)[0].Count > 0;
            Words said = !rows.More ? DatabaseWords.ExportsResult(rows.RowCount, title)
                : again ? DatabaseWords.ExportsRunAgain(connection.Named, Containers.ContainerSecrets.InSaid(Shortened(run.Statement)))
                : DatabaseWords.ExportsFirstRows(rows.RowCount, title);
            return new ExportSource(connection, title, rows.Into ?? new InsertTarget(connection.Kind, SqlInserts.TableOf(run.Statement, connection.Kind)))
            {
                Sql = run.Statement,
                Held = again ? null : rows,
                Values = again && asks ? controller.ParametersOf(console) : null,
                Said = said,
            };
        }

        static string Shortened(string statement) => TextCuts.To(statement, 201);
    }

    /// <summary>Where Import Data writes, by where it is asked: the table shown (unless DB Deck has the keys), else
    /// the database of the window's chosen row, into its table or schema where it is one or under one.</summary>
    private sealed record ImportTo(DatabaseSource Source, string Database, string Schema, DatabaseTable? Table);

    private ImportTo? ImportOf(ActionContext context)
    {
        if (context.ToolWindow?.Id != ToolWindowIds.Database && context.Shown?.DatabaseTable is { } shown && database?.Find(shown.Connection) is { } connection)
        {
            return new ImportTo(connection, shown.Database, shown.Table.Schema, shown.Table);
        }
        return databaseExplorer?.Chosen is { Kind: not DatabaseNodeKind.Note } node && database?.Find(node.Source.Id) is { } source
            ? new ImportTo(source, node.Database, node.Schema, node.Kind == DatabaseNodeKind.Table ? node.Table : null) : null;
    }

    private Words? WhyNotImport(ActionContext context) => ImportOf(context) is not { } to ? Refusals.NothingToImportInto
        : DatabaseController.WhyNotImport(to.Source) ?? WhyNotOpened(to.Source) ?? (database?.Busy == true ? Refusals.DatabaseBusy : null);

    /// <summary>Import Data: the database's tables read, the file, the table and the columns asked of the person
    /// (<see cref="DatabaseImportDialog"/>), asking first on a production connection, then the rows written
    /// (<see cref="DatabaseController.ImportAsync"/>), the tree reading a new table and a tab of the table its rows again.</summary>
    private async Task ImportDataAsync(ActionContext context)
    {
        if (ImportOf(context) is not { } to || database is not { } controller || session.Folder is not { } folder)
        {
            return;
        }
        DatabaseSource within = to.Source.In(to.Database);
        if (await controller.ReadAsync(to.Source, DatabaseWords.ReadingTables(to.Database), cancel => DatabaseClient.TablesAsync(within, cancel)) is not { } tables)
        {
            return;
        }
        DatabaseImportDialog dialog = new(within.Kind, folder, to.Schema, tables, to.Table,
            (table, cancel) => BackgroundWork.Run(() => DatabaseClient.SchemaAsync(within, table, cancel), cancel),
            path => Editors.Find(PathNames.Canonical(path)) is { OfNoFile: false } open ? open.Encoding : null);
        if (await dialog.ShowDialog<ImportChoice?>(this) is not { } choice)
        {
            return;
        }
        string file = Path.GetFileName(choice.File.Path);
        if (to.Source.Mark == DatabaseMark.Production && !await AskProductionAsync(DatabaseWords.ImportOnProduction,
            (choice.Made ? (Func<Words, Words, Words, Words>)DatabaseWords.ImportOnProductionNewAsked : DatabaseWords.ImportOnProductionAsked)(to.Source.Named, file, choice.Table.ToString()),
            DatabaseWords.Import))
        {
            return;
        }
        if (await controller.ImportAsync(within, choice) is not null)
        {
            return;
        }
        if (choice.Made)
        {
            await DatabaseExplorer.ReadAgainAsync(to.Source, to.Database);
        }
        foreach (DatabaseTableTab tab in Editors.TabDocuments.Select(d => d.DatabaseTable).OfType<DatabaseTableTab>()
            .Where(t => t.Connection == to.Source.Id && t.Database == to.Database && t.Table == choice.Table && t.Edits.IsEmpty))
        {
            await tab.ReadAgainAsync();
        }
    }

    /// <summary>Writes a statement at the end of a console's file, in front or behind, on a line of its own, chosen there and not run.</summary>
    private void WriteIntoConsole(SqlConsole console, string statement)
    {
        if (Editors.Find(console.Path) is not { } file)
        {
            return;
        }
        string now = file.Text.Snapshot.ToString();
        string lead = now.Length == 0 ? string.Empty : now.EndsWith('\n') ? "\n" : "\n\n";
        int start = now.Length + lead.Length;
        TextEdit[] written = [new TextEdit(now.Length, 0, lead + statement)];
        SelectionSet chosen = SelectionSet.Single(new Selection(start, start + statement.TrimEnd().Length));
        if (file != Editors.Active)
        {
            file.Text.Edit(written, file.Selections, chosen);
            return;
        }
        Passenger.Editor.CodeEditor editor = Editors.CodeEditor;
        editor.Focus();
        editor.ApplyEdits(written, chosen);
    }

    /// <summary>Asks before a change on a connection marked production, Cancel taking Enter so no stray key runs it; never
    /// for an agent, which may not change a production database.</summary>
    private async Task<bool> AskProductionAsync(Words title, Words question, Words yes) =>
        !AgentsOwn && Mcp.AgentCall.Current is null && await new ConfirmDialog(title, question, yes) { Lasting = true }.ShowDialog<bool>(this);

    /// <summary>Marks a connection, one to be read-only once its consoles' open transactions, whose sessions could still write, are ended as the person says; left
    /// as it was where that is called off or one could not end.</summary>
    private async Task MarkAsync(DatabaseController controller, DatabaseSource source, DatabaseMark mark)
    {
        SqlConsole[] open = [.. controller.OpenTransactions.Where(c => mark == DatabaseMark.ReadOnly && c.Connection == source.Id)];
        if (open.Length > 0)
        {
            if (Unseen || AgentsOwn || Mcp.AgentCall.Current is not null)
            {
                Refuse(Refusals.TransactionOpen);
                return;
            }
            Words held = Plural.Listed([.. open.Select(c => DatabaseWords.TransactionHeld(Containers.ContainerSecrets.InSaid(Path.GetFileName(c.Path))))]);
            Words? chosen = await new ChoiceDialog(ActionTitles.DatabaseReadOnly, DatabaseWords.ReadOnlyAsked(source.Named, held),
                [ActionTitles.DatabaseCommit, ActionTitles.DatabaseRollback], null).ShowDialog<Words?>(this);
            if (chosen is null)
            {
                return;
            }
            foreach (SqlConsole console in open)
            {
                if (!await controller.EndTransactionAsync(console, commit: chosen == ActionTitles.DatabaseCommit) || console.InTransaction)
                {
                    return;
                }
            }
        }
        controller.SetMark(source, mark);
    }

    /// <summary>Whether leaving the folder asks first about what it holds of its databases unwritten: a table's changes not
    /// submitted, a console's transaction open, an import, an export or a migration's update under way, and a person there
    /// to answer.</summary>
    private bool AsksOfDatabase => !Unseen && !AgentsOwn
        && (DatabaseWork.Any() || database is { } controller && (PendingTables().Count > 0 || controller.OpenTransactions.Count > 0));

    /// <summary>The import, the export and the migration's update of the database under way, and the statements running in consoles,
    /// each with the words that name it.</summary>
    private IEnumerable<(Working Work, Words Named)> DatabaseWork =>
        (from named in ((string Id, string What)[])[(AppActions.DatabaseImport, "import"), (AppActions.DatabaseExport, "export"), (AppActions.UpdateDatabase, "update"),
            (AppActions.UpdateDatabaseTo, "update")]
         let under = work.Of(named.Id)
         where under is not null
         select (under, DatabaseWords.WorkNamed(named.What)))
        .Concat((database?.StopsLosing ?? []).Select(c => (c.StopLoses!, DatabaseWords.StatementRunning(Containers.ContainerSecrets.InSaid(Path.GetFileName(c.Path))))));

    /// <summary>Asks, <paramref name="leaving"/> the folder, whether to stop its database's work under way, and waits for its
    /// end: true to go on, false for Cancel, which is the default.</summary>
    private async Task<bool> DatabaseWorkAskedAsync(Words leaving, Mcp.AgentOpening? opener)
    {
        ProjectSession asked = session;
        List<(Working Work, Words Named)> under = [.. DatabaseWork];
        if (under.Count == 0)
        {
            return true;
        }
        if (!await ConfirmLeavingAsync(DatabaseWords.WorkUnderWay, DatabaseWords.WorkWouldStop(work: Plural.Listed([.. under.Select(u => u.Named)]), leaving: leaving), DatabaseWords.StopAndGoOn, opener))
        {
            return false;
        }
        Task<bool[]> consoles = Task.WhenAll((database?.StopsLosing ?? []).Select(c => c.StoppedAsync()));
        under.ForEach(u => u.Work.Cancel());
        await Task.WhenAll(under.Select(u => u.Work.Ended));
        // A transaction its database took back with the statement stopped is the person's to read of first.
        return (await consoles).All(kept => kept) && session == asked;
    }

    private List<DatabaseTableTab> PendingTables() => [.. Editors.TabDocuments.Select(d => d.DatabaseTable).OfType<DatabaseTableTab>().Where(t => !t.Edits.IsEmpty)];

    /// <summary>Asks, <paramref name="leaving"/> the folder, whether to submit its tables' changes and commit its consoles'
    /// transactions, or discard and roll them back: true to go on once that is done, false for Cancel or a write refused
    /// (said where it was refused); what is under way is asked about first (<see cref="DatabaseWorkAskedAsync"/>).</summary>
    private async Task<bool> DatabaseAskedAsync(Words leaving, Mcp.AgentOpening? opener = null)
    {
        if (!await DatabaseWorkAskedAsync(leaving, opener))
        {
            return false;
        }
        ProjectSession asked = session;
        List<DatabaseTableTab> tables = PendingTables();
        IReadOnlyList<SqlConsole> consoles = database?.OpenTransactions ?? [];
        if (tables.Count == 0 && consoles.Count == 0)
        {
            return true;
        }
        Words held = Plural.Listed([.. tables.Select(t => DatabaseWords.TableChangesHeld(Containers.ContainerSecrets.InSaid(t.Table.ToString()), t.Edits.Counted(t.Noun))),
            .. consoles.Select(c => DatabaseWords.TransactionHeld(Containers.ContainerSecrets.InSaid(Path.GetFileName(c.Path))))]);
        Words? answer = await AskLeavingAsync(DatabaseWords.ChangesNotWritten, DatabaseWords.ChangesWouldBeLost(held, leaving),
            [DatabaseWords.WriteAndCommit, DatabaseWords.Discard], null, opener);
        if (answer is null || session != asked || database is not { } controller)
        {
            return false;
        }
        bool write = answer == DatabaseWords.WriteAndCommit;
        foreach (DatabaseTableTab table in tables)
        {
            if (write)
            {
                await table.SubmitAsync();
            }
            else
            {
                table.Discard();
            }
        }
        bool ended = true;
        foreach (SqlConsole console in consoles)
        {
            // A commit that failed lost its transaction's changes: the person stays at what it said.
            ended &= await controller.EndTransactionAsync(console, write);
        }
        return ended && session == asked && tables.All(t => t.Edits.IsEmpty) && consoles.All(c => !c.InTransaction);
    }

    /// <summary>Close Solution once its database changes not written are answered for.</summary>
    private async Task CloseSolutionDatabaseAsync()
    {
        if (await DatabaseAskedAsync(DatabaseWords.AsSolutionCloses))
        {
            CloseSolution();
        }
    }

    /// <summary>Another folder opened here over database changes not written: asked, it opens once answered, else not at all.</summary>
    private async Task OpenDatabaseAsync(string path, string folder, Mcp.AgentOpening? opener, Action? opened) =>
        await OpenOnceAnsweredAsync(await DatabaseAskedAsync(DatabaseWords.AsFolderOpens(Path.GetFileName(folder)), opener), path, opener, opened);

    /// <summary>Asks before a tab that holds what its close would lose (a table's changes not submitted, a console's open
    /// transaction) closes, closing it once answered, as leaving the folder asks (<see cref="DatabaseAskedAsync"/>); false
    /// where the tab may close now, a console letting go of its connection as it does.</summary>
    private bool AsksBeforeClosingDatabase(Editors.EditorGroup group, Workspace.OpenDocument document)
    {
        if (database is not { } controller)
        {
            return false;
        }
        // Nobody is at a Passenger nobody sees, or an agent's own, to answer: what the tab holds goes with it.
        bool asks = !Unseen && !AgentsOwn;
        if (asks && document.DatabaseTable is { Edits.IsEmpty: false } table)
        {
            IdeErrors.Observe(CloseTableAsync(group, document, table));
            return true;
        }
        // One renamed to a file that is no console's holds its transaction still.
        if (controller.ConsoleOf(document.Path) is { } console)
        {
            if (asks && (console.InTransaction || console.StopLoses is not null))
            {
                IdeErrors.Observe(CloseConsoleAsync(group, document, console));
                return true;
            }
            controller.Close(console);
        }
        return false;
    }

    private async Task CloseTableAsync(Editors.EditorGroup group, Workspace.OpenDocument document, DatabaseTableTab table)
    {
        Words? chosen = await new ChoiceDialog(DatabaseWords.CloseTable, DatabaseWords.CloseTableAsked(table.Table.ToString(), table.Edits.Counted(table.Noun)),
            [DatabaseWords.Submit, DatabaseWords.Discard], null).ShowDialog<Words?>(this);
        if (chosen == DatabaseWords.Submit)
        {
            await table.SubmitAsync();
        }
        else if (chosen == DatabaseWords.Discard)
        {
            table.Discard();
        }
        if (chosen is not null && table.Edits.IsEmpty && group.Has(document))
        {
            Editors.CloseTab(group, document);
        }
    }

    private async Task CloseConsoleAsync(Editors.EditorGroup group, Workspace.OpenDocument document, SqlConsole console)
    {
        if (await EndAskedAsync(console) && group.Has(document))
        {
            Editors.CloseTab(group, document);
        }
    }

    /// <summary>Asks whether a console about to close commits its open transaction or rolls it back, a statement running in it stopped first: true once
    /// it ended, false for Cancel or where it could not, said.</summary>
    private async Task<bool> EndAskedAsync(SqlConsole console)
    {
        string named = Path.GetFileName(console.Path);
        bool running = console.StopLoses is not null;
        Words commit = running ? DatabaseWords.StopAndCommit : ActionTitles.DatabaseCommit;
        Words? chosen = await new ChoiceDialog(DatabaseWords.CloseConsole,
            !running ? DatabaseWords.CloseConsoleAsked(named) : console.InTransaction ? DatabaseWords.CloseRunningHeldAsked(named) : DatabaseWords.CloseRunningAsked(named),
            running && !console.InTransaction ? [DatabaseWords.StopAndGoOn] : [commit, running ? DatabaseWords.StopAndRollBack : ActionTitles.DatabaseRollback], null).ShowDialog<Words?>(this);
        if (chosen is null || !await console.StoppedAsync() && chosen == commit)
        {
            return false;
        }
        return database is { } controller && await controller.EndTransactionAsync(console, commit: chosen == commit) && !console.InTransaction;
    }

    /// <summary>Asks about each open transaction of the consoles at or under paths about to be deleted, as their tabs' close would: null once all ended, else
    /// why the paths stay, one left open or nobody there to ask.</summary>
    private async Task<Words?> TransactionsEndedAsync(IReadOnlyList<string> paths)
    {
        foreach (SqlConsole console in (database?.OpenTransactions ?? []).Where(c => paths.Any(path => PathNames.Within(c.Path, path))).ToList())
        {
            if (Unseen || AgentsOwn || !await EndAskedAsync(console))
            {
                return Refusals.ConsoleInTransaction(Path.GetFileName(console.Path));
            }
        }
        return null;
    }

    /// <summary>Shows a connection another window uses in DB Deck, chosen, and opens its row as a click would, the folder's
    /// connections found first: one listed with its connection string taken, else <paramref name="wanted"/> listed beside them
    /// (until the folder's end where <paramref name="lasting"/>). Why not once refused, said.</summary>
    internal async Task<(DatabaseSource? Used, Words? Why)> ShowDatabaseOfAsync(DatabaseSource wanted, bool lasting)
    {
        ProjectSession asked = session;
        DatabaseController controller = Database;
        ShowToolWindow(ToolWindowIds.Database);
        await DatabasesFoundAsync();
        if (session != asked)
        {
            return (null, Refusals.SolutionClosed);
        }
        DatabaseSource used = controller.Use(wanted, lasting);
        Words? why = await OpenConnectionRowAsync(used);
        return (why is null ? used : null, why);
    }

    /// <summary>A connection listed in DB Deck chosen, and its row opened as a click would; why not once refused, said.</summary>
    private async Task<Words?> OpenConnectionRowAsync(DatabaseSource source)
    {
        DatabaseNode? row = DatabaseExplorer.Rows.FirstOrDefault(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == source.Id);
        if (row is not null)
        {
            DatabaseExplorer.Choose(row);
        }
        if (WhyNotOpened(source) is { } why)
        {
            Refuse(why);
            return why;
        }
        if (row is { IsExpanded: false })
        {
            await DatabaseExplorer.ToggleAsync(row);
        }
        return null;
    }

    /// <summary>Whether a file opened whole (from the Explorer, Go to File, a drop) may be a database file of the open folder,
    /// which DB Deck shows (<see cref="ShowDatabaseFileAsync"/>), its header read first.</summary>
    private bool MayShowInDatabase(string file) => database is not null && session.Folder is { } folder && PathNames.IsUnder(file, folder)
        && DatabaseFiles.MayBe(PathNames.Below(file, folder));

    /// <summary>A file of the folder opened whole shown in DB Deck where a connection listed opens it or its header says it is
    /// a database (else in the editor, as any other file): the connection that opens it chosen, a configuration's where one
    /// names it, else the folder's own, and opened down to its tables, as a click on each row would; why not, said.</summary>
    private async Task ShowDatabaseFileAsync(string file)
    {
        ProjectSession asked = session;
        DatabaseController controller = Database;
        DatabaseKind? kind = controller.Opening(file)?.Kind ?? await BackgroundWork.Run(() => DatabaseFiles.KindOf(file));
        if (session != asked || session.Folder is not { } folder)
        {
            return;
        }
        if (kind is not { } read)
        {
            OpenInEditor(file, Navigation.OpenedAs.Whole);
            return;
        }
        ShowToolWindow(ToolWindowIds.Database);
        await DatabasesFoundAsync();
        if (session != asked)
        {
            return;
        }
        DatabaseSource source = controller.Opening(file) ?? controller.Use(DatabaseFiles.Source(folder, file, read), lasting: false);
        if (await OpenConnectionRowAsync(source) is not null
            || DatabaseExplorer.Rows.FirstOrDefault(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == source.Id) is not { IsExpanded: true } row)
        {
            return;
        }
        // A DuckDB file's tables stand in its schema, the one beside the folder's files; SQLite's under the file itself.
        DatabaseNode within = row.Children?.FirstOrDefault(c => c.Kind == DatabaseNodeKind.Schema && c.Schema != DuckDbFiles.Schema) ?? row;
        foreach (DatabaseNode? down in (DatabaseNode?[])[within == row ? null : within, within.Children?.FirstOrDefault(c => c.Kind == DatabaseNodeKind.Group && c.Said == DatabaseWords.TablesGroup)])
        {
            if (down is { IsExpanded: false })
            {
                await DatabaseExplorer.ToggleAsync(down);
            }
        }
        if (DatabaseExplorer.Rows.Contains(row))
        {
            DatabaseExplorer.Choose(row);
        }
    }

    /// <summary>Ends once the folder's connections are found as the folder now stands: found first where they never were, or
    /// again where what runs changed since, shown or not (an agent's read, another window's ask).</summary>
    internal async Task DatabasesFoundAsync()
    {
        DatabaseController controller = Database;
        await controller.Idle;
        if (Folder is not null && (!controller.Discovered || databasesMoved))
        {
            databasesMoved = false;
            await controller.RefreshAsync();
        }
        await controller.Idle;
    }

    /// <summary>What of the folder's compose run and AppHosts runs, as last heard, whose databases are connections while they run.</summary>
    private string runningDatabases = string.Empty;

    /// <summary>Whether what runs changed since the connections were last found.</summary>
    private bool databasesMoved;

    /// <summary>What of a folder's compose run and AppHosts runs: the run coming up or up, each AppHost's service started, and
    /// each resource it told a connection string of, with how often their strings changed.</summary>
    private static string RunningDatabases(ProjectSession of) => string.Join('\n',
        (of.ContainerRun is { IsStopped: false } run ? [$"{run.Name}|{run.IsComingUp}"] : Array.Empty<string>())
            .Concat(of.Aspire.Apps.Where(a => !a.Stopping).SelectMany(a => a.Services).Select(s => s.InstanceId))
            .Concat(of.Aspire.Apps.Where(a => !a.Stopping).SelectMany(a => a.Connections.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Name}|{a.ConnectionsTold}")))));

    /// <summary>A compose run's and an AppHost's databases are connections while they run: what runs changed, the connections
    /// are found again once the window shows and is free.</summary>
    private void FollowRunningDatabases(ProjectSession next)
    {
        if (session != next || RunningDatabases(next) is var now && now == runningDatabases)
        {
            return;
        }
        runningDatabases = now;
        databasesMoved = true;
        IdeErrors.Observe(DiscoverMovedDatabasesAsync(next));
    }

    private async Task DiscoverMovedDatabasesAsync(ProjectSession next)
    {
        if (database is not { } controller)
        {
            return;
        }
        await controller.Idle;
        if (session == next)
        {
            DiscoverDatabasesIfShown();
        }
    }

    private void BindDatabase(ProjectSession next)
    {
        foreach (OpenDocument shown in definitions.Keys)
        {
            shown.NoticeAction = null;
        }
        definitions.Clear();
        database?.Bind(next, StateFolder);
        // Told apart from another connection of its name.
        next.Recent.ConnectionOf = path => database?.ConsoleOf(path)?.Connection is { } id ? database.Find(id)?.Named.Shown : null;
        runningDatabases = RunningDatabases(next);
        databasesMoved = false;
        buildRun.RunningChanged += (_, _) => FollowRunningDatabases(next);
        next.Aspire.ConnectionsChanged += (_, _) => FollowRunningDatabases(next);
        // Projects read or evaluated again may name connections a discovery before them could not read, as may a secrets file written.
        next.ProjectsEvaluated += (_, _) => Rediscover();
        next.WorkspaceChanged += (_, _) => Rediscover();
        next.Secrets.Changed += _ => Rediscover();
        // The folder's database files, and the files DuckDB reads, are those its index lists, as they come and go.
        next.Index.Walked += (_, _) => Rediscover();
        next.Index.Changed += (_, change) =>
        {
            if (change.Came.Concat(change.Gone).Any(DatabaseFiles.Concerns))
            {
                Rediscover();
            }
        };

        void Rediscover()
        {
            if (session == next)
            {
                DatabasesMayHaveMoved();
            }
        }
        UiThread.Post(DiscoverDatabasesIfShown);
    }

    /// <summary>What DB Deck found its connections in may have changed: found again now, quietly, where its window shows (first
    /// found where they never were), else once it shows or an agent asks.</summary>
    private void DatabasesMayHaveMoved()
    {
        if (Folder is null || database is not { } controller)
        {
            return;
        }
        if (Dock.IsSeen(ToolWindowIds.Database))
        {
            if (!controller.Follow())
            {
                DiscoverDatabasesIfShown();
            }
        }
        else if (controller.Discovered)
        {
            databasesMoved = true;
        }
    }

    /// <summary>Files changed on disk among those DB Deck finds connections in: a file a found connection was read from, a
    /// project's settings file or launch profiles, a file that may be a database written where no connection opens it yet
    /// (its header written after it came); never a finding for any other change, a database file come or gone heard from
    /// the folder's index (<see cref="BindDatabase"/>).</summary>
    private void DatabaseFilesChanged(FolderChanges changes)
    {
        if (database is not { } controller || Folder is not { } folder)
        {
            return;
        }
        if (changes.Lost || changes.LaunchProfiles || changes.Paths.Any(p => AppSettingsFiles.Is(p) || controller.ReadFrom(p))
            || changes.Written.Any(p => DatabaseFiles.MayBe(PathNames.Below(p, folder)) && controller.Opening(p) is null))
        {
            DatabasesMayHaveMoved();
        }
    }

    private void DiscoverDatabasesIfShown()
    {
        if (Folder is not null && database is { Busy: false } controller && (!controller.Discovered || databasesMoved) && Dock.IsSeen(ToolWindowIds.Database))
        {
            databasesMoved = false;
            Request(AppActions.DatabaseRefresh);
        }
    }
}
