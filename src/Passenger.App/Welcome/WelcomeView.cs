using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Welcome;

/// <summary>The Welcome screen, a start page in the window while nothing is open: Passenger's mark and version, New
/// Solution, Open Solution, Open Folder, Open File and Clone Repository, and the folders, solutions and projects opened
/// lately (each with what it opens as), newest first and narrowed as a search is typed. Up and Down
/// choose one from the search box or the list, Enter opens it, and Delete (Backspace on the Mac) or its menu removes it.
/// One gone from disk is marked, and the window says so when it is opened (<see cref="Say"/>). Where the window's own
/// folder went, that is said at the top, with Open There where it is known to be elsewhere now, over the other worktrees of
/// its repository (<see cref="Offer"/>).</summary>
public sealed class WelcomeView : UserControl
{
    private readonly TextBox search;
    private readonly ListBox list;
    private readonly EmptyState empty;
    private readonly TextBlock notice;
    private readonly TextBlock left;
    private readonly TextBlock offered;
    private readonly ListBox worktrees;
    private IReadOnlyList<RecentRow> all = [];

    public WelcomeView()
    {
        Classes.Add(StyleClasses.Welcome);
        Image mark = new() { Classes = { StyleClasses.WelcomeMark }, Source = new Bitmap(AssetLoader.Open(new Uri("avares://Passenger/Assets/passenger.png"))) };
        RenderOptions.SetBitmapInterpolationMode(mark, BitmapInterpolationMode.HighQuality);
        TextBlock title = new WrappingWords { Classes = { StyleClasses.WelcomeTitle }, [ShownWords.TextProperty] = WelcomeWords.WelcomeTitle };
        TextBlock subtitle = new WrappingWords
        {
            Classes = { StyleClasses.WelcomeSubtitle },
            [ShownWords.TextProperty] = WelcomeWords.Subtitle(Words.Verbatim(Product.Version)),
        };
        Grid hero = new() { Classes = { StyleClasses.WelcomeHero }, ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        // The mark gives its room to the words in a narrow page, where beside them it would cut the title's words short.
        hero.SizeChanged += (_, e) => mark.IsVisible = e.NewSize.Width >= NarrowHero;
        hero.Children.Add(mark);
        hero.Children.Add(new StackPanel { [Grid.ColumnProperty] = 1, VerticalAlignment = VerticalAlignment.Center, Children = { title, subtitle } });

        NewSolutionButton = Action(IconKeys.Add, WelcomeWords.NewSolution, WelcomeWords.FromTemplate);
        NewSolutionButton.Click += (_, _) => NewSolutionRequested?.Invoke(this, EventArgs.Empty);
        Button openSolution = Action(IconKeys.Solution, WelcomeWords.OpenSolution, WelcomeWords.SolutionOrProject);
        openSolution.Click += (_, _) => OpenSolutionRequested?.Invoke(this, EventArgs.Empty);
        Button openFolder = Action(IconKeys.FolderOpen, WelcomeWords.OpenFolder, WelcomeWords.FolderOfCode);
        openFolder.Click += (_, _) => OpenFolderRequested?.Invoke(this, EventArgs.Empty);
        Button openFile = Action(IconKeys.DocumentText, WelcomeWords.OpenFile, WelcomeWords.AnyFile);
        openFile.Click += (_, _) => OpenFileRequested?.Invoke(this, EventArgs.Empty);
        Button clone = Action(IconKeys.Branch, WelcomeWords.CloneRepository, WelcomeWords.FromGitUrl);
        clone.Click += (_, _) => CloneRequested?.Invoke(this, EventArgs.Empty);
        WrapPanel actions = new() { Classes = { StyleClasses.WelcomeActions }, Children = { NewSolutionButton, openSolution, openFolder, openFile, clone } };
        // As many across as fit whole, in rows as even as they go, so no tile is cut off at its edge or left alone in a row.
        actions.SizeChanged += (_, e) =>
        {
            double gap = actions.ItemSpacing;
            int fit = Math.Clamp((int)((e.NewSize.Width + gap) / (ActionWidth + gap)), 1, actions.Children.Count);
            int rows = (actions.Children.Count + fit - 1) / fit;
            int across = (actions.Children.Count + rows - 1) / rows;
            actions.ItemWidth = Math.Floor((e.NewSize.Width - (across - 1) * gap) / across);
        };

        TextBlock recent = new() { Classes = { StyleClasses.WelcomeSection }, [ShownWords.TextProperty] = WelcomeWords.RecentSolutions, VerticalAlignment = VerticalAlignment.Center };
        search = SearchBox.Of(WelcomeWords.SearchRecent);
        search.Classes.Add(StyleClasses.WelcomeSearch);
        RemoveMissingButton = new Button
        {
            Classes = { StyleClasses.Link },
            [ShownWords.ContentProperty] = WelcomeWords.RemoveMissing,
            IsVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Gaps.Wide, 0, 0, 0),
        };
        RemoveMissingButton.Click += (_, _) => RemoveMissingRequested?.Invoke(this, EventArgs.Empty);
        Grid.SetColumn(RemoveMissingButton, 1);
        Grid.SetColumn(search, 2);
        TypedText.Hear(search, Filter);
        Grid bar = new() { Classes = { StyleClasses.WelcomeRecentBar }, ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), Children = { recent, RemoveMissingButton, search } };

