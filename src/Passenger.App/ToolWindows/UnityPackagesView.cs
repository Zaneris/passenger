using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.Containers;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

/// <summary>A package as the Unity Packages window lists it: its name, the name it shows, its version (what the project asks
/// for, else the registry's newest), what it says of itself, the project's entry of it (null for one a search found that the
/// project lacks), the registry it comes from, where it comes from in words, the newer version the Updates tab moves it to,
/// and why a newer one still is held back.</summary>
public sealed record UnityPackageRow(string Name, string DisplayName, string Version, string Description, UnityPackageEntry? Installed, string Registry, Words From)
{
    public string? MovesTo { get; init; }

    /// <summary>Whether the manifest pins it at its version.</summary>
    public bool Pinned { get; init; }

    /// <summary>Why the Updates tab moves it to no newer version still: one that needs a newer editor than the project's.</summary>
    public Words? HeldBack { get; init; }

    public UnityPackageSource Source => Installed?.Source ?? UnityPackageSource.Registry;

    /// <summary>The version its row shows: none for one from a Git repository, a folder or a tarball, whose address or path
    /// is no version and is said in its details, but where the Updates tab moves it, the revision it is moved from.</summary>
    public string? VersionShown => Installed is { Versioned: false } ? MovesTo is null ? null : Revision : Version;

    /// <summary>Its Git address, for one the manifest names by one; null for any other.</summary>
    public UnityGitAddress? Git => Installed is { Source: UnityPackageSource.Git, Given: { } given } ? UnityGitAddress.Of(given) : null;

    /// <summary>The revision its Git address asks for; null for any other package, or an address naming none.</summary>
    public string? Revision => Git?.Revision;

    /// <summary>What the manifest gives for it at a version: the version, or its Git address at that revision.</summary>
    public string GivenAt(string version) => Git?.At(version) ?? version;

    /// <summary>What the manifest asks of it that Unity has yet to resolve, in words; null where Unity has resolved it.</summary>
    public Words? UnresolvedSaid => Installed is { Unresolved: true, Given: { } asked } entry
        ? entry.Resolved is { } resolved ? UnityPackagesWords.AskedResolved(Words.Verbatim(asked), Words.Verbatim(resolved)) : UnityPackagesWords.AskedUnresolved(Words.Verbatim(asked))
        : null;

    /// <summary>The project's entry of a package as a row, from the registry its name maps to.</summary>
    public static UnityPackageRow Of(UnityPackageEntry entry, UnityListing listing)
    {
        string registry = listing.Manifest.RegistryOf(entry.Name);
        return new(entry.Name, entry.Name, entry.Version, string.Empty, entry, registry, FromOf(entry.Source, entry.Given ?? entry.Version, registry, listing))
        {
            Pinned = listing.Manifest.Pinned.Contains(entry.Name),
        };
    }

    /// <summary>A package a registry found as a row: the project's own version of it where it has it.</summary>
    public static UnityPackageRow Found(UnityRegistryPackage found, string registry, UnityListing listing) =>
        listing.Packages.FirstOrDefault(p => p.Name == found.Name) is { } entry
            ? Of(entry, listing) with { DisplayName = found.DisplayName, Description = found.Description, Registry = registry }
            : new(found.Name, found.DisplayName, found.Version, found.Description, null, registry, FromOf(UnityPackageSource.Registry, found.Version, registry, listing));

    /// <summary>Where a package comes from, in words: a registry by the name the window gives it, the editor, the project's
    /// Packages folder, or the address or path the manifest gives.</summary>
    private static Words FromOf(UnityPackageSource source, string given, string registry, UnityListing listing) => source switch
    {
        UnityPackageSource.Builtin => UnityPackagesWords.FromEditor,
        UnityPackageSource.Embedded => UnityPackagesWords.Embedded(Words.Verbatim(PathNames.Shown(Path.Combine(listing.Project, Passenger.Workspace.UnityProject.Packages), listing.Project))),
        UnityPackageSource.Local => UnityPackagesWords.FromFolder(Words.Verbatim(given)),
        UnityPackageSource.LocalTarball => UnityPackagesWords.FromTarball(Words.Verbatim(given)),
        UnityPackageSource.Git => UnityPackagesWords.FromGit(Words.Verbatim(ContainerSecrets.InValue(given))),
        _ => UnityPackagesWords.FromRegistry(listing.NameOf(registry)),
    };
}

/// <summary>The Unity Packages window, the NuGet window's shape over a Unity project's packages: its Packages, Updates and
/// Registries tabs in its header (<see cref="UnityRegistriesView"/>); Packages lists the project's packages with nothing typed (each with its version and where it comes
/// from, those only others bring in tagged), else what the registries chosen beside the query find; the chosen package's
/// versions from its registry and Add, Update, Downgrade or Remove, each a change of the manifest's line alone, one command
/// of Undo, which Unity resolves and fetches. Updates lists those a registry chosen, or a Git package's repository, has a newer
/// version of that the project's editor takes. Nothing is read while the folder is not trusted, and the registries are asked
/// only while the window is shown. A view over the session's <see cref="FolderPackages"/>.</summary>
public sealed class UnityPackagesView : DockPanel, IPackageWindow
{
    private const string PackagesTab = "Packages";
    private const string UpdatesTab = "Updates";
    private const string RegistriesTab = "Registries";

    /// <summary>The choice of every registry the manifest names.</summary>
    private const string AllRegistries = "";

