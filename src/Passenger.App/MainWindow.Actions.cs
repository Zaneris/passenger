using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using E = Passenger.Editor.EditorActions;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The window's actions: the registry every feature adds its own to, where each runs (<see cref="Context"/>),
/// and the window's own (files, editing, navigation, building and running, tests, the editor tabs' and the tool
/// windows' frame). However an action is asked for, it runs through the registry, so one that cannot run says why.</summary>
public partial class MainWindow
{
    private ActionRegistry? actions;

    /// <summary>What the window's actions are doing that takes a while, which the toolbar's buttons and the status bar show:
    /// made with the window, before any session's controllers are given it.</summary>
    private readonly ActionWork work = new();

    /// <summary>The window's actions and its keymap.</summary>
    public ActionRegistry Actions => actions!;

    /// <summary>Runs an action by id, as its shortcut would: the IDE's wherever the keys are, an editor's where they are
    /// (the active editor, else the text box with them). False for an id no action has, or one that cannot run here.</summary>
    public bool Perform(string action) => actions!.Run(action) is null;

    /// <summary>Runs an action a person asked for (its keys, a menu item, Find Action, a tool window's button), in the
    /// context made as they asked: one that cannot run here says why in the status bar, with the way on where there is one
    /// (<see cref="RefusalPlace"/>). What is typed in place is made first (<see cref="TakeTyped"/>), for a save, a build or a
    /// run to have it; where it can't be, why is said and the action waits to be asked again, but a save, which writes the rest.</summary>
    private bool Request(string action, ActionContext? context = null)
    {
        // Tab Order ends the numbering itself, which it would begin again once it was made.
        int before = lastRefusal.Count;
        // A step more of a design waits its turn there, on what is chosen as it is asked.
        if (action != A.FormTabOrder && actions![action] is { InEditor: false } asked && TakeTyped(steps: asked.Group != ActionGroups.Design) is { } making)
        {
            IdeErrors.Observe(RequestOnceMadeAsync(making, before, action, context));
            return true;
        }
        context ??= actions!.Context();
        action = ByPlace(action, context);
        if (RunAsked(action, context) is not { } why)
        {
            return true;
        }
        Refuse(why, RefusalPlace(action));
        return false;
    }

    private async Task RequestOnceMadeAsync(Task<bool> making, int before, string action, ActionContext? context)
    {
        bool made = await making;
        bool saves = action is A.Save or A.SaveAll;
        (int Count, Words? Why, StatusPlace? More) typed = lastRefusal;
        if (made || saves)
        {
            Request(action, context);
        }
        // Why what was typed was not taken stays said, over a save that found nothing else to write.
        if (saves && typed.Count != before && typed.Why is { } why)
        {
            Refuse(why, typed.More);
        }
    }

    /// <summary>Runs an action by id as Find Action runs its choice, where it is asked for now (a screenshot's
    /// <c>--click-name</c>): null once it has run, else why it could not.</summary>
    public Words? RunAsChosen(string action)
    {
        ActionContext context = actions!.Context();
        return RunAsked(ByPlace(action, context), context);
    }

    /// <summary>Runs an action in the context it was asked in, Go to Declaration from a diff's working side at the file
    /// (<see cref="FromDiff"/>): null once it has run, else why it could not.</summary>
    private Words? RunAsked(string action, ActionContext context) => actions!.Run(action, FromDiff(action, context) ?? context);

    /// <summary>The tool windows' buttons that run actions show those actions' work, as the toolbar's do.</summary>
    private void ShowActionWork()
    {
        foreach (Docking.ToolWindow tool in Dock.Windows)
        {
            if (tool.IsBuilt)
            {
                ActionButtons.ShowMarked(tool.Content, actions!);
            }
            else
            {
                tool.Built += (_, _) => ActionButtons.ShowMarked(tool.Content, actions!);
            }
        }
    }

    /// <summary>Runs an action's work held under its id: begun at once with its first stage, ended with the task, telling
    /// what <paramref name="run"/> says it came to; asked for again while it works, it says what is under way, or runs again
    /// while <paramref name="takesAgain"/> says so (<see cref="Working.TakesAgain"/>).</summary>
    private async Task WorkingAsync(string id, Words stage, Func<Task<(bool Succeeded, Words Said)>> run, bool stoppable = false, Func<bool>? takesAgain = null)
    {
        if (work.Begin(id, stage, stoppable) is not { } working)
        {
            status.Text = work.Busy(id);
            return;
        }
        working.TakesAgain = takesAgain;
        using (working)
        {
            (bool succeeded, Words said) = await run();
            working.Tell(succeeded, said);
        }
    }

    /// <summary>An action's work from its first moment, begun under its id saying its first stage, so an agent's ide_action
    /// waits for it, hears the popup or dialog it opens as it ends and what it tells; null, said in the status bar, while that
    /// work is under way already.</summary>
    private Working? BeginWork(string id, Words stage)
    {
        if (work.Begin(id, stage, stoppable: false) is { } begun)
        {
            return begun;
        }
        status.Text = work.Busy(id);
        return null;
    }

    /// <summary>Where an action asked for now runs: the file shown and its caret, what has the keys in the window its keys
    /// were pressed in, else the window in front (an editor window, a diff, a dialog, a floating tool window, this one), and
    /// the tool window it is in, and the debugger's state.</summary>
    private ActionContext Context()
    {
        TopLevel front = windowKeys.Pressing ?? Editors.InFront?.Window ?? OwnedWindows.LastOrDefault(w => w.IsActive) ?? this;
        // Another window in front with none of its parts holding the keys has them itself.
        object? focused = front.FocusManager?.GetFocusedElement() ?? (front == this ? null : front);
        if (focused == MenuButton)
        {
            // The menu's button has them only to open it.
            focused = null;
        }
        Docking.ToolWindow? tool = focused is Visual visual
            ? Dock.Windows.FirstOrDefault(w => w.IsBuilt && (w.Content == visual || w.Content.IsVisualAncestorOf(visual)))
            : null;
        return ContextAt(focused, tool);
    }

    /// <summary>Where an action runs with <paramref name="focused"/> taken as having the keys, in <paramref name="tool"/> (none:
    /// outside every tool window): the file shown and its caret, and the debugger's state; in a file's own menu
    /// (<paramref name="fileMenu"/>), on the files it is about where they are given.</summary>
    private ActionContext ContextAt(object? focused, Docking.ToolWindow? tool, bool fileMenu = false, IReadOnlyList<string>? files = null) =>
        new(Editors.Active, Editors.CodeEditor, focused, tool, session.Debug.IsDebugging ? session.Debug.Session?.State : null) { InFileMenu = fileMenu, Files = files };

    /// <summary>Where a tool window's buttons, row menu and keys ask for an action: on what is chosen in its <paramref
    /// name="view"/>, wherever the keys are, as a menu holds them while it runs one.</summary>
    private ActionContext ToolContext(string id, object? view) => ContextAt(view, Dock[id]);

    private Words? NeedsFolder(ActionContext _) => Folder is null ? Refusals.NoFolder : null;

    /// <summary>A folder open whose tests can run: with a .NET SDK where a run builds first, and with none where it does not,
    /// as GUT's tests of a game of GDScript alone.</summary>
    private Words? NeedsTestBuild(ActionContext context) => NeedsFolder(context) ?? Untrusted() ?? (WithoutSdk() is { } none && session.Tests.Builds ? none : null);

    /// <summary>Why nothing of the open folder's code runs: it is not trusted (<see cref="ProjectSession.Trusted"/>).</summary>
    private Words? Untrusted() => session.Folder is not null && !session.Trusted ? Refusals.Untrusted : null;

    /// <summary>Why an action asking the C# language server of the file shown cannot run: no file, or no server, as the folder
    /// is not trusted or has none (<see cref="ProjectSession.WhyNoCSharp"/>).</summary>
    private Words? NeedsCSharpServer(ActionContext context) => Refusals.NeedsFile(context)
        ?? (session.CSharp is not { } csharp ? session.WhyNoCSharp : csharp.For(context.File!) is null && !CSharp.GeneratedCode.IsCopy(context.File!.Path) ? Refusals.NotCSharp : null);

    /// <summary>Why an action working in a tool window that serves one kind of project cannot run: the window serves nothing
    /// in the open folder, in the words its own action greys with (<see cref="Docking.ToolWindow.Unserved"/>).</summary>
    private Words? Unserved([IdentifierOf(typeof(ToolWindowIds))] string window) => Dock[window].Unserved;

    /// <summary>What Expand All or Collapse All does in the tool window with the keys: its own where it declares either, else its
    /// tree's (<see cref="Docking.ToolWindow.TreeIn"/>); null where it has neither.</summary>
    private static Action? TreeAct(ActionContext context, Func<Docking.ToolWindow, Action?> own, Func<TreeList, Action> tree) => context.ToolWindow is not { } window ? null
        : window.CollapseAll is not null ? own(window) : window.TreeIn(context.Focused as Visual) is { } shown ? tree(shown) : null;

    /// <summary>Why Expand All or Collapse All cannot run: no tool window with rows to open or close has the keys.</summary>
    private static Words? NoTree(ActionContext context, Action? does, string verb) =>
        does is not null && context.ToolWindow?.TreeShown?.Invoke() != false ? null
        : context.ToolWindow is { } window ? WindowWords.NoRowsTo(window.Title, verb) : WindowWords.NoTreeHasKeys(verb);

