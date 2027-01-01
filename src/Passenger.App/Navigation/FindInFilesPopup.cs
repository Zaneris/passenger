using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.Workspace;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Core;
using Passenger.Workspace;
using Microsoft.CodeAnalysis.CSharp;

namespace Passenger.App.Navigation;

/// <summary>What Find in Files' scope offers and where it starts: the scope kept (or asked for from the Solution view),
/// the open folder's projects, unloaded ones too, the directories and file masks used lately, the latest first, and the
/// named scopes by their keys, each shown by its words (<paramref name="ScopeWords"/>); a directory inside the open
/// folder (<paramref name="Folder"/>) is shown from it.</summary>
public sealed record FindChoices(SearchScope Start, IReadOnlyList<SearchedProject> Projects, IReadOnlyList<string> Directories,
    IReadOnlyList<string> Scopes, IReadOnlyList<string> Masks, Func<string, Words> ScopeWords, string? Folder)
{
    /// <summary>What a search waits for before it begins (the folder's files being listed); null for nothing.</summary>
    public Func<Words?>? Waits { get; init; }
}

/// <summary>Find in Files (and Replace in Files): the query with Match case, Words and Regex (Alt+C, Alt+O, Alt+X), the
/// scope (Solution, Project, Directory with Recursively, or a named Scope: Alt+U, Alt+P, Alt+D, Alt+S, Alt+Y) and the
/// file mask (Alt+K), the lines with matches as they are found, each once with its file and line and every match on it
/// bold, the chosen one's file previewed below; Enter or a double-click goes to its first match, Escape closes. Replace
/// in Files has a replacement and Replace All under the query, a row the open popup takes or gives up in place
/// (<see cref="Replacing"/>), Enter in the replacement being Replace All.</summary>
public sealed class FindInFilesPopup : UserControl, IAnswers<SearchMatch?>
{
    /// <summary>How often, at most, the count of what a search under way has listed is said anew.</summary>
    private static readonly TimeSpan CountEvery = TimeSpan.FromMilliseconds(250);
    /// <summary>The scopes for a solution, with the letter of each one's Alt key.</summary>
    private static readonly (SearchScopeKind Kind, Words Name, Key Key)[] Kinds =
    [
        (SearchScopeKind.Solution, NavigationWords.InSolution, Key.U),
        (SearchScopeKind.Project, NavigationWords.InProject, Key.P),
        (SearchScopeKind.Directory, NavigationWords.InDirectory, Key.D),
        (SearchScopeKind.Scope, NavigationWords.InScope, Key.S),
    ];

    /// <summary>The file mask offered where none was used before.</summary>
    private const string DefaultMask = "*.cs";

    /// <summary>The key that turns the file mask on and off, its field taking the keys as it turns on.</summary>
    private static readonly Keystroke MaskKey = new(Key.K, KeyModifiers.Alt);

    /// <summary>The key that keeps the matches in the Find window (<see cref="FindWindow"/>).</summary>
    private static readonly Keystroke FindWindowKey = new(Key.Enter, Keystroke.Command);

    private readonly Func<SearchQuery, SearchScope, Action<IReadOnlyList<SearchMatch>>, CancellationToken, Task<FilesFound>> search;
    private readonly Func<string, TextSnapshot?> textOf;
    private readonly Func<string, CSharpParseOptions> parseOptions;
    private readonly Func<Words?>? waits;
    private readonly TextBox query;
    private readonly TextBlock title;
    private readonly TextBox replacement;

    /// <summary>The replacement and Replace All, shown while it is Replace in Files.</summary>
    private readonly DockPanel replaceRow;
    private readonly ToggleButton matchCase;
    private readonly ToggleButton words;
    private readonly ToggleButton regex;
    private readonly Segments<SearchScopeKind> kinds = new() { Margin = new Thickness(0, 0, Gaps.Normal, 0) };
    private readonly Dictionary<SearchScopeKind, Control> details = [];
    private readonly IReadOnlyList<SearchedProject> projects;
    private readonly ComboBox projectBox;

    /// <summary>The open folder, from which a directory inside it is shown and a directory typed is read.</summary>
    private readonly string? folder;