    /// <summary>Its tabs' names, Packages, Updates and Registries, in their order.</summary>
    public static IReadOnlyList<Words> TabNames { get; } = [ToolWindowWords.PackagesTab, ToolWindowWords.UpdatesTab, UnityPackagesWords.RegistriesTab];

    private readonly ToolTabs.Strip<string> tabs = new();
    private readonly TextBox search;
    private readonly ComboBox chooser;
    private readonly CheckBox prerelease;
    private readonly PackageBar bar;
    private readonly PackageKeys keys;
    private readonly Button updateAll;
    private readonly TextBlock status;
    private readonly ListBox list;
    private readonly EmptyState listEmpty = new() { IsVisible = false };
    private readonly StackPanel details;
    private readonly Debounce typing;
    private readonly ContentControl body = new();
    private readonly DockPanel packages = new();
    private FolderPackages model;
    private UnityListing? listing;
    private IReadOnlyList<UnityPackageRow> rows = [];
    private CancellationTokenSource? asking;
    private CancellationTokenSource? showing;
    private bool showsUpdates;
    private bool choosing;
    private bool checking;

    /// <summary>What the list says of itself, shown in the status unless a change's words hold it.</summary>
    private Words? listed;

    /// <summary>What a package change came to, held in the status over the list's words until the person next asks for a list.</summary>
    private Words? outcome;

    /// <summary>The registries' problems the list's words join, each on a line, for the status's tip; null for one or none.</summary>
    private Words? problemsTip;

    /// <summary>What the details shown are made from (<see cref="DetailsKeyOf"/>), null while none are shown.</summary>
    private string? detailsKey;

    /// <summary>Whether the list's rows are being swapped, its passing choices not yet the person's.</summary>
    private bool relisting;

    /// <param name="folder">The folder's packages, whose Unity project the window lists and changes.</param>
    public UnityPackagesView(FolderPackages folder)
    {
        model = folder;
        tabs.Add(PackagesTab, TabNames[0]);
        tabs.Add(UpdatesTab, TabNames[1]);
        tabs.Add(RegistriesTab, TabNames[2]);
        tabs.Chosen += (_, tab) =>
        {
            if (tab == RegistriesTab)
            {
                ShowRegistries();
            }
            else
            {
                ShowTab(tab == UpdatesTab);
            }
        };
        RegistriesView = new UnityRegistriesView(this);
        search = SearchBox.Searching(UnityPackagesWords.SearchPackages);
        bar = new PackageBar(this, UnityPackagesWords.RegistriesSearched, UnityPackagesWords.RegistriesSearchedTip,
            (AppActions.UnityPackagesRefresh, ActionTitles.UnityPackagesRefresh), AppActions.UnityPackagesUpdateAll);
        chooser = bar.Chooser;
        prerelease = bar.Prerelease;
        status = bar.Status;
        updateAll = bar.UpdateAll;
        typing = bar.Typing(search, RefreshAsync);
        list = new ListBox { Classes = { StyleClasses.Tree } };
        keys = new PackageKeys(this, list);
        updateAll.Click += (_, _) => keys.Pressed();
        ReusedRows.Use(list, Row);
        ListFilter.Over(search, list);
        list.SelectionChanged += (_, _) =>
        {
            if (!relisting)
            {
                IdeErrors.Observe(ShowAsync());
            }
        };
        details = new StackPanel { Spacing = Gaps.Normal, Margin = new Thickness(ListRow.TextStart, Gaps.Wide) };
        packages.Children.Add(ToolBars.Top(ToolBars.Flow(search, chooser, prerelease, bar.Refresh, updateAll, status)));
        packages.Children.Add(new PaneSplit(new Panel { Children = { list, listEmpty } }, new ScrollViewer { Content = details }, "2*,1,3*"));
        body.Content = packages;
        Children.Add(body);
        tabs.Choice = PackagesTab;
        Follow(model);
        AttachedToVisualTree += (_, _) =>
        {
            IdeErrors.Observe(RefreshAsync());
            if (!ShowsRegistries)
            {
                Dispatcher.UIThread.Post(() => search.Focus(), DispatcherPriority.Loaded);
            }
        };
    }

    /// <summary>One of the window's actions asked for by its button.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>The Packages, Updates and Registries tabs, for the tool window's header.</summary>
    public Control Tabs => tabs;

    /// <summary>The Registries tab: the registries the manifest names for the packages of their scopes.</summary>
    public UnityRegistriesView RegistriesView { get; }

    /// <summary>Whether the Registries tab is the one shown.</summary>
    public bool ShowsRegistries => body.Content == RegistriesView;

    /// <summary>The folder's packages the window shows, its session's.</summary>
    public FolderPackages Packages => model;

    bool IPackageWindow.Choosing => choosing;

    void IPackageWindow.LetGo() => Hold(null);

    void IPackageWindow.Request(string action) => ActionRequested?.Invoke(this, action);

    /// <summary>Whether the window is shown, so the registries it asks are seen.</summary>
    public bool IsShown => TopLevel.GetTopLevel(this) is not null;

    /// <summary>The packages listed.</summary>
    public IReadOnlyList<UnityPackageRow> Rows => rows;

    /// <summary>The list the packages are chosen in.</summary>
    public ListBox PackageList => list;

    public UnityPackageRow? Selected => list.SelectedItem as UnityPackageRow;

    /// <summary>The versions offered for the chosen package, newest first; none for one no registry versions.</summary>
    public IReadOnlyList<string> Versions { get; private set; } = [];

