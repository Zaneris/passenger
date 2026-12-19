using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Settings: the pages down the left in a tree under a search box, the chosen page's options on the right, OK,
/// Cancel and Apply below. A search keeps the pages with an option whose words (or its pages' names) match, shown with
/// the pages above them, and shows only those options. The options edit a copy, previewing its visual changes until
/// Apply or OK commits them or closing discards them.</summary>
public sealed partial class SettingsDialog : IdeWindow
{
    public const string Appearance = "Appearance";
    public const string LayoutPage = "Layout";
    public const string AccessibilityPage = "Accessibility";
    public const string GeneralPage = "General";
    public const string DiscordPage = "Discord";
    public const string DiagnosticsPage = "Diagnostics";
    public const string KeymapPage = "Keymap";
    public const string EditorPage = "Editor";
    public const string TypingPage = "Typing";
    public const string AnalysisPage = "Analysis and Hints";
    public const string CodeFoldingPage = "Code Folding";
    public const string SavingPage = "Saving";
    public const string CodeStylePage = "Code Style";
    public const string CSharpCodeStylePage = "C#";
    public const string XamlCodeStylePage = "XAML";
    public const string GDScriptCodeStylePage = "GDScript";
    public const string SqlCodeStylePage = "SQL";
    public const string LiveTemplatesPage = "Live Templates";
    public const string PostfixPage = "Postfix Completion";
    public const string ExplorerPage = "Explorer";
    public const string TerminalPage = "Terminal";
    public const string VersionControlPage = "Version Control";
    public const string BuildRunDebugPage = "Build, Run and Debug";
    public const string BuildPage = "Build";
    public const string RunPage = "Run";
    public const string DebuggerPage = "Debugger";
    public const string HotReloadPage = "Hot Reload";
    public const string TestsPage = "Unit Tests";
    public const string LanguagesPage = "Languages and Frameworks";
    public const string DockerPage = "Docker";
    public const string GodotPage = "Godot";
    public const string WebPage = "Web";
    public const string EslintPage = "ESLint";
    public const string PrettierPage = "Prettier";
    public const string AgentsPage = "Agents";

    /// <summary>Every page under the one it sits under (none at the top), in the order the tree lists them, and, for every
    /// page of rows of its own, what it is for: the one declaration of where a page stands, which the tree, a search and
    /// every path to a page follow.</summary>
    private static readonly (string Page, string? Parent, Words Name, Words? About)[] Tree =
    [
        (Appearance, null, SettingsWords.AppearancePage, SettingsWords.AppearancePageAbout), (LayoutPage, Appearance, SettingsWords.LayoutPage, SettingsWords.LayoutPageAbout),
        (AccessibilityPage, null, SettingsWords.AccessibilityPage, SettingsWords.AccessibilityPageAbout),
        (GeneralPage, null, SettingsWords.GeneralPage, SettingsWords.GeneralPageAbout),
        (TrustPage, GeneralPage, SettingsWords.TrustPage, SettingsWords.TrustPageAbout),
        (DiscordPage, GeneralPage, SettingsWords.DiscordPage, SettingsWords.DiscordPageAbout),
        (DiagnosticsPage, GeneralPage, SettingsWords.DiagnosticsPage, SettingsWords.DiagnosticsPageAbout),
        (KeymapPage, null, SettingsWords.KeymapPage, SettingsWords.KeymapPageAbout),
        (EditorPage, null, SettingsWords.EditorPage, SettingsWords.EditorPageAbout),
        (TypingPage, EditorPage, SettingsWords.TypingPage, SettingsWords.TypingPageAbout),
        (AnalysisPage, EditorPage, SettingsWords.AnalysisPage, SettingsWords.AnalysisPageAbout),
        (CodeFoldingPage, EditorPage, SettingsWords.CodeFoldingPage, SettingsWords.CodeFoldingPageAbout),
        (SavingPage, EditorPage, SettingsWords.SavingPage, SettingsWords.SavingPageAbout), (CodeStylePage, EditorPage, SettingsWords.CodeStylePage, null),
        (CSharpCodeStylePage, CodeStylePage, SettingsWords.CSharpCodeStylePage, SettingsWords.CSharpCodeStylePageAbout),
        (XamlCodeStylePage, CodeStylePage, SettingsWords.XamlCodeStylePage, SettingsWords.XamlCodeStylePageAbout),
        (GDScriptCodeStylePage, CodeStylePage, SettingsWords.GDScriptCodeStylePage, SettingsWords.GDScriptCodeStylePageAbout),
        (SqlCodeStylePage, CodeStylePage, SettingsWords.SqlCodeStylePage, SettingsWords.SqlCodeStylePageAbout),
        (LiveTemplatesPage, EditorPage, SettingsWords.LiveTemplatesPage, SettingsWords.LiveTemplatesPageAbout), (PostfixPage, EditorPage, SettingsWords.PostfixPage, SettingsWords.PostfixPageAbout),
        (ExplorerPage, null, SettingsWords.ExplorerPage, SettingsWords.ExplorerPageAbout),
        (TerminalPage, null, SettingsWords.TerminalPage, SettingsWords.TerminalPageAbout),
        (VersionControlPage, null, SettingsWords.VersionControlPage, SettingsWords.VersionControlPageAbout),
        (BuildRunDebugPage, null, SettingsWords.BuildRunDebugPage, null),
        (BuildPage, BuildRunDebugPage, SettingsWords.BuildPage, SettingsWords.BuildPageAbout),
        (RunPage, BuildRunDebugPage, SettingsWords.RunPage, SettingsWords.RunPageAbout),
        (DebuggerPage, BuildRunDebugPage, SettingsWords.DebuggerPage, SettingsWords.DebuggerPageAbout),
        (HotReloadPage, BuildRunDebugPage, SettingsWords.HotReloadPage, SettingsWords.HotReloadPageAbout),
        (TestsPage, BuildRunDebugPage, SettingsWords.TestsPage, SettingsWords.TestsPageAbout),
        (LanguagesPage, null, SettingsWords.LanguagesPage, null),
        (DockerPage, LanguagesPage, SettingsWords.DockerPage, SettingsWords.DockerPageAbout),
        (GodotPage, LanguagesPage, SettingsWords.GodotPage, SettingsWords.GodotPageAbout),
        (WebPage, LanguagesPage, SettingsWords.WebPage, SettingsWords.WebPageAbout),
        (EslintPage, WebPage, SettingsWords.EslintPage, SettingsWords.EslintPageAbout), (PrettierPage, WebPage, SettingsWords.PrettierPage, SettingsWords.PrettierPageAbout),
        (AgentsPage, null, SettingsWords.AgentsPage, SettingsWords.AgentsPageAbout),
    ];

