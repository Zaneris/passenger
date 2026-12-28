using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>The Unit Tests window: the tests grouped as its Group By chooses (by project and namespace at first), then by
/// class and method, a theory's data rows under it, each marked with how it last ran and how long it took, each group and
/// class with how many tests under it its filters and search let through; the chosen one's message, stack trace (its
/// frames links to their lines), output and attachments beside the tree (a run's first failure chosen as it ends, and
/// with nothing to show, why), the pictures among them (a failing headless test's windows) as thumbnails over it; above
/// it the toolbar (Group By, a filter for each outcome with how many tests have it, the search) and the run's tally; and
/// while there are none, why; in the window's header the test sessions' tabs while there are any (every test's, then each
/// session's) and Run Test Session (<see cref="Sessions"/>). Double-click or F4 goes to a test's source.</summary>
public sealed class TestsView : DockPanel
{
    /// <summary>The column a test's state mark is centred in, an icon's width.</summary>
    private const double StateColumn = 16;

    /// <summary>The most failed tests a group's details show, so choosing a project of thousands shows at once.</summary>
    private const int GroupDetailsLimit = 100;

    /// <summary>The outcome filters after All: the outcome, the name for its tests, and its mark as the tree draws
    /// it.</summary>
    private static readonly (TestState State, Words Name, string Icon, string Brush)[] Filters =
    [
        (TestState.Passed, ToolWindowWords.PassedTests, IconKeys.TestPassed, TokenKeys.Test_Passed),
        (TestState.Failed, ToolWindowWords.FailedTests, IconKeys.TestFailed, TokenKeys.Test_Failed),
        (TestState.Skipped, ToolWindowWords.IgnoredTests, IconKeys.TestSkipped, TokenKeys.Test_Skipped),
        (TestState.NotRun, ToolWindowWords.TestsNotRun, IconKeys.TestNotRun, TokenKeys.Test_NotRun),
        (TestState.Running, ToolWindowWords.RunningTests, IconKeys.TestRunning, TokenKeys.Test_Running),
    ];

    /// <summary>The key of the tab of every test, beside the sessions' tabs.</summary>
    private static readonly object AllTests = new();

    private readonly TreeList tree;
    private readonly TextDocument detailsText = new();

    /// <summary>The sessions' tabs, shown while there is a session.</summary>
    private readonly ToolTabs.Strip<object> sessionTabs = new() { Name = "TestSessions" };

    /// <summary>Run Test Session, beside the sessions' tabs while there is a session.</summary>
    private readonly Button runSession;

    /// <summary>The sessions the tabs were last drawn for, each with its name then, in their order.</summary>
    private (TestSession Session, string Name)[] drawnSessions = [];
    private readonly DockPanel result;

    /// <summary>The details' editor, made as the window is first shown or they are asked for (<see cref="Details"/>).</summary>
    private CodeEditor? details;
    private readonly TextBlock status;
    private readonly EmptyState placeholder;

    /// <summary>What the details say in place of results, while they have none to show, and why
    /// (<see cref="SayWhyNoDetails"/>); in the details' editor's place, which is made into the panel it stands in.</summary>
    private readonly EmptyState noDetails = new() { IsVisible = false };
    private readonly Panel detailsPane;

    /// <summary>The row chosen as the run under way began: its end chooses its first failure only while the person has chosen
    /// no other since (<see cref="ShowOutcome"/>).</summary>
    private TestNode? chosenAsBegun;
    private readonly TextBox search;
    private readonly Button groupBy;
    private readonly Button stop;

    /// <summary>Run and Debug, which take the rows chosen (<see cref="GreyChosen"/>).</summary>
    private readonly Button[] ofChosen;

    /// <summary>Continuous Testing's toggle, pressed while it is on (<see cref="ShowContinuous"/>).</summary>
    private readonly ToggleButton continuous;
    private bool continuousOn;
    private readonly ToggleButton all;
    private readonly TextBlock allCount;
    private readonly Dictionary<TestState, (ToggleButton Button, TextBlock Count)> filters = [];
    private bool detailsQueued;
    private bool countsQueued;

    /// <summary>Whether the filter being clicked adds to those chosen (Ctrl, ⌘ or Shift held) rather than replacing them.</summary>
    private bool adding;

