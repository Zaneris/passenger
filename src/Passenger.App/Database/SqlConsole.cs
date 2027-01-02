using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Containers;
using Passenger.App.Editors;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Database;

/// <summary>A SQL file run against a connection: a console DB Deck opens, or any .sql file once a connection is
/// chosen for it, and what its last run came to, each result set and each statement's outcome.</summary>
public sealed class SqlConsole(string path)
{
    /// <summary>The most rows a result set is read to; what is past them is never sent.</summary>
    public const int RowLimit = 500;

    private Working? running;
    private bool changes;

    public string Path { get; internal set; } = path;

    /// <summary>The connection it runs against, by id.</summary>
    public Guid? Connection { get; internal set; }

    /// <summary>The database of its connection's server it runs in, where it chose one (<see cref="DatabaseEngine.PicksDatabase"/>);
    /// null for the one its connection opens.</summary>
    public string? Database { get; internal set; }

    /// <summary>The connection the results shown were read on, in the database they were read in: the console may run on another since.</summary>
    public DatabaseSource? RanOn { get; internal set; }

    /// <summary>What the last run's statements came to, in turn.</summary>
    public IReadOnlyList<SqlResult> Results { get; internal set; } = [];

    public Words Said { get; internal set; } = DatabaseWords.ConsoleIdle;

    public bool Running => running is not null;

    /// <summary>What runs in it now whose stop could lose something, which its close asks about: a statement that may change
    /// data, or any over an open transaction; null where nothing does.</summary>
    internal Working? StopLoses => InTransaction || changes ? running is { Stoppable: true } ? running : null : null;

    /// <summary>Stops what runs in it, if anything does, and waits for its end: false where the open transaction was lost by it.</summary>
    internal async Task<bool> StoppedAsync()
    {
        if (running is not { } under)
        {
            return true;
        }
        bool held = InTransaction;
        under.Cancel();
        await under.Ended;
        return !held || InTransaction || Session is { LostInRun: false };
    }

    /// <summary>Whether its file is gone from disk, renamed or deleted elsewhere, while its tab stays for what it holds.</summary>
    public bool FileGone { get; internal set; }

    /// <summary>Whether a file of a language is run against a connection as a console is: SQL's, CQL's, MongoDB's shell and
    /// Redis's commands.</summary>
    public static bool Speaks(Languages.Language? language) => language is not null && DatabaseEngines.All.Any(engine => engine.ConsoleLanguage == language);

    /// <summary>The language a console of a kind of database is written in, and the extension of its file.</summary>
    public static Languages.Language LanguageOf(DatabaseKind kind) => kind.Engine.ConsoleLanguage;

    public static string ExtensionOf(DatabaseKind kind) => kind.Engine.ConsoleExtension;

    /// <summary>The plan of the statement last explained, and the statement; null until one is.</summary>
    public PlanStep? Plan { get; private set; }

    public string Planned { get; private set; } = string.Empty;

    /// <summary>Whether it runs in manual commit: its statements in a transaction left open until Commit or Rollback.</summary>
    public bool Manual { get; internal set; }

    /// <summary>Whether a console's file is called as its connection is, whatever its number.</summary>
    public static bool IsNamedFor(string path, DatabaseSource source) => System.IO.Path.GetFileNameWithoutExtension(path) is var stem && FileNames.Safe(source.Name) is var name
        && (stem == name || stem.StartsWith(name + " ", StringComparison.Ordinal) && !stem.AsSpan(name.Length + 1).ContainsAnyExceptInRange('0', '9'));

    /// <summary>Whether a file may run against a connection: MongoDB's shell runs on MongoDB alone, Redis's commands on Redis
    /// alone, and SQL on every other.</summary>
    public static bool RunsOn(string path, DatabaseKind kind) => Languages.Language.ForPath(path) == LanguageOf(kind);

    /// <summary>Whether the person agreed that its statements reaching every row of a table run unasked, until its file closes.</summary>
    public bool ReachesEveryRow { get; internal set; }

    /// <summary>Its connection held open in manual commit, with the transaction open on it; null in automatic commit and
    /// until its first statement runs.</summary>
    internal SqlSession? Session { get; set; }

    /// <summary>Whether a transaction its statements began is open.</summary>
    public bool InTransaction => Session is { InTransaction: true };

    /// <summary>The place among the last run's statements of the first its open transaction still holds: past the last that ended
    /// one, as a schema change does where its database commits by it; past them all while none is open.</summary>
    internal int FirstOpen(DatabaseKind kind) => !InTransaction ? Results.Count
        : 1 + Results.ToList().FindLastIndex(r => SqlText.TransactionOf(r.Statement, kind) is not null || SqlText.Commits(r.Statement, kind));

