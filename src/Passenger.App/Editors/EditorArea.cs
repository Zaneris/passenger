using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Docking;
using Passenger.App.State;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.App.Editors;

/// <summary>The edits an engine's editor holds of a file that it hasn't saved: what it holds, in words, and why an agent's write of
/// the file is refused, as only the person may choose to write over them.</summary>
public sealed record HeldEdits(Passenger.Workspace.GameEngine Engine, Words Said, Words ToAgent);

/// <summary>The editors: one group of tabs, or several split right and down, one of them active (the one the person
/// works in, whose editor <see cref="CodeEditor"/> is). A tab dragged onto a group's edge splits it there, onto its
/// middle or its tab strip moves into it, and out of the editors into a window of its own (<see cref="EditorWindow"/>),
/// whose groups are the area's too; a group whose last tab closes goes, and its neighbour takes its room. A file shows
/// in as many groups as it is open in, in any window, over one text.</summary>
public sealed partial class EditorArea : UserControl
{
    private readonly ObservableCollection<OpenDocument> documents = [];
    private readonly ContentControl emptyState = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly StackPanel folderHint;
    private readonly TextBlock emptyTitle;
    private readonly EmptyState emptyHint;
    private readonly List<Action<CodeEditor>> editorHooks = [];
    private readonly Dictionary<OpenDocument, int> held = [];
    // Open files the person let a write go over what another program holds of them, each until its next save.
    private readonly HashSet<string> writtenOver = new(PathNames.Comparer);

    /// <summary>The main window's editors, then each editor window's in the order they opened.</summary>
    private readonly List<EditorFrame> frames = [];
    private readonly EditorFrame main;
    private EditorGroup activeGroup;

