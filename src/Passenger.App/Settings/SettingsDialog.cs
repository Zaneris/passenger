using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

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
    public const string UnityPage = "Unity";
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
        (UnityPage, LanguagesPage, SettingsWords.UnityPage, SettingsWords.UnityPageAbout),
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

    /// <summary>Goes to the place a file sets a row's value at in the window's editor, which takes the keys where the dialog
    /// closed for it; null where the dialog has no window's.</summary>
    private readonly Action<SetPlace, bool>? goTo;

    /// <summary>The open folder's .editorconfig, there or not, and what opens it or makes it; null with no folder open.</summary>
    private readonly (string Path, Action Open)? editorConfig;

    /// <summary>The button that opens the folder's .editorconfig, or makes it.</summary>
    public const string OpenEditorConfigName = "OpenEditorConfig";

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

    /// <summary>The pages a search opened above what it keeps, the person's own opening back once it is cleared.</summary>
    private readonly FilterOpenings<PageRow, string> openings = new(r => r.Page, r => r.IsExpanded, (r, open) => r.IsExpanded = open);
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

    /// <summary>OK and Apply, which put the options in force: both greyed while an option holds a value Settings refuses,
    /// Apply also while nothing waits for it (<see cref="FollowAnswers"/>).</summary>
    private readonly Button ok = DialogFooter.Default();
    private readonly Button applyButton = new() { [ShownWords.ContentProperty] = SharedWords.Apply };

    /// <summary>Restore Defaults, at the page's heading: the settings of the rows the page shows back as a fresh Passenger
    /// has them, unapplied until Apply or OK as any change is; greyed, saying so, while none of them differs, and shown only on
    /// a page of settings (<see cref="RestoreDefaults"/>).</summary>
    public ShrinkingButton RestoreDefaultsButton { get; } = new(IconKeys.Rollback, SettingsWords.RestoreDefaults) { VerticalAlignment = VerticalAlignment.Center };

    /// <param name="preview">An optional temporary visual overlay, released when this dialog closes.</param>
    /// <param name="agents">The agents' setup the Agents page shows: this copy's, and the window's folder.</param>
    /// <param name="editorConfigs">What the window's folder's .editorconfig files set over the rows, followed while it is open.</param>
    /// <param name="trust">The folders the person answered for, which the Trusted Folders page shows, where the window keeps them.</param>
    /// <param name="questions">The window's first-time questions, whose answers their rows show and change; <paramref name="unityProject"/> the window's Unity project, whose package the Unity page tells of.</param>
    public SettingsDialog(AppSettings current, ActionRegistry actions, Action<AppSettings, AppSettings> apply, Mcp.AgentSetup? agents = null, SettingsPreview? preview = null,
        FolderEditorConfigs? editorConfigs = null, TrustAnswers? trust = null, FirstTimeQuestions? questions = null, Agents.AgentConnector? connector = null,
        RepositorySettings? repository = null, string? unityProject = null, (string Path, Action Open)? vimrc = null, AllowedAgentTools? allowedTools = null,
        Action<SetPlace, bool>? goTo = null, (string Path, Action Open)? editorConfig = null)
    {
        this.editorConfig = editorConfig;
        this.goTo = goTo;
        this.repository = repository;
        this.unityProject = unityProject;
        repositoryApplied = repository?.Over(current) ?? current;
        repositoryWorking = repositoryApplied;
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
        persons = current;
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
        heading = new TextBlock { Classes = { StyleClasses.PageTitle }, VerticalAlignment = VerticalAlignment.Center };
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
        RestoreDefaultsButton.Click += (_, _) => RestoreDefaults();

        Border leftPane = DialogSide.Of(search, pages, 240);
        DockPanel right = new() { Margin = new Thickness(Gaps.Page, Edge, 0, 0) };
        if (repository is { Writes: true })
        {
            Scopes.Add(SettingsScope.You, SettingsWords.ScopeYou, "settings.scope.you");
            Scopes.Add(SettingsScope.Repository, SettingsWords.ScopeRepository, "settings.scope.repository");
            Scopes.Choice = SettingsScope.You;
            Scopes.Margin = new Thickness(0, 0, Gutter, Gaps.Normal);
            Scopes.HorizontalAlignment = HorizontalAlignment.Left;
            Scopes.Chosen += (_, chosen) => Scope = chosen;
            DockPanel.SetDock(Scopes, Dock.Top);
            right.Children.Add(Scopes);
        }
        // As high as Restore Defaults whether it shows or not, so no page's rows move; its words give way before the name does.
        ShrinkingRow headingRow = new() { Spacing = Gaps.Normal, Margin = new Thickness(0, 0, Gutter, Gaps.Wide), Children = { heading, RestoreDefaultsButton } };
        headingRow.Bind(MinHeightProperty, headingRow.GetResourceObservable(TokenKeys.ControlHeight));
        ShrinkingRow.SetAtEnd(RestoreDefaultsButton, true);
        DockPanel.SetDock(headingRow, Dock.Top);
        DockPanel.SetDock(pageTop, Dock.Top);
        right.Children.Add(headingRow);
        right.Children.Add(pageTop);
        Rows = new ScrollViewer { Content = body };
        // Where a search keeps nothing, it says so in the page's place, where the eye goes for what it found.
        right.Children.Add(new Panel { Children = { Rows, nothing } });
        Content = DialogFooter.Page(new DockPanel { Children = { leftPane, right } }, DialogFooter.OkCancel(ok, () => Close(false), more: applyButton));
        TrustedFolders.Changed += (_, _) => FollowAnswers();
        FollowAnswers();
        Filter();
        FirstKeys = search;
        if (editorConfigs is not null)
        {
            editorConfigs.Changed += EditorConfigsChanged;
            Closed += (_, _) => editorConfigs.Changed -= EditorConfigsChanged;
            IdeErrors.Observe(ShowSaidOverAsync());
        }
        if (repository is not null)
        {
            repository.Changed += RepositoryChanged;
            Closed += (_, _) => repository.Changed -= RepositoryChanged;
        }
    }

    /// <summary>The settings as the options now stand, the person's own or the repository's as <see cref="Scope"/> says.</summary>
    public AppSettings Working
    {
        get => scope == SettingsScope.Repository ? repositoryWorking : persons;
        private set
        {
            if (scope == SettingsScope.Repository)
            {
                repositoryWorking = value;
            }
            else
            {
                persons = value;
            }
        }
    }

    /// <summary>The person's own settings as the options now stand.</summary>
    private AppSettings persons;

    /// <summary>The settings of the repository the window's folder is in; null with none.</summary>
    private readonly RepositorySettings? repository;

    /// <summary>The Unity project the window's folder is; null for none.</summary>
    private readonly string? unityProject;

    /// <summary>The person's settings as the dialog has them with the repository's over them, as the scope was last gone to
    /// (<see cref="FollowPersons"/>) or applied, and as "This repository"'s options now stand: what changed between them is
    /// written to the repository's file.</summary>
    private AppSettings repositoryApplied;
    private AppSettings repositoryWorking;

    /// <summary>The write of the repository's file Apply last began.</summary>
    private Task repositoryWrites = Task.CompletedTask;

    /// <summary>"This repository"'s options as they stand over the person's settings as those now are: what neither the repository's
    /// file nor its options set follows the person's.</summary>
    private void FollowPersons()
    {
        if (repository is not { } kept || !repositoryWrites.IsCompleted)
        {
            return;
        }
        Dictionary<string, System.Text.Json.Nodes.JsonNode?> pending = RepositoryPending();
        repositoryApplied = kept.Over(persons);
        repositoryWorking = RepositorySettings.With(SettingMembers.Restored(repositoryApplied, [.. repositoryCleared.Select(key => key.Split('.', 2))], persons), pending);
    }

    /// <summary>"You · This repository": whose settings the options show and change, where the window writes the
    /// repository's.</summary>
    public Segments<SettingsScope> Scopes { get; } = new();

    private SettingsScope scope = SettingsScope.You;

    /// <summary>Whose settings the options show and change: the person's, or the repository's, whose rows it may not set
    /// greyed, saying why.</summary>
    public SettingsScope Scope
    {
        get => scope;
        set
        {
            if (value == scope || (value == SettingsScope.Repository && repository is not { Writes: true }))
            {
                return;
            }
            scope = value;
            Scopes.Choice = value;
            if (value == SettingsScope.Repository)
            {
                FollowPersons();
            }
            // The rows a repository may set show the scope's values, made again; the rest stay, greyed or not.
            foreach (Option option in options.Where(o => o.Made is not null))
            {
                if (option.Property is { } property && AppSettings.ByRepository.Contains(property))
                {
                    option.Forget();
                }
            }
            templates = null;
            foreach ((Control editor, Words? tip, Words why) in personsOwn)
            {
                if (value == SettingsScope.Repository)
                {
                    ToolButtons.Grey(editor, why, tip);
                }
                else if (dependents.Any(d => d.Editor == editor))
                {
                    Follow(editor);
                }
                else
                {
                    ToolButtons.Grey(editor, null, tip);
                }
            }
            ShowPage();
        }
    }

    /// <summary>The editors of the rows a repository may not set, each with its own tip and why, greyed under "This
    /// repository".</summary>
    private readonly List<(Control Editor, Words? Tip, Words Why)> personsOwn = [];

    /// <summary>Why a repository may not set a row's setting; null for one it may.</summary>
    private static Words? NotTheRepositorys(string? property, Words? personsAlone) =>
        property is null ? personsAlone ?? Refusals.NotTheRepositorys(string.Empty, Refusals.PersonsEverywhere)
        : AppSettings.NotTheRepositorys(property, State.StateFile.Options.PropertyNamingPolicy!.ConvertName(property));

    /// <summary>What "This repository"'s options changed from the settings applied last, for its file: each changed member a
    /// repository may set, an object's entry by entry, by its path from the file's top.</summary>
    private static Dictionary<string, System.Text.Json.Nodes.JsonNode?> RepositoryChanges(AppSettings from, AppSettings to)
    {
        System.Text.Json.Nodes.JsonObject now = (System.Text.Json.Nodes.JsonObject)System.Text.Json.JsonSerializer.SerializeToNode(to, State.StateFile.Options)!;
        Dictionary<string, System.Text.Json.Nodes.JsonNode?> changed = new(StringComparer.Ordinal);
        foreach (string path in SettingMembers.Changed(from, to).Select(p => string.Join('.', p.Split('.').Take(2))).Distinct(StringComparer.Ordinal))
        {
            string[] names = path.Split('.');
            if (AppSettings.PropertyNamed(names[0]) is { } property && AppSettings.ByRepository.Contains(property))
            {
                changed[path] = (names.Length == 1 ? now[names[0]] : (now[names[0]] as System.Text.Json.Nodes.JsonObject)?[names[1]])?.DeepClone();
            }
        }
        return changed;
    }

    /// <summary>The keys Restore Defaults takes out of the repository's file once applied (a member, or an object's entry,
    /// as <see cref="RepositoryChanges"/> names them), until one is set again.</summary>
    private readonly HashSet<string> repositoryCleared = new(StringComparer.Ordinal);

    /// <summary>What "This repository"'s options set beyond the file as it is, those taken out passed over, as last followed.</summary>
    private Dictionary<string, System.Text.Json.Nodes.JsonNode?> repositoryPending = [];

    /// <summary>A setting's key in the repository's file: its member, or that object's entry.</summary>
    private static string RepositoryKey(IReadOnlyList<string> path) => string.Join('.', path.Take(2));

    /// <summary>Whether the repository's file sets a key as it will stand once applied.</summary>
    private bool RepositorySets(string key) =>
        repository is { } kept && !repositoryCleared.Contains(key) && (repositoryPending.ContainsKey(key) || kept.Sets(key));

    /// <summary>What "This repository"'s options set beyond the file as it is, but the keys taken out of it.</summary>
    private Dictionary<string, System.Text.Json.Nodes.JsonNode?> RepositoryPending() =>
        RepositoryChanges(repositoryApplied, repositoryWorking).Where(c => !repositoryCleared.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal);

    /// <summary>What the repository's file sets of a row's member as it will stand once applied, as the row says it.</summary>
    private Words? RepositorySaid(string path)
    {
        if (repository is not { } kept)
        {
            return null;
        }
        string key = RepositoryKey(path.Split('.'));
        return repositoryCleared.Contains(key) ? null
            : repositoryPending.TryGetValue(key, out System.Text.Json.Nodes.JsonNode? set) ? kept.SaysOf(path, set?.ToJsonString() ?? "null", kept.Top)
            : kept.Said(path, kept.Top);
    }

    /// <summary>Where the repository's file sets a row's member; null while what is said of it isn't in the file yet.</summary>
    private SetPlace? RepositoryPlace(string path) =>
        repository is { } kept && !repositoryPending.ContainsKey(RepositoryKey(path.Split('.'))) ? new SetPlace(kept.File, 1, path) : null;

    /// <summary>The repository's file changed: the footer, Restore Defaults and each row follow it.</summary>
    private void RepositoryChanged(object? sender, EventArgs e) => FollowAnswers();

    /// <summary>Each row says again what the repository's file sets of it, as it will stand once applied.</summary>
    private void SayRepositoryAgain()
    {
        foreach ((_, EditorConfigOver? over, string? path, SaidOver said) in saidOver)
        {
            SayOver(over, path, said);
        }
    }

    /// <summary>The chosen page's rows, scrolled under its heading: a panel of them, one under another.</summary>
    public ScrollViewer Rows { get; }

    /// <summary>The Live Templates page, made as it is first shown or asked for.</summary>
    public LiveTemplatesPane Templates =>
        templates ??= new LiveTemplatesPane(TemplateChange.Applied(Working.LiveTemplates), list => Change(s => s with { LiveTemplates = TemplateChange.Of(list) }),
            new TemplateDefaults(key => Differs([TemplatePath(key)]), key =>
            {
                Restore([TemplatePath(key)]);
                return TemplateChange.Applied(Working.LiveTemplates);
            }));

    /// <summary>A live template's kept change in settings.json, by its key.</summary>
    private static IReadOnlyList<string> TemplatePath(string key) => [MemberOf(nameof(AppSettings.LiveTemplates)), key];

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

    /// <summary>Every page's name in English, in the tree's order.</summary>
    public static IReadOnlyList<string> PageNames => [.. Tree.Select(t => t.Page)];

    /// <summary>The page of a name in English, in any case; null for none.</summary>
    public static string? PageNamed(string name) => PageNames.FirstOrDefault(page => page.Equals(name, StringComparison.OrdinalIgnoreCase));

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
    public int RowsMade => options.Count(o => o.Made is not null) + keymapRowsMade;

    /// <summary>Why the options as they stand cannot be put in force, naming the setting whose value Settings refuses;
    /// null when they can.</summary>
    public string? Refused => Declared.All.Select(s => s.Refused(applied, persons) ?? s.Refused(repositoryApplied, repositoryWorking)).FirstOrDefault(r => r is not null);

    /// <summary>Why OK and Apply are greyed while a value is refused, naming the page and row that holds it; null when none is.</summary>
    private Words? RefusedWhy =>
        Declared.All.FirstOrDefault(s => s.Refused(applied, persons) is not null || s.Refused(repositoryApplied, repositoryWorking) is not null)?.Row is { } row
            ? SettingsWords.ValueRefusedIn(PlaceOf(row.Page, row.Label))
            : null;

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
            apply(applied, persons);
            applied = persons;
            preview?.Update(applied, persons);
            ApplyTrust();
            ApplyQuestions();
            if (repository is not null)
            {
                repositoryWrites = repository.WriteAsync(RepositoryPending(), [.. repositoryCleared]);
                IdeErrors.Observe(repositoryWrites);
                repositoryApplied = repositoryWorking;
                repositoryCleared.Clear();
            }
            ApplyAllowedTools();
            FollowAnswers();
        }
    }

    /// <summary>Whether anything the options changed waits for Apply: the person's settings or the repository's as they stand
    /// against those applied last, a folder's trust, a first-time question's answer, or a tool agents were always allowed; a
    /// change made and taken back waits for nothing.</summary>
    public bool Waiting =>
        SettingMembers.Changed(applied, persons).Count > 0 || repositoryPending.Count > 0 || repositoryCleared.Any(k => repository?.Sets(k) == true)
        || TrustWaiting || QuestionsWaiting || AllowedWaiting;

    /// <summary>OK and Apply greyed while an option holds a value Settings refuses, and Apply while nothing waits for it, so it
    /// says whether anything changed since the dialog opened or last applied.</summary>
    private void FollowAnswers()
    {
        if (repository is not null)
        {
            repositoryPending = RepositoryPending();
            SayRepositoryAgain();
        }
        Words? refused = RefusedWhy;
        ToolButtons.Grey(ok, refused);
        ToolButtons.Grey(applyButton, refused ?? (Waiting ? null : SettingsWords.NothingToApply));
        foreach ((Setting setting, TextBlock line) in refusals)
        {
            SayRefusal(setting, line);
        }
        FollowDefaults();
    }

    /// <summary>The line under each declared setting's row's editor saying why Settings refuses its value, of the row last made.</summary>
    private readonly Dictionary<Setting, TextBlock> refusals = [];

    /// <summary>Why Settings refuses a setting's value as the page shows it, said under its row's editor while it does.</summary>
    private void SayRefusal(Setting setting, TextBlock line)
    {
        Words? why = setting.RefusalOf(Working);
        ShownWords.Set(line, TextBlock.TextProperty, why);
        line.IsVisible = why is not null;
    }

    /// <summary>Why Settings refuses a declared setting's value, as its row says it while it does, the row made if it is not
    /// yet; null where it refuses nothing.</summary>
    public string? RefusalSaid(Setting setting) =>
        setting.Row is { } row && options.FirstOrDefault(o => o.Page == row.Page && o.Label == row.Label.English)?.Row is not null
            && refusals.TryGetValue(setting, out TextBlock? line) && line.IsVisible ? line.Text : null;

    /// <summary>The settings the page's Restore Defaults puts back, each with how it is shown again: those of every row of the
    /// page, whatever a search shows (the Keymap page's keymap and shortcuts too), under "This repository" those alone a
    /// repository may set.</summary>
    private IEnumerable<(IReadOnlyList<IReadOnlyList<string>> Members, Action ShowAgain)> Restorable()
    {
        foreach (Option option in options.Where(o => o.Page == Page && o.Members.Count > 0
            && (scope != SettingsScope.Repository || (o.Property is { } property && AppSettings.ByRepository.Contains(property)))))
        {
            yield return (option.Members, option.ShowAgain);
        }
        if (Page == KeymapPage && scope != SettingsScope.Repository)
        {
            yield return (KeymapMembers, ShowKeymapAgain);
        }
    }

    /// <summary>Restore Defaults shown on a page of settings, greyed, saying so, while none of its settings differs from a
    /// fresh Passenger's, or under "This repository" while the repository sets none of them, a page that is one control
    /// saying it in its own words (<see cref="Option.AtDefaults"/>); under "This repository" its tip saying what it takes
    /// out of the repository's file.</summary>
    private void FollowDefaults()
    {
        (IReadOnlyList<IReadOnlyList<string>> Members, Action ShowAgain)[] here = [.. Restorable()];
        RestoreDefaultsButton.IsVisible = here.Length > 0;
        bool repository = scope == SettingsScope.Repository;
        (Words You, Words Repository)? own = options.FirstOrDefault(o => o.Page == Page && o.AtDefaults is not null)?.AtDefaults;
        ToolButtons.Grey(RestoreDefaultsButton, here.Length == 0 || Differs(here.SelectMany(r => r.Members)) ? null
            : repository ? own?.Repository ?? SettingsWords.RepositorySetsNoneHere : own?.You ?? SettingsWords.NothingToRestoreHere);
        RestoreDefaultsButton.More = repository && this.repository is { } kept ? SettingsWords.RestoreDefaultsTakesOut(kept.WayFrom(kept.Top)) : null;
    }

    /// <summary>Whether a setting at one of these paths is not as a restore leaves it: apart from a fresh Passenger's, or
    /// under "This repository" set by the repository as its file will stand once applied.</summary>
    private bool Differs(IEnumerable<IReadOnlyList<string>> paths) =>
        scope == SettingsScope.Repository ? paths.Select(RepositoryKey).Any(RepositorySets) : SettingMembers.FromDefaults(Working, paths);

    /// <summary>Restore Defaults: the settings of every row of the page back as a fresh Passenger has them, as one change,
    /// unapplied until Apply or OK, a search narrowing only what the page shows; under "This repository" taken out of the
    /// repository's file, the person's own then in force. Each row shows them again, made once or made again as the page
    /// shows it, Live Templates keeping the template chosen and the place its list is scrolled to.</summary>
    public void RestoreDefaults()
    {
        (IReadOnlyList<IReadOnlyList<string>> Members, Action ShowAgain)[] here = [.. Restorable()];
        if (here.Length == 0)
        {
            return;
        }
        (string? Chosen, Avalonia.Vector Scrolled)? listed = templates is { } shown ? (shown.Chosen?.Key, shown.Scrolled) : null;
        Restore([.. here.SelectMany(r => r.Members)]);
        // A page that is one control of its own is made again from the settings as it next shows.
        templates = null;
        postfix = null;
        foreach ((_, Action showAgain) in here)
        {
            showAgain();
        }
        ShowPage();
        if (listed is { } kept && Page == LiveTemplatesPage)
        {
            Templates.Keep(kept.Chosen, kept.Scrolled);
        }
    }

    /// <summary>The settings at these paths as a restore leaves them, as one change: as a fresh Passenger has them, or under
    /// "This repository" as the person's own, each taken out of the repository's file once applied.</summary>
    private void Restore(IReadOnlyList<IReadOnlyList<string>> paths)
    {
        if (scope == SettingsScope.Repository)
        {
            Change(s => SettingMembers.Restored(s, paths, persons));
            repositoryCleared.UnionWith(paths.Select(RepositoryKey));
            FollowAnswers();
        }
        else
        {
            Change(s => SettingMembers.Restored(s, paths));
        }
    }

    /// <summary>Changes one setting, as its option does, OK and Apply greyed while a value it holds is refused, Apply while
    /// nothing waits.</summary>
    public void Change(Func<AppSettings, AppSettings> change)
    {
        AppSettings before = Working;
        Working = change(Working);
        // A key the repository's file was to lose, set again, stays in it.
        if (scope == SettingsScope.Repository && repositoryCleared.Count > 0)
        {
            repositoryCleared.ExceptWith(RepositoryChanges(before, Working).Keys);
        }
        FollowAnswers();
        preview?.Update(applied, persons);
        foreach (Control editor in dependents.Select(d => d.Editor).Distinct())
        {
            Follow(editor);
        }
    }

    private void Filter()
    {
        WordSearch asked = new(Query, SettingsWords.LittleWords.Shown, SettingsWords.LittleWords.English);
        Func<Option, bool> byShortcut = ShortcutFiltered();
        foreach (Option option in options)
        {
            option.Kept = asked.Finds(option.Found()) && byShortcut(option);
        }
        string? was = Page;
        searching = asked.Words.Count > 0 || shortcutFilter is not null;
        bool keymapsOwn = shortcutFilter is not null || FindsKeymapChoice(asked.Words);
        closest = searching && !keymapsOwn && !options.Any(o => o.Kept) && KeepsClosest(asked);
        kept = !searching ? [.. EveryPage] : [.. EveryPage.Where(p => options.Any(o => o.Page == p && o.Kept) || (p == KeymapPage && keymapsOwn))];
        // A search opens the pages above what it keeps, the person's own opening coming back once it is cleared.
        if (searching)
        {
            openings.Filter(rowOf.Values, kept.SelectMany(p => PathOf(p).SkipLast(1)).Select(above => rowOf[above]));
        }
        else
        {
            openings.Clear(rowOf.Values);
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

    /// <summary>Keeps the settings that come nearest to a search nothing holds every word of, the keymap's actions and the
    /// templates left out; whether there are any.</summary>
    private bool KeepsClosest(WordSearch asked)
    {
        (Option Option, int Near)[] near = [.. options.Where(o => o.IsSetting).Select(o => (o, asked.Near(o.Found()))).Where(o => o.Item2 > 0)];
        int most = near.Select(o => o.Near).DefaultIfEmpty().Max();
        foreach ((Option option, int held) in near)
        {
            option.Kept = held == most;
        }
        return near.Length > 0;
    }

    /// <summary>Whether what a search keeps are the settings nearest to it, as none held every word.</summary>
    private bool closest;

    /// <summary>Says over what the page shows that it comes closest to the search, which found nothing whole.</summary>
    private readonly TextBlock closestSaid = MutedText.Wrapped(SettingsWords.Closest);

    private void ShowPage()
    {
        FollowDefaults();
        body.Children.Clear();
        ShownWords.Set(heading, TextBlock.TextProperty, Page is { } shown ? NameOf(shown) : null);
        pageTop.Child = Page == KeymapPage ? keymapHeader : null;
        SaySearch();
        // Only the rows the search keeps, each made as it is first shown, a list's items (the keymap's actions) under its titles after the options.
        Option[] keeps = [.. options.Where(o => o.Page == Page && o.Kept)];
        body.Children.AddRange(keeps.Where(o => o.Action is null).Select(o => o.Row));
        if (ListActions([.. keeps.Select(o => o.Action).OfType<string>()]))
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
        if (closest && body.Children.Count > 0)
        {
            body.Children.Insert(0, closestSaid);
            Announcer.Of(this)?.TellOnceStood(() => closest ? SettingsWords.Closest : null, closestSaid);
        }
    }

    /// <summary>Whether the search found nothing whole, and the page says it shows what comes closest.</summary>
    public bool ShowsClosest => closest && closestSaid.IsEffectivelyVisible;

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
            [Declared.Look] = () => Add(Declared.Look, ThemePicker, ThemePicker.Refill),
            [Declared.ColourScheme] = () =>
            {
                Add(Declared.ColourScheme, SchemePicker, SchemePicker.Refill);
                AddThemeSources();
            },
            [Declared.MainMenuLook] = () =>
            {
                AddMergedTitleBar();
                if (!OperatingSystem.IsMacOS())
                {
                    Add(Declared.MainMenuLook);
                }
            },
            [Declared.OpenProjectIn] = AddOpenProjectIn,
            [Declared.GetPreviewReleases] = () =>
            {
                Add(Declared.GetPreviewReleases);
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
            [Declared.ShowWhitespaces] = () =>
            {
                Add(Declared.ShowWhitespaces);
                AddIndentation();
            },
            [Declared.IdleSeconds] = AddSaveWhenIdle,
            [Declared.ShowBuildResults] = () =>
            {
                AddBuildWindow();
                Add(Declared.ShowBuildResults);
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
            [Declared.UnityEditor] = () =>
            {
                Add(Declared.UnityEditor);
                AddUnityPackage();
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
            [SettingsWords.PostfixWords, .. Languages.CSharp.PostfixTemplates.All.SelectMany(t => (Words[])[Words.Verbatim(t.Name), t.Description, Words.Verbatim(t.Example)])],
            nameof(AppSettings.PostfixTemplates), also: [nameof(AppSettings.PostfixCompletion), nameof(AppSettings.PostfixInCompletion)]);
        // Restore Defaults puts back the templates Passenger carries, the person's own added kept.
        AddPage(LiveTemplatesPage, () => Templates,
            [SettingsWords.LiveTemplatesWords, .. CSharp.LiveTemplates.BuiltIn.SelectMany(t => (Words[])[Words.Verbatim(t.Abbreviation), t.Described])],
            nameof(AppSettings.LiveTemplates), members: [.. CSharp.LiveTemplates.BuiltIn.Select(t => TemplatePath(t.Key))],
            atDefaults: (SettingsWords.TemplatesAsCarried, SettingsWords.RepositoryTemplatesAsCarried));
    }

    /// <summary>Whether the main menu merges with the window's title, where the system's title bars let it: greyed, saying
    /// why, on a desktop whose title bars Passenger can't draw.</summary>
    private void AddMergedTitleBar()
    {
        if (TitleBars.Offered)
        {
            Add(LayoutPage, SettingsWords.MergeMainMenuWithWindowTitleLabel, () =>
            {
                CheckBox merge = Check(Working.MergeMainMenuWithWindowTitle, v => Change(s => s with { MergeMainMenuWithWindowTitle = v }));
                merge.IsEnabled = TitleBars.NotOnThisDesktop is null;
                return merge;
            }, SettingsWords.MergeMainMenuWithWindowTitleWords, TitleBars.NotOnThisDesktop ?? TitleBars.OwnFrame, property: nameof(AppSettings.MergeMainMenuWithWindowTitle));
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
    }, SettingsWords.OpenProjectInWords, property: nameof(AppSettings.OpenProjectIn));

    /// <summary>The Discord page: whether the folder shows in Discord, what it shows, and whether it says so while idle, each
    /// greyed, saying why, while what it follows is off.</summary>
    private void AddDiscord()
    {
        SettingWhen shown = new(s => s.ShowInDiscord, SettingsWords.ShowInDiscordOff);
        Add(DiscordPage, SettingsWords.ShowInDiscordLabel, () => Check(Working.ShowInDiscord, v => Change(s => s with { ShowInDiscord = v })),
            SettingsWords.ShowInDiscordWords(SettingsWords.DiscordWords), SettingsWords.ShowInDiscordNote, property: nameof(AppSettings.ShowInDiscord));
        Add(DiscordPage, SettingsWords.DiscordShowsLabel, () => Following(SettingsWords.DiscordShowsLabel, Declared.DiscordShows.Box(Working, Change), shown),
            SettingsWords.DiscordShowsWords(SettingsWords.DiscordWords), SettingsWords.DiscordShowsNote, property: nameof(AppSettings.DiscordShows));
        Add(DiscordPage, SettingsWords.DiscordIdleLabel, () =>
        {
            NumericUpDown idleMinutes = Following(SettingsWords.DiscordIdleLabel, Declared.DiscordIdleMinutes.Box(Working, Change), shown,
                new SettingWhen(s => s.DiscordIdle, SettingsWords.DiscordIdleOff));
            CheckBox whenIdle = Following(SettingsWords.DiscordIdleLabel, Check(Working.DiscordIdle, v => Change(s => s with { DiscordIdle = v })), shown);
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { whenIdle, NumberSetting.WithUnit(idleMinutes, SettingsWords.UnitMinutes) } };
        }, SettingsWords.DiscordIdleWords(SettingsWords.DiscordWords), property: nameof(AppSettings.DiscordIdle), also: [nameof(AppSettings.DiscordIdleMinutes)]);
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
        }, SettingsWords.VimrcWords, SettingsWords.VimrcNote(PathNames.Shown(file.Path, null)),
            personsAlone: Refusals.NotTheRepositorys(SettingsWords.VimrcLabel, Refusals.PersonsHands));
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
    }, SettingsWords.SoftWrapFilesWords, property: nameof(AppSettings.SoftWrapFiles), also: [nameof(AppSettings.SoftWrap)]);

    /// <summary>Where indentation and the spaces at lines' ends are decided, which no setting does: a person looking for one
    /// is told of the .editorconfig, with what the folder's set, and a button that opens the folder's or makes it.</summary>
    private void AddIndentation() => Add(EditorPage, SettingsWords.IndentationLabel, () =>
    {
        bool there = editorConfig is { } file && File.Exists(file.Path);
        Button open = new() { Name = OpenEditorConfigName, [ShownWords.ContentProperty] = there ? ActionTitles.OpenRepositoryFile(EditorConfig.FileName) : SettingsWords.MakeFile(EditorConfig.FileName) };
        ToolButtons.Grey(open, editorConfig is null ? Refusals.NoFolder : null, null);
        open.Click += (_, _) =>
        {
            // As a line under a row goes to its file: the dialog closed first, or kept open while a change waits.
            if (!Waiting)
            {
                Close(false);
            }
            editorConfig?.Open();
        };
        return open;
    }, SettingsWords.IndentationWords, SettingsWords.IndentationNote, over: Declared.Indentation, everyones: true);

    /// <summary>Whether files save once the person is idle, and after how many seconds, greyed, saying why, while it is off.</summary>
    private void AddSaveWhenIdle() => Add(SavingPage, SettingsWords.SaveWhenIdleLabel, () =>
    {
        NumericUpDown seconds = Following(SettingsWords.SaveWhenIdleLabel, Declared.IdleSeconds.Box(Working, Change), new SettingWhen(s => s.SaveWhenIdle, SettingsWords.SaveWhenIdleOff));
        CheckBox idle = Check(Working.SaveWhenIdle, v => Change(s => s with { SaveWhenIdle = v }));
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { idle, NumberSetting.WithUnit(seconds, SettingsWords.UnitSeconds) } };
    }, SettingsWords.SaveWhenIdleWords, property: nameof(AppSettings.SaveWhenIdle), also: [nameof(AppSettings.IdleSeconds)]);

    /// <summary>Whether the Build window opens on a build, and on one another action asks for, greyed, saying why, while the
    /// first is off.</summary>
    private void AddBuildWindow()
    {
        Add(BuildPage, SettingsWords.OpenBuildWindowOnBuildLabel, () => Check(Working.OpenBuildWindowOnBuild, v => Change(s => s with { OpenBuildWindowOnBuild = v })),
            SettingsWords.OpenBuildWindowOnBuildWords, property: nameof(AppSettings.OpenBuildWindowOnBuild));
        Add(BuildPage, SettingsWords.OpenBuildWindowOnImplicitBuildLabel, () => Following(SettingsWords.OpenBuildWindowOnImplicitBuildLabel,
                Check(Working.OpenBuildWindowOnImplicitBuild, v => Change(s => s with { OpenBuildWindowOnImplicitBuild = v })),
                new SettingWhen(s => s.OpenBuildWindowOnBuild, SettingsWords.BuildWindowOnBuildOff)),
            SettingsWords.OpenBuildWindowOnImplicitBuildWords, property: nameof(AppSettings.OpenBuildWindowOnImplicitBuild));
    }

    /// <summary>Passenger's package for the Unity editor: the action that installs or updates it in the window's Unity project,
    /// offered as its link while there is something to install, and under it the version Passenger carries and the project's
    /// state, read off the window's thread as the page is first shown and again once the link's install has ended
    /// (<see cref="global::Passenger.Workspace.UnityPackage.Plan"/>).</summary>
    private void AddUnityPackage()
    {
        IReadOnlyList<(string Name, string Text)> carried = Unity.UnityPackageFiles.Carried;
        string ours = carried.Where(c => c.Name == global::Passenger.Workspace.UnityPackage.Manifest).Select(c => global::Passenger.Workspace.UnityPackage.VersionIn(c.Text)).FirstOrDefault() ?? "?";
        Add(UnityPage, SettingsWords.UnityPackageLabel, () =>
        {
            Words title = actions[AppActions.UnityPackage]?.TitleWhere(actions.Context()) ?? ActionTitles.UnityPackage;
            // Named by its action, as every link asking for one is, so a test, a screen reader or a screenshot finds it.
            Button install = new() { Name = AppActions.UnityPackage, Classes = { StyleClasses.Link }, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };
            ActionTips.SetWords(install, AppActions.UnityPackage, keys => ActionTips.Named(title, keys));
            install.Click += (_, _) =>
            {
                actions.Run(AppActions.UnityPackage);
                IdeErrors.Observe(SayAgainAsync(install));
            };
            IdeErrors.Observe(SayAsync(install));
            return install;
        }, SettingsWords.UnityPackageWords, SettingsWords.UnityPackageNoProject(version: ours));

        async Task SayAgainAsync(Button install)
        {
            if (actions.Work.Of(AppActions.UnityPackage) is { } working)
            {
                await working.Ended;
            }
            await SayAsync(install);
        }

        async Task SayAsync(Button install)
        {
            global::Passenger.Workspace.UnityPackageInstall? plan = unityProject is not { } project ? null : await BackgroundWork.Run(() =>
                global::Passenger.Workspace.UnityPackage.Plan(project, carried, path => File.Exists(path) ? global::Passenger.Text.FileText.Load(path)?.Text ?? string.Empty : null));
            string named = Path.GetFileName(unityProject ?? string.Empty);
            install.IsVisible = plan is { Newer: null, Done: false };
            if (install.Parent is OptionRow { Note: { } note })
            {
                ShownWords.Set(note, TextBlock.TextProperty, plan is null ? SettingsWords.UnityPackageNoProject(version: ours)
                    : plan.Newer is { } newer ? SettingsWords.UnityPackageNewer(project: named, newer: newer, version: ours)
                    : plan.Done ? SettingsWords.UnityPackageInstalled(project: named, version: ours)
                    : plan.Updated ? SettingsWords.UnityPackageOlder(project: named, version: ours)
                    : SettingsWords.UnityPackageMissing(project: named, version: ours));
            }
        }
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
    }, SettingsWords.NodeInterpreterWords, SettingsWords.NodeInterpreterNote, property: nameof(AppSettings.NodeInterpreter));

    /// <summary>A declared setting's own row, on its page, its editor made from the declaration as the page is first shown.</summary>
    private void Add(Setting setting) => Add(setting, () => setting.Editor(Working, Change));

    /// <summary>A declared setting's own row, its editor made once by the dialog round what only the dialog knows, which
    /// shows the settings again through <paramref name="again"/>.</summary>
    private void Add(Setting setting, Control editor, Action again) => Add(setting, () => editor, again);

    /// <summary>A declared setting's own row, its editor made as its page is first shown.</summary>
    private void Add(Setting setting, Func<Control> editor, Action? again = null)
    {
        SettingRow row = setting.Row ?? throw new ArgumentException("A setting with no row of its own goes in a row the dialog builds", nameof(setting));
        Add(row.Page, row.Label, () =>
        {
            Control made = editor();
            return row.When is { } when ? Following(row.Label, made, when) : made;
        }, row.Searched, row.NoteShown, over: row.Over, property: AppSettings.PropertyNamed(setting.Member), path: setting.MemberPath, again: again, refuses: setting);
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

    /// <summary>Why a row is greyed as the settings stand: a setting the repository may not set under "This repository", or
    /// one another setting leaves no effect; null where it takes effect.</summary>
    public Words? WhyGreyed(string label) =>
        !Made(label) ? null
        : scope == SettingsScope.Repository && options.First(o => o.Label == label).Made is OptionRow { Editor: var editor }
            && personsOwn.FirstOrDefault(p => p.Editor == editor) is { Why: { } why } ? why
        : dependents.FirstOrDefault(d => d.Label == label && !d.When.Holds(Working) && !d.Editor.IsEnabled) is { When: { } when } ? when.Why : null;

    /// <summary>Makes the row of a label, if not made yet, as its page shows it; whether there is one.</summary>
    private bool Made(string label) => options.FirstOrDefault(o => o.Label == label) is { } option && option.Row is not null;

    /// <summary>What the folder's .editorconfig files set over the rows, followed while the dialog is open.</summary>
    private readonly FolderEditorConfigs? editorConfigs;

    /// <summary>Each row the folder's .editorconfig files or its repository's settings may set, by its label, with the keys
    /// and the settings.json member saying over it and what says so under it.</summary>
    private readonly List<(string Label, EditorConfigOver? Over, string? Path, SaidOver Said)> saidOver = [];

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
        foreach ((_, EditorConfigOver? over, string? path, SaidOver said) in saidOver)
        {
            SayOver(over, path, said);
        }
    }

    /// <summary>What the .editorconfig files and the repository's settings set over a row, as last read, said under it.</summary>
    private void SayOver(EditorConfigOver? over, string? path, SaidOver said) =>
        said.Lines = [.. over is not null && saidRead is { } read ? read.Shortly(over) : [],
            .. path is not null && RepositorySaid(path) is { } set ? [new SaidLine(set, RepositoryPlace(path))] : Array.Empty<SaidLine>()];

    /// <summary>Goes to the place that sets a row's value: the dialog closed first, or kept open over it where a change waits
    /// for Apply, so none is lost.</summary>
    private void GoTo(SetPlace place)
    {
        bool leaves = !Waiting;
        if (leaves)
        {
            Close(false);
        }
        goTo!(place, leaves);
    }

    /// <summary>A page that is one control of its own (the live templates' list and editor), the whole of its width, made
    /// as it is first shown, found by a search for any of its words.</summary>
    private void AddPage(string page, Func<Control> content, IReadOnlyList<Words> keywords, string property, IReadOnlyList<string>? also = null,
        IReadOnlyList<IReadOnlyList<string>>? members = null, (Words You, Words Repository)? atDefaults = null) =>
        options.Add(new Option(page, NameOf(page), () => Owned(content(), NotTheRepositorys(property, null)), keywords)
        {
            Lists = true, Property = property, Members = members ?? [.. ((string[])[property, .. also ?? []]).Select(p => SettingMembers.PathOf(MemberOf(p)))],
            AtDefaults = atDefaults,
        });

    /// <summary>An option's editor, greyed under "This repository", saying why, where a repository may not set its setting
    /// (<paramref name="notTheRepositorys"/>), and again as the choice changes.</summary>
    private T Owned<T>(T editor, Words? notTheRepositorys)
        where T : Control
    {
        if (repository is { Writes: true } && notTheRepositorys is not null)
        {
            ToolTip.SetShowOnDisabled(editor, true);
            Words? tip = ShownWords.Of(editor, ToolTip.TipProperty);
            personsOwn.Add((editor, tip, notTheRepositorys));
            if (scope == SettingsScope.Repository)
            {
                ToolButtons.Grey(editor, notTheRepositorys, tip);
            }
        }
        return editor;
    }

    /// <summary>An option's row (<see cref="Add(string, Words, Func{Control}, Words, Words?, EditorConfigOver?, string?, string?, Words?, Action?, IReadOnlyList{string}?, bool)"/>)
    /// of an editor already made, which shows its setting again through <paramref name="again"/>, or, given none, is no row
    /// Restore Defaults puts back (one whose setting another row of the page shows).</summary>
    private Option Add(string page, Words label, Control editor, Words keywords, Words? note = null, EditorConfigOver? over = null, string? property = null,
        Words? personsAlone = null, Action? again = null) =>
        Add(page, label, () => editor, keywords, note, over, property, personsAlone: personsAlone, again: again, restores: again is not null);

    /// <summary>An option's row: its label, what edits it, and a note under the editor when it needs saying what it
    /// does; one the folder's .editorconfig files may set the keys it is said over by. Found by a search from its words
    /// alone, its label's in either language, it is made as its page is first shown, and made again where Restore Defaults
    /// puts its setting back, with <paramref name="also"/> (other settings it changes), unless it shows it
    /// <paramref name="again"/> in place.</summary>
    private Option Add(string page, Words label, Func<Control> editor, Words keywords, Words? note = null, EditorConfigOver? over = null, string? property = null,
        string? path = null, Words? personsAlone = null, Action? again = null, IReadOnlyList<string>? also = null, bool restores = true, Setting? refuses = null, bool everyones = false)
    {
        // A row an .editorconfig says over is found by the keys that do, as a person reads them in the file.
        string keys = over is null ? string.Empty : $" editorconfig {string.Join(' ', over.Keys.Concat(over.Aliases))}";
        Words? notTheRepositorys = everyones ? null : NotTheRepositorys(property, personsAlone);
        string? member = path ?? (property is null ? null : MemberOf(property));
        string? said = notTheRepositorys is null ? member : null;
        IReadOnlyList<string> restored = !restores || member is null ? [] : [member, .. (also ?? []).Select(MemberOf)];
        Option option = new(page, label, () => Row(label, editor(), note, over, said, notTheRepositorys, refuses), [keywords], keys: keys)
        {
            Property = property, Members = [.. restored.Select(SettingMembers.PathOf)], Again = again,
        };
        options.Add(option);
        return option;
    }

    /// <summary>A setting's member in settings.json, by its property.</summary>
    private static string MemberOf(string property) => State.StateFile.Options.PropertyNamingPolicy!.ConvertName(property);

    /// <summary>An action of the Keymap page's list, found by a search from its title and words as an option is.</summary>
    private Option AddListed(Words label, Words keywords, string action)
    {
        Option option = new(KeymapPage, label, null, [keywords], action);
        options.Add(option);
        return option;
    }

    /// <summary>An option's row as its page first shows it: its label, its editor, why Settings refuses the value of the
    /// setting it <paramref name="refuses"/> for while it does, its note, and what the folder's .editorconfig files and its
    /// repository's settings (at <paramref name="path"/>) set over it, as last read; greyed under "This repository", saying
    /// why, where a repository may not set it (<paramref name="notTheRepositorys"/>).</summary>
    private OptionRow Row(Words label, Control editor, Words? note, EditorConfigOver? over, string? path, Words? notTheRepositorys, Setting? refuses = null)
    {
        TextBlock name = new WrappingWords
        {
            [ShownWords.TextProperty] = label,
            Padding = new Thickness(0, 0, Gaps.Group, 0),
        };
        FormRows.Label(editor, name);
        TextBlock? said = note is null ? null
            : new WrappingWords { [ShownWords.TextProperty] = note, HorizontalAlignment = HorizontalAlignment.Left, Classes = { StyleClasses.Muted } };
        SaidOver? setOver = null;
        if (over is not null || (path is not null && repository is not null))
        {
            setOver = new SaidOver(goTo is null ? null : GoTo);
            saidOver.Add((label.English, over, path, setOver));
            SayOver(over, path, setOver);
        }
        TextBlock? refusal = null;
        if (refuses is not null)
        {
            refusal = new WrappingWords { HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false, Classes = { StyleClasses.Error } };
            refusals[refuses] = refusal;
            SayRefusal(refuses, refusal);
        }
        return new OptionRow(name, Owned(editor, notTheRepositorys), said, setOver, refusal);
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
    private sealed class Option(string page, Words label, Func<Control>? make, IReadOnlyList<Words> words, string? action = null, string keys = "")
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

        /// <summary>The setting its row changes, by its property; null for a row of no one setting.</summary>
        public string? Property { get; init; }

        /// <summary>The settings.json members its row changes, each by its path, which its page's Restore Defaults puts back;
        /// none for a row of no setting, or one whose setting another row of the page shows.</summary>
        public IReadOnlyList<IReadOnlyList<string>> Members { get; init; } = [];

        /// <summary>Why a page that is one control has nothing for Restore Defaults to put back, in its own words, for the
        /// person's settings and under "This repository"; null for the words every page says.</summary>
        public (Words You, Words Repository)? AtDefaults { get; init; }

        /// <summary>How a row made once (an editor the dialog keeps) shows the settings again; null for one made again.</summary>
        public Action? Again { get; init; }

        /// <summary>The row, once made; an action's is its list's.</summary>
        public Control? Made { get; private set; }

        public Control Row => Made ??= make?.Invoke() ?? throw new InvalidOperationException(Label);

        /// <summary>Its row made again as its page next shows it, from the settings as they stand then.</summary>
        public void Forget() => Made = null;

        /// <summary>Its row showing the settings as they now stand: in place where it is made once, else made again.</summary>
        public void ShowAgain()
        {
            if (Again is { } again)
            {
                again();
            }
            else
            {
                Forget();
            }
        }
    }
}

/// <summary>Whose settings Settings shows and changes, in the order its choice lists them.</summary>
public enum SettingsScope
{
    You,
    Repository,
}
