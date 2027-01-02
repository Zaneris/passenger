using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.Explorer;
using Passenger.App.MSBuild;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

/// <summary>A package as the NuGet window lists it: what the feeds say of it, the feeds that have it, the versions
/// the solution's projects have of it (by project, each framework's), those they get only through another package or
/// project, the known vulnerabilities of those versions, and whether their owner deprecated one.</summary>
public sealed record PackageRow(string Id, string Version, string Description, string Authors, long Downloads,
    IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>> Installed)
{
    public bool IsInstalled => Installed.Count > 0;

    /// <summary>The versions in force in the projects, each once.</summary>
    public IEnumerable<string> InstalledVersions => Installed.Values.SelectMany(v => v).Select(v => v.Version).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>By project, the versions a project gets through the packages and projects it references, as its restore
    /// resolved them, in each of its frameworks that references none of it.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>> Transitive { get; init; } = new Dictionary<string, IReadOnlyList<TransitiveUse>>();

    /// <summary>By project referencing none of it, the central version that alone moves it there, as the project pins what it
    /// gets only through others.</summary>
    public IReadOnlyDictionary<string, CentralPlace> Pinned { get; init; } = new Dictionary<string, CentralPlace>();

    /// <summary>Where a central version of it stands that no project references nor is pinned to, a file each.</summary>
    public IReadOnlyList<CentralPlace> Unreferenced { get; init; } = [];

    /// <summary>Whether a central version is all there is of it: no project gets it.</summary>
    public bool IsUnused => !IsInstalled && Transitive.Count == 0 && Unreferenced.Count > 0;

    /// <summary>What moves it, each apart: every project's references, and each central version that moves it alone.</summary>
    public IEnumerable<IReadOnlyList<InstalledVersion>> Movable =>
        Installed.Values.Concat(Pinned.Values.Concat(Unreferenced).Select(p => (IReadOnlyList<InstalledVersion>)[p.At]));

    /// <summary>Every version there is of it: what moves it (<see cref="Movable"/>), and what projects get through others.</summary>
    public IEnumerable<InstalledVersion> Had =>
        Movable.SelectMany(at => at).Concat(Transitive.Values.SelectMany(u => u).Select(u => new InstalledVersion(u.Framework, u.Version)));

    /// <summary>The versions of it known with no feed asked, newest first: those there are of it, or, found by a search, the
    /// feed's own.</summary>
    public IReadOnlyList<string> Known => Feeds.Count == 0 && Had.Any()
        ? [.. Had.Select(v => v.Shown).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(v => v, VersionOrder.Instance)]
        : Version.Length > 0 ? [Version] : [];

    /// <summary>Whether projects get it only through others, none referencing it.</summary>
    public bool IsTransitive => !IsInstalled && Transitive.Count > 0;

    /// <summary>Every version a project has, referenced or brought in, each once: those the audit is asked of.</summary>
    public IEnumerable<string> AuditedVersions => InstalledVersions.Concat(Transitive.Values.SelectMany(v => v).Select(v => v.Version)).Distinct(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> Feeds { get; init; } = [];

    /// <summary>The advisories that affect a version a project has, the gravest first.</summary>
    public IReadOnlyList<Advisory> Advisories { get; init; } = [];

    public bool IsVulnerable => Advisories.Count > 0;

    /// <summary>The newest version a project has that its owner deprecated, with what they say of it; null where none is,
    /// or none is known yet.</summary>
    public (string Version, Deprecation Said)? Deprecated { get; init; }

    public bool IsDeprecated => Deprecated is not null;

    /// <summary>That it doesn't say it works as a project having it is to be published, with native AOT or trimmed; null
    /// where it says so, or no project is.</summary>
    public UnstatedPackage? Unstated { get; init; }

    /// <summary>The Updates tab's newest version for the projects: the newest any project's references take.</summary>
    public string? UpdateVersion { get; init; }

    /// <summary>By project, the version the Updates tab moves its references to: the newest they all take, where it raises
    /// one of them.</summary>
    public IReadOnlyDictionary<string, string> Moves { get; init; } = new Dictionary<string, string>();

    /// <summary>The versions of it that are a framework's own, where its file gives it more than one: each stands on a line of
    /// its own under it, and moves by itself.</summary>
    public IReadOnlyList<FrameworkVersion> Own { get; init; } = [];

    /// <summary>Why the Updates tab offers a newer version to none of the projects: one published too recently for the
    /// feeds' minimum publish age, or one their ranges or floating versions keep out; null where nothing is held back.</summary>
    public Words? HeldBack { get; init; }

    /// <summary>The versions too new to be chosen for the person (<see cref="FeedVersions.TooNew"/>), each with why.</summary>
    public IReadOnlyDictionary<string, Words> TooNew { get; init; } = new Dictionary<string, Words>();

    /// <summary>By project, what fixes a vulnerable version it gets only through others, the Updates tab's: a reference at
    /// the fixed version in the frameworks that get one.</summary>
    public IReadOnlyDictionary<string, TransitiveFix> Fixes { get; init; } = new Dictionary<string, TransitiveFix>();

    /// <summary>The vulnerable packages a package the projects reference brings in, with what fixes each; none until the
    /// audit is known. A fix of one is no newer version of this package.</summary>
    public IReadOnlyList<BroughtVulnerability> Brings { get; init; } = [];

    /// <summary>Whether its row carries the vulnerability mark: vulnerable itself, or bringing a vulnerable package in.</summary>
    public bool IsMarkedVulnerable => IsVulnerable || Brings.Count > 0;

    /// <summary>The version the Updates tab moves it to: its references' newest, else the newest of its fixes.</summary>
    public string? MovesTo => UpdateVersion ?? Fixes.Values.Select(f => f.Version).Max(VersionOrder.Instance);

    public IReadOnlyList<string> AvailableVersions { get; init; } = [];

    /// <summary>Whether a project's version of it is said by nothing (a floating version not restored, none given), which
    /// its line says beside the versions known (<see cref="Version"/>, which holds only those).</summary>
    public bool VersionUnknown { get; init; }

    /// <summary>What stands between two versions in <see cref="Version"/>.</summary>
    public const string Between = ", ";

    /// <summary>Whether its line says more than one version, its projects not all at the same.</summary>
    public bool SaysSeveral => Version.Contains(Between, StringComparison.Ordinal) || (VersionUnknown && Version.Length > 0);

    /// <summary>Its versions as its line says them: those known, and that a project's is unknown where one is.</summary>
    public Words VersionsSaid => !VersionUnknown ? Words.Verbatim(Version)
        : Version.Length > 0 ? Clauses.Beside(Words.Verbatim(Version), ToolWindowWords.UnknownVersion) : ToolWindowWords.UnknownVersion;
}

/// <summary>The NuGet window, its Packages and Sources tabs in its header. Packages: the projects' packages with nothing
/// typed, else what the feed chosen beside the query finds; the chosen package's versions and a row per project to Install,
/// Update or Remove it through the .NET command line, whose restore uses those feeds and their credentials. A version with
/// a known vulnerability (the audit's VulnerabilityInfo, as restore reads it), a project's or the one chosen to put in, is
/// marked with its advisories, and Update offers the least version that fixes it; one its owner deprecated (the feed's
/// registration, read while the window is shown) with why and what to use instead. Sources: the files and their feeds
/// (<see cref="NuGetSourcesView"/>). A view over the folder's <see cref="FolderPackages"/>, its session's.</summary>
public sealed partial class NuGetView : DockPanel, IPackageWindow
{
    private readonly ToolTabs.Strip<string> tabs = new();

    /// <summary>Its tabs' names, Packages, Updates and Sources, in their order.</summary>
    public static IReadOnlyList<Words> TabNames { get; } = [ToolWindowWords.PackagesTab, ToolWindowWords.UpdatesTab, ToolWindowWords.SourcesTab];
    private readonly ContentControl body = new();
    private readonly DockPanel packages = new();
    private readonly TextBox search;
    private readonly ComboBox chooser;
    private readonly CheckBox prerelease;
    private readonly ListBox list;
    private readonly StackPanel details;

    /// <summary>The packages' own icons. The rows and the details draw each icon when it arrives.</summary>
    private readonly PackageIcons icons;

    /// <summary>The details icon of the chosen package. It is created with the details.</summary>
    private PackageIcon? chosenIcon;

    /// <summary>The tag beside the version chosen for a known vulnerability of that version alone, as a project's own is
    /// marked on its line; both are said in full under the projects.</summary>
    private Border? vulnerableMark;

    /// <summary>The tag beside the version chosen where its owner deprecated it.</summary>
    private Border? deprecatedMark;

    /// <summary>What the list says while it has no rows: none installed, none found, none left by the filters.</summary>
    private readonly EmptyState listEmpty = new() { IsVisible = false };

    /// <summary>Whether the search listed was answered by none of the feeds it asked, each failing.</summary>
    private bool noneAnswered;
    private readonly TextBox log;

    /// <summary>The log's row under the details: a third of the pane at most, the rest scrolled, and nothing while it is hidden.</summary>
    private readonly RowDefinition logRow = new(0, GridUnitType.Pixel) { MaxHeight = 90 };

    /// <summary>Show Log, or Hide Log while it shows, beside the status; there once a change's command said something.</summary>
    private readonly Button logShows;

    /// <summary>Whether the person has the log shown, which keeps it so as the next change begins.</summary>
    private bool logAsked;
    private readonly PackageBar bar;
    private readonly PackageKeys keys;
    private readonly TextBlock status;
    private readonly Debounce typing;
    private CancellationTokenSource? asking;
    private CancellationTokenSource? showing;

    /// <summary>The chosen package's Update in All Projects, beside its versions; null while none is chosen.</summary>
    private Button? everywhere;
    private IReadOnlyList<PackageRow> rows = [];
    private IReadOnlyList<string> versions = [];
    private FolderPackages model;
    private bool choosing;

    /// <summary>The version the person picked in the details of the package chosen, kept while that package stays chosen,
    /// so its details made again as the list is (a refresh, the sources read again, an evaluation) keep it chosen.</summary>
    private (string Id, string Version)? picked;

    /// <summary>What the list says of itself (what was found, why a feed did not answer) and its tip, shown in the status
    /// unless a change's words hold it.</summary>
    private (Words? Said, Words? Tip) listed = (null, null);

    /// <summary>The projects whose packages the list goes without, over it (<see cref="ProjectLeftOut.Without"/>).</summary>
    private readonly TextBlock without = MutedText.Summary();

    /// <summary>What a package change came to, or that one is under way: held in the status over the list's words until
    /// the person next asks for a list or another change begins.</summary>
    private Words? outcome;

    /// <param name="folder">The folder's packages, which the window lists and changes.</param>
    public NuGetView(FolderPackages folder)
    {
        tabs.Add(PackagesTab, TabNames[0]);
        tabs.Add(UpdatesTab, TabNames[1]);
        tabs.Add(SourcesTab, TabNames[2]);
        tabs.Chosen += (_, tab) =>
        {
            switch (tab)
            {
                case SourcesTab:
                    ShowSources();
                    break;
                case UpdatesTab:
                    ShowUpdates();
                    break;
                default:
                    ShowPackages();
                    break;
            }
        };
        model = folder;
        search = SearchBox.Searching(ToolWindowWords.SearchPackages);
        bar = new PackageBar(this, ToolWindowWords.FeedsSearched, ToolWindowWords.FeedsSearchedTip, (AppActions.NuGetRefresh, ActionTitles.NuGetRefresh), AppActions.NuGetUpdateAll);
        (chooser, prerelease, status, updateAll) = (bar.Chooser, bar.Prerelease, bar.Status, bar.UpdateAll);
        Button refresh = bar.Refresh;
        updateSelected = new Button { [ShownWords.ContentProperty] = ToolWindowWords.UpdateSelectedPackages, Focusable = false, IsVisible = false, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        updateSelected.Click += (_, _) => ActionRequested?.Invoke(this, AppActions.NuGetUpdateSelected);
        logShows = new Button { Name = "ShowLog", Classes = { StyleClasses.Link }, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        logShows.Click += (_, _) => ShowLog(logAsked = !log!.IsVisible);
        typing = bar.Typing(search, SearchAsync);
        filters = new FilterMenu(ToolWindowWords.SortFilterPackages, FilterItems);
        (projectSearch, projectFilters, projectsHeader) = MakeProjectsHeader();
        // Inside the search, so the bar's parts keep their room at the window's least width.
        filters.Inside(search);
        // The link stays beside the words it is of as the bar wraps.
        removeUnreferenced = new Button { [ShownWords.ContentProperty] = ActionTitles.NuGetRemoveUnreferenced, Focusable = false, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        removeUnreferenced.Click += (_, _) => ActionRequested?.Invoke(this, AppActions.NuGetRemoveUnreferenced);
        ShrinkingRow says = new() { Children = { status, removeUnreferenced, logShows } };
        ShrinkingRow.SetKeepsWidth(removeUnreferenced, true);
        ShrinkingRow.SetKeepsWidth(logShows, true);
        Border top = ToolBars.Top(ToolBars.Flow(search, chooser, prerelease, refresh, updateAll, updateSelected, says));

        icons = new PackageIcons(() => Feed, () => model.Root);
        icons.Landed += OnLanded;
        chooser.SelectionChanged += (_, _) => KeptChosen();
        prerelease.IsCheckedChanged += (_, _) => KeptChosen();
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
        };
        keys = new PackageKeys(this, list);
        updateAll.Click += (_, _) => keys.Pressed();
        updateSelected.Click += (_, _) => keys.Pressed();
        ReusedRows.Use(list, Row);
        ListKeys.Act(list, new ListActs { Copied = row => (row as PackageRow)?.Id });
        ListFilter.Over(search, list);
        list.SelectionChanged += (_, _) =>
        {
            EnableActions();
            IdeErrors.Observe(ShowAsync());
        };
        ListMenus.Attach(list, RowMenu);
        details = new StackPanel { Spacing = Gaps.Normal, Margin = new Thickness(ListRow.TextStart, Gaps.Wide) };
        log = new TextBox
        {
            [ShownWords.NameProperty] = ToolWindowWords.PackageOutput,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StyleClasses.Code },
            BorderThickness = Hairlines.Above,
            Background = Brushes.Transparent,
            IsVisible = false,
            [Grid.RowProperty] = 1,
        };
        log.Bind(TextBox.BorderBrushProperty, log.GetResourceObservable(TokenKeys.Divider));
        ShowLog(false);
        Grid right = new() { RowDefinitions = { new RowDefinition(2, GridUnitType.Star), logRow }, Children = { new ScrollViewer { Content = details }, log } };
        packages.Children.Add(top);
        packages.Children.Add(new PaneSplit(new DockPanel { Children = { without, new Panel { Children = { list, listEmpty } } } }, right, "2*,1,3*"));

        Sources = new NuGetSourcesView(this);
        Children.Add(body);
        ShowPackages();
        Follow(model);
        AttachedToVisualTree += (_, _) =>
        {
            IdeErrors.Observe(Shown());
            Dispatcher.UIThread.Post(() => search.Focus(), DispatcherPriority.Loaded);
        };
    }

    /// <summary>The folder's packages the window shows, its session's.</summary>
    public FolderPackages Packages => model;

    bool IPackageWindow.Choosing => choosing;

    void IPackageWindow.LetGo() => Hold(null);

    void IPackageWindow.Request(string action) => ActionRequested?.Invoke(this, action);

    /// <summary>Shows another folder's packages from now on, its session's in place of the last's: the last folder's rows
    /// and words cleared at once, and its own listed while the window is shown (again as its projects are evaluated), else
    /// as it is next shown; its sources read if the last folder's had been, so the feeds offered are its own.</summary>
    public void Bind(FolderPackages next)
    {
        if (next == model)
        {
            return;
        }
        bool read = model.Sources != PackageSourceSet.None;
        model.Line -= OnLine;
        model.SourcesChanged -= OnSourcesChanged;
        model.ChangeBegun -= OnChangeBegun;
        model.Changed -= OnChanged;
        model = next;
        // A project of the last folder's narrows nothing of this one's, nor a version picked there.
        usedBy = null;
        picked = null;
        filters.Narrowed = IsNarrowed;
        updateRows = [];
        icons.Forget();
        // What the last folder's changes said is not this one's.
        log.Text = null;
        ShowLog(logAsked = false);
        asking?.Cancel();
        List([], null);
        Tell(null);
        Hold(null);
        Follow(next);
        if (IsShown)
        {
            IdeErrors.Observe(Shown());
        }
        else if (next.Sources == PackageSourceSet.None && read)
        {
            IdeErrors.Observe(ReloadSourcesAsync(list: false));
        }
    }

    /// <summary>Whether the window is shown, so a list it reads is seen.</summary>
    public bool IsShown => TopLevel.GetTopLevel(this) is not null;

    /// <summary>Hears what the folder's packages say, and offers their feeds when they are read already.</summary>
    private void Follow(FolderPackages packages)
    {
        packages.Line += OnLine;
        packages.SourcesChanged += OnSourcesChanged;
        packages.ChangeBegun += OnChangeBegun;
        packages.Changed += OnChanged;
        if (packages.Sources != PackageSourceSet.None)
        {
            OnSourcesChanged(packages, EventArgs.Empty);
        }
    }

    private void OnLine(object? sender, Words line)
    {
        string apart = log.Text is { Length: > 0 } ? "\n" : string.Empty;
        log.Text = $"{log.Text}{apart}{line.Shown}";
        log.CaretIndex = log.Text.Length;
        logShows.IsVisible = true;
    }

    /// <summary>Shows what the changes' commands said under the details, its end in sight, or hides it.</summary>
    private void ShowLog(bool shown)
    {
        log.IsVisible = shown;
        logRow.Height = shown ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        logShows.IsVisible = log.Text is { Length: > 0 };
        ShownWords.Set(logShows, ContentControl.ContentProperty, shown ? ToolWindowWords.HidePackageLog : ToolWindowWords.ShowPackageLog);
        if (shown)
        {
            UpdateLayout();
            log.CaretIndex = log.Text?.Length ?? 0;
        }
    }

    /// <summary>A package change begun, whoever asked for it: said, and the projects' actions disabled until it ends.</summary>
    private void OnChangeBegun(object? sender, Words stage)
    {
        Hold(ToolWindowWords.PackageWorking);
        EnableActions();
        // A failure's log goes with its words, one the person has shown stays.
        ShowLog(logAsked);
    }

    /// <summary>A package change ended, whoever asked for it: said, with the log where it failed or left projects unrestored,
    /// and the list read again under its words; one refused changed nothing.</summary>
    private void OnChanged(object? sender, PackageOutcome ended)
    {
        EnableActions();
        if (ended is { Refused: null, Done: false } or { Unrestored: not null })
        {
            ShowLog(true);
        }
        if (updatingMany)
        {
            return;
        }
        if (ended.Refused is { } why)
        {
            Hold(why);
            return;
        }
        Hold(ended.Done ? ended.Unrestored ?? ended.Along ?? ToolWindowWords.PackageDone : ended.Left is { } left ? ToolWindowWords.PackageChangeFailedLeft(left) : ToolWindowWords.PackageChangeFailed);
        IdeErrors.Observe(RefreshAsync());
    }

    /// <summary>A change's words held in the status over the list's, or, with null, the list's own shown again.</summary>
    private void Hold(Words? words)
    {
        outcome = words;
        ShowStatus();
    }

    /// <summary>The list's words, shown in the status unless a change's are held there.</summary>
    private void Tell(Words? words, Words? tip = null)
    {
        listed = (words, tip);
        ShowStatus();
    }

    /// <summary>The status: a change's words while held, whole on hover (a narrow window cuts them) with the list's after
    /// them, else the list's.</summary>
    private void ShowStatus()
    {
        Words? words = listed.Said is { } said && NarrowedWords() is { } narrowed ? Clauses.Then(said, narrowed) : listed.Said ?? NarrowedWords();
        ShownWords.Set(status, TextBlock.TextProperty, outcome ?? words);
        removeUnreferenced.IsVisible = !showsUpdates && UnreferencedIn.Count > 0;
        ToolButtons.Grey(removeUnreferenced, RemoveUnreferencedWhyNot);
        ShownWords.Set(status, ToolTip.TipProperty, outcome is null ? listed.Tip : words is null ? outcome : Clauses.Below(outcome, words));
    }

    /// <summary>The projects' Install, Update, Downgrade and Remove, each greyed while it can't act, its tip saying why
    /// (<see cref="WhyNot"/>), and the bar's updates where they do more than those (<see cref="ShowUpdateButtons"/>).</summary>
    private void EnableActions()
    {
        ShowUpdateButtons();
        ToolButtons.Grey(updateAll, UpdateAllWhyNot, ToolWindowWords.UpdateAllTip(ToUpdate.Count));
        ToolButtons.Grey(updateSelected, UpdateSelectedWhyNot, SelectedTip());
        ToolButtons.Grey(removeUnreferenced, RemoveUnreferencedWhyNot);
        foreach ((Button button, bool putsIn, Words? tip, Words? never) in lineActions)
        {
            ToolButtons.Grey(button, never ?? WhyNot(putsIn), tip);
        }
        if (everywhere is { } moves && Selected is { } row)
        {
            ShowEverywhere(moves, row);
        }
    }

    /// <summary>A package row's own menu: in the Updates tab, Update Selected; in the Packages tab, Update in All Projects
    /// on one some project references or is pinned to.</summary>
    private IReadOnlyList<Control> RowMenu() =>
        showsUpdates ? ChosenUpdates.Count > 0 ? [ListMenus.Item(ToolWindowWords.UpdateSelectedPackages, () => ActionRequested?.Invoke(this, AppActions.NuGetUpdateSelected), UpdateSelectedWhyNot)] : []
        : Selected is { } row && (row.IsInstalled || row.Pinned.Count > 0) ? [ListMenus.Item(ToolWindowWords.UpdateInAllProjects, () => ActionRequested?.Invoke(this, AppActions.NuGetUpdateEverywhere), UpdateEverywhereWhyNot)]
        : [];

    /// <summary>Why a project's action can't run: another package change under way, or, for one that puts the chosen version
    /// in, the audit's feeds not having said yet whether it is vulnerable; null where it can.</summary>
    private Words? WhyNot(bool putsIn) => model.IsBusy ? Refusals.PackageChangeUnderWay : putsIn && model.IsAuditing ? Refusals.VulnerabilitiesUnread : null;

    /// <summary>The chosen package's line per project, among its details; null while none is chosen.</summary>
    private PackageProjects? ProjectsPanel => details.Children.OfType<PackageProjects>().FirstOrDefault();

    /// <summary>The chosen package's line per project, its header aside.</summary>
    private IEnumerable<Panel> ProjectLines => ProjectsPanel?.Children.OfType<PackageProjectLine>() ?? [];

    /// <summary>One of the window's actions asked for by its button.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>An advisory's link clicked, for the browser.</summary>
    public event EventHandler<Uri>? LinkClicked;

    private const string PackagesTab = "Packages";

    private const string UpdatesTab = "Updates";

    private const string SourcesTab = "Sources";

    /// <summary>The Packages, Updates and Sources tabs, for the tool window's header.</summary>
    public Control Tabs => tabs;

    /// <summary>The Sources tab: the nuget.config files in effect and their feeds.</summary>
    public NuGetSourcesView Sources { get; }

    /// <summary>Whether the Sources tab is the one shown.</summary>
    public bool ShowsSources => body.Content == Sources;

    /// <summary>The folder's package sources as last read.</summary>
    public PackageSourceSet PackageSources => model.Sources;

    /// <summary>The feed or prereleases chosen by the person are the folder's to keep.</summary>
    private void KeptChosen()
    {
        if (!choosing)
        {
            feedKept = null;
            KeptChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>What the feed chooser offers: All Feeds, then each enabled feed by name.</summary>
    public IReadOnlyList<string> FeedChoices => [.. chooser.Items.OfType<ComboBoxItem>().Select(c => c.Tag).OfType<string>()];

    /// <summary>The chooser's choice: All Feeds or a feed's name.</summary>
    public string ChosenFeed
    {
        get => (chooser.SelectedItem as ComboBoxItem)?.Tag as string ?? FeedSet.All;
        set => chooser.SelectedItem = FeedChoiceOf(value) ?? throw new ArgumentException($"The NuGet window has no feed {value}; it offers {string.Join(", ", FeedChoices)}");
    }

    /// <summary>The chooser's choice of a feed by its name, or of All Feeds; null where it offers none of that name.</summary>
    private ComboBoxItem? FeedChoiceOf(string name) =>
        chooser.Items.OfType<ComboBoxItem>().FirstOrDefault(c => c.Tag is string feed && feed.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A feed as the window says it, by its name: All Feeds in the person's language, any other as it is named.</summary>
    private static Words FeedShown(string name) => name == FeedSet.All ? ToolWindowWords.AllFeeds : Words.Verbatim(name);

    /// <summary>Where packages are searched: the chooser's feeds, unless one is set (the folder's packages' own).</summary>
    public IPackageFeed Feed
    {
        get => model.Given ?? model.Chosen(ChosenFeed);
        set => model.Given = value;
    }

    /// <summary>The packages listed, as the filters leave them.</summary>
    public IReadOnlyList<PackageRow> Rows => rows;

    /// <summary>The list the packages are chosen in.</summary>
    public ListBox PackageList => list;

    /// <summary>What the list says while it has no rows, or null while it has some.</summary>
    public string? ListSays => listEmpty.IsVisible ? listEmpty.Text : null;

    public PackageRow? Selected => list.SelectedItem as PackageRow;

    /// <summary>The versions offered for the chosen package, newest first.</summary>
    public IReadOnlyList<string> Versions => versions;

    /// <summary>The version the Install and Update buttons put in.</summary>
    public string? ChosenVersion { get; set; }

    public string Query
    {
        get => search.Text ?? string.Empty;
        set => search.Text = value;
    }

    /// <summary>What the status beside the search says: what the last package change came to, else what was found, or why
    /// a feed did not answer.</summary>
    public string Status => status.Text ?? string.Empty;

    public string Log => log.Text ?? string.Empty;

    public bool IsBusy => model.IsBusy;

    public void ShowPackages()
    {
        bool wasUpdates = showsUpdates || body.Content == Sources;
        if (showsUpdates)
        {
            picked = null;
        }
        showsUpdates = false;
        list.ClearValue(ItemsControl.ItemsPanelProperty);
        ShowUpdateButtons();
        list.SelectionMode = SelectionMode.Single;
        Show(packages);
        if (wasUpdates)
        {
            asking?.Cancel();
            Hold(null);
            IdeErrors.Observe(RefreshAsync());
        }
    }

    /// <summary>The Sources tab, its files read again; the package list stays as it was until a feed changes.</summary>
    public void ShowSources()
    {
        showsUpdates = false;
        list.ClearValue(ItemsControl.ItemsPanelProperty);
        asking?.Cancel();
        ShowUpdateButtons();
        list.SelectionMode = SelectionMode.Single;
        Show(Sources);
        IdeErrors.Observe(ReloadSourcesAsync(list: false));
    }

    /// <summary>Reads the folder's nuget.config files again (after one changed, here or on disk), keeping the feed chosen
    /// while it is still enabled, and lists again.</summary>
    public async Task ReloadSourcesAsync(bool list = true)
    {
        // Held to the list shown next, so a screenshot waits for it rather than for the sources alone.
        using IDisposable held = BackgroundWork.Scope();
        // Sources read with no folder open are never current, so listing then would read them again without end.
        if (await model.ReloadSourcesAsync() && list && model.IsCurrent)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Refresh, as the person asks for it: the last change's words give way to the list's, every feed tries again
    /// the credentials it refused (<see cref="FeedSignIns"/>), and the sources are read again and listed.</summary>
    public Task RefreshAskedAsync()
    {
        Hold(null);
        FeedSignIns.Forget();
        return ReloadSourcesAsync();
    }

    /// <summary>Lists again: the installed packages with nothing typed, else the chosen feeds' search.</summary>
    public async Task RefreshAsync()
    {
        asking?.Cancel();
        CancellationTokenSource cancel = asking = new();
        string? chosen = Selected?.Id;
        icons.Listed();
        // The feed's answer is the list shown next, so a screenshot waits for it rather than for "Searching".
        using IDisposable held = BackgroundWork.Scope();
        if (!model.IsCurrent && model.Given is null)
        {
            await ReloadSourcesAsync();
            return;
        }
        if (updatingMany)
        {
            return;
        }
        if (showsUpdates)
        {
            await CheckUpdatesAsync(cancel, chosen);
            return;
        }
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed = await model.InstalledAsync();
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive = await model.TransitiveAsync();
        CentralStandings central = await model.CentralAsync(installed, transitive);
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        IPackageFeed feed = Feed;
        try
        {
            IReadOnlyList<PackageRow> found;
            bool unanswered = false;
            if (Query.Trim().Length == 0)
            {
                IEnumerable<PackageRow> referenced = installed.Select(p => UpdateRow(p.Key, p.Value, [.. Movable(p.Key, p.Value, central).Values.SelectMany(v => v)])
                    with { Own = FrameworkVersions.Of(model.Projects, p.Key) });
                // A package some project references is listed as referenced, however the others get it.
                IEnumerable<PackageRow> brought = kinds == PackageKinds.Referenced ? []
                    : transitive.Where(p => !installed.ContainsKey(p.Key) && !central.Pinned.ContainsKey(p.Key) && !central.Unreferenced.ContainsKey(p.Key))
                    .Select(p => new PackageRow(p.Key, string.Join(PackageRow.Between, p.Value.Values.SelectMany(v => v).Select(v => v.Version).Distinct(StringComparer.OrdinalIgnoreCase)),
                        string.Empty, string.Empty, 0, new Dictionary<string, IReadOnlyList<InstalledVersion>>()));
                found = [.. referenced.Concat(CentralRows(central, installed)).Concat(brought).OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase).Select(r => Standing(Brought(r, transitive), central))];
            }
            else
            {
                Tell(ToolWindowWords.SearchingFeed(FeedShown(feed.Name)));
                FeedSearch answer = feed is FeedSet set
                    ? await set.SearchEachAsync(Query.Trim(), Previews, cancel.Token)
                    : new FeedSearch(await feed.SearchAsync(Query.Trim(), Previews, cancel.Token), [], 0);
                found = [.. answer.Packages.Select(h => Standing(Brought(new PackageRow(h.Id, h.Version, h.Description, h.Authors, h.Downloads,
                    installed.TryGetValue(h.Id, out Dictionary<string, IReadOnlyList<InstalledVersion>>? have) ? have : new Dictionary<string, IReadOnlyList<InstalledVersion>>())
                { Feeds = h.Feeds, HeldBack = h.HeldBack, Own = FrameworkVersions.Of(model.Projects, h.Id) }, transitive), central))];
                unanswered = answer.Packages.Count == 0 && answer.Failed.Count > 0 && (feed is not FeedSet asked || answer.Failed.Count >= asked.Feeds.Count);
                Tell(Said(answer, feed), answer.Failed.Count > 0 ? answer.Failed.Select(f => ToolWindowWords.FeedProblem(Words.Verbatim(f.Feed), f.Problem)).Aggregate(Clauses.Below) : null);
            }
            if (cancel.IsCancellationRequested)
            {
                return;
            }
            Task<VulnerabilityData>? auditing = found.Any(r => r.IsInstalled || r.IsTransitive) ? model.Audit() : null;
            VulnerabilityData? audited = auditing is { IsCompletedSuccessfully: true } ? auditing.Result : null;
            // Listed before a feed is asked: what the audit knows a referenced package brings in, its fixes once the feeds say.
            found = Marked(audited is not null && Query.Trim().Length == 0
                ? WithBrought(found, installed, transitive, audited, new Dictionary<string, OfferedVersions>()) : found, audited ?? VulnerabilityData.None);
            if (Query.Trim().Length == 0)
            {
                Tell(Counted(found, audited));
            }
            noneAnswered = unanswered;
            List(found, chosen);
            Task deprecating = DeprecatedAsync(found, cancel);
            if (auditing is not null && (!auditing.IsCompleted || found.Any(r => r.Brings.Count > 0)))
            {
                await MarkAsync(auditing, installed, transitive, cancel);
            }
            await deprecating;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // A newer search took its place.
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            if (!cancel.IsCancellationRequested)
            {
                Tell(ToolWindowWords.FeedNotAnswered(FeedShown(feed.Name), RefusedException.Of(failed)));
            }
        }
    }

    /// <summary>What the list says while it shows no row, as its rows, its tab, the Updates tab's check and the search now
    /// stand: none left by the filters, none an update or found, every feed failing, or none installed, or none known as the
    /// folder is not trusted (said again as its trust changes).</summary>
    public void SayEmpty()
    {
        Words none = model.Unread() ?? ToolWindowWords.NoPackagesInstalled;
        listEmpty.Say(all.Count > 0 ? ToolWindowWords.NoPackagesMatchFilters
            : showsUpdates ? (checkingUpdates ? ToolWindowWords.CheckingForUpdates : updateRows.Count > 0 ? ToolWindowWords.NoUpdateMatches
                : updatesChecked.Packages == 0 ? none : updatesChecked.Incomplete ? ToolWindowWords.NoUpdatesFound : ToolWindowWords.EveryPackageUpToDate)
            : Query.Trim().Length > 0 ? noneAnswered ? ToolWindowWords.NoFeedAnswered : ToolWindowWords.NoPackageMatches
            : none);
        listEmpty.IsVisible = rows.Count == 0;
    }

    /// <summary>Shows rows as the filters leave them, the package chosen before chosen again, else the first.</summary>
    private void List(IReadOnlyList<PackageRow> listed, string? chosen)
    {
        all = listed;
        rows = Filtered(listed);
        IReadOnlyList<ProjectLeftOut> left = model.LeftOut();
        MutedText.Say(without, ProjectLeftOut.Without(left));
        ShownWords.Set(without, ToolTip.TipProperty, ProjectLeftOut.Failures(left));
        if (wanted is not null && listed.Count > 0)
        {
            (chosen, wanted) = (wanted, null);
        }
        keys.Listed(() =>
        {
            list.ItemsSource = rows;
            SayEmpty();
            if (chosen is not null && rows.FirstOrDefault(r => r.Id.Equals(chosen, StringComparison.OrdinalIgnoreCase)) is { } again)
            {
                list.SelectedIndex = IndexOf(again);
            }
            else if (rows.Count > 0)
            {
                list.SelectedIndex = 0;
            }
        });
        ShowUpdateButtons();
    }

    /// <summary>The vulnerabilities as far as they are known: none until they are read, or when they could not be.</summary>
    private VulnerabilityData Known => model.Known;

    /// <summary>Marks the rows shown once the vulnerabilities are known and the feeds have said what fixes the vulnerable
    /// packages each referenced one brings in (a search's rows as found), unless another list took their place.</summary>
    private async Task MarkAsync(Task<VulnerabilityData> auditing, Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive, CancellationTokenSource cancel)
    {
        VulnerabilityData known;
        try
        {
            known = await auditing;
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            known = VulnerabilityData.None;
        }
        if (cancel.IsCancellationRequested || asking != cancel)
        {
            return;
        }
        List<Words> problems = [];
        IReadOnlyDictionary<string, OfferedVersions>? offered = Query.Trim().Length > 0 ? null
            : await OfferedAsync(installed, transitive, known, new(StringComparer.OrdinalIgnoreCase), problems, cancel.Token);
        if (cancel.IsCancellationRequested || asking != cancel)
        {
            return;
        }
        List(Marked(offered is null ? all : WithBrought(all, installed, transitive, known, offered), known), Selected?.Id);
        if (Query.Trim().Length == 0)
        {
            Tell(Counted(all, known, problems));
        }
    }

    /// <summary>Rows with the advisories that affect the versions their projects have, referenced or brought in, and the
    /// newest of those versions deprecated, as far as known.</summary>
    private IReadOnlyList<PackageRow> Marked(IReadOnlyList<PackageRow> found, VulnerabilityData known) =>
        [.. found.Select(r => r with
        {
            Advisories = [.. r.AuditedVersions.SelectMany(v => known.Of(r.Id, v)).Distinct().OrderByDescending(a => a.Severity)],
            Deprecated = DeprecatedOf(r.Id, r.AuditedVersions),
            Unstated = r.IsInstalled || r.IsTransitive ? Unstated?.Invoke(r.Id) : null,
        })];

    /// <summary>What a package leaves unsaid of native AOT or trimming, by its id (<see cref="PackageRow.Unstated"/>).</summary>
    public Func<string, UnstatedPackage?>? Unstated { get; set; }

    /// <summary>What the packages leave unsaid was looked at again: the list's rows are marked so.</summary>
    public void ShowUnstated()
    {
        if (showsUpdates)
        {
            updateRows = Marked(updateRows, Known);
            FilterUpdates();
        }
        else if (all.Count > 0)
        {
            List(Marked(all, Known), Selected?.Id);
        }
    }

    /// <summary>The newest of a package's versions its owner deprecated, with what they say of it, as far as known.</summary>
    private (string Version, Deprecation Said)? DeprecatedOf(string id, IEnumerable<string> versions) =>
        versions.OrderByDescending(v => v, VersionOrder.Instance).Select(v => (Version: v, Said: model.DeprecationOf(id, v))).FirstOrDefault(d => d.Said is not null)
            is { Version: { } version, Said: { } said } ? (version, said) : null;

    /// <summary>Reads, while the window is shown, whether the versions the rows' projects have are deprecated, and once they
    /// are known marks the rows the list holds, unless another list took their place or nothing changed. A read ended
    /// already may have ended after the rows were marked, so it is taken as one that ends now.</summary>
    private async Task DeprecatedAsync(IReadOnlyList<PackageRow> found, CancellationTokenSource cancel)
    {
        if (!IsShown || Asked(found) is not { Length: > 0 } wanted)
        {
            return;
        }
        await model.DeprecationsAsync(wanted);
        if (cancel.IsCancellationRequested || asking != cancel)
        {
            return;
        }
        IReadOnlyList<PackageRow> held = showsUpdates ? updateRows : all;
        IReadOnlyList<PackageRow> marked = Marked(held, Known);
        if (marked.Select(r => r.Deprecated?.Version).SequenceEqual(held.Select(r => r.Deprecated?.Version)) && DeprecationsUnknown(held).Count == 0)
        {
            return;
        }
        if (showsUpdates)
        {
            updateRows = marked;
            FilterUpdates();
            return;
        }
        List(marked, Selected?.Id);
        if (Query.Trim().Length == 0)
        {
            Tell(Counted(all, Known));
        }
    }

    /// <summary>Each package and version a project has among the rows, referenced or brought in.</summary>
    private static (string Id, string Version)[] Asked(IReadOnlyList<PackageRow> found) => [.. found.SelectMany(r => r.AuditedVersions.Select(v => (r.Id, v)))];

    /// <summary>The feeds that did not say whether a version the rows' projects have is deprecated.</summary>
    private IReadOnlyList<string> DeprecationsUnknown(IReadOnlyList<PackageRow> found) => model.DeprecationsUnknown(Asked(found));

    /// <summary>A row with the projects that get its package through others, each in the frameworks where it references
    /// none of it: a project of several referencing it in one keeps the version another resolves, so that one is audited.</summary>
    private static PackageRow Brought(PackageRow row, Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive)
    {
        if (!transitive.TryGetValue(row.Id, out Dictionary<string, IReadOnlyList<TransitiveUse>>? byProject))
        {
            return row;
        }
        Dictionary<string, IReadOnlyList<TransitiveUse>> kept = new(Passenger.Core.PathNames.Comparer);
        foreach ((string project, IReadOnlyList<TransitiveUse> uses) in byProject)
        {
            if (TransitiveFix.Left(uses, row.Installed.GetValueOrDefault(project) ?? []) is { Count: > 0 } left)
            {
                kept[project] = left;
            }
        }
        return row with { Transitive = kept };
    }

    /// <summary>The status over the installed packages: how many, how many of them are transitive, how many more have a
    /// central version no project references, how many have a known
    /// vulnerability, how many a deprecated version, the feeds that did not say, and the versions of what a package brings
    /// in that the feeds did not give.</summary>
    private Words Counted(IReadOnlyList<PackageRow> found, VulnerabilityData? known, IReadOnlyList<Words>? problems = null)
    {
        int unused = found.Count(r => r.IsUnused);
        Words text = ToolWindowWords.InstalledCount(found.Count - unused);
        if (found.Count(r => r.IsTransitive) is int brought and > 0)
        {
            text = Clauses.Beside(text, ToolWindowWords.TransitiveCount(brought));
        }
        if (unused > 0)
        {
            text = Clauses.Beside(text, ToolWindowWords.NotReferencedCount(unused));
        }
        if (found.Count(r => r.IsVulnerable) is int vulnerable and > 0)
        {
            text = Clauses.Beside(text, ToolWindowWords.VulnerableCount(vulnerable));
        }
        if (found.Count(r => r.IsDeprecated) is int deprecated and > 0)
        {
            text = Clauses.Beside(text, ToolWindowWords.DeprecatedCount(deprecated));
        }
        if (known?.Failed is { Count: > 0 } failed)
        {
            text = Clauses.Then(text, ToolWindowWords.VulnerabilitiesUnknown(Words.Verbatim(string.Join(", ", failed.Select(f => f.Feed)))));
        }
        if (DeprecationsUnknown(found) is { Count: > 0 } unread)
        {
            text = Clauses.Then(text, ToolWindowWords.DeprecationsUnknown(Words.Verbatim(string.Join(", ", unread))));
        }
        if (problems is { Count: > 0 })
        {
            text = Clauses.Then(text, ToolWindowWords.CheckIncomplete(problems.Distinct().Aggregate(Clauses.Then)));
        }
        return text;
    }

    /// <summary>The status after a search: the feeds that did not answer, else what was found.</summary>
    private static Words? Said(FeedSearch answer, IPackageFeed feed)
    {
        List<Words> said = [];
        if (answer.Failed is [{ } one])
        {
            said.Add(ToolWindowWords.FeedNotAnswered(Words.Verbatim(one.Feed), one.Problem));
        }
        else if (answer.Failed.Count > 0)
        {
            said.Add(ToolWindowWords.UnableToFetch(Words.Verbatim(string.Join(", ", answer.Failed.Select(f => f.Feed))), answer.Failed.Count));
        }
        else if (answer.Packages.Count == 0)
        {
            said.Add(feed.Name == FeedSet.All ? ToolWindowWords.NothingFound : ToolWindowWords.NothingFoundIn(Words.Verbatim(feed.Name)));
        }
        if (answer.Unmapped > 0)
        {
            said.Add(ToolWindowWords.LeftOutByMapping(answer.Unmapped));
        }
        return said.Count == 0 ? null : said.Aggregate(Clauses.Then);
    }

    /// <summary>Adds the chosen package to a project at the chosen version, or moves it there; refused, saying why, while
    /// the audit's feeds have not said yet which versions are vulnerable.</summary>
    public async Task<bool> InstallAsync(ProjectModel project)
    {
        if (model.IsAuditing)
        {
            Hold(Refusals.VulnerabilitiesUnread);
            return false;
        }
        return Selected is { } row && (ChosenVersion ?? row.Known.FirstOrDefault()) is { Length: > 0 } version
            && (BeforeInstall is null || await BeforeInstall(project, row.Id, version, null, CancellationToken.None))
            && Said(await model.InstallAsync(project, row.Id, version));
    }

    /// <summary>Asked before the window's own Install or Update of a package in a project, with its id and version: whether
    /// it goes on as asked (false when the person cancelled, or it was made another way, as EF Core's packages moved
    /// together).</summary>
    public Func<ProjectModel, string, string, Passenger.App.Editors.CommandHistory.Recording?, CancellationToken, Task<bool>>? BeforeInstall { get; set; }

    /// <summary>Fixes the vulnerable versions a project gets of a package only through others (Fix), the chosen one's or one
    /// it brings in: a reference at the fixed version in the frameworks that get them alone; refused, saying why, while the
    /// audit's feeds are still asked.</summary>
    public async Task<bool> FixAsync(ProjectModel project, TransitiveFix fix)
    {
        if (model.IsAuditing)
        {
            Hold(Refusals.VulnerabilitiesUnread);
            return false;
        }
        return Said(await model.InstallAsync(project, fix.Id, fix.Version, frameworks: fix.Frameworks));
    }

    /// <summary>Takes the chosen package out of a project (Remove).</summary>
    public async Task<bool> RemoveAsync(ProjectModel project) => Selected is { } row && Said(await model.RemoveAsync(project, row.Id));

    /// <summary>Whether a change the window asked for was done, its status saying why when it was refused (another change
    /// under way, which no change's end then tells).</summary>
    private bool Said(PackageOutcome ended)
    {
        if (ended.Refused is { } why)
        {
            Hold(why);
        }
        return ended.Done;
    }

    /// <summary>Reads the sources the first time the window is shown, or lists again once they are read.</summary>
    private Task Shown() => !model.IsCurrent && model.Given is null ? ReloadSourcesAsync() : RefreshAsync();

    /// <summary>Sources just read: the chooser's choices, keeping its choice while it is still there, and the Sources tab.</summary>
    private void OnSourcesChanged(object? sender, EventArgs e)
    {
        PackageSourceSet loaded = model.Sources;
        string was = feedKept ?? ChosenFeed;
        feedKept = loaded.Enabled.Any() ? null : feedKept;
        choosing = true;
        try
        {
            chooser.ItemsSource = new[] { FeedSet.All }.Concat(loaded.Enabled.Select(f => f.Name))
                .Select(name => new ComboBoxItem { Tag = name, [ShownWords.ContentProperty] = FeedShown(name) }).ToList();
            chooser.SelectedItem = FeedChoiceOf(was) ?? FeedChoiceOf(FeedSet.All);
        }
        finally
        {
            choosing = false;
        }
        Sources.Show(loaded);
    }

    private void Show(Control content)
    {
        body.Content = content;
        tabs.Choice = content == Sources ? SourcesTab : showsUpdates ? UpdatesTab : PackagesTab;
    }

    /// <summary>The details draw a package icon when that icon arrives and that package is the chosen one.</summary>
    private void OnLanded(object? sender, string id)
    {
        if (chosenIcon is { } icon && Selected is { } row && row.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        {
            icon.Picture = icons.Known(row);
        }
    }

    private int IndexOf(PackageRow row)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i], row))
            {
                return i;
            }
        }
        return -1;
    }

    private async Task ShowAsync()
    {
        // Only the newest choice is shown: an earlier one's versions arriving after it would show its details again.
        showing?.Cancel();
        CancellationTokenSource cancel = showing = new();
        details.Children.Clear();
        lineActions.Clear();
        everywhere = null;
        versions = [];
        if (Selected is not { } row)
        {
            return;
        }
        if (picked is { } before && !before.Id.Equals(row.Id, StringComparison.OrdinalIgnoreCase))
        {
            picked = null;
        }
        IReadOnlyList<string> found;
        IReadOnlyDictionary<string, Words> tooNew = row.TooNew;
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            if (showsUpdates)
            {
                found = row.AvailableVersions;
            }
            else
            {
                FeedVersions answer = (await Feed.VersionsEachAsync(row.Id, prerelease: true, cancel.Token)).Answered();
                found = new OfferedVersions(answer.Versions, Previews).Listed(row.Had);
                tooNew = answer.TooNew;
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return;
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            found = row.Known;
        }
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        versions = found;
        // A version too new for the feeds' minimum publish age is listed to be picked, never picked for the person.
        OfferedVersions offered = new(tooNew.Count == 0 ? versions : [.. versions.Where(v => !tooNew.ContainsKey(v))], Previews);
        VulnerabilityData known = Known;
        string? vulnerable = row.AuditedVersions.Where(v => known.Of(row.Id, v).Count > 0).OrderByDescending(v => v, VersionOrder.Instance).FirstOrDefault();
        string? fix = vulnerable is null ? null : known.FixedVersion(row.Id, vulnerable, offered);
        ChosenVersion = PickedOf(row) ?? row.UpdateVersion ?? fix ?? Taken(row, offered) ?? offered.For([.. row.Had]).FirstOrDefault() ?? row.Known.FirstOrDefault();
        ComboBox picker = new ToolDropDown { Name = "Versions", ItemsSource = versions, SelectedItem = ChosenVersion, VerticalAlignment = VerticalAlignment.Center };
        // No one version stands for frameworks that each move to their own: until one is picked, the box says so.
        string? unpicked = ChosenVersion;
        if (row.Own.Count > 0)
        {
            ComboBoxItem each = new() { [ShownWords.ContentProperty] = ToolWindowWords.LatestForEach };
            picker.ItemsSource = (object[])[each, .. versions];
            picker.SelectedItem = PickedOf(row) ?? (object)each;
        }
        picker[ShownWords.NameProperty] = ToolWindowWords.VersionOf(Words.Verbatim(row.Id));
        StackPanel vulnerabilities = new() { Spacing = Gaps.Normal };
        StackPanel deprecated = new() { Spacing = Gaps.Normal };
        StackPanel about = new() { Name = "About", Spacing = Gaps.Tight, IsVisible = false };
        StackPanel requires = new() { Name = "Dependencies", Spacing = Gaps.Normal, Margin = new Thickness(0, Gaps.Normal, 0, 0), IsVisible = false };
        picker.SelectionChanged += (_, _) =>
        {
            picked = picker.SelectedItem is string version ? (row.Id, version) : null;
            ChosenVersion = picked?.Version ?? (row.Own.Count > 0 ? unpicked : null);
            ShowVulnerable(row, vulnerabilities);
            ShowDeprecated(row, deprecated);
            ShowProjects(row);
            IdeErrors.Observe(ChosenVulnerabilityAsync(row, vulnerabilities, cancel));
            IdeErrors.Observe(ChosenDeprecationAsync(row, deprecated, cancel));
            IdeErrors.Observe(ChosenDetailsAsync(row, about, requires, cancel));
        };
        // The projects come right under the title, at one height whatever there is to say of the package, which stands under them.
        PackageIcon icon = chosenIcon = new() { Name = "PackageIcon", Picture = icons.Of(row), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        DockPanel.SetDock(icon, Dock.Left);
        vulnerableMark = TitleTag(TokenKeys.Warning, ToolWindowWords.VulnerableTag);
        deprecatedMark = TitleTag(null, ToolWindowWords.DeprecatedTag);
        WrapPanel title = new()
        {
            ItemSpacing = Gaps.Wide,
            LineSpacing = Gaps.Normal,
            Children =
            {
                new DockPanel { Children = { icon, new WrappingWords { Classes = { StyleClasses.PageTitle }, Text = row.Id, VerticalAlignment = VerticalAlignment.Center } } },
                picker,
                vulnerableMark,
                deprecatedMark,
            },
        };
        if (row.IsInstalled || row.Pinned.Count > 0)
        {
            Button button = everywhere = new() { [ShownWords.ContentProperty] = ToolWindowWords.UpdateInAllProjects, VerticalAlignment = VerticalAlignment.Center };
            button.Click += (_, _) =>
            {
                keys.Pressed();
                ActionRequested?.Invoke(this, AppActions.NuGetUpdateEverywhere);
            };
            title.Children.Add(button);
        }
        details.Children.Add(title);
        PackageProjects projects = new() { Name = "projects", Spacing = Gaps.Tight };
        // Its lines' buttons share their columns' widths (Slot).
        Grid.SetIsSharedSizeScope(projects, true);
        details.Children.Add(projects);
        details.Children.Add(vulnerabilities);
        if (row.Brings.Count > 0)
        {
            details.Children.Add(Warned("BroughtVulnerability", new StackPanel { Children = { new WrappingWords { [ShownWords.TextProperty] = BroughtWords(row.Brings) } } }));
        }
        details.Children.Add(deprecated);
        if (row.Unstated is { } unstated)
        {
            TextBlock quiet = MutedText.CaptionWrapped(unstated.Said);
            quiet.Name = "Unstated";
            details.Children.Add(quiet);
        }
        if (row.Description.Length > 0)
        {
            details.Children.Add(new WrappingWords { Text = row.Description });
        }
        if (row.Authors.Length > 0 || row.Downloads > 0)
        {
            TextBlock by = new() { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = row.Downloads > 0 ? ToolWindowWords.AuthorsDownloads(Words.Verbatim(row.Authors), row.Downloads) : Words.Verbatim(row.Authors) };
            by.Classes.Add(StyleClasses.Muted);
            details.Children.Add(by);
        }
        if (row.Feeds.Count > 0)
        {
            TextBlock from = new() { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = ToolWindowWords.InFeeds(Words.Verbatim(string.Join(", ", row.Feeds))) };
            from.Classes.Add(StyleClasses.Muted);
            details.Children.Add(from);
        }
        details.Children.Add(about);
        details.Children.Add(requires);
        // Asked first, so the word on vulnerabilities and the projects' actions say the audit is still being read.
        Task chosen = Task.WhenAll(ChosenVulnerabilityAsync(row, vulnerabilities, cancel), ChosenDeprecationAsync(row, deprecated, cancel),
            ChosenDetailsAsync(row, about, requires, cancel));
        ShowVulnerable(row, vulnerabilities);
        ShowDeprecated(row, deprecated);
        ShowProjects(row);
        await chosen;
    }

    /// <summary>The newest version chosen for a project referencing the package, or a central version moving it alone, every
    /// framework's range or floating version taking it; null where none is.</summary>
    private static string? Taken(PackageRow row, OfferedVersions offered) =>
        row.Movable.Select(offered.Newest).OfType<string>().Max(VersionOrder.Instance);

    /// <summary>The versions listed for the package chosen (<see cref="Versions"/>), as each project is offered them.</summary>
    private OfferedVersions Offers => new(versions, Previews);

    /// <summary>What a move of a project's references to the version chosen is (<see cref="InstalledVersion.Move"/>): none for
    /// a prerelease they are not offered, unless the person picked it.</summary>
    private PackageMove MoveTo(string version, IReadOnlyList<InstalledVersion> at) =>
        VersionOrder.IsPrerelease(version) && !version.Equals(picked?.Version, StringComparison.OrdinalIgnoreCase)
            && !Offers.For(at).Contains(version, StringComparer.OrdinalIgnoreCase) ? PackageMove.None : InstalledVersion.Move(version, at);

    /// <summary>The version the person picked of a package, as its versions now offer it; null where they picked none of it,
    /// or its versions no longer offer what they picked.</summary>
    private string? PickedOf(PackageRow row) => picked is { } chosen && chosen.Id.Equals(row.Id, StringComparison.OrdinalIgnoreCase)
        ? versions.FirstOrDefault(v => v.Equals(chosen.Version, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>Reads, while the window is shown, the advisories the audit's feeds know, and waits for an audit asked already
    /// either way: once it ends, the projects' actions it greyed act again, and the versions the details and the projects'
    /// lines name are said vulnerable as far as known, unless another package was chosen meanwhile.</summary>
    private async Task ChosenVulnerabilityAsync(PackageRow row, Panel said, CancellationTokenSource cancel)
    {
        Task<VulnerabilityData>? asked = IsShown && ChosenVersion is { Length: > 0 } ? model.Audit() : model.AuditAsked;
        if (asked is not { IsCompleted: false } reading)
        {
            return;
        }
        try
        {
            await reading;
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            // The audit unread, no version is said vulnerable, and nothing waits for it any more.
        }
        EnableActions();
        if (!cancel.IsCancellationRequested && Selected == row)
        {
            ShowVulnerable(row, said);
            // The projects' marks, and Fix where a version brought in is vulnerable, as the audit now says.
            ShowProjects(row);
        }
    }

    /// <summary>The details' word on vulnerable versions: the newest a project has, referenced or brought in, and the
    /// version chosen to install or move to, one word for both where the same advisories affect each; while the audit's
    /// feeds are still asked, that they are.</summary>
    private void ShowVulnerable(PackageRow row, Panel said)
    {
        VulnerabilityData known = Known;
        List<(List<string> Versions, IReadOnlyList<Advisory> Advisories)> told = [];
        if (row.AuditedVersions.Where(v => known.Of(row.Id, v).Count > 0).OrderByDescending(v => v, VersionOrder.Instance).FirstOrDefault() is { } held)
        {
            told.Add(([held], known.Of(row.Id, held)));
        }
        if (ChosenVersion is { } chosen && known.Of(row.Id, chosen) is { Count: > 0 } advisories
            && !told.Any(t => t.Versions.Contains(chosen, StringComparer.OrdinalIgnoreCase)))
        {
            if (told.FirstOrDefault(t => t.Advisories.SequenceEqual(advisories)).Versions is { } same)
            {
                same.Add(chosen);
            }
            else
            {
                told.Add(([chosen], advisories));
            }
        }
        said.Children.Clear();
        if (model.IsAuditing)
        {
            string[] feeds = [.. model.Sources.Audited.Select(f => f.Name)];
            TextBlock asking = MutedText.Wrapped(feeds.Length > 0 ? ToolWindowWords.AskingFeeds(Plural.Listed(Words.Names(feeds))) : ToolWindowWords.AskingTheFeeds);
            asking.Name = "Auditing";
            said.Children.Add(asking);
        }
        for (int i = 0; i < told.Count; i++)
        {
            // Versions the same advisories affect have the same least version above them that none affects.
            string newest = told[i].Versions.OrderByDescending(v => v, VersionOrder.Instance).First();
            said.Children.Add(Vulnerability(told[i].Advisories, told[i].Versions, known.FixedVersion(row.Id, newest, Offers), first: i == 0));
        }
        said.IsVisible = said.Children.Count > 0;
        Mark(vulnerableMark, ChosenVersion is { } picked && known.Of(row.Id, picked) is [{ } gravest, ..]
            ? ToolWindowWords.VulnerabilityAt(Words.Verbatim(picked), Severity(gravest.Severity), Words.Verbatim(gravest.Address)) : null);
    }

    /// <summary>A tag of the title, hidden until there is something to say.</summary>
    private static Border TitleTag(string? colour, Words words)
    {
        Border mark = Tags.Said(words, colour);
        mark.IsVisible = false;
        return mark;
    }

    /// <summary>Shows a tag of the title while there is something to say, which it tells on hover.</summary>
    private static void Mark(Border? mark, Words? said)
    {
        if (mark is not null)
        {
            mark.IsVisible = said is not null;
            ShownWords.Set(mark, ToolTip.TipProperty, said);
        }
    }

    /// <summary>Reads, while the window is shown, whether the version chosen in the details is deprecated, and says it once
    /// known, unless another package or version was chosen meanwhile. A read ended already may have ended after the details
    /// said what they knew, so it is taken as one that ends now.</summary>
    private async Task ChosenDeprecationAsync(PackageRow row, Panel said, CancellationTokenSource cancel)
    {
        if (!IsShown || ChosenVersion is not { Length: > 0 } chosen)
        {
            return;
        }
        await model.DeprecationsAsync([(row.Id, chosen)]);
        if (!cancel.IsCancellationRequested && Selected == row && ChosenVersion == chosen)
        {
            ShowDeprecated(row, said);
        }
    }

    /// <summary>The details' word on deprecated versions: the newest a project has, and the version chosen to install or
    /// move to, one word for both where their owner says the same of each.</summary>
    private void ShowDeprecated(PackageRow row, Panel said)
    {
        List<(List<string> Versions, Deprecation Said)> told = [];
        if (row.Deprecated is { } held)
        {
            told.Add(([held.Version], held.Said));
        }
        if (ChosenVersion is { } chosen && model.DeprecationOf(row.Id, chosen) is { } deprecation
            && !told.Any(t => t.Versions.Contains(chosen, StringComparer.OrdinalIgnoreCase)))
        {
            if (told.FirstOrDefault(t => Alike(t.Said, deprecation)).Versions is { } same)
            {
                same.Add(chosen);
            }
            else
            {
                told.Add(([chosen], deprecation));
            }
        }
        said.Children.Clear();
        for (int i = 0; i < told.Count; i++)
        {
            said.Children.Add(Deprecated(told[i].Versions, told[i].Said, first: i == 0));
        }
        said.IsVisible = told.Count > 0;
        Mark(deprecatedMark, ChosenVersion is { } picked && model.DeprecationOf(row.Id, picked) is { } its ? DeprecationTip(picked, its) : null);

        static bool Alike(Deprecation one, Deprecation other) => one.Why == other.Why && one.Message == other.Message && one.Instead == other.Instead;
    }

    /// <summary>The word on vulnerable versions, their advisories each with its severity, the gravest first, and the
    /// version that fixes them, which the version picker and Update offer; the first of the details' named for a test to
    /// find.</summary>
    private Border Vulnerability(IReadOnlyList<Advisory> advisories, IReadOnlyList<string> versions, string? fix, bool first)
    {
        StackPanel said = new() { Spacing = Gaps.Tight };
        said.Children.Add(new WrappingWords
        {
            [ShownWords.TextProperty] = ToolWindowWords.KnownVulnerabilityIn(Plural.Listed(Words.Names(versions))),
        });
        foreach (Advisory advisory in advisories)
        {
            Control link = new WrappingWords { Text = advisory.Address, VerticalAlignment = VerticalAlignment.Center };
            if (advisory.Link is { } page)
            {
                Button button = new() { Classes = { StyleClasses.Link }, Content = advisory.Address, VerticalAlignment = VerticalAlignment.Center };
                button.Click += (_, _) => LinkClicked?.Invoke(this, page);
                link = button;
            }
            // Its parts wrap where the pane is narrow, the severity under the address rather than cut at the pane's edge.
            said.Children.Add(new WrapPanel
            {
                ItemSpacing = Gaps.Tight,
                Children =
                {
                    new WrappingWords { [ShownWords.TextProperty] = ToolWindowWords.Advisory, VerticalAlignment = VerticalAlignment.Center },
                    link,
                    new WrappingWords { [ShownWords.TextProperty] = ToolWindowWords.AdvisorySeverity(Severity(advisory.Severity)), VerticalAlignment = VerticalAlignment.Center },
                },
            });
        }
        said.Children.Add(new TextBlock { Classes = { StyleClasses.Strong }, [ShownWords.TextProperty] = fix is null ? ToolWindowWords.NoFixOffered : ToolWindowWords.FixedIn(Words.Verbatim(fix)) });
        return Warned(first ? "Vulnerability" : "ChosenVulnerability", said);
    }

    /// <summary>The word on deprecated versions: why, their owner's own words, and the package they name to use instead,
    /// which a click searches the feeds for; the first of the details' named for a test to find.</summary>
    private Border Deprecated(IReadOnlyList<string> versions, Deprecation deprecation, bool first)
    {
        StackPanel said = new() { Spacing = Gaps.Tight };
        said.Children.Add(new WrappingWords { [ShownWords.TextProperty] = ToolWindowWords.VersionsDeprecated(versions.Count, Plural.Listed(Words.Names(versions)), deprecation.Why) });
        if (deprecation.Message.Length > 0)
        {
            said.Children.Add(new WrappingWords { Text = deprecation.Message });
        }
        if (deprecation.Alternative is { } alternative)
        {
            Button search = new() { Name = first ? "Alternative" : "ChosenAlternative", Classes = { StyleClasses.Link }, Content = alternative, VerticalAlignment = VerticalAlignment.Center };
            search[ShownWords.TipProperty] = ToolWindowWords.SearchFor(Words.Verbatim(alternative));
            search.Click += (_, _) => SearchFor(alternative);
            StackPanel instead = new()
            {
                Orientation = Orientation.Horizontal,
                Spacing = Gaps.Tight,
                Children = { new TextBlock { Classes = { StyleClasses.Strong }, [ShownWords.TextProperty] = ToolWindowWords.UseInstead, VerticalAlignment = VerticalAlignment.Center }, search },
            };
            if (deprecation.AlternativeVersions is { } range)
            {
                instead.Children.Add(new TextBlock { [ShownWords.TextProperty] = range, VerticalAlignment = VerticalAlignment.Center });
            }
            said.Children.Add(instead);
        }
        return Warned(first ? "Deprecation" : "ChosenDeprecation", said);
    }

    /// <summary>A word on versions in a box of the banner's tint under the warning mark, named for a test to find.</summary>
    private static Border Warned(string name, StackPanel said)
    {
        PathIcon mark = Banner.WarningMark();
        mark.Width = mark.Height = 14;
        DockPanel.SetDock(mark, Dock.Left);
        Border block = new()
        {
            Name = name,
            Classes = { StyleClasses.Box },
            Padding = new Thickness(Gaps.Wide, Gaps.Normal),
            Child = new DockPanel { Children = { mark, said } },
        };
        block.Bind(Border.BackgroundProperty, block.GetResourceObservable(TokenKeys.Banner));
        return block;
    }

    /// <summary>The feeds searched for a package, in the Packages tab.</summary>
    private void SearchFor(string id)
    {
        if (showsUpdates || body.Content != packages)
        {
            ShowPackages();
        }
        Query = id;
    }

    /// <summary>The chosen package's line per project as the pane's filters leave them: its versions (one brought in by
    /// another package or project tagged so), a mark where one is vulnerable, a tag where one is deprecated, and Install,
    /// Update, Downgrade or Remove; a project pinned to the package's central version moves it there, its line naming the
    /// file. A file giving a version no project references has a line of its own before them.</summary>
    private void ShowProjects(PackageRow row)
    {
        if (ProjectsPanel is not { } panel)
        {
            return;
        }
        projectsOf = row;
        panel.Children.Clear();
        lineActions.Clear();
        if (everywhere is { } button)
        {
            ShowEverywhere(button, row);
        }
        projectFilters.Narrowed = projectOrder != ProjectOrder.NameAscending || Shows != ProjectsShown.All;
        // The one header goes with the chosen package's projects, from the last package's.
        (projectsHeader.Parent as Panel)?.Children.Remove(projectsHeader);
        panel.Children.Add(projectsHeader);
        IReadOnlyList<(ListedProject Project, IReadOnlyList<InstalledVersion> At, IReadOnlyList<TransitiveUse> Brought)> listed = ProjectsListed(row, out int all);
        ShownWords.Set(projectCount, TextBlock.TextProperty, listed.Count == all ? null : ToolWindowWords.ProjectsShown(listed.Count, all));
        List<ProjectLine> lines = [.. CentralLines(row)];
        foreach ((ListedProject line, IReadOnlyList<InstalledVersion> at, IReadOnlyList<TransitiveUse> brought) in listed)
        {
            ProjectModel project = line.Project;
            bool has = at.Count > 0;
            CentralPlace? pinned = row.Pinned.GetValueOrDefault(project.Path);
            FrameworkVersion[] own = [.. row.Own.Where(v => v.Uses.Any(u => PathNames.Same(u.Project, project.Path)))];
            IReadOnlyList<InstalledVersion> moved = pinned is not null ? [pinned.At]
                : own.Length == 0 ? at : FrameworkVersions.Rest(new Dictionary<string, IReadOnlyList<InstalledVersion>> { [project.Path] = at }, own).GetValueOrDefault(project.Path) ?? [];
            InstalledVersion? vulnerable = at.FirstOrDefault(v => v.Version is { } known && Known.Of(row.Id, known).Count > 0);
            TransitiveUse? broughtVulnerable = brought.FirstOrDefault(b => Known.Of(row.Id, b.Version).Count > 0);
            (Words Shown, Words? Told) said = pinned is not null ? PinnedVersion(pinned, brought) : own.Length > 0 && moved.Count + brought.Count == 0 ? (Words.Verbatim(string.Empty), null) : LineVersions(own.Length > 0 ? moved : at, brought);
            // The Updates tab moves what is there: a project getting the package through others has its Fix alone.
            bool installs = !has && pinned is null && !showsUpdates && project.Problem is null;
            Words? told = installs && brought.Count > 0 && ChosenVersion is { } putIn
                ? said.Told is { } toldLines ? Clauses.Below(toldLines, ToolWindowWords.InstallReferencesDirectly(Words.Verbatim(putIn))) : ToolWindowWords.InstallReferencesDirectly(Words.Verbatim(putIn))
                : said.Told;
            if (project.Problem is { } failed && !has)
            {
                // It has packages no one can tell, so it is neither offered Install nor shown as having none.
                (said, told) = ((ExplorerWords.LoadFailed, null), LaunchWords.PublishDidNotLoad(project.Shown, failed));
            }
            TextBlock version = VersionShown(said.Shown, told, vulnerable is not null || broughtVulnerable is not null);
            Panel mark = MarkSlot();
            bool several = at.Count + brought.Count > 1;
            if (vulnerable is { Version: { } affected })
            {
                Advisory gravest = Known.Of(row.Id, affected)[0];
                Words severity = Severity(gravest.Severity);
                Words address = Words.Verbatim(gravest.Address);
                mark.Children.Add(Warning(several && vulnerable.Framework is { } framework
                    ? ToolWindowWords.VulnerabilityAtFor(Words.Verbatim(affected), Words.Verbatim(framework), severity, address)
                    : ToolWindowWords.VulnerabilityAt(Words.Verbatim(affected), severity, address)));
            }
            else if (broughtVulnerable is { } bad)
            {
                Advisory gravest = Known.Of(row.Id, bad.Version)[0];
                Words severity = Severity(gravest.Severity);
                Words address = Words.Verbatim(gravest.Address);
                Words by = Words.Verbatim(string.Join(", ", bad.BroughtBy));
                mark.Children.Add(Warning(several && bad.Framework is { } framework
                    ? ToolWindowWords.VulnerabilityBroughtFor(Words.Verbatim(bad.Version), Words.Verbatim(framework), by, severity, address)
                    : ToolWindowWords.VulnerabilityBrought(Words.Verbatim(bad.Version), by, severity, address)));
            }
            ProjectLabel name = new(cutInMiddle: true) { VerticalAlignment = VerticalAlignment.Center };
            name.Show(line);
            // Beside the mark: the one click to a fix of a vulnerable version brought in, of this package or of one it brings in.
            TransitiveFix[] fixable = [.. ((TransitiveFix?[])[pinned is null ? TransitiveFix.Of(row.Id, brought, at, project.TargetFrameworks, Known, Offers) : null,
                .. row.Brings.Select(b => b.ByProject.GetValueOrDefault(project.Path))]).OfType<TransitiveFix>().DistinctBy(f => f.Id, StringComparer.OrdinalIgnoreCase)];
            Button[] fixing = [.. fixable.Select(fix =>
            {
                bool named = !fix.Id.Equals(row.Id, StringComparison.OrdinalIgnoreCase);
                return Action(named && fixable.Length > 1 ? ToolWindowWords.FixDependency(Words.Verbatim(fix.Id)) : ToolWindowWords.FixPackage, putsIn: true,
                    () => FixAsync(project, fix), FixTip(fix, project, named));
            })];
            Control? fixSlot = fixing.FirstOrDefault();
            if (fixing.Length > 1)
            {
                // One under another: side by side, the fixes of a package that brings in several would not fit the pane.
                StackPanel each = new() { Spacing = Gaps.Tight };
                each.Children.AddRange(fixing);
                fixSlot = each;
            }
            Button? moving = null;
            Button? removing = null;
            if (installs)
            {
                moving = Action(ToolWindowWords.InstallPackage, putsIn: true, () => InstallAsync(project));
            }
            else if (has || pinned is not null)
            {
                if (ChosenVersion is { } chosen && MoveTo(chosen, moved) is PackageMove move and not PackageMove.None)
                {
                    Words? outside = moved.FirstOrDefault(v => !v.Takes(chosen))?.Given is { } given
                        ? ToolWindowWords.OutsideGiven(Words.Verbatim(chosen), Words.Verbatim(given), project.Shown) : null;
                    Words? every = move == PackageMove.UpdateAndDowngrade
                        ? ToolWindowWords.MovesEveryFramework(Words.Verbatim(chosen), at.Where(v => v.Version is not null)
                            .Select(v => ToolWindowWords.FrameworkFrom(Words.Verbatim(v.Framework ?? string.Empty), Words.Verbatim(v.Version!))).Aggregate(Clauses.Beside))
                        : pinned is not null ? ToolWindowWords.MovesCentral(Words.Verbatim(row.Id), Words.Verbatim(chosen), pinned.Named) : null;
                    moving = Action(Moved(move, chosen, moved), putsIn: true, () => InstallAsync(project), every is null ? outside : outside is null ? every : Clauses.Below(every, outside));
                }
                removing = has ? Action(ToolWindowWords.RemovePackage, putsIn: false, () => RemoveAsync(project)) : null;
            }
            List<Control> tags = [];
            if (brought.Count > 0)
            {
                Border tag = Tagged(ToolWindowWords.TransitiveTag);
                tag.Margin = new Thickness(0);
                ShownWords.Set(tag, ToolTip.TipProperty, told);
                tags.Add(tag);
            }
            if (pinned is not null)
            {
                Border tag = Tagged(pinned.Named);
                tag.Margin = new Thickness(0);
                ShownWords.Set(tag, ToolTip.TipProperty, told);
                tags.Add(tag);
            }
            if (DeprecatedOf(row.Id, at.Select(v => v.Version).OfType<string>().Concat(brought.Select(b => b.Version))) is { } deprecated)
            {
                Border tag = Tagged(ToolWindowWords.DeprecatedTag);
                tag.Margin = new Thickness(0);
                ShownWords.Set(tag, ToolTip.TipProperty, DeprecationTip(deprecated.Version, deprecated.Said));
                tags.Add(tag);
            }
            if (row.Own.Count > 0 && moving is not null && moved is [{ } from])
            {
                // Beside lines that each say what they move to, this one does too, as the box may name no version.
                ShownWords.Set(version, TextBlock.TextProperty, Moving(from, ChosenVersion));
                version.MaxWidth = VersionsLeast;
            }
            lines.Add(new ProjectLine(name, version, mark, fixSlot, moving, removing, tags));
            lines.AddRange(own.Select(v => FrameworkLine(project, row, v)));
        }
        // The mark and each kind of button in a column of its own (Slot), one no line has taking no room, the tags after them.
        bool marks = lines.Any(l => l.Mark.Children.Count > 0);
        bool fixes = lines.Any(l => l.Fix is not null);
        bool moves = lines.Any(l => l.Move is not null);
        bool removes = lines.Any(l => l.Remove is not null);
        foreach ((ProjectLabel name, TextBlock version, Panel mark, Control? fix, Button? move, Button? remove, List<Control> tags) in lines)
        {
            PackageProjectLine line = new() { Children = { name, version } };
            if (marks)
            {
                line.Children.Add(mark);
            }
            if (fixes)
            {
                line.Children.Add(Slot(FixColumn, fix));
            }
            if (moves)
            {
                line.Children.Add(Slot(MoveColumn, move));
            }
            if (removes)
            {
                line.Children.Add(Slot(RemoveColumn, remove));
            }
            line.Children.AddRange(tags);
            panel.Children.Add(line);
        }
    }

    /// <summary>The parts of a line of the chosen package's projects, in their order across it.</summary>
    private sealed record ProjectLine(ProjectLabel Name, TextBlock Version, Panel Mark, Control? Fix, Button? Move, Button? Remove, List<Control> Tags);

    /// <summary>A line's version, in the warning's colour where it is vulnerable.</summary>
    private static TextBlock VersionShown(Words shown, Words? told, bool vulnerable)
    {
        TextBlock version = new() { [ShownWords.TextProperty] = shown, MaxWidth = 110, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ShownWords.Set(version, ToolTip.TipProperty, told);
        version.Bind(TextBlock.ForegroundProperty, version.GetResourceObservable(vulnerable ? TokenKeys.Warning : TokenKeys.TextMuted));
        return version;
    }

    /// <summary>A line's place for the mark of a vulnerable version, its own, so the buttons stand in one column whichever
    /// lines have the mark.</summary>
    private static Panel MarkSlot() => new() { Width = 14, VerticalAlignment = VerticalAlignment.Center };

    private const string FixColumn = "NuGetFix";
    private const string MoveColumn = "NuGetMove";
    private const string RemoveColumn = "NuGetRemove";

    /// <summary>A project line's place for one kind of button, as wide as that kind's widest on the chosen package's lines
    /// (their shared size group), empty where the line has none of it.</summary>
    private static Grid Slot(string column, Control? button)
    {
        Grid slot = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = column } }, VerticalAlignment = VerticalAlignment.Center };
        if (button is not null)
        {
            button.HorizontalAlignment = HorizontalAlignment.Left;
            slot.Children.Add(button);
        }
        return slot;
    }

    /// <summary>What a project's button for the chosen version says: Update or Downgrade, a downgrade naming the frameworks
    /// that go down where another does not, as every framework's reference moves together.</summary>
    private static Words Moved(PackageMove move, string version, IReadOnlyList<InstalledVersion> at)
    {
        IReadOnlyList<InstalledVersion> lowered = InstalledVersion.Lowered(version, at);
        return move == PackageMove.Update ? ToolWindowWords.UpdatePackage
            : move == PackageMove.Downgrade && lowered.Count == at.Count ? ToolWindowWords.DowngradePackage
            : ToolWindowWords.DowngradeFrameworks(lowered.Select(v => v.Framework is { } framework ? Words.Verbatim(framework) : ToolWindowWords.DowngradeIt).Aggregate(Clauses.Beside));
    }

    /// <summary>What a project's Fix tells on hover: the version it references (its central version under central package
    /// management), of the package it names where that is one the chosen package brings in (<paramref name="named"/>), for
    /// which frameworks, in place of the vulnerable versions, brought in by what; or the central version it moves, where the
    /// project is pinned to one.</summary>
    private static Words FixTip(TransitiveFix fix, ProjectModel project, bool named)
    {
        bool central = CentralPackages.PropsOf(project) is not null;
        Words package = Words.Verbatim(fix.Id);
        Words version = Words.Verbatim(fix.Version);
        Words versions = Plural.Listed(Words.Names([.. fix.Fixes.Select(f => f.Version).Distinct(StringComparer.OrdinalIgnoreCase)]));
        Words by = Words.Verbatim(BroughtBy(fix.Fixes));
        Words frameworks = Words.Verbatim(string.Join(", ", fix.Frameworks));
        if (FolderPackages.MayPin(project, fix.Id))
        {
            return ToolWindowWords.FixMovesCentral(package, version, CentralPackages.PlacesOf(project)[fix.Id].Named, versions, by);
        }
        return (named, central, fix.Frameworks.Count > 0) switch
        {
            (false, true, true) => ToolWindowWords.FixReferencesCentralFor(version, frameworks, versions, by),
            (false, true, false) => ToolWindowWords.FixReferencesCentral(version, versions, by),
            (false, false, true) => ToolWindowWords.FixReferencesFor(version, frameworks, versions, by),
            (false, false, false) => ToolWindowWords.FixReferences(version, versions, by),
            (true, true, true) => ToolWindowWords.FixBroughtCentralFor(package, version, frameworks, versions, by),
            (true, true, false) => ToolWindowWords.FixBroughtCentral(package, version, versions, by),
            (true, false, true) => ToolWindowWords.FixBroughtFor(package, version, frameworks, versions, by),
            _ => ToolWindowWords.FixBrought(package, version, versions, by),
        };
    }

    /// <summary>A project's button, greyed while it can't act (<see cref="WhyNot"/>): <paramref name="putsIn"/> where it
    /// puts the chosen version in, with <paramref name="tip"/> on hover while it can act; <paramref name="never"/> says why it
    /// can't at all.</summary>
    private Button Action(Words label, bool putsIn, Func<Task<bool>> run, Words? tip = null, Words? never = null)
    {
        Button button = new() { [ShownWords.ContentProperty] = label };
        ToolButtons.Grey(button, never ?? WhyNot(putsIn), tip);
        button.Click += (_, _) =>
        {
            keys.Pressed();
            IdeErrors.Observe(run());
        };
        lineActions.Add((button, putsIn, tip, never));
        return button;
    }

    /// <summary>The least a row's several versions are cut to before its id is: room for the first and, in Updates, for the
    /// one it moves to.</summary>
    private const double VersionsLeast = 150;

    /// <summary>A package's row: its icon, its id (strong where a project references it), its version muted, a tag for each
    /// thing to know of it, why on hover, and a warning of the vulnerable versions there are; its description or what brings it
    /// in on hover. In a narrow list the id is cut, its version and marks whole after it, but several versions are cut first,
    /// down to <see cref="VersionsLeast"/>. In Updates each framework with a version of its own has a line under it
    /// (<see cref="ShowFrameworks"/>).</summary>
    private Control Row()
    {
        TextBlock version = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        version.Classes.Add(StyleClasses.Muted);
        RowIcon icon = new() { Margin = new Thickness(Gaps.Small, 0, Gaps.Small, 0) };
        icon.DataKey = IconKeys.Package;
        icons.Landed += (_, id) =>
        {
            if (icon.DataContext is PackageRow shown && shown.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                icon.Picture = icons.Known(shown);
            }
        };
        TextBlock id = new() { VerticalAlignment = VerticalAlignment.Center };
        Border transitive = Tagged(ToolWindowWords.TransitiveTag);
        Border unused = Tagged(ToolWindowWords.NotReferencedTag);
        Border deprecated = Tagged(ToolWindowWords.DeprecatedTag);
        Border held = Tagged(ToolWindowWords.HeldBackTag);
        Border aot = Tagged(ToolWindowWords.AotUnstatedTag);
        Border trimming = Tagged(ToolWindowWords.TrimmingUnstatedTag);
        Border fix = Tagged(ToolWindowWords.VulnerabilityFixTag);
        RowIcon warning = Warning(null);
        warning.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        StackPanel frameworks = new();
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { icon, id, version, transitive, unused, deprecated, held, aot, trimming, fix, warning } };
        ShrinkingRow.SetLeast(version, VersionsLeast);
        foreach (Control kept in (Control[])[transitive, unused, deprecated, held, aot, trimming, fix])
        {
            ShrinkingRow.SetKeepsWidth(kept, true);
        }
        return new StackPanel { Children = { line, frameworks } }.Showing<PackageRow>(row =>
        {
            ShowFrameworks(frameworks, showsUpdates ? row.Own : []);
            icon.Picture = icons.Of(row);
            id.Text = row.Id;
            id.Classes.Set(StyleClasses.Strong, row.IsInstalled);
            ShownWords.Set(version, TextBlock.TextProperty, row.Version.Length > 0 && row.MovesTo is { } latest ? ToolWindowWords.VersionMovesTo(row.VersionsSaid, Words.Verbatim(latest)) : row.VersionsSaid);
            version.TextTrimming = ListRow.CutOf(inMiddle: row.MovesTo is not null);
            ShrinkingRow.SetKeepsWidth(version, !row.SaysSeveral);
            transitive.IsVisible = row.IsTransitive;
            unused.IsVisible = row.IsUnused;
            ShownWords.Set(unused, ToolTip.TipProperty, row.IsUnused ? ToolWindowWords.NotReferencedTip(row.Unreferenced[0].Named) : null);
            deprecated.IsVisible = row.IsDeprecated;
            ShownWords.Set(deprecated, ToolTip.TipProperty, row.Deprecated is { } said ? DeprecationTip(said.Version, said.Said) : null);
            held.IsVisible = row.HeldBack is not null;
            ShownWords.Set(held, ToolTip.TipProperty, row.HeldBack);
            aot.IsVisible = row.Unstated is { ForAot: true };
            ShownWords.Set((TextBlock)aot.Child!, TextBlock.TextProperty, row.Unstated?.Found is { } found ? ToolWindowWords.AotWarningsTag(found.Count) : ToolWindowWords.AotUnstatedTag);
            trimming.IsVisible = row.Unstated is { ForAot: false };
            ShownWords.Set(aot, ToolTip.TipProperty, row.Unstated?.Said);
            ShownWords.Set(trimming, ToolTip.TipProperty, row.Unstated?.Said);
            fix.IsVisible = row.Fixes.Count > 0;
            ShownWords.Set(fix, ToolTip.TipProperty, row.Fixes.Count > 0 ? FixWords(row) : null);
            ShownWords.Set(line, ToolTip.TipProperty, row.IsTransitive ? ToolWindowWords.BroughtInBy(Words.Verbatim(BroughtBy(row.Transitive.Values.SelectMany(v => v))))
                : row.Description.Length > 0 ? Words.Verbatim(row.Description) : null);
            warning.IsVisible = row.IsMarkedVulnerable;
            ShownWords.Set(warning, ToolTip.TipProperty, RowWarning(row));
        });
    }

    /// <summary>What a row's fixes of vulnerable versions its projects get through others do, a line per project: the
    /// version referenced, where, in place of what, brought in by what.</summary>
    private Words FixWords(PackageRow row) => row.Fixes.Select(f =>
    {
        Words project = Words.Verbatim(NameOf(f.Key));
        Words version = Words.Verbatim(f.Value.Version);
        Words versions = Plural.Listed(Words.Names([.. f.Value.Fixes.Select(u => u.Version).Distinct(StringComparer.OrdinalIgnoreCase)]));
        Words by = Words.Verbatim(BroughtBy(f.Value.Fixes));
        return f.Value.Frameworks.Count > 0
            ? ToolWindowWords.FixLineFor(project, version, Words.Verbatim(string.Join(", ", f.Value.Frameworks)), versions, by)
            : ToolWindowWords.FixLine(project, version, versions, by);
    }).Aggregate(Clauses.Below);

    /// <summary>A small tag after a row's words ("transitive").</summary>
    private static Border Tagged(Words words)
    {
        Border tag = Tags.Said(words);
        tag.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        return tag;
    }

    /// <summary>What a deprecated version's tag tells on hover: why, what to use instead, and its owner's own words.</summary>
    private static Words DeprecationTip(string version, Deprecation deprecation)
    {
        Words said = ToolWindowWords.DeprecationTip(Words.Verbatim(version), deprecation.Why);
        if (deprecation.Instead is { } instead)
        {
            said = Clauses.Below(said, ToolWindowWords.UseInsteadTip(instead));
        }
        return deprecation.Message.Length > 0 ? Clauses.Below(said, Words.Verbatim(deprecation.Message)) : said;
    }

    /// <summary>What brings a package in, each once, in order.</summary>
    private static string BroughtBy(IEnumerable<TransitiveUse> uses) =>
        string.Join(", ", uses.SelectMany(u => u.BroughtBy).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase));

    /// <summary>An advisory's severity in words.</summary>
    private static Words Severity(AdvisorySeverity severity) => severity switch
    {
        AdvisorySeverity.Low => ToolWindowWords.SeverityLow,
        AdvisorySeverity.Moderate => ToolWindowWords.SeverityModerate,
        AdvisorySeverity.High => ToolWindowWords.SeverityHigh,
        _ => ToolWindowWords.SeverityCritical,
    };

    /// <summary>The warning a vulnerable version is marked with, saying what it is.</summary>
    private static RowIcon Warning(Words? tip)
    {
        RowIcon warning = new() { VerticalAlignment = VerticalAlignment.Center };
        warning.DataKey = IconKeys.Problems;
        warning.ForegroundKey = TokenKeys.Warning;
        ShownWords.Set(warning, ToolTip.TipProperty, tip);
        return warning;
    }
}