    /// <summary>The filter or search Find's keys go to in the tool window with them, whichever window it is: the one of Find's
    /// keys showing in its view that the part with the keys is in (<see cref="SearchBox.FindingIn"/>); null where none shows.</summary>
    private static TextBox? FilterOf(ActionContext context) =>
        context.ToolWindow is { IsBuilt: true } window ? SearchBox.FindingIn(window.Content, context.Focused as Visual) : null;

    /// <summary>The database table shown among the editors, whose filter Find's keys go to while no tool window has them.</summary>
    private static Database.DatabaseTableTab? FilteredTable(ActionContext context) => context.ToolWindow is null ? context.Shown?.DatabaseTable : null;

    /// <summary>Find over the text with the keys wherever it stands (a console, a log, a test's output), else over the console the
    /// tool window with them shows (<see cref="ConsoleIn"/>), never one it doesn't, or the Terminal's scrollback and screen.</summary>
    private Editors.FindBar? ConsoleFind(ActionContext context) => TextWithKeys(context)?.Find
        ?? (context.ToolWindow?.Id == ToolWindowIds.Terminal ? TerminalPanel.Find : ConsoleIn(context.ToolWindow)?.Find);

    /// <summary>The text its own Find looks through that has the keys (<see cref="Editors.IFindsText"/>); null for none.</summary>
    private static Editors.IFindsText? TextWithKeys(ActionContext context) =>
        (context.Focused as Visual)?.GetSelfAndVisualAncestors().OfType<Editors.IFindsText>().FirstOrDefault();

    /// <summary>The console a tool window shows now; null while it shows none (its Telemetry, a container's files).</summary>
    private static ToolWindows.OutputView? ConsoleIn(Docking.ToolWindow? window) => window is not { IsBuilt: true, IsShown: true } ? null
        : window.Content.GetSelfAndVisualDescendants().OfType<ToolWindows.OutputView>().FirstOrDefault(console => console.IsEffectivelyVisible);

    /// <summary>The console Clear Console empties: the one with the keys, else the one the tool window with them shows, else, with the
    /// keys in none, the one the tool window that last had them shows; null where none is shown.</summary>
    private ToolWindows.OutputView? ConsoleToClear(ActionContext context) =>
        TextWithKeys(context) as ToolWindows.OutputView ?? ConsoleIn(context.ToolWindow ?? Dock.Active);

    /// <summary>Whether Clear Console is the Terminal's Clear Buffer there: it has the keys, or had them last.</summary>
    private bool ClearsTerminal(ActionContext context) => TextWithKeys(context) is null && terminal is not null
        && (context.ToolWindow ?? Dock.Active) is { Id: ToolWindowIds.Terminal, IsShown: true };

    /// <summary>The find bar Find Next and Find Previous, Find Word at Caret, Find in Selection and Incremental Search go on
    /// in: a console's with the keys, a diff window's, else the editors'.</summary>
    private Editors.FindBar FindGoesOn(ActionContext context) => ConsoleFind(context) ?? DiffWindowOf(context)?.Find ?? Editors.FindBar;

    /// <summary>Why the find bar's actions go nowhere: only the editors' bar is at hand, and it finds in nothing shown.</summary>
    private Words? WhyFindGoesNowhere(ActionContext context) =>
        ConsoleFind(context) is not null || DiffWindowOf(context) is not null ? null : NeedsFindBar(context);

    /// <summary>Why Find Word at Caret and Find in Selection go nowhere: as the find bar's other actions, or the keys are in
    /// the Terminal, whose Find looks for what is typed in it.</summary>
    private Words? WhyNotFindFromCaret(ActionContext context) =>
        ConsoleFind(context) is { SearchesTerminal: true } ? Refusals.TerminalFindsTyped : WhyFindGoesNowhere(context);

    /// <summary>Why Replace greys: the keys are in a console or the Terminal, whose text only its program writes, or in a
    /// tool window whose Find filters its list or goes to its search, or the editors' find bar finds in nothing shown.</summary>
    private Words? WhyNotReplace(ActionContext context) =>
        ConsoleFind(context) is not null ? Refusals.OutputReadOnly
        : FilterOf(context) is { } field ? SearchBox.Searches(field) ? Refusals.SearchReplacesNothing(context.ToolWindow!.Title) : Refusals.FilterReplacesNothing(context.ToolWindow!.Title)
        : DiffWindowOf(context) is not null ? null : NeedsFindBar(context);

    /// <summary>Why the editors' find bar finds in nothing shown: no file is shown, nor a diff's tab, whose sides it finds in
    /// (<see cref="Editors.EditorArea.FindBar"/>), or the file is a picture or a font, which holds no text.</summary>
    private static Words? NeedsFindBar(ActionContext context) => context.Shown?.Diff is not null ? null
        : context.File is { Asset: not null } ? Refusals.NeedsLines(context) : Refusals.NeedsFile(context);

    /// <summary>The diff of the diff window the keys are in (one of its own over the IDE's), whose Find is its own; null
    /// elsewhere, a diff's tab among them, whose Find is the editors'.</summary>
    private static Vcs.DiffView? DiffWindowOf(ActionContext context) =>
        context.Focused is Avalonia.Visual focused && Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<Vcs.DiffWindow>(focused, includeSelf: true) is { } window
            ? window.View : null;

    /// <summary>The scope of the rows chosen in the Explorer while it has the keys; null elsewhere, for the scope
    /// kept.</summary>
    private Workspace.SearchScope? ExplorerScope(ActionContext context) =>
        context.ToolWindow?.Id == ToolWindowIds.Explorer && Explorer.SelectedNodes is { Count: > 0 } rows ? ScopeOf(rows) : null;

    /// <summary>The toolbar's icon buttons, declared by the window's XAML, made the one icon button (ToolButtons), each
    /// kept where Tab reaches it, as the toolbar is a region the keys go through.</summary>
    private void GiveToolbarButtons()
    {
        ToolButtons.Give(MenuButton, IconKeys.Menu, WindowWords.MainMenuTip, keys: true);
        ToolButtons.Give(BuildButton, IconKeys.Build, ActionTitles.Build, keys: true);
        Give(RunButton, ProgramButton.Start(A.RunProgram, null), StyleClasses.ToolbarRun);
        Give(DebugButton, ProgramButton.Start(A.Debug, null), StyleClasses.ToolbarDebug);
        Give(ProfileButton, ProgramButton.Start(A.Profile, null));
        Give(PauseButton, ProgramButton.Pause(null));
        ToolButtons.Waits(ToolButtons.Give(HotReloadButton, IconKeys.HotReload, ActionTitles.ApplyHotReloadChanges, keys: true, mark: StyleClasses.ToolbarHotReload));
        Give(StopButton, ProgramButton.Stop(A.Stop, null), StyleClasses.ToolbarStop);
        ToolButtons.Give(SearchButton, IconKeys.Search, ActionTitles.GoToEverything, keys: true);
        ToolButtons.Give(SettingsButton, IconKeys.Settings, ActionTitles.ShowSettings.TrimmedEnd('…'), keys: true);
        ToolButtons.Give(BackButton, IconKeys.Back, ActionTitles.Back, keys: true);
        ToolButtons.Give(ForwardButton, IconKeys.Forward, ActionTitles.Forward, keys: true);

        static void Give(Button button, ProgramButton shows, [IdentifierOf(typeof(StyleClasses))] string? mark = null) =>
            ToolButtons.Give(button, shows.Icon, shows.Said, keys: true, mark: mark);
    }

    /// <summary>The buttons bound to the window's actions, the toolbar's and the Explorer's, greyed as their actions are,
    /// each tip saying why (<see cref="ActionButtons.Follow"/>): at once as what greys a bound action changes, the window's
    /// run, debugging, work, trust or configurations, which are seldom; and a frame after the caret or the file shown moves
    /// (<see cref="followCaret"/>), for Back and Forward's history, as every key moves the caret.</summary>
    private void FollowActionButtons()
    {
        if (actions is { } bound)
        {
            // First, so the button is never greyed as Pause a moment before it is Resume, which would take the keys from it.
            ShowPause(bound);
            ActionButtons.Follow(bound);
        }
    }

    /// <summary>The bound buttons followed a frame after the caret's or the file shown's move, so a key draws in its own frame.</summary>
    private FrameApart? followCaret;

