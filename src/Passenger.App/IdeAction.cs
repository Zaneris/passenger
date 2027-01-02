using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.App.Debugging;
using Passenger.App.Docking;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Where a menu lists an action: the menu's path from the menu bar ("Git", "Navigate/Bookmarks"), the run of
/// items between two separators it is in, and its place in that run.</summary>
public sealed record MenuPlace(string Path, int Group, int Order);

/// <summary>One of the window's actions, declared once by the feature it belongs to: its id (what keymaps bind and agents
/// name), its title and group as Find Action lists it, where the menus list it, what it does, and whether it can run
/// where it is asked to. Its keys, its menu items, Find Action and an agent's ide_action all run it the same way. Its title
/// and its group are a resource's words (ActionTitles, keyed by its id's name in <see cref="AppActions"/>, and
/// ActionGroups), said in the person's language where the window shows them and in English to an agent.</summary>
public sealed record IdeAction(string Id, Words Title, Words Group, Action<ActionContext> Run)
{
    /// <summary>Null when it can run in this context, else why not in words for the status bar and an agent ("No file is
    /// open"). Its menu items are disabled and Find Action greys it while it says why not.</summary>
    public Func<ActionContext, Words?> WhyNot { get; init; } = _ => null;

    public IReadOnlyList<MenuPlace> Menus { get; init; } = [];

    /// <summary>Whether Find Action lists it in the order of its menu's run among the others of that run so marked, in the
    /// places their titles give them all (Open Solution, Open Folder and Open File, as the File menu lists them).</summary>
    public bool KeepsMenuOrder { get; init; }

    /// <summary>Its title in a menu opened where it would run, when that says more than <see cref="Title"/> (Unpin Tab on
    /// a pinned tab, Close on a tab's own menu); Find Action lists it by its title.</summary>
    public Func<ActionContext, Words>? TitleIn { get; init; }

    /// <summary>For an action that turns something on and off (Soft-Wrap), whether it is on where it would run: its
    /// menu item shows a check then.</summary>
    public Func<ActionContext, bool>? IsChecked { get; init; }

    /// <summary>The setting it changes (a property's name of <see cref="Settings.AppSettings"/>), where the repository the window's
    /// folder is in may set it: the action greys while it does, as changing the person's own would do nothing there.</summary>
    public string? Sets { get; init; }

    /// <summary>Whether its keys run it while the terminal has them; every other key there is the shell's.</summary>
    public bool FromTerminal { get; init; }

    /// <summary>An editor's own action (a movement, typing, the clipboard): its keys run it only in the editor with the
    /// keys, and anywhere else go on to whatever has them; a menu runs it where the keys are, a text box included.</summary>
    public bool InEditor { get; init; }

    /// <summary>Other names Find Action finds it by, such as an older name a person may still type (Split Vertically
    /// for Split Right).</summary>
    public IReadOnlyList<string> Words { get; init; } = [];

    /// <summary>Names of what it shows that Find Action finds it by too, in the language in force and in English: a tool
    /// window's tabs (the Git window's Log).</summary>
    public IReadOnlyList<Words> Shows { get; init; } = [];

    /// <summary>The action whose work this one starts, which <see cref="ActionWork"/> holds it under while it works: its own
    /// unless it shares another's (Rebuild Solution is a build, as Build Solution is).</summary>
    public string? Works { get; init; }

    /// <summary>The id its work is held under.</summary>
    public string WorkId => Works ?? Id;

    /// <summary>For an action whose keys are another's where it applies, one key running two actions told apart by
    /// where it is pressed (the Explorer's Compare Files takes the editor's Duplicate keys in Visual Studio's keymap):
    /// that action, whose keys its menu items and Find Action show. Null with keys of its own, or none.</summary>
    public Func<string?>? KeysOf { get; init; }

    public bool CanRun(ActionContext context) => WhyNot(context) is null;

