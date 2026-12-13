using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

/// <summary>A package as the Unity Packages window lists it: its name, the name it shows, its version (the project's, else
/// the registry's newest), what it says of itself, the project's entry of it (null for one a search found that the project
/// lacks), the registry it comes from, and the newer version the Updates tab moves it to.</summary>
public sealed record UnityPackageRow(string Name, string DisplayName, string Version, string Description, UnityPackageEntry? Installed, string Registry)
{
    public string? MovesTo { get; init; }

    public UnityPackageSource Source => Installed?.Source ?? UnityPackageSource.Registry;

    /// <summary>The project's entry of a package as a row, from the registry its name maps to.</summary>
    public static UnityPackageRow Of(UnityPackageEntry entry, UnityManifest manifest) =>
        new(entry.Name, entry.Name, entry.Version, string.Empty, entry, manifest.RegistryOf(entry.Name));
}

/// <summary>The Unity Packages window, the NuGet window's shape over a Unity project's packages: its Packages and Updates
/// tabs in its header; Packages lists the project's packages with nothing typed (each with its version and where it comes
/// from, those only others bring in tagged), else what the registries chosen beside the query find; the chosen package's
/// versions from its registry and Add, Update, Downgrade or Remove, each a change of the manifest's line alone, one command
/// of Undo, which Unity resolves and fetches (<see cref="FolderPackages.UnitySetAsync"/>). Updates lists those a registry
/// has a newer version of that the project's editor takes. Nothing is read while the folder is not trusted, and the
/// registries are asked only while the window is shown. A view over the session's <see cref="FolderPackages"/>.</summary>
public sealed class UnityPackagesView : DockPanel, IPackageWindow
{
    private const string PackagesTab = "Packages";
    private const string UpdatesTab = "Updates";

    /// <summary>The choice of every registry the manifest names.</summary>
    private const string AllRegistries = "";

    /// <summary>Its tabs' names, Packages and Updates, in their order.</summary>
    public static IReadOnlyList<Words> TabNames { get; } = [ToolWindowWords.PackagesTab, ToolWindowWords.UpdatesTab];

    private readonly ToolTabs.Strip<string> tabs = new();
    private readonly TextBox search;
    private readonly ComboBox chooser;
    private readonly CheckBox prerelease;
    private readonly Button updateAll;
    private readonly TextBlock status;
    private readonly ListBox list;
    private readonly EmptyState listEmpty = new() { IsVisible = false };
    private readonly StackPanel details;
    private readonly Debounce typing;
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

    /// <param name="folder">The folder's packages, whose Unity project the window lists and changes.</param>
    public UnityPackagesView(FolderPackages folder)
    {
        model = folder;
        tabs.Add(PackagesTab, TabNames[0]);
        tabs.Add(UpdatesTab, TabNames[1]);
        tabs.Chosen += (_, tab) => ShowTab(tab == UpdatesTab);
        search = SearchBox.Searching(UnityPackagesWords.SearchPackages);
        PackageBar bar = new(this, UnityPackagesWords.RegistriesSearched, UnityPackagesWords.RegistriesSearchedTip,
            (AppActions.UnityPackagesRefresh, ActionTitles.UnityPackagesRefresh), AppActions.UnityPackagesUpdateAll);
        chooser = bar.Chooser;
        prerelease = bar.Prerelease;
        status = bar.Status;
        updateAll = bar.UpdateAll;
        typing = bar.Typing(search, RefreshAsync);
        list = new ListBox { Classes = { StyleClasses.Tree } };
        ReusedRows.Use(list, Row);
        ListFilter.Over(search, list);
        list.SelectionChanged += (_, _) => IdeErrors.Observe(ShowAsync());
        details = new StackPanel { Spacing = Gaps.Normal, Margin = new Thickness(ListRow.TextStart, Gaps.Wide) };
        DockPanel packages = new();
        packages.Children.Add(ToolBars.Top(ToolBars.Flow(search, chooser, prerelease, bar.Refresh, updateAll, status)));
        packages.Children.Add(new PaneSplit(new Panel { Children = { list, listEmpty } }, new ScrollViewer { Content = details }, "2*,1,3*"));
        Children.Add(packages);
        tabs.Choice = PackagesTab;
        Follow(model);
        AttachedToVisualTree += (_, _) =>
        {
            IdeErrors.Observe(RefreshAsync());
            Dispatcher.UIThread.Post(() => search.Focus(), DispatcherPriority.Loaded);
        };
    }