    public TestsView(TestTree model)
    {
        Model = model;
        tree = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = model.Rows,
            SelectionMode = SelectionMode.Multiple,
        };
        ReusedRows.Use(tree, () => new TestRow(model));
        tree.SelectionChanged += (_, _) =>
        {
            ShowDetails();
            GreyChosen();
        };
        ShownWords.Follow(this, ShowDetails);
        // A double click and Enter open or close a row with rows under it but a method's, and go to any other.
        TreeKeys.Attach<TestNode>(tree, model.Toggle, GoTo, new ListActs
        {
            Copied = row => (row as TestNode)?.Said.Shown,
            CopyTitle = SharedWords.CopyName,
            Remove = TakeOutChosen,
            Open = () =>
            {
                if (tree.SelectedItem is not TestNode node)
                {
                    return;
                }
                if (node.HasChildren && node.Kind != TestNodeKind.Method)
                {
                    model.Toggle(node);
                }
                else
                {
                    GoToRequested?.Invoke(this, node);
                }
            },
        });
        ListMenus.Attach(tree, () => tree.SelectedItem is not TestNode chosen || ActionItem is not { } item ? [] :
        [
            item(AppActions.RunTests),
            item(AppActions.DebugTests),
            item(AppActions.RunTestsUntilFailure),
            item(AppActions.CoverTests),
            new Separator(),
            item(AppActions.NewTestSession),
            item(AppActions.AppendToTestSession),
            ListMenus.Remove(model.Shown is { } session ? ToolWindowWords.RemoveFromSession(session.Name) : ToolWindowWords.RemoveFromSessionNone, TakeOutChosen,
                model.Shown is null ? Refusals.NoSessionShown : null),
            new Separator(),
            ListMenus.Source(() => GoToRequested?.Invoke(this, chosen), chosen.Path is null ? Refusals.TestUnplaced : null),
        ]);
        // Results come by the thousand: the details and the filters' counts are written again once they have, not once each.
        model.ResultApplied += (_, _) =>
        {
            QueueDetails();
            QueueCounts();
        };
        model.Updated += (_, _) =>
        {
            QueueDetails();
            QueueCounts();
        };
        model.ViewChanged += (_, _) =>
        {
            ShowFilters();
            ShowSessions();
            ShowPlaceholder();
        };
        status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        status.Classes.Add(StyleClasses.Muted);
        placeholder = new EmptyState(model.EmptyText);
        placeholder.ActionRequested += (_, action) => Request(action);
        model.Rows.CollectionChanged += (_, _) =>
        {
            ShowPlaceholder();
            SayWhyNoDetails();
        };
        model.EmptyTextChanged += (_, _) => ShowPlaceholder();

        DockPanel.SetDock(Frames, Dock.Top);
        detailsPane = new Panel { Children = { noDetails } };
        result = new() { Children = { Frames, new OutputPane(this, detailsPane) } };
        result.SizeChanged += (_, e) => Frames.Fit(e.NewSize.Height);
        PaneSplit split = new(new Panel { Children = { tree, placeholder } }, result, "2*,1,3*", "3*,1,2*");