    /// <summary>The window's own actions; each feature's partial or controller adds its own beside them.</summary>
    private void AddActions()
    {
        actions = new ActionRegistry(Context, () => keys.Keymap, work) { Refuses = action => ShareRefuses(action) ?? (action.Sets is { } setting ? SetByRepository(setting) : null) };
        actions.Work.Changed += (_, change) => GiveAotWay(change);
        Editors.Opened += (_, document) => document.Text.Changed += (_, change) => AotEdited(document.Path, change);
        Editors.Commands.Work = work;
        Dock.Actions = actions;
        Dock.Request = Request;
        foreach ((Button button, string id) in (ReadOnlySpan<(Button, string)>)[(BuildButton, A.Build), (RunButton, A.RunProgram), (DebugButton, A.Debug),
            (ProfileButton, A.Profile), (HotReloadButton, A.ApplyHotReloadChanges), (PauseButton, A.Pause), (StopButton, A.Stop), (SearchButton, A.GoToEverything), (SettingsButton, A.ShowSettings),
            (BackButton, A.Back), (ForwardButton, A.Forward)])
        {
            ActionButtons.Bind(button, id, actions, action => Request(action));
        }
        // Following the caret and the file shown a frame after the editor's own change, as the history moves with them.
        followCaret = new FrameApart(this, FollowActionButtons);
        Editors.CaretMoved += (_, _) => followCaret.Ask();
        Editors.ActiveChanged += (_, _) => followCaret.Ask();
        // Undo and Redo as well, which go where the keys are, a field whose text changes too, and take back the window's commands.
        Editors.Commands.Ended += (_, _) => followCaret.Ask();
        AddHandler(GotFocusEvent, (_, _) => followCaret.Ask(), RoutingStrategies.Bubble, handledEventsToo: true);
        TypedText.HearAny(this, followCaret.Ask);
        work.Changed += (_, change) =>
        {
            status.ShowWork(change, work.Latest);
            ShowStopWork();
            ShowStop();
        };
        work.Told += (_, told) => announcer.Tell(told.Said, told.Succeeded ? Urgency.Polite : Urgency.Assertive);
        AddEditing();
        actions.Add(new IdeAction(A.ShowDebugMemory, ActionTitles.ShowDebugMemory, ActionGroups.ToolWindows, context =>
        {
            ShowDebugTab(context, Bottom.Debug.ShowMemory);
            if (!context.ByAgent)
            {
                DebugWindow.Memory.FocusAddress();
            }
        }) { Menus = [new("Run", 1, 20)], FromTerminal = true, WhyNot = _ => Dock[ToolWindowIds.Debug].Unserved });
        actions.Add(new IdeAction(A.ShowDebugSnapshots, ActionTitles.ShowDebugSnapshots, ActionGroups.ToolWindows, context => ShowDebugTab(context, Bottom.Debug.ShowSnapshots))
        {
            Menus = [new("Run", 1, 21)], FromTerminal = true, WhyNot = _ => Dock[ToolWindowIds.Debug].Unserved,
        });
        actions.Add(new IdeAction(A.ShowDebugTimeline, ActionTitles.ShowDebugTimeline, ActionGroups.ToolWindows, context => ShowDebugTab(context, () => Bottom.Debug.ShowTimelinePane(focus: !context.ByAgent)))
        {
            Menus = [new("Run", 1, 22)], FromTerminal = true, WhyNot = _ => Dock[ToolWindowIds.Debug].Unserved,
        });
        // On the Debug window's Variables row chosen, as its menu's item.
        actions.Add(new IdeAction(A.MarkObject, ActionTitles.MarkObject, ActionGroups.Debug, _ => debugView?.VariablesList.MarkChosen())
        {
            WhyNot = _ => Bottom.Debug.NotPaused() ?? (debugView is { } view ? view.VariablesList.WhyNotMark() : Refusals.NoValueChosen),
            TitleIn = _ => Debugging.VariablesList.MarkTitle(debugView?.VariablesList.SelectedItem as Debugging.VariableNode),
            KeysOf = () => AppActions.KeysIn(A.MarkObject),
        });
        // Of the row chosen where the values have the keys, else of the expression at the caret.
        string? Changed(ActionContext context) => debugView?.VariablesList is { IsKeyboardFocusWithin: true, SelectedItem: Debugging.VariableNode chosen } ? chosen.Recorded : context.Symbol;
        actions.Add(new IdeAction(A.WhenChanged, ActionTitles.WhenChanged, ActionGroups.Debug, context => IdeErrors.Observe(session.Debug.SaidWhenChangedAsync(Changed(context)!)))
        {
            WhyNot = context => session.Debug.WhyNotWhenChanged() ?? (Changed(context) is { Length: > 0 } ? null : Refusals.NoExpression),
            Menus = [new("Run", 1, 9)],
        });
        actions.Add(new IdeAction(A.RecentFiles, ActionTitles.RecentFiles, ActionGroups.Ide, _ => ShowRecentFiles()) { Menus = [new("File", 0, 4), new("View", 2, 0)] });
        Add(A.Save, ActionTitles.Save, ActionGroups.Ide, context => IdeErrors.Observe(SaveExplicitly(all: false)), c => FormUnsaved(c.Shown).Count > 0 || SaveApplies(c.Shown) ? null : Refusals.NeedsUnsaved(c), ("File", 1, 0));
        Add(A.SaveAll, ActionTitles.SaveAll, ActionGroups.Ide, context => IdeErrors.Observe(SaveExplicitly(all: true)), _ => Editors.Documents.Any(d => d.IsModified) || SaveApplies(null, all: true) ? null : WindowWords.EveryFileSaved, ("File", 1, 1));
        // Quit is the application menu's on macOS, named and found as it names it; either closes every window.
        Add(A.Exit, OperatingSystem.IsMacOS() ? ActionTitles.QuitPassenger : ActionTitles.Exit, ActionGroups.Ide, _ => Exit(), c => c.ByAgent ? Refusals.QuitIsThePersons : null, OperatingSystem.IsMacOS() ? null : ("File", 4, 0),
            words: [OperatingSystem.IsMacOS() ? "Exit" : "Quit"]);
        Add(A.FindAction, ActionTitles.FindAction, ActionGroups.Ide, _ => ShowFindAction(), menu: ("Help", 0, 0));

        // A tool window's filter takes Find's keys, a database table's too, a console or the Terminal its text.
        Add(A.Find, ActionTitles.Find, ActionGroups.Ide, c =>
        {
            if (TextWithKeys(c) is { } text)
            {
                text.Find.Open(replace: false);
            }
            else if (FilterOf(c) is { } filter)
            {
                SearchBox.TakeKeys(filter);
            }
            else if (FilteredTable(c) is { } table)
            {
                table.ToFilter();
            }
            else if (c.ToolWindow?.Id == ToolWindowIds.Aspire && ConsoleIn(c.ToolWindow) is null)
            {
                actions!.Run(A.AspireLogFind, c);
            }
            else if (ConsoleFind(c) is { } console)
            {
                console.Open(replace: false);
            }
            else if (DiffWindowOf(c) is { } window)
            {
                window.ShowFind(replace: false);
            }
            else
            {
                Editors.ShowFind(replace: false);
            }
        }, c => FilterOf(c) is not null || ConsoleFind(c) is not null || c.ToolWindow?.Id == ToolWindowIds.Aspire && aspireView is not null || DiffWindowOf(c) is not null ? null : FilteredTable(c) is { } table ? table.WhyNotFilter : NeedsFindBar(c), ("Edit/Find", 0, 0));
        Add(A.Replace, ActionTitles.Replace, ActionGroups.Ide, c => (DiffWindowOf(c) is { } window ? (Action<bool>)window.ShowFind : Editors.ShowFind)(true),
            WhyNotReplace, ("Edit/Find", 0, 1));
        Add(A.FindNext, ActionTitles.FindNext, ActionGroups.Ide, c => FindGoesOn(c).Next(), WhyFindGoesNowhere, ("Edit/Find", 0, 2));
        Add(A.FindPrevious, ActionTitles.FindPrevious, ActionGroups.Ide, c => FindGoesOn(c).Previous(), WhyFindGoesNowhere, ("Edit/Find", 0, 3));
        Add(A.FindWordAtCaret, ActionTitles.FindWordAtCaret, ActionGroups.Ide, c => FindGoesOn(c).FindAtCaret(forward: true), WhyNotFindFromCaret, ("Edit/Find", 0, 4));
        Add(A.FindPreviousWordAtCaret, ActionTitles.FindPreviousWordAtCaret, ActionGroups.Ide, c => FindGoesOn(c).FindAtCaret(forward: false), WhyNotFindFromCaret,
            ("Edit/Find", 0, 5));
        Add(A.FindInSelection, ActionTitles.FindInSelection, ActionGroups.Ide, c => FindGoesOn(c).ToggleInSelection(), WhyNotFindFromCaret, ("Edit/Find", 0, 6));
        Add(A.IncrementalSearch, ActionTitles.IncrementalSearch, ActionGroups.Ide, c => FindGoesOn(c).OpenEmpty(), WhyFindGoesNowhere, ("Edit/Find", 0, 7));
        Add(A.FindInFiles, ActionTitles.FindInFiles, ActionGroups.Ide, c => ShowFindInFiles(replace: false, ExplorerScope(c)), NeedsFolder, ("Edit/Find", 1, 0));
        Add(A.ReplaceInFiles, ActionTitles.ReplaceInFiles, ActionGroups.Ide, c => ShowFindInFiles(replace: true, ExplorerScope(c)), NeedsFolder, ("Edit/Find", 1, 1));
        Add(A.ExtendSelection, ActionTitles.ExtendSelection, ActionGroups.Editor, _ => ExtendSelection(), Refusals.NeedsFile, ("Edit", 2, 1));
        Add(A.ShrinkSelection, ActionTitles.ShrinkSelection, ActionGroups.Editor, _ => ShrinkSelection(), Refusals.NeedsFile, ("Edit", 2, 2));
        Add(A.MethodUp, ActionTitles.MethodUp, ActionGroups.Editor, _ => MoveToMember(down: false), WhyNoCSharpStructure, words: ["Previous Method", "Previous Member"]);
        Add(A.MethodDown, ActionTitles.MethodDown, ActionGroups.Editor, _ => MoveToMember(down: true), WhyNoCSharpStructure, words: ["Next Method", "Next Member"]);
        Add(A.NextUsage, ActionTitles.NextUsage, ActionGroups.Navigate, _ => MoveToUsage(next: true), Refusals.NeedsFile, words: ["Next Highlighted Usage"]);
        Add(A.PreviousUsage, ActionTitles.PreviousUsage, ActionGroups.Navigate, _ => MoveToUsage(next: false), Refusals.NeedsFile, words: ["Previous Highlighted Usage"]);
        Add(A.GoToContainingDeclaration, ActionTitles.GoToContainingDeclaration, ActionGroups.Navigate, _ => ToContainingDeclaration(select: false), WhyNoCSharpStructure);
        Add(A.SelectContainingDeclaration, ActionTitles.SelectContainingDeclaration, ActionGroups.Editor, _ => ToContainingDeclaration(select: true), WhyNoCSharpStructure);
        Add(A.CodeBlockStart, ActionTitles.CodeBlockStart, ActionGroups.Editor, _ => ToCodeBlock(end: false, extend: false), Refusals.NeedsFile);
        Add(A.CodeBlockEnd, ActionTitles.CodeBlockEnd, ActionGroups.Editor, _ => ToCodeBlock(end: true, extend: false), Refusals.NeedsFile);
        Add(A.CodeBlockStartWithSelection, ActionTitles.CodeBlockStartWithSelection, ActionGroups.Editor, _ => ToCodeBlock(end: false, extend: true), Refusals.NeedsFile);
        Add(A.CodeBlockEndWithSelection, ActionTitles.CodeBlockEndWithSelection, ActionGroups.Editor, _ => ToCodeBlock(end: true, extend: true), Refusals.NeedsFile);
        Add(A.GoToRegion, ActionTitles.GoToRegion, ActionGroups.Navigate, _ => GoToRegion(), WhyNoCSharpStructure, ("Navigate", 1, 7), words: ["Regions", "#region"]);
        Add(A.QuickImplementations, ActionTitles.QuickImplementations, ActionGroups.Code, _ => IdeErrors.Observe(Assist.QuickImplementationsAsync(TitleOf(A.QuickImplementations))),
            c => WhyNoCSharpStructure(c) ?? NeedsCSharpServer(c), words: ["Quick Definition", "Peek Definition", "Peek Implementation"]);
        Add(A.ErrorDescription, ActionTitles.ErrorDescription, ActionGroups.Code, _ => IdeErrors.Observe(Assist.ErrorDescriptionAsync(TitleOf(A.ErrorDescription))), Refusals.NeedsFile,
            words: ["Problem", "Diagnostic"]);
        Add(A.ExpressionTypeInfo, ActionTitles.ExpressionTypeInfo, ActionGroups.Code, _ => IdeErrors.Observe(Assist.ExpressionTypeAsync(TitleOf(A.ExpressionTypeInfo))),
            c => WhyNoCSharpStructure(c) ?? NeedsCSharpServer(c),
            words: ["Type of Expression"]);
        Add(A.CollapseSelection, ActionTitles.CollapseSelection, ActionGroups.Editor, _ => CollapseSelection(), Refusals.NeedsFile, words: ["Fold Selection", "Folding"]);
        Add(A.CollapseBlock, ActionTitles.CollapseBlock, ActionGroups.Editor, _ => CollapseBlock(), Refusals.NeedsFile, words: ["Fold Block", "Folding"]);
        Add(A.PasteFromHistory, ActionTitles.PasteFromHistory, ActionGroups.Editor, c => IdeErrors.Observe(ShowPasteHistoryAsync(c)), c => HistoryPaste(c).WhyNot,
            words: ["Clipboard History", "Paste Multiple"]);
        Add(A.CopyReference, ActionTitles.CopyReference, ActionGroups.Editor, _ => IdeErrors.Observe(CopyReferenceAsync()), Refusals.NeedsFile,
            words: ["Copy Qualified Name", "Copy Fully Qualified Name"]);
        Add(A.CopyPathWithLine, ActionTitles.CopyPathWithLine, ActionGroups.Editor, c => IdeErrors.Observe(CopyAsync(PathWithLine(c)!)), WhyNotPathWithLine,
            words: ["Copy Path with Line Number", "Copy Line Reference", "Copy Location"]);
        Add(A.ShowFilePath, ActionTitles.ShowFilePath, ActionGroups.Navigate, _ => Assist.ShowFilePath(TitleOf(A.ShowFilePath), Editors.Active!, ShowInFileManager), Refusals.NeedsFile,
            words: ["Reveal", "Folder"]);

        Add(A.Back, ActionTitles.Back, ActionGroups.Navigate, _ => navigator.StepHistory(-1), _ => navigator.WhyNotStepHistory(-1), ("Navigate", 0, 0));
        Add(A.Forward, ActionTitles.Forward, ActionGroups.Navigate, _ => navigator.StepHistory(1), _ => navigator.WhyNotStepHistory(1), ("Navigate", 0, 1));
        Add(A.GoToEverything, ActionTitles.GoToEverything, ActionGroups.Navigate, _ => navigator.ShowGoToEverything(), NeedsFolder, ("Navigate", 1, 0));
        Add(A.GoToFile, ActionTitles.GoToFile, ActionGroups.Navigate, _ => navigator.ShowGoToFile(), NeedsFolder, ("Navigate", 1, 1));
        Add(A.GoToSymbol, ActionTitles.GoToSymbol, ActionGroups.Navigate, _ => navigator.ShowGoToSymbol(), NeedsFolder, ("Navigate", 1, 2));
        Add(A.GoToLine, ActionTitles.GoToLine, ActionGroups.Navigate, _ => navigator.ShowGoToLine(), Refusals.NeedsLines, ("Navigate", 1, 3));
        Add(A.FileStructure, ActionTitles.FileStructure, ActionGroups.Navigate, _ => navigator.ShowFileStructure(), Refusals.NeedsFile, ("Navigate", 1, 4));
        Add(A.GoToRelated, ActionTitles.GoToRelated, ActionGroups.Navigate, c => GoToRelated(c.File!),
            c => c.File is not { } file ? Refusals.NoFile : RelatedOf(file) is null ? WindowWords.NoCodeBehind(file.Name) : null,
            ("Navigate", 1, 5), words: ["Code-Behind", "View Code", "View Markup", "Go to View", "Go to Controller"]);

        AddBuilding();
        AddPublishing();
        AddAspireActions();
        AddTelemetryActions();
        AddHotReload();
        AddAttaching();
        AddTests();

        AddTabActions();
        AddRegions();
        AddNavigationBar();
        AddReadAsText();
        AddSoundCues();
        AddFrameActions();

        actions.Add(new IdeAction(A.ClearConsole, ActionTitles.ClearConsole, ActionGroups.ToolWindows, c =>
        {
            if (ClearsTerminal(c))
            {
                TerminalPanel.View.ClearBuffer();
            }
            else
            {
                ConsoleToClear(c)!.ClearByPerson();
            }
        })
        {
            FromTerminal = true,
            WhyNot = c => ClearsTerminal(c) || ConsoleToClear(c) is not null ? null : Refusals.NoConsoleShown,
            Words = ["Clear Output", "Clear All", "Clear Buffer", "Clear Terminal"],
        });
        // The tool windows' frame, run from the terminal too.
        actions.Add(new IdeAction(A.MaximizeToolWindow, ActionTitles.MaximizeToolWindow, ActionGroups.ToolWindows, _ => Dock.ToggleMaximize())
        {
            Menus = [new("View", 3, 0)],
            FromTerminal = true,
            WhyNot = _ => Dock.WhyNotMaximized(),
        });
        actions.Add(new IdeAction(A.MoreToolWindows, Docking.DockingWords.MoreToolWindows, ActionGroups.ToolWindows, _ => Dock.ShowMore()) { FromTerminal = true });
        actions.Add(new IdeAction(A.HideAllToolWindows, ActionTitles.HideAllToolWindows, ActionGroups.ToolWindows, _ => Dock.ToggleHideAll()) { Menus = [new("View", 3, 1)], FromTerminal = true });
        actions.Add(new IdeAction(A.HideToolWindow, ActionTitles.HideToolWindow, ActionGroups.ToolWindows, HideToolWindow) { Menus = [new("View", 3, 2)], FromTerminal = true });
        actions.Add(new IdeAction(A.CloseToolWindow, ActionTitles.CloseToolWindow, ActionGroups.ToolWindows, CloseToolWindow)
        {
            FromTerminal = true,
            WhyNot = _ => !Dock.ClosesOffStripe ? Refusals.ClosedKeepIcons : Dock.Active is not { IsShown: true } ? Refusals.NoToolWindowOpen : null,
        });
        actions.Add(new IdeAction(A.ExpandAll, ActionTitles.ExpandAll, ActionGroups.ToolWindows, c => TreeAct(c, w => w.ExpandAll, tree => tree.ExpandAll)!()) { WhyNot = c => NoTree(c, TreeAct(c, w => w.ExpandAll, tree => tree.ExpandAll), "open") });
        actions.Add(new IdeAction(A.CollapseAll, ActionTitles.CollapseAll, ActionGroups.ToolWindows, c => TreeAct(c, w => w.CollapseAll, tree => tree.CollapseAll)!()) { WhyNot = c => NoTree(c, TreeAct(c, w => w.CollapseAll, tree => tree.CollapseAll), "close") });
        // Pressed in a tool window by the editor's Escape (KeysIn), where nothing of the window's own takes that key.
        actions.Add(new IdeAction(A.FocusEditor, ActionTitles.FocusEditor, ActionGroups.Ide, _ => FocusEditor())
        {
            WhyNot = c => c.ByAgent ? Refusals.PersonsKeys : Refusals.NeedsFile(c),
            KeysOf = () => AppActions.KeysIn(A.FocusEditor) is var keys && keys != A.FocusEditor ? keys : null,
        });
        actions.Add(new IdeAction(A.ToggleSolutionAnalysis, ActionTitles.ToggleSolutionAnalysis, ActionGroups.Ide, _ => ToggleSolutionAnalysis())
        {
            Sets = nameof(Passenger.App.Settings.AppSettings.SolutionWideAnalysis),
            WhyNot = _ => session.CSharp is null ? session.WhyNoCSharp : null,
            IsChecked = _ => settings.SolutionWideAnalysis,
            Menus = [new MenuPlace("Code", 4, 0)],
        });
        Add(A.MoveTeamFilesIn, ActionTitles.MoveTeamFilesIn, ActionGroups.Ide, _ => MoveTeamFilesIn(), _ => teamFilesLeft.Count == 0 ? Refusals.NoTeamFilesToMove : null);
        Add(A.RestartCSharpServer, ActionTitles.RestartCSharpServer, ActionGroups.Ide, _ => RestartCSharpServer(),
            _ => session.CSharp is null ? session.WhyNoCSharp : null, ("Code", 4, 1), words: ["Roslyn"]);
    }