    /// <summary>The Directory scope's directory, one inside the open folder shown from it (<see cref="Shown"/>), so a deep
    /// one's own name stands in sight.</summary>
    private readonly ComboBox directoryBox;
    private readonly ToggleButton recursive;
    private readonly ComboBox scopeBox;
    private readonly CheckBox maskOn;
    private readonly ComboBox maskBox;
    private readonly ListBox results;
    private readonly TextBlock status;
    private readonly CodeEditor preview;

    /// <summary>The preview's room, its height kept whether the editor shows a file or nothing.</summary>
    private readonly Panel previewPane;
    private readonly Debounce typing;
    private readonly Debounce counting;
    private long countedAt;
    private SearchScopeKind kind;
    private CancellationTokenSource? asking;
    private FilesFound found = FilesFound.None;
    private AvaloniaList<SearchLine> lines = [];

    /// <summary>What tells each matched file apart from another of its name among them, by its path.</summary>
    private IReadOnlyDictionary<string, string> apart = new Dictionary<string, string>();

    /// <summary>The name of the project a file is in, by which a file is told apart from another of its name; given by the window.</summary>
    public Func<string, string?>? ProjectNameOf { get; init; }

    /// <summary>The query and scope the matches shown were found for.</summary>
    private (SearchQuery Query, SearchScope Scope)? shownFor;

    private Task? searching;