    /// <summary>Its title in a menu opened in this context.</summary>
    public Words TitleWhere(ActionContext context) => TitleIn?.Invoke(context) ?? Title;

    /// <summary>Its title without the "…" that says it asks more: what titles the popup it opens (Go to Region, VCS Operations).</summary>
    public Words PlainTitle => Title.TrimmedEnd('…');
}

/// <summary>What one of the window's actions does on a row of a tool window's, and why it can't now; null where it can.</summary>
public sealed record RowAct(Action Run, Words? WhyNot);

/// <summary>Where an action runs: the tab shown and the file it is, its caret, the expression there, what has the keys (an
/// editor, a text box, a tool window and the row chosen in it), and the debugger's state. Made as the action is asked
/// for, before a menu or popup takes the keys.</summary>
public sealed class ActionContext(OpenDocument? shown, CodeEditor editor, object? focused, ToolWindow? toolWindow, DebugState? debugging)
{
    private string? symbol;
    private bool symbolRead;

    /// <summary>What the active editor's tab shows, a tab of no file too (<see cref="OpenDocument.OfNoFile"/>: a diff's, a
    /// tool window's, DB Deck's table or diagram), which only an action on the tab itself or on what such a tab shows asks
    /// for; null with none open.</summary>
    public OpenDocument? Shown => shown;

    /// <summary>The file the active editor shows, as <see cref="Editors.EditorArea.ActiveFile"/> names it: null with none
    /// open or a tab of no file shown.</summary>
    public OpenDocument? File => shown is { OfNoFile: false } file ? file : null;

    /// <summary>The active editor, which shows <see cref="File"/>.</summary>
    public CodeEditor Editor => editor;

    public TextPosition Caret => editor.CaretPosition;

    /// <summary>Why an action changing what is shown greys while its editor refuses changes, in Refusals' words (<see
    /// cref="OpenDocument.ReadOnlyWhy"/>); null while it takes them, or nothing is shown.</summary>
    public Words? ReadOnlyWhy => editor.IsReadOnly ? shown?.ReadOnlyWhy : null;

    /// <summary>The selection, or the name at the caret with what it is a member of ("order.Total"), as the debugger
    /// evaluates it; null with neither.</summary>
    public string? Symbol
    {
        get
        {
            if (!symbolRead)
            {
                symbolRead = true;
                symbol = File is null ? null : SymbolAt(editor);
            }
            return symbol;
        }
    }

    /// <summary>The element with the keys, in the window in front.</summary>
    public object? Focused => focused;

    /// <summary>The tool window with the keys, if one has them.</summary>
    public ToolWindow? ToolWindow => toolWindow;

    /// <summary>Whether what acts on the code at the caret is asked of it here, the one rule for every such action however it is
    /// asked for: the code's editor has the keys, or nothing in the IDE's own window has. Any other place with them is what the
    /// person means (a row, a field, a preview, a dialog), so a list or view made later never falls through to the code.</summary>
    public bool OnCode => focused switch
    {
        null => toolWindow is null,
        CodeEditor keyed => keyed == editor,
        TopLevel window => HoldsCode(window),
        _ => false,
    };

    /// <summary>Whether Undo and Redo reach the edits of the file shown: asked of its code, or in its window outside every tool
    /// window, as in its preview. In a tool window or a dialog they take the window's commands alone.</summary>
    public bool StepsFile => OnCode || toolWindow is null && focused is Visual inside && TopLevel.GetTopLevel(inside) is { } window && HoldsCode(window);

    private bool HoldsCode(TopLevel window) => window is MainWindow || window.IsVisualAncestorOf(editor);

    /// <summary>Why what acts on the code at the caret greys here, none being open or the keys elsewhere, naming the tool window
    /// with them; null where it is asked of the code (<see cref="OnCode"/>).</summary>
    public Words? WhyNotOnCode => OnCode ? shown is null ? Refusals.NoFile : null : File is null ? Refusals.NoFile : toolWindow is { } window ? Refusals.KeysInWindow(window.Title) : Refusals.KeysNotInCode;