    /// <summary>One of the window's actions asked for by its button.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>The Packages and Updates tabs, for the tool window's header.</summary>
    public Control Tabs => tabs;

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
        tabs.Choice = updates ? UpdatesTab : PackagesTab;
        updateAll.IsVisible = updates;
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
        IReadOnlyList<UnityPackageRow> installed = [.. read.Packages.Select(p => UnityPackageRow.Of(p, read.Manifest))];
        try
        {
            if (showsUpdates)
            {
                await UpdatesAsync(read, installed, chosen, cancel);
            }
            else if (Query.Trim().Length == 0)
            {
                Tell(Counted(installed));
                List(installed, chosen, ToolWindowWords.NoPackagesInstalled);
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

    /// <summary>The status over the project's packages: how many, how many of them come only through others.</summary>
    private static Words Counted(IReadOnlyList<UnityPackageRow> found)
    {
        Words text = ToolWindowWords.InstalledCount(found.Count);
        return found.Count(r => r.Installed?.Transitive == true) is int brought and > 0 ? Clauses.Beside(text, ToolWindowWords.TransitiveCount(brought)) : text;
    }

    /// <summary>The Updates tab: each package the manifest names at a registry's version that its registry has a newer
    /// version of the project's editor takes, read while the window is shown.</summary>
    private async Task UpdatesAsync(UnityListing read, IReadOnlyList<UnityPackageRow> installed, string? chosen, CancellationTokenSource cancel)
    {
        checking = true;
        List([], null, ToolWindowWords.CheckingForUpdates);
        UnityPackageRow[] asked = [.. installed.Where(r => r.Installed is { Direct: true, Source: UnityPackageSource.Registry })];
        (UnityPackageRow Row, UnityPackageDocument? Document, Words? Why)[] answers = IsShown
            ? await Task.WhenAll(asked.Select(async r =>
            {
                (UnityPackageDocument? document, Words? why) = await model.UnityDocumentAsync(read, r.Name, cancel.Token);
                return (r, document, why);
            }))
            : [];
        checking = false;
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        bool pre = prerelease.IsChecked == true;
        List<UnityPackageRow> newer = [];
        foreach ((UnityPackageRow row, UnityPackageDocument? document, Words? _) in answers)
        {
            if (document?.NewestFor(read.Editor, pre) is { } newest && VersionOrder.Instance.Compare(newest, row.Version) > 0)
            {
                newer.Add(row with { MovesTo = newest, DisplayName = document.DisplayName, Description = document.Description });
            }
        }
        Words? unanswered = answers.Select(a => a.Why).OfType<Words>().FirstOrDefault();
        Tell(unanswered ?? ToolWindowWords.UpdatesFound(newer.Count));
        List(newer, chosen, asked.Length == 0 || unanswered is null ? ToolWindowWords.EveryPackageUpToDate : unanswered);
        ToolButtons.Grey(updateAll, UpdateAllWhyNot, UnityPackagesWords.UpdateAllTip(newer.Count));
    }

    /// <summary>What the chosen registries find for the query (<see cref="FolderPackages.UnitySearchAsync"/>), read while the
    /// window is shown.</summary>
    private async Task SearchAsync(UnityListing read, string? chosen, CancellationTokenSource cancel)
    {
        string query = Query.Trim();
        IReadOnlyList<(string Name, string Url)> asked = ChosenRegistry is { Length: > 0 } one
            ? [.. read.Registries.Where(r => UnityRegistries.Same(r.Url, one))] : read.Registries;
        Tell(UnityPackagesWords.Searching(Plural.Listed(Words.Names(asked.Select(r => r.Name)))));
        if (!IsShown)
        {
            return;
        }
        (IReadOnlyList<(UnityRegistryPackage Package, string Registry)> answered, IReadOnlyList<Words> problems) =
            await model.UnitySearchAsync(read, asked, query, prerelease.IsChecked == true, cancel.Token);
        UnityPackageRow[] found = [.. answered.Select(a => new UnityPackageRow(a.Package.Name, a.Package.DisplayName, a.Package.Version, a.Package.Description,
            read.Packages.FirstOrDefault(i => i.Name == a.Package.Name), a.Registry))];
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        Tell(problems.Count > 0 ? problems.Aggregate(Clauses.Then) : found.Length == 0 ? UnityPackagesWords.NothingFound : null);
        List(found, chosen, problems.Count > 0 && found.Length == 0 ? problems[0] : UnityPackagesWords.NothingFound);
    }

    /// <summary>The chooser's choices from the manifest's registries, its choice kept while it is still there.</summary>
    private void Registries(UnityListing? read)
    {
        string was = ChosenRegistry;
        choosing = true;
        try
        {
            chooser.ItemsSource = new[] { (Name: UnityPackagesWords.AllRegistries, Url: AllRegistries) }
                .Concat((read?.Registries ?? []).Select(r => (Name: Words.Verbatim(r.Name), r.Url)))
                .Select(r => new ComboBoxItem { Tag = r.Url, [ShownWords.ContentProperty] = r.Name }).ToList();
            chooser.SelectedItem = chooser.Items.OfType<ComboBoxItem>().FirstOrDefault(c => c.Tag is string url && url == was) ?? chooser.Items.OfType<ComboBoxItem>().First();
        }
        finally
        {
            choosing = false;
        }
    }

    /// <summary>Shows rows, the package chosen before chosen again, else the first; <paramref name="none"/> while there are none.</summary>
    private void List(IReadOnlyList<UnityPackageRow> listed, string? chosen, Words? none = null)
    {
        rows = listed;
        list.ItemsSource = rows;
        listEmpty.Say(checking ? ToolWindowWords.CheckingForUpdates : none);
        listEmpty.IsVisible = rows.Count == 0;
        int again = chosen is null ? -1 : rows.ToList().FindIndex(r => r.Name == chosen);
        list.SelectedIndex = again >= 0 ? again : rows.Count > 0 ? 0 : -1;
    }

    private void Hold(Words? words)
    {
        outcome = words;
        ShownWords.Set(status, TextBlock.TextProperty, outcome ?? listed);
    }

    private void Tell(Words? words)
    {
        listed = words;
        ShownWords.Set(status, TextBlock.TextProperty, outcome ?? listed);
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
        return Said(await model.UnitySetAsync(read.Project, [.. moving.Select(r => (r.Name, (string?)r.MovesTo))],
            UnityPackagesWords.UpdatingAll(moving.Length), UnityPackagesWords.UpdateAllNamed(moving.Length)));
    }

    /// <summary>Adds the chosen package at the chosen version, or moves it there.</summary>
    public async Task<bool> SetChosenAsync() =>
        Selected is { } row && ChosenVersion is { Length: > 0 } version && listing is { } read && Said(await model.UnitySetAsync(read, row.Name, version));

    /// <summary>Takes the chosen package's line out of the manifest.</summary>
    public async Task<bool> RemoveChosenAsync() =>
        Selected is { Installed.Direct: true } row && listing is { } read && Said(await model.UnitySetAsync(read, row.Name, null));

    private bool Said(PackageOutcome ended)
    {
        if (ended.Refused is { } why)
        {
            Hold(why);
        }
        return ended.Done;
    }

    /// <summary>The chosen package's details: its name and versions with what can be done, what it says of itself, where it
    /// comes from, what it depends on or what brings it in, and a word where the version chosen needs a newer editor.</summary>
    private async Task ShowAsync()
    {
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
        if (row.Source == UnityPackageSource.Registry && IsShown)
        {
            try
            {
                document = (await model.UnityDocumentAsync(read, row.Name, cancel.Token)).Document;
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
        Versions = document?.Offered(prerelease.IsChecked == true) ?? [];
        ChosenVersion = row.MovesTo ?? (row.Installed is null ? document?.NewestFor(read.Editor, prerelease.IsChecked == true) ?? row.Version : row.Version);
        StackPanel warned = new() { Spacing = Gaps.Normal };
        WrapPanel title = new() { ItemSpacing = Gaps.Wide, LineSpacing = Gaps.Normal };
        title.Children.Add(new WrappingWords { Classes = { StyleClasses.PageTitle }, Text = document?.DisplayName ?? row.DisplayName, VerticalAlignment = VerticalAlignment.Center });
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
        details.Children.Add(MutedText.Wrapped(Words.Verbatim(row.Name)));
        if ((document?.Description ?? row.Description) is { Length: > 0 } description)
        {
            details.Children.Add(new WrappingWords { Text = description });
        }
        details.Children.Add(MutedText.Wrapped(SourceSaid(row, read)));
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
    }

    /// <summary>Where a package comes from, in words.</summary>
    private static Words SourceSaid(UnityPackageRow row, UnityListing read)
    {
        string given = row.Installed?.Given ?? row.Version;
        return row.Source switch
        {
            UnityPackageSource.Builtin => UnityPackagesWords.FromEditor,
            UnityPackageSource.Embedded => UnityPackagesWords.Embedded(Words.Verbatim(PathNames.Shown(Path.Combine(read.Project, Passenger.Workspace.UnityProject.Packages), read.Project))),
            UnityPackageSource.Local => UnityPackagesWords.FromFolder(Words.Verbatim(given)),
            UnityPackageSource.LocalTarball => UnityPackagesWords.FromTarball(Words.Verbatim(given)),
            UnityPackageSource.Git => UnityPackagesWords.FromGit(Words.Verbatim(given)),
            _ => UnityPackagesWords.FromRegistry(read.Registries.FirstOrDefault(r => UnityRegistries.Same(r.Url, row.Registry)).Name is { } name ? Words.Verbatim(name) : Words.Verbatim(row.Registry)),
        };
    }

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
        if (row.Source == UnityPackageSource.Registry && ChosenVersion is { Length: > 0 } version && (!direct || version != row.Installed!.Version))
        {
            int move = direct ? VersionOrder.Instance.Compare(version, row.Installed!.Version) : 1;
            Words label = !direct ? UnityPackagesWords.AddPackage : move > 0 ? ToolWindowWords.UpdatePackage : ToolWindowWords.DowngradePackage;
            title.Children.Add(Act("Set", label, tooOld ?? WhyNot, SetChosenAsync));
        }
        if (direct)
        {
            title.Children.Add(Act("Remove", ToolWindowWords.RemovePackage, WhyNot, RemoveChosenAsync));
        }
    }

    private static Button Act(string name, Words label, Words? whyNot, Func<Task<bool>> run)
    {
        Button button = new() { Name = name, [ShownWords.ContentProperty] = label, VerticalAlignment = VerticalAlignment.Center };
        ToolButtons.Grey(button, whyNot);
        button.Click += (_, _) => IdeErrors.Observe(run());
        return button;
    }

    /// <summary>A package's row: its icon, its name (strong where the manifest names it), its version muted (with the one the
    /// Updates tab moves it to), a tag saying where it comes from other than a registry, and one where only others bring it
    /// in. In a narrow list the name is cut, its version and tags kept whole after it.</summary>
    private static Control Row()
    {
        RowIcon icon = new() { Margin = new Thickness(Gaps.Small, 0, Gaps.Small, 0) };
        icon.DataKey = IconKeys.Package;
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock version = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        version.Classes.Add(StyleClasses.Muted);
        Border source = Tags.Said(UnityPackagesWords.EmbeddedTag);
        Border transitive = Tags.Said(ToolWindowWords.TransitiveTag);
        source.Margin = transitive.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { icon, name, version, source, transitive } };
        foreach (Control kept in (Control[])[version, source, transitive])
        {
            ShrinkingRow.SetKeepsWidth(kept, true);
        }
        return line.Showing<UnityPackageRow>(row =>
        {
            name.Text = row.Name;
            name.Classes.Set(StyleClasses.Strong, row.Installed?.Direct == true);
            ShownWords.Set(version, TextBlock.TextProperty, row.MovesTo is { } newer ? ToolWindowWords.VersionMovesTo(Words.Verbatim(row.Version), Words.Verbatim(newer)) : Words.Verbatim(row.Version));
            Words? tag = row.Installed is null ? null : SourceTag(row.Source);
            source.IsVisible = tag is not null;
            if (tag is not null && source.Child is TextBlock said)
            {
                ShownWords.Set(said, TextBlock.TextProperty, tag);
            }
            transitive.IsVisible = row.Installed?.Transitive == true;
            ShownWords.Set(line, ToolTip.TipProperty, row.Description.Length > 0 ? Words.Verbatim(row.Description) : null);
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