    public EditorArea()
    {
        Commands = new CommandHistory(this);
        activeGroup = NewGroup();
        activeGroup.IsCurrent = true;
        // In a narrow editor the title ends in an ellipsis and the hint, just under it, wraps as empty places' words do.
        emptyTitle = new TextBlock
        {
            Classes = { StyleClasses.HeroTitle },
            [ShownWords.TextProperty] = Words.Verbatim("Passenger"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(Gaps.Group, 0),
        };
        emptyTitle.Bind(TextBlock.ForegroundProperty, emptyTitle.GetResourceObservable(TokenKeys.Text));
        emptyHint = new EmptyState(EditorWords.OpenToStart);
        emptyHint.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        folderHint = new StackPanel { Spacing = Gaps.Normal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { emptyTitle, emptyHint } };
        ShowEmpty(folderHint);
        main = NewFrame(new EditorFrame.Leaf(activeGroup), activeGroup, emptyState);
        Content = main.Surface;
        Rebuild(main);
        Opened += (_, document) => OpenedMeanwhile(document);
        AttachedToVisualTree += (_, _) => FollowHost();
    }

    public event EventHandler? ActiveChanged;

    /// <summary>Whether every tab is closing (<see cref="CloseAll"/>), so a tab coming to the front meanwhile is no choice
    /// of the person's.</summary>
    public bool ClosingAll { get; private set; }

    /// <summary>A tab's menu opening, for the window to fill with its tab actions, run on that tab.</summary>
    public event EventHandler<TabMenu>? TabMenuOpening;

    /// <summary>A tab double-clicked: the editors to have the whole frame, or to give it back.</summary>
    public event EventHandler? MaximizeRequested;

    /// <summary>A tab's × was clicked with Alt held: Close Other Tabs is to run on it.</summary>
    public event EventHandler<(EditorGroup Group, OpenDocument File)>? CloseOthersRequested;

    /// <summary>A file opened in a tab, before it is shown; and one closed, its last tab gone and nothing holding it.</summary>
    public event EventHandler<OpenDocument>? Opened;

    public event EventHandler<OpenDocument>? Closed;

    /// <summary>A file's last tab was closed by hand, not with its folder nor as its file went from the disk.</summary>
    internal event EventHandler<OpenDocument>? TabClosed;

    /// <summary>A file's last tab closed while something else holds it open (<see cref="Hold"/>, a save still landing).</summary>
    public event EventHandler<OpenDocument>? TabsGone;

    public event EventHandler? CaretMoved;

    /// <summary>A file that could not be written, and why: it stays open with its edits.</summary>
    public event EventHandler<Words>? SaveFailed;

    /// <summary>An image or font whose first decode, off the UI thread, failed, and why: its tabs have closed, as a file
    /// <see cref="Open"/> could not read never opens.</summary>
    public event EventHandler<Words>? OpenFailed;

    /// <summary>An action its empty area's link asks the window for (Go to File).</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Raised with why a change asked of a view in a group's place (a table's cell written) was not made.</summary>
    public event EventHandler<Words>? Refused;

    /// <summary>Says why a change asked of a group's view was not made.</summary>
    internal void Refuse(Words why) => Refused?.Invoke(this, why);

    /// <summary>A file not written because something else changed it on disk since it was last loaded or saved: which
    /// to keep is the person's question (File Cache Conflict), never settled by writing over the disk's.</summary>
    public event EventHandler<OpenDocument>? SaveConflicted;

    /// <summary>A file or folder moved through <see cref="MoveFile"/>, with the open files that went with it.</summary>
    public event EventHandler<FileMove>? Moved;

    /// <summary>A folder another program moved, which open files followed (<see cref="FollowMove"/>).</summary>
    public event EventHandler<FileMove>? Followed;

    /// <summary>A link clicked in a rendered page (release notes), for the window to open the one way the IDE opens a browser.</summary>
    public event EventHandler<Uri>? BrowseRequested;

    internal void Browse(Uri address) => BrowseRequested?.Invoke(this, address);

    /// <summary>Whether Ctrl+wheel (Cmd+wheel on macOS) and a pinch over rendered Markdown (What's New, a Markdown file's
    /// preview) change its words' size, as they change the code's (Settings' wheel zoom).</summary>
    public bool ZoomsMarkdown { get; set; }

    /// <summary>Ctrl+wheel or a pinch over rendered Markdown while <see cref="ZoomsMarkdown"/>: by how many points the window
    /// makes its words bigger (or, below zero, smaller).</summary>
    public event EventHandler<int>? MarkdownZoomRequested;

    /// <summary>A view of rendered Markdown, its words sized by the wheel's zoom as the editor's code is (<see cref="WheelZoom"/>).</summary>
    internal T Zooming<T>(T view) where T : Avalonia.Input.InputElement
    {
        WheelZoom.Over(view, () => ZoomsMarkdown, points => MarkdownZoomRequested?.Invoke(this, points));
        return view;
    }

    /// <summary>The window's Godot project pages, each over its project.godot's editor; null in a window with none.</summary>
    public Godot.GodotProjectPages? GodotPages { get; set; }

    /// <summary>A link to a file clicked in a Markdown file's preview, for the window to open it in the editor.</summary>
    public event EventHandler<ToolWindows.ProgramFileLink>? FileLinkClicked;

    internal void OpenLinked(string path, ToolWindows.LinkedLines? lines = null) => FileLinkClicked?.Invoke(this, new ToolWindows.ProgramFileLink(path, lines));

    /// <summary>The merge of a file in conflict asked for by the banner over it, for the window to open its merge window.</summary>
    public event EventHandler<OpenDocument>? MergeRequested;

    internal void MergeAsked(OpenDocument document) => MergeRequested?.Invoke(this, document);

    /// <summary>What the person chose of a text never saved in the banner over its file, for the window to do.</summary>
    public event EventHandler<(OpenDocument Document, UnsavedAnswer Answer)>? UnsavedAnswered;

    internal void AnswerUnsaved(OpenDocument document, UnsavedAnswer answer) => UnsavedAnswered?.Invoke(this, (document, answer));

    /// <summary>The open folder, null for none: whose files alone a Markdown preview draws the images of, and from which a
    /// file's path is named (<see cref="LinePlaces"/>).</summary>
    public Func<string?> Root { get; set; } = () => null;

    /// <summary>What .gitignore leaves out below a folder, which an HTML preview's page is never served: files and
    /// folders whole, none where the folder is in no repository.</summary>
    public Func<string, Task<IReadOnlyList<string>>> LeftOutUnder { get; set; } = _ => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>What a C# file is parsed with in process, open or not: its project's preprocessor symbols
    /// (<see cref="CSharp.CompilationSymbols"/>), as the window knows its projects. Asked on the UI thread.</summary>
    public Func<string, CSharpParseOptions> ParseOptions { get; set; } = _ => CSharpParsing.Default;

    private EditorTabsPlace tabsPlace;

    /// <summary>Where every group's tabs stand, in every editor window.</summary>
    public EditorTabsPlace TabsPlace
    {
        get => tabsPlace;
        set
        {
            tabsPlace = value;
            foreach (EditorGroup group in AllGroups)
            {
                group.TabsPlace = value;
            }
        }
    }

    /// <summary>Each kind's layout, as its files open until another is chosen.</summary>
    private readonly Dictionary<PaneKind, PaneLayout> layouts = Enum.GetValues<PaneKind>().ToDictionary(kind => kind, new PreviewsState().Of);

    /// <summary>The files opened to be read (<see cref="OpenToRead"/>), shown in their preview alone whatever their kind's layout.</summary>
    private readonly HashSet<OpenDocument> toRead = [];

    /// <summary>Another layout was set for a kind of file (<see cref="SetLayout"/>), and whether it is one to keep.</summary>
    internal event EventHandler<(PaneKind Kind, bool Keep)>? LayoutChanged;

    /// <summary>What a file of a kind shows, its editor, its pane or both, and how both stand, in every group showing one.</summary>
    public PaneLayout LayoutOf(PaneKind kind) => layouts[kind];

    /// <summary>Whether a file is open to be read (<see cref="OpenToRead"/>).</summary>
    internal bool IsToRead(OpenDocument document) => toRead.Contains(document);

    /// <summary>What one file of a kind shows: its kind's layout, or its preview alone while it is open to be read.</summary>
    public PaneLayout LayoutOf(OpenDocument document, PaneKind kind) =>
        toRead.Contains(document) ? layouts[kind] with { View = PaneView.Preview } : layouts[kind];

    /// <summary>Sets what every file of a kind shows; <paramref name="keep"/> false for a layout the person did not choose,
    /// which the next window does not open on.</summary>
    public void SetLayout(PaneKind kind, PaneLayout layout, bool keep = true)
    {
        bool read = toRead.RemoveWhere(d => KindOf(d) == kind) > 0;
        bool changed = layouts[kind] != layout;
        if (!changed && !read)
        {
            return;
        }
        layouts[kind] = layout;
        foreach (EditorGroup group in AllGroups)
        {
            group.FollowSidePreview();
        }
        if (changed)
        {
            LayoutChanged?.Invoke(this, (kind, keep));
        }
    }

    /// <summary>The kind of pane a file has beside its editor: a form's design, a Markdown file's preview, an SVG's picture, an
    /// HTML file's page, the preview of a XAML file the window's previewer draws; null for a file with none.</summary>
    public PaneKind? KindOf(OpenDocument document) => Designs(document) ? PaneKind.Form
        : document.Language == Languages.Language.Markdown ? PaneKind.Markdown
        : IsSvg(document) ? PaneKind.Svg
        : document.Language == Languages.Language.Html ? PaneKind.Html
        : HasXamlPreview(document) ? PaneKind.Xaml
        : null;

    /// <summary>Where an open file's outline comes from for the navigation bar over its editors, null for a file with none.
    /// Asked on the UI thread.</summary>
    public Func<OpenDocument, Navigation.FileOutline?> NavigationOutlineOf { get; set; } = _ => null;

    private bool showsNavigationBar = true;

    /// <summary>Whether each group shows the navigation bar over its editor while its file has an outline.</summary>
    public bool ShowsNavigationBar
    {
        get => showsNavigationBar;
        set
        {
            if (value == showsNavigationBar)
            {
                return;
            }
            showsNavigationBar = value;
            OutlinesMayHaveCome();
            NavigationBarChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The navigation bars were turned on or off (<see cref="ShowsNavigationBar"/>), Settings' preview too.</summary>
    public event EventHandler? NavigationBarChanged;

    /// <summary>Whether the navigation bar over an editor of a file names where its caret is: while the bars are on and the
    /// file has an outline. The one rule the bar shows by, and by which the status bar's path leaves the caret's type and
    /// member to it, so one place says them.</summary>
    public bool NamesWhereInBar(OpenDocument document) => showsNavigationBar && NavigationOutlineOf(document) is not null;

    /// <summary>The files' outlines may have come, or gone, since the navigation bars last asked (a language server
    /// started, or has a file now): each bar shows or hides again, and one without its file's outline asks for it.</summary>
    public void OutlinesMayHaveCome()
    {
        foreach (EditorGroup group in AllGroups)
        {
            group.Navigation.FollowSource();
        }
    }

    /// <summary>A navigation bar's part asked to list where it may go, for the window to show the list under it.</summary>
    public event EventHandler<NavigationList>? NavigationListRequested;

    internal void NavigationListAsked(NavigationList list) => NavigationListRequested?.Invoke(this, list);

    /// <summary>Whether a file is an SVG, which shows its picture beside its text.</summary>
    public static bool IsSvg(OpenDocument document) => IsSvg(document.Path);

    /// <summary>Whether a path names an SVG, by its extension.</summary>
    public static bool IsSvg(string path) => PathNames.HasExtension(path, [".svg"]);

    /// <summary>A button on a group's tab strip pressed (a layout of a file with a pane of its own), for the window to
    /// run the button's action in that group: nothing outside the group holds the button, so a closed split goes with it.</summary>
    public event EventHandler<string>? ActionAsked;

    internal void Ask(EditorGroup group, string action)
    {
        SetActiveGroup(group);
        ActionAsked?.Invoke(this, action);
    }

    /// <summary>A group's list of the tabs its strip hides asked for, for the window to show it under the strip's button.</summary>
    public event EventHandler<EditorGroup>? HiddenTabsRequested;

    internal void HiddenTabsAsked(EditorGroup group) => HiddenTabsRequested?.Invoke(this, group);

    /// <summary>A group's tabs changed: what tells each tab apart from another of its name may have too.</summary>
    internal void TabsChanged()
    {
        NamesChanged?.Invoke(this, EventArgs.Empty);
        TitleWindows();
    }

    /// <summary>Whether the window's previewer draws an open XAML file.</summary>
    public Func<OpenDocument, bool> HasXamlPreview { get; set; } = _ => false;

    /// <summary>The preview pane of a XAML file the window's previewer draws, made as it is first asked for; null for any
    /// other file.</summary>
    public Func<OpenDocument, Control?>? XamlPaneOf { get; set; }

    /// <summary>The commands that changed several files at once or moved one (a rename), which Undo takes back whole.</summary>
    public CommandHistory Commands { get; }

    /// <summary>The active group's editor: the one keys and the IDE's actions go to.</summary>
    public CodeEditor CodeEditor => activeGroup.Editor;

    /// <summary>What the active group shows: a file's tab, or one of no file.</summary>
    public OpenDocument? Active => activeGroup.Active;

    /// <summary>The file the active group shows; null where its tab is of no file (<see cref="OpenDocument.OfNoFile"/>).</summary>
    public OpenDocument? ActiveFile => Active is { OfNoFile: false } file ? file : null;

    /// <summary>The console a SQL file is, whose results stand under it, or null for a file run against no connection.</summary>
    public Func<OpenDocument, Database.SqlConsole?>? ConsoleOf { get; set; }

    /// <summary>Makes a group's view of a console's results.</summary>
    public Func<Database.SqlConsoleView>? MakeConsoleView { get; set; }

    /// <summary>The design of a file that is a Windows Forms form's (its code or designer file), made as it is first asked for;
    /// null for any other file.</summary>
    public Func<OpenDocument, WinForms.FormDesignPane?>? DesignOf { get; set; }

    /// <summary>Whether a file is a Windows Forms form's, whose group shows its design by its kind's layout.</summary>
    public Func<OpenDocument, bool> Designs { get; set; } = _ => false;

    /// <summary>The mark of the database connection a tab works on (a table's data, a console), which its tab shows.</summary>
    public Func<OpenDocument, Database.DatabaseMark>? MarkOf { get; set; }

    /// <summary>What tells which database connection a console's file runs on where its name alone doesn't; null for any other.</summary>
    public Func<OpenDocument, Words?>? ConnectionOf { get; set; }

    /// <summary>The name of the project a file is in, as the window's session reads its projects; null for a file in none.</summary>
    public Func<string, string?>? ProjectNameOf { get; set; }

    /// <summary>Raised as what tells a file's tab apart from another of its name may have changed (<see cref="ToldApart"/>):
    /// a tab opened, closed or moved to another group, a file moved, or the projects read again.</summary>
    public event EventHandler? NamesChanged;

    /// <summary>The projects were read again, which may name another project for an open file.</summary>
    public void ProjectsChanged() => NamesChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>A file's name as a window's title names it, told apart from another tab's of its name (<see cref="ToldApart"/>):
    /// "Program.cs (Shop.Web)".</summary>
    public Words NameOf(OpenDocument document) =>
        ToldApart(document) is { } apart ? EditorWords.FileToldApart(Words.Verbatim(document.Name), Words.Verbatim(apart)) : Words.Verbatim(document.Name);

    /// <summary>A tab's title as a list of the tabs names it (the Switcher, the tabs a strip has no room for), told apart from
    /// another tab's of its name as the window's title tells it (<see cref="ToldApart"/>): "Program.cs (Shop.Web)".</summary>
    public string ListedTitle(OpenDocument document) =>
        ToldApart(document) is { } apart ? EditorWords.FileToldApart(document.Titled, Words.Verbatim(apart)).Shown : document.Title;

    /// <summary>What tells a file's tab apart from the other tabs of files of its name, as its tab, the window's title and an
    /// editor window's name it (<see cref="NamesApart"/>), and a console by its connection. Null where no other tab shows a file of its name.</summary>
    public string? ToldApart(OpenDocument document) => document.OfNoFile
        ? null
        : ConnectionOf?.Invoke(document) is { } connection ? connection.Shown
        : document.Migration is { } migration
            ? NamesApart.Of(document.Path, TabDocuments.Where(d => !d.OfNoFile && d != document && d.Migration?.Name == migration.Name).Select(d => d.Path), ProjectNameOf, _ => migration.Name)
        : NamesApart.Of(document.Path, TabDocuments.Where(d => !d.OfNoFile && d != document).Select(d => d.Path), ProjectNameOf);

    /// <summary>Whether a tab's close waits on a question of its own (a table's changes not submitted, a console's open
    /// transaction) or on what is typed in place being made, which closes the tab again after: true where it does.</summary>
    public Func<EditorGroup, OpenDocument, bool>? AsksBeforeClosing { get; set; }

    /// <summary>Each group shows its file's own pane again, as a SQL file becomes a console.</summary>
    public void FollowSidePanes()
    {
        foreach (EditorGroup group in AllGroups)
        {
            group.FollowSidePreview();
        }
    }

    /// <summary>The file the main window's editors show (their group last worked in), whichever window is in front.</summary>
    public OpenDocument? ShownInMain => main.Current.Active;

    /// <summary>Every file open, in any group, once each.</summary>
    public IReadOnlyList<OpenDocument> Documents => documents;

    /// <summary>Each open file with nothing unsaved takes the disk's text where another program wrote it since the editor read it
    /// (<see cref="OpenDocument.TakeDiskTextAsync"/>), awaited before a question of the code or a change of several files: its
    /// server is asked of every open file as the editor holds it, and the folder's watcher may hear of a write only later.</summary>
    public Task<DiskLooks> TakeDiskTextsAsync(CancellationToken cancel) => TakeDiskTextsAsync(documents, cancel);

    /// <summary>As <see cref="TakeDiskTextsAsync(CancellationToken)"/>, of these files alone. Those on a share are waited for a moment
    /// at most (<see cref="ShareFiles.Moment"/>), none on a volume known to be away: one that answers later takes its text then.</summary>
    public async Task<DiskLooks> TakeDiskTextsAsync(IEnumerable<OpenDocument> open, CancellationToken cancel)
    {
        UiThread.Check();
        List<OpenDocument> unanswered = [];
        List<(OpenDocument Document, Task<DiskLook> Look)> near = [];
        List<(OpenDocument Document, Task<DiskLook> Look)> shared = [];
        foreach (OpenDocument document in open.Where(d => d.HoldsText).ToList())
        {
            if (!ShareFiles.Is(document.Path))
            {
                near.Add((document, document.TakeDiskTextAsync(cancel)));
            }
            else if (RemoteVolume.Of(document.Path) is { IsAway: true })
            {
                unanswered.Add(document);
            }
            else
            {
                shared.Add((document, document.TakeDiskTextAsync(cancel)));
            }
        }
        await Task.WhenAll(near.Select(n => n.Look));
        if (shared.Count > 0)
        {
            await Task.WhenAny(Task.WhenAll(shared.Select(s => s.Look)), Task.Delay(Waits.Of(ShareFiles.Moment), cancel));
            cancel.ThrowIfCancellationRequested();
        }
        List<(OpenDocument, DiskStamp)> unsaved = [];
        foreach ((OpenDocument document, Task<DiskLook> look) in near.Concat(shared))
        {
            if (!look.IsCompleted)
            {
                IdeErrors.Observe(look);
                unanswered.Add(document);
                continue;
            }
            DiskLook found = await look;
            if (found.Unanswered)
            {
                unanswered.Add(document);
            }
            else if (found.UnderUnsaved is { } written)
            {
                unsaved.Add((document, written));
            }
        }
        return new DiskLooks(unsaved, unanswered);
    }

    /// <summary>Every diff's tab open (<see cref="OpenDocument.Diff"/>), in any group, once each: none of them a file's.</summary>
    public IReadOnlyList<OpenDocument> Diffs => [.. AllGroups.SelectMany(g => g.Tabs).Select(t => t.Document).Where(d => d.Diff is not null).Distinct()];

    /// <summary>Every frame's groups, in order: the list made last while the frames' groups stay those, so what asks at
    /// every key and caret move makes none.</summary>
    public IReadOnlyList<EditorGroup> Groups
    {
        get
        {
            int at = 0;
            bool same = true;
            foreach (EditorFrame frame in frames)
            {
                same = same && frame.Root.Lists(groups, ref at);
            }
            if (same && at == groups.Length)
            {
                return groups;
            }
            List<EditorGroup> all = [];
            foreach (EditorFrame frame in frames)
            {
                frame.Root.AddTo(all);
            }
            groups = [.. all];
            return groups;
        }
    }

    private EditorGroup[] groups = [];

    public EditorGroup ActiveGroup => activeGroup;

    public FindBar FindBar => activeGroup.Diff?.Find ?? activeGroup.Find;

    /// <summary>The layer over the active group's window of editors that completion and the code actions' popups sit on.</summary>
    public Canvas AssistLayer => ActiveFrame.Assist;

    /// <summary>Every group of tabs: the main window's, then each editor window's.</summary>
    private IEnumerable<EditorGroup> AllGroups => frames.SelectMany(f => f.Groups);

    /// <summary>Whether no tab is open in any window, nor one waited for from a share.</summary>
    internal bool NothingOpen => !AllGroups.Any(g => g.Tabs.Count > 0) && waitingTabs.Count == 0;

    /// <summary>What every tab of every editor window shows, each once: files, diffs, tool windows and tables.</summary>
    public IEnumerable<OpenDocument> TabDocuments => AllGroups.SelectMany(g => g.Tabs).Select(t => t.Document).Distinct();

    private EditorFrame ActiveFrame => FrameOf(activeGroup) ?? main;

    private EditorFrame? FrameOf(EditorGroup group) => frames.FirstOrDefault(f => f.Groups.Contains(group));

    /// <summary>Where a file let go of at a point of <paramref name="window"/> would open, lit up: the group there, or with no file open
    /// the whole of the editors' place; null anywhere else.</summary>
    internal DropZone? ZoneOver(TopLevel window, Point at) => Over(window, at) is { } over ? new DropZone(over.Place, Overlay: over.Frame.Drop) : null;

    /// <summary>The group at a point of <paramref name="window"/>, where <see cref="ZoneOver"/> lights it, made the active one, its window brought to
    /// the front with it where <paramref name="raise"/>; away from the editors, the group last worked in there.</summary>
    internal void Front(TopLevel window, Point at, bool raise = false)
    {
        if (Over(window, at) is not { } over)
        {
            Front(window);
            return;
        }
        SetActiveGroup(over.Group ?? over.Frame.Current);
        if (raise)
        {
            Raise(over.Frame);
        }
    }

    /// <summary>The editors at a point of a window: the group there, none with no file open, and its place in their frame, else the whole of it.</summary>
    private (EditorFrame Frame, EditorGroup? Group, Rect Place)? Over(TopLevel window, Point at)
    {
        foreach (EditorFrame frame in frames.Where(f => TopLevel.GetTopLevel(f.Surface) == window))
        {
            Rect whole = new(frame.Surface.Bounds.Size);
            if (window.TranslatePoint(at, frame.Surface) is { } there && whole.Contains(there))
            {
                foreach (EditorGroup group in frame.Groups.Where(g => g.IsEffectivelyVisible))
                {
                    if (group.TranslatePoint(default, frame.Surface) is { } corner && new Rect(corner, group.Bounds.Size) is var place && place.Contains(there))
                    {
                        return (frame, group, place);
                    }
                }
                return (frame, null, whole);
            }
        }
        return null;
    }

    /// <summary>The drag of a group's tabs, which its frame's surface measures.</summary>
    internal DragGesture<(EditorGroup Group, OpenDocument Document)>? TabDragOf(EditorGroup group) => FrameOf(group)?.TabDrag;

    /// <summary>Runs for every editor there is and every one a split makes, as wiring for its events: the hook is kept for
    /// the window's life, with all it holds, so a question of the editors there are now reads <see cref="Groups"/>.</summary>
    public void ForEachEditor(Action<CodeEditor> hook)
    {
        editorHooks.Add(hook);
        foreach (EditorGroup group in AllGroups)
        {
            hook(group.Editor);
        }
    }

    /// <summary>Runs for every editor's gutter there is and every one a split makes, as wiring for its columns' events.</summary>
    public void ForEachGutter(Action<EditorGutter> hook) => ForEachEditor(editor =>
    {
        if (EditorGutter.Of(editor) is { } gutter)
        {
            hook(gutter);
        }
    });

    /// <summary>What the area shows with no file open and no folder: the Welcome screen, before one opens and once it
    /// closes.</summary>
    public void ShowWelcome(Control welcome)
    {
        folderName = null;
        ShowEmpty(welcome);
        TitleWindows();
    }

    /// <summary>The empty area's words once a folder is open: it has files now, just none showing.</summary>
    public void ShowFolderHint()
    {
        emptyHint.Say(EditorWords.OpenFromExplorer);
        emptyHint.Offer(AppActions.GoToFile, ActionTitles.GoToFile);
        ShowEmpty(folderHint);
    }

    /// <summary>What stands where the editors would with no file open: the Welcome screen, or words alone, a panel's place
    /// with nothing in it.</summary>
    private void ShowEmpty(Control shown)
    {
        emptyState.Classes.Set(StyleClasses.NoFileOpen, shown == folderHint);
        emptyState.Content = shown;
    }

    /// <summary>Names the open folder as the window names it (its solution's name), over the empty area's words and in its
    /// editor windows' titles.</summary>
    public void NameFolder(string named)
    {
        folderName = named;
        ShownWords.Set(emptyTitle, TextBlock.TextProperty, Words.Verbatim(named));
        TitleWindows();
    }

    /// <summary>The name shown over the empty area's words, the open folder's as the window names it; null while it shows
    /// no folder's (the Welcome screen).</summary>
    public string? FolderNamed => ReferenceEquals(emptyState.Content, folderHint) ? emptyTitle.Text : null;

    /// <summary>Opens text, a read-only asset, or a binary file with no view of its own as its bytes' text, read-only
    /// (<see cref="FileText.Bytes"/>), in the active group (or shows its tab if open), returning why not when the file
    /// cannot be read; an asset whose decode fails once its tab shows it loading says so through <see cref="OpenFailed"/>.</summary>
    public Words? Open(string path) => Open(path, focus: true);

    /// <summary>Opens a file as <see cref="Open(string)"/> does, its editor given the keys only with <paramref name="focus"/>:
    /// without, shown for what another program said (Godot's editor's selection), the keys staying where they are. One
    /// <paramref name="behind"/> has its tab alone, for what comes late to a person gone on elsewhere. Its text comes from
    /// <paramref name="read"/> where it was read already, and an open file's from no disk.</summary>
    public Words? Open(string path, bool focus, bool behind = false, OpenDocument.FileRead? read = null)
    {
        string full = read?.Path ?? Find(path)?.Path ?? PathNames.Canonical(path);
        if (Find(full) is { } open)
        {
            if (focus && !behind && !AgentAsks.Beside && toRead.Remove(open))
            {
                foreach (EditorGroup group in AllGroups.Where(g => g.Active == open))
                {
                    group.FollowSidePreview();
                }
            }
            Activate(open, focus, behind);
            return null;
        }
        OpenDocument document;
        try
        {
            document = read is { } ahead ? OpenDocument.Of(ahead, ParseOptions(full)) : OpenDocument.Load(full, options: ParseOptions(full));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return RefusedException.Of(error);
        }
        Come(document, focus, behind);
        return null;
    }

    private void Come(OpenDocument document, bool focus, bool behind = false)
    {
        Arrive(document);
        activeGroup.Add(document);
        Activate(document, focus, behind);
    }

    /// <summary>Opens a file read already for the person to read: in its preview alone, where its kind has one, the kind's
    /// layout as it was, until they choose a layout or open the file themselves, not as it is opened behind what they have
    /// shown or by an agent. The keys stay where they are.</summary>
    public void OpenToRead(OpenDocument.FileRead read)
    {
        if (Find(read.Path) is { } open)
        {
            Activate(open, focus: false);
            return;
        }
        OpenDocument document = OpenDocument.Of(read, ParseOptions(read.Path));
        toRead.Add(document);
        Come(document, focus: false);
    }

    /// <summary>Shows a file in the window in front: in the active group if it has its tab, else in the group there
    /// that does, else in a new tab of the active group. For an attached agent (<see cref="AgentAsks.Beside"/>), its tab
    /// comes behind the file the person has shown there, which keeps the keys.</summary>
    public void Activate(OpenDocument document) => Activate(document, focus: true);

    /// <summary>Shows a file as <see cref="Activate(OpenDocument)"/> does, its editor taking the keys only with <paramref name="focus"/>;
    /// <paramref name="behind"/>, its tab comes as an agent's does.</summary>
    public void Activate(OpenDocument document, bool focus, bool behind = false)
    {
        EditorGroup group = activeGroup.Has(document) ? activeGroup : ActiveFrame.Groups.FirstOrDefault(g => g.Has(document)) ?? activeGroup;
        if ((behind || AgentAsks.Beside) && group.Active is not null)
        {
            group.Add(document);
            return;
        }
        group.Show(document);
        SetActiveGroup(group);
        Refresh();
        if (focus && !AgentAsks.Beside)
        {
            group.FocusShown();
        }
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Goes to a place in the file shown, as a jump does (<see cref="CodeEditor.GoTo(TextPosition)"/>); an attached
    /// agent's call never moves the caret of an editor the person has the keys in, as what they type next goes there.</summary>
    public void GoTo(TextPosition at)
    {
        if (!AgentAsks.Beside || !CodeEditor.IsKeyboardFocusWithin)
        {
            CodeEditor.GoTo(at);
        }
    }

    /// <summary>Closes a file's tabs everywhere, saved first without asking; false, the file left open, when it could
    /// not be written. A file something else holds (<see cref="Hold"/>) stays open without a tab until let
    /// go.</summary>
    public bool Close(OpenDocument document) => Close(document, forGood: false);

    /// <summary>A file's own undo step (or redo step, given true): through the editor when it is the file shown there, so
    /// its carets go back as a key's would, else to the document.</summary>
    public void Step(OpenDocument document, bool redo)
    {
        if (document == Active)
        {
            CodeEditor.TryExecute(redo ? EditorActions.Redo : EditorActions.Undo);
        }
        else if ((redo ? document.Text.Redo() : document.Text.Undo()) is { } carets)
        {
            document.Selections = carets;
        }
    }

    /// <summary>Whether a file gone from disk stays open, as its tab alone can end what it holds (a console's open transaction).</summary>
    public Func<OpenDocument, bool>? StaysWithoutFile { get; set; }

    /// <summary>Closes a file deleted from disk, its edits with it, even while held: what held it hears it closed. One that
    /// <see cref="StaysWithoutFile"/> keeps its tab.</summary>
    public void CloseDeleted(OpenDocument document)
    {
        if (StaysWithoutFile?.Invoke(document) == true)
        {
            return;
        }
        document.Text.MarkSaved();
        Close(document, forGood: true);
    }

    /// <summary>Keeps an open file open while something beside its tabs edits it (a diff's right side): its tabs may close,
    /// and it is still saved as every open file is, then closed once let go with no tab. Closed for good meanwhile
    /// (deleted, another folder opened), <see cref="Closed"/> says so.</summary>
    public IDisposable Hold(OpenDocument document)
    {
        held[document] = held.GetValueOrDefault(document) + 1;
        return new FileHold(this, document);
    }

    /// <summary>A file's document for something beside the tabs to show and edit (Local History's diff): the open one, else
    /// one read from disk with no tab, held (<see cref="Hold"/>) until the hold is disposed. Null when it cannot be read as
    /// text. An asset, or a binary file's bytes, is never borrowed as editable text, even if its file has since been
    /// renamed. One on a share is borrowed as it was <paramref name="found"/> there, off the window's thread.</summary>
    public (OpenDocument Document, IDisposable Hold)? Borrow(string path, ShareFound? found = null)
    {
        if (found is not null)
        {
            return found.Read is { Text.IsBinary: false } && Taken(found) is { Asset: null, IsBinary: false } taken ? (taken, Hold(taken)) : null;
        }
        string full = PathNames.Canonical(path);
        if (AssetPreview.Supports(full))
        {
            return null;
        }
        return Load(full, asBytes: false) is { Asset: null, IsBinary: false } document ? (document, Hold(document)) : null;
    }

    /// <summary>A file's document as <see cref="Open"/> reads it (an asset's preview, a binary file's bytes) for work that
    /// ends, such as an agent's call: the open one, else one read from disk with no tab, held (<see cref="Hold"/>) until
    /// the hold is disposed. The file system's exception when it cannot be read.</summary>
    /// <param name="goes">It closes as the work ends, its undo steps with it (<see cref="Goes"/>).</param>
    public (OpenDocument Document, IDisposable Hold) Lend(string path, bool goes = false)
    {
        string full = PathNames.Canonical(path);
        OpenDocument? open = Find(full);
        OpenDocument document = open ?? LoadNew(full, asBytes: true);
        if (goes && open is null)
        {
            going.Add(document);
        }
        return (document, Hold(document));
    }

    /// <summary>The files opened for a work alone, which close with it.</summary>
    private readonly HashSet<OpenDocument> going = [];

    /// <summary>Whether a file closes once the work it was opened for ends, its undo steps with it: a change of it alone is
    /// then a command's, or nothing could take it back.</summary>
    public bool Goes(OpenDocument document) => going.Contains(document) && !HasTab(document);

    /// <summary>Whether a tab shows the file, in any window.</summary>
    public bool HasTab(OpenDocument document) => AllGroups.Any(g => g.Has(document));

    /// <summary>Whether the file is on screen: its tab the one chosen in a group, in any window.</summary>
    public bool OnScreen(OpenDocument document) => AllGroups.Any(g => g.Active == document);

    /// <summary>Names a change made across files through these editors (a refactoring's), for Local History: held while
    /// the change is made.</summary>
    public Func<History.LocalHistory.Activity?>? Recording { get; set; }

    /// <summary>What another program holds of a file that a write of it would go over (the unsaved edits of the person's Godot or
    /// Unity editor), or null.</summary>
    public Func<string, HeldEdits?> HeldElsewhere { get; set; } = _ => null;

    /// <summary>The window's answer to a write of files held elsewhere (<see cref="HeldElsewhere"/>): null where the person
    /// lets it go over them, else why not, an agent's always refused (<see cref="HeldEdits.ToAgent"/>).</summary>
    public Func<IReadOnlyList<string>, Task<Words?>> WritingOver { get; set; } = _ => Task.FromResult<Words?>(null);

    /// <summary>The one gate every write of files takes first (a command's files, open or not, Undo's and Redo's, the IDE's
    /// own writes, a save asked for), where an autosave, a build's save and a close pass a held file by unwritten: null to
    /// write them, else why not. An open file the person lets a write go over is saved over it once.</summary>
    public async Task<Words?> ClearAsync(IReadOnlyCollection<string> paths)
    {
        List<string> holding = [.. paths.Distinct(PathNames.Comparer).Where(p => HeldElsewhere(p) is not null)];
        if (holding.Count == 0)
        {
            return null;
        }
        if (await WritingOver(holding) is { } why)
        {
            return why;
        }
        writtenOver.UnionWith(holding.Select(Find).OfType<OpenDocument>().Select(d => d.Path));
        return null;
    }

    private bool Close(OpenDocument document, bool forGood)
    {
        if (document.IsModified && TrySave(document) is { } unsaved)
        {
            if (HeldElsewhere(document.Path) is not null)
            {
                SaveFailed?.Invoke(this, EditorWords.StaysUnsaved(document.Name, unsaved));
            }
            return false;
        }
        foreach (EditorGroup group in AllGroups.Where(g => g.Has(document)).ToList())
        {
            group.Remove(document);
        }
        if (forGood)
        {
            held.Remove(document);
        }
        if (!forGood && document.Landing is { IsCompleted: false } landing)
        {
            IdeErrors.Observe(KeptUntilLandedAsync(document, landing, Hold(document)));
        }
        else if (!held.ContainsKey(document))
        {
            // A diff's tab is no file opened, whose close anything would hear.
            toRead.Remove(document);
            FollowVolume(document, open: false);
            if (documents.Remove(document))
            {
                Closed?.Invoke(this, document);
            }
            document.Close();
        }
        Collapse();
        ActiveChanged?.Invoke(this, EventArgs.Empty);
        if (!forGood && documents.Contains(document) && !HasTab(document))
        {
            TabsGone?.Invoke(this, document);
        }
        return true;
    }

    /// <summary>A file closed while its save is still on its way to the disk stays open with no tab, held, until the save
    /// lands, then closes; one that never lands comes back in a tab, its edits unsaved again, saying why once it is shown.</summary>
    private async Task KeptUntilLandedAsync(OpenDocument document, Task<bool> landing, IDisposable hold)
    {
        Words? why = null;
        EventHandler<Words> failed = (_, said) => why = said;
        document.WriteFailed += failed;
        try
        {
            if (!await landing && documents.Contains(document) && !HasTab(document))
            {
                Activate(document);
                if (why is not null)
                {
                    SaveFailed?.Invoke(this, why);
                }
            }
        }
        finally
        {
            document.WriteFailed -= failed;
            hold.Dispose();
        }
    }

    private void LetGo(OpenDocument document)
    {
        if (!held.TryGetValue(document, out int count))
        {
            return;
        }
        if (count > 1)
        {
            held[document] = count - 1;
            return;
        }
        held.Remove(document);
        going.Remove(document);
        // A file that cannot be written now stays open, its edits shown in a tab again.
        if (documents.Contains(document) && !AllGroups.Any(g => g.Has(document)) && !Close(document))
        {
            Activate(document);
        }
    }

    private sealed class FileHold(EditorArea area, OpenDocument document) : IDisposable
    {
        private bool released;

        public void Dispose()
        {
            if (!released)
            {
                released = true;
                area.LetGo(document);
            }
        }
    }

    /// <summary>Closes a tab of one group: the file stays open if another group has it, in any window. Reopen Closed Tab
    /// brings it back where it stood.</summary>
    public bool CloseTab(EditorGroup group, OpenDocument document)
    {
        if (!group.Has(document))
        {
            return true;
        }
        ClosedTab closing = new(document.Path, new WeakReference<EditorGroup>(group), group.Tabs.Select(t => t.Document).ToList().IndexOf(document),
            document.Text.Snapshot.GetPosition(Math.Min(group.SelectionsOf(document).Primary.Caret, document.Text.Snapshot.Length)),
            group.ScrollOf(document), group.IsPinned(document));
        if (AllGroups.Count(g => g.Has(document)) == 1 && AsksBeforeClosing?.Invoke(group, document) == true)
        {
            return false;
        }
        if (AllGroups.Count(g => g.Has(document)) > 1)
        {
            group.Remove(document);
            Collapse();
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
        else if (!Close(document))
        {
            return false;
        }
        // A tool window's tab opens again as the window does, never from a file, and a table's from its connection.
        if (!document.OfNoFile || document.Diff is not null)
        {
            closedTabs.Add(document.Diff is { } diff ? closing with { Diff = diff.Shown.Kept } : closing);
        }
        if (closedTabs.Count > ClosedTabsKept)
        {
            closedTabs.RemoveAt(0);
        }
        if (!HasTab(document))
        {
            TabClosed?.Invoke(this, document);
        }
        return true;
    }

    /// <summary>Close Other Tabs: every tab of the group but this one, which it shows, and the pinned ones.</summary>
    public void CloseOthers(EditorGroup group, OpenDocument keep) => CloseKeeping(group, keep, (tab, _) => tab.Document != keep);

    /// <summary>Close All Tabs: every tab of the group but the pinned ones.</summary>
    public void CloseAllTabs(EditorGroup group) => CloseTabs(group, (_, _) => true);

    /// <summary>Close Tabs to the Left or to the Right of a tab, which it shows, the pinned ones left open.</summary>
    public void CloseToSide(EditorGroup group, OpenDocument of, bool left)
    {
        int at = group.Tabs.Select(t => t.Document).ToList().IndexOf(of);
        CloseKeeping(group, of, (_, index) => left ? index < at : index > at);
    }

    /// <summary>A close of the tabs beside one, chosen on it: it is shown first, so the group ends on the tab kept and none
    /// of those closing is shown on the way.</summary>
    private void CloseKeeping(EditorGroup group, OpenDocument keep, Func<EditorTab, int, bool> which)
    {
        if (group.Has(keep) && group.Active != keep)
        {
            group.Show(keep);
            Activated(group);
        }
        CloseTabs(group, which);
    }

    /// <summary>Close All but Pinned: the group's unpinned tabs, or every group's in every window.</summary>
    public void CloseUnpinned(EditorGroup? group)
    {
        foreach (EditorGroup each in group is null ? AllGroups.ToList() : [group])
        {
            if (FrameOf(each) is not null && !CloseTabs(each, (_, _) => true))
            {
                return;
            }
        }
    }

    /// <summary>The unpinned tabs of a group that would close, by their place along its strip.</summary>
    public static IReadOnlyList<OpenDocument> Unpinned(EditorGroup group, Func<EditorTab, int, bool> which) =>
        [.. group.Tabs.Select((tab, index) => (tab, index)).Where(t => !t.tab.IsPinned && which(t.tab, t.index)).Select(t => t.tab.Document)];

    /// <summary>Closes the unpinned tabs chosen, each saved first; false, the rest left open, at one that could not be.</summary>
    private bool CloseTabs(EditorGroup group, Func<EditorTab, int, bool> which)
    {
        foreach (OpenDocument each in Unpinned(group, which))
        {
            if (!CloseTab(group, each))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>How many closed tabs Reopen Closed Tab can bring back.</summary>
    private const int ClosedTabsKept = 50;

    /// <summary>The tabs closed, the latest last: each file, the group it was in (held weakly, so a split closed since
    /// goes), its place there, its caret and scroll, and whether it was pinned.</summary>
    private readonly List<ClosedTab> closedTabs = [];

    private sealed record ClosedTab(string Path, WeakReference<EditorGroup> Group, int Index, TextPosition Caret, Vector Scroll, bool Pinned)
    {
        /// <summary>For a diff's tab, the diff, opened afresh rather than its file.</summary>
        public Vcs.DiffContent? Diff { get; init; }
    }

    /// <summary>Opens a diff again where it has closed (the window's, which knows how a diff is asked for): afresh, at the
    /// versions as they are now; false when it cannot be (the file its side edited has closed).</summary>
    public Func<Vcs.DiffContent, bool>? ReopenDiff { get; set; }

    /// <summary>A diff's tab shown again: its own tab where it is open, else the diff opened afresh; false where neither can
    /// be.</summary>
    public bool ShowDiffAgain(Vcs.DiffContent diff)
    {
        if (Diffs.FirstOrDefault(d => d.Diff!.Shown.Key == diff.Key) is { } open)
        {
            Activate(open);
            return true;
        }
        return ReopenDiff?.Invoke(diff) == true;
    }

    /// <summary>Whether Reopen Closed Tab has a tab to bring back.</summary>
    public bool CanReopen => closedTabs.Count > 0;

    /// <summary>Opens a closed tab's file of a share, whose host is asked off the window's thread, at its caret.</summary>
    public Action<string, TextPosition>? ReopensFromShare { get; set; }

    /// <summary>Reopen Closed Tab: the tab closed last opens again where it stood, in its group if that is still there
    /// (else the active one), pinned if it was, its caret and scroll as they were; a diff's opened afresh, at the versions as
    /// they are now (<see cref="ReopenDiff"/>). Null once one is open, else why not:
    /// none was closed, or none of those closed can be read any more.</summary>
    public Words? ReopenClosedTab()
    {
        while (closedTabs.Count > 0)
        {
            ClosedTab closed = closedTabs[^1];
            closedTabs.RemoveAt(closedTabs.Count - 1);
            if (closed.Diff is { } diff)
            {
                if (ShowDiffAgain(diff))
                {
                    return null;
                }
                continue;
            }
            if (Find(closed.Path) is null && ShareFiles.Is(closed.Path) && ReopensFromShare is { } reopen)
            {
                reopen(closed.Path, closed.Caret);
                return null;
            }
            if (Load(closed.Path) is not { } document)
            {
                continue;
            }
            EditorGroup group = closed.Group.TryGetTarget(out EditorGroup? stood) && FrameOf(stood) is not null ? stood : activeGroup;
            if (!group.Has(document))
            {
                group.Add(document, closed.Index, closed.Pinned);
                TextSnapshot text = document.Text.Snapshot;
                TextPosition at = new(Math.Clamp(closed.Caret.Line, 0, text.LineCount - 1), Math.Max(0, closed.Caret.Column));
                group.Remember(document, SelectionSet.Single(text.GetOffset(at)), closed.Scroll);
            }
            group.Show(document);
            SetActiveGroup(group);
            Refresh();
            group.Editor.Focus();
            ActiveChanged?.Invoke(this, EventArgs.Empty);
            return null;
        }
        return EditorWords.NoClosedTab;
    }

    /// <summary>Opens a file in a new group beside one (right for horizontal, below for vertical); with
    /// <paramref name="move"/> its tab leaves the first group.</summary>
    public void Split(EditorGroup beside, OpenDocument document, Orientation orientation, bool move, bool before = false)
    {
        EditorFrame frame = FrameOf(beside) ?? main;
        EditorGroup created = NewGroup();
        frame.Root = frame.Root.Replace(beside, leaf => new EditorFrame.SplitNode(orientation, before ? new EditorFrame.Leaf(created) : leaf, before ? leaf : new EditorFrame.Leaf(created)));
        created.Add(document, pinned: move && beside.IsPinned(document));
        created.Show(document);
        if (move)
        {
            TakePane(created);
            beside.Remove(document);
        }
        Rebuild(frame);
        Collapse();
        SetActiveGroup(created);
        created.Editor.Focus();
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Moves a tab to another group, in this window or another, at a place on its strip or after its active tab,
    /// pinned there if it was.</summary>
    public void Move(EditorGroup from, OpenDocument document, EditorGroup to, int? index = null)
    {
        if (from == to)
        {
            if (index is int at)
            {
                from.Reorder(document, at);
            }
            return;
        }
        to.Add(document, index, from.IsPinned(document));
        to.Show(document);
        TakePane(to);
        from.Remove(document);
        Collapse();
        SetActiveGroup(to);
        to.Editor.Focus();
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Move to Opposite Group: the tab goes to the group beside its own in its window, if there is
    /// one.</summary>
    public void MoveToOpposite(EditorGroup group, OpenDocument document)
    {
        List<EditorGroup> all = [.. (FrameOf(group) ?? main).Groups];
        if (all.Count > 1)
        {
            Move(group, document, all[(all.IndexOf(group) + 1) % all.Count]);
        }
    }

    /// <summary>The group the person works in, from a click or the focus, and so the group last worked in in its window.</summary>
    public void SetActiveGroup(EditorGroup group)
    {
        if (group == activeGroup || FrameOf(group) is not { } frame)
        {
            return;
        }
        activeGroup.Keep();
        activeGroup.IsCurrent = false;
        activeGroup = group;
        frame.Current = group;
        group.IsCurrent = true;
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A file's own pane (a XAML file's preview, a form's design), one for the file, asked for by a group showing it:
    /// the pane to show, or null where another group holds it, which keeps it, so the editors stay as they stand, unless
    /// the pane is taken (<see cref="TakePane"/>). A pane stands in one place, so the group that held it lets it go first.</summary>
    internal Control? Hand(Control pane, EditorGroup to)
    {
        if (pane.GetVisualParent() is not PaneSplit held || to.Side == pane)
        {
            return pane;
        }
        if (AllGroups.FirstOrDefault(g => g != to && g.Side == pane) is not { } holder)
        {
            held.Second = null;
            return pane;
        }
        if (to != taking)
        {
            return null;
        }
        holder.LetPaneGo();
        return pane;
    }

    /// <summary>The group taking its file's pane from the group holding it, while it does.</summary>
    private EditorGroup? taking;

    /// <summary>The file's pane brought to a group showing the file where another holds it: its tab moved there, or a layout
    /// chosen there.</summary>
    private void TakePane(EditorGroup group)
    {
        if (!group.PaneElsewhere)
        {
            return;
        }
        taking = group;
        try
        {
            group.FollowSidePreview();
        }
        finally
        {
            taking = null;
        }
    }

    /// <summary>How the group worked in stands a file of <paramref name="kind"/>: the kind's layout, or its editor alone while
    /// another group holds the file's pane.</summary>
    public PaneView ViewOf(PaneKind kind) => activeGroup.ShownKind == kind && activeGroup.ShownView is { } shown ? shown : LayoutOf(kind).View;

    /// <summary>A kind's layout the person chose in the group worked in: in force in every group, the file's pane coming
    /// to that one where another held it.</summary>
    public void ChooseLayout(PaneKind kind, PaneLayout layout)
    {
        SetLayout(kind, layout);
        TakePane(activeGroup);
    }

    /// <summary>A group closed the tab beside its file's pane: each group showing a file whose pane another held takes its
    /// own again where it may.</summary>
    internal void HandBack(EditorGroup from)
    {
        foreach (EditorGroup waiting in AllGroups.Where(g => g != from && g.PaneElsewhere).ToList())
        {
            waiting.FollowSidePreview();
        }
    }

    internal void OpenTabMenu(EditorGroup group, OpenDocument document, ContextMenu menu) => TabMenuOpening?.Invoke(this, new TabMenu(group, document, menu));

    internal void RequestMaximize() => MaximizeRequested?.Invoke(this, EventArgs.Empty);

    internal void RequestCloseOthers(EditorGroup group, OpenDocument document) => CloseOthersRequested?.Invoke(this, (group, document));

    /// <summary>A tab of a group was shown as the person chose it: a click on it, the hidden tabs' list, a close chosen
    /// on it.</summary>
    internal void Activated(EditorGroup group)
    {
        Refresh();
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Opens the find bar over the active text file, with the replace row if asked, or a diff's own over its sides;
    /// never over an asset preview.</summary>
    public void ShowFind(bool replace)
    {
        if (Active is { Asset: null, Diff: null })
        {
            activeGroup.Find.Open(replace);
        }
        else if (activeGroup.Diff is { } diff)
        {
            diff.ShowFind(replace);
        }
    }

    /// <summary>File, Save: the file shown when it was pressed, whichever is shown by now, its folder made again if another
    /// program moved or deleted it, as asked; nothing once that file has closed.</summary>
    public void SaveAsked(OpenDocument document)
    {
        if (documents.Contains(document))
        {
            TrySave(document, asked: true);
        }
    }

    /// <summary>Saves every changed file, but those <paramref name="waiting"/> on a question; whether all were written. A
    /// file whose folder another program moved or deleted is left unsaved but for the person's Save All (<paramref
    /// name="asked"/>), so an autosave never brings that folder back; one the window left that folder with, by that too.</summary>
    public bool SaveAll(IReadOnlySet<OpenDocument>? waiting = null, bool asked = false)
    {
        bool all = true;
        foreach (OpenDocument document in documents.Where(d => d.IsModified && waiting?.Contains(d) != true).ToList())
        {
            // The banner over it says so already, but to a Save All.
            all &= (asked || !IsLeft(document)) && TrySave(document, asked: asked && !IsLeft(document)) is null;
        }
        return all;
    }

    /// <summary>Saves every changed file as <see cref="SaveAll"/> does: null once each was written, else why the first that
    /// could not be was not, naming it. One left behind by a folder gone is none a build or Git here would read.</summary>
    public Words? SaveAllSaying()
    {
        Words? unsaved = null;
        foreach (OpenDocument document in documents.Where(d => d.IsModified && !IsLeft(d)).ToList())
        {
            if (TrySave(document) is { } why)
            {
                unsaved ??= EditorWords.CouldNotBeSaved(document.Name, why);
            }
        }
        return unsaved;
    }

    /// <summary>Saves every changed file, then waits for the saves still landing (<see cref="LandedAsync"/>): what the IDE
    /// does before it hands the files to another program. Null once each is on disk, else why not: a file that could not be
    /// saved at once is named as one whose save never landed is, nothing waited for.</summary>
    public async Task<Words?> SaveAllLandedAsync(Working? work, CancellationToken stopping)
    {
        if (SaveAllSaying() is { } unsaved)
        {
            return unsaved;
        }
        if (making.Count > 0)
        {
            await Task.WhenAll([.. making.Select(m => m.Ended())]).WaitAsync(stopping).Ended();
        }
        return await LandedAsync(work, stopping);
    }

    /// <summary>What saves have the IDE make beside the files saved, each still under way.</summary>
    private readonly HashSet<Task> making = [];

    /// <summary>A file the IDE makes of one just saved (a page's designer file), which what hands files to another program waits for as for
    /// the save itself (<see cref="SaveAllLandedAsync"/>).</summary>
    public void MakesOnSave(Task made)
    {
        UiThread.Check();
        if (!made.IsCompleted)
        {
            making.Add(made);
        }
        IdeErrors.Observe(MadeAsync());

        async Task MadeAsync()
        {
            try
            {
                await made;
            }
            finally
            {
                making.Remove(made);
            }
        }
    }

    /// <summary>Waits off the window's thread for every save still landing (<see cref="FileText.Landed(string)"/>), so the
    /// program the IDE hands the files to next (a build, Git, a restore, an agent's shell) reads what was saved, never the
    /// file before it: <paramref name="work"/> says which file meanwhile, and <paramref name="stopping"/> gives the wait
    /// up. Null once each has landed, else why not: the file that could not be saved and why, or the stop.</summary>
    public static async Task<Words?> LandedAsync(Working? work, CancellationToken stopping)
    {
        Words? stage = null;
        foreach ((string path, Task<Exception?> landing) in FileText.Landings())
        {
            string name = Path.GetFileName(path);
            if (!landing.IsCompleted && work is not null)
            {
                stage ??= work.Stage;
                work.Say(Waiting([path]));
            }
            Exception? refused;
            try
            {
                refused = await landing.WaitAsync(stopping);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return EditorWords.StoppedWhileSaving(name);
            }
            if (refused is not null)
            {
                return EditorWords.CouldNotBeSaved(name, RefusedException.Of(refused));
            }
        }
        if (stage is not null && work is { IsStopped: false })
        {
            work.Say(stage);
        }
        return null;
    }

    /// <summary>Waits for the saves still landing of the files a change of several wrote (<see cref="FileText.Landed(string)"/>),
    /// so what the change then says it did is what the disk holds: <paramref name="waiting"/> is told meanwhile which, in
    /// <see cref="Waiting"/>'s words. Each file whose save never landed, with why; none once every one has.</summary>
    public static async Task<IReadOnlyList<(string Path, Exception Refused)>> LandedAsync(IEnumerable<string> paths, Action<Words>? waiting)
    {
        List<(string Path, Task<Exception?> Last)> landing = [];
        foreach (string path in paths.Distinct(PathNames.Comparer))
        {
            if (FileText.Landed(path) is { } last)
            {
                landing.Add((path, last));
            }
        }
        if (landing.Where(l => !l.Last.IsCompleted).Select(l => l.Path).ToList() is { Count: > 0 } held)
        {
            waiting?.Invoke(Waiting(held));
        }
        List<(string Path, Exception Refused)> refused = [];
        foreach ((string path, Task<Exception?> last) in landing)
        {
            if (await last is { } why)
            {
                refused.Add((path, why));
            }
        }
        return refused;
    }

    /// <summary>The files open as their folder was removed, each with that folder once the window left it, null while it may
    /// come back. Something of it may be left on disk, as Windows leaves what a program holds: such a file is written there
    /// only by its own Save, as one whose folder is not there is.</summary>
    public Dictionary<OpenDocument, string?> LeftBehind { get; } = [];

    /// <summary>Whether a file stays open with its folder gone and left, a banner saying so: no part of what is open now.</summary>
    private bool IsLeft(OpenDocument document) => LeftBehind.GetValueOrDefault(document) is not null;

    /// <summary>What the status bar says while saves of these files are still landing.</summary>
    public static Words Waiting(IReadOnlyCollection<string> paths) => EditorWords.WaitingToBeSaved(string.Join(", ", paths.Select(Path.GetFileName)));

    /// <summary>Writes a file even over a version on disk newer than its own, for Keep Memory Changes.</summary>
    public bool SaveOver(OpenDocument document) => TrySave(document, overDisk: true) is null;

    /// <summary>Writes a file, unless something else changed it on disk meanwhile; whether it was written.</summary>
    public bool Save(OpenDocument document) => TrySave(document) is null;

    /// <summary>Waits for what saves so far have the IDE make (<see cref="MakesOnSave"/>), however each ends.</summary>
    public Task MadeOnSaveAsync(CancellationToken stopping) => making.Count == 0 ? Task.CompletedTask : Task.WhenAll([.. making.Select(m => m.Ended())]).WaitAsync(stopping);

    /// <summary>Writes a file as <see cref="Save"/> does: null once it was written, else why not.</summary>
    public Words? SaveSaying(OpenDocument document) => TrySave(document);

    /// <summary>Moves a file or folder on disk with its open files, which keep their tabs in every split, their undo
    /// and carets: each is saved first, so what moves is what the editor shows. The folders over its new place are made where
    /// they are not there. Null when it moved, else why not, with nothing moved.</summary>
    public Words? MoveFile(string from, string to) => MoveFile(from, to, out _);

    /// <summary>Moves a file or folder as <see cref="MoveFile(string, string)"/> does, <paramref name="made"/> the move as
    /// <see cref="Moved"/> told it, null when nothing moved.</summary>
    public Words? MoveFile(string from, string to, out FileMove? made)
    {
        made = null;
        string source = PathNames.Canonical(from);
        List<OpenDocument> moving = [.. documents.Where(d => PathNames.Within(d.Path, source))];
        foreach (OpenDocument document in moving)
        {
            if (document.IsModified && TrySave(document) is not null)
            {
                return EditorWords.SavedBeforeMove(document.Name);
            }
        }
        bool free = !Path.Exists(to);
        IReadOnlyList<string> missing = CommandHistory.NotThere(Path.GetDirectoryName(Path.GetFullPath(to))!);
        try
        {
            if (missing.Count > 0)
            {
                Directory.CreateDirectory(missing[^1]);
            }
            if (Directory.Exists(from))
            {
                Directory.Move(from, to);
            }
            else
            {
                File.Move(from, to);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (free && File.Exists(from) && File.Exists(to))
            {
                TakeAwayHalf(to);
            }
            LandedFiles.TakeAwayEmpty(missing);
            return RefusedException.Of(error);
        }
        made = new FileMove(source, PathNames.Canonical(to), moving);
        Relocate(made, Moved);
        return null;
    }

    /// <summary>Deletes what a refused move left where nothing was: on Linux .NET links a file at its new place before it takes the old one away,
    /// and leaves both where it may not.</summary>
    private static void TakeAwayHalf(string made)
    {
        try
        {
            File.Delete(made);
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"A move that was refused left {made}: {kept.Message}");
        }
    }

    /// <summary>Open files under a folder another program moved or renamed (mv, git mv, Finder) follow it, each that the
    /// new place holds as it was last loaded or saved: its tab, carets, edits and undo stay, under its new path.</summary>
    public void FollowMove(string from, string to)
    {
        List<OpenDocument> moving = [.. documents.Where(d => PathNames.IsUnder(d.Path, from) && d.IsSavedAt(PathNames.Moved(d.Path, from, to)))];
        if (moving.Count > 0)
        {
            Relocate(new FileMove(from, to, moving), Followed);
        }
    }

    /// <summary>An open file another program renamed in letter case alone where names ignore case: the same file, which
    /// takes its new spelling whatever its text, its tab, carets, edits and undo staying.</summary>
    public void FollowSpelling(OpenDocument document, string spelled) => Relocate(new FileMove(document.Path, spelled, [document]), Followed);

    private void Relocate(FileMove move, EventHandler<FileMove>? told)
    {
        foreach (OpenDocument document in move.Documents)
        {
            document.MoveTo(PathNames.Moved(document.Path, move.From, move.To));
            FollowVolume(document);
        }
        told?.Invoke(this, move);
        NamesChanged?.Invoke(this, EventArgs.Empty);
        TitleWindows();
        if (Active is { } shown && move.Documents.Contains(shown))
        {
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Saves text, keeping edits on failure or a disk conflict: null once written, else why not. Assets need no
    /// save and never reach serialization.</summary>
    /// <param name="asked">The person's own Save, which makes a folder moved or deleted elsewhere again.</param>
    private Words? TrySave(OpenDocument document, bool overDisk = false, bool asked = false)
    {
        if (document.Asset is not null)
        {
            return null;
        }
        if (!asked && LeftBehind.ContainsKey(document))
        {
            Words gone = new FolderGoneException(Path.GetDirectoryName(document.Path)!).Why;
            SaveFailed?.Invoke(this, EditorWords.CouldNotBeSaved(document.Name, gone));
            return gone;
        }
        // Over what another program holds only as the person asked, or let it (ClearAsync).
        if (!writtenOver.Remove(document.Path) && !asked && HeldElsewhere(document.Path) is { } elsewhere)
        {
            return elsewhere.Said;
        }
        if (!overDisk && document.ChangedOnDisk())
        {
            SaveConflicted?.Invoke(this, document);
            return EditorWords.ChangedOnDisk;
        }
        try
        {
            // The carets of the editor showing it, whose lines keep the whitespace a save would trim.
            EditorGroup? showing = activeGroup.Has(document) ? activeGroup : AllGroups.FirstOrDefault(g => g.Has(document));
            document.Save(showing?.SelectionsOf(document), makeFolder: asked, overDisk: overDisk);
            LeftBehind.Remove(document);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SaveFailed?.Invoke(this, EditorWords.CouldNotBeSaved(document.Name, RefusedException.Of(error)));
            return RefusedException.Of(error);
        }
    }

    /// <summary>The main window's splits, each group's tabs with their carets and the one shown, for the folder to open
    /// on next time; the editor windows' are <see cref="CaptureWindows"/>.</summary>
    public EditorLayout Capture()
    {
        activeGroup.Keep();
        return Capture(main.Root, main.Current);
    }

    private EditorLayout Capture(EditorFrame.Node node, EditorGroup current)
    {
        if (node is EditorFrame.SplitNode split)
        {
            return new EditorLayout
            {
                Split = split.Orientation == Orientation.Horizontal ? "right" : "down",
                Ratio = split.Ratio,
                First = Capture(split.First, current),
                Second = Capture(split.Second, current),
            };
        }
        EditorGroup group = ((EditorFrame.Leaf)node).Group;
        // A diff's tab is not kept: what it compared may be gone by the next time, and the folder opens on its files.
        List<EditorTab> kept = [.. group.Tabs.Where(t => !t.Document.OfNoFile)];
        (List<KeptTab> tabs, int shown) = WithWaiting(group, [.. kept.Select(t =>
        {
            TextPosition caret = t.Document.Text.Snapshot.GetPosition(Math.Min(group.SelectionsOf(t.Document).Primary.Caret, t.Document.Text.Snapshot.Length));
            return new KeptTab(t.Document.Path, caret.Line, caret.Column) { Pinned = t.IsPinned, ToRead = toRead.Contains(t.Document) };
        })], Math.Max(0, kept.FindIndex(t => t.Document == group.Active)));
        return new EditorLayout { Tabs = tabs, Shown = shown, Current = group == current };
    }

    /// <summary>Opens what a folder kept: the main window's splits and the editor windows where they stood, each group's
    /// tabs with their carets and the one shown. A file gone from disk is left out, and a group left with none goes, a window
    /// with it; one on a share comes once its host answers, and only where the person opened it (<paramref name="persons"/>).
    /// The main window's tabs open before it stay, after the folder's in its current group, the one shown still in front.</summary>
    public void Restore(EditorLayout? layout, IReadOnlyList<KeptEditorWindow>? windows = null, Func<string, bool>? persons = null)
    {
        ForgetWaiting();
        LookAhead([layout, .. (windows ?? []).Select(w => w.Editors)], persons ?? (_ => false));
        List<EditorGroup> before = [.. main.Groups];
        OpenDocument? front = before.Contains(activeGroup) ? activeGroup.Active : null;
        // Read before the kept tabs open, which may show one of these in a group of the folder's.
        List<(OpenDocument Document, bool Pinned, SelectionSet Selections, Vector Scroll)> open =
            [.. before.SelectMany(g => g.Tabs.Select(t => (t.Document, t.IsPinned, g.SelectionsOf(t.Document), g.ScrollOf(t.Document))))];
        bool restored = false;
        if (layout is not null && Restore(layout, out EditorGroup? current) is { } tree)
        {
            // The groups left go: nothing of theirs may keep showing or following a file.
            foreach ((EditorGroup group, OpenDocument document) in before.SelectMany(g => g.Tabs.Select(t => (g, t.Document))).ToList())
            {
                group.Remove(document);
            }
            activeGroup.IsCurrent = false;
            main.Root = tree;
            activeGroup = current ?? main.Groups.First();
            main.Current = activeGroup;
            activeGroup.IsCurrent = true;
            foreach ((OpenDocument document, bool pinned, SelectionSet selections, Vector scroll) in open)
            {
                if (!main.Groups.Any(g => g.Has(document)))
                {
                    activeGroup.Add(document, activeGroup.Tabs.Count, pinned);
                    activeGroup.Remember(document, selections, scroll);
                }
            }
            if (front is not null && main.Groups.FirstOrDefault(g => g.Has(front)) is { } showing)
            {
                showing.Show(front);
                activeGroup.IsCurrent = false;
                activeGroup = showing;
                main.Current = showing;
                showing.IsCurrent = true;
            }
            Rebuild(main);
            activeGroup.Editor.Focus();
            restored = true;
        }
        restored |= RestoreWindows(windows ?? []);
        if (restored)
        {
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
        LookForWaiting();
    }

    private EditorFrame.Node? Restore(EditorLayout kept, out EditorGroup? current)
    {
        current = null;
        if (kept.Split is { } direction && kept.First is { } firstKept && kept.Second is { } secondKept)
        {
            EditorFrame.Node? first = Restore(firstKept, out EditorGroup? inFirst);
            EditorFrame.Node? second = Restore(secondKept, out EditorGroup? inSecond);
            current = inFirst ?? inSecond;
            // A side whose files are all waited for keeps its place beside one that shows something.
            if ((first ?? second) is { } shows && shows.Groups.Any(g => g.Tabs.Count > 0))
            {
                first ??= AwaitedLeaf(firstKept);
                second ??= AwaitedLeaf(secondKept);
            }
            return first is null ? second : second is null ? first
                : new EditorFrame.SplitNode(direction == "down" ? Orientation.Vertical : Orientation.Horizontal, first, second) { Ratio = Math.Clamp(kept.Ratio, 0.05, 0.95) };
        }
        EditorGroup group = NewGroup();
        OpenDocument? shown = null;
        TextPosition shownAt = default;
        foreach ((KeptTab tab, int index) in (kept.Tabs ?? []).Select((t, i) => (t, i)))
        {
            ShareFound? found = null;
            if (looks.TryGetValue(tab, out Task<ShareFound>? look) && !(look.IsCompletedSuccessfully && (found = look.Result).Answer != ShareAnswer.Unreached))
            {
                waitingTabs.Add(new WaitingTab(tab, group, kept.Tabs!.Take(index).Select(t => t.Path).ToHashSet(PathNames.Comparer), index == kept.Shown, look));
                continue;
            }
            if ((found is not null ? Taken(found) : FoundPaths.Askable(tab.Path) ? Load(tab.Path) : null) is not { } document)
            {
                continue;
            }
            if (tab.ToRead)
            {
                toRead.Add(document);
            }
            group.Add(document, group.Tabs.Count, tab.Pinned);
            TextPosition at = new(Math.Clamp(tab.Line, 0, document.Text.Snapshot.LineCount - 1), Math.Max(0, tab.Column));
            group.Remember(document, SelectionSet.Single(document.Text.Snapshot.GetOffset(at)));
            if (index == kept.Shown || shown is null)
            {
                (shown, shownAt) = (document, at);
            }
        }
        if (shown is null)
        {
            return null;
        }
        group.Show(shown);
        group.Editor.GoTo(shownAt);
        current = kept.Current ? group : null;
        return new EditorFrame.Leaf(group);
    }

    /// <summary>A file's document, open already or loaded as text, a workbook, an asset now (still decoding) or, when
    /// <paramref name="asBytes"/>, a binary file's bytes; null when it cannot be loaded.</summary>
    private OpenDocument? Load(string path, bool asBytes = true)
    {
        string full = PathNames.Canonical(path);
        if (Find(full) is { } open)
        {
            return open;
        }
        try
        {
            return LoadNew(full, asBytes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A file not open read from disk and opened with no tab; the file system's exception when it cannot be read.</summary>
    private OpenDocument LoadNew(string full, bool asBytes)
    {
        OpenDocument document = OpenDocument.Load(full, asBytes, ParseOptions(full));
        Arrive(document);
        return document;
    }

    /// <summary>A file read takes its place among the open ones, before any tab shows it.</summary>
    private void Arrive(OpenDocument document)
    {
        document.PreviewFailed += OnPreviewFailed;
        document.Clashed += (_, _) => SaveConflicted?.Invoke(this, document);
        document.BecameOther += (_, _) => OpenAnew(document);
        FollowVolume(document);
        Opened?.Invoke(this, document);
        documents.Add(document);
    }

    /// <summary>A file that became binary on the disk, or text again, closes and opens anew as what it is now, its tabs where they stood;
    /// what was typed in it goes, as the disk's was asked for over it.</summary>
    private void OpenAnew(OpenDocument document)
    {
        if (!documents.Contains(document))
        {
            return;
        }
        (EditorGroup Group, int Index, bool Pinned, bool Shown)[] stood =
            [.. AllGroups.Where(g => g.Has(document)).Select(g => (g, g.Tabs.TakeWhile(t => t.Document != document).Count(), g.IsPinned(document), g.Active == document))];
        document.Text.MarkSaved();
        Close(document, forGood: true);
        if (stood.Length == 0 || Load(document.Path) is not { } now)
        {
            return;
        }
        foreach ((EditorGroup group, int index, bool pinned, bool shown) in stood)
        {
            EditorGroup at = FrameOf(group) is null ? activeGroup : group;
            if (!at.Has(now))
            {
                at.Add(now, index, pinned);
            }
            if (shown)
            {
                at.Show(now);
            }
        }
        Refresh();
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>An asset whose first decode failed closes, its tabs with it, as a file that could not be read never
    /// opens, and the window says why.</summary>
    private void OnPreviewFailed(object? sender, Words why)
    {
        if (sender is OpenDocument document && documents.Contains(document))
        {
            Close(document, forGood: true);
            OpenFailed?.Invoke(this, why);
        }
    }

    /// <summary>Closes every file, those held too, each saved first, and every diff's tab; false when a file could not be
    /// saved, and stays open, those after it too unless <paramref name="keepUnsaved"/>, their folder gone, when each that
    /// could be saved closes. The editor windows go with their last tabs, and the tabs Reopen Closed Tab had, which were
    /// the folder's.</summary>
    public bool CloseAll(bool keepUnsaved = false)
    {
        ClosingAll = true;
        ForgetWaiting();
        try
        {
            foreach (OpenDocument table in AllGroups.SelectMany(g => g.Tabs).Select(t => t.Document).Where(d => d.DatabaseTab is not null).Distinct().ToList())
            {
                Close(table, forGood: true);
            }
            foreach (OpenDocument diff in Diffs)
            {
                Close(diff, forGood: true);
            }
            bool all = true;
            foreach (OpenDocument document in documents.ToList())
            {
                all &= Close(document, forGood: true);
                if (!all && !keepUnsaved)
                {
                    return false;
                }
            }
            closedTabs.Clear();
            return all;
        }
        finally
        {
            ClosingAll = false;
        }
    }

    /// <summary>Its window has closed: each open file, held ones too, lets go of its colours and folds as a closed file does
    /// (<see cref="OpenDocument.Close"/>), a parse under way among them, as nothing draws them again. The window's close
    /// saved and kept them first, so nothing else is done to them.</summary>
    public void LetGoOfFiles()
    {
        ForgetWaiting();
        foreach (OpenDocument document in documents)
        {
            FollowVolume(document, open: false);
            document.Close();
        }
    }

    /// <summary>Whether a group's window of editors is split, so Unsplit has something to join.</summary>
    public bool IsSplit(EditorGroup group) => (FrameOf(group)?.Groups.Count() ?? 0) > 1;

    /// <summary>Next Split (1) or Previous Split (-1): the group <paramref name="step"/> places on from the active one among
    /// its window's splits, round at the ends, made the one worked in, with the keys; false where that window is not split.</summary>
    public bool StepSplit(int step)
    {
        List<EditorGroup> splits = [.. FrameOf(activeGroup)?.Groups ?? []];
        if (splits.Count < 2)
        {
            return false;
        }
        EditorGroup next = splits[(((splits.IndexOf(activeGroup) + step) % splits.Count) + splits.Count) % splits.Count];
        SetActiveGroup(next);
        next.FocusShown();
        return true;
    }

    /// <summary>Unsplit: the split a group is in goes, the tabs of the other side joining the group's after its own,
    /// each with its carets and pin; with <paramref name="all"/> (Unsplit All) every split of its window goes
    /// so.</summary>
    public void Unsplit(EditorGroup group, bool all)
    {
        if (FrameOf(group) is not { } frame || !IsSplit(group))
        {
            return;
        }
        EditorFrame.Node joined = all ? frame.Root : Sides(frame.Root, group) ?? frame.Root;
        foreach (EditorGroup other in joined.Groups.Where(g => g != group).ToList())
        {
            other.Keep();
            foreach (EditorTab tab in other.Tabs.ToList())
            {
                if (!group.Has(tab.Document))
                {
                    group.Add(tab.Document, group.Tabs.Count, tab.IsPinned);
                    group.Remember(tab.Document, other.SelectionsOf(tab.Document), other.ScrollOf(tab.Document));
                }
                other.Remove(tab.Document);
            }
        }
        frame.Root = frame.Root.Replace(joined, new EditorFrame.Leaf(group));
        frame.Current = group;
        Rebuild(frame);
        SetActiveGroup(group);
        Collapse();
        if (group.Active is not null)
        {
            group.Editor.Focus();
        }
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The split whose one side holds a group's leaf: what Unsplit joins.</summary>
    private static EditorFrame.Node? Sides(EditorFrame.Node node, EditorGroup group) => node is EditorFrame.SplitNode split
        ? split.First is EditorFrame.Leaf first && first.Group == group || split.Second is EditorFrame.Leaf second && second.Group == group
            ? split
            : Sides(split.First, group) ?? Sides(split.Second, group)
        : null;

    /// <summary>The next tab of the active group (or previous, for a negative step), wrapping at the ends.</summary>
    public void Cycle(int step)
    {
        activeGroup.Cycle(step);
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Drop(EditorFrame frame, EditorGroup from, OpenDocument document, Point at)
    {
        if (Target(frame, at) is not { } target)
        {
            // A tool window's tab docks where it was let go, as its icon's drag docks it.
            if (document.Tool is { } tool && TopLevel.GetTopLevel(frame.Surface) is not null)
            {
                ToolTabDropped?.Invoke(this, (tool, frame.Surface.PointToScreen(at)));
                return;
            }
            // Out of every window's editors: a window of its own where it was let go, its tab under the pointer.
            if (TopLevel.GetTopLevel(frame.Surface) is not null)
            {
                Detach(from, document, frame.Surface.PointToScreen(at - TabGrip));
            }
            return;
        }
        switch (target.Place)
        {
            case DropPlace.Strip:
                Move(from, document, target.Group, target.Index);
                break;
            case DropPlace.Middle:
                Move(from, document, target.Group);
                break;
            default:
                // A tab dropped on its own group's edge, the group's only tab, has nothing to split from.
                if (target.Group == from && from.Tabs.Count == 1)
                {
                    return;
                }
                bool across = target.Place is DropPlace.Left or DropPlace.Right;
                bool before = target.Place is DropPlace.Left or DropPlace.Top;
                Split(target.Group, document, across ? Orientation.Horizontal : Orientation.Vertical, move: target.Group == from, before);
                if (target.Group != from)
                {
                    from.Remove(document);
                    Collapse();
                }
                break;
        }
        if (target.Frame != frame)
        {
            Raise(target.Frame);
        }
    }

    private enum DropPlace
    {
        Strip,
        Middle,
        Left,
        Right,
        Top,
        Bottom,
    }

    /// <summary>The place a tab dragged from a group of a frame is over, in the overlay of the window it would drop in: a line
    /// between the two tabs it would go between, or the part of a group it would take, by its name and the place's; none
    /// where it would stay. Out of the editors a tool window's tab is over the place it would dock in, and any other's place
    /// is a window yet to be made.</summary>
    private DropZone? ZoneAt(EditorFrame frame, EditorGroup from, OpenDocument document, Point at)
    {
        if (TopLevel.GetTopLevel(frame.Surface) is null)
        {
            return null;
        }
        if (Target(frame, at) is not { } target)
        {
            return document.Tool is { } tool ? ToolZoneAt?.Invoke(tool, frame.Surface.PointToScreen(at)) : new DropZone(null, DockingWords.DropIn(document.Titled, DockingWords.NewWindow));
        }
        if (target.Place == DropPlace.Strip)
        {
            return target.Group.LineAt(document, from, target.Index, target.Frame.Surface) is { } line ? line with { Overlay = target.Frame.Drop } : null;
        }
        if (target.Group == from && (target.Place == DropPlace.Middle || from.Tabs.Count == 1))
        {
            return null;
        }
        Words place = target.Place switch
        {
            DropPlace.Left => DockingWords.LeftHalf,
            DropPlace.Right => DockingWords.RightHalf,
            DropPlace.Top => DockingWords.TopHalf,
            DropPlace.Bottom => DockingWords.BottomHalf,
            _ => DockingWords.TheseTabs,
        };
        return new DropZone(target.Zone, DockingWords.DropIn(document.Titled, place), target.Frame.Drop);
    }

    /// <summary>Where a tool window's tab dragged out of the editors would dock, at a point on the screen, lit in the dock's
    /// own overlay; null where it would not.</summary>
    public Func<ToolTab, PixelPoint, DropZone?>? ToolZoneAt { get; set; }

    /// <summary>A tool window's tab let go out of the editors, at a point on the screen.</summary>
    public event EventHandler<(ToolTab Tool, PixelPoint At)>? ToolTabDropped;

    /// <summary>A tool window's tab dragged (true), or let go wherever it went (false).</summary>
    public event EventHandler<bool>? ToolTabDragging;

    /// <summary>Where a tab dragged from a frame and let go at a point (in its surface's coordinates) goes: into the
    /// editors under the point, the window it came from first, then the editor windows, then the main window, which the
    /// others may stand over; null over none of them.</summary>
    private (EditorFrame Frame, EditorGroup Group, DropPlace Place, int Index, Rect Zone)? Target(EditorFrame from, Point at)
    {
        if (TopLevel.GetTopLevel(from.Surface) is null)
        {
            return null;
        }
        PixelPoint screen = from.Surface.PointToScreen(at);
        foreach (EditorFrame frame in frames.OrderBy(f => f == from ? 0 : f.Window is not null ? 1 : 2).ToList())
        {
            if (TopLevel.GetTopLevel(frame.Surface) is not { IsVisible: true })
            {
                continue;
            }
            Point local = frame == from ? at : frame.Surface.PointToClient(screen);
            if (TargetIn(frame, local) is { } found)
            {
                return (frame, found.Group, found.Place, found.Index, found.Zone);
            }
        }
        return null;
    }

    /// <summary>Where in a frame a tab dropped at a point goes: onto a group's strip at a place, its middle, or one of its
    /// edges (the outer quarter), with the rectangle that lights up for it, in the frame's surface's coordinates.</summary>
    private static (EditorGroup Group, DropPlace Place, int Index, Rect Zone)? TargetIn(EditorFrame frame, Point at)
    {
        foreach (EditorGroup group in frame.Groups)
        {
            if (group.TranslatePoint(default, frame.Surface) is not { } origin)
            {
                continue;
            }
            Rect bounds = new(origin, group.Bounds.Size);
            if (!bounds.Contains(at))
            {
                continue;
            }
            Rect strip = group.TabsPlace == EditorTabsPlace.Top ? new Rect(origin, new Size(group.Bounds.Width, group.TabStrip.Bounds.Height))
                : group.TabStrip.TranslatePoint(default, frame.Surface) is { } placed ? new Rect(placed, group.TabStrip.Bounds.Size) : default;
            if (strip.Contains(at))
            {
                return (group, DropPlace.Strip, group.IndexAt(frame.Surface.TranslatePoint(at, group.TabStrip) ?? at), strip);
            }
            // The body is the group but its strip, across its top or down a side.
            Rect body = group.TabsPlace switch
            {
                EditorTabsPlace.Left => new Rect(strip.Right, bounds.Y, bounds.Right - strip.Right, bounds.Height),
                EditorTabsPlace.Right => new Rect(bounds.X, bounds.Y, strip.X - bounds.X, bounds.Height),
                _ => new Rect(bounds.X, strip.Bottom, bounds.Width, bounds.Bottom - strip.Bottom),
            };
            double x = (at.X - body.X) / body.Width;
            double y = (at.Y - body.Y) / body.Height;
            return x < 0.25 ? (group, DropPlace.Left, 0, body.WithWidth(body.Width / 2))
                : x > 0.75 ? (group, DropPlace.Right, 0, new Rect(body.X + (body.Width / 2), body.Y, body.Width / 2, body.Height))
                : y < 0.25 ? (group, DropPlace.Top, 0, body.WithHeight(body.Height / 2))
                : y > 0.75 ? (group, DropPlace.Bottom, 0, new Rect(body.X, body.Y + (body.Height / 2), body.Width, body.Height / 2))
                : (group, DropPlace.Middle, 0, body);
        }
        return null;
    }

    private EditorGroup NewGroup()
    {
        EditorGroup group = new(this) { IsCurrent = false, TabsPlace = tabsPlace };
        group.Editor.SelectionChanged += (_, _) =>
        {
            if (group == activeGroup)
            {
                CaretMoved?.Invoke(this, EventArgs.Empty);
            }
        };
        foreach (Action<CodeEditor> hook in editorHooks)
        {
            hook(group.Editor);
        }
        return group;
    }

    private EditorFrame NewFrame(EditorFrame.Node root, EditorGroup current, Control? empty = null)
    {
        EditorFrame frame = new(root, current, ZoneAt, Drop, empty);
        frame.TabDrag.DraggingChanged += (_, e) =>
        {
            if (e.Item.Document.Tool is not null)
            {
                ToolTabDragging?.Invoke(this, e.Dragging);
            }
        };
        frames.Add(frame);
        return frame;
    }

    /// <summary>Groups left with no tab go (all but the main window's last), their neighbours taking their room, and an
    /// editor window left with none goes with them.</summary>
    private void Collapse()
    {
        EditorFrame worked = ActiveFrame;
        foreach (EditorFrame frame in frames.ToList())
        {
            if (frame.Window is { } window && frame.IsEmpty && !frame.Groups.Any(Awaited))
            {
                frames.Remove(frame);
                // Closed by the person, it is closing already.
                if (!frame.Closing)
                {
                    window.CloseQuietly();
                }
                continue;
            }
            bool changed = false;
            foreach (EditorGroup empty in frame.Groups.Where(g => g.Tabs.Count == 0 && !Awaited(g)).ToList())
            {
                if (frame.Groups.Count() > 1)
                {
                    frame.Root = frame.Root.Without(empty) ?? frame.Root;
                    changed = true;
                }
            }
            if (changed)
            {
                frame.Rebuild();
            }
            if (!frame.Groups.Contains(frame.Current))
            {
                frame.Current = frame.Groups.FirstOrDefault(g => g.Active is not null) ?? frame.Groups.First();
            }
        }
        if (FrameOf(activeGroup) is null)
        {
            // The active group went: the one last worked in in its window takes its place, the main window's if that went too.
            EditorFrame front = frames.Contains(worked) ? worked : main;
            activeGroup.IsCurrent = false;
            activeGroup = front.Current;
            activeGroup.IsCurrent = true;
            if (activeGroup.Active is not null)
            {
                activeGroup.Editor.Focus();
            }
        }
        Refresh();
    }

    private void Rebuild(EditorFrame frame)
    {
        frame.Rebuild();
        Refresh();
    }

    private void Refresh()
    {
        emptyState.IsVisible = main.IsEmpty;
        TitleWindows();
    }
}

/// <summary>A file or folder that moved on disk (both paths canonical), and the open files that went with it.</summary>
public sealed record FileMove(string From, string To, IReadOnlyList<OpenDocument> Documents);

/// <summary>A tab's menu as it opens: the tab (its group and file) and the menu to fill.</summary>
public sealed record TabMenu(EditorGroup Group, OpenDocument Document, ContextMenu Menu);

/// <summary>What a person does with a text typed in a file and never saved: puts it back in the editor, compares it with the
/// file now, or is told of it no more.</summary>
public enum UnsavedAnswer
{
    PutBack,
    Compare,
    Hide,
}