    /// <summary>Every page, in the tree's order.</summary>
    public static IReadOnlyList<string> EveryPage { get; } = [.. Tree.Select(t => t.Page)];

    /// <summary>The page a page sits under; null for one at the top.</summary>
    public static string? ParentOf(string page) => Tree.Single(t => t.Page == page).Parent;

    /// <summary>The pages from the top down to a page, itself last.</summary>
    public static IReadOnlyList<string> PathOf(string page)
    {
        List<string> path = [page];
        for (string? above = ParentOf(page); above is not null; above = ParentOf(above))
        {
            path.Insert(0, above);
        }
        return path;
    }

    /// <summary>A page's name, as its row in the tree, its heading and a message show it.</summary>
    public static Words NameOf(string page) => Tree.Single(t => t.Page == page).Name;

    /// <summary>A page as a message sends a person to it, by its path in the tree: "Settings | Languages and Frameworks |
    /// Web | Node.js".</summary>
    public static Words PlaceOf(string page) => PlacePath.Of(SettingsWords.SettingsTitle, [.. PathOf(page).Select(NameOf)]);

    /// <summary>A page's place in English (<see cref="PlaceOf"/>), as an agent's answer and a log name it.</summary>
    public static string PlaceOfPage(string page) => PlaceOf(page).English;

    /// <summary>An option's row as a message sends a person to it: its page's place (<see cref="PlaceOf(string)"/>), then its
    /// label: Settings | Build, Run and Debug | Run | Browser.</summary>
    public static Words PlaceOf(string page, Words row) => PlacePath.Of(PlaceOf(page), row);

    /// <summary>The names of <see cref="BuildResultsMode"/>'s choices, in its order.</summary>
    public static readonly Words[] BuildResultsChoices =
        [SettingsWords.ShowBuildResultsAlwaysChoice, SettingsWords.ShowBuildResultsForWarningsOrErrorsChoice, SettingsWords.ShowBuildResultsForErrorsChoice,
            SettingsWords.ShowBuildResultsNeverChoice];

    /// <summary>The names of <see cref="OpenProjectIn"/>'s choices, in its order.</summary>
    public static readonly (OpenProjectIn Choice, Words Name)[] OpenProjectChoices =
        [(OpenProjectIn.NewWindow, SettingsWords.OpenProjectInNewWindowChoice), (OpenProjectIn.CurrentWindow, SettingsWords.OpenProjectInCurrentWindowChoice),
            (OpenProjectIn.Ask, SettingsWords.OpenProjectInAskChoice)];

    /// <summary>The names of <see cref="DiscordShown"/>'s choices, in its order.</summary>
    public static readonly Words[] DiscordChoices =
        [SettingsWords.DiscordShowsPassengerOnlyChoice, SettingsWords.DiscordShowsSolutionChoice, SettingsWords.DiscordShowsSolutionAndFileChoice];

    /// <summary>The names of <see cref="Database.SqlKeywordCase"/>'s choices, in its order.</summary>
    public static readonly Words[] SqlKeywordCases = [SettingsWords.SqlKeywordsUpperChoice, SettingsWords.SqlKeywordsLowerChoice, SettingsWords.SqlKeywordsAsWrittenChoice];

    /// <summary>The names of Attributes format's choices, in <see cref="Passenger.Xaml.Features.XamlAttributeStyle"/>'s
    /// order.</summary>
    public static readonly Words[] AttributeStyles =
        [SettingsWords.AttributeStyleOnSingleLineChoice, SettingsWords.AttributeStyleFirstAttributeOnSingleLineChoice, SettingsWords.AttributeStyleOnDifferentLinesChoice,
            SettingsWords.AttributeStyleDoNotTouchChoice];

    /// <summary>The names of Attributes indenting's choices, in <see
    /// cref="Passenger.Xaml.Features.XamlAttributeIndent"/>'s order.</summary>
    public static readonly Words[] AttributeIndents =
        [SettingsWords.AttributeIndentSingleIndentChoice, SettingsWords.AttributeIndentDoubleIndentChoice, SettingsWords.AttributeIndentAlignByFirstAttributeChoice];

    /// <summary>The names of an element's inside indenting, in <see
    /// cref="Passenger.Xaml.Features.XamlContentIndent"/>'s order.</summary>
    public static readonly Words[] ContentIndents =
        [SettingsWords.ContentIndentDoNotTouchChoice, SettingsWords.ContentIndentOneIndentChoice, SettingsWords.ContentIndentZeroIndentChoice,
            SettingsWords.ContentIndentRemoveIndentChoice];

    /// <summary>Puts what the options changed in force: from the settings as they were applied last, to the options'.</summary>
    private readonly Action<AppSettings, AppSettings> apply;

    /// <summary>Vim mode's mappings file and what opens it in the window's editor, where the dialog has a window's.</summary>
    private readonly (string Path, Action Open)? vimrc;

    /// <summary>The button that opens Vim mode's mappings file.</summary>
    public const string OpenVimrcName = "OpenVimrc";
    private readonly SettingsPreview? preview;

    /// <summary>The settings as the dialog opened on them or last applied them, which what is changed since is told
    /// from, so another window's change meanwhile is not undone.</summary>
    private AppSettings applied;

    /// <summary>The window's actions, which the keymap page lists.</summary>
    private readonly ActionRegistry actions;
    private readonly List<Option> options = [];
    private readonly TextBox search;
    private readonly TreeList pages;

    /// <summary>The tree's rows as listed: every page's row under each open one, or, while a search keeps some, those it keeps
    /// and the pages above them, open.</summary>
    private readonly TreeRows<PageRow> pageRows = [];

    /// <summary>Each page's row, by its page.</summary>
    private readonly Dictionary<string, PageRow> rowOf = Tree.ToDictionary(t => t.Page, t => new PageRow(t.Page, PathOf(t.Page).Count - 1));

    /// <summary>The pages a search keeps options of (or the Keymap page's own finds), in the tree's order; every page while
    /// there is no search.</summary>
    private string[] kept = [];

    /// <summary>What the link under "Nothing matches" asks for: the search emptied.</summary>
    private const string ClearSearch = "settings.clearSearch";

    /// <summary>Whether a search (or Find Actions by Shortcut) narrows the pages.</summary>
    private bool searching;