    /// <param name="opensOn">What is looked for as it opens, searched for at once where it is anything.</param>
    /// <param name="parseOptions">What a C# file's preview is parsed with: its project's symbols.</param>
    /// <param name="ligatures">Settings' Enable ligatures, which the matched lines and the preview follow.</param>
    public FindInFilesPopup(Func<SearchQuery, SearchScope, Action<IReadOnlyList<SearchMatch>>, CancellationToken, Task<FilesFound>> search, Func<string, TextSnapshot?> textOf,
        Func<string, CSharpParseOptions> parseOptions, bool replace, SearchQuery opensOn, FindChoices choices, bool ligatures)
    {
        this.search = search;
        this.textOf = textOf;
        this.parseOptions = parseOptions;
        waits = choices.Waits;
        // The project the scope names is the one shown, though the folder has it no more, never another in its place.
        SearchedProject[] offered = choices.Start is { Kind: SearchScopeKind.Project, Project: { Length: > 0 } kept } && !choices.Projects.Any(p => p.Path == kept)
            ? [.. choices.Projects, new SearchedProject(ProjectModel.Unevaluated(kept), ProjectCover.Gone)] : [.. choices.Projects];
        projects = [.. ListedProject.Of(offered.Select(p => p.Model)).Select(listed => offered.First(p => p.Path == listed.Path) with { Listed = listed })];
        Width = PopupFrame.Widest;
        query = SearchBox.InPopup(NameOf(replace), NavigationWords.TextToFind);
        query.Text = opensOn.Text;
        matchCase = OptionToggles.Of(OptionToggles.MatchCase);
        words = OptionToggles.Of(OptionToggles.Words);
        regex = OptionToggles.Of(OptionToggles.Regex);
        (matchCase.IsChecked, words.IsChecked, regex.IsChecked) = (opensOn.MatchCase, opensOn.WholeWords, opensOn.Regex);
        DockPanel find = new() { Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Small) };
        StackPanel toggles = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, Margin = new Thickness(Gaps.Small, 0, 0, 0), Children = { matchCase, words, regex } };
        DockPanel.SetDock(toggles, Dock.Right);
        find.Children.Add(toggles);
        find.Children.Add(query);

        maskOn = PopupFrame.Option(NavigationWords.FileMaskOn, choices.Start.Mask is not null, takesKeys: true);
        ShownWords.Set(maskOn, ToolTip.TipProperty, ActionTips.Named(NavigationWords.FileMask, KeyWords.Of(MaskKey)));
        maskBox = Field(choices.Masks.Count > 0 ? choices.Masks : [DefaultMask], editable: true);
        maskBox.Width = 150;
        maskBox.Text = choices.Start.Mask ?? choices.Masks.FirstOrDefault() ?? DefaultMask;
        GreyMask();
        StackPanel mask = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, Children = { maskOn, maskBox } };
        DockPanel header = new() { Margin = new Thickness(Gaps.Wide, Gaps.Normal, Gaps.Wide, Gaps.Small) };
        DockPanel.SetDock(mask, Dock.Right);
        header.Children.Add(mask);
        title = new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = NameOf(replace), VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(title);
        replacement = SearchBox.InPopup(NavigationWords.Replacement, NavigationWords.Replacement);
        Editors.ReplaceBoxes.Take(replacement);
        Button all = new() { [ShownWords.ContentProperty] = NavigationWords.ReplaceAll, Classes = { StyleClasses.Primary }, Margin = new Thickness(Gaps.Small, 0, 0, 0) };
        all.Click += (_, _) => RequestReplace();
        replaceRow = new DockPanel { Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Small), IsVisible = replace };
        DockPanel.SetDock(all, Dock.Right);
        replaceRow.Children.Add(all);
        replaceRow.Children.Add(replacement);
        StackPanel top = new() { Children = { header, find, replaceRow } };

        projectBox = Field(projects, editable: false);
        ReusedRows.Use(projectBox, () =>
        {
            ProjectLabel named = new() { HorizontalAlignment = HorizontalAlignment.Left };
            return named.Showing<SearchedProject>(project => named.Show(project.Listed!, project.Detail));
        });
        projectBox.SelectedItem = projects.FirstOrDefault(p => p.Path == choices.Start.Project) ?? projects.FirstOrDefault();
        folder = choices.Folder;
        directoryBox = Field(choices.Directories.Select(Shown).ToList(), editable: true);
        directoryBox.Text = choices.Start.Directory is { } start ? Shown(start) : string.Empty;
        recursive = OptionToggles.Of(OptionToggles.Recursively);
        recursive.IsChecked = choices.Start.Recursive;
        Button browse = ToolButtons.Of(IconKeys.FolderOpen, NavigationWords.ChooseDirectory, () => IdeErrors.Observe(BrowseAsync()));
        browse.Margin = new Thickness(Gaps.Tight, 0, Gaps.Hair, 0);
        DockPanel directory = new() { Children = { recursive, browse, directoryBox } };
        DockPanel.SetDock(recursive, Dock.Right);
        DockPanel.SetDock(browse, Dock.Right);
        scopeBox = Field(choices.Scopes, editable: false);
        ReusedRows.Use(scopeBox, () =>
        {
            TextBlock named = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            return named.Showing<string>(key => ShownWords.Set(named, TextBlock.TextProperty, choices.ScopeWords(key)));
        });
        scopeBox.SelectedItem = choices.Scopes.FirstOrDefault(s => s == choices.Start.Named) ?? choices.Scopes.FirstOrDefault();
        details[SearchScopeKind.Solution] = new Panel();
        details[SearchScopeKind.Project] = projectBox;
        details[SearchScopeKind.Directory] = directory;
        details[SearchScopeKind.Scope] = scopeBox;
        foreach ((SearchScopeKind each, Words name, Key key) in Kinds)
        {
            ShownWords.Set(kinds.Add(each, name), ToolTip.TipProperty, ActionTips.Named(name, KeyWords.Of(key, KeyModifiers.Alt)));
        }
        kinds.Chosen += (_, each) => ScopeKind = each;
        Panel shown = new();
        foreach (Control detail in details.Values)
        {
            shown.Children.Add(detail);
        }
        DockPanel scope = new() { Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Small), Children = { kinds, shown } };
        DockPanel.SetDock(kinds, Dock.Left);
        top.Children.Add(scope);
        Show(choices.Start.Kind);

        status = new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center };
        FindWindow = new Button { Classes = { StyleClasses.Link, StyleClasses.Caption }, [ShownWords.ContentProperty] = NavigationWords.OpenInFindWindow, [DockPanel.DockProperty] = Dock.Right };
        ToolTip.SetShowOnDisabled(FindWindow, true);
        GreyFindWindow(SharedWords.NothingMatches);
        FindWindow.Click += (_, _) => KeepInFindWindow();
        top.Children.Add(new DockPanel { Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Small), Children = { FindWindow, status } });
        results = new ListBox
        {
            Classes = { StyleClasses.Tree },
            Height = ResultsHeight,
        };
        ReusedRows.Use(results, () => Row(ligatures));
        results.SelectionChanged += (_, _) => ShowPreview();
        ListKeys.Act(results, new ListActs { Open = Choose, Source = Choose, Files = row => (row as SearchLine)?.Path, Copied = row => (row as SearchLine)?.LineText.Trim(), CopyTitle = NavigationWords.CopyLine });
        ToolWindows.ListMenus.Attach(results, () => results.SelectedItem is not SearchLine ? [] : [ToolWindows.ListMenus.Source(Choose)]);
        preview = new CodeEditor { IsReadOnly = true, ReadOnlyWhy = Refusals.PreviewReadOnly, ShowErrorStripe = false, Focusable = false, Ligatures = ligatures, IsVisible = false };
        previewPane = new Panel { Height = PreviewHeight, Children = { preview } };
        previewPane.Bind(Panel.BackgroundProperty, previewPane.GetResourceObservable(TokenKeys.Editor_Background));
        // Clear of the frame's rounded foot, which the editor's square corners would cover.
        Border previewFrame = new() { BorderThickness = Hairlines.Above, Padding = new Thickness(0, 0, 0, Gaps.Normal), Child = previewPane };
        previewFrame.Bind(Border.BorderBrushProperty, previewFrame.GetResourceObservable(TokenKeys.Divider));
        Content = new Border
        {
            Classes = { StyleClasses.Popup },
            Child = new StackPanel { Children = { top, results, previewFrame } },
        };
        typing = new Debounce(Editors.TypingPauses.TextSearch, () => searching = Refresh());
        counting = new Debounce(CountEvery, () =>
        {
            ShowCount();
            return Task.CompletedTask;
        });
        TypedText.Hear(query, Retype);
        foreach (ToggleButton option in new[] { matchCase, words, regex })
        {
            option.IsCheckedChanged += (_, _) => Retype();
        }
        recursive.IsCheckedChanged += (_, _) => Rescope();
        maskOn.IsCheckedChanged += (_, _) =>
        {
            GreyMask();
            Rescope();
        };
        projectBox.SelectionChanged += (_, _) => Rescope();
        scopeBox.SelectionChanged += (_, _) => Rescope();
        directoryBox.PropertyChanged += (_, e) => Retyped(e, ComboBox.TextProperty);
        maskBox.PropertyChanged += (_, e) => Retyped(e, ComboBox.TextProperty);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Editors.ReplaceBoxes.Lead(this, query, replacement, all);
        Dispatcher.UIThread.Post(TakeKeys, DispatcherPriority.Loaded);
        if (query.Text is { Length: > 0 })
        {
            searching = Refresh();
        }
    }

    /// <summary>A match to go to, or null when dismissed.</summary>
    public event EventHandler<SearchMatch?>? Done;

    /// <summary>Whether it is Replace in Files, its replacement row shown, rather than Find in Files. Turned over while it
    /// is open, the query, its options, the scope, the mask and the matches stay as they are, and the replacement typed
    /// comes back with its row.</summary>
    public bool Replacing
    {
        get => replaceRow.IsVisible;
        set
        {
            replaceRow.IsVisible = value;
            ShownWords.Set(title, TextBlock.TextProperty, NameOf(value));
            ShownWords.Set(query, AutomationProperties.NameProperty, NameOf(value));
        }
    }

    private static Words NameOf(bool replacing) => replacing ? NavigationWords.ReplaceInFiles : NavigationWords.FindInFiles;

    /// <summary>Gives the query the keys, all of it chosen, as the popup does as it opens.</summary>
    public void TakeKeys()
    {
        query.Focus();
        query.SelectAll();
    }

    /// <summary>The link that lists the matches found in the Find window, enabled while there are some.</summary>
    public Button FindWindow { get; }

    /// <summary>The matches found, asked for in the Find window by the link or its keys, with the words searched for.</summary>
    public event EventHandler<(string Text, FilesFound Found)>? FindWindowRequested;

    /// <summary>The matches the search shown found.</summary>
    public FilesFound Found => found;

    private void KeepInFindWindow()
    {
        if (found.Matches.Count > 0)
        {
            FindWindowRequested?.Invoke(this, (Text, found));
        }
    }

    /// <summary>Replace All pressed: the query, its replacement, and the files it matched in.</summary>
    public event EventHandler<(SearchQuery Query, string Replacement, FilesFound Found)>? ReplaceRequested;

    /// <summary>The scope or the mask changed, for the window to keep.</summary>
    public event EventHandler<SearchScope>? ScopeChanged;

    public IReadOnlyList<SearchMatch> Matches => found.Matches;

    /// <summary>The rows: the lines the matches are on, each once.</summary>
    public IReadOnlyList<SearchLine> Lines => lines;

    /// <summary>The row chosen, whose file the preview shows.</summary>
    public SearchLine? Selected => results.SelectedItem as SearchLine;

    public string Status => status.Text ?? string.Empty;

    public SearchQuery Query => new(query.Text ?? string.Empty, matchCase.IsChecked == true, words.IsChecked == true, regex.IsChecked == true);

    /// <summary>Where the popup looks as it stands: the scope chosen, what each scope names, and the mask while it is on.</summary>
    public SearchScope Scope => new(kind, Project, Directory, recursive.IsChecked == true,
        scopeBox.SelectedItem as string, maskOn.IsChecked == true ? maskBox.Text ?? string.Empty : null);

    /// <summary>The scope chosen, as its tab (or its Alt key) chooses it.</summary>
    public SearchScopeKind ScopeKind
    {
        get => kind;
        set
        {
            bool changed = value != kind;
            Show(value);
            if (changed)
            {
                Rescope();
            }
        }
    }

    /// <summary>The project the Project scope searches, by its file.</summary>
    public string? Project
    {
        get => (projectBox.SelectedItem as SearchedProject)?.Path;
        set => projectBox.SelectedItem = projects.FirstOrDefault(p => p.Path == value);
    }

    /// <summary>The directory the Directory scope searches, whole: one typed from the open folder is read from it.</summary>
    public string? Directory
    {
        get => directoryBox.Text?.Trim() is { Length: > 0 } typed && folder is not null && !System.IO.Path.IsPathRooted(typed)
            ? System.IO.Path.Combine(folder, typed) : directoryBox.Text?.Trim();
        set => directoryBox.Text = value is null ? null : Shown(value);
    }

    /// <summary>A directory as the Directory box shows it: from the open folder where it lies inside it, else whole.</summary>
    private string Shown(string directory) =>
        folder is not null && PathNames.IsUnder(directory, folder) ? PathNames.Shown(directory, folder) : directory;

    /// <summary>Whether the Directory scope searches the directory's subdirectories too.</summary>
    public bool Recursive
    {
        get => recursive.IsChecked == true;
        set => recursive.IsChecked = value;
    }

    /// <summary>The named scope the Scope scope searches.</summary>
    public string? NamedScope
    {
        get => scopeBox.SelectedItem as string;
        set => scopeBox.SelectedItem = value;
    }

    /// <summary>The file mask while it is on, else null; set to null turns it off.</summary>
    public string? FileMask
    {
        get => maskOn.IsChecked == true ? maskBox.Text ?? string.Empty : null;
        set
        {
            if (value is not null)
            {
                maskBox.Text = value;
            }
            maskOn.IsChecked = value is not null;
        }
    }

    public string Text
    {
        get => query.Text ?? string.Empty;
        set => query.Text = value;
    }

    public string Replacement
    {
        get => replacement.Text ?? string.Empty;
        set => replacement.Text = value;
    }

    public bool MatchCase
    {
        get => matchCase.IsChecked == true;
        set => matchCase.IsChecked = value;
    }

    public bool Words
    {
        get => words.IsChecked == true;
        set => words.IsChecked = value;
    }

    public bool Regex
    {
        get => regex.IsChecked == true;
        set => regex.IsChecked = value;
    }

    /// <summary>Searches now, as a pause in typing does.</summary>
    public Task SearchAsync()
    {
        typing.Stop();
        searching = Refresh();
        return searching;
    }

    /// <summary>The search under way, if any.</summary>
    public Task Searching => searching ?? Task.CompletedTask;

    /// <summary>Replace All, on the matches of the query and scope as they stand: those shown may be the last search's
    /// for a moment (a key or the scope changed within the pause before the next), so they are searched again
    /// first.</summary>
    public void RequestReplace() => IdeErrors.Observe(ReplaceAsync());

    private async Task ReplaceAsync()
    {
        if (shownFor != (Query, Scope))
        {
            await SearchAsync();
        }
        if (found.Matches.Count > 0 && shownFor == (Query, Scope))
        {
            ReplaceRequested?.Invoke(this, (Query, Replacement, found));
        }
    }

    /// <summary>The results' height and the preview's with room for them.</summary>
    private const double ResultsHeight = ListRow.Height * 10;

    private const double PreviewHeight = 180;

    /// <summary>The least each gives way to: three results and three lines of the one chosen.</summary>
    private const double LeastResults = ListRow.Height * 3;

    private const double LeastPreview = 60;

    /// <summary>Short of the room its parts take (a short window, which the popup is fitted inside), the results and the
    /// preview give way together, each down to its least, so the popup stays whole above the window's foot.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        Size laid = base.MeasureOverride(availableSize.WithHeight(double.PositiveInfinity));
        double whole = laid.Height + (ResultsHeight - results.Height) + (PreviewHeight - previewPane.Height);
        double give = Math.Clamp((whole - availableSize.Height) / (ResultsHeight - LeastResults + PreviewHeight - LeastPreview), 0, 1);
        double resultsHeight = Math.Round(ResultsHeight - (give * (ResultsHeight - LeastResults)));
        double previewHeight = Math.Round(PreviewHeight - (give * (PreviewHeight - LeastPreview)));
        // Set only as they change, so a layout pass that finds the same heights invalidates nothing.
        if (resultsHeight != results.Height || previewHeight != previewPane.Height)
        {
            (results.Height, previewPane.Height) = (resultsHeight, previewHeight);
        }
        return base.MeasureOverride(availableSize);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        typing.Stop();
        counting.Stop();
        asking?.Cancel();
    }

    /// <summary>What it says while a search is under way with nothing found yet.</summary>
    private Words Searches => waits?.Invoke() ?? NavigationWords.Searching;

    /// <summary>A change to what is asked: the older query's matches go at once, so none is replaced for what is no longer
    /// asked, and a query that finds nothing says why now (an empty one nothing) rather than that it searches.</summary>
    private void Retype()
    {
        asking?.Cancel();
        SearchQuery asked = Query;
        Show(FilesFound.None, asked.Text.Length == 0 ? string.Empty : FileSearch.Problem(asked) ?? Problem(Scope) ?? Searches, null);
        typing.Restart();
    }

    /// <summary>Why a scope cannot be searched, a project it names that the folder has no more too; null where it can.</summary>
    private Words? Problem(SearchScope scope) =>
        scope.Problem() ?? (scope.Kind == SearchScopeKind.Project ? projects.FirstOrDefault(p => p.Path == scope.Project)?.Problem : null);

    private void Retyped(AvaloniaPropertyChangedEventArgs change, AvaloniaProperty text)
    {
        if (change.Property == text)
        {
            Rescope();
        }
    }

    private void Rescope()
    {
        ScopeChanged?.Invoke(this, Scope);
        Retype();
    }

    /// <summary>Shows a scope's tab chosen and its own fields: the project, the directory, the named scope.</summary>
    private void Show(SearchScopeKind shown)
    {
        kind = shown;
        kinds.Choice = shown;
        foreach ((SearchScopeKind each, Control detail) in details)
        {
            detail.IsVisible = each == shown;
        }
    }

    private async Task BrowseAsync()
    {
        if (await Pickers.FolderAsync(this, NavigationWords.Directory, Directory) is { } path)
        {
            Directory = path;
        }
    }

    private async Task Refresh()
    {
        asking?.Cancel();
        CancellationTokenSource cancel = asking = new();
        SearchQuery asked = Query;
        SearchScope where = Scope;
        if (asked.Text.Length == 0)
        {
            Show(FilesFound.None, string.Empty, (asked, where));
            return;
        }
        if ((FileSearch.Problem(asked) ?? Problem(where)) is { } problem)
        {
            Show(FilesFound.None, problem, (asked, where));
            return;
        }
        Show(FilesFound.None, Searches, null);
        counting.Stop();
        countedAt = 0;
        Arrivals arrivals = new(this, cancel);
        try
        {
            FilesFound searched = await search(asked, where, arrivals.Came, cancel.Token);
            if (cancel.IsCancellationRequested)
            {
                return;
            }
            Show(searched, searched.Said(System.IO.Path.GetFileName), (asked, where));
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>The matches a search under way has found so far, the rows for their lines added in their order beneath
    /// those shown, the first chosen as it comes; nothing once another search began or this one's end is shown.</summary>
    private void TakeIn(Arrivals arrivals)
    {
        List<SearchMatch> come = arrivals.Take();
        if (arrivals.Search != asking || arrivals.Search.IsCancellationRequested || shownFor is not null || come.Count == 0)
        {
            return;
        }
        Add(SearchLine.Of(come));
        if (counting.IsWaiting)
        {
            return;
        }
        if (System.Diagnostics.Stopwatch.GetElapsedTime(countedAt) >= CountEvery)
        {
            ShowCount();
        }
        else
        {
            counting.Restart();
        }
    }

    /// <summary>While a search goes on, how many matches in how many files it has listed, said as its end says them, a few
    /// times a second at most; nothing once its end is shown.</summary>
    private void ShowCount()
    {
        if (shownFor is not null || lines.Count == 0 || asking is not { IsCancellationRequested: false })
        {
            return;
        }
        countedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        Words listed = NavigationWords.FoundIn(NavigationWords.Matches(lines.Sum(line => line.Matches.Count)), lines.Select(line => line.Path).Distinct().Count());
        ShownWords.Set(status, TextBlock.TextProperty, NavigationWords.SearchingFound(listed));
    }

    /// <summary>A search's end shown, or nothing found yet: the rows of the matches it came to, those of the matches shown as
    /// they came kept with the row chosen among them, and what it found said.</summary>
    private void Show(FilesFound shown, Words said, (SearchQuery Query, SearchScope Scope)? of)
    {
        found = shown;
        shownFor = of;
        IReadOnlyList<SearchLine> all = SearchLine.Of(shown.Matches);
        if (lines.Count == 0 || lines.Count > all.Count || of is null)
        {
            lines = [];
            results.ItemsSource = lines;
        }
        Add(all.Skip(lines.Count));
        ShownWords.Set(status, TextBlock.TextProperty, said);
        GreyFindWindow(shown.Matches.Count > 0 ? null : of is null && lines.Count > 0 ? NavigationWords.Searching : SharedWords.NothingMatches);
        if (of is null || lines.Count == 0)
        {
            ShowPreview();
        }
    }

    /// <summary>Rows added beneath those shown, the first chosen where none was, and what tells their files apart from
    /// others of their names read again: a row shown before that it changes is made again, the one chosen kept.</summary>
    private void Add(IEnumerable<SearchLine> more)
    {
        int before = lines.Count;
        lines.AddRange(more);
        if (lines.Count == before)
        {
            return;
        }
        IReadOnlyDictionary<string, string> told = NamesApart.OfEach(lines.Select(line => line.Path), ProjectNameOf);
        bool retold = lines.Take(before).Any(line => told.GetValueOrDefault(line.Path) != apart.GetValueOrDefault(line.Path));
        apart = told;
        if (retold)
        {
            int chosen = results.SelectedIndex;
            results.ItemsSource = null;
            results.ItemsSource = lines;
            results.SelectedIndex = chosen;
        }
        if (before == 0)
        {
            results.SelectedIndex = 0;
        }
        GreyFindWindow(found.Matches.Count > 0 ? null : NavigationWords.Searching);
    }

    /// <summary>Open in Find Window greyed, saying why, while the search has found nothing to keep; its tip names its keys.</summary>
    private void GreyFindWindow(Words? why) =>
        ToolButtons.Grey(FindWindow, why, ActionTips.Named(NavigationWords.OpenInFindWindow, KeyWords.Of(FindWindowKey)));

    /// <summary>The matches a search under way tells of, on its workers' threads in turn, which the window takes in a
    /// batch at a time as it gets to them.</summary>
    private sealed class Arrivals(FindInFilesPopup popup, CancellationTokenSource search)
    {
        private readonly Lock gate = new();
        private List<SearchMatch> come = [];
        private bool posted;

        public CancellationTokenSource Search => search;

        public void Came(IReadOnlyList<SearchMatch> matches)
        {
            lock (gate)
            {
                come.AddRange(matches);
                if (posted)
                {
                    return;
                }
                posted = true;
            }
            UiThread.Post(() => popup.TakeIn(this));
        }

        public List<SearchMatch> Take()
        {
            lock (gate)
            {
                List<SearchMatch> taken = come;
                come = [];
                posted = false;
                return taken;
            }
        }
    }

    /// <summary>The code under the rows: the chosen match's file, scrolled to it.</summary>
    public CodeEditor Preview => preview;

    /// <summary>Shows the chosen match's file around it; with none chosen the pane stands empty, the editor hidden, never an
    /// empty page with a line number and its caret's line.</summary>
    private void ShowPreview()
    {
        if (results.SelectedItem is not SearchLine line || textOf(line.Path) is not { } text)
        {
            preview.Show(new TextDocument(), SelectionSet.Single(0), default);
            preview.IsVisible = false;
            return;
        }
        preview.IsVisible = true;
        TextDocument shown = new(text.ToString());
        preview.Show(shown, SelectionSet.Single(0), default);
        (preview.Highlighter as IDisposable)?.Dispose();
        preview.SetGuideSource(Languages.Language.ForPath(line.Path).Blocks, null);
        preview.Highlighter = Languages.Highlighters.For(Languages.Language.ForPath(line.Path), shown, parseOptions(line.Path));
        if (line.Line < shown.Snapshot.LineCount)
        {
            int start = shown.Snapshot.GetLineStart(line.Line);
            preview.SetHighlights([.. line.Matches.Select(m => new TextRange(start + m.Column, m.Length))], 0);
            preview.GoTo(new TextRange(start + line.First.Column, line.First.Length));
        }
    }

    private void Choose()
    {
        if (results.SelectedItem is SearchLine line)
        {
            Done?.Invoke(this, line.First);
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (OptionToggles.Hear(e, (OptionToggles.MatchCase, matchCase), (OptionToggles.Words, words), (OptionToggles.Regex, regex), (OptionToggles.Recursively, recursive)))
        {
            return;
        }
        if (e.KeyModifiers == KeyModifiers.Alt && Kinds.FirstOrDefault(k => k.Key == e.Key) is { Name: not null } chosen)
        {
            ScopeKind = chosen.Kind;
            e.Handled = true;
            return;
        }
        if (Keystroke.From(e) == MaskKey)
        {
            maskOn.IsChecked = maskOn.IsChecked != true;
            if (maskOn.IsChecked == true)
            {
                maskBox.Focus();
            }
            e.Handled = true;
            return;
        }
        if (Keystroke.From(e) == FindWindowKey)
        {
            KeepInFindWindow();
            e.Handled = true;
            return;
        }
        switch (e.Key)
        {
            case Key.Escape:
                Done?.Invoke(this, null);
                e.Handled = true;
                break;
            case Key.Enter when replacement.IsFocused:
                if (!Editors.ReplaceBoxes.Breaks(e))
                {
                    RequestReplace();
                    e.Handled = true;
                }
                break;
            // A button's own Enter presses it; an option's is the popup's, as its field's is.
            case Key.Enter when !InField() && e.Source is not Button or ToggleButton:
                Choose();
                e.Handled = true;
                break;
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown when !InField() && ListKeys.Move(results, e):
                e.Handled = true;
                break;
        }
    }

    /// <summary>Whether the keys are in a scope's or the mask's field, whose own Enter and arrows choose in its list.</summary>
    private bool InField() => new[] { projectBox, directoryBox, scopeBox, maskBox }.Any(f => f.IsKeyboardFocusWithin);

    /// <summary>The file mask's field greyed while its switch is off, saying so.</summary>
    private void GreyMask() => ToolButtons.Grey(maskBox, maskOn.IsChecked == true ? null : NavigationWords.FileMaskOff);

    /// <summary>A compact drop-down field of the popup's scope and mask, typed into when editable.</summary>
    private static ComboBox Field(System.Collections.IEnumerable items, bool editable) => new ToolDropDown
    {
        ItemsSource = items,
        IsEditable = editable,
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    /// <summary>A line's row for whichever line the list hands its container: its code around its first match, every match
    /// on it in bold (<see cref="MarkedCode"/>), and where it is, its file told apart from another of its name
    /// (<see cref="NamesApart"/>).</summary>
    private Control Row(bool ligatures)
    {
        MarkedCode code = new(ligatures);
        // Where the line is stays whole, its code giving way.
        TextBlock where = ListRow.DetailText();
        ShrinkingRow.SetKeepsWidth(where, true);
        ShrinkingRow row = new() { Height = ListRow.Height, Margin = ListRow.Inset, Children = { code.Words, where } };
        return row.Showing<SearchLine>(line =>
        {
            code.Show(line.LineText, line.Places);
            ShownWords.Set(where, TextBlock.TextProperty, FilePlace.Of(line.Path, line.Line, apart));
            ShownWords.Set(row, ToolTip.TipProperty, Passenger.Core.Words.Verbatim(line.Path));
        });
    }
}