    /// <summary>The version Add and Update put in.</summary>
    public string? ChosenVersion { get; set; }

    public string Query
    {
        get => search.Text ?? string.Empty;
        set => search.Text = value;
    }

    /// <summary>What the status says: what the last change came to, else what the list found, or why a registry did not answer.</summary>
    public string Status => status.Text ?? string.Empty;

    /// <summary>What the list says while it has no rows, or null while it has some.</summary>
    public string? ListSays => listEmpty.IsVisible ? listEmpty.Text : null;

    /// <summary>Whether the Updates tab is the one shown.</summary>
    public bool ShowsUpdates => showsUpdates;

    /// <summary>The registries the chooser offers by address, All Registries first (empty).</summary>
    public IReadOnlyList<string> RegistryChoices => [.. chooser.Items.OfType<ComboBoxItem>().Select(c => c.Tag).OfType<string>()];

    /// <summary>The registries the chooser offers as it names them now, All Registries first.</summary>
    public IReadOnlyList<string> RegistryNames => [.. chooser.Items.OfType<ComboBoxItem>().Select(c => c.Content as string ?? string.Empty)];

    /// <summary>The chooser's choice: a registry's address, or All Registries (empty).</summary>
    public string ChosenRegistry
    {
        get => (chooser.SelectedItem as ComboBoxItem)?.Tag as string ?? AllRegistries;
        set => chooser.SelectedItem = chooser.Items.OfType<ComboBoxItem>().FirstOrDefault(c => c.Tag is string url && UnityRegistries.Same(url, value))
            ?? throw new ArgumentException($"The Unity Packages window offers no registry {value}");
    }

    /// <summary>Shows another folder's packages from now on, its session's in place of the last's.</summary>
    public void Bind(FolderPackages next)
    {
        if (next == model)
        {
            return;
        }
        model.Changed -= OnChanged;
        model.ChangeBegun -= OnChangeBegun;
        model = next;
        listing = null;
        asking?.Cancel();
        List([], null);
        Tell(null);
        Hold(null);
        Follow(next);
        if (IsShown)
        {
            IdeErrors.Observe(RefreshAsync());
        }
    }

    private void Follow(FolderPackages packages)
    {
        packages.Changed += OnChanged;
        packages.ChangeBegun += OnChangeBegun;
    }

    private void OnChangeBegun(object? sender, Words stage) => Hold(ToolWindowWords.PackageWorking);

    /// <summary>A change of the manifest ended: refused with why, failed with the change's own words, or done, the list read
    /// again while the window tells what came of Unity's taking it (<see cref="Told"/>), whenever it hears.</summary>
    private void OnChanged(object? sender, PackageOutcome ended)
    {
        if (ended.Manifest is null)
        {
            return;
        }
        if (!ended.Done)
        {
            Hold(ended.Failure(ToolWindowWords.PackageChangeFailed));
            return;
        }
        IdeErrors.Observe(RefreshAsync(keep: true));
    }

    /// <summary>What became of a change once Unity was told of it, held in the status.</summary>
    public void Told(Words said) => Hold(said);

    /// <summary>The Packages tab, or the Updates tab, listed again.</summary>
    public void ShowTab(bool updates)
    {
        showsUpdates = updates;
        body.Content = packages;
        tabs.Choice = updates ? UpdatesTab : PackagesTab;
        bar.ShowUpdateAll(updates && rows.Count(r => r.MovesTo is not null) > 1);
        Hold(null);
        IdeErrors.Observe(RefreshAsync());
    }

    /// <summary>The Registries tab, the project read again; the package list stays as it was until something of it changes.</summary>
    public void ShowRegistries()
    {
        body.Content = RegistriesView;
        tabs.Choice = RegistriesTab;
        Hold(null);
        IdeErrors.Observe(RefreshAsync());
    }

    /// <summary>Refresh, as the person asks for it: the last change's words give way, and the project read again and listed.</summary>
    public Task RefreshAskedAsync()
    {
        Hold(null);
        return RefreshAsync();
    }

    /// <summary>Lists again: the project's packages with nothing typed, else what the chosen registries find; in the Updates
    /// tab, those a registry has a newer version of. <paramref name="keep"/> keeps a change's words in the status.</summary>
    public async Task RefreshAsync() => await RefreshAsync(keep: false);

    /// <summary>Lists again as the project's files now stand, a change's words kept in the status.</summary>
    public Task FilesChangedAsync() => RefreshAsync(keep: true);