    /// <summary>The pages open as the person left them, kept while a search opens those above what it keeps.</summary>
    private HashSet<string>? openBeforeSearch;
    private readonly TextBlock heading;
    private readonly StackPanel body;
    private readonly EmptyState nothing;

    /// <summary>The page's room at its right: its gutter, where its scroll bar shows over the page, clear of what it shows.</summary>
    private const double Gutter = Gaps.Page;

    /// <summary>The room every page keeps above its heading and, once scrolled to its end, under its last row, above the
    /// footer's bar.</summary>
    public const double Edge = Gaps.Group;

    /// <summary>The search field's room in the pages' column, the pages' bands as wide as it below.</summary>
    private static readonly Thickness PagesInset = new(Gaps.Normal);

    /// <summary>What a page keeps above its options as they scroll (the Keymap page's toolbar).</summary>
    private readonly Decorator pageTop = new() { Margin = new Thickness(0, 0, Gutter, 0) };

    /// <summary>OK and Apply, which put the options in force: greyed while an option holds a value Settings refuses.</summary>
    private readonly Button ok = DialogFooter.Default();
    private readonly Button applyButton = new() { [ShownWords.ContentProperty] = SharedWords.Apply };

    /// <param name="preview">An optional temporary visual overlay, released when this dialog closes.</param>
    /// <param name="agents">The agents' setup the Agents page shows: this copy's, and the window's folder.</param>
    /// <param name="editorConfigs">What the window's folder's .editorconfig files set over the rows, followed while it is open.</param>
    /// <param name="trust">The folders the person answered for, which the Trusted Folders page shows, where the window keeps them.</param>
    /// <param name="questions">The window's first-time questions, whose answers their rows show and change.</param>
    public SettingsDialog(AppSettings current, ActionRegistry actions, Action<AppSettings, AppSettings> apply, Mcp.AgentSetup? agents = null, SettingsPreview? preview = null,
        FolderEditorConfigs? editorConfigs = null, TrustAnswers? trust = null, FirstTimeQuestions? questions = null, Agents.AgentConnector? connector = null,
        (string Path, Action Open)? vimrc = null, AllowedAgentTools? allowedTools = null)
    {
        this.apply = apply;
        this.allowedTools = allowedTools;
        this.vimrc = vimrc;
        this.connector = connector;
        this.trust = trust;
        this.questions = questions;
        this.preview = preview;
        this.editorConfigs = editorConfigs;
        Closed += (_, _) => preview?.Dispose();
        this.actions = actions;
        Working = current;
        applied = current;
        ShownWords.Set(this, TitleProperty, SettingsWords.SettingsTitle);
        Width = DialogWidths.Workspace;
        Height = 700;
        MinWidth = 640;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        AddOptions(agents ?? Mcp.AgentSetup.Here(null, current.TerminalShell));
        search = SearchBox.Of(SettingsWords.SearchSettings);
        search.Margin = new Thickness(PagesInset.Left, PagesInset.Top, PagesInset.Right, Gaps.Small);
        TypedText.Hear(search, Filter);
        pages = new TreeList { Classes = { StyleClasses.Tree, StyleClasses.Pages }, Padding = new Thickness(PagesInset.Left, 0), ItemsSource = pageRows };
        ReusedRows.Use(pages, PageRowView);
        TreeKeys.Attach<PageRow>(pages, Toggle);
        pages.SelectionChanged += (_, _) => ShowPage();
        heading = new TextBlock { Classes = { StyleClasses.PageTitle }, Margin = new Thickness(0, 0, Gutter, Gaps.Wide) };
        // The scroll bar shows over the scrolled page's right, so the gutter is inside it: the bar stands there, beside the rows.
        body = new StackPanel { Spacing = Gaps.Wide, Margin = new Thickness(0, 0, Gutter, Edge) };
        nothing = new EmptyState(SharedWords.NothingMatches) { IsVisible = false };
        nothing.Offer(ClearSearch, SettingsWords.ClearSearch);
        nothing.ActionRequested += (_, _) =>
        {
            Query = string.Empty;
            search.Focus();
        };

        ok.Click += (_, _) => Ok();
        applyButton.Click += (_, _) => Apply();

        Border leftPane = DialogSide.Of(search, pages, 240);
        DockPanel right = new() { Margin = new Thickness(Gaps.Page, Edge, 0, 0) };
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(pageTop, Dock.Top);
        right.Children.Add(heading);
        right.Children.Add(pageTop);
        Rows = new ScrollViewer { Content = body };
        // Where a search keeps nothing, it says so in the page's place, where the eye goes for what it found.
        right.Children.Add(new Panel { Children = { Rows, nothing } });
        Content = DialogFooter.Page(new DockPanel { Children = { leftPane, right } }, DialogFooter.OkCancel(ok, () => Close(false), more: applyButton));
        Filter();
        Opened += (_, _) => Dispatcher.UIThread.Post(() => search.Focus(), DispatcherPriority.Loaded);
        if (editorConfigs is not null)
        {
            editorConfigs.Changed += EditorConfigsChanged;
            Closed += (_, _) => editorConfigs.Changed -= EditorConfigsChanged;
            IdeErrors.Observe(ShowSaidOverAsync());
        }
    }

    /// <summary>The settings as the options now stand.</summary>
    public AppSettings Working { get; private set; }

    /// <summary>The chosen page's rows, scrolled under its heading: a panel of them, one under another.</summary>
    public ScrollViewer Rows { get; }

    /// <summary>The Live Templates page, made as it is first shown or asked for.</summary>
    public LiveTemplatesPane Templates =>
        templates ??= new LiveTemplatesPane(TemplateChange.Applied(Working.LiveTemplates), list => Change(s => s with { LiveTemplates = TemplateChange.Of(list) }));

    private LiveTemplatesPane? templates;

    /// <summary>The Postfix Completion page, made as it is first shown or asked for.</summary>
    public PostfixTemplatesPane Postfix => postfix ??= new PostfixTemplatesPane(Working, Change, (label, editor, when) => Following(label, editor, when));

    private PostfixTemplatesPane? postfix;

    public string Query
    {
        get => search.Text ?? string.Empty;
        set => search.Text = value;
    }

    /// <summary>The pages a search keeps options of, in the tree's order; every page with options of its own while there is
    /// no search.</summary>
    public IReadOnlyList<string> Pages => [.. kept.Where(p => options.Any(o => o.Page == p) || p == KeymapPage)];