    public event EventHandler? Changed;

    internal void Run(Working working, bool changes = false)
    {
        running = working;
        this.changes = changes;
        Raise();
    }

    internal void Ran(IReadOnlyList<SqlResult> results, Words said)
    {
        running = null;
        Results = results;
        Said = said;
        Raise();
    }

    /// <summary>A statement's plan explained, or why not, which its Plan tab shows.</summary>
    internal void Explained(string statement, PlanStep? plan, Words said)
    {
        running = null;
        Planned = statement;
        Plan = plan ?? Plan;
        Said = said;
        Raise();
    }

    public void Stop() => running?.Cancel();

    internal void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>A statement as a console is given it to run (one from its history, a running program's command): its text
    /// to its last word, a semicolon after it where it ends without one, and a line break.</summary>
    public static string Ended(string statement)
    {
        string text = statement.TrimEnd();
        return text.EndsWith(';') ? text + "\n" : text + ";\n";
    }

    /// <summary>A statement as a list's row shows it: its words on one line, its line breaks read as spaces, its secrets masked.</summary>
    public static string Line(string statement) => ContainerSecrets.InSaid(string.Join(' ', statement.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    /// <summary>What one statement came to: its result sets' rows, the rows it changed, or why it failed.</summary>
    public static Words Outcome(SqlResult result) => result.Error is { } error ? DatabaseWords.StatementFailed(ContainerSecrets.InSaid(error))
        : result.Sets.Count > 0 ? result.Sets.Select(s => s.More ? DatabaseWords.FirstRows(RowLimit) : DatabaseWords.RowsCount(s.RowCount)).Aggregate(Clauses.Beside)
        : result.Affected >= 0 ? DatabaseWords.RowsChangedCount(result.Affected) : DatabaseWords.StatementDone;

    /// <summary>What a run's results say in a line: each statement's rows or changes, or the failure that ended it.</summary>
    public static Words Summary(IReadOnlyList<SqlResult> results, TimeSpan took) => results switch
    {
        [] => DatabaseWords.NothingRan,
        [.., { Error: { } error }] => DatabaseWords.FailedAfter(results.Count - 1, ContainerSecrets.InSaid(error)),
        _ => DatabaseWords.RanIn(results.Count, Durations.Words(took), results.Select(Outcome).Aggregate(Clauses.Then)),
    };
}

/// <summary>A row of a plan's tree: its step, how deep it stands, and whether it costs the most alone.</summary>
public sealed class PlanRow(PlanStep step, int depth, bool costliest) : Observable, ITreeRow
{
    private bool expanded = true;

    public PlanStep Step { get; } = step;
    public int Depth { get; } = depth;
    public bool Costliest { get; } = costliest;
    public List<PlanRow> Children { get; } = [];
    public bool Expands => Children.Count > 0;
    public bool IsExpanded { get => expanded; set => Set(ref expanded, value); }
}

/// <summary>A console's results under its editor: its connection, Run and Stop, its commit (automatic, or manual with
/// Commit and Rollback and whether a transaction is open) and its connection's mark over a tab for each result set, one
/// for the run's output, one for its connection's history and one for the plan last explained, each set in a grid its
/// header sorts, the history a list the filter searches whose statement Enter or a double click writes into the console
/// again, the plan a tree of steps with their cost and rows, the costliest alone marked.</summary>
public sealed class SqlConsoleView : DockPanel
{
    private readonly ToolDropDown connections = new(DatabaseWords.NoConsoleConnection)
    {
        Name = "ConsoleConnection",
        [ShownWords.NameProperty] = DatabaseWords.ConsoleConnectionName,
        [ShownWords.TipProperty] = DatabaseWords.ConsoleConnectionTip,
    };
    private readonly ToolDropDown databases = new(DatabaseWords.NoConsoleDatabase)
    {
        Name = "ConsoleDatabase",
        [ShownWords.NameProperty] = DatabaseWords.ConsoleDatabaseName,
        [ShownWords.TipProperty] = DatabaseWords.ConsoleDatabaseTip,
    };
    private readonly ToolDropDown commits = new()
    {
        Name = "ConsoleCommit",
        ItemsSource = DropDown.Choices([DatabaseWords.AutoCommit, DatabaseWords.ManualCommit]),
        SelectedIndex = 0,
        [ShownWords.NameProperty] = DatabaseWords.ConsoleCommitName,
        [ShownWords.TipProperty] = DatabaseWords.ConsoleCommitTip,
    };
    private readonly Border transaction = Tags.Said(DatabaseWords.TransactionOpenTag, TokenKeys.Warning);
    private readonly Button commit;
    private readonly Button rollback;
    private readonly Banner marked = new() { Name = "ConsoleMark" };
    private readonly MarkNotice markGone;
    private readonly Banner fileGone = Banner.Wrapping();
    private readonly ToolTabs.Strip<int> tabs = new() { Name = "ConsoleTabs" };
    private readonly TextBox filter = SearchBox.Of(DatabaseWords.FilterRows, DatabaseWords.FilterRows);
    private readonly Button export;
    private readonly CellGrid grid = new() { Name = "ConsoleResults" };
    private readonly DocumentTree document = new() { Name = "ConsoleDocument" };
    private readonly PaneSplit results;
    private readonly SelectableWords output = new() { Name = "ConsoleOutput", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(Gaps.Normal) };
    private readonly EmptyState noOutput = new(DatabaseWords.ConsoleIdle) { Name = "ConsoleNoOutput" };
    private readonly Panel outputPlace;
    private readonly ListBox history = new() { Name = "ConsoleHistory" };
    private readonly EmptyState noHistory = new(DatabaseWords.NoHistory);
    private readonly Panel historyPlace;
    private readonly TreeList plan = new() { Name = "ConsolePlan", Classes = { StyleClasses.Tree } };
    private readonly TreeRows<PlanRow> planRows = [];
    private PlanStep? planShown;
    private readonly Func<IReadOnlyList<DatabaseSource>> sources;
    private readonly Func<SqlConsole, IReadOnlyList<SqlRan>> ran;
    private SqlConsole? shown;
    private bool showing;

    /// <summary>The tabs past the result sets': the run's output and the connection's history.</summary>
    public const int OutputTab = 0;

    public const int HistoryTab = -1;

    public const int PlanTab = -2;

    /// <param name="ran">What ran on a console's connection, newest first.</param>
    public SqlConsoleView(Func<IReadOnlyList<DatabaseSource>> sources, Func<SqlConsole, IReadOnlyList<SqlRan>> ran, Action<string> request, MarkNotice markGone)
    {
        this.markGone = markGone;
        fileGone.Name = "ConsoleFileGone";
        fileGone.Link(ActionTitles.Save, () =>
        {
            if (shown is { } console)
            {
                FileWanted?.Invoke(this, console);
            }
        });
        this.sources = sources;
        this.ran = ran;
        ReusedRows.Use(history, HistoryRow);
        ListKeys.Act(history, new ListActs
        {
            Open = () =>
            {
                if (shown is not null && history.SelectedItem is SqlRan chosen)
                {
                    HistoryChosen?.Invoke(this, (shown, chosen));
                }
            },
        });
        historyPlace = new Panel { Children = { history, noHistory } };
        plan.ItemsSource = planRows;
        ReusedRows.Use(plan, PlanRowControl);
        TreeKeys.Attach<PlanRow>(plan, Toggle);
        ReusedRows.Use(connections, () =>
        {
            TextBlock text = new();
            return text.Showing<DatabaseSource>(row => ShownWords.Set(text, TextBlock.TextProperty, row.Choice));
        });
        connections.SelectionChanged += (_, _) =>
        {
            if (!showing && shown is not null && connections.SelectedItem is DatabaseSource chosen)
            {
                ConnectionChosen?.Invoke(this, (shown, chosen));
            }
        };
        ReusedRows.Use(databases, () =>
        {
            TextBlock text = new();
            return text.Showing<DatabaseChoice>(row => ShownWords.Set(text, TextBlock.TextProperty, row.Label));
        });
        databases.SelectionChanged += (_, _) =>
        {
            if (!showing && shown is not null && databases.SelectedItem is DatabaseChoice chosen)
            {
                DatabaseChosen?.Invoke(this, (shown, chosen.Name));
            }
        };
        databases.DropDownOpened += (_, _) =>
        {
            if (shown is not null && connections.SelectedItem is DatabaseSource source)
            {
                DatabasesWanted?.Invoke(this, source);
            }
        };
        commits.SelectionChanged += (_, _) =>
        {
            if (!showing && shown is not null && commits.SelectedIndex >= 0)
            {
                CommitChosen?.Invoke(this, (shown, commits.SelectedIndex == 1));
            }
        };
        transaction.Name = "ConsoleTransaction";
        commit = ToolButtons.Of(AppActions.DatabaseCommit, IconKeys.Commit, ActionTitles.DatabaseCommit, request);
        rollback = ToolButtons.Of(AppActions.DatabaseRollback, IconKeys.Rollback, ActionTitles.DatabaseRollback, request);
        Border bar = TablePage.Bar(new ToolFlow
        {
            Margin = new Thickness(Gaps.Normal, Gaps.Hair),
            Spacing = Gaps.Small,
            Children =
            {
                ToolButtons.Of(AppActions.DatabaseRun, IconKeys.Run, ActionTitles.DatabaseRun, request),
                ToolButtons.Of(AppActions.DatabaseRunStop, IconKeys.Stop, ActionTitles.DatabaseRunStop, request),
                ToolButtons.Of(AppActions.DatabaseExplain, IconKeys.DatabasePlan, ActionTitles.DatabaseExplain, request),
                ToolButtons.Of(AppActions.DatabaseHistory, IconKeys.History, ActionTitles.DatabaseHistory, request),
                connections,
                databases,
                commits,
                commit,
                rollback,
                transaction,
            },
        });
        outputPlace = new Panel { Children = { new ScrollViewer { Content = output }, noOutput } };
        tabs.Chosen += (_, _) => ShowTab();
        filter.Name = "ConsoleFilter";
        narrowing = new Debounce(TypingPauses.RowFilter, SearchAsync);
        TypedText.Hear(filter, Typed);
        // Enter searches at once; it and Down go on to the rows once they are searched.
        ListFilter.Into(filter, grid, () => SetShown is not null, then => IdeErrors.Observe(SearchedAsync(then)), history, () => tabs.Choice == HistoryTab);
        grid.SortRequested += (_, wanted) => IdeErrors.Observe(SortAsync(wanted));
        export = ToolButtons.Of(AppActions.DatabaseExport, IconKeys.Export, ActionTitles.DatabaseExport, request);
        export.Name = "ConsoleExport";
        Border strip = TablePage.Bar(new ToolFlow { Margin = new Thickness(Gaps.Normal, 0), Spacing = Gaps.Small, Children = { tabs, filter, export } });
        // A document database's results: the grid of their fields, and the chosen document whole beside it.
        results = new PaneSplit(grid, null, "3*,1,2*");
        grid.CaretMoved += (_, _) => FollowDocument();
        grid.TableChanged += (_, _) => FollowDocument();
        Children.Add(TablePage.Of(new Panel { Children = { results, outputPlace, historyPlace, plan } }, bar, marked, markGone.Banner, fileGone, strip));
    }

    /// <summary>The result set shown sorted as its header asks, off the window's thread as a table file's is; dropped where
    /// another set shows by then.</summary>
    private async Task SortAsync((int Column, bool Descending)? wanted)
    {
        if (grid.Table?.Unsorted is not { } source)
        {
            return;
        }
        Table sorted = await BackgroundWork.Run(() => TableSort.AsAsked(source, wanted));
        if (ReferenceEquals(grid.Table?.Unsorted, source))
        {
            grid.Table = sorted;
        }
    }

    /// <summary>The plan's rows shown, for a test to read.</summary>
    public IReadOnlyList<PlanRow> PlanShown => planRows;

    /// <summary>The document of the row chosen, whole, where the set shown is a document database's.</summary>
    private void FollowDocument() => document.Show(grid.Table is { RowCount: > 0 } table && table.Unsorted is DatabaseRows { Documents.Length: > 0 } set
        && grid.Caret.Row < table.RowCount && table.FileRow(grid.Caret.Row) is var at && at < set.Documents.Length ? set.Documents[at] : null);

    private void Toggle(PlanRow row)
    {
        if (!row.Expands)
        {
            return;
        }
        row.IsExpanded = !row.IsExpanded;
        planRows.Follow(row, () => TreeRows<PlanRow>.Shown(row.Children, r => r.IsExpanded ? r.Children : null));
    }

    /// <summary>A plan's rows, every step open, the one that costs the most alone marked.</summary>
    private void ShowPlan(PlanStep step)
    {
        PlanStep? costliest = SqlPlans.Costliest(step);
        PlanRow Row(PlanStep at, int depth)
        {
            PlanRow row = new(at, depth, ReferenceEquals(at, costliest) && at.Own > 0);
            row.Children.AddRange(at.Steps.Select(s => Row(s, depth + 1)));
            return row;
        }
        planRows.Show([.. TreeRows<PlanRow>.Shown([Row(step, 0)], r => r.IsExpanded ? r.Children : null)]);
    }

    private Control PlanRowControl()
    {
        RowGlyphs glyphs = new() { IconKey = IconKeys.DatabasePlan };
        TextBlock operation = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock detail = ListRow.BesideText();
        Border costliest = Tags.Said(DatabaseWords.CostliestTag, TokenKeys.Warning);
        costliest.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        TextBlock figures = ListRow.BesideText();
        // Narrowed, the detail gives way first, then the step; its mark stays whole.
        ShrinkingRow.SetKeepsWidth(costliest, true);
        ShrinkingRow words = new() { Children = { operation, costliest, detail } };
        DockPanel line = new() { Height = ListRow.Height, Children = { glyphs, figures, words } };
        SetDock(glyphs, Avalonia.Controls.Dock.Left);
        SetDock(figures, Avalonia.Controls.Dock.Right);
        glyphs.ChevronPressed += (_, e) =>
        {
            if (line.DataContext is PlanRow row)
            {
                Toggle(row);
                e.Handled = true;
            }
        };
        return line.Showing<PlanRow>(row =>
        {
            line.Margin = ListRow.Indent(row.Depth);
            glyphs.HasChevron = row.Expands;
            glyphs.Turned = row.IsExpanded;
            ShownWords.Set(operation, TextBlock.TextProperty, ContainerSecrets.InSaid(row.Step.Operation));
            operation.Classes.Set(StyleClasses.Strong, row.Costliest);
            costliest.IsVisible = row.Costliest;
            ShownWords.Set(detail, TextBlock.TextProperty, row.Step.DetailSaid(said => ContainerSecrets.InSaid(said)));
            Words[] said = [.. new[]
            {
                row.Step.Cost is { } cost ? row.Step.Own is { } own && row.Step.Steps.Count > 0 ? DatabaseWords.PlanCostAlone(Math.Round(cost, 2), Math.Round(own, 2)) : DatabaseWords.PlanCost(Math.Round(cost, 2)) : null,
                row.Step.Rows is { } rows ? DatabaseWords.RowsCount(Math.Round(rows)) : null,
            }.OfType<Words>()];
            ShownWords.Set(figures, TextBlock.TextProperty, said.Length == 0 ? Words.Verbatim(string.Empty) : said.Aggregate(DatabaseWords.Apart));
        });
    }

    /// <summary>A statement of the history chosen, to write into the console again.</summary>
    public event EventHandler<(SqlConsole Console, SqlRan Ran)>? HistoryChosen;

    /// <summary>Shows the console's history, its filter's box given the keys.</summary>
    public void ShowHistory()
    {
        tabs.Choice = HistoryTab;
        ShowTab();
        filter.Focus();
    }

    /// <summary>The history's rows shown, newest first, for a test to read.</summary>
    public IReadOnlyList<SqlRan> HistoryShown => [.. history.Items.OfType<SqlRan>()];

    private static Control HistoryRow()
    {
        TextBlock statement = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock outcome = ListRow.DetailText();
        ShrinkingRow line = new() { Height = ListRow.Height, Margin = new Thickness(Gaps.Normal, 0), Children = { statement, outcome } };
        return line.Showing<SqlRan>(row =>
        {
            statement.Text = SqlConsole.Line(row.Statement);
            ShownWords.Set(outcome, TextBlock.TextProperty, DatabaseWords.RanAt(Moments.Words(row.At), row.Said is { } kept ? Words.Of(kept, typeof(SqlConsole).Assembly) : Words.Verbatim(ContainerSecrets.InSaid(row.Outcome))));
        });
    }

    /// <summary>A connection chosen for the console shown.</summary>
    public event EventHandler<(SqlConsole Console, DatabaseSource Source)>? ConnectionChosen;

    /// <summary>Save in the line that says a console's file is gone: written again where it was.</summary>
    public event EventHandler<SqlConsole>? FileWanted;

    /// <summary>A commit chosen for the console shown: true for manual.</summary>
    public event EventHandler<(SqlConsole Console, bool Manual)>? CommitChosen;

    /// <summary>Whether its commit drop-down says manual commit, which must be what the console shown is in.</summary>
    public bool SaysManual => commits.SelectedIndex == 1;

    /// <summary>A database of the connection's server chosen for the console shown, null for the one the connection opens.</summary>
    public event EventHandler<(SqlConsole Console, string? Database)>? DatabaseChosen;

    /// <summary>The person opened the database drop-down of the connection shown: its server's databases are wanted.</summary>
    public event EventHandler<DatabaseSource>? DatabasesWanted;

    /// <summary>A row of the database drop-down: a database by its name, or the one the connection opens (null).</summary>
    private sealed record DatabaseChoice(string? Name, Words Label)
    {
        public bool Equals(DatabaseChoice? other) => other is not null && Name == other.Name && Label.Shown == other.Label.Shown;

        public override int GetHashCode() => HashCode.Combine(Name, Label.Shown);

        /// <summary>Its words, which typing over the drop-down finds it by.</summary>
        public override string ToString() => Label.Shown;
    }

    /// <summary>The rows of the database drop-down: first the one the connection opens, named where its string names one, then
    /// the server's databases as last read, the one the console chose among them even where the server no longer lists it.</summary>
    private List<DatabaseChoice> DatabaseChoices(DatabaseSource source, string? chosen)
    {
        string? own = source.Database is { Length: > 0 } opened ? opened : null;
        List<string> names = [.. DatabasesOf(source)];
        if (chosen is { Length: > 0 } && !names.Contains(chosen))
        {
            names.Insert(0, chosen);
        }
        return [new DatabaseChoice(null, own is null ? DatabaseWords.NoConsoleDatabase : DatabaseWords.ConsoleDatabaseDefault(Words.Verbatim(own))),
            .. names.Where(name => name != own).Select(name => new DatabaseChoice(name, Words.Verbatim(name)))];
    }

    /// <summary>Whether its connection drop-down says the connection the console shown runs on, as it must.</summary>
    public bool SaysConnection => (connections.SelectedItem as DatabaseSource)?.Id == shown?.Connection;

    /// <summary>Whether its database drop-down says the database the console shown runs in, as it must.</summary>
    public bool SaysDatabase => !databases.IsVisible || connections.SelectedItem is not DatabaseSource source
        || ((databases.SelectedItem as DatabaseChoice)?.Name ?? source.Database) == (shown?.Database is { Length: > 0 } chosen ? chosen : source.Database);

    /// <summary>The databases of a connection's server a console may choose from, as the controller has read them.</summary>
    public Func<DatabaseSource, IReadOnlyList<string>> DatabasesOf { get; init; } = _ => [];

    /// <summary>Shows the console again as its connections changed (one renamed or marked).</summary>
    public void Refresh() => Follow(keepTab: true);

    public SqlConsole? Console => shown;

    /// <summary>The grid of the result set shown.</summary>
    public CellGrid Grid => grid;

    /// <summary>The result set whose tab is chosen, with the statement's run that read it and its tab's title; null on another tab.</summary>
    public (SqlResult Result, DatabaseRows Rows, Words Title)? ChosenResult
    {
        get
        {
            (SqlResult Result, DatabaseRows Rows)[] sets = [.. (shown?.Results ?? []).SelectMany(r => r.Sets.Select(s => (r, s)))];
            int chosen = tabs.Choice;
            return chosen > 0 && chosen <= sets.Length ? (sets[chosen - 1].Result, sets[chosen - 1].Rows, DatabaseWords.ResultTab(chosen)) : null;
        }
    }

    /// <summary>Shows a console, following it as it runs; null lets go of the one shown.</summary>
    public void Show(SqlConsole? console)
    {
        if (shown is not null)
        {
            shown.Changed -= OnChanged;
        }
        shown = console;
        if (console is not null)
        {
            console.Changed += OnChanged;
        }
        // The plan a console shown again had is its own, its tab chosen only as a statement is explained.
        planShown = console?.Plan;
        if (planShown is not null)
        {
            ShowPlan(planShown);
        }
        else
        {
            planRows.Clear();
        }
        Follow(keepTab: false);
    }

    private void OnChanged(object? sender, EventArgs e) => Follow(keepTab: false);

    private void Follow(bool keepTab)
    {
        showing = true;
        try
        {
            // Those its file's language runs on, and the one it has, whatever that is.
            DatabaseSource[] listed = [.. sources().Where(s => s.Id == shown?.Connection || shown is not null && SqlConsole.RunsOn(shown.Path, s.Kind))];
            if (connections.ItemsSource is not DatabaseSource[] offered || !offered.SequenceEqual(listed))
            {
                connections.ItemsSource = listed;
            }
            DatabaseSource? source = listed.FirstOrDefault(s => s.Id == shown?.Connection);
            connections.SelectedItem = source;
            // Two names may be cut alike in the closed box, so its tip begins with the whole.
            connections.SetValue(ShownWords.TipProperty, source is null ? DatabaseWords.ConsoleConnectionTip : Words.Joined("\n", source.Choice, DatabaseWords.ConsoleConnectionTip));
            bool picks = source is not null && source.Engine.PicksDatabase;
            databases.IsVisible = picks;
            if (picks)
            {
                List<DatabaseChoice> choices = DatabaseChoices(source!, shown?.Database);
                // Given again only as it changed, so a list open while the window follows something else stays open.
                if (databases.ItemsSource is not List<DatabaseChoice> held || !held.SequenceEqual(choices))
                {
                    databases.ItemsSource = held = choices;
                }
                string? wanted = shown?.Database is { Length: > 0 } chosen && chosen != source!.Database ? chosen : null;
                databases.SelectedItem = held.FirstOrDefault(c => c.Name == wanted) ?? held[0];
                // Two long names may be cut alike in the closed box, so its tip begins with the whole.
                databases.SetValue(ShownWords.TipProperty, wanted is null ? DatabaseWords.ConsoleDatabaseTip : Words.Joined("\n", Words.Verbatim(wanted), DatabaseWords.ConsoleDatabaseTip));
            }
            bool manual = shown?.Manual == true;
            commits.SelectedIndex = manual ? 1 : 0;
            commit.IsVisible = manual;
            rollback.IsVisible = manual;
            Words? ended = shown?.Running == true ? Refusals.SqlRunning : shown?.InTransaction != true ? Refusals.NoTransaction : null;
            ToolButtons.Grey(commit, ended, ActionTips.Of(commit));
            ToolButtons.Grey(rollback, ended, ActionTips.Of(rollback));
            transaction.IsVisible = shown?.InTransaction == true;
            marked.Say(source?.Mark switch
            {
                DatabaseMark.Production => DatabaseWords.ConsoleProduction(source.Named),
                DatabaseMark.ReadOnly => Refusals.ReadOnlyConnection(source.Named),
                _ => null,
            });
            markGone.Show(source);
            fileGone.Say(shown is { FileGone: true } gone ? DatabaseWords.ConsoleFileGone(Path.GetFileName(gone.Path)) : null);
            // What a run came to is the status bar's to say; before anything ran, the Output tab says what fills it.
            noOutput.Say(shown?.Running == true ? DatabaseWords.Running : DatabaseWords.ConsoleIdle);
            noOutput.IsVisible = shown is not { Results.Count: > 0 };
            int before = tabs.Choice;
            tabs.Clear();
            IReadOnlyList<DatabaseRows> sets = [.. (shown?.Results ?? []).SelectMany(r => r.Sets)];
            for (int i = 0; i < sets.Count; i++)
            {
                tabs.Add(i + 1, DatabaseWords.ResultTab(i + 1), name: $"ConsoleResult{(i + 1).ToString(CultureInfo.InvariantCulture)}");
            }
            tabs.Add(OutputTab, DatabaseWords.OutputTab, name: "ConsoleOutputTab");
            tabs.Add(HistoryTab, DatabaseWords.HistoryTab, name: "ConsoleHistoryTab");
            if (shown?.Plan is not null)
            {
                tabs.Add(PlanTab, DatabaseWords.PlanTab, name: "ConsolePlanTab");
            }
            bool planned = shown?.Plan is not null && !ReferenceEquals(shown.Plan, planShown);
            if (planned)
            {
                planShown = shown!.Plan;
                ShowPlan(planShown!);
            }
            tabs.Choice = planned ? PlanTab : keepTab && tabs.Keys.Contains(before) ? before
                : sets.Count > 0 && shown?.Results is not [.., { Error: not null }] ? 1 : OutputTab;
            ShownWords.Set(output, TextBlock.TextProperty, Output(source));
        }
        finally
        {
            showing = false;
        }
        ShowTab();
    }

    private void ShowTab()
    {
        int chosen = tabs.Choice;
        results.IsVisible = chosen > 0;
        outputPlace.IsVisible = chosen == OutputTab;
        historyPlace.IsVisible = chosen == HistoryTab;
        plan.IsVisible = chosen == PlanTab;
        filter.IsVisible = chosen > 0 || chosen == HistoryTab;
        export.IsVisible = chosen > 0;
        ShownWords.Set(filter, TextBox.PlaceholderTextProperty, chosen == HistoryTab ? DatabaseWords.FilterHistory : DatabaseWords.FilterRows);
        if (chosen == HistoryTab)
        {
            TypedWords sought = TypedWords.Of(filter.Text);
            IReadOnlyList<SqlRan> all = shown is null ? [] : ran(shown);
            SqlRan[] listed = [.. all.Where(r => sought.Fit(r.Statement))];
            if (!history.Items.OfType<SqlRan>().SequenceEqual(listed))
            {
                history.ItemsSource = listed;
            }
            noHistory.Say(all.Count == 0 ? DatabaseWords.NoHistory : DatabaseWords.NoHistoryMatch);
            noHistory.IsVisible = listed.Length == 0;
        }
        DatabaseRows? set = SetShown;
        ShownWords.Set(grid, Avalonia.Automation.AutomationProperties.NameProperty, set is null ? null : DatabaseWords.ResultTab(chosen));
        results.Second = set is { Documents.Length: > 0 } ? document : null;
        ShowRows(set);
    }

    /// <summary>The words typed over the rows, or the history.</summary>
    private string Sought => filter.Text?.Trim() ?? string.Empty;

    /// <summary>The result set whose tab is chosen, whole; null on another tab.</summary>
    private DatabaseRows? SetShown => tabs.Choice > 0 ? (shown?.Results ?? []).SelectMany(r => r.Sets).ElementAtOrDefault(tabs.Choice - 1) : null;

    /// <summary>The rows are searched once typing pauses, or at once on Enter.</summary>
    private readonly Debounce narrowing;

    /// <summary>The search under way; let go by any key, another set or none shown, and the next one.</summary>
    private CancellationTokenSource? searching;

    /// <summary>What the next search waits for before it lands, for a test of one coming late (<see cref="HoldSearch"/>).</summary>
    private Task? searchHeld;

    /// <summary>Holds the next search's rows back until <paramref name="until"/> ends, for a test.</summary>
    public void HoldSearch(Task until) => searchHeld = until;

    /// <summary>The pause after a key over the rows held open, for a test of what doesn't wait for it.</summary>
    public IDisposable HoldTyping() => narrowing.HoldOpen();

    private void LetGoOfSearch()
    {
        narrowing.Stop();
        searching?.Cancel();
        searching = null;
    }

    private void Typed()
    {
        if (SetShown is null || Sought.Length == 0)
        {
            LetGoOfSearch();
            ShowTab();
            return;
        }
        searching?.Cancel();
        searching = null;
        narrowing.Restart();
    }

    /// <summary>A result set shown: one not shown yet whole, then searched at once for what is typed; one shown already left
    /// as it is where a search of it is to come.</summary>
    private void ShowRows(DatabaseRows? set)
    {
        if (!ReferenceEquals((grid.Table?.Unsorted as DatabaseRows)?.NarrowedFrom, set))
        {
            LetGoOfSearch();
            grid.Table = set;
        }
        if (set is null || (grid.Table?.Unsorted as DatabaseRows)?.Holds == Sought)
        {
            return;
        }
        if (Sought.Length == 0)
        {
            LetGoOfSearch();
            grid.Table = set;
        }
        else if (!narrowing.IsWaiting && searching is null)
        {
            IdeErrors.Observe(SearchAsync());
        }
    }

    /// <summary>What comes next once the rows are searched for what is typed.</summary>
    private async Task SearchedAsync(Action then)
    {
        string asked = Sought;
        await SearchAsync();
        if (Sought == asked)
        {
            then();
        }
    }

    /// <summary>The rows shown narrowed to those that hold the words typed, searched off the window's thread; dropped where the
    /// words, the set or its tab have changed by then.</summary>
    private async Task SearchAsync()
    {
        LetGoOfSearch();
        if (SetShown is not { } set || Sought is not { Length: > 0 } words || grid.Table?.Unsorted is DatabaseRows now && ReferenceEquals(now.NarrowedFrom, set) && now.Holds == words)
        {
            return;
        }
        CancellationTokenSource mine = searching = new CancellationTokenSource();
        Task? held = searchHeld;
        searchHeld = null;
        try
        {
            DatabaseRows found = await BackgroundWork.Run(() => set.Holding(words, mine.Token), mine.Token);
            if (held is not null)
            {
                await held;
            }
            if (!mine.IsCancellationRequested)
            {
                searching = null;
                grid.Table = found;
            }
        }
        catch (OperationCanceledException)
        {
            // Let go: what let it go shows its own.
        }
    }

    /// <summary>Each statement run, with what it came to and how long it took, one whose changed rows a rollback still gives
    /// back saying so.</summary>
    private Words Output(DatabaseSource? source)
    {
        if (shown is not { Results.Count: > 0 } console)
        {
            return Words.Verbatim(string.Empty);
        }
        int open = source is null ? console.Results.Count : console.FirstOpen(source.Kind);
        return console.Results.Select((result, at) => Came(result, rollsBack: at >= open && result.Affected > 0)).Aggregate(DatabaseWords.Paragraphs);

        static Words Came(SqlResult result, bool rollsBack)
        {
            string statement = ContainerSecrets.InSaid(result.Statement);
            if (result.Error is not null)
            {
                return DatabaseWords.OutputFailed(statement, SqlConsole.Outcome(result));
            }
            Words ran = DatabaseWords.OutputRan(statement, SqlConsole.Outcome(result), Durations.Words(result.Took));
            return rollsBack ? DatabaseWords.OutputRollsBack(ran, ActionTitles.DatabaseRollback) : ran;
        }
    }
}