    /// <summary>Restart C# Language Server: the server started again, its work held from the restart until the server has
    /// started and loads the projects, or C# is left stopped or unavailable, telling which; Stop ends the wait alone.</summary>
    private void RestartCSharpServer()
    {
        CSharp.CSharpService csharp = session.CSharp!;
        Working? restarting = work.Begin(A.RestartCSharpServer, WindowWords.RestartingCSharpServer);
        status.Text = WindowWords.RestartingCSharpServerSaid;
        if (!csharp.Restart() || restarting is null)
        {
            restarting?.Dispose();
            return;
        }
        Words starting = csharp.State;
        CancellationTokenRegistration stopped = default;
        void Follow(object? sender, EventArgs e)
        {
            if (!restarting.IsStopped && csharp.State.Equals(starting) && !csharp.IsStopped)
            {
                return;
            }
            csharp.StateChanged -= Follow;
            stopped.Dispose();
            if (!restarting.IsStopped)
            {
                bool started = !csharp.IsStopped && !csharp.IsUnavailable;
                restarting.Tell(started, started ? CSharp.AssistWords.StartedAgainSaying(csharp.State) : csharp.State);
            }
            restarting.Dispose();
        }
        csharp.StateChanged += Follow;
        stopped = restarting.Stopping.Register(() => UiThread.Post(() => Follow(null, EventArgs.Empty)));
    }