    /// <summary>The tree's rows as listed, each page's name indented two spaces a level below the top.</summary>
    public IReadOnlyList<string> Listed => [.. pageRows.Select(r => new string(' ', r.Depth * 2) + r.Page)];

    /// <summary>The page chosen; set, the pages above it open so its row shows.</summary>
    public string? Page
    {
        get => (pages.SelectedItem as PageRow)?.Page;
        set
        {
            if (value is not null && rowOf.ContainsKey(value))
            {
                foreach (string above in PathOf(value).SkipLast(1))
                {
                    rowOf[above].IsExpanded = true;
                }
                ListRows();
            }
            pages.SelectedItem = value is null ? null : rowOf.GetValueOrDefault(value);
        }
    }

    /// <summary>Opens or closes a page's row; one closed over the page chosen takes the choice.</summary>
    private void Toggle(PageRow row)
    {
        if (!row.Expands)
        {
            return;
        }
        bool hid = row.IsExpanded && Page is { } chosen && PathOf(chosen).SkipLast(1).Contains(row.Page);
        row.IsExpanded = !row.IsExpanded;
        ListRows();
        if (hid)
        {
            pages.SelectedItem = row;
        }
        pages.Retell();
    }

    /// <summary>Lists the rows: under each open page those the search keeps (every one without a search), a page opening
    /// only where it has some.</summary>
    private void ListRows()
    {
        HashSet<string> listed = [.. kept.SelectMany(PathOf)];
        IEnumerable<PageRow> Under(string? parent) => Tree.Where(t => t.Parent == parent && listed.Contains(t.Page)).Select(t => rowOf[t.Page]);
        foreach (PageRow row in rowOf.Values)
        {
            row.Expands = Under(row.Page).Any();
        }
        pageRows.Show([.. TreeRows<PageRow>.Shown(Under(null), row => Under(row.Page))]);
    }

    /// <summary>The options the chosen page shows now, by their labels.</summary>
    public IReadOnlyList<string> Shown => [.. options.Where(o => o.Page == Page && o.Kept).Select(o => o.Label)];

    /// <summary>How many options' rows are made: those of the pages shown so far that a search kept.</summary>
    public int RowsMade => options.Count(o => o.Made is not null);

    /// <summary>Why the options as they stand cannot be put in force, naming the setting whose value Settings refuses;
    /// null when they can.</summary>
    public string? Refused => Declared.All.Select(s => s.Refused(applied, Working)).FirstOrDefault(r => r is not null);

    /// <summary>OK: the settings applied, and the dialog closed; nothing while a value is refused.</summary>
    public void Ok()
    {
        if (Refused is null)
        {
            Apply();
            Close(true);
        }
    }

    /// <summary>Apply: what the options changed put in force, the dialog kept open; nothing while a value is refused.</summary>
    public void Apply()
    {
        if (Refused is null)
        {
            apply(applied, Working);
            applied = Working;
            preview?.Update(applied, Working);
            ApplyTrust();
            ApplyQuestions();
            ApplyAllowedTools();
        }
    }

    /// <summary>Changes one setting, as its option does, OK and Apply greyed while a value it holds is refused.</summary>
    public void Change(Func<AppSettings, AppSettings> change)
    {
        Working = change(Working);
        ok.IsEnabled = applyButton.IsEnabled = Refused is null;
        preview?.Update(applied, Working);
        foreach (Control editor in dependents.Select(d => d.Editor).Distinct())
        {
            Follow(editor);
        }
    }

    private void Filter()
    {
        string[] words = WordsMatch.Folded(Query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Func<Option, bool> byShortcut = ShortcutFiltered();
        foreach (Option option in options)
        {
            option.Kept = words.All(w => WordsMatch.Holds(option.Found(), w)) && byShortcut(option);
        }
        string? was = Page;
        searching = words.Length > 0 || shortcutFilter is not null;
        bool keymapsOwn = shortcutFilter is not null || FindsKeymapChoice(words);
        kept = !searching ? [.. EveryPage] : [.. EveryPage.Where(p => options.Any(o => o.Page == p && o.Kept) || (p == KeymapPage && keymapsOwn))];
        // A search opens the pages above what it keeps, the person's own opening coming back once it is cleared.
        if (searching)
        {
            openBeforeSearch ??= [.. rowOf.Values.Where(r => r.IsExpanded).Select(r => r.Page)];
            foreach (string above in kept.SelectMany(p => PathOf(p).SkipLast(1)))
            {
                rowOf[above].IsExpanded = true;
            }
        }
        else if (openBeforeSearch is { } open)
        {
            openBeforeSearch = null;
            foreach (PageRow row in rowOf.Values)
            {
                row.IsExpanded = open.Contains(row.Page);
            }
        }
        // The rows kept stay the same rows, so a page still listed stays chosen, the Keymap page's top, Find Shortcut with it, kept.
        ListRows();
        nothing.IsVisible = kept.Length == 0;
        // A search lands on the first page a setting's row is kept on; a list's items (the keymap's actions, the live templates) rank after.
        Page = was is not null && kept.Contains(was) && (!searching || Pages.Contains(was)) ? was
            : searching ? Pages.FirstOrDefault(p => p == KeymapPage ? keymapsOwn : options.Any(o => o.Page == p && o.Kept && o.IsSetting)) ?? Pages.FirstOrDefault()
            : was ?? EveryPage[0];
        ShowPage();
    }

    private void ShowPage()
    {
        body.Children.Clear();
        ShownWords.Set(heading, TextBlock.TextProperty, Page is { } shown ? NameOf(shown) : null);
        pageTop.Child = Page == KeymapPage ? keymapHeader : null;
        // Only the rows the search keeps, each made as it is first shown, a list's items (the keymap's actions) under its titles after the options.
        keymapList.Children.Clear();
        foreach (Option option in options.Where(o => o.Page == Page && o.Kept))
        {
            (option.Action is null ? body.Children : keymapList.Children).Add(option.Row);
        }
        if (keymapList.Children.Count > 0)
        {
            body.Children.Add(keymapTable);
        }
        // A page of its own rows says first what it is for (the Keymap page over its header), as the page above it says under its link.
        keymapAbout.IsVisible = !searching;
        if (!searching && body.Children.Count > 0 && Page is { } own && own != KeymapPage && AboutOf(own) is { } about)
        {
            body.Children.Insert(0, Column(MutedText.Wrapped(about)));
        }
        // A page with nothing of its own to show (a group of pages, or one the search keeps only for what is under it) lists the pages under it.
        if (Page is { } page && body.Children.Count == 0 && page != KeymapPage)
        {
            foreach (string under in Tree.Where(t => t.Parent == page && kept.Contains(t.Page)).Select(t => t.Page))
            {
                body.Children.Add(PageLink(under));
            }
        }
    }

    /// <summary>A page under the one shown, as that one lists it: its name, going to it, and what it is for, or, while a
    /// search narrows the pages, the first of what the search kept of it.</summary>
    private Control PageLink(string page)
    {
        Button go = new() { [ShownWords.ContentProperty] = NameOf(page), Tag = page, Classes = { StyleClasses.Link }, HorizontalAlignment = HorizontalAlignment.Left };
        go.Click += (_, _) => Page = page;
        Words? about = searching ? null : AboutOf(page);
        Words[] holds = about is not null ? [about] : [.. options.Where(o => o.Kept && PathOf(o.Page).Contains(page)).DistinctBy(o => o.Label).Take(4).Select(o => o.Shown)];
        TextBlock said = new WrappingWords { [ShownWords.TextProperty] = holds.Length == 0 ? null : holds.Aggregate(SettingsWords.ThenAnother), Classes = { StyleClasses.Muted } };
        return new StackPanel { Spacing = Gaps.Tight, Children = { go, said } };
    }

    /// <summary>What a page is for, said first on the page itself and under its link where the page above it has no rows
    /// of its own; null for a page of no rows of its own, which lists the pages under it.</summary>
    public static Words? AboutOf(string page) => Tree.Single(t => t.Page == page).About;

    /// <summary>The pages the page chosen lists, each with the words under its link.</summary>
    public IReadOnlyList<(string Page, string Said)> Links =>
        [.. body.Children.OfType<StackPanel>().Select(p => p.Children is [Button go, TextBlock said] && go.Classes.Contains(StyleClasses.Link) ? (go.Tag as string, said.Text) : (null, null))
            .Where(l => l.Item1 is not null).Select(l => (l.Item1!, l.Item2 ?? string.Empty))];

    /// <summary>A page's row in the tree: its chevron where pages sit under it, and its name, indented by its level, ending in
    /// an ellipsis where the column is too narrow for it, its whole words in its tip.</summary>
    private Control PageRowView()
    {
        RowExpander chevron = RowExpander.Of<PageRow>(Toggle);
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { chevron, name } };
        return row.Showing<PageRow>(page =>
        {
            row.Margin = ListRow.Indent(page.Depth);
            chevron.Expands = page.Expands;
            chevron.IsOpen = page.IsExpanded;
            ShownWords.Set(name, TextBlock.TextProperty, NameOf(page.Page));
        });
    }