        notice = new WrappingWords { IsVisible = false, Margin = new Thickness(Gaps.Tight, 0, Gaps.Tight, Gaps.Wide) };
        notice.Bind(TextBlock.ForegroundProperty, notice.GetResourceObservable(TokenKeys.Warning));
        list = new ListBox
        {
            Classes = { StyleClasses.Tree, StyleClasses.WelcomeList },
        };
        ReusedRows.Use(list, Row);
        ListKeys.Act(list, new ListActs
        {
            Open = OpenChosen,
            Remove = () =>
            {
                if (Selected is { } chosen)
                {
                    RemoveRequested?.Invoke(this, chosen);
                }
            },
        });
        ListKeys.Search(search, list, OpenChosen);
        ListMenus.Attach(list, () => list.SelectedItem is not RecentRow chosen ? [] : RecentMenu.Of(chosen, this,
            () => Chosen?.Invoke(this, chosen), () => RevealRequested?.Invoke(this, chosen), () => RemoveRequested?.Invoke(this, chosen)));
        empty = new EmptyState();
        left = new WrappingWords { IsVisible = false, Margin = new Thickness(0, 0, 0, Gaps.Wide) };
        MovedButton = new Button
        {
            Classes = { StyleClasses.Link },
            [ShownWords.ContentProperty] = WelcomeWords.OpenThere,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, Gaps.Wide),
        };
        MovedButton.Click += (_, _) => MovedRequested?.Invoke(this, EventArgs.Empty);
        left.Bind(TextBlock.ForegroundProperty, left.GetResourceObservable(TokenKeys.Warning));
        offered = new WrappingWords { Classes = { StyleClasses.WelcomeSection }, IsVisible = false, Margin = new Thickness(0, 0, 0, Gaps.Normal) };
        worktrees = new ListBox { Classes = { StyleClasses.Tree, StyleClasses.WelcomeList, StyleClasses.WelcomeWorktrees }, IsVisible = false };
        ReusedRows.Use(worktrees, WorktreeRow);
        ListKeys.Act(worktrees, new ListActs
        {
            Open = () =>
            {
                if (worktrees.SelectedItem is WorktreeRow chosen)
                {
                    WorktreeChosen?.Invoke(this, chosen);
                }
            },
        });

        Page page = new() { Classes = { StyleClasses.WelcomePage } };
        foreach (Control top in (Control[])[hero, left, MovedButton, offered, worktrees, actions, bar, notice])
        {
            DockPanel.SetDock(top, Dock.Top);
            page.Children.Add(top);
        }
        page.Children.Add(new Border { Classes = { StyleClasses.WelcomeRecent }, Child = new Panel { Children = { list, empty } } });
        ScrollViewer scroller = new() { Content = page };
        scroller.SizeChanged += (_, e) => page.View = e.NewSize.Height - page.Margin.Top - page.Margin.Bottom;
        Content = new Panel { Children = { scroller, new ThemeBackdrop(BackgroundPlaces.Welcome) } };
        Filter();
    }

    /// <summary>The page in its scroller: as tall as the view, the recent ones' list filling what the parts above it leave
    /// and scrolling itself, while that is at least the list's least (Shell.axaml's <c>Border.welcomeRecent</c>); on a
    /// shorter view, as tall as its parts with the list at its least, the view scrolling them.</summary>
    private sealed class Page : DockPanel
    {
        private double view;

        /// <summary>The height the page has in its scroller's view.</summary>
        public double View
        {
            get => view;
            set
            {
                if (Math.Abs(value - view) > 0.5)
                {
                    view = value;
                    InvalidateMeasure();
                }
            }
        }

        protected override Type StyleKeyOverride => typeof(DockPanel);

        protected override Size MeasureOverride(Size availableSize)
        {
            // The parts above the list each as tall as it wants (one given less cuts its lines), the list at its least.
            Control[] shown = [.. Children.Where(c => c.IsVisible)];
            double least = 0;
            foreach (Control part in shown.SkipLast(1))
            {
                part.Measure(availableSize.WithHeight(double.PositiveInfinity));
                least += part.DesiredSize.Height;
            }
            least += shown.LastOrDefault() is { } list ? list.MinHeight + list.Margin.Top + list.Margin.Bottom : 0;
            double height = Math.Max(least, View);
            return base.MeasureOverride(availableSize.WithHeight(height)).WithHeight(height);
        }
    }

    /// <summary>The narrowest the hero is with the mark beside its words.</summary>
    private const double NarrowHero = 360;

    /// <summary>The narrowest an action's tile is, its name and hint beside its icon, wrapping where a language's words are
    /// longer, the tiles of a row as tall as its tallest.</summary>
    private const double ActionWidth = 200;

    /// <summary>One of the page's actions: its icon, its name, and in a few words what it opens.</summary>
    private static Button Action(string icon, Words name, Words hint)
    {
        PathIcon glyph = new() { Classes = { StyleClasses.WelcomeActionIcon } };
        glyph.Bind(PathIcon.DataProperty, glyph.GetResourceObservable(icon));
        Border chip = new() { Classes = { StyleClasses.WelcomeActionChip }, Child = glyph, VerticalAlignment = VerticalAlignment.Center };
        TextBlock label = new WrappingWords { Classes = { StyleClasses.WelcomeActionTitle }, [ShownWords.TextProperty] = name };
        TextBlock what = new WrappingWords { Classes = { StyleClasses.WelcomeActionHint }, [ShownWords.TextProperty] = hint };
        DockPanel.SetDock(chip, Dock.Left);
        return new Button
        {
            Classes = { StyleClasses.WelcomeAction },
            Content = new DockPanel { Children = { chip, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, what } } } },
        };
    }

    /// <summary>A click on New Solution.</summary>
    public event EventHandler? NewSolutionRequested;

    /// <summary>A click on Open Solution, for a solution or project.</summary>
    public event EventHandler? OpenSolutionRequested;

    public event EventHandler? OpenFolderRequested;

    /// <summary>A click on Open File, for a file to open in the editor.</summary>
    public event EventHandler? OpenFileRequested;

    public event EventHandler? CloneRequested;

    /// <summary>A recent folder or solution to open, by Enter, a double-click or its menu.</summary>
    public event EventHandler<RecentRow>? Chosen;

    /// <summary>Remove Missing: all marked gone to take off the list.</summary>
    public event EventHandler? RemoveMissingRequested;

    /// <summary>One to take off the list, by its key or its menu.</summary>
    public event EventHandler<RecentRow>? RemoveRequested;

    /// <summary>A recent folder or solution to show in the file manager.</summary>
    public event EventHandler<RecentRow>? RevealRequested;

    /// <summary>One of the worktrees offered (<see cref="Offer"/>), by Enter or a double-click.</summary>
    public event EventHandler<WorktreeRow>? WorktreeChosen;

    /// <summary>Open There: the window's folder gone, where it is now.</summary>
    public event EventHandler? MovedRequested;

    /// <summary>Open There, under what is said of the folder gone, there while its new place is known.</summary>
    public Button MovedButton { get; }

    /// <summary>The New Solution button, for a click on it.</summary>
    public Button NewSolutionButton { get; }

    /// <summary>Remove Missing beside the list's heading, there while any is marked.</summary>
    public Button RemoveMissingButton { get; }

    public string Query
    {
        get => search.Text ?? string.Empty;
        set => search.Text = value;
    }

    /// <summary>The rows listed, after the search.</summary>
    public IReadOnlyList<RecentRow> Rows => list.ItemsSource as IReadOnlyList<RecentRow> ?? [];

    /// <summary>The row Enter opens.</summary>
    public RecentRow? Selected => list.SelectedItem as RecentRow;

    /// <summary>What the list says in its place while it shows no row.</summary>
    public string? Empty => empty.IsVisible ? empty.Text : null;

    /// <summary>The search of the recent ones, greyed while they are not kept.</summary>
    public TextBox Search => search;

    /// <summary>What the screen says of the window's folder gone.</summary>
    public string? Left => left.IsVisible ? left.Text : null;

    /// <summary>What the screen says of the last one opened, when it could not be.</summary>
    public string? Notice => notice.IsVisible ? notice.Text : null;

    /// <summary>A row's place in the list, for a click on it; null when it is not listed.</summary>
    public Control? RowControl(RecentRow row) => Rows.ToList().IndexOf(row) is var at and >= 0 ? list.ContainerFromIndex(at) : null;

    /// <summary>The recent ones, newest first: the one chosen stays chosen if it is still there, else the one now in its
    /// place.</summary>
    public void Show(IReadOnlyList<RecentRow> rows)
    {
        all = rows;
        RemoveMissingButton.IsVisible = rows.Any(row => row.Missing);
        Filter();
    }

    /// <summary>What it says in the list's place while the recent ones are not kept, its search greyed saying so; null while
    /// they are.</summary>
    public Words? Unkept
    {
        get => unkept;
        set
        {
            unkept = value;
            ToolButtons.Grey(search, value is null ? null : WelcomeWords.RecentNotKeptTitle);
        }
    }

    private Words? unkept;

    /// <summary>Says something of the one last opened (it is gone), or nothing.</summary>
    public void Say(Words? text)
    {
        notice[ShownWords.TextProperty] = text;
        notice.IsVisible = text is not null;
    }

    /// <summary>The worktrees offered, in the order shown.</summary>
    public IReadOnlyList<WorktreeRow> Offered => worktrees.ItemsSource as IReadOnlyList<WorktreeRow> ?? [];

    /// <summary>Says that the window's folder is <paramref name="gone"/>, and offers it where it is now where it <paramref
    /// name="moved"/>, and the other worktrees of the repository it was in under <paramref name="heading"/>, the first chosen
    /// but under Open There; what is offered first is given the keys the empty search had. None hides them.</summary>
    public void Offer(Words? gone, bool moved, Words? heading, IReadOnlyList<WorktreeRow> rows)
    {
        MovedButton.IsVisible = moved;
        ShownWords.Set(MovedButton, AutomationProperties.HelpTextProperty, gone);
        left[ShownWords.TextProperty] = gone;
        left.IsVisible = gone is not null;
        offered[ShownWords.TextProperty] = heading;
        ShownWords.Set(worktrees, AutomationProperties.NameProperty, heading);
        offered.IsVisible = worktrees.IsVisible = rows.Count > 0;
        worktrees.ItemsSource = rows;
        worktrees.SelectedIndex = rows.Count > 0 && !moved ? 0 : -1;
        if (!search.IsKeyboardFocusWithin || Query.Length > 0)
        {
            return;
        }
        if (moved)
        {
            FocusSearch();
        }
        else if (rows.Count > 0)
        {
            Dispatcher.UIThread.Post(() => ListKeys.Hold(worktrees), DispatcherPriority.Loaded);
        }
    }

    /// <summary>The keys go to the search as the screen opens, or to Open There while it is offered.</summary>
    public void FocusSearch() => Dispatcher.UIThread.Post(() =>
    {
        if (!MovedButton.IsVisible || !MovedButton.Focus(NavigationMethod.Tab))
        {
            search.Focus();
        }
    }, DispatcherPriority.Loaded);

    private void Filter()
    {
        RecentRow? was = Selected;
        int at = Math.Max(0, list.SelectedIndex);
        bool focused = list.IsKeyboardFocusWithin;
        string[] words = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        List<RecentRow> shown = [.. all.Where(row => words.All(row.Matches))];
        list.ItemsSource = shown;
        int chosen = was is null ? -1 : shown.FindIndex(r => r.Path == was.Path);
        list.SelectedIndex = shown.Count == 0 ? -1 : chosen >= 0 ? chosen : Math.Min(at, shown.Count - 1);
        empty.Say(all.Count == 0 ? Unkept ?? WelcomeWords.NoRecent : SharedWords.NothingMatches);
        empty.IsVisible = shown.Count == 0;
        if (focused && list.SelectedIndex >= 0)
        {
            // The rows are made anew, so the focus goes back to the one chosen.
            Dispatcher.UIThread.Post(() => ListKeys.Hold(list), DispatcherPriority.Loaded);
        }
    }

    private void OpenChosen()
    {
        if (Selected is { } chosen)
        {
            Chosen?.Invoke(this, chosen);
        }
    }

    /// <summary>A recent solution's row, its kind at its end, Missing for one no longer on disk.</summary>
    private static Control Row() => Row<RecentRow>(row => (row.Initials, row.Title, row.Shown, Kind(row.Path), row.Missing));

    /// <summary>A worktree's row: what it has checked out over where it is, its main one or one another window shows said at
    /// its end.</summary>
    private static Control WorktreeRow() => Row<WorktreeRow>(row => (MainWindow.Initials(row.Worktree.Name), row.Label, RecentRow.Home(row.Worktree.Folder),
        row.Elsewhere ? VcsWords.OpenInAnotherWindow : row.Worktree.IsMain ? WelcomeWords.MainWorktree : WelcomeWords.Worktree, false));

    /// <summary>A row of the page's lists: its initials' badge, its name over where it is, its kind, and Missing for one no
    /// longer on disk, its name and badge muted.</summary>
    private static Control Row<T>(Func<T, (string Initials, Words Name, string Where, Words Kind, bool Missing)> read)
        where T : class
    {
        Border badge = Tags.Initials(out TextBlock letters);
        TextBlock name = new() { Classes = { StyleClasses.WelcomeRowName }, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock where = new() { Classes = { StyleClasses.Muted, StyleClasses.WelcomeRowPath }, TextTrimming = PathTrimming.LastNames };
        // Its kind and Missing stay whole at its end, as tags do, its name and where it is giving way.
        Border kind = Tags.Of(null, TokenKeys.Text, TokenKeys.Hover);
        kind.Margin = new Thickness(Gaps.Wide, 0, Gaps.Tight, 0);
        TextBlock gone = ListRow.DetailText();
        ShownWords.Set(gone, TextBlock.TextProperty, WelcomeWords.Missing);
        gone.Bind(TextBlock.ForegroundProperty, gone.GetResourceObservable(TokenKeys.Warning));
        ShrinkingRow.SetAtEnd(kind, true);
        ShrinkingRow.SetKeepsWidth(kind, true);
        ShrinkingRow.SetKeepsWidth(gone, true);
        StackPanel named = new() { VerticalAlignment = VerticalAlignment.Center, Spacing = Gaps.Hair, Children = { name, where } };
        ShrinkingRow line = new() { Classes = { StyleClasses.WelcomeRow }, Children = { badge, named, kind, gone } };
        return line.Showing<T>(shown =>
        {
            (string initials, Words said, string at, Words sort, bool missing) = read(shown);
            letters.Text = initials;
            badge.Classes.Set(StyleClasses.Missing, missing);
            ShownWords.Set(name, TextBlock.TextProperty, said);
            name.Classes.Set(StyleClasses.Muted, missing);
            where.Text = at;
            gone.IsVisible = missing;
            ShownWords.Set(Tags.WordsOf(kind), TextBlock.TextProperty, sort);
        });
    }

    /// <summary>What a recent path opens as: a solution file, a solution filter, a project opened alone, or a folder.</summary>
    private static Words Kind(string path) =>
        SolutionFilter.Is(path) ? WelcomeWords.SolutionFilter : WorkspaceModel.IsSolution(path) ? WelcomeWords.Solution : WorkspaceModel.IsProject(path) ? WelcomeWords.Project : WelcomeWords.Folder;
}