    /// <summary>The editor's actions, each run on what has the keys (<see cref="Edit"/>): a text box's own editing there,
    /// another editor's (a diff's), the Explorer's files, a list's rows, the active editor's only where the code has them.</summary>
    private void AddEditing()
    {
        Dictionary<string, MenuPlace[]> menus = new()
        {
            [E.Undo] = [new("Edit", 0, 0)],
            [E.Redo] = [new("Edit", 0, 1)],
            [E.Cut] = [new("Edit", 1, 0)],
            [E.Copy] = [new("Edit", 1, 1)],
            [E.Paste] = [new("Edit", 1, 2)],
            [E.Duplicate] = [new("Edit", 1, 3)],
            [E.DeleteLine] = [new("Edit", 1, 4)],
            [E.SelectAll] = [new("Edit", 2, 0)],
            [E.SelectNextOccurrence] = [new("Edit", 2, 3)],
            [E.SelectAllOccurrences] = [new("Edit", 2, 4)],
            [E.ToggleLineComment] = [new("Edit", 4, 0), new("Code", 2, 0)],
            [E.ToggleBlockComment] = [new("Code", 2, 1)],
            [E.MoveLineUp] = [new("Edit", 4, 1)],
            [E.MoveLineDown] = [new("Edit", 4, 2)],
            [E.ToggleColumnMode] = [new("Edit", 2, 5)],
            [E.Unfold] = [new("Code/Folding", 0, 0)],
            [E.UnfoldAll] = [new("Code/Folding", 0, 1)],
            [E.Fold] = [new("Code/Folding", 1, 0)],
            [E.FoldToDefinitions] = [new("Code/Folding", 1, 1)],
            [E.FoldAll] = [new("Code/Folding", 1, 2)],
            [E.UnfoldDocComments] = [new("Code/Folding", 2, 0)],
            [E.FoldDocComments] = [new("Code/Folding", 2, 1)],
            [E.ToggleFold] = [new("Code/Folding", 3, 0)],
            [E.UnfoldRecursively] = [new("Code/Folding", 0, 2)],
            [E.FoldRecursively] = [new("Code/Folding", 1, 3)],
        };
        for (int level = 0; level < E.UnfoldToLevels.Count; level++)
        {
            menus[E.UnfoldToLevels[level]] = [new("Code/Folding/Expand to Level", 0, level)];
            menus[E.UnfoldAllToLevels[level]] = [new("Code/Folding/Expand All to Level", 0, level)];
        }
        foreach ((string id, Words title) in E.All)
        {
            actions!.Add(new IdeAction(id, title, ActionGroups.Editor, context => Edit(id, context))
            {
                InEditor = true,
                WhyNot = context => WhyNotEdited(id, context),
                TitleIn = id == E.Delete ? context => DeleteTitle(context) ?? title : null,
                IsChecked = id switch
                {
                    E.ToggleOverwrite => _ => Editors.CodeEditor.Overwrite,
                    E.ToggleColumnMode => _ => Editors.CodeEditor.ColumnMode,
                    _ => null,
                },
                Menus = menus.GetValueOrDefault(id, []),
            });
        }
    }

    /// <summary>Why one of the editor's actions greys where the keys are, by what has them: the Explorer's rows, words to copy,
    /// a list's rows (<see cref="ListKeys.Edits"/>), a field, a table, a form's design, the terminal or another editor each
    /// take their own, and none of the rest goes on to the code (<see cref="ActionContext.OnCode"/>).</summary>
    private Words? WhyNotEdited(string id, ActionContext context)
    {
        if (ExplorerEdits(id, context))
        {
            return WhyNotOnRow(id, context);
        }
        if (context.Focused is SelectableWords words && WordsEdits.ContainsKey(id))
        {
            return WhyNotInWords(words, id);
        }
        if (id is E.Undo or E.Redo)
        {
            return TableSteps(context) is { } table ? table.WhyNotStep(id == E.Redo) : ChangeRefused(id, context) ?? NothingToStep(id == E.Redo, context);
        }
        if (ListKeys.WithKeys(context.Focused) is { } list)
        {
            return ListKeys.Edits(list, id) is null ? context.WhyNotOnCode : ListKeys.WhyNotEdits(list, id);
        }
        bool taken = context.Focused switch
        {
            CodeEditor => true,
            Visual inDesign when DesignEdits.Contains(id) && inDesign.FindAncestorOfType<WinForms.FormDesignPane>(includeSelf: true) is not null => true,
            TextBox => TextBoxEdits.ContainsKey(id),
            ITakesEdits edits => edits.Takes(id),
            Terminal.TerminalView => !context.ByAgent && actions!.MenuBarGesture(id) is not null,
            _ => false,
        };
        return !taken && context.WhyNotOnCode is { } elsewhere ? elsewhere : E.IsChange(id) ? ChangeRefused(id, context) : null;
    }

    /// <summary>Why an action changing the text greys: the editor it goes to (another with the keys, a diff's side, else the
    /// one showing the file) refuses changes, in that editor's words, or the file shown is read-only; null where it takes
    /// them, a text box with the keys taking its own unless read-only, a tool window and the terminal their own, and a
    /// console those its program's input takes (<see cref="ToolWindows.OutputView.TakesEdit"/>).</summary>
    private static Words? ChangeRefused(string action, ActionContext context) =>
        context.Focused is TextBox box && TextBoxEdits.ContainsKey(action) ? (box.IsReadOnly ? Refusals.TextReadOnly : null)
        : context.Focused is CodeEditor other && other != context.Editor
            ? (other.IsReadOnly && other.FindAncestorOfType<ToolWindows.OutputView>()?.TakesEdit(other, action) != true ? other.ReadOnlyWhy : null)
        : context.StepsFile && context.Focused is not Terminal.TerminalView ? context.ReadOnlyWhy : null;