    /// <summary>A page's row in the tree.</summary>
    public sealed class PageRow(string page, int depth) : Observable, ITreeRow
    {
        private bool isExpanded;
        private bool expands;

        public string Page { get; } = page;

        public int Depth { get; } = depth;

        /// <summary>Whether pages are listed under it: any at all, or, while a search keeps some, any it keeps.</summary>
        public bool Expands
        {
            get => expands;
            set => Set(ref expands, value);
        }

        public bool IsExpanded
        {
            get => isExpanded;
            set => Set(ref isExpanded, value);
        }
    }

    /// <summary>Every declared setting's row, in the order <see cref="Declared"/> makes them, each page's rows in its order:
    /// where the dialog adds a row itself in a setting's place (an editor of its own, a row it builds round a setting with
    /// none of its own, rows beside it, a row only some systems offer), that instead. Then the first-time questions' rows,
    /// each after its page's settings, and the pages that are one control.</summary>
    private void AddOptions(Mcp.AgentSetup agents)
    {
        ThemePicker = new ThemePicker(Declared.Look, () => Working, Change);
        SchemePicker = new ThemePicker(Declared.ColourScheme, () => Working, Change);
        Dictionary<Setting, Action> own = new()
        {
            [Declared.Look] = () => Add(Declared.Look, ThemePicker),
            [Declared.ColourScheme] = () =>
            {
                Add(Declared.ColourScheme, SchemePicker);
                AddThemeSources();
            },
            [Declared.MainMenuBar] = () =>
            {
                AddMergedTitleBar();
                if (!OperatingSystem.IsMacOS())
                {
                    Add(Declared.MainMenuBar);
                }
            },
            [Declared.OpenProjectIn] = AddOpenProjectIn,
            [Declared.CheckForUpdates] = () =>
            {
                Add(Declared.CheckForUpdates);
                AddTrust();
            },
            [Declared.DiscordShows] = AddDiscord,
            [Declared.SoftWrapIndent] = () =>
            {
                AddSoftWrapFiles();
                Add(Declared.SoftWrapIndent);
            },
            [Declared.VimKeysToKeymap] = () =>
            {
                Add(Declared.VimKeysToKeymap, () => Declared.VimKeysToKeymap.Box(Working, Change, stroke => KeymapDoes(actions, stroke)));
                AddVimrc();
            },
            [Declared.IdleSeconds] = AddSaveWhenIdle,
            [Declared.ShowBuildResults] = () =>
            {
                AddBuildWindow();
                Add(Declared.ShowBuildResults);
            },
            // Windows Forms draws only on Windows: elsewhere a form opens as the form layout stands, its code by default.
            [Declared.OpenFormsInDesigner] = () =>
            {
                if (OperatingSystem.IsWindows())
                {
                    Add(Declared.OpenFormsInDesigner);
                }
            },
            // WSL Containers is Windows' alone, so elsewhere the engine is always docker's.
            [Declared.ContainerEngine] = () =>
            {
                if (OperatingSystem.IsWindows())
                {
                    Add(Declared.ContainerEngine);
                }
            },
            [Declared.WebRuntime] = () =>
            {
                Add(Declared.WebRuntime);
                AddNodeInterpreter();
            },
            [Declared.Eslint] = AddEslint,
            [Declared.Prettier] = AddPrettier,
            [Declared.OfferAgents] = () => AddAgents(agents),
            // Its row stands among the Agents page's own, under the agents on this computer.
            [Declared.McpServer] = () => { },
            [Declared.Keymap] = AddKeymap,
        };
        foreach (Setting setting in Declared.Every)
        {
            if (own.TryGetValue(setting, out Action? add))
            {
                add();
            }
            else if (setting.Row is not null)
            {
                Add(setting);
            }
        }
        foreach (FirstTimeQuestion question in Declared.Questions)
        {
            Add(question);
        }
        AddPage(PostfixPage, () => Postfix,
            [SettingsWords.PostfixWords, .. Languages.CSharp.PostfixTemplates.All.SelectMany(t => (Words[])[Words.Verbatim(t.Name), t.Description, Words.Verbatim(t.Example)])]);
        AddPage(LiveTemplatesPage, () => Templates,
            [SettingsWords.LiveTemplatesWords, .. CSharp.LiveTemplates.BuiltIn.SelectMany(t => (Words[])[Words.Verbatim(t.Abbreviation), t.Described])]);
    }