        // Above the tree: what changes it, then a filter for each outcome; the search on the right.
        search = SearchBox.Finding(ToolWindowWords.FilterTests);
        TypedText.Hear(search, () => model.SearchFor(search.Text ?? string.Empty));
        ListFilter.Over(search, tree);
        groupBy = ToolButtons.Of(IconKeys.GroupBy, ToolWindowWords.GroupBy, ShowGroupBy);
        all = Filter(IconKeys.TestAll, TokenKeys.Icon, ToolWindowWords.AllTests, out allCount);
        all.Click += (_, _) =>
        {
            model.ShowOutcomes([]);
            // A click toggles the button itself; what it shows is what was chosen.
            ShowFilters();
        };
        ToolFlow bar = ToolBars.Flow(groupBy, ToolBars.Rule(), all);
        foreach ((TestState state, Words name, string icon, string brush) in Filters)
        {
            ToggleButton button = Filter(icon, brush, name, out TextBlock count);
            button.Click += (_, _) => Choose(state);
            filters[state] = (button, count);
            bar.Children.Add(button);
        }
        ToolFlow.SetFills(status, new ToolLayout.Fills(120));
        bar.Children.AddRange([status, search]);
        Border topBar = ToolBars.Top(bar);
        ShowFilters();
        ShowPlaceholder();
        stop = ToolButtons.Of(AppActions.StopTests, IconKeys.Stop, ActionTitles.StopTests, Request);
        IsRunning = false;
        continuous = ToolButtons.Toggle(IconKeys.ContinuousTesting, ActionTitles.ContinuousTesting);
        ActionTips.Set(continuous, AppActions.ContinuousTesting, ActionTitles.ContinuousTesting);
        continuous.Click += (_, _) =>
        {
            ContinuousRequested?.Invoke(this, EventArgs.Empty);
            // A click toggles the button itself; it shows how continuous testing stands, which the window says.
            continuous.IsChecked = continuousOn;
        };
        ofChosen =
        [
            ToolButtons.Of(AppActions.RunTests, IconKeys.RunOutline, ActionTitles.RunTests, Request),
            ToolButtons.Of(AppActions.DebugTests, IconKeys.Debug, ActionTitles.DebugTests, Request),
        ];
        GreyChosen();
        Border leftBar = ToolBars.Side(
            ToolButtons.Of(AppActions.RunAllTests, IconKeys.Run, ActionTitles.RunAllTests, Request),
            ofChosen[0],
            ofChosen[1],
            ToolButtons.Of(AppActions.CoverAllTests, IconKeys.Coverage, ActionTitles.CoverAllTests, Request),
            continuous,
            ToolButtons.Of(AppActions.RerunFailedTests, IconKeys.Rerun, ActionTitles.RerunFailedTests, Request),
            stop);
        sessionTabs.Chosen += (_, key) => model.ShowSession(key as TestSession);
        runSession = ToolButtons.Of(AppActions.RunTestSession, IconKeys.Run, ActionTitles.RunTestSession, Request);
        Sessions = new ShrinkingRow { Spacing = Gaps.Tight, Children = { sessionTabs, runSession } };
        ShowSessions();
        Children.Add(leftBar);
        Children.Add(topBar);
        Children.Add(Question.Banner);
        Children.Add(split);
    }

    /// <summary>Where a question about the tests stands, over them and their results.</summary>
    public QuestionPlace Question { get; } = new();

    /// <summary>The sessions' tabs as the model has them, the one shown chosen; drawn again only where the sessions changed,
    /// a session restored in another's place of its name among them.</summary>
    private void ShowSessions()
    {
        (TestSession Session, string Name)[] sessions = [.. Model.Sessions.Select(s => (s, s.Name))];
        if (!sessions.SequenceEqual(drawnSessions))
        {
            drawnSessions = sessions;
            sessionTabs.Clear();
            sessionTabs.Add(AllTests, ToolWindowWords.AllTests);
            foreach (TestSession session in Model.Sessions)
            {
                sessionTabs.Add(session, Words.Verbatim(session.Name), () => Model.CloseSession(session), ToolWindowWords.CloseTestSession).ContextMenu = SessionMenu(session);
            }
        }
        sessionTabs.Choice = (object?)Model.Shown ?? AllTests;
        runSession.IsVisible = sessions.Length > 0;
    }

    /// <summary>The sessions' tabs and Run Test Session, for the window's header, where the tabs give way as every header's
    /// tabs do.</summary>
    public Control Sessions { get; }

    /// <summary>A session's tab's menu: Rename… and Close of that session, whichever tab is chosen, the session renamed shown.</summary>
    private ContextMenu SessionMenu(TestSession session) => new()
    {
        ItemsSource = (Control[])
        [
            ListMenus.Keyed(ActionTitles.RenameTestSession, AppActions.RenameTestSession, () =>
            {
                Model.ShowSession(session);
                Request(AppActions.RenameTestSession);
            }),
            ListMenus.Item(ToolWindowWords.CloseTestSession, () => Model.CloseSession(session)),
        ],
    };

    /// <summary>Continuous Testing's toggle, which turns it on and off.</summary>
    public ToggleButton ContinuousToggle => continuous;

    /// <summary>The toggle asks to turn continuous testing on or off, as Tests | Continuous Testing does.</summary>
    public event EventHandler? ContinuousRequested;

    /// <summary>Shows how continuous testing stands on its toggle: pressed while it is on, a ring turning round it while a
    /// round runs, and <paramref name="standing"/> (the action's title while it is off) as its tip and name.</summary>
    public void ShowContinuous(bool on, bool running, Words standing)
    {
        continuousOn = on;
        continuous.IsChecked = on;
        ActionTips.Set(continuous, AppActions.ContinuousTesting, standing);
        ActionButtons.Ring(continuous, running);
    }

    /// <summary>Takes the chosen rows' tests out of the session shown, as Delete does there.</summary>
    private void TakeOutChosen()
    {
        if (Model.Shown is { } session && Selected.Count > 0)
        {
            Model.TakeOut(session, Selected.SelectMany(TestSession.Of));
        }
    }

    public TestTree Model { get; }

    /// <summary>The chosen row's results: its message, stack trace and output.</summary>
    public CodeEditor Details => details ?? MakeDetails();

    /// <summary>Whether the details' editor has been made, as the window was shown or they were asked for.</summary>
    public bool HasDetails => details is not null;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ = Details;
    }

    /// <summary>The details' editor over their text so far, from its top.</summary>
    private CodeEditor MakeDetails()
    {
        details = OutputView.ConsoleEditor(detailsText, Links);
        details.Links = Links.On;
        details.Margin = new Thickness(Gaps.Small, Gaps.Tight, 0, 0);
        details.LinkClicked += (_, link) => LinkClicked?.Invoke(this, (LinkTarget)link.Target);
        // A frame's file found or gone on the disk makes it the person's code or none of it.
        Links.Changed += (_, _) => UiThread.Post(ShowStack);
        details.FoldsToggled += (_, regions) => openRuns = [.. regions.Where(r => !r.Folded).Select(r => detailsText.Snapshot.GetLineFromOffset(r.Start))];
        details.IsVisible = detailsText.Snapshot.Length > 0;
        detailsPane.Children.Insert(0, details);
        ShowStack();
        return details;
    }

    /// <summary>The details with Find over them, as a console's (<see cref="Editors.IFindsText"/>): its bar at the top, made as it is
    /// first asked for.</summary>
    private sealed class OutputPane : DockPanel, Editors.IFindsText
    {
        private readonly TestsView view;
        private Editors.FindBar? find;

        public OutputPane(TestsView view, Panel text)
        {
            this.view = view;
            Children.Add(text);
        }

        public Editors.FindBar Find
        {
            get
            {
                if (find is null)
                {
                    find = new Editors.FindBar { [DockProperty] = Dock.Top };
                    Children.Insert(0, find);
                    find.Attach(view.Details);
                }
                return find;
            }
        }
    }

    /// <summary>The lines whose runs of frames under them the person opened in the details shown.</summary>
    private HashSet<int> openRuns = [];

    /// <summary>The details' stack traces as every stack trace is shown (<see cref="ShownStack"/>): the lines of no code of
    /// the person's dimmed, and each run of others' frames folded away under the line before it, what it stands for right
    /// beside that line's placeholder ("8 frames of .NET"), whole however narrow the details, one opened kept open.</summary>
    private void ShowStack()
    {
        if (details is null)
        {
            return;
        }
        TextSnapshot text = detailsText.Snapshot;
        IReadOnlyList<TextRange> dimmed = ShownStack.Dimmed(text, Links);
        details.Decorations.SetFaded(dimmed);
        IReadOnlyList<StackRun> runs = ShownStack.Runs(text, dimmed);
        // A run at the text's top keeps its first line, under which the rest fold.
        int Above(StackRun run) => Math.Max(run.First - 1, 0);
        details.SetFoldRegions([.. runs.Select(run => new FoldRegion(text.GetLine(Above(run)).End, text.GetLine(run.First + run.Count - 1).End, FoldPlaceholder.Hidden,
            Folded: !openRuns.Contains(Above(run))))]);
        details.Decorations.SetLineAnnotations([.. runs.Select(run => new LineAnnotation(Above(run), run.Said, LineAnnotationLook.Muted))]);
    }

    /// <summary>The open folder, from which a frame's file in the details is named (<see cref="ShownStack"/>); given by the window.</summary>
    public Func<string?> OpenFolder { get; set; } = () => null;

    /// <summary>The pictures the chosen row's results carry, above its details: a failing headless test's windows.</summary>
    public TestFramesStrip Frames { get; } = new();

    /// <summary>The details' file locations and web addresses; its folders are where a relative path is looked for.</summary>
    public ConsoleLinks Links { get; } = new();

    /// <summary>A link in the details was clicked: a frame's file and line to open, or an address for the browser.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>A toolbar button pressed: the app action it runs.</summary>
    public event EventHandler<string>? ActionRequested;

    private void Request(string action) => ActionRequested?.Invoke(this, action);

    /// <summary>An item of the rows' menu for one of the window's actions, as the window's menus show it (its title where the
    /// menu opens, its keys, greyed with why it cannot run), run on the rows chosen; given by the window.</summary>
    public Func<string, MenuItem>? ActionItem { get; set; }

    /// <summary>Chooses a row and shows its details (a failed test's output), opening what holds it.</summary>
    public void Choose(TestNode node)
    {
        Model.Reveal(node);
        tree.SelectedItem = node;
        tree.ScrollIntoView(node);
    }

    /// <summary>Greys Run and Debug while no row is chosen for them to take.</summary>
    private void GreyChosen()
    {
        foreach (Button button in ofChosen)
        {
            ToolButtons.Grey(button, tree.SelectedItem is TestNode ? null : Refusals.NoTestChosen, ActionTips.Said(button));
        }
    }

    /// <summary>A test's source to show.</summary>
    public event EventHandler<TestNode>? GoToRequested;

    /// <summary>The rows chosen, for Run Selected and Debug Selected.</summary>
    public IReadOnlyList<TestNode> Selected => [.. tree.SelectedItems?.OfType<TestNode>() ?? []];

    public bool HasFocus => tree.IsKeyboardFocusWithin;

    /// <summary>What the window says of the tests last found or run, whole in its tip where the line trims it.</summary>
    public string Status => status.Text ?? string.Empty;

    /// <summary>Says what the window says of the tests, in the language in force and again as it changes.</summary>
    public void Tell(Words said)
    {
        ShownWords.Set(status, TextBlock.TextProperty, said);
        ShownWords.Set(status, ToolTip.TipProperty, said.IsEmpty ? null : said);
    }

    /// <summary>Tests are being found or run: Stop has something to end, and is disabled while it has not.</summary>
    public bool IsRunning
    {
        get => stop.IsEnabled;
        set
        {
            if (value && !stop.IsEnabled)
            {
                chosenAsBegun = tree.SelectedItem as TestNode;
            }
            ToolButtons.Grey(stop, value ? null : Refusals.NoTestsRunning, ActionTips.Said(stop));
        }
    }

    /// <summary>The chosen row's details: a method's results, or the failures under a group, the first hundred of them.</summary>
    public void ShowDetails()
    {
        if (tree.SelectedItem is not TestNode node)
        {
            Show(string.Empty);
            Frames.Show(string.Empty, []);
            return;
        }
        if (node.Kind is TestNodeKind.Method or TestNodeKind.Row)
        {
            Show(node.Details);
            Frames.Show(node.Name, node.Frames);
            return;
        }
        Frames.Show(string.Empty, []);
        // A test under two categories is one failure.
        IEnumerable<TestNode> failing = node.Methods.Where(m => m.State == TestState.Failed).DistinctBy(m => m.Identity);
        List<TestNode> failed = [.. failing.Take(GroupDetailsLimit + 1)];
        string shown = string.Join("\n\n", failed.Take(GroupDetailsLimit).Select(m => $"{m.Name}\n{m.Details}"));
        if (failed.Count > GroupDetailsLimit)
        {
            int more = failing.Count() - GroupDetailsLimit;
            shown += $"\n\n{ToolWindowWords.MoreFailed(more).Shown}";
        }
        Show(shown);
    }

    /// <summary>The chosen row's result as plain text (Read as Text), named by the row and its outcome: the outcome, then the
    /// details shown; null with no row chosen.</summary>
    public (Words Title, string Text)? ChosenAsText()
    {
        if (tree.SelectedItem is not TestNode node)
        {
            return null;
        }
        ShowDetails();
        string outcome = node.State switch
        {
            TestState.Passed => "passed",
            TestState.Failed => "failed",
            TestState.Skipped => "skipped",
            TestState.Running => "running",
            _ => "notRun",
        };
        string details = detailsText.Snapshot.ToString();
        string first = ToolWindowWords.TestOutcome(node.Said, outcome).Shown;
        return (ToolWindowWords.TestTitle(node.Said, outcome), details.Length == 0 ? first : $"{first}\n\n{details}");
    }

    /// <summary>The details' text, its stack traces as every stack trace is shown (<see cref="ShownStack"/>), written only
    /// when it changed, from its top; with none, why (<see cref="SayWhyNoDetails"/>).</summary>
    private void Show(string text)
    {
        text = ShownStack.Named(text, OpenFolder());
        TextDocument document = detailsText;
        SayWhyNoDetails(text.Length == 0);
        if (document.Snapshot.Length == text.Length && document.Snapshot.ToString() == text)
        {
            return;
        }
        document.Rewrite(0, document.Snapshot.Length, text);
        if (details is not null)
        {
            details.Selections = SelectionSet.Single(0);
            details.ScrollTo(default);
            openRuns = [];
            ShowStack();
        }
    }

    /// <summary>What the details say while they show nothing: that a test is to be chosen, that the one chosen has not run
    /// yet or is running, or that no test under the group chosen has run or failed; nothing while there are no tests,
    /// which the tree says itself. The editor shows only text, never an empty page with its caret's line.</summary>
    private void SayWhyNoDetails() => SayWhyNoDetails(detailsText.Snapshot.Length == 0);

    private void SayWhyNoDetails(bool empty)
    {
        Words? why = !empty || Model.Rows.Count == 0 ? null
            : tree.SelectedItem is not TestNode node ? ToolWindowWords.ChooseTestToSee
            : node.Kind is TestNodeKind.Method or TestNodeKind.Row ? (node.State == TestState.Running ? ToolWindowWords.TestRunning(node.Said) : ToolWindowWords.TestNotRunYet(node.Said))
            : node.Methods.All(m => m.State == TestState.NotRun) ? ToolWindowWords.NoTestRunUnder(node.Said)
            : ToolWindowWords.NoTestFailedUnder(node.Said);
        noDetails.Say(why);
        noDetails.IsVisible = why is not null;
        if (details is not null)
        {
            details.IsVisible = !empty;
        }
    }

    /// <summary>A run ended: the first of its tests that failed, in the tree's order, is chosen and its details shown, else the
    /// test it ran <paramref name="alone"/>, unless the person chose another row while it ran or the row chosen already shows
    /// what came of it (a test of it that failed again, a group with one under it), whose place the person keeps.</summary>
    public void ShowOutcome(IEnumerable<TestNode> ran, TestNode? alone)
    {
        HashSet<TestNode> run = new(ran, ReferenceEqualityComparer.Instance);
        if (tree.SelectedItem is TestNode chosen && (chosen != chosenAsBegun || ShowsFailure(chosen)))
        {
            return;
        }
        if (Model.Methods.FirstOrDefault(ShowsFailure) is { } failed)
        {
            Choose(failed);
        }
        else if (alone is not null && tree.SelectedItem != alone && (tree.SelectedItem as TestNode)?.Parent != alone)
        {
            Choose(alone);
        }

        bool ShowsFailure(TestNode node) => node.Kind == TestNodeKind.Row
            ? node.State == TestState.Failed && node.Parent is { } method && run.Contains(method)
            : node.Methods.Any(m => m.State == TestState.Failed && run.Contains(m));
    }

    private void QueueDetails()
    {
        if (detailsQueued || tree.SelectedItem is null)
        {
            return;
        }
        detailsQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            detailsQueued = false;
            ShowDetails();
        }, DispatcherPriority.Background);
    }

    /// <summary>Goes to a class's, a method's or a data row's code; false for a group, which stands for no code of its own.</summary>
    private bool GoTo(TestNode node)
    {
        if (node.Kind is not (TestNodeKind.Class or TestNodeKind.Method or TestNodeKind.Row))
        {
            return false;
        }
        GoToRequested?.Invoke(this, node);
        return true;
    }

    /// <summary>The Group By menu while it is open.</summary>
    public ContextMenu? OpenMenu { get; private set; }

    /// <summary>An outcome's filter: its mark and how many tests have it. A click with Ctrl, ⌘ or Shift held adds it to
    /// those chosen.</summary>
    private ToggleButton Filter(string icon, string brush, Words name, out TextBlock count)
    {
        ToggleButton button = ToolButtons.Counted(icon, brush, ToolWindowWords.FilterTip(name, KeyWords.Held(Keystroke.Command)), out count);
        button.AddHandler(PointerPressedEvent, (_, e) => adding = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Shift)) != 0,
            RoutingStrategies.Tunnel, handledEventsToo: true);
        return button;
    }

    /// <summary>An outcome's filter clicked: that outcome alone (All again if it was so already), or with a modifier held
    /// that outcome added to or taken from those chosen.</summary>
    private void Choose(TestState state)
    {
        bool add = adding;
        adding = false;
        HashSet<TestState> next = add ? [.. Model.Outcomes] : [];
        if (add)
        {
            if (!next.Remove(state))
            {
                next.Add(state);
            }
        }
        else if (Model.Outcomes.Count != 1 || !Model.Outcomes.Contains(state))
        {
            next.Add(state);
        }
        Model.ShowOutcomes(next);
        // A click toggles the button itself; what it shows is what was chosen.
        ShowFilters();
    }

    /// <summary>The filters as chosen, each with how many tests have its outcome; one no test has hidden unless it is
    /// chosen.</summary>
    private void ShowFilters()
    {
        int[] counts = Model.Counts();
        ShownWords.SetText(allCount, Numbers.Words(counts.Sum()));
        all.IsChecked = Model.Outcomes.Count == 0;
        foreach ((TestState state, (ToggleButton button, TextBlock count)) in filters)
        {
            ShownWords.SetText(count, Numbers.Words(counts[(int)state]));
            button.IsChecked = Model.Outcomes.Contains(state);
            button.IsVisible = counts[(int)state] > 0 || Model.Outcomes.Contains(state);
        }
    }

    private void QueueCounts()
    {
        if (countsQueued)
        {
            return;
        }
        countsQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            countsQueued = false;
            ShowFilters();
        }, DispatcherPriority.Background);
    }

    /// <summary>The action the empty list offers, by its title as shown; null where it offers none or isn't shown.</summary>
    public string? Offered => placeholder.IsVisible ? placeholder.Offered : null;

    /// <summary>Why the tree has no rows: none yet, none of the session shown found, or none the filters and search let through.</summary>
    private void ShowPlaceholder()
    {
        placeholder.IsVisible = Model.Rows.Count == 0;
        placeholder.Say(Model.Roots.Count == 0 ? Model.EmptyText
            : Model is { Shown: not null, Outcomes.Count: 0, Search.Length: 0 } ? TestingWords.NoneOfSession
            : TestingWords.NoneMatching);
        placeholder.Offer(Model.Roots.Count == 0 && Model.EmptyOffer is { } offer ? [offer] : []);
    }

    /// <summary>Shows the tests of a session (every test for none) and gives the tree's chosen row the keys, its first where
    /// none is chosen; false where it shows no row to take them.</summary>
    public bool FocusSession(TestSession? session)
    {
        Model.ShowSession(session);
        return ListKeys.Hold(tree, chooseFirst: true);
    }

    /// <summary>Group By: the predefined groupings, the one in use ticked, then each level, ticked while it is on.</summary>
    private void ShowGroupBy()
    {
        List<Control> items = [];
        foreach ((Words name, IReadOnlyList<TestGroupLevel> levels) in TestGroupings.Predefined)
        {
            items.Add(MenuChoice.Of(name, levels.SequenceEqual(Model.Grouping), () => Model.Group(levels)));
        }
        items.Add(new Separator());
        foreach (TestGroupLevel level in Enum.GetValues<TestGroupLevel>())
        {
            bool on = Model.Grouping.Contains(level);
            items.Add(ListMenus.Toggle(TestGroupings.Title(level), on, _ => Model.Group(on ? Model.Grouping.Where(l => l != level) : [.. Model.Grouping, level])));
        }
        ContextMenu menu = new() { ItemsSource = items, Placement = PlacementMode.BottomEdgeAlignedLeft };
        OpenMenu?.Close();
        OpenMenu = menu;
        menu.Closed += (_, _) => OpenMenu = OpenMenu == menu ? null : OpenMenu;
        menu.Open(groupBy);
    }

    /// <summary>A row of the tree for whichever node the list gives its container, handed another as the list scrolls: it
    /// shows its node, and follows its changes only while it is shown (<see cref="ReusedRows.Showing{T}"/>). Narrowed, an
    /// earlier run's words give way first, then the name, each ending in an ellipsis with its whole words in its tip, the
    /// count and how long it took kept whole.</summary>
    private sealed class TestRow : Decorator
    {
        private readonly RowExpander chevron;
        private readonly RowIcon state;
        private readonly TextBlock label;
        private readonly TextBlock count;
        private readonly TextBlock duration;
        private readonly TextBlock earlier;

        public TestRow(TestTree model)
        {
            Height = ListRow.Height;
            chevron = RowExpander.Of<TestNode>(model.Toggle);
            state = new RowIcon { VerticalAlignment = VerticalAlignment.Center };
            label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            count = MutedText.Caption(string.Empty);
            count.Margin = new Thickness(Gaps.Wide, 0, 0, 0);
            duration = new TextBlock { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Wide, 0, 0, 0) };
            duration.Classes.Add(StyleClasses.Muted);
            earlier = new TextBlock { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Wide, 0, 0, 0) };
            earlier.Classes.Add(StyleClasses.Muted);
            ShrinkingRow.SetKeepsWidth(count, true);
            ShrinkingRow.SetKeepsWidth(duration, true);
            Child = new ShrinkingRow { Children = { chevron, state, label, count, duration, earlier } };
            this.Showing<TestNode>(Show);
        }

        private void Show(TestNode node)
        {
            Margin = node.Indent;
            ShownWords.Set(label, TextBlock.TextProperty, node.Said);
            chevron.Expands = node.HasChildren;
            ShowExpanded(node);
            ShowState(node);
            ShowCount(node);
        }

        private void ShowExpanded(TestNode node) => chevron.IsOpen = node.IsExpanded;

        /// <summary>A group's or class's tests, as many as the tree shows under it; a test's row has none.</summary>
        private void ShowCount(TestNode node) =>
            ShownWords.Set(count, TextBlock.TextProperty, node.Kind is TestNodeKind.Method or TestNodeKind.Row ? null : ToolWindowWords.TestsCounted(node.ShownTests));

        /// <summary>A test's mark, a grey ring not run, a blue dot running, a green tick passed, a red cross failed, a grey
        /// dash skipped, how long it took once it ran, and when, where that was an earlier session's run, and whether its
        /// code has changed since.</summary>
        private void ShowState(TestNode node)
        {
            // Each mark centred in the same column: the dot running a size smaller, the tick passed a size larger.
            (string icon, string brush, double size) = node.State switch
            {
                TestState.Running => (IconKeys.TestRunning, TokenKeys.Test_Running, 9.0),
                TestState.Passed => (IconKeys.TestPassed, TokenKeys.Test_Passed, 12.0),
                TestState.Failed => (IconKeys.TestFailed, TokenKeys.Test_Failed, 10.0),
                TestState.Skipped => (IconKeys.TestSkipped, TokenKeys.Test_Skipped, 10.0),
                _ => (IconKeys.TestNotRun, TokenKeys.Test_NotRun, 10.0),
            };
            state.DataKey = icon;
            state.ForegroundKey = brush;
            state.Width = state.Height = size;
            state.Margin = new Thickness((StateColumn - size) / 2, 0, ((StateColumn - size) / 2) + Gaps.Small, 0);
            ShownWords.Set(duration, TextBlock.TextProperty, node.State is TestState.Passed or TestState.Failed && node.Duration > TimeSpan.Zero ? Durations.Words(node.Duration) : null);
            ShownWords.Set(earlier, TextBlock.TextProperty, node.Kind is not (TestNodeKind.Method or TestNodeKind.Row) ? null
                : node.EarlierRun is { } ran ? node.CodeChanged ? ToolWindowWords.EarlierRunChanged(Earlier(ran)) : ToolWindowWords.EarlierRun(Earlier(ran))
                : node.CodeChanged && node.State is not (TestState.NotRun or TestState.Running) ? ToolWindowWords.CodeChanged
                : null);
        }

        /// <summary>When an earlier session's run began.</summary>
        private static Words Earlier(DateTimeOffset ran) => Moments.Words(ran, MomentParts.Recent);
    }
}