    /// <summary>What is chosen in the tool window with the keys (its rows, as that window gives them), or null.</summary>
    public object? Row => toolWindow?.Chosen?.Invoke();

    private readonly IReadOnlyList<string>? files;

    /// <summary>The files the rows with the keys name (<see cref="ListActs.Files"/>), or whose menu this is, which an action on a
    /// file acts on in place of the file shown: none where a row naming none is chosen; null where no such list has the keys.</summary>
    public IReadOnlyList<string>? Files
    {
        get => files ?? ListKeys.FilesNamed(focused);
        init => files = value;
    }

    /// <summary>The debugged program's state, or null while nothing is debugged.</summary>
    public DebugState? Debugging => debugging;

    /// <summary>The tab whose own menu this is, which the tab actions act on in place of the one the active group shows.</summary>
    public (Editors.EditorGroup Group, OpenDocument File)? Tab { get; init; }

    /// <summary>The Explorer's row whose own menu this is, which the Explorer's actions act on in place of the one chosen
    /// there.</summary>
    public Explorer.ExplorerNode? ExplorerRow { get; init; }

    /// <summary>Asked in a file's own menu, whose submenus name what their items leave out (Terminal under Open In).</summary>
    public bool InFileMenu { get; init; }

    /// <summary>The .NET service of a run whose gutter menu this is, which the service actions act on in place of the one
    /// chosen in the Containers or Aspire window.</summary>
    public Run.ChosenService? Service { get; init; }

    /// <summary>The run configuration a gutter icon's menu launches, which Run, Debug and Profile of the program at hand
    /// launch in place of the Explorer row's or the open file's.</summary>
    public Run.RunConfiguration? Configuration { get; init; }

    /// <summary>The request of an .http file whose gutter menu this is, with its file as the editor has it, which Test
    /// Request sends in place of the one chosen in the Endpoints window.</summary>
    public (Endpoints.EndpointRequest Request, Endpoints.HttpFile File)? Request { get; init; }

    /// <summary>Asked for by an agent (ide_action), not the person: the action shows what it shows without the person's
    /// keys, and brings no window forward.</summary>
    public bool ByAgent { get; private init; }

    /// <summary>Asked for by its shortcut, not chosen from a menu or a list: a window's, pressed in it, leaves it again
    /// (<see cref="Docking.ToolWindow.KeysLeave"/>).</summary>
    public bool ByKeys { get; private init; }

    /// <summary>The same place with a tool window's own button asking, which runs its action on that window without taking
    /// the keys.</summary>
    public ActionContext In(ToolWindow window) => Copy(window, ByAgent, ByKeys);

    /// <summary>The same place with an agent asking (<see cref="ByAgent"/>).</summary>
    public ActionContext ForAgent() => Copy(toolWindow, byAgent: true, byKeys: false);

    /// <summary>The same place with a shortcut asking (<see cref="ByKeys"/>).</summary>
    public ActionContext ForKeys() => Copy(toolWindow, ByAgent, byKeys: true);

    private ActionContext Copy(ToolWindow? window, bool byAgent, bool byKeys) => new(shown, editor, focused, window, debugging)
    {
        Tab = Tab,
        ExplorerRow = ExplorerRow,
        Files = files,
        InFileMenu = InFileMenu,
        Service = Service,
        Configuration = Configuration,
        Request = Request,
        ByAgent = byAgent,
        ByKeys = byKeys,
    };

    private static string? SymbolAt(CodeEditor editor)
    {
        Selection primary = editor.Selections.Primary;
        TextSnapshot text = editor.Document.Snapshot;
        return !primary.IsEmpty ? text.GetText(primary.Start, primary.Length) : DebugController.ExpressionAt(text, primary.Caret);
    }
}