    /// <summary>Whether the main menu merges with the window's title, where the system's title bars let it: greyed, saying
    /// why, on a desktop whose title bars Passenger can't draw.</summary>
    private void AddMergedTitleBar()
    {
        if (TitleBars.Offered)
        {
            CheckBox merge = Check(Working.MergeMainMenuWithWindowTitle, v => Change(s => s with { MergeMainMenuWithWindowTitle = v }));
            merge.IsEnabled = TitleBars.NotOnThisDesktop is null;
            Add(LayoutPage, SettingsWords.MergeMainMenuWithWindowTitleLabel, merge, SettingsWords.MergeMainMenuWithWindowTitleWords,
                TitleBars.NotOnThisDesktop ?? TitleBars.OwnFrame);
        }
    }

    /// <summary>Where a project opens, a choice of each place, side by side, wrapping onto another line where the page has
    /// no room for them all.</summary>
    private void AddOpenProjectIn() => Add(GeneralPage, SettingsWords.OpenProjectInLabel, () =>
    {
        WrapPanel openIn = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Group, LineSpacing = Gaps.Tight };
        foreach ((OpenProjectIn choice, Words name) in OpenProjectChoices)
        {
            RadioButton radio = new() { [ShownWords.ContentProperty] = name, GroupName = "openProjectIn", IsChecked = Working.OpenProjectIn == choice };
            radio.IsCheckedChanged += (_, _) =>
            {
                if (radio.IsChecked == true)
                {
                    Change(s => s with { OpenProjectIn = choice });
                }
            };
            openIn.Children.Add(radio);
        }
        return openIn;
    }, SettingsWords.OpenProjectInWords);

    /// <summary>The Discord page: whether the folder shows in Discord, what it shows, and whether it says so while idle, each
    /// greyed, saying why, while what it follows is off.</summary>
    private void AddDiscord()
    {
        Lazy<(CheckBox Discord, ComboBox Shows, Control Idle)> discordRows = new(() =>
        {
            SettingWhen shown = new(s => s.ShowInDiscord, SettingsWords.ShowInDiscordOff);
            ComboBox shows = Following(SettingsWords.DiscordShowsLabel, Declared.DiscordShows.Box(Working, Change), shown);
            NumericUpDown idleMinutes = Following(SettingsWords.DiscordIdleLabel, Declared.DiscordIdleMinutes.Box(Working, Change), shown,
                new SettingWhen(s => s.DiscordIdle, SettingsWords.DiscordIdleOff));
            CheckBox whenIdle = Following(SettingsWords.DiscordIdleLabel, Check(Working.DiscordIdle, v => Change(s => s with { DiscordIdle = v })), shown);
            CheckBox discord = Check(Working.ShowInDiscord, v => Change(s => s with { ShowInDiscord = v }));
            return (discord, shows, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { whenIdle, NumberSetting.WithUnit(idleMinutes, SettingsWords.UnitMinutes) } });
        });
        Add(DiscordPage, SettingsWords.ShowInDiscordLabel, () => discordRows.Value.Discord, SettingsWords.ShowInDiscordWords(SettingsWords.DiscordWords), SettingsWords.ShowInDiscordNote);
        Add(DiscordPage, SettingsWords.DiscordShowsLabel, () => discordRows.Value.Shows, SettingsWords.DiscordShowsWords(SettingsWords.DiscordWords), SettingsWords.DiscordShowsNote);
        Add(DiscordPage, SettingsWords.DiscordIdleLabel, () => discordRows.Value.Idle, SettingsWords.DiscordIdleWords(SettingsWords.DiscordWords));
    }

    /// <summary>Vim mode's mappings file, named where it lies, opened in an editor tab behind the dialog, made empty where
    /// there is none: a window's own Settings alone has one.</summary>
    private void AddVimrc()
    {
        if (vimrc is not { } file)
        {
            return;
        }
        Add(TypingPage, SettingsWords.VimrcLabel, () =>
        {
            Button open = new() { Name = OpenVimrcName, [ShownWords.ContentProperty] = SettingsWords.VimrcOpen };
            open.Click += (_, _) => file.Open();
            return open;
        }, SettingsWords.VimrcWords, SettingsWords.VimrcNote(PathNames.Shown(file.Path, null)));
    }

    /// <summary>Which files wrap their lines, greyed, saying why, while wrapping is off.</summary>
    private void AddSoftWrapFiles() => Add(EditorPage, SettingsWords.SoftWrapFilesLabel, () =>
    {
        TextBox masks = new() { Text = Working.SoftWrapFiles, [ShownWords.PlaceholderTextProperty] = SettingsWords.NoFiles };
        ShownWords.Set(masks, ToolTip.TipProperty, SettingsWords.MasksTip);
        Following(SettingsWords.SoftWrapFilesLabel, masks, new SettingWhen(s => s.SoftWrap, SettingsWords.SoftWrapOff));
        TypedText.Hear(masks, () => Change(s => s with { SoftWrapFiles = masks.Text ?? string.Empty }));
        CheckBox wrapFiles = Check(Working.SoftWrap, v => Change(s => s with { SoftWrap = v }));
        DockPanel.SetDock(wrapFiles, Dock.Left);
        return new DockPanel { HorizontalSpacing = 8, MaxWidth = OptionRow.EditorWidth, Children = { wrapFiles, masks } };
    }, SettingsWords.SoftWrapFilesWords);

    /// <summary>Whether files save once the person is idle, and after how many seconds, greyed, saying why, while it is off.</summary>
    private void AddSaveWhenIdle() => Add(SavingPage, SettingsWords.SaveWhenIdleLabel, () =>
    {
        NumericUpDown seconds = Following(SettingsWords.SaveWhenIdleLabel, Declared.IdleSeconds.Box(Working, Change), new SettingWhen(s => s.SaveWhenIdle, SettingsWords.SaveWhenIdleOff));
        CheckBox idle = Check(Working.SaveWhenIdle, v => Change(s => s with { SaveWhenIdle = v }));
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { idle, NumberSetting.WithUnit(seconds, SettingsWords.UnitSeconds) } };
    }, SettingsWords.SaveWhenIdleWords);

    /// <summary>Whether the Build window opens on a build, and on one another action asks for, greyed, saying why, while the
    /// first is off.</summary>
    private void AddBuildWindow()
    {
        Lazy<(CheckBox Explicitly, CheckBox Implicitly)> buildWindow = new(() =>
        {
            CheckBox implicitly = Following(SettingsWords.OpenBuildWindowOnImplicitBuildLabel,
                Check(Working.OpenBuildWindowOnImplicitBuild, v => Change(s => s with { OpenBuildWindowOnImplicitBuild = v })),
                new SettingWhen(s => s.OpenBuildWindowOnBuild, SettingsWords.BuildWindowOnBuildOff));
            CheckBox explicitly = Check(Working.OpenBuildWindowOnBuild, v => Change(s => s with { OpenBuildWindowOnBuild = v }));
            return (explicitly, implicitly);
        });
        Add(BuildPage, SettingsWords.OpenBuildWindowOnBuildLabel, () => buildWindow.Value.Explicitly, SettingsWords.OpenBuildWindowOnBuildWords);
        Add(BuildPage, SettingsWords.OpenBuildWindowOnImplicitBuildLabel, () => buildWindow.Value.Implicitly, SettingsWords.OpenBuildWindowOnImplicitBuildWords);
    }

    /// <summary>The Node.js the web languages' servers and scripts run on, else the PATH's.</summary>
    private void AddNodeInterpreter() => Add(WebPage, SettingsWords.NodeInterpreterLabel, () =>
    {
        TextBox node = new()
        {
            Text = Working.NodeInterpreter ?? string.Empty, [ShownWords.PlaceholderTextProperty] = Passenger.Core.Programs.Node() ?? SettingsWords.NotOnPath,
            MaxWidth = OptionRow.EditorWidth,
        };
        TypedText.Hear(node, () => Change(s => s with { NodeInterpreter = string.IsNullOrWhiteSpace(node.Text) ? null : node.Text.Trim() }));
        return node;
    }, SettingsWords.NodeInterpreterWords, SettingsWords.NodeInterpreterNote);

    /// <summary>A declared setting's own row, on its page, its editor made from the declaration as the page is first shown.</summary>
    private void Add(Setting setting) => Add(setting, () => setting.Editor(Working, Change));

    /// <summary>A declared setting's own row, its editor made by the dialog round what only the dialog knows.</summary>
    private void Add(Setting setting, Control editor) => Add(setting, () => editor);

    /// <summary>A declared setting's own row, its editor made as its page is first shown.</summary>
    private void Add(Setting setting, Func<Control> editor)
    {
        SettingRow row = setting.Row ?? throw new ArgumentException("A setting with no row of its own goes in a row the dialog builds", nameof(setting));
        Add(row.Page, row.Label, () =>
        {
            Control made = editor();
            return row.When is { } when ? Following(row.Label, made, when) : made;
        }, row.Searched, row.NoteShown, over: row.Over);
    }

    /// <summary>The editors another setting greys, each by its row's label, with its own tip and what it takes effect under,
    /// an editor following several settings once for each.</summary>
    private readonly List<(string Label, Control Editor, Words? Tip, SettingWhen When)> dependents = [];

    /// <summary>An editor of a row, a declared one's or one the dialog builds, greyed, saying why, while a setting it follows
    /// leaves it no effect (<see cref="SettingRow.When"/>), the first of <paramref name="when"/> not holding saying it.</summary>
    private T Following<T>(Words label, T editor, params SettingWhen[] when)
        where T : Control
    {
        ToolTip.SetShowOnDisabled(editor, true);
        Words? tip = ShownWords.Of(editor, ToolTip.TipProperty);
        foreach (SettingWhen each in when)
        {
            dependents.Add((label.English, editor, tip, each));
        }
        Follow(editor);
        return editor;
    }

    private void Follow(Control editor)
    {
        (string Label, Control Editor, Words? Tip, SettingWhen When)[] follows = [.. dependents.Where(d => d.Editor == editor)];
        ToolButtons.Grey(editor, follows.FirstOrDefault(d => !d.When.Holds(Working)).When?.Why, follows.FirstOrDefault().Tip);
    }

    /// <summary>Why a row is greyed as the settings stand; null where it takes effect, or is no row another greys.</summary>
    public Words? WhyGreyed(string label) =>
        Made(label) && dependents.FirstOrDefault(d => d.Label == label && !d.When.Holds(Working) && !d.Editor.IsEnabled) is { When: { } when } ? when.Why : null;

    /// <summary>Makes the row of a label, if not made yet, as its page shows it; whether there is one.</summary>
    private bool Made(string label) => options.FirstOrDefault(o => o.Label == label) is { } option && option.Row is not null;

    /// <summary>What the folder's .editorconfig files set over the rows, followed while the dialog is open.</summary>
    private readonly FolderEditorConfigs? editorConfigs;

    /// <summary>Each row the folder's .editorconfig files may set, by its label, with what says so under it.</summary>
    private readonly List<(string Label, EditorConfigOver Over, TextBlock Said)> saidOver = [];

    /// <summary>Reads of what the .editorconfig files set, the last asked alone landing.</summary>
    private int saidAsked;

    /// <summary>What the folder's .editorconfig files set over a row, by its label, a line to each key as the row shows them;
    /// null where they set nothing over it.</summary>
    public string? SaidOver(string label) => Made(label) && saidOver.FirstOrDefault(s => s.Label == label).Said is { IsVisible: true } said ? said.Text : null;

    /// <summary>What the folder's .editorconfig files set as last read, which a row made since says too.</summary>
    private EditorConfigLines? saidRead;

    private void EditorConfigsChanged(object? sender, EventArgs e) => IdeErrors.Observe(ShowSaidOverAsync());

    /// <summary>Says under each row what the folder's .editorconfig files set over it, once read off the window's thread.</summary>
    private async Task ShowSaidOverAsync()
    {
        int mine = ++saidAsked;
        EditorConfigLines read = await editorConfigs!.ReadAsync();
        if (mine != saidAsked)
        {
            return;
        }
        saidRead = read;
        foreach ((_, EditorConfigOver over, TextBlock said) in saidOver)
        {
            Say(read, over, said);
        }
    }

    /// <summary>What the .editorconfig files set over a row, said under it.</summary>
    private static void Say(EditorConfigLines read, EditorConfigOver over, TextBlock said)
    {
        IReadOnlyList<string> lines = read.Shortly(over);
        said.Text = string.Join('\n', lines);
        said.IsVisible = lines.Count > 0;
    }

    /// <summary>A page that is one control of its own (the live templates' list and editor), the whole of its width, made
    /// as it is first shown, found by a search for any of its words.</summary>
    private void AddPage(string page, Func<Control> content, IReadOnlyList<Words> keywords) => options.Add(new Option(page, NameOf(page), content, keywords) { Lists = true });

    /// <summary>An option's row (<see cref="Add(string, Words, Func{Control}, Words, Words?, EditorConfigOver?)"/>) of an
    /// editor already made.</summary>
    private Option Add(string page, Words label, Control editor, Words keywords, Words? note = null, EditorConfigOver? over = null) =>
        Add(page, label, () => editor, keywords, note, over);

    /// <summary>An option's row: its label, what edits it, and a note under the editor when it needs saying what it
    /// does; one the folder's .editorconfig files may set the keys it is said over by. Found by a search from its words
    /// alone, its label's in either language, it is made as its page is first shown.</summary>
    private Option Add(string page, Words label, Func<Control> editor, Words keywords, Words? note = null, EditorConfigOver? over = null)
    {
        // A row an .editorconfig says over is found by the keys that do, as a person reads them in the file.
        string keys = over is null ? string.Empty : $" editorconfig {string.Join(' ', over.Keys.Concat(over.Aliases))}";
        Option option = new(page, label, () => Row(label, editor(), note, over), [keywords], keys: keys);
        options.Add(option);
        return option;
    }

    /// <summary>An action's row in the Keymap page's list, under its titles after the page's options: found by a search from
    /// its title and words as an option is, and made as the page is first shown.</summary>
    private Option AddListed(Words label, Func<Control> row, Words keywords, string action)
    {
        Option option = new(KeymapPage, label, row, [keywords], action);
        options.Add(option);
        return option;
    }

    /// <summary>An option's row as its page first shows it: its label, its editor, its note, and what the folder's
    /// .editorconfig files set over it, as last read.</summary>
    private OptionRow Row(Words label, Control editor, Words? note, EditorConfigOver? over)
    {
        // Beside an editor of several lines the label stands level with its first line.
        double firstLine = editor switch
        {
            TextBox { AcceptsReturn: true } => 5,
            StackPanel { Orientation: Orientation.Vertical, Children: [TextBox, ..] } => 5,
            global::Passenger.App.Settings.ThemeExplorer => 5,
            StackPanel { Orientation: Orientation.Vertical, Children: [RadioButton or Border { Classes: [StyleClasses.Framed] }, ..] } => 6,
            _ => -1,
        };
        TextBlock name = new WrappingWords
        {
            [ShownWords.TextProperty] = label,
            Padding = new Thickness(0, 0, Gaps.Group, 0),
        };
        AutomationProperties.SetLabeledBy(editor, name);
        // The one field of an editor of several parts (a check box before it, its problem under it) is heard by the row's words.
        if (editor is not TextBox && editor.GetLogicalDescendants().OfType<TextBox>().ToList() is [{ } field] && AutomationProperties.GetName(field) is null or "")
        {
            AutomationProperties.SetLabeledBy(field, name);
        }
        TextBlock? said = note is null ? null
            : new WrappingWords { [ShownWords.TextProperty] = note, HorizontalAlignment = HorizontalAlignment.Left, Classes = { StyleClasses.Muted } };
        TextBlock? setOver = null;
        if (over is not null)
        {
            setOver = new WrappingWords { HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false, Classes = { StyleClasses.SaidOver } };
            saidOver.Add((label.English, over, setOver));
            if (saidRead is { } read)
            {
                Say(read, over, setOver);
            }
        }
        return new OptionRow(name, editor, said, firstLine, setOver);
    }

    private static CheckBox Check(bool value, Action<bool> changed)
    {
        CheckBox box = new() { IsChecked = value };
        box.IsCheckedChanged += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    /// <summary>An option as a search finds it, by its page, label and words, in English and in the person's language, and
    /// by the .editorconfig keys that say over it, its row made as its page is first shown (<see cref="Row"/>); whether the
    /// search keeps it.</summary>
    private sealed class Option(string page, Words label, Func<Control> make, IReadOnlyList<Words> words, string? action = null, string keys = "")
    {
        public string Page { get; } = page;

        /// <summary>The names of its page and those above it, which a search finds it by too.</summary>
        public string Path { get; } = string.Join(' ', PathOf(page));

        /// <summary>Its label's English, by which code and agents name it.</summary>
        public string Label { get; } = label.English;

        /// <summary>Its label as shown, which a search finds it by too.</summary>
        public Words Shown { get; } = label;

        /// <summary>The words a search finds it by beside its label and its pages' names.</summary>
        public IReadOnlyList<Words> Words
        {
            get => words;
            set
            {
                words = value;
                found = default;
            }
        }

        /// <summary>What a search finds it by, folded (<see cref="WordsMatch"/>), and the language it was said in.</summary>
        private (UiLanguage? In, string Folded) found;

        /// <summary>What a search finds it by in English: its page, its label, its words and the keys that say over it.</summary>
        public string Searched => $"{Page} {Label} {string.Join(' ', Words.Select(w => w.English))}{keys}";

        /// <summary>What a search finds it by in the person's language: its label, its words and its pages' names.</summary>
        public string Seen() => string.Join(' ', [Shown.Shown, .. Words.Select(w => w.Shown), .. PathOf(Page).Select(p => NameOf(p).Shown)]);

        /// <summary>All a search finds it by, in English and the person's language, folded once for the language in force.</summary>
        public string Found()
        {
            if (found.In != UiLanguage.InForce)
            {
                found = (UiLanguage.InForce, WordsMatch.Folded($"{Searched} {Seen()} {Path}"));
            }
            return found.Folded;
        }

        public string? Action { get; } = action;

        /// <summary>Whether it is a page's own list (the live templates, the postfix templates), found by its items' words,
        /// rather than a setting's row.</summary>
        public bool Lists { get; init; }

        /// <summary>Whether it is a setting's row: neither the keymap's action nor a page's own list.</summary>
        public bool IsSetting => Action is null && !Lists;

        public bool Kept { get; set; } = true;

        /// <summary>The row, once made.</summary>
        public Control? Made { get; private set; }

        public Control Row => Made ??= make();
    }
}