    /// <summary>Why Undo (Redo, given true) greys with nothing to take back where it goes: the text box with the keys, another
    /// editor with them (a diff's side the window's commands too), else those commands and the file shown, where one is. Null
    /// where there is any, one being made or one that can't be taken back now included, which it says itself; and in a
    /// console or a form's design, whose Undo is their own.</summary>
    private Words? NothingToStep(bool redo, ActionContext context)
    {
        bool commands = !undoing.IsCompleted || Editors.Commands.IsMaking || (redo ? Editors.Commands.ToRedo(null) : Editors.Commands.ToUndo(null)) is not null;
        bool any = context.Focused switch
        {
            TextBox box => redo ? box.CanRedo : box.CanUndo,
            CodeEditor other when other != context.Editor => other.FindAncestorOfType<ToolWindows.OutputView>() is not null
                || Has(other.Document) || (commands && other.FindAncestorOfType<Vcs.DiffView>() is not null),
            Visual inside when inside.FindAncestorOfType<WinForms.FormDesignPane>(includeSelf: true) is not null => true,
            _ => commands || context.StepsFile && Has(Editors.Active?.Text),
        };
        return any ? null : redo ? Refusals.NothingToRedo : Refusals.NothingToUndo;

        bool Has(TextDocument? text) => text is not null && (redo ? text.CanRedo : text.CanUndo);
    }

    /// <summary>The table whose changes not yet written Undo and Redo step through: the one shown, unless a box of its or a tool
    /// window has the keys.</summary>
    private static Database.DatabaseTableTab? TableSteps(ActionContext context) => context.Focused is TextBox || !context.StepsFile ? null : context.Shown?.DatabaseTable;

    /// <summary>Runs one of the editor's actions on what has the keys, which <see cref="WhyNotEdited"/> says takes it.</summary>
    private void Edit(string action, ActionContext context)
    {
        if (ExplorerEdits(action, context))
        {
            ExplorerEdit(action, context);
            return;
        }
        if (action is E.Undo or E.Redo && TableSteps(context) is { } steps)
        {
            steps.Step(action == E.Redo);
            return;
        }
        switch (context.Focused)
        {
            // A form's design's field with nothing typed in it leaves the keys to the design.
            case TextBox box when box.FindAncestorOfType<WinForms.FormDesignPane>() is not { Typing: false } && Edit(box, action):
                return;
            case SelectableWords words when WordsEdits.TryGetValue(action, out Action<SelectableWords>? edit):
                edit(words);
                return;
            case ITakesEdits edits when edits.Takes(action):
                edits.Execute(action);
                return;
            case Visual inDesign when DesignEdits.Contains(action) && inDesign.FindAncestorOfType<WinForms.FormDesignPane>(includeSelf: true) is { } design:
                DesignTakes(design, action);
                return;
            case Terminal.TerminalView terminal when action is not (E.Undo or E.Redo):
                if (actions!.MenuBarGesture(action) is { } keys)
                {
                    PressIn(terminal, keys);
                }
                return;
            case CodeEditor editor when editor != Editors.CodeEditor:
                if (editor.FindAncestorOfType<ToolWindows.OutputView>()?.EditInput(editor, action) != true)
                {
                    editor.TryExecute(action);
                }
                return;
        }
        if (action is E.Undo or E.Redo)
        {
            OpenDocument? stepped = context.StepsFile ? Editors.Active : null;
            if (!UndoCommand(action == E.Redo, stepped) && stepped is not null)
            {
                Editors.CodeEditor.TryExecute(action);
            }
        }
        else if (ListKeys.WithKeys(context.Focused) is { } list)
        {
            ListKeys.Edits(list, action)?.Invoke();
        }
        else if (context.OnCode)
        {
            Editors.CodeEditor.TryExecute(action);
        }
    }