    private async Task RefreshAsync(bool keep)
    {
        asking?.Cancel();
        CancellationTokenSource cancel = asking = new();
        string? chosen = Selected?.Name;
        using IDisposable held = BackgroundWork.Scope();
        UnityListing? read = await model.UnityListedAsync();
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        listing = read;
        Registries(read);
        RegistriesView.Show(read);
        if (!keep)
        {
            Hold(null);
        }
        if (read is null || read.Problem is not null)
        {
            Tell(null);
            List([], null, read?.Problem ?? Refusals.NoUnityProject);
            return;
        }
        if (ShowsRegistries)
        {
            // The packages are listed, and their registries asked, as their tab next shows.
            return;
        }
        IReadOnlyList<UnityPackageRow> installed = [.. read.Packages.Select(p => UnityPackageRow.Of(p, read))];
        try
        {
            if (showsUpdates)
            {
                await UpdatesAsync(read, installed, chosen, cancel);
            }
            else if (Query.Trim().Length == 0)
            {
                Tell(installed.Count > 0 ? Counted(installed, read) : null);
                List(installed, chosen, ToolWindowWords.NoPackagesInstalled);
                await DescribedAsync(read, installed, cancel);
            }
            else
            {
                await SearchAsync(read, chosen, cancel);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // A newer list took its place.
        }
    }

    /// <summary>The Packages tab's rows of registry packages given what their registries say of them (the name each shows
    /// and its description), read while the window is shown, so a row says in either tab what it says in the other.</summary>
    private async Task DescribedAsync(UnityListing read, IReadOnlyList<UnityPackageRow> installed, CancellationTokenSource cancel)
    {
        if (!IsShown || !installed.Any(r => r.Source == UnityPackageSource.Registry))
        {
            return;
        }
        UnityPackageRow[] described = await Task.WhenAll(installed.Select(async r =>
            r.Source == UnityPackageSource.Registry && (await model.UnityDocumentAsync(read, r.Name, cancel.Token)).Document is { } document
                ? r with { DisplayName = document.DisplayName, Description = document.Description } : r));
        if (!cancel.IsCancellationRequested && asking == cancel)
        {
            List(described, Selected?.Name, ToolWindowWords.NoPackagesInstalled);
        }
    }

    /// <summary>The status over the project's packages: how many, how many of them come only through others, and how many
    /// of the manifest's changes Unity has yet to resolve.</summary>
    private static Words Counted(IReadOnlyList<UnityPackageRow> found, UnityListing read)
    {
        Words text = ToolWindowWords.InstalledCount(found.Count);
        if (found.Count(r => r.Installed?.Transitive == true) is int brought and > 0)
        {
            text = Clauses.Beside(text, ToolWindowWords.TransitiveCount(brought));
        }
        return read.Unresolved > 0 ? Clauses.Beside(text, UnityPackagesWords.UnresolvedCount(read.Unresolved)) : text;
    }

    /// <summary>The Updates tab: each package the manifest names at a registry's version that its registry, where chosen, has a
    /// newer version of the project's editor takes, and each it names at a Git repository's version tag that the repository
    /// has a newer one of, read while the window is shown.</summary>
    private async Task UpdatesAsync(UnityListing read, IReadOnlyList<UnityPackageRow> installed, string? chosen, CancellationTokenSource cancel)
    {
        checking = true;
        string from = ChosenRegistry;
        // Rows of updates checked before stay while they are checked again, so their details and an open choice stay too.
        if (rows.Count == 0 || rows.Any(r => r.MovesTo is null && r.HeldBack is null))
        {
            List([], null, ToolWindowWords.CheckingForUpdates);
        }
        bool pre = prerelease.IsChecked == true;
        // The registry chosen scopes the updates as it does a search; a Git package is of none.
        UnityPackageRow[] asked = [.. installed.Where(r => r.Installed is { Direct: true } && (r.Source == UnityPackageSource.Registry
            ? from.Length == 0 || UnityRegistries.Same(r.Registry, from) : r.Revision is not null && from.Length == 0))];
        (UnityPackageRow? Update, Words? Why)[] answers = IsShown
            ? await Task.WhenAll(asked.Select(async r =>
            {
                if (r.Git is { } address)
                {
                    (IReadOnlyList<string>? tags, Words? unread) = await model.UnityTagsAsync(read, address, cancel.Token);
                    return (tags is not null && address.Newer(tags, pre) is { } newer ? r with { MovesTo = newer } : null, unread);
                }
                (UnityPackageDocument? document, Words? why) = await model.UnityDocumentAsync(read, r.Name, cancel.Token);
                return (document is null ? null : Update(r, document, read.Editor, pre), why);
            }))
            : [];
        checking = false;
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        UnityPackageRow[] newer = [.. answers.Select(a => a.Update).OfType<UnityPackageRow>()];
        Words? unanswered = answers.Select(a => a.Why).OfType<Words>().FirstOrDefault();
        int moves = newer.Count(r => r.MovesTo is not null);
        int held = newer.Count(r => r.HeldBack is not null);
        Words found = moves > 0 ? ToolWindowWords.UpdatesFound(moves) : ToolWindowWords.NoUpdatesAvailable;
        // An empty list says itself; the status counts what is listed, those held back among them.
        Tell(newer.Length == 0 ? null : unanswered ?? (held > 0 ? Clauses.Beside(found, UnityPackagesWords.HeldBackCount(held)) : found),
            answers.Select(a => a.Why).OfType<Words>().Distinct().ToList());
        List(newer, chosen, asked.Length == 0 || unanswered is null ? ToolWindowWords.EveryPackageUpToDate : unanswered);
        ToolButtons.Grey(updateAll, UpdateAllWhyNot, UnityPackagesWords.UpdateAllTip(moves));
    }

    /// <summary>A package's row in the Updates tab: moved to the newest version its registry has that the project's editor
    /// takes, above what the manifest asks for, and held back, saying why, where a newer one needs a newer editor; null
    /// where neither is so.</summary>
    private static UnityPackageRow? Update(UnityPackageRow row, UnityPackageDocument document, string? editor, bool prerelease)
    {
        string? newest = document.NewestFor(editor, prerelease);
        string? moves = newest is not null && VersionOrder.Instance.Compare(newest, row.Version) > 0 ? newest : null;
        string? beyond = document.Offered(prerelease).FirstOrDefault();
        Words? held = beyond is not null && beyond != newest && VersionOrder.Instance.Compare(beyond, moves ?? row.Version) > 0 && document.EditorOf(beyond) is { } least
            ? UnityPackagesWords.NeedsEditor(Words.Verbatim(beyond), Words.Verbatim(least), Words.Verbatim(editor ?? string.Empty)) : null;
        return moves is null && held is null ? null : row with { MovesTo = moves, HeldBack = held, DisplayName = document.DisplayName, Description = document.Description };
    }

    /// <summary>What the chosen registries find for the query (<see cref="FolderPackages.UnitySearchAsync"/>), read while the
    /// window is shown.</summary>
    private async Task SearchAsync(UnityListing read, string? chosen, CancellationTokenSource cancel)
    {
        string query = Query.Trim();
        IReadOnlyList<(Words Name, string Url)> asked = ChosenRegistry is { Length: > 0 } one
            ? [.. read.Registries.Where(r => UnityRegistries.Same(r.Url, one))] : read.Registries;
        Tell(UnityPackagesWords.Searching(Plural.Listed([.. asked.Select(r => r.Name)])));
        if (!IsShown)
        {
            return;
        }
        (IReadOnlyList<(UnityRegistryPackage Package, string Registry)> answered, IReadOnlyList<Words> problems) =
            await model.UnitySearchAsync(read, asked, query, prerelease.IsChecked == true, cancel.Token);
        UnityPackageRow[] found = [.. answered.Select(a => UnityPackageRow.Found(a.Package, a.Registry, read))];
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        // What the empty list says is not said again beside it.
        Tell(found.Length > 0 && problems.Count > 0 ? problems.Aggregate(Clauses.Then) : null, problems);
        List(found, chosen, problems.Count > 0 ? problems.Aggregate(Clauses.Then) : UnityPackagesWords.NothingFound);
    }

    /// <summary>The chooser's choices from the manifest's registries, its choice kept while it is still there.</summary>
    private void Registries(UnityListing? read)
    {
        string was = ChosenRegistry;
        choosing = true;
        try
        {
            (Words Name, string Url)[] offered = [(UnityPackagesWords.AllRegistries, AllRegistries), .. read?.Registries ?? []];
            ComboBoxItem[] choices = DropDown.Choices(offered.Select(r => r.Name));
            for (int i = 0; i < choices.Length; i++)
            {
                choices[i].Tag = offered[i].Url;
            }
            chooser.ItemsSource = choices;
            chooser.SelectedItem = chooser.Items.OfType<ComboBoxItem>().FirstOrDefault(c => c.Tag is string url && url == was) ?? chooser.Items.OfType<ComboBoxItem>().First();
        }
        finally
        {
            choosing = false;
        }
    }

    /// <summary>Shows rows, the package chosen now, or before, chosen again, else the first; <paramref name="none"/> while there are none.</summary>
    private void List(IReadOnlyList<UnityPackageRow> listed, string? chosen, Words? none = null)
    {
        rows = listed;
        listEmpty.Say(checking ? ToolWindowWords.CheckingForUpdates : none);
        listEmpty.IsVisible = rows.Count == 0;
        // What the person chose as the list was read again is their choice, over the one it was asked with.
        string? wanted = Selected?.Name ?? chosen;
        int again = wanted is null ? -1 : rows.ToList().FindIndex(r => r.Name == wanted);
        // The choice is taken once the rows are in, not as they are swapped, so details that still stand are kept.
        relisting = true;
        try
        {
            keys.Listed(() =>
            {
                list.ItemsSource = rows;
                list.SelectedIndex = again >= 0 ? again : rows.Count > 0 ? 0 : -1;
            });
        }
        finally
        {
            relisting = false;
        }
        bar.ShowUpdateAll(showsUpdates && rows.Count(r => r.MovesTo is not null) > 1);
        IdeErrors.Observe(ShowAsync());
    }

    private void Hold(Words? words)
    {
        outcome = words;
        ShowStatus();
    }

    /// <summary>The list's words in the status, <paramref name="each"/> the registries' problems it joins, each on a line of
    /// the status's tip.</summary>
    private void Tell(Words? words, IReadOnlyList<Words>? each = null)
    {
        listed = words;
        problemsTip = each is { Count: > 1 } ? each.Aggregate(Clauses.Below) : null;
        ShowStatus();
    }

    /// <summary>The status: a change's words while held, the list's own on hover, else the list's, the registries' problems
    /// each on a line of its tip.</summary>
    private void ShowStatus()
    {
        ShownWords.Set(status, TextBlock.TextProperty, outcome ?? listed);
        ShownWords.Set(status, ToolTip.TipProperty, outcome is not null ? listed : problemsTip);
    }

    /// <summary>Why a change can't be made: the folder not trusted, or another package change under way; null where it can.</summary>
    private Words? WhyNot => model.Unread() ?? (model.IsBusy ? Refusals.PackageChangeUnderWay : null);

    /// <summary>Why Update All can't run: what refuses any change, or no update listed.</summary>
    public Words? UpdateAllWhyNot => !showsUpdates ? Refusals.UpdatesNotShown : WhyNot ?? (checking ? ToolWindowWords.CheckingUpdatesWhy
        : rows.Any(r => r.MovesTo is not null) ? null : ToolWindowWords.NoUpdatesAvailable);

    /// <summary>Moves every package the Updates tab lists to its newest version, one change of the manifest.</summary>
    public async Task<bool> UpdateAllAsync()
    {
        UnityPackageRow[] moving = [.. rows.Where(r => r.MovesTo is not null)];
        if (UpdateAllWhyNot is { } why || listing is not { } read)
        {
            Hold(UpdateAllWhyNot ?? Refusals.NoUnityProject);
            return false;
        }
        PackageOutcome ended = await model.UnitySetAsync(read.Project, [.. moving.Select(r => (r.Name, (string?)r.GivenAt(r.MovesTo!)))],
            UnityPackagesWords.UpdatingAll(moving.Length), UnityPackagesWords.UpdateAllNamed(moving.Length));
        ActionWork.Tell(ended.Done, ended.Ending);
        return Said(ended);
    }

    /// <summary>Adds the chosen package at the chosen version, or moves it there.</summary>
    public async Task<bool> SetChosenAsync() =>
        Selected is { } row && ChosenVersion is { Length: > 0 } version && listing is { } read && Said(await model.UnitySetAsync(read, row.Name, row.GivenAt(version), version));

    /// <summary>Takes the chosen package's line out of the manifest.</summary>
    public async Task<bool> RemoveChosenAsync() =>
        Selected is { Installed.Direct: true } row && listing is { } read && Said(await model.UnitySetAsync(read, row.Name, null));

    /// <summary>Pins the chosen package at its version or has its tests loaded (<paramref name="member"/>, the manifest's list), or no more.</summary>
    public async Task<bool> ListChosenAsync(string member, bool listed) =>
        Selected is { } row && listing is { } read && Said(await model.UnityListAsync(read, member, row.Name, listed));

    /// <summary>A scoped registry added, changed or taken out (<see cref="FolderPackages.UnityRegistryAsync"/>), as the Registries tab asks.</summary>
    internal async Task<PackageOutcome?> SetRegistryAsync(UnityScopedRegistry? had, UnityScopedRegistry? now) =>
        listing is { } read ? await model.UnityRegistryAsync(read, had, now) : null;

    /// <summary>Why the Registries tab changes nothing now; null where it can.</summary>
    internal Words? RegistriesWhyNot => listing is null ? Refusals.NoUnityProject : listing.Problem ?? WhyNot;

    private bool Said(PackageOutcome ended)
    {
        if (ended.Refused is { } why)
        {
            Hold(why);
        }
        return ended.Done;
    }

    /// <summary>The chosen package's details: its name and versions with what can be done, its own name where it shows
    /// another, what it says of itself, where it comes from, the version installed (and what the manifest asks for that
    /// Unity has yet to resolve), what it depends on or what brings it in, and a word where the version chosen needs a newer
    /// editor. Its versions offered hold the version installed in its place, prerelease or not, and the one chosen first is
    /// the newest the project's editor takes where that is newer than the version installed, as the Updates tab's.</summary>
    private async Task ShowAsync()
    {
        // A list read again that keeps the chosen package as it stood keeps its details, an open version choice among them.
        string? key = Selected is { } kept ? DetailsKeyOf(kept) : null;
        if (key is not null && key == detailsKey)
        {
            return;
        }
        detailsKey = key;
        showing?.Cancel();
        CancellationTokenSource cancel = showing = new();
        details.Children.Clear();
        Versions = [];
        if (Selected is not { } row || listing is not { } read)
        {
            return;
        }
        using IDisposable held = BackgroundWork.Scope();
        UnityPackageDocument? document = null;
        IReadOnlyList<string>? tags = null;
        Words? untold = null;
        if (row.Source is UnityPackageSource.Registry or UnityPackageSource.Git && IsShown)
        {
            try
            {
                if (row.Git is { } address)
                {
                    (tags, untold) = await model.UnityTagsAsync(read, address, cancel.Token);
                }
                else if (row.Source == UnityPackageSource.Registry)
                {
                    document = (await model.UnityDocumentAsync(read, row.Name, cancel.Token)).Document;
                }
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return;
            }
        }
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        if (IsShown && (row.Source == UnityPackageSource.Registry && document is null || untold is not null))
        {
            // Details its registry or its repository didn't answer for are made again as the list is read again.
            detailsKey = null;
        }
        bool pre = prerelease.IsChecked == true;
        string? installed = row.Installed is { Versioned: true } entry ? entry.Version : row.Revision;
        IReadOnlyList<string> offered = document?.Offered(pre) ?? (tags is null ? [] : row.Git!.Offered(tags, pre));
        Versions = installed is null || offered.Count == 0 || offered.Contains(installed) ? offered
            : row.Git is not null ? [.. offered, installed] : [.. offered.Append(installed).OrderByDescending(v => v, VersionOrder.Instance)];
        string? newest = document?.NewestFor(read.Editor, pre);
        ChosenVersion = row.MovesTo ?? (row.Git is { } git ? git.Newer(tags ?? [], pre) ?? installed : installed is null ? newest ?? document?.Latest ?? row.Version
            : newest is not null && VersionOrder.Instance.Compare(newest, installed) > 0 ? newest : installed);
        string shown = document?.DisplayName ?? row.DisplayName;
        StackPanel warned = new() { Spacing = Gaps.Normal };
        WrapPanel title = new() { ItemSpacing = Gaps.Wide, LineSpacing = Gaps.Normal };
        title.Children.Add(new WrappingWords { Classes = { StyleClasses.PageTitle }, Text = shown, VerticalAlignment = VerticalAlignment.Center });
        if (Versions.Count > 0)
        {
            ComboBox picker = new ToolDropDown { Name = "Versions", ItemsSource = Versions, SelectedItem = Versions.Contains(ChosenVersion) ? ChosenVersion : null, VerticalAlignment = VerticalAlignment.Center };
            picker[ShownWords.NameProperty] = ToolWindowWords.VersionOf(Words.Verbatim(row.Name));
            picker.SelectionChanged += (_, _) =>
            {
                ChosenVersion = picker.SelectedItem as string;
                Acts(row, read, document, title, warned);
            };
            title.Children.Add(picker);
        }
        details.Children.Add(title);
        if (shown != row.Name)
        {
            details.Children.Add(MutedText.Wrapped(Words.Verbatim(row.Name)));
        }
        if ((document?.Description ?? row.Description) is { Length: > 0 } description)
        {
            details.Children.Add(new WrappingWords { Text = description });
        }
        details.Children.Add(MutedText.Wrapped(row.From));
        if (untold is not null)
        {
            details.Children.Add(MutedText.Wrapped(untold));
        }
        if ((row.UnresolvedSaid ?? InstalledSaid(row.Installed)) is { } version)
        {
            details.Children.Add(MutedText.Wrapped(version));
        }
        if (row.Installed is { Transitive: true, BroughtBy.Count: > 0 } brought)
        {
            details.Children.Add(MutedText.Wrapped(UnityPackagesWords.BroughtInBy(Plural.Listed(Words.Names(brought.BroughtBy)))));
        }
        if (row.Installed is { Dependencies.Count: > 0 } depends)
        {
            details.Children.Add(MutedText.Wrapped(UnityPackagesWords.DependsOn(Plural.Listed(Words.Names(depends.Dependencies.Select(d => $"{d.Key} {d.Value}"))))));
        }
        details.Children.Add(warned);
        Acts(row, read, document, title, warned);
        if (row.Installed is { Direct: true, Source: UnityPackageSource.Registry or UnityPackageSource.Builtin })
        {
            details.Children.Add(Listing("Pin", UnityPackagesWords.PinPackage, UnityPackagesWords.PinPackageTip, UnityManifest.PinnedMember, read.Manifest.Pinned.Contains(row.Name)));
        }
        if (row.Installed is { Source: not (UnityPackageSource.Embedded or UnityPackageSource.Builtin) })
        {
            details.Children.Add(Listing("Tests", UnityPackagesWords.LoadTests, UnityPackagesWords.LoadTestsTip, UnityManifest.TestablesMember, read.Manifest.Testables.Contains(row.Name)));
        }
    }

    /// <summary>A box over whether a list of the manifest's names the chosen package, written as it is ticked.</summary>
    private CheckBox Listing(string name, Words label, Words tip, string member, bool listed)
    {
        CheckBox box = new() { Name = name, [ShownWords.ContentProperty] = label, IsChecked = listed };
        ToolButtons.Grey(ToolButtons.Tip(box, tip), WhyNot);
        box.IsCheckedChanged += (_, _) =>
        {
            keys.Pressed();
            IdeErrors.Observe(ListChosenAsync(member, box.IsChecked == true));
        };
        return box;
    }

    /// <summary>What a package's details are made from: its row as it now stands, Prerelease, whether the window shows and why
    /// its buttons grey. The same key keeps the details shown.</summary>
    private string DetailsKeyOf(UnityPackageRow row) => string.Join('\u001f', row.Name, row.Version, row.Source, row.MovesTo, row.HeldBack?.English,
        row.Installed?.Given, row.Installed?.Resolved, row.Installed?.Unresolved, row.Installed?.Transitive, prerelease.IsChecked == true, showsUpdates,
        listing?.Project, IsShown, WhyNot?.English, listing?.Manifest.Pinned.Contains(row.Name), listing?.Manifest.Testables.Contains(row.Name));

    /// <summary>The version the project has of a package, in words, and what Unity resolved above what the manifest asks
    /// for where it did; null for one it lacks, or one of no version (an address, a path).</summary>
    private static Words? InstalledSaid(UnityPackageEntry? installed) => installed switch
    {
        { Versioned: true, Direct: true, Resolved: { } resolved } when resolved != installed.Version
            => UnityPackagesWords.ResolvedAbove(Words.Verbatim(installed.Version), Words.Verbatim(resolved)),
        { Versioned: true } => UnityPackagesWords.InstalledAt(Words.Verbatim(installed.Version)),
        _ => null,
    };

    /// <summary>The chosen package's buttons beside its versions, as the version chosen stands: Add for one the manifest
    /// lacks, Update or Downgrade for one it names at another version, Remove for one it names; each greyed saying why while
    /// it can't act, and a word where the version chosen needs a newer editor than the project's.</summary>
    private void Acts(UnityPackageRow row, UnityListing read, UnityPackageDocument? document, WrapPanel title, Panel warned)
    {
        foreach (Button old in title.Children.OfType<Button>().ToList())
        {
            title.Children.Remove(old);
        }
        warned.Children.Clear();
        string? least = ChosenVersion is { } chosen ? document?.EditorOf(chosen) : null;
        Words? tooOld = least is not null && !UnityRegistryAnswers.Takes(read.Editor, least)
            ? UnityPackagesWords.NeedsEditor(Words.Verbatim(ChosenVersion!), Words.Verbatim(least), Words.Verbatim(read.Editor ?? string.Empty)) : null;
        if (tooOld is not null)
        {
            warned.Children.Add(MutedText.Wrapped(tooOld));
        }
        bool direct = row.Installed is { Direct: true };
        string? now = row.Git is null ? row.Installed?.Version : row.Revision;
        if (row.Source is UnityPackageSource.Registry or UnityPackageSource.Git && ChosenVersion is { Length: > 0 } version && (!direct || version != now))
        {
            // From a branch or a commit to a tag is an update: neither stands before or after the other.
            int move = !direct ? 1 : row.Git is { } git ? git.Moves(version) is 0 ? 1 : git.Moves(version) : VersionOrder.Instance.Compare(version, now);
            Words label = !direct ? UnityPackagesWords.AddPackage : move > 0 ? ToolWindowWords.UpdatePackage : ToolWindowWords.DowngradePackage;
            title.Children.Add(Act("Set", label, tooOld ?? WhyNot, SetChosenAsync));
        }
        if (direct)
        {
            title.Children.Add(Act("Remove", ToolWindowWords.RemovePackage, WhyNot, RemoveChosenAsync));
        }
    }

    private Button Act(string name, Words label, Words? whyNot, Func<Task<bool>> run)
    {
        Button button = new() { Name = name, [ShownWords.ContentProperty] = label, VerticalAlignment = VerticalAlignment.Center };
        ToolButtons.Grey(button, whyNot);
        button.Click += (_, _) =>
        {
            keys.Pressed();
            IdeErrors.Observe(run());
        };
        return button;
    }

    /// <summary>A package's row: its icon, its name (strong where the manifest names it), its version muted (with the one the
    /// Updates tab moves it to; none for an address or a path), a tag saying where it comes from other than a registry, one
    /// where only others bring it in, one where it is pinned, one where Unity has yet to resolve what the manifest asks and one
    /// where a newer version is held back, each saying why on hover, its description or where it comes from on hover too, and what brings it in.
    /// In a narrow list the name is cut first, its version and tags kept whole after it.</summary>
    private static Control Row()
    {
        RowIcon icon = new() { Margin = new Thickness(Gaps.Small, 0, Gaps.Small, 0) };
        icon.DataKey = IconKeys.Package;
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock version = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        version.Classes.Add(StyleClasses.Muted);
        Border source = Tags.Said(UnityPackagesWords.EmbeddedTag);
        Border transitive = Tags.Said(ToolWindowWords.TransitiveTag);
        Border pinned = Tags.Said(UnityPackagesWords.PinnedTag);
        ShownWords.Set(pinned, ToolTip.TipProperty, UnityPackagesWords.PinPackageTip);
        Border unresolved = Tags.Said(UnityPackagesWords.UnresolvedTag);
        Border held = Tags.Said(ToolWindowWords.HeldBackTag);
        foreach (Border tag in (Border[])[source, transitive, pinned, unresolved, held])
        {
            tag.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        }
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { icon, name, version, source, transitive, pinned, unresolved, held } };
        foreach (Control kept in (Control[])[version, source, transitive, pinned, unresolved, held])
        {
            ShrinkingRow.SetKeepsWidth(kept, true);
        }
        return line.Showing<UnityPackageRow>(row =>
        {
            name.Text = row.Name;
            name.Classes.Set(StyleClasses.Strong, row.Installed?.Direct == true);
            version.IsVisible = row.VersionShown is not null;
            ShownWords.Set(version, TextBlock.TextProperty, row.VersionShown is not { } shown ? null
                : row.MovesTo is { } newer ? ToolWindowWords.VersionMovesTo(Words.Verbatim(shown), Words.Verbatim(newer)) : Words.Verbatim(shown));
            Words? tag = row.Installed is null ? null : SourceTag(row.Source);
            source.IsVisible = tag is not null;
            ShownWords.Set(Tags.WordsOf(source), TextBlock.TextProperty, tag);
            ShownWords.Set(source, ToolTip.TipProperty, tag is null ? null : row.From);
            Words? brought = row.Installed is { Transitive: true, BroughtBy.Count: > 0 } entry ? UnityPackagesWords.BroughtInBy(Plural.Listed(Words.Names(entry.BroughtBy))) : null;
            transitive.IsVisible = row.Installed?.Transitive == true;
            ShownWords.Set(transitive, ToolTip.TipProperty, brought);
            pinned.IsVisible = row.Pinned;
            unresolved.IsVisible = row.UnresolvedSaid is not null;
            ShownWords.Set(unresolved, ToolTip.TipProperty, row.UnresolvedSaid);
            held.IsVisible = row.HeldBack is not null;
            ShownWords.Set(held, ToolTip.TipProperty, row.HeldBack);
            Words about = row.Description.Length > 0 ? Clauses.Below(Words.Verbatim(row.Description), row.From) : row.From;
            ShownWords.Set(line, ToolTip.TipProperty, brought is null ? about : Clauses.Below(about, brought));
        });
    }

    /// <summary>A row's tag for where its package comes from; none for a registry's.</summary>
    private static Words? SourceTag(UnityPackageSource source) => source switch
    {
        UnityPackageSource.Builtin => UnityPackagesWords.BuiltinTag,
        UnityPackageSource.Embedded => UnityPackagesWords.EmbeddedTag,
        UnityPackageSource.Local or UnityPackageSource.LocalTarball => UnityPackagesWords.LocalTag,
        UnityPackageSource.Git => UnityPackagesWords.GitTag,
        _ => null,
    };
}