    /// <summary>Build, Run and Debug: the solution's or the chosen projects' builds, the run configuration's run, and Edit
    /// Configurations.</summary>
    private void AddBuilding()
    {
        Add(A.Build, ActionTitles.Build, ActionGroups.Run, _ => BuildSolution(), Unbuildable, ("Build", 0, 0));
        // One build at a time, whichever began it: while one works, the others say so.
        Add(A.RebuildSolution, ActionTitles.RebuildSolution, ActionGroups.Build, _ => Build(BuildKind.Rebuild), Unbuildable, ("Build", 0, 1), works: A.Build);
        Add(A.CleanSolution, ActionTitles.CleanSolution, ActionGroups.Build, _ => Build(BuildKind.Clean), Unbuildable, ("Build", 0, 2), works: A.Build);
        Add(A.CancelBuild, ActionTitles.CancelBuild, ActionGroups.Build, _ => session.Builder.Stop(), _ => session.Builder.IsRunning ? null : Refusals.NoBuildRunning, ("Build", 0, 3));
        // The Build window's Rerun: what it last built, as it built it.
        Add(A.RerunBuild, ActionTitles.RerunBuild, ActionGroups.Build, _ => buildRun.Rebuild(), Unbuildable, works: A.Build);
        AddOfProjects(A.BuildSelected, ActionTitles.BuildSelected, name => ActionTitles.BuildNamed(name), BuildKind.Build, 0);
        AddOfProjects(A.RebuildSelected, ActionTitles.RebuildSelected, name => ActionTitles.RebuildNamed(name), BuildKind.Rebuild, 1);
        AddOfProjects(A.CleanSelected, ActionTitles.CleanSelected, name => ActionTitles.CleanNamed(name), BuildKind.Clean, 2);

        // Run, Debug and Profile grey as their start refuses one that cannot launch here, the debugger's tools first with their own.
        Add(A.RunProgram, ActionTitles.RunProgram, ActionGroups.Run, _ => RunSelected(), _ => Unconfigured("run") ?? session.Configurations.ChosenWhyNotHere, ("Run", 0, 0));
        Add(A.Debug, ActionTitles.Debug, ActionGroups.Run, _ => DebugSelected(), _ => Untrusted() ?? Configuration?.OnlyRuns ?? Unconfigured("debug")
            ?? Configuration?.NotDebugged(session.Projects) ?? session.ComposeDotnet.WhyNothing(Configuration, "debug") ?? session.Configurations.ChosenWhyNotHere,
            ("Run", 0, 1));
        Add(A.RunCurrentScene, ActionTitles.RunCurrentScene, ActionGroups.Run, _ => IdeErrors.Observe(buildRun.RunCurrentSceneAsync()), _ => Untrusted() ?? buildRun.WhyNotRunScene(), ("Run", 0, 3));
        Add(A.RunAnotherCopy, ActionTitles.RunAnotherCopy, ActionGroups.Run, _ => IdeErrors.Observe(buildRun.RunAnotherCopyAsync()),
            _ => Untrusted() ?? (session.Configurations.Chosen is { } chosen ? buildRun.WhyNotRunAnotherCopy(chosen) : Unconfigured("run")), ("Run", 0, 4), works: A.RunProgram);
        Add(A.DebugAnotherCopy, ActionTitles.DebugAnotherCopy, ActionGroups.Run, _ => IdeErrors.Observe(DebugAnotherCopyAsync()),
            _ => Untrusted() ?? (session.Configurations.Chosen is { } chosen ? buildRun.WhyNotAnotherCopy(chosen) : Unconfigured("debug")), ("Run", 0, 5), works: A.Debug);
        Add(A.RunInTerminal, ActionTitles.RunInTerminal, ActionGroups.Run, c => StartInTerminal(c, A.RunProgram), _ => Untrusted() ?? (buildRun.RunNeed is null ? Refusals.NoTerminalNeed("run") : null),
            words: ["Use external console", "Console.ReadKey"], works: A.RunProgram);
        Add(A.DebugInTerminal, ActionTitles.DebugInTerminal, ActionGroups.Run, c => StartInTerminal(c, A.Debug), _ => Untrusted() ?? (buildRun.DebugNeed is null ? Refusals.NoTerminalNeed("debug") : null),
            words: ["Use external console", "Console.ReadKey"], works: A.Debug);
        Add(A.ProfileInTerminal, ActionTitles.ProfileInTerminal, ActionGroups.Run, c => StartInTerminal(c, A.Profile),
            _ => Untrusted() ?? (buildRun.RunNeed is not { Profiled: true } ? Refusals.NoTerminalNeed("profiler") : null),
            words: ["Use external console", "Console.ReadKey"], works: A.Profile);
        // No key in Rider's Visual Studio keymaps.
        Add(A.EditConfigurations, ActionTitles.EditConfigurations, ActionGroups.Run, _ => ShowRunConfigurations(), NeedsFolder, ("Run", 0, 9));
        // Edit Configurations' button, on the configuration chosen there; elsewhere, on the toolbar's.
        Add(A.SaveAsLaunchProfile, ActionTitles.SaveAsLaunchProfile, ActionGroups.Run, _ => IdeErrors.Observe(ShareChosenAsync()), _ => WhyNotShare());
        // Rerun runs the last session again, as it ran; one still running is stopped first.
        Add(A.Rerun, ActionTitles.Rerun, ActionGroups.Run, c =>
        {
            if (session.Debug.Session is { } debugged && debugged == attachSession)
            {
                actions!.Run(A.ReattachToProcess, c);
            }
            else if (session.Debug.IsDebugging)
            {
                DebugSelected();
            }
            else
            {
                IdeErrors.Observe(RerunAsync());
            }
        }, _ => session.Debug.Session is { } debugged && debugged == attachSession ? null : Unconfigured("run"), ("Run", 0, 12));
        // A run started recording nothing starts again recording, Settings left as it is; a run's service through its run.
        Add(A.RestartToRecord, ActionTitles.RestartToRecord, ActionGroups.Debug, _ =>
        {
            if (session.Debug.Chosen is { } tab
                && session.ServiceRuns.SelectMany(run => run.Services.Where(service => run.SessionName(service) == tab.Name).Select(service => (run, service))).FirstOrDefault()
                    is ({ } run, { } service))
            {
                IdeErrors.Observe(session.Debug.StartingAsync(true, () => buildRun.DebugServiceAsync(run, service.Name, service)));
            }
            else
            {
                DebugSelected(record: true);
            }
        }, _ => buildRun.Untrusted() ?? session.Debug.WhyNotRestartToRecord());
        Add(A.Stop, ActionTitles.Stop, ActionGroups.Run, _ => buildRun.Stop(), _ => buildRun.WhyNotStop(), ("Run", 0, 13));
        // The Run window's own, its console's buttons: the program of the tab it shows, the others running on.
        Add(A.RunWindowRerun, ActionTitles.RunWindowRerun, ActionGroups.Run, _ => IdeErrors.Observe(buildRun.RerunShownAsync()),
            _ => buildRun.ShownConsole.RerunRefused ?? buildRun.WhyNotRerunShown() ?? (buildRun.ShowsPart ? null : Unconfigured("run")), sharesKeys: true);
        Add(A.RunWindowStop, ActionTitles.RunWindowStop, ActionGroups.Run, _ => buildRun.StopShown(), _ => buildRun.ShownConsole.WhyNotStop, sharesKeys: true);
        // The Debug window's own, of the program whose tab it shows: one attached to last is attached to again.
        Add(A.DebugWindowRerun, ActionTitles.DebugWindowRerun, ActionGroups.Run, c =>
        {
            if (AttachedShown)
            {
                actions!.Run(A.ReattachToProcess, c);
            }
            else if (session.Debug.Chosen is { } shown)
            {
                IdeErrors.Observe(buildRun.RerunDebuggedAsync(shown));
            }
        }, _ => WhyNotRerunDebugged(), sharesKeys: true);
        Add(A.DebugWindowStop, ActionTitles.DebugWindowStop, ActionGroups.Run, _ => buildRun.StopDebugged(session.Debug.Chosen!), _ => session.Debug.Chosen is { IsLive: true } ? null
            : session.Debug.Chosen is { } over ? Refusals.DebuggingEnded(over.Name) : Refusals.NothingDebugged, sharesKeys: true);
        // Every program debugged, where Stop ends the one chosen in the Debug window.
        Add(A.StopAll, ActionTitles.StopAll, ActionGroups.Run, context => IdeErrors.Observe(buildRun.StopAllAsync()), _ => buildRun.WhyNotStop(), ("Run", 0, 14));
        Add(A.StopWork, ActionTitles.StopWork, ActionGroups.Window, _ => work.Background?.Cancel(), _ => work.Background is null ? Refusals.NoBackgroundWork : null);
        Add(A.EditBreakpoint, ActionTitles.EditBreakpoint, ActionGroups.Debug, c =>
        {
            (string Name, Passenger.Text.TextPosition At)? attribute = Debugging.DebugController.AttributeAtCaret(c);
            int line = attribute?.At.Line ?? c.Caret.Line;
            Debugging.LambdaBreakpoints.Lambda? lambda = attribute is null ? Debugging.DebugController.LambdaAtCaret(c) : null;
            IReadOnlyList<Debugging.LineBreakpoint> here = session.Debug.Breakpoints.In(c.File!.Path);
            Debugging.LineBreakpoint? own = lambda is not null ? session.Debug.OnLambda(c.File, lambda.Value)
                : attribute is { } on ? session.Debug.Breakpoints.OnAttribute(c.File.Path, line, on.Name, on.At.Column)
                : here.FirstOrDefault(b => b.Line == line && b.Attribute is null && b.Column is null);
            // In a lambda, its own, set if it has none: the line's is edited from outside the lambda.
            if ((own ?? (lambda is null ? here.FirstOrDefault(b => b.Line == line) : null)) is not { } editing)
            {
                // Edit Breakpoint on a line with none sets one to edit where Toggle Breakpoint would.
                session.Debug.ToggleAt(c);
                editing = lambda is not null ? session.Debug.OnLambda(c.File, lambda.Value)!
                    : attribute is { } set ? session.Debug.Breakpoints.OnAttribute(c.File.Path, line, set.Name, set.At.Column)!
                    : session.Debug.Breakpoints.In(c.File.Path).First(b => b.Line == line && b.Attribute is null);
            }
            ShowBreakpointPopup(editing);
        }, c => session.Debug.WhyNoBreakpoint(c), ("Run", 2, 5));
        Add(A.ViewBreakpoints, ActionTitles.ViewBreakpoints, ActionGroups.Debug, _ => ShowBreakpoints(null), menu: ("Run", 2, 6));
        Add(A.ExceptionSettings, ActionTitles.ExceptionSettings, ActionGroups.Debug, _ => ShowBreakpoints(session.Debug.Breakpoints.Exceptions.FirstOrDefault()), menu: ("Run", 2, 11),
            words: ["Exception Breakpoints", "Break on Exceptions"]);
        Add(A.GoToPin, ActionTitles.GoToPin, ActionGroups.Debug, _ => ShowPins(), _ => session.Debug.Breakpoints.Pins.All.Count > 0 ? null : Refusals.NothingPinned, ("Run", 1, 28));
        Add(A.UnpinAll, ActionTitles.UnpinAll, ActionGroups.Debug, _ => UnpinAll(),
            _ => session.Debug.Breakpoints.Pins.All.Count > 0 ? null : Refusals.NothingPinned, ("Run", 1, 29));
        Add(A.RemoveAllBreakpoints, ActionTitles.RemoveAllBreakpoints, ActionGroups.Debug, _ => RemoveAllBreakpoints(),
            _ => session.Debug.Breakpoints.All.Any() || session.Debug.Breakpoints.Methods.Count > 0 ? null : Refusals.NoBreakpointsInCode, ("Run", 2, 10));
        Add(A.ExportBreakpoints, ActionTitles.ExportBreakpoints, ActionGroups.Debug, _ => IdeErrors.Observe(ExportBreakpointsAsync()), NeedsFolder, ("Run", 2, 8));
        Add(A.ImportBreakpoints, ActionTitles.ImportBreakpoints, ActionGroups.Debug, _ => IdeErrors.Observe(ImportBreakpointsAsync()), NeedsFolder, ("Run", 2, 9));

        Words? Unbuildable(ActionContext _) => Folder is null ? Refusals.NoFolderTo("build") : Untrusted() is { } untrusted ? untrusted : IsBuilding ? Refusals.Building
            : session.Workspace is { Solution: null, Projects.Count: 0, GodotGames.Count: > 0 } ? Refusals.NothingToBuildOfScripts
            : session.Workspace is { Projects.Count: 0, WebSites.Count: > 0 } ? Refusals.NothingToBuildOfSites
            : session.UnityCompiles ?? WithoutSdk();

        void AddOfProjects(string id, Words title, Func<string, Words> named, BuildKind kind, int order) =>
            actions!.Add(new IdeAction(id, title, ActionGroups.Build, c => Build(kind, [.. ProjectsMeant(c).Projects.Select(p => p.Path)]))
            {
                WhyNot = c => Unbuildable(c) ?? ProjectsMeant(c).Why,
                TitleIn = c => Naming(c, ProjectsMeant(c).One, title, named),
                Menus = [new MenuPlace("Build", 1, order)],
                Works = A.Build,
            });

        Words? Unconfigured(string verb) => Untrusted() is { } untrusted ? untrusted : Configuration is null ? WithoutSdk() ?? session.NothingTo(verb)
            : Configuration is { Kind: Run.RunKind.Project or Run.RunKind.Projects, RunsScriptGame: false, Unity: false, WebSite: false } ? WithoutSdk() : null;
    }

    /// <summary>The unit tests' actions: in context (the Unit Tests window's chosen rows while it has the keys, else the
    /// test at the caret), all of them, again, and Stop.</summary>
    private void AddTests()
    {
        Add(A.RunTests, ActionTitles.RunTests, ActionGroups.UnitTests, c => RunTestsInContext(c, debug: false), NoTestHere, ("Tests", 0, 0));
        Add(A.DebugTests, ActionTitles.DebugTests, ActionGroups.UnitTests, c => RunTestsInContext(c, debug: true), NoTestHere, ("Tests", 0, 1), works: A.RunTests);
        Add(A.RunTestsUntilFailure, ActionTitles.RunTestsUntilFailure, ActionGroups.UnitTests, c => RunTestsInContext(c, debug: false, untilFailure: true), NoTestHere, ("Tests", 0, 2), works: A.RunTests);
        Add(A.RunAllTests, ActionTitles.RunAllTests, ActionGroups.UnitTests, _ => RunTests(() => session.Tests.RunAsync(Folder!)), c => NeedsTestBuild(c) ?? session.Tests.NeverRuns(), ("Tests", 0, 3),
            works: A.RunTests);
        Add(A.RerunTests, ActionTitles.RerunTests, ActionGroups.UnitTests, _ => RunTests(() => session.Tests.RerunAsync(Folder!)), NeedsTestBuild, ("Tests", 1, 0));
        Add(A.RerunFailedTests, ActionTitles.RerunFailedTests, ActionGroups.UnitTests, _ => RunTests(() => session.Tests.RerunFailedAsync(Folder!)), NeedsTestBuild, ("Tests", 1, 1));
        Add(A.StopTests, ActionTitles.StopTests, ActionGroups.UnitTests, _ => session.Tests.Stop(), NothingRunning, ("Tests", 1, 2));
        Add(A.CoverTests, ActionTitles.CoverTests, ActionGroups.UnitTests, c => CoverTests(() => RunTestsInContext(c, debug: false, cover: true)), NoTestHere,
            ("Tests", 0, 4), works: A.RunTests);
        Add(A.CoverAllTests, ActionTitles.CoverAllTests, ActionGroups.UnitTests, _ => CoverTests(() => RunTests(() => session.Tests.RunAsync(Folder!, cover: true))),
            c => NeedsTestBuild(c) ?? session.Tests.NeverRuns(), ("Tests", 0, 5), works: A.RunTests);
        Add(A.ExportCoverage, ActionTitles.ExportCoverage, ActionGroups.UnitTests, _ => IdeErrors.Observe(ExportCoverageAsync()), Measured, ("Tests", 1, 3));
        Add(A.ClearCoverage, ActionTitles.ClearCoverage, ActionGroups.UnitTests, _ => session.Tests.ClearCoverage(), Measured, ("Tests", 1, 4));
        AddTestSessions();

        // Where the Explorer has the keys, its rows say what to run, never the editor's caret.
        Words? NoTestHere(ActionContext context) => NeedsTestBuild(context)
            ?? (ChosenTests(context) is { } chosen ? session.Tests.NeverRuns(chosen) : ChosenProjects(context) is not null ? null
                : ExplorerHasKeys(context) ? WindowWords.NoTestProjectChosen
                : TestAtCaret(context) is not null ? null : context.ToolWindow?.Id == ToolWindowIds.Tests ? Refusals.NoTestChosen : WindowWords.NoTestAtCaret);

        // Stop is disabled with no run to end, its toolbar's button and its menu item alike.
        Words? NothingRunning(ActionContext context) => NeedsFolder(context) ?? (session.Tests.IsBusy ? null : WindowWords.NoTestsRunning);

        Words? Measured(ActionContext context) => NeedsFolder(context) ?? (session.Tests.Coverage is null ? Refusals.NoCoverage : null);
    }

    /// <summary>The projects holding tests chosen in the Explorer, while it has the keys (<see cref="TestProjectsOf"/>).</summary>
    private IReadOnlyList<string>? ChosenProjects(ActionContext context) =>
        context.ToolWindow?.Id == ToolWindowIds.Explorer && context.Row is IReadOnlyList<Explorer.ExplorerNode> rows
            && rows.SelectMany(TestProjectsOf).Distinct().ToList() is { Count: > 0 } projects ? projects : null;

    /// <summary>The projects a row stands for that hold tests: a project, those under a solution folder, the solution's
    /// loaded ones.</summary>
    private IEnumerable<string> TestProjectsOf(Explorer.ExplorerNode row)
    {
        HashSet<string> testing = new(session.Tests.Finder.Projects.Select(p => p.Path), Core.PathNames.Comparer);
        testing.UnionWith(session.Tests.Tree.Methods.Select(m => m.ProjectPath).OfType<string>());
        IEnumerable<string> projects = row.Kind == Passenger.App.Explorer.NodeKind.Solution
            ? session.Tests.Finder.Projects.Select(p => p.Path).Where(p => !Explorer.Tree.Unloaded.Contains(p))
            : Explorer.Tree.ProjectsOf(row);
        return projects.Where(testing.Contains);
    }

    /// <summary>The Unit Tests window's chosen rows, while it has the keys.</summary>
    private static IReadOnlyList<Testing.TestNode>? ChosenTests(ActionContext context) =>
        context.ToolWindow?.Id == ToolWindowIds.Tests && context.Row is IReadOnlyList<Testing.TestNode> { Count: > 0 } chosen ? chosen : null;

    private Testing.DeclaredPlace? TestAtCaret(ActionContext context) => context.File is { } file ? TestAt(file, context.Caret.Line) : null;

    /// <summary>The test a file's line is in, as its code declares it or a runner found it; null where there is none.</summary>
    private Testing.DeclaredPlace? TestAt(OpenDocument file, int line) =>
        file.Syntax is { } syntax ? Testing.TestsAtCaret.At(syntax.Current, line, testGutter.Knows) : testGutter.ScriptTestAt(file, line) ?? testGutter.WrittenTestAt(file, line);

    /// <summary>A key the keymap gives one action where another takes it by place (<see cref="AppActions.KeysIn"/>): New
    /// Item in the Explorer, Rerun and Stop in the Run and Debug windows, Edit Breakpoint on a breakpoint's line, Stop Statement in a console
    /// running one, Query History in a console, New Branch in the Commit and Git windows, Cancel Build while one runs, View Designer in a form's file while the debugger has not stopped,
    /// Open in Browser on an HTML page, SVG, HTML or XAML Preview in a file of its kind. True once taken.</summary>
    private bool PlaceTakes(string action)
    {
        ActionContext context = actions!.Context();
        string? taken = Here(A.NewItem, ExplorerHasKeys(context))
            ?? Here(A.RunWindowRerun, context.ToolWindow?.Id == ToolWindowIds.Run)
            ?? Here(A.RunWindowStop, context.ToolWindow?.Id == ToolWindowIds.Run)
            ?? Here(A.DebugWindowRerun, context.ToolWindow?.Id == ToolWindowIds.Debug)
            ?? Here(A.DebugWindowStop, context.ToolWindow?.Id == ToolWindowIds.Debug)
            ?? Here(A.DatabaseShowDdl, context.ToolWindow?.Id == ToolWindowIds.Database)
            ?? Here(A.DatabaseRunStop, context is { ToolWindow: null, File: { } sql } && database?.ConsoleOf(sql.Path) is { Running: true })
            ?? Here(A.DatabaseHistory, context is { ToolWindow: null, File: { } console } && database?.ConsoleOf(console.Path) is not null)
            ?? Here(A.EditBreakpoint, context is { ToolWindow: null, File: { } file } && session.Debug.Breakpoints.In(file.Path).Any(b => b.Line == context.Caret.Line))
            ?? Here(A.CommitMessageHistory, commitView?.HasMessageKeys(context.Focused) == true)
            ?? Here(A.NewBranch, context.ToolWindow?.Id is ToolWindowIds.Commit or ToolWindowIds.Git)
            ?? Here(A.CancelBuild, session.Builder.IsRunning)
            ?? Here(A.FormDesignOnly, context is { ToolWindow: null, File: { } form } && FormOf(form) is not null && session.Debug.Session is not { State: Debugging.DebugState.Paused })
            ?? Here(A.OpenInBrowser, PathOnDisk(context) is { } page && Languages.Language.ForPath(page) == Languages.Language.Html)
            ?? Here(A.SvgPreview, Shows(context, State.PaneKind.Svg))
            ?? Here(A.HtmlPreview, Shows(context, State.PaneKind.Html))
            ?? Here(A.XamlPreview, Shows(context, State.PaneKind.Xaml))
            ?? Here(A.MarkObject, debugView?.VariablesList.IsKeyboardFocusWithin == true)
            ?? Here(A.NextOverload, assist.StepsOverloads)
            ?? Here(A.PreviousOverload, assist.StepsOverloads);
        if (taken is null)
        {
            return false;
        }
        Request(taken, context);
        return true;

        string? Here(string id, bool place) => place && id != action && AppActions.KeysIn(id) == action ? id : null;

        bool Shows(ActionContext context, State.PaneKind kind) => context is { ToolWindow: null, File: { } shown } && Editors.KindOf(shown) == kind;
    }

    /// <summary>Adds one of the window's actions, listed in one place of the menus if given; one that <paramref name="sharesKeys"/>
    /// is run by another's where it applies (<see cref="AppActions.KeysIn"/>), and shows them.</summary>
    private void Add(string id, Words title, Words group, Action<ActionContext> run, Func<ActionContext, Words?>? whyNot = null, (string Path, int Group, int Order)? menu = null,
        IReadOnlyList<string>? words = null, string? works = null, bool sharesKeys = false) =>
        actions!.Add(new IdeAction(id, title, group, run)
        {
            WhyNot = whyNot ?? (_ => null),
            Menus = menu is { } at ? [new MenuPlace(at.Path, at.Group, at.Order)] : [],
            Words = words ?? [],
            Works = works,
            KeysOf = sharesKeys ? () => AppActions.KeysIn(id) is var keys && keys != id ? keys : null : null,
        });
}
