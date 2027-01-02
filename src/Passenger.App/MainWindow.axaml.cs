using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.App.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

public partial class MainWindow : IdeWindow
{
    /// <summary>The layout's least width and height in its own units: the window's MinWidth and MinHeight at a display scale
    /// of 100%, that much larger at another (<see cref="IdeWindow.Least"/>), and what a screenshot's <c>--size</c> is
    /// held to, as Avalonia would widen a smaller window without a word. Narrow enough to tile beside another on
    /// half a 1920-wide screen (Windows' snap halves, GNOME's Super+Left), the most common desktop's: what has no room
    /// there gives way through its row's overflow, never out of reach.</summary>
    public const double SmallestWidth = 960;

    public const double SmallestHeight = 500;

    /// <summary>The person's own size of the window stands as the display scale changes.</summary>
    protected override bool KeepsItsSize => true;

    private readonly KeymapDispatcher keys = new(AppActions.Keymap());

    /// <summary>Vim mode's registers, one set for this window's editors as a window is a session of its own: another
    /// window's yank never comes back in a put here, and + and * cross windows through the system clipboard.</summary>
    private readonly VimRegisters vimRegisters = new();

    /// <summary>The popups over this window and the others it opens.</summary>
    private readonly PopupHost popups;

    /// <summary>The keymap's keys in this window and every other it opens but a dialog.</summary>
    private readonly IdeKeys windowKeys;

    /// <summary>What the last action came to, and the file shown's place and properties.</summary>
    private readonly StatusBar status;

    /// <summary>The status bar's caret and Vim mode words following a key in a frame after its rows', where the frame of
    /// both would draw every row between the caret and the window's foot again.</summary>
    private readonly FrameApart caretWords;
    private readonly FrameApart timelineMethod;

    /// <summary>What the window tells the person, heard by a screen reader.</summary>
    private readonly Announcer announcer;

    /// <summary>Going to places in the code, and back.</summary>
    private readonly Navigation.Navigator navigator;

    private readonly CodeAssist assist;
    private readonly UsageHighlighting usages;
    private readonly Testing.TestGutter testGutter;
    private readonly Passenger.App.Explorer.ExplorerView Explorer = new();
    private readonly ToolWindows.ToolViews Bottom = new();
    private ToolWindows.StructureView? structure;
    private ToolWindows.DebugView? debugView;

    /// <summary>The folder open and what it has and runs, or the window's nothing before one opens.</summary>
    private ProjectSession session;

    /// <summary>The session's builds and runs as this window shows them, made for each session it binds.</summary>
    private BuildRunController buildRun;

    /// <summary>The IDE's window gives the keys to its editor, or where the person left them.</summary>
    public override bool GivesKeysAsItOpens => false;

    public MainWindow()
    {
        UiThread.Own();
        InitializeComponent();
        GiveToolbarButtons();
        session = ProjectSession.None(Setup());
        announcer = new Announcer(this, Root);
        status = new StatusBar(StatusMessage, StatusText, StatusIcon, StatusWorking, VimModeText, CaretButton, CaretText, IndentButton, IndentText, LanguageText, LineSeparatorButton,
            LineEndingText, EncodingButton, EncodingText, TargetFrameworkButton, TargetFrameworkText, announcer);
        StatusText.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty && work.Background is not null)
            {
                ShowStopWork();
            }
        };
        StopWorkButton.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsPointerOverProperty)
            {
                HoldStopWork();
            }
        };
        // A search popup (Go to File, Find Action) stands just under the toolbar and the editor tabs, as tall as the theme draws them.
        popups = new PopupHost(Overlay, OverlayHost, Editors, () => session.Debug.Breakpoints,
            () => Toolbar.Height + (ToolRow.IsVisible ? ToolRow.Bounds.Height : 0) + (OverlayHost.TryFindResource(TokenKeys.TabStripHeight, ActualThemeVariant, out object? tabs) && tabs is double strip ? strip : 0) + Gaps.Small);
        navigator = new Navigation.Navigator(new Navigation.NavigatorParts(Editors, () => session, popups, status, (path, opened, at) => OpenFile(path, opened, at), Editors.TextOf)
        {
            Declare = () => Request(AppActions.GoToDeclaration),
            SearchText = SearchEverywhereAsync,
            FindInFiles = text => ShowFindInFiles(replace: false, EverywhereScope, text),
            Ligatures = () => settings.Ligatures,
        });
        // One keymap for the whole window, seen before any control: editor actions go to the editor with the focus.
        windowKeys = new IdeKeys(this, keys, popups, OnEscape, OnKey, OnTypingRefused, RunThere, OnActivity, OnLeft);
        windowKeys.Attach(this);
        foreach (Action add in (Action[])
        [
            AddActions, AddTitleBar, AddWelcome, AddChords, AddToolWindows, AddToolTabs, ShowActionWork, AddVcs, AddTerminal, AddSettings,
            AddActiveEditor, AddFolding, AddClipboard, AddCompilationSymbols, AddPackages, AddUnityPackages, AddProfiler, AddLiveTree, AddBreadcrumbs, AddBookmarks,
            AddGamePane, AddEndpoints, AddGodotEditor, AddGodotProject, AddGodotExport, AddUnity, AddUnityPackage, AddDotnet, AddPassengerCommand, AddTrust, AddRoutes, AddSteps,
            AddStepLibrary, AddCoverage, AddContinuousTesting, AddRequestMarks, AddRequests, AddMigrations, AddDatabase, AddConsoleCopies, AddContainers, AddRunMarks,
            AddRunHere, AddPlaces, AddSwitcher, AddHierarchy, AddSyntaxTree, AddCodeQuality, AddClones, AddCodeMetrics, AddDependencyMap, AddIlViewer, AddTestDoubles,
            AddFileOperations, () => AcceptDrops(this), AddFileProperties, AddTargetFramework, AddRunTargets, AddRunAnything, AddCodeMoves,
            AddBuildConfigurations, AddMobile, AddSolutionAbove, AddFolderGone, AddNodePackages, AddUnsaved, AddMovedPages, AddAutosave, AddReadOnly, AddConflicts, AddLookingAgain, AddNetworkComingBack, AddConventions, AddErrors, AddProjectHostEnds, AddNodes, AddAbout, AddContextHelp,
            AddUpdates, AddCustomTools, AddWhatsNew, AddAgents, AddDiscord, AddShutdown, AddOwnWindows, AddPreview, AddXamlWorkspace, AddMarkdownPreview,
            AddFormDesigner, AddPageDesigners, AddPropertiesWindow, AddStaleAnalyzers, AddExceptionCard, AddShares, AddFirstShown
        ])
        {
            add();
        }
        Explorer.FileOpened += (_, path) => OpenFile(path, Navigation.OpenedAs.Whole);
        Explorer.GeneratedOpened += (_, made) => IdeErrors.Observe(OpenGeneratedAsync(made));
        Explorer.Tree.GeneratedAsked += project =>
        {
            generatedListed.Add(project);
            session.CSharp?.Generated.List(project);
        };
        Explorer.Tree.RestoreAsked += project => IdeErrors.Observe(ShowRestoredAsync(project));
        Explorer.IndexedFiles = IndexedFiles;
        Explorer.FileClicked += (_, path) =>
        {
            if (OpenFile(path, Navigation.OpenedAs.Whole) is null)
            {
                Explorer.FocusRows();
            }
        };
        Editors.ActiveChanged += (_, _) => FollowInExplorer();
        // A file brought to the front any way is the latest recent file, which Recent Files leaves out as the one shown.
        Editors.ActiveChanged += (_, _) =>
        {
            if (Editors.ActiveFile is { } shown)
            {
                session.Recent.Seen(shown.Path);
            }
        };
        // An unbuilt Structure window asks for the file itself; a C# file's outline waits out the pause.
        Editors.ActiveChanged += (_, _) =>
        {
            if (Editors.Active is { } shown && session.CSharp?.For(shown) is not null)
            {
                structure?.Invalidate();
            }
            else
            {
                structure?.FollowActive();
            }
        };
        Editors.CaretMoved += (_, _) => structure?.FollowCaret();
        Editors.Opened += (_, document) => document.Text.Changed += (_, _) =>
        {
            if (Editors.Active == document)
            {
                structure?.Invalidate();
            }
            if (sceneProperties?.Shown is { } shown && PathNames.Same(shown.File, document.Path))
            {
                sceneProperties.ReadAgain();
            }
        };
        Editors.ActiveChanged += (_, _) => UpdateStatus();
        // A tab of the same name opened or closed: the title tells the file shown apart, or no longer needs to.
        Editors.NamesChanged += (_, _) => ShowTitle();
        Editors.ProjectNameOf = path => session.ProjectOf(path)?.Name;
        Editors.ActiveChanged += (_, _) => session.CSharp?.FollowIndent(Editors.Active);
        Editors.ActiveChanged += (_, _) => session.CSharp?.Shown(Editors.Active);
        // The indent widget and the line break follow a file's .editorconfig changed, or its save; the context widget, its contexts.
        Editors.Opened += (_, document) => document.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OpenDocument.Indentation) or nameof(OpenDocument.LineEnding) && Editors.Active == document)
            {
                UpdateStatus();
                session.CSharp?.FollowIndent(document);
            }
            else if (e.PropertyName is nameof(OpenDocument.ProjectContexts) or nameof(OpenDocument.ProjectContext) && Editors.Active == document)
            {
                UpdateStatus();
            }
        };
        caretWords = new FrameApart(this, UpdateCaret);
        Editors.CaretMoved += (_, _) => caretWords.Ask();
        // The Debug window's Timeline lists the calls of the method the caret is in, a frame after it moved.
        timelineMethod = new FrameApart(this, () => Debugger.FollowCaret());
        Editors.CaretMoved += (_, _) => timelineMethod.Ask();
        // The command line at once, which the input method's window follows.
        Editors.ForEachEditor(editor => editor.VimModeChanged += (_, _) =>
        {
            status.ShowCommandLine(CaretShown);
            caretWords.Ask();
        });
        Editors.ForEachEditor(editor => editor.VimCommandLineEnd = () => status.EndIn(editor));
        Editors.ForEachEditor(editor => editor.VimRegisters = vimRegisters);
        Editors.ForEachEditor(FollowVim);
        Editors.SaveFailed += (_, problem) => status.Text = problem;
        Editors.OpenFailed += (_, problem) => status.Text = problem;
        Editors.Refused += (_, problem) => Say(problem);
        Editors.Opened += (_, document) => session.Attach(document);
        Editors.Opened += (_, document) => document.EnsuresFinalLineBreak = () => settings.EnsureFinalLineBreak;
        Editors.Opened += (_, document) => document.Decorations.SetAddresses(WrittenLink);
        Editors.Closed += (_, document) => session.Detach(document);
        // A gesture's action at its press in a file's editor (Cmd+click's Go to Declaration), the keymap's as a key's is.
        Editors.ForEachEditor(editor => editor.ActionRequested += (_, action) =>
        {
            if (editor == Editors.CodeEditor)
            {
                Request(action);
            }
        });
        // A click its gesture's drag shares (Alt-click beside Alt-drag's column) runs only where it can, a column's start saying nothing.
        Editors.ForEachEditor(editor => editor.ClickRuns = action =>
        {
            ActionContext context = actions!.Context();
            return editor == Editors.CodeEditor && actions.WhyNot(action, context) is null && Request(action, context);
        });
        Editors.ForEachEditor(editor => editor.CaretLimitReached += (_, _) =>
            status.Text = WindowWords.TooManyCarets(SelectionSet.MaxCount));
        Editors.ForEachEditor(editor => editor.SwatchClicked += (_, click) =>
        {
            if (Editors.Active is { } active)
            {
                PickColour(editor, active, click.Swatch, click.Box);
            }
        });
        Editors.ForEachGutter(gutter =>
        {
            CodeEditor editor = gutter.Editor;
            gutter.Marks.ExecutionPointDragged += (_, line) =>
            {
                if (Editors.Active is { } active && session.Debug.Session is { State: DebugState.Paused } paused)
                {
                    IdeErrors.Observe(session.Debug.SetNextStatementAsync(paused, active.Path, line, session.Debug.ThreadChosen));
                }
            };
            gutter.Marks.Pressed = click => Editors.Active is { } active && PressMark(editor, active, click);
            gutter.Blame.Pressed += (_, line) =>
            {
                if (Editors.Active is { } active)
                {
                    IdeErrors.Observe(ShowBlamedCommitAsync(active, line));
                }
            };
            gutter.Changes.Pressed += (_, pressed) =>
            {
                if (Editors.Active is { } active)
                {
                    IdeErrors.Observe(ShowChangePopupAsync(editor, active, pressed.Change));
                }
            };
        });
        Editors.ForEachEditor(editor => editor.GutterClicked += (_, click) =>
        {
            if (Editors.Active is not { } active)
            {
                return;
            }
            if (click.Context)
            {
                // One breakpoint on a plain line is edited at once; several, or a line of lambdas, are chosen from.
                if (session.Debug.Breakpoints.On(active.Path, click.Line) is [{ } only] && LambdasOn(active, click.Line).Count == 0)
                {
                    ShowBreakpointPopup(only);
                }
                else
                {
                    ShowGutterMenu(editor, active, click.Line);
                }
            }
            else if (session.Debug.WhyNoBreakpoint(active, click.Line) is not null)
            {
                // No program stops in the file, so a press beside its lines sets nothing.
            }
            else if (click.Modifiers.HasFlag(KeyModifiers.Shift))
            {
                session.Debug.Breakpoints.ToggleTracepoint(active.Path, click.Line);
            }
            else
            {
                session.Debug.Breakpoints.Toggle(active.Path, click.Line);
            }
        });
        assist = new CodeAssist(Editors, Editors.AssistLayer, () => session.CSharp, () => session.WhyNoCSharp)
        {
            Xaml = () => session.Xaml, MSBuild = () => session.MSBuild, Web = () => session.Web, GodotScenes = () => session.GodotScenes,
            GodotShaders = () => session.GodotShaders,
            GodotScriptTypes = () => session.GodotScriptTypes,
            CompanionsOf = path => session.CompanionsOf(path),
            UnityAssets = () => session.UnityAssets,
            Stylesheets = () => session.Stylesheets,
            Projects = () => session.Workspace?.Projects ?? [],
        };
        assist.Navigate += (_, target) => NavigateTo(target.Path, target.Position);
        assist.CompletionClosed += (_, _) => PreviewsTyped();
        assist.Message += (_, message) => status.Text = message;
        assist.Browse += (_, page) => Browse(page);
        assist.FollowLink += (_, target) => OpenLink((ToolWindows.LinkTarget)target);
        assist.FollowKeys = () => actions?.ShortcutsShown(AppActions.GoToDeclaration);
        assist.Play += (_, file) => IdeErrors.Observe(PlaySoundAsync(file));
        assist.FilesChanging = FollowingAsync;
        assist.Nested = WithDependents;
        assist.FollowMoved = FollowMoved;
        assist.Chosen = ChosenCode;
        // The wait an agent's run over a project takes, so the window's over the Explorer's choice is the same.
        assist.WholeCode = cancel => new Mcp.PassengerTools(this).WholeCodeAsync(cancel);
        assist.History = () => session.LocalHistory;
        assist.DotnetFormat = DotnetFormatAsync;
        assist.KeepsPlaces = () => settings.FindResultsIn() == FindResults.FindWindow;
        assist.UsesWithout = (path, reach) => session.UsesWithout(path, reach);
        assist.DeclaredWithout = document => session.DeclaredWithout(document.Path);
        assist.HttpRouteTargets = HttpRouteTargets;
        assist.RouteCallers = RouteCallers;
        assist.HttpSent = path => session.SentRequests.Of(path);
        assist.HttpFolder = () => session.Folder;
        assist.Bdd = () => bdd ??= new Bdd.BddSource(() => session, Editors, StepsAsync, NamespaceFor);
        // Once the window has drawn, so its first frame waits for none of it.
        Opened += (_, _) => Dispatcher.UIThread.Post(assist.LayOutAhead, DispatcherPriority.Background);
        usages = new UsageHighlighting(Editors, () => session.CSharp, () => session.Web, () => session.WhyNoCSharp);
        usages.Message += (_, message) => status.Text = message;
        Bottom.Problems.Chosen += (_, problem) =>
        {
            if (problem.Path is { } path)
            {
                NavigateTo(path, problem.Position);
            }
        };
        testGutter = new Testing.TestGutter(Bottom.TestTree);
        Bind(session);
        Bottom.Run.OfferWhenEmpty(WindowWords.RunOutputShowsHere, AppActions.RunProgram, ActionTitles.RunProgram);
        Bottom.Build.OfferWhenEmpty(WindowWords.BuildOutputShowsHere, AppActions.Build, ActionTitles.Build);
        Bottom.Run.ActionRequested += (_, action) => Request(action);
        Editors.ActionRequested += (_, action) => Request(action);
        Bottom.RunWindow.ActionRequested += (_, action) =>
        {
            if (Request(action) && action == AppActions.EditConfigurations
                && (Bottom.RunWindow.ShownPart?.Project?.Name ?? Bottom.RunWindow.Program?.Name) is { } project)
            {
                RunConfigurationsDialog?.EditForRun(project);
            }
        };
        Bottom.Build.ActionRequested += (_, action) => Request(action);
        AddUnitTests();
        AddLinks();
        AddLocalHistory();
        assist.DebuggerValue = async (offset, cancel) => Editors.Active is { } shown && Debugging.XamlBreakpoints.Compiled(shown.Path)
            ? bindingValues!.HoverAt(shown, offset)
            : await session.Debug.HoverAt(offset, cancel);
        assist.ActionRequested += (_, action) => Request(action);
        assist.GutterWords = line => Editors.Active is { } beside ? GutterWordsOf(beside, line) : null;
        AddSignposts();
        assist.AnnotationCard = (annotation, card) => Editors.Active is { } annotated
            && (session.Debug.PinCard(annotated, annotation, card) || session.Debug.ElapsedCard(annotated, annotation, card)
                || godotValues is { } live && live.Card(annotated, annotation, card));
        // Passenger's own fixes: bindings, compose names, Aspire, configuration and localized keys, layer rules, Godot's checks, where a Blazor component runs, colours; each language's own come from its assist.
        assist.EditorFixesAsked = TestDoubleFixesAsync;
        assist.EditorFixes = (file, offset) => [.. Passenger.App.LiveTree.BindingErrors.Fixes(file, offset, buildRun.PlacedBindings),
            .. session.Web?.Checks.Fixes(file, offset) ?? [], .. assist.AspireFixes(file, offset), .. assist.ComposeReadFixes(file, offset), .. MigrationFixes(file, offset),
            .. assist.ConfigurationFixes(file, offset), .. assist.LocalizationFixes(file, offset), .. assist.LayerFixes(file, offset), .. ProjectLayerFixes(file, offset), .. assist.GodotFixes(file, offset, session.GodotMarks),
            .. MobileFixes(file, offset), .. PackageFixes(file, offset), .. PassedOverFixes(file, offset), .. BlazorFixes(file, offset), .. ColourFixes(file, offset)];
        assist.AskValue = AskValueAsync;
        assist.ConfirmFix = (title, text, yes) => Confirm(title.Shown, text.Shown, yes.Shown);
        // The session as each call finds it.
        assist.ConfiguredCodeOf = path => session.ConfiguredCodeOf(path);
        assist.ConfiguredBy = path => session.ConfiguredBy(path);
        assist.AppHostChecks = () => session.AppHostChecks;
        assist.Pages = () => session.Pages;
        assist.Languages.Pages.FieldOf = (page, name) => session.SiteCode.FieldOf(page, name);
        assist.Views = () => session.Views;
        Editors.ActiveChanged += (_, _) =>
        {
            if (Editors.Active is { } shown)
            {
                session.Views.Shown(shown);
            }
        };
        assist.IndexedFiles = () => session.Folder is { } folder ? (folder, session.Index.Files) : null;
        assist.Repository = () => session.Vcs.Repository;
        FollowSqlConsoles();
        assist.AddActions(actions!);
        usages.AddActions(actions!);
        DebugController.AddActions(actions!, () => session.Debug);
        AddFind();
        AddProblems();
        AddErrorFiles();
        AddContextMenus();
        AddProjectWindows();
        AddListedSymbols();
        AddDiagramRefactorings();
        AddProblemFixes();
        AddMainMenu();
        // Once every tool window is added, so the theme's default places each.
        FollowThemeLayout();
        UpdateStatus();
        // Last, so the process hears of its closing once what it started is ending (Ended).
        PassengerApp.Add(this);
    }

    /// <summary>The C# service for the open folder, or null when it has no projects.</summary>
    public CSharpService? CSharpService => session.CSharp;

    /// <summary>The open folder's XAML: each open XAML file's share of its project's types and files.</summary>
    public Xaml.XamlService XamlService => session.Xaml;

    public EditorArea EditorArea => Editors;

    public Explorer.ExplorerView ExplorerView => Explorer;

    /// <summary>Every file of the open folder, as Go to File searches them.</summary>
    public FileIndex FileIndex => session.Index;

    /// <summary>Opens what the command line named: a folder, solution or project, files in it, a caret position, and the
    /// run configuration it starts there (<see cref="StartedRun"/>). Named nothing, what the system handed Passenger as it
    /// started (a solution double-clicked in the Finder), else the window that keeps state reopens what was open as
    /// Passenger last quit, or shows the Welcome screen, as it does alone for <c>--new-window</c>.</summary>
    public void Start(LaunchOptions options)
    {
        started = true;
        IReadOnlyList<string> handed = PassengerApp.TakePending();
        TaskCompletionSource<MainWindow>? begun = null;
        if ((options.Workspace ?? options.Folder) is { } path)
        {
            begun = options.Starts is null ? null : new TaskCompletionSource<MainWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            PassengerApp.OpenProject(path, OpenTarget.ThisWindow, this, begun is null ? null : into => begun.TrySetResult(into),
                options.Repository is { } repository ? (options.Folder!, repository) : null);
        }
        else if (handed.Count > 0)
        {
            foreach (string named in handed)
            {
                Open(named);
            }
        }
        else if (options.Files.Count == 0 && !options.NewWindow)
        {
            IdeErrors.Observe(ReopenLastAsync());
        }
        if (options.Files.Count > 0)
        {
            // Once the folder's kept tabs and carets are back, so the command line's file and caret come over them.
            OnceOpen(() => TakeLaunch(options.Files, options.Caret));
        }
        if (session.Folder is null && Editors.Documents.Count == 0)
        {
            Welcome.FocusSearch();
        }
        if (options.Starts is { } start)
        {
            StartedRun = begun is null ? Task.FromResult<Words?>(start.NoFolder) : StartOnceBegunAsync(begun.Task, start);
        }
        PreloadTemplates();
        IdeErrors.Observe(ForgetUnmaskedCopiesAsync());
        SayLanguageFellBack(settings);
        if (SaysLastCrash)
        {
            IdeErrors.Observe(CrashFile.SayLastAsync());
        }
    }

    private string? followed;

    /// <summary>Whether the folder's kept tabs are being put back.</summary>
    private bool restoring;

    /// <summary>Chooses the file shown in the Explorer as another is shown, a tab switched to as well as a file opened,
    /// while Always Select Opened File is on; a row chosen there meanwhile stays chosen until then. A README the folder opened
    /// on by itself comes back without opening its folder there.</summary>
    private void FollowInExplorer()
    {
        string? shown = Editors.Active?.FilePath;
        bool unasked = restoring && Editors.Active is { } back && Editors.IsToRead(back);
        if (shown is not null && shown != followed && !unasked && settings.AlwaysSelectOpenedFile)
        {
            Explorer.Reveal(shown);
        }
        followed = shown;
    }

    /// <summary>Opens a file in the editor; null once it is open, else why not, which the status bar says too.</summary>
    public Words? OpenFile(string path) => OpenFile(path, null);

    /// <summary>Opens a file as a person opened it (<paramref name="opened"/>), a Windows Forms form's file showing its design
    /// or its code by how (<see cref="ShowFormAsOpened"/>), a database file of the folder opened whole shown in DB Deck
    /// (<see cref="ShowDatabaseFileAsync"/>), a class diagram's in the Dependency Map (<see cref="ShowDiagramFileAsync"/>);
    /// null once it is open, else why not, which the status bar says too: one on a share comes once its host answers
    /// (<see cref="OpenFromShare"/>). Its caret goes to <paramref name="at"/> where it comes so.</summary>
    public Words? OpenFile(string path, Navigation.OpenedAs? opened, TextPosition? at = null) =>
        ShareFiles.Is(path) && Editors.Find(path) is null ? OpenFromShare(path, opened, at) : OpenFound(Editors.Find(path)?.Path ?? OpenedPath(path), opened);

    /// <summary>Opens a file by its canonical path as <see cref="OpenFile(string, Navigation.OpenedAs?, TextPosition?)"/> does, its
    /// text from <paramref name="read"/> where it was read already, <paramref name="behind"/> what the person went on to, and
    /// given the keys only with <paramref name="focus"/>.</summary>
    private Words? OpenFound(string full, Navigation.OpenedAs? opened, OpenDocument.FileRead? read = null, bool focus = true, bool behind = false)
    {
        if (opened == Navigation.OpenedAs.Whole && MayShowInDatabase(full))
        {
            IdeErrors.Observe(ShowDatabaseFileAsync(full));
            return null;
        }
        if (opened == Navigation.OpenedAs.Whole && MayShowAsDiagram(full))
        {
            IdeErrors.Observe(ShowDiagramFileAsync(full));
            return null;
        }
        return OpenInEditor(full, opened, read, focus, behind);
    }

    /// <summary>A path to open, canonical: one written from the open folder taken under it.</summary>
    private string OpenedPath(string path) => PathNames.Canonical(Path.IsPathRooted(path) || session.Folder is not { } open ? path : Path.Combine(open, path));

    /// <summary>Opens a file by its canonical path in the editor, as <see cref="OpenFile(string, Navigation.OpenedAs?, TextPosition?)"/> does.</summary>
    private Words? OpenInEditor(string full, Navigation.OpenedAs? opened, OpenDocument.FileRead? read = null, bool focus = true, bool behind = false)
    {
        if (Editors.Open(full, focus, behind, read) is { } problem)
        {
            status.Text = problem;
            return problem;
        }
        // Behind the file shown (an agent's), it is neither the Explorer's to follow nor the form layout's.
        if (Editors.Active is { } shown && shown.Path == full)
        {
            if (settings.AlwaysSelectOpenedFile)
            {
                Explorer.Reveal(full);
            }
            if (opened is { } how)
            {
                ShowFormAsOpened(shown, how);
            }
        }
        return null;
    }

    /// <summary>A key the keymap has in one of the IDE's windows (this one, an editor window, a diff, a floating tool
    /// window): the window it was pressed in is the one the person works in, an IDE action runs there and an editor action
    /// goes to that window's editor with the keys.</summary>
    private void OnKey(TopLevel window, object? focused, KeyEventArgs e)
    {
        Editors.Front(window);
        if (TerminalTakes(focused, e))
        {
            return;
        }
        // A chord the keymap began takes its second key, whatever Vim would make of it.
        if (!keys.IsPending && EditorWithKeys(window, focused) is { } vimEditor && vimEditor.PressVim(e, out string? vimAction, out int repeat))
        {
            for (int i = 0; vimAction is not null && i < repeat; i++)
            {
                RunVimAction(vimEditor, vimAction);
            }
            e.Handled = true;
            return;
        }
        string? action = keys.Press(e, out bool consumed, out bool shifted);
        if (action is null)
        {
            e.Handled |= consumed;
            return;
        }
        if (!shifted && (focused as Visual)?.FindAncestorOfType<Tables.CellGrid>(includeSelf: true) is { } cells && Editors.Active?.DatabaseTable is not null
            && TableTakes(action) is { } taken && (cells == focused || taken == AppActions.DatabaseSubmit))
        {
            // A table's grid takes the keys Rider's data grid gives its own actions; a cell being written, Submit's alone.
            Request(taken);
            e.Handled = true;
            return;
        }
        if (!shifted && (focused as Visual)?.FindAncestorOfType<IlViewer.IlViewerPane>(includeSelf: true) is { } compiled && compiled.Takes(action))
        {
            e.Handled = true;
            return;
        }
        if (actions![action] is { InEditor: false })
        {
            if (!shifted)
            {
                if (!PlaceTakes(action))
                {
                    Request(action, actions.Context().ForKeys());
                }
                e.Handled = true;
            }
            return;
        }
        if (!shifted && action is EditorActions.Undo or EditorActions.Redo && (focused is Tables.CellGrid
            || Editors.ActiveGroup.GodotPage is { } page && focused is Visual inPage && (inPage == page.Body || page.Body.IsVisualAncestorOf(inPage))))
        {
            // A table or a Godot project's page over a file's text takes back that text's edits, its own among them, as the Edit menu does.
            Request(action);
            e.Handled = true;
            return;
        }
        if (!shifted && (focused as Visual)?.FindAncestorOfType<WinForms.FormDesignPane>(includeSelf: true) is { Typing: false } design && DesignTakes(design, action))
        {
            e.Handled = true;
            return;
        }
        if (EditorWithKeys(window, focused) is not { } editor)
        {
            if (!shifted && (ExplorerTakes(action) || CommitTakes(action, focused) || DiagramTakes(action, focused) || UndoTakenBeside(action, focused) || RowsRefuse(action, focused)
                || (focused as Visual)?.FindAncestorOfType<ReleaseNotesView>(includeSelf: true)?.Move(action) == true))
            {
                e.Handled = true;
            }
            return;
        }
        bool own = editor == Editors.CodeEditor;
        if (!shifted && own && action == AppActions.KeysIn(AppActions.DatabaseRun) && Editors.Active is { } sql && Passenger.App.Database.SqlConsole.Speaks(sql.Language))
        {
            // A SQL file runs its statement on the keys the editor's own action has elsewhere.
            Request(AppActions.DatabaseRun);
            e.Handled = true;
            return;
        }
        if (!shifted && action is EditorActions.Undo or EditorActions.Redo && editor.FindAncestorOfType<Passenger.App.Vcs.DiffView>() is { PutsBackOnDisk: not null } copy
            && editor == copy.Right && UndoCommand(action == EditorActions.Redo, null))
        {
            // A diff's copy of a file not open takes back or makes again what was written to the file, as the Explorer does.
            e.Handled = true;
        }
        else if (!shifted && EditorActions.IsChange(action) && editor is { IsReadOnly: true, ReadOnlyWhy: { } readOnly })
        {
            Say(readOnly);
            e.Handled = true;
        }
        else if (own && !shifted && action is EditorActions.Undo or EditorActions.Redo && UndoCommand(action == EditorActions.Redo, Editors.Active))
        {
            e.Handled = true;
        }
        else if (own && !shifted && assist.TakeKey(action))
        {
            e.Handled = true;
        }
        else if ((!shifted || EditorActions.IsMovement(action)) && editor.TryExecute(action, shifted))
        {
            e.Handled = true;
        }
        else if (own && action == EditorActions.Escape && Editors.FindBar.IsVisible)
        {
            // Escape with nothing of the editor's own to undo closes what sits over it.
            Editors.FindBar.Close();
            e.Handled = true;
        }
    }

    /// <summary>Text typed into an editor refusing changes, in any of the IDE's windows, says why in the status bar, as a
    /// key changing the text there does.</summary>
    private void OnTypingRefused(CodeEditor editor)
    {
        if (editor.ReadOnlyWhy is { } why)
        {
            Refuse(why);
        }
    }

    /// <summary>A side button pressed, or a modifier tapped twice, in one of the IDE's windows, over the editor, a tool window
    /// or anything else: the keymap's action for it (Back, Forward, Go to Everything) runs there, the window it was made in
    /// being the one worked in.</summary>
    private void RunThere(TopLevel window, string action)
    {
        Editors.Front(window);
        Request(action, actions!.Context().ForKeys());
    }

    /// <summary>Undo and Redo pressed with the keys on no text: on nothing, as a popup or a dialog may leave them with no file
    /// open, or on a button, as the Edit menu's do; in a tool window's list, the last command, as the Explorer's. So what was
    /// just done comes back wherever the keys are, as the question before a stash is dropped says (#3610).</summary>
    private bool UndoTakenBeside(string action, object? focused)
    {
        if (action is not (EditorActions.Undo or EditorActions.Redo) || popups.IsOpen || focused is TextBox or SelectableWords or CodeEditor or Terminal.TerminalView)
        {
            return false;
        }
        if (focused is null or TopLevel or Button)
        {
            Request(action);
            return true;
        }
        return UndoCommand(action == EditorActions.Redo, null);
    }

    /// <summary>Cut and Paste pressed on a list's row, which takes neither, say why.</summary>
    private bool RowsRefuse(string action, object? focused)
    {
        if (action is not (EditorActions.Cut or EditorActions.Paste) || ListKeys.WithKeys(focused) is null)
        {
            return false;
        }
        Request(action);
        return true;
    }

    /// <summary>Escape in one of the IDE's windows with no popup over it: whether it closed a pin's card or the exception
    /// card there, or the code's list of choices or rename box, leaving Vim's insert mode too in the editor with the keys,
    /// as one Escape does in Vim.</summary>
    private bool OnEscape(TopLevel window)
    {
        if ((PinCard is { } pins && TopLevel.GetTopLevel(pins) == window && ClosePins()) || EscapeExceptionCard(window))
        {
            return true;
        }
        if (!assist.Dismiss(window))
        {
            return false;
        }
        EditorWithKeys(window, window.FocusManager?.GetFocusedElement())?.EndVimInsert();
        return true;
    }

    /// <summary>An editor action Vim mode asks for, run as the keymap runs it: undo and redo the window's commands first.</summary>
    private void RunVimAction(CodeEditor editor, string action)
    {
        if (!(editor == Editors.CodeEditor && action is EditorActions.Undo or EditorActions.Redo && UndoCommand(action == EditorActions.Redo, Editors.Active)))
        {
            editor.TryExecute(action);
        }
    }

    /// <summary>The editor a window's editor actions go to while it has the keys: one there that is no file's (a side of a
    /// diff or a merge, a console, a test's details, the usages' preview), or the shown file's (the active group's, in this
    /// window or an editor window); none in a window whose keys are elsewhere.</summary>
    private CodeEditor? EditorWithKeys(TopLevel window, object? focused)
    {
        if (focused is CodeEditor other && other != Editors.CodeEditor && !IsFilesEditor(other))
        {
            return other;
        }
        CodeEditor shown = Editors.CodeEditor;
        return shown.IsFocused && TopLevel.GetTopLevel(shown) == window ? shown : null;
    }

    /// <summary>Whether an editor is a group's own, showing its files, which has the keys only while its group is the
    /// active one.</summary>
    private bool IsFilesEditor(CodeEditor editor)
    {
        foreach (EditorGroup group in Editors.Groups)
        {
            if (group.Editor == editor)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A key or a click in any of the IDE's windows: the person at work, which the idle save and Discord wait out.</summary>
    private void OnActivity()
    {
        RestartIdleSave();
        Stir();
    }

    /// <summary>One of the IDE's windows left: Passenger left, unless another of its own came to the front.</summary>
    private void OnLeft()
    {
        if (!OwnWindowActive())
        {
            frontTaken = null;
            SaveOnLeaving();
        }
    }

    public bool IsPopupOpen => popups.IsOpen;

    /// <summary>The popups over this window and the others it opens.</summary>
    public PopupHost Popups => popups;

    /// <summary>What the open popup is (Go to File, a breakpoint's properties, the Breakpoints window), or null.</summary>
    public Control? Popup => popups.Open;

    public CodeAssist Assist => assist;

    /// <summary>The tool windows' views: Build, Run, Debug, Unit Tests, Problems.</summary>
    public ToolWindows.ToolViews BottomPanel => Bottom;

    public DebugController Debugger => session.Debug;

    /// <summary>The Debug window's view, built as it is asked for; what it shows is <see cref="ToolWindows.ToolViews.Debug"/>,
    /// kept while it is not.</summary>
    public ToolWindows.DebugView DebugWindow => debugView ?? (ToolWindows.DebugView)Dock[ToolWindowIds.Debug].Content;

    /// <summary>One of the Debug window's tabs shown, by <paramref name="show"/>: the window brought forward, behind for an agent.</summary>
    private void ShowDebugTab(ActionContext context, Action show)
    {
        if (context.ByAgent)
        {
            Dock.ShowBehind(ToolWindowIds.Debug);
        }
        else
        {
            Dock.Activate(ToolWindowIds.Debug);
        }
        show();
    }

    /// <summary>A debugged program's console shown, its tab chosen: where the status bar's word of its page's failure leads.</summary>
    private async Task ShowConsoleOfAsync(ToolWindows.DebugTab tab)
    {
        await session.Debug.ChooseAsync(tab);
        ShowDebugTab(actions!.Context(), () => Bottom.Debug.ShowTab(console: true));
    }

    /// <summary>The open folder, canonical, or null before one is opened.</summary>
    public string? Folder => session.Folder;

    /// <summary>What the window names the open folder by wherever it names it (the toolbar, the title, the status bar, the
    /// editors' empty area, a list of windows): its solution's name, else its project's, else its own (<see
    /// cref="Passenger.Workspace.WorkspaceModel.Name"/>); null before one is opened.</summary>
    public string? FolderNamed => Folder is not { } folder ? null : session.Workspace?.Name ?? Path.GetFileName(folder);

    /// <summary>The folder open, else the one opening while what the last left ends and its documents are read: what
    /// the window holds as the process opens another (<see cref="PassengerApp.OpenProject"/>).</summary>
    internal string? FolderHeld => session.Folder ?? (opens == openingAt ? opening : null);

    /// <summary>The program the Run window shows, while it runs or since it last did.</summary>
    public ProcessRunner Runner => session.Runner;

    /// <summary>The build, rebuild or clean the Build window shows, while it runs or since it last did.</summary>
    public ProcessRunner Builder => session.Builder;

    /// <summary>The open folder's builds and runs as the window shows them.</summary>
    public BuildRunController Builds => buildRun;

    /// <summary>Builds as Build does, and says how it ended once it has: built, failed, stopped, refused or unable to start.
    /// Canceled, the build is stopped as the Build window's Stop stops it.</summary>
    public Task<BuildOutcome> BuildAsync(CancellationToken cancel = default) => buildRun.BuildAsync(cancel);

    /// <summary>The status bar's text, which says what the last action came to, for the person. What an operation came to
    /// is its own answer (a build's outcome, a commit's), never this, which anything may have replaced since.</summary>
    public string? Status => status.Shown;

    /// <summary>The status bar's words as an agent reads them, in English.</summary>
    public string? StatusEnglish => status.Text?.English;

    /// <summary>What the status bar's language widget says: the file's language, and what its language server is waiting
    /// on or runs (C# loading, no Node.js, the TypeScript in use).</summary>
    public string? LanguageShown => LanguageText.Text;

    /// <summary>Builds the solution (or, with none, the folder's projects), as Build does; <paramref name="then"/> hears how
    /// it ended.</summary>
    public void BuildSolution(Action<BuildOutcome>? then = null, BuildCause cause = BuildCause.Explicit) => buildRun.Build(BuildKind.Build, null, then, cause: cause);

    /// <summary>Builds, rebuilds or cleans the solution, or the projects given, as the open folder's
    /// <see cref="BuildRunController.Build"/> does.</summary>
    public void Build(BuildKind kind, IReadOnlyList<string>? projects = null, Action<BuildOutcome>? then = null, string? framework = null,
        BuildCause cause = BuildCause.Explicit) => buildRun.Build(kind, projects, then, framework, cause);

    /// <summary>Whether a build, rebuild or clean is under way, from its start until its callers have heard how it ended.</summary>
    public bool IsBuilding => buildRun.IsBuilding;

    /// <summary>Shows where the debugger stopped (a step, a breakpoint, a frame chosen): the file and line, the view left
    /// still where the line already stands in it, and the Debug window's frames.</summary>
    private void ShowStop(string path, TextPosition position)
    {
        // A moment chosen in the Timeline is shown with the keys left there, so Up and Down walk on.
        bool walking = debugView?.MomentsList.IsKeyboardFocusWithin == true;
        navigator.NavigateTo(path, position);
        Dock.Come(ToolWindowIds.Debug);
        if (!Bottom.Debug.IsMemoryShown)
        {
            Bottom.Debug.ShowTab(console: false);
        }
        if (walking)
        {
            ListKeys.Hold(debugView!.MomentsList);
        }
    }

    /// <summary>What follows a run, a debug session, a recording or the work under way: Stop, which can be clicked while
    /// there is something to stop and otherwise stays in its place, greyed, so Run and Debug never move from under the
    /// pointer, with the toolbar's other buttons (<see cref="FollowActionButtons"/>, through <see cref="ShowTrust"/>).</summary>
    private void ShowStop()
    {
        // A configuration said to be running follows its run as Stop does.
        ShowChosenConfiguration(session.Configurations);
        // So does the banner of a folder no longer trusted, which names what runs on, and with it the toolbar's buttons.
        ShowTrust();
    }

    /// <summary>The status bar's own Stop after its words, there while work is under way that Stop leaves alone (<see
    /// cref="ActionWork.Background"/>), its tip saying what it ends; not after another work's stage (a build's), which would
    /// read as what it stops.</summary>
    private void ShowStopWork()
    {
        Working? background = work.Background is { } stops && (work.Latest == stops || !status.Says(work.Latest!)) ? work.Background : null;
        StopWorkButton.IsVisible = background is not null;
        if (background is null)
        {
            StatusMessage.Width = double.NaN;
        }
        ActionTips.Set(StopWorkButton, AppActions.StopWork, ActionTitles.StopWork, background?.Stage);
    }

    /// <summary>The words' width held while the pointer is on the Stop after them, so a next stage moves it from under none.</summary>
    private void HoldStopWork() => StatusMessage.Width = StopWorkButton.IsPointerOver ? StatusMessage.Bounds.Width : double.NaN;

    private void OnStopWorkClicked(object? sender, RoutedEventArgs e) => Request(AppActions.StopWork);

    private void OnDebugStateChanged()
    {
        ShowStop();
        ShowHotReloadButtons();
        StatusBarFrame.Classes.Set(StyleClasses.Paused, session.Debug.Session is { State: DebugState.Paused });
    }

    /// <summary>A program the person debugs stopped: its cue, and the window comes to the front or asks for them, as Settings
    /// says (<see cref="AppSettings.WhenDebuggerStops"/>); never for an agent's debugging, nor where nobody sees the window.</summary>
    private void FollowStop(Debugging.DebugSession stopped)
    {
        if (AgentsOwn || stopped.AgentDrives)
        {
            return;
        }
        Cue(SoundCue.DebuggerStopped);
        if (Unseen || settings.WhenDebuggerStops == DebuggerStop.Nothing)
        {
            return;
        }
        bool forward = settings.WhenDebuggerStops == DebuggerStop.ComeForward;
        if (forward)
        {
            KeepFront();
        }
        CallPerson(forward);
    }

    /// <summary>The system's request for the person's attention to this window, until it is active (<see cref="Attention"/>);
    /// null when none stands.</summary>
    private IDisposable? asked;

    /// <summary>Whether the window asks for the person's attention, until it is active.</summary>
    public bool AsksAttention => asked is not null;

    /// <summary>Calls the person to the window: brought in front of the rest with <paramref name="forward"/>, and where it
    /// is still not active (macOS keeps another program in front) their attention asked for it until it is.</summary>
    public void CallPerson(bool forward)
    {
        UiThread.Check();
        if (forward)
        {
            PassengerApp.BringForward(this);
        }
        if (IsActive || asked is not null)
        {
            return;
        }
        asked = Attention.Ask(this);
        void Came(object? sender, EventArgs e)
        {
            Activated -= Came;
            asked?.Dispose();
            asked = null;
        }
        Activated += Came;
    }

    /// <summary>Opens a tool window in its place (one of <see cref="ToolWindowIds"/>).</summary>
    public void ShowToolWindow(string id) => Dock.Show(id);

    /// <summary>Shift+Escape: the tool window open last closes, and the editor has the keys again. An agent's leaves the keys
    /// where they are, and the window that has them open.</summary>
    private void HideToolWindow(ActionContext context)
    {
        Dock.HideActive();
        if (!context.ByAgent)
        {
            FocusEditor();
        }
    }

    /// <summary>Close Active Tool Window: the tool window open last closes off its stripe, and the editor has the keys again
    /// as after Shift+Escape.</summary>
    private void CloseToolWindow(ActionContext context)
    {
        if (Dock.Active is { } active)
        {
            Dock.Close(active.Id);
        }
        if (!context.ByAgent)
        {
            FocusEditor();
        }
    }

    /// <summary>Focus Editor: the file shown has the keys again, its window brought to the front from a tool window
    /// floating in one of its own, the tool windows left as they are.</summary>
    private void FocusEditor()
    {
        if (Editors.Active is not null)
        {
            if (TopLevel.GetTopLevel(Editors.CodeEditor) is Window { IsActive: false } shown)
            {
                shown.Activate();
            }
            Editors.CodeEditor.Focus();
        }
    }

    /// <summary>The tool windows, each in its first place.</summary>
    private void AddToolWindows()
    {
        Dock.KeysLeft += (_, _) => TakeKeysBack();
        // Each shows only while the open folder holds what it serves, every one added later too.
        Dock.WhyUnserved = window => window.Serves.WhyNot(session.Folder is null ? null : session.Holds);
        // And one waiting for its first use stands meanwhile for what the folder holds or has running.
        Dock.Holds = () => session.Holds;
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Explorer, ToolWindowTitles.Explorer, IconKeys.Explorer, Explorer, Docking.ToolAnchor.LeftTop)
        {
            Purpose = ToolWindowPurposes.Explorer,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.Emptied(Explorer.Unload),
            Action = AppActions.FocusExplorer,
            HeaderTools = Explorer.TakeHeaderTools(),
            Options = ExplorerOptions,
            HeaderAction = (AppActions.SelectOpenedFile, IconKeys.Locate, ActionTitles.SelectOpenedFile),
            Chosen = () => Explorer.SelectedNodes,
            // Opening every row would read every folder on disk, build output and packages too: it closes them alone.
            CollapseAll = Explorer.Tree.CollapseAll,
            OpenAtFirst = true,
        });
        // Shown however it is (its action, its stripe button, a layout), it asks for the file shown then itself.
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Structure, ToolWindowTitles.Structure, IconKeys.Structure, MakeStructure, Docking.ToolAnchor.LeftBottom)
        {
            Purpose = ToolWindowPurposes.Structure,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithFiles,
            Action = AppActions.ShowStructure,
        });
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Run, ToolWindowTitles.Run, IconKeys.RunOutline, Bottom.RunWindow, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Run,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowRun,
            ActionTitle = ActionTitles.ShowRun,
            HeaderTools = Bottom.RunWindow.Pages,
        });
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Debug, ToolWindowTitles.Debug, IconKeys.Debug, MakeDebugView, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Debug,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowDebug,
            ActionTitle = ActionTitles.ShowDebug,
            Tools = () => debugView?.HeaderTools,
        });
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Modules, ToolWindowTitles.Modules, IconKeys.Modules, MakeModules, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Modules,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.WithDebugging,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowModules,
            Menus = [new MenuPlace("Run", 1, 19)],
        });
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Aspire, ToolWindowTitles.Aspire, IconKeys.Aspire, MakeAspire, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Aspire,
            Serves = ToolWindowServes.AppHosts,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowAspire,
        });
        Closed += (_, _) =>
        {
            Bottom.Aspire.Dispose();
            aspireView?.Dispose();
        };
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Tests, ToolWindowTitles.Tests, IconKeys.Tests, Bottom.Tests, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Tests,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.Emptied(FindTests),
            Action = AppActions.ShowTests,
            HeaderTools = Bottom.Tests.Sessions,
            Menus = [new MenuPlace("Tests", 2, 0)],
            Chosen = () => Bottom.Tests.Selected,
            // A test is renamed in its code; a session shown is what has a name here.
            Renames = () => Bottom.TestTree.Shown is null ? null : new RowAct(RenameTestSession, null),
            ExpandAll = Bottom.TestTree.ExpandAll,
            CollapseAll = Bottom.TestTree.CollapseAll,
        });
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Build, ToolWindowTitles.Build, IconKeys.Build, Bottom.Build, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Build,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowBuild,
            ActionTitle = ActionTitles.ShowBuild,
        });
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Problems, ToolWindowTitles.Problems, IconKeys.Problems, MakeProblemsView, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Problems,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowProblems,
            ActionTitle = ActionTitles.ShowProblems,
            Tools = () => ProblemsWindow.Tabs,
            TabNames = [.. Enum.GetValues<ToolWindows.ProblemsTab>().Select(ToolWindows.ProblemsModel.TitleOf)],
            ExpandAll = Bottom.Problems.ExpandAll,
            CollapseAll = Bottom.Problems.CollapseAll,
        });
    }

    /// <summary>The window a person uses opens on the settings and the layout they left, and keeps each: the settings first,
    /// whose theme gives the default the layout was arranged over.</summary>
    public void KeepState()
    {
        KeepSettings();
        KeepLayout();
    }

    /// <summary>The window a person uses keeps its layout: it opens on the person's one layout, and makes each change of
    /// it the person's; and each folder's editors, recent files, breakpoints and bookmarks, which come back when the folder
    /// opens again.</summary>
    public void KeepLayout()
    {
        State.StateStore store = Store();
        TakePersonsLayout();
        Dock.LayoutChanged += (_, _) => KeepDock();
        findSettings = store.Find.Value;
        if (find is not null)
        {
            find.Alone = findSettings.UsagesAlone;
        }
        foreach (State.PaneKind kind in Enum.GetValues<State.PaneKind>())
        {
            Editors.SetLayout(kind, store.Previews.Value.Of(kind));
        }
        liveTree!.KeepSplits(store.LiveTree.Value, kept => state?.LiveTree.Set(kept));
        assist.RenameSettings = store.Refactorings.Value;
        assist.RenameSettingsChanged += (_, _) => state?.Refactorings.Set(assist.RenameSettings);
        keepsWorkspace = true;
        RestoreWorkspace();
        if (session.Folder is not null)
        {
            terminal?.FolderCame();
            // Its answers were read as those of a window keeping none.
            IdeErrors.Observe(FollowRepositoryAsync(session));
        }
        FollowRecentKept();
    }

    /// <summary>A window nobody sees, on a state of its own (<see cref="State.StateStore.NamedApart"/>), keeps there the
    /// caches its folders' openings take up, as a person's window does: the projects as MSBuild last evaluated and built them
    /// at design time. It keeps none of the person's choices: its settings, layout and editors are its own.</summary>
    public void KeepCaches() => keepsCaches = true;

    private bool keepsCaches;

    /// <summary>The folder this window keeps its state and its folders' snapshots in: the store's own unless one is
    /// named, which leaves the environment the programs it starts inherit as it was.</summary>
    public string StateFolder { get; init; } = State.StateStore.DefaultRoot;

    /// <summary>Where the window leaves its language server running as it closes, and takes one up from as it opens the
    /// same solution, rather than end it and start another. None in the IDE, whose windows end their server with
    /// them.</summary>
    public WarmServer? WarmServer { get; init; }

    /// <summary>Whether the window starts the C# language server on a folder with a solution or project: always in the
    /// IDE; off for a window that asks nothing of C#, an <c>--mcp</c> Passenger's through
    /// <see cref="Mcp.McpHost.LanguageServerVariable"/>.</summary>
    public bool StartsLanguageServer { get; init; } = true;

    /// <summary>Whether <see cref="Start"/> says what ended the last run on this state (<see cref="CrashFile"/>): the
    /// person's first window does, and a screenshot's, which draws it.</summary>
    public bool SaysLastCrash { get; init; }

    /// <summary>Whether nobody sees the window, as nobody sees any of this process's (<see cref="PassengerApp.ShowsNoWindow"/>):
    /// every Godot game and editor it starts then runs headless, and it plays no sound.</summary>
    public bool Unseen { get; init; } = PassengerApp.ShowsNoWindow;

    /// <summary>The store of the window a person uses, the process's for its state folder, taken the first time it keeps
    /// something; null in a headless one but one keeping its folders' caches (<see cref="KeepCaches"/>).</summary>
    private State.StateStore? state;

    /// <summary>The folder whose documents the window holds in the store, open or being opened, and those documents.</summary>
    private (string Folder, State.ProjectState Documents)? heldFolder;

    private bool keepsWorkspace;

    /// <summary>Whether the window keeps its layout and its folders' state (the person's windows), which a window opened
    /// from it does too.</summary>
    public bool KeepsLayout => keepsWorkspace;

    /// <summary>Whether the window follows and keeps the settings in its state folder (the person's windows).</summary>
    public bool KeepsSettings => keepsSettings;

    private State.StateStore Store()
    {
        if (state is null)
        {
            state = State.StateStore.Open(StateFolder);
            // The last changes are written as the window closes, since the process will not wait for their timers.
            Closing += (_, _) =>
            {
                if (keepsWorkspace)
                {
                    KeepDock();
                    KeepWorkspace();
                }
                TakePlacement();
                state.Flush();
                Containers.ContainerLabels.Flush();
            };
            Action news = () => UiThread.Post(SayStateNews);
            State.StateFile.NewsNow += news;
            state.Placed += TakePlaced;
            Closed += (_, _) =>
            {
                State.StateFile.NewsNow -= news;
                state.Placed -= TakePlaced;
                LetGoFolder();
                questions?.Dispose();
                state.Release();
            };
            SayStateNews();
        }
        return state;
    }

    /// <summary>The documents of the folder open or being opened, held in the store for this window, those of another held
    /// before let go.</summary>
    private State.ProjectState Hold(string folder)
    {
        if (heldFolder is { } now && now.Folder == folder)
        {
            return now.Documents;
        }
        State.StateStore store = Store();
        LetGoFolder();
        State.ProjectState documents = store.Hold(folder);
        heldFolder = (folder, documents);
        return documents;
    }

    /// <summary>The documents of the folder being opened, held as <see cref="Hold"/> holds them once the person's kept trust is
    /// in, those it keeps in its .passenger taken from there (<see cref="State.StateStore.HoldAsync"/>), and read off the
    /// window's thread; let go at once where a later open began meanwhile.</summary>
    private async Task HoldReadAsync(string folder, int open)
    {
        await TakeKeptTrustAsync();
        if (open != opens)
        {
            return;
        }
        State.ProjectState documents;
        if (heldFolder is { } now && now.Folder == folder)
        {
            documents = now.Documents;
        }
        else
        {
            State.StateStore store = Store();
            LetGoFolder();
            documents = await store.HoldAsync(folder);
            if (open != opens || heldFolder is not null)
            {
                store.LetGo(folder);
                return;
            }
            heldFolder = (folder, documents);
        }
        await documents.ReadAsync();
    }

    /// <summary>The window's hold on its folder's documents let go: written, and dropped once no window holds them.</summary>
    private void LetGoFolder()
    {
        if (heldFolder is { } was)
        {
            heldFolder = null;
            state!.LetGo(was.Folder);
        }
    }

    /// <summary>A file of the window's state that did not read (its settings, a folder's breakpoints), set aside, read
    /// again or a value of it passed over, is said in the status bar, so the person knows what stands and where what they
    /// kept went; and what of a folder's documents could not be joined, all of it once the folder being opened is there, as
    /// its opening says its own words over any before.</summary>
    private void SayStateNews()
    {
        if (opening is not null)
        {
            return;
        }
        List<(Words Said, string Kept)> said = [.. State.StateFile.TakeUnsaid(StateFolder),
            .. repository is { } set ? State.StateFile.TakeUnsaid(Path.GetDirectoryName(set.File)!) : [],
            .. heldFolder is { Documents.InFolder: true } held ? State.StateFile.TakeUnsaid(held.Documents.Place) : []];
        if (said.Count > 0)
        {
            Say(said.Skip(1).Aggregate(said[0].Said, (all, next) => Clauses.Then(all, next.Said)), SetAsidePlace(said[0].Kept));
        }
    }

    /// <summary>The tool windows' layout as this window last took the person's or gave its own to it: what it changes from
    /// this is its own change, told apart from what other windows changed meanwhile. Null where its next change is the
    /// whole layout.</summary>
    private Docking.DockLayout? laid;

    /// <summary>The person's one layout laid over the tool windows, where one is kept: every folder, in every window, opens
    /// on it, as it was changed last in any window.</summary>
    private void TakePersonsLayout()
    {
        State.StateStore store = Store();
        if (store.Layout.IsKept)
        {
            Docking.DockLayout kept = store.Layout.Value;
            bool barNow = kept is { IsEarlier: true, ArrangesBar: false };
            Dock.Apply(barNow ? Dock.WithBarNow(kept) : kept);
            if (barNow)
            {
                store.Layout.Set(Dock.Capture());
            }
        }
        laid = Dock.Capture();
        UseThemeLayout();
    }

    /// <summary>The first time the person's window shows a folder with a bar that leaves windows out, More Tool Windows' own tip
    /// says that they are there (<see cref="Docking.DockHost.PointOutMore"/>), once for them, and a screen reader hears it;
    /// never in a window nobody sees.</summary>
    private void PointOutMoreOnce()
    {
        string key = State.HiddenBanner.Key(State.HiddenBanner.MoreToolWindows, string.Empty);
        if (Unseen || AgentsOwn || !keepsWorkspace || state is not { } store || store.Banners.Value.Hides(key))
        {
            return;
        }
        if (!IsActive)
        {
            Activated -= PointOutAsActivated;
            Activated += PointOutAsActivated;
            return;
        }
        if (Dock.PointOutMore())
        {
            store.Banners.Set(store.Banners.Value with { Hidden = [.. store.Banners.Value.Hidden, key] });
            announcer.Tell(Docking.DockingWords.MoreAreHere, Urgency.Polite);
        }
    }

    private void PointOutAsActivated(object? sender, EventArgs e)
    {
        Activated -= PointOutAsActivated;
        UiThread.Post(PointOutMoreOnce);
    }

    /// <summary>The window's change of layout made the person's, which another window takes at its next folder's opening,
    /// never under the person at once: only what this one changed, put over the layout as others changed it since
    /// (<see cref="State.StateFile.Merged{T}"/>), so no window's arrangement is lost to another's; the whole of it where
    /// none is kept yet or the default was restored.</summary>
    private void KeepDock()
    {
        Docking.DockLayout now = Dock.Capture();
        State.StateDocument<Docking.DockLayout> persons = state!.Layout;
        persons.Set(laid is { } before && persons.IsKept ? State.StateFile.Merged(persons.Value, before, now) : now);
        laid = now;
    }

    private void KeepWorkspace()
    {
        if (session.State is not { } kept)
        {
            return;
        }
        WorkspaceState now = Workspacing();
        kept.Workspace.Set(now);
        KeepShares(kept, now);
    }

    private WorkspaceState Workspacing() => new()
    {
        Editors = Editors.Capture(),
        EditorWindows = Editors.CaptureWindows(),
        RecentFiles = [.. session.Recent.Paths],
        UnloadedProjects = [.. session.KeptUnloaded],
        TargetFrameworks = session.Frameworks.Kept,
        MigrationEnvironments = session.MigrationEnvironments.Kept,
        MigrationFolders = session.MigrationFolders.Kept,
        MigrationChoices = session.MigrationChoices.Kept,
        RunTargets = session.Targets.Kept,
        Build = session.BuildChoices.Kept,
        Folds = session.Folds.Capture(Editors.Documents),
        GodotTemplatesStyle = godotTemplatesStyle,
        ExplorerView = explorerView,
        ExplorerRows = Explorer.OpenRows(),
        UpgradeNotes = [.. upgradeNotes.All],
        AttachScope = attachScope.Where == Debugging.AttachWhere.Anywhere ? null : attachScope,
        NuGet = nuget?.Kept ?? nugetKept,
        ReadmeClosed = readmeClosed,
        TerminalNames = [.. terminalNames],
    };

    /// <summary>The open folder's state as the store kept it, once the window keeps state, on the person's one layout as
    /// changed last in any window: its breakpoints, bookmarks, the Unit Tests window's view and its tests' last results, the
    /// log's favourite branches, the session's own (<see cref="ProjectSession.Keep"/>), the Explorer's view, and its editors,
    /// the one shown the latest recent file; a window keeping none takes only what the Commit window holds back there.</summary>
    private void RestoreWorkspace()
    {
        if (session.Folder is not { } folder)
        {
            return;
        }
        if (!keepsWorkspace)
        {
            // Keeping none of it (an agent's own Passenger), the window leaves out of commits what the person holds back.
            session.HeldBack.ReadFrom(StateFolder, folder);
            return;
        }
        State.ProjectState opening = Hold(folder);
        TakePersonsLayout();
        // Before the folder's documents are this window's, so what restoring them changes is not written back.
        session.Tests.Keep(opening.UnitTestResults.Value.Methods);
        session.Tests.KeepFound(opening.RunnerFound.Value.Assemblies);
        session.Continuous.Open(folder, opening.TestReach.Value);
        WorkspaceState kept = TakeArranged(opening);
        restoring = true;
        Editors.Restore(kept.Editors, kept.EditorWindows, sharesOpened.Contains);
        restoring = false;
        if (Editors.ActiveFile is { } shown)
        {
            session.Recent.Seen(shown.Path);
        }
        OfferGodotEditor();
        OfferAgents();
        ReadAgentRules();
        ListenForGodotEditors();
        ListenForUnityEditors();
        // Once the folder's window is laid out.
        UiThread.Post(PointOutMoreOnce);
    }

    /// <summary>What the person arranged or chose for the folder, but for the files open, taken from its documents over what the
    /// window has, the documents the window's from now on.</summary>
    private WorkspaceState TakeArranged(State.ProjectState opening)
    {
        RestoreUnitTests(opening.UnitTests.Value);
        branchFavorites = opening.GitBranches.Value;
        session.Vcs.SignOff = opening.Commit.Value.SignOff;
        session.Vcs.GroupsByDirectory = opening.Commit.Value.GroupsByDirectory;
        session.Vcs.Returning = opening.Commit.Value.Returning;
        if (gitView?.Log.Branches is { } branches)
        {
            branches.Favorites = branchFavorites;
        }
        session.Keep(opening);
        database?.Keep(opening.Database, opening.DatabaseApart, state!.DatabaseLogins, opening.DatabaseFollowed);
        KeepConsolesSoon();
        WorkspaceState kept = opening.Workspace.Value;
        readmeClosed = kept.ReadmeClosed;
        terminalNames = kept.TerminalNames;
        if (kept.UnloadedProjects.Count > 0)
        {
            Explorer.Refresh();
        }
        // A folder open before the window kept state comes back to its view here; one just begun shows it already.
        explorerView = kept.ExplorerView;
        Explorer.ShowView(explorerView);
        upgradeNotes.Restore(kept.UpgradeNotes);
        attachScope = kept.AttachScope ?? Debugging.AttachScope.Anywhere;
        nugetKept = kept.NuGet;
        nuget?.Take(nugetKept);
        TakeShares(opening, kept);
        godotTemplatesStyle = kept.GodotTemplatesStyle;
        return kept;
    }

    /// <summary>The open folder, trusted since, has its documents in its .passenger from now on: what that holds comes in beside
    /// what the window has, the files it brings behind those open, and a console of DB Deck's open here goes on as the
    /// .passenger's.</summary>
    private void TakePlaced(string folder, State.ProjectState documents, State.PassengerPlace place)
    {
        if (heldFolder is not { } held || held.Folder != folder)
        {
            return;
        }
        heldFolder = (folder, documents);
        if (session.Folder != folder)
        {
            // Still opening: it takes them as it begins.
            return;
        }
        database?.Follow(place.ConsolesMoved);
        foreach (OpenDocument console in Editors.Documents.Where(d => place.ConsolesMoved.ContainsKey(d.Path)).ToList())
        {
            // Saved after it was copied, its copy is older, which the folder's watcher would read over what was typed.
            bool ours = !console.ChangedOnDisk();
            Editors.FollowSpelling(console, place.ConsolesMoved[console.Path]);
            if (ours && !console.IsSavedAt(console.Path))
            {
                Editors.SaveOver(console);
            }
        }
        WorkspaceState kept = TakeArranged(documents);
        HashSet<string> open = new(Editors.Documents.Select(d => d.Path), PathNames.Comparer);
        if ((kept.Editors?.AllTabs ?? []).Any(t => !open.Contains(t.Path)) || kept.EditorWindows.Any(Comes))
        {
            restoring = true;
            Editors.Restore(kept.Editors, [.. kept.EditorWindows.Where(Comes)], sharesOpened.Contains);
            restoring = false;
        }
        SayStateNews();
        // The answers of its repository were read as those of the state folder.
        IdeErrors.Observe(FollowRepositoryAsync(session));

        bool Comes(KeptEditorWindow window) => (window.Editors?.AllTabs ?? []).Any() && !window.Editors!.AllTabs.Any(t => open.Contains(t.Path));
    }

    /// <summary>The Structure tool window, built as it is first shown or asked for.</summary>
    public ToolWindows.StructureView StructureView => (ToolWindows.StructureView)Dock[ToolWindowIds.Structure].Content;

    /// <summary>The Structure window's view, built as it is first shown (<see cref="StructureView"/>) and wired then.</summary>
    private ToolWindows.StructureView MakeStructure()
    {
        structure = new ToolWindows.StructureView();
        structure.ActionRequested += (_, action) => Request(action);
        structure.Follow(() => Editors.Active is { } shown ? (shown.Path, shown.Name, Editors.CodeEditor.CaretPosition) : null,
            () => Editors.Active is { } shown ? DesignOutlineOf(shown) ?? session.OutlineOf(shown) : null);
        structure.GoToRequested += (_, row) =>
        {
            if (!ComponentRowChosen(row))
            {
                navigator.GoTo(row);
            }
        };
        structure.Chosen += (_, row) =>
        {
            if (!ComponentRowChosen(row))
            {
                IdeErrors.Observe(ShowSceneNodeAsync(row));
            }
        };
        structure.UsagesRequested += (_, row) =>
        {
            if (FindComponentUsages(row))
            {
                return;
            }
            NavigateTo(row.Path, row.Position);
            Request(AppActions.FindUsages);
        };
        return structure;
    }

    /// <summary>The tool windows' host.</summary>
    public Docking.DockHost DockHost => Dock;

    /// <summary>Goes to a file and position (go to definition, a usage), remembering where it came from for Back.</summary>
    public void NavigateTo(string path, TextPosition position) => navigator.NavigateTo(path, position);

    /// <summary>Goes to a place a language server names, in its lines (<see cref="Lsp.ServerLines"/>).</summary>
    public void NavigateTo(string path, Lsp.LspPosition at) => navigator.NavigateTo(path, ServerPlaces.PositionOf(Editors, path, at));

    /// <summary>The actions run from Find Action, the latest first, which it lists before anything is typed.</summary>
    private readonly List<string> recentActions = [];

    /// <summary>The ids of the actions run from Find Action, the latest first.</summary>
    public IReadOnlyList<string> RecentActions => recentActions;

    /// <summary>Find Action: every action by name, those that cannot run where it was opened greyed; the one chosen runs
    /// there as its shortcut would, or says why it cannot.</summary>
    public void ShowFindAction()
    {
        ActionContext context = actions!.Context();
        Navigation.ActionPopup popup = new(actions, context, recentActions);
        popups.Show(popup, chosen =>
        {
            if (chosen is null || chosen.Id == AppActions.FindAction || !Request(chosen.Id, context))
            {
                return;
            }
            recentActions.Remove(chosen.Id);
            recentActions.Insert(0, chosen.Id);
            if (recentActions.Count > 10)
            {
                recentActions.RemoveAt(recentActions.Count - 1);
            }
        });
    }

    /// <summary>Go to Pinned Value: the folder's pinned values, each expression by its line, in a popup narrowed as words are
    /// typed; the one chosen's line gone to, where it is unpinned.</summary>
    public Vcs.ChoicePopup ShowPins()
    {
        IReadOnlyList<Debugging.PinnedValue> pins = session.Debug.Breakpoints.Pins.All;
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(pins.Select(p => p.Path), ProjectNameOf);
        Vcs.ChoicePopup popup = new(TitleOf(AppActions.GoToPin), Debugging.DebuggingWords.SearchPins,
            [.. pins.OrderBy(p => p.Path, NameOrder.Instance).ThenBy(p => p.Line).Select(p => new Vcs.Choice(Words.Verbatim(p.Expression), Navigation.FilePlace.Of(p.Path, p.Line, apart), p, IsCode: true))],
            Refusals.NothingPinned);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is Debugging.PinnedValue pin)
            {
                NavigateTo(pin.Path, new TextPosition(pin.Line, 0));
            }
        });
        return popup;
    }

    /// <summary>A menu's quick list, which the action <paramref name="id"/> opens: the actions of the menu titled
    /// <paramref name="menu"/> that can run where it was asked (<see cref="MainMenu.RunnableIn"/>), with their keys, in a
    /// popup narrowed as words are typed; the one chosen runs there.</summary>
    private Vcs.ChoicePopup ShowQuickList(ActionContext context, [IdentifierOf(typeof(AppActions))] string id, string menu, Words placeholder, Words nothing)
    {
        ActionRegistry registry = actions!;
        Vcs.Choice[] runnable = [.. MainMenu.RunnableIn(registry, menu, context, id)
            .Select(action => new Vcs.Choice(registry[action]!.TitleWhere(context), registry.ShortcutsShown(action) ?? Words.Verbatim(string.Empty), action))];
        Vcs.ChoicePopup popup = new(TitleOf(id), placeholder, runnable, nothing);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is string action)
            {
                Request(action, context);
            }
        });
        return popup;
    }

    /// <summary>Unload Project: the project shows dimmed with nothing under it, and leaves the language server, the run
    /// configurations, the solution's builds and the test runner until it is reloaded, which the server loads it for (one a
    /// solution filter left out too); the folder keeps the choice.</summary>
    public void SetUnloaded(string project, bool unloaded)
    {
        if (!session.ChooseUnloaded(project, unloaded))
        {
            return;
        }
        if (unloaded)
        {
            IdeErrors.Observe(LeaveLanguageServerAsync(project));
        }
        else
        {
            session.CSharp?.Reload([project]);
        }
        Explorer.ShowProjectAgain(project);
        session.Configurations.Configure(Projects);
        Words done = unloaded ? WindowWords.ProjectUnloaded(session.ProjectShown(project)) : WindowWords.ProjectReloaded(session.ProjectShown(project));
        status.Text = done;
        ActionWork.Tell(true, done);
        FindTests();
        ShowSolutionProblems();
        ListPackagesAgain();
        KeepWorkspace();
    }

    /// <summary>The NuGet window's list made again, once it has one or while it shows, as the projects it is over changed.</summary>
    private void ListPackagesAgain()
    {
        if (nuget is { } shown && (shown.Rows.Count > 0 || shown.IsShown))
        {
            IdeErrors.Observe(shown.RefreshAsync());
        }
    }

    /// <summary>The language server let go of a project unloaded, the action under way until it has, so what an agent asks
    /// next has none of it.</summary>
    private async Task LeaveLanguageServerAsync(string project)
    {
        using Working? work = actions!.Work.Begin(AppActions.UnloadProject, WindowWords.UnloadingProject(session.ProjectShown(project)), stoppable: false);
        await (session.CSharp?.UnloadAsync([project]) ?? Task.CompletedTask);
    }

    /// <summary>A breakpoint's properties under its line (a method breakpoint's, its method's), or over it with no room there,
    /// never across it, its condition ready to type.</summary>
    public void ShowBreakpointPopup(Debugging.CodeBreakpoint breakpoint)
    {
        CodeEditor editor = Editors.CodeEditor;
        int line = breakpoint is Debugging.MethodBreakpoint method ? method.Line : ((Debugging.LineBreakpoint)breakpoint).Line;
        (double top, double foot) = editor.SpanOf(line);
        Point at = popups.PointIn(editor, new Point(editor.GutterPoint(line).X, foot + Gaps.Hair)) ?? new Point(100, 100);
        Debugging.BreakpointPopup popup = new(breakpoint, session.Debug.Breakpoints, actions!.Shortcut(AppActions.ViewBreakpoints));
        popup.Closed += (_, more) =>
        {
            popups.Close();
            if (more)
            {
                ShowBreakpoints(breakpoint);
            }
        };
        popups.Show(popup, at, clear: foot - top + (2 * Gaps.Hair));
        Dispatcher.UIThread.Post(popup.Properties.FocusCondition, DispatcherPriority.Loaded);
    }

    /// <summary>An open C# file's lambdas on a line that a breakpoint can be set in, by its latest parse.</summary>
    private static IReadOnlyList<Debugging.LambdaBreakpoints.Lambda> LambdasOn(OpenDocument document, int line) =>
        document.Syntax?.Current is { } parsed ? Debugging.LambdaBreakpoints.On(parsed, line) : [];

    /// <summary>The gutter menu's breakpoints of a line: on one with none, each kind to add; else, or on a line holding lambdas, the
    /// line's own, each lambda's, each XAML attribute's and each method's there, ticked where set, set or taken away as it is
    /// chosen, and Edit for each set.</summary>
    private List<Control> BreakpointItems(OpenDocument document, int line)
    {
        Debugging.BreakpointStore store = session.Debug.Breakpoints;
        IReadOnlyList<Debugging.CodeBreakpoint> there = store.On(document.Path, line);
        IReadOnlyList<Debugging.LambdaBreakpoints.Lambda> lambdas = LambdasOn(document, line);
        List<Control> items = [];
        if (there.Count == 0 && document.Language.HoldsBreakpoints)
        {
            (Words Title, Action<Debugging.LineBreakpoint>? Made)[] kinds = [(DebuggingWords.AddBreakpoint, null), (DebuggingWords.AddTracepoint, Debugging.BreakpointStore.MadeTracepoint),
                (DebuggingWords.AddTemporaryBreakpoint, Debugging.BreakpointStore.MadeTemporary), (Passenger.App.Vcs.VcsWords.AddSnapshotPoint, Debugging.BreakpointStore.MadeSnapshot)];
            items.AddRange(kinds.Select(kind => ToolWindows.ListMenus.Item(kind.Title, () => store.ToggleKind(document.Path, line, kind.Made))));
        }
        if (lambdas.Count == 0 && there.Count == 0)
        {
            return items;
        }
        if (items.Count > 0)
        {
            items.Add(new Separator());
        }
        List<(Words Name, Debugging.CodeBreakpoint Breakpoint)> set = [];
        if (there.OfType<Debugging.LineBreakpoint>().FirstOrDefault(b => !b.OnPart) is { } own)
        {
            Choice(WindowWords.LineBreakpointChoice, WindowWords.LineBreakpointNamed, own, () => store.Remove(own));
        }
        else if (there.Count > 0 && document.Language.HoldsBreakpoints)
        {
            Choice(WindowWords.LineBreakpointChoice, WindowWords.LineBreakpointNamed, null, () => store.Set(document.Path, line));
        }
        foreach (Debugging.LambdaBreakpoints.Lambda lambda in lambdas)
        {
            string name = Debugging.LambdaBreakpoints.Named(document.Text.Snapshot, lambda);
            Code(Choice(Words.Verbatim(name), WindowWords.BreakpointIn(name), session.Debug.OnLambda(document, lambda), () => session.Debug.ToggleLambda(document, lambda)));
        }
        foreach (Debugging.LineBreakpoint on in there.OfType<Debugging.LineBreakpoint>().Where(b => b.Attribute is not null))
        {
            Code(Choice(Words.Verbatim(on.Attribute!), WindowWords.BreakpointIn(on.Attribute!), on, () => store.Remove(on)));
        }
        foreach (Debugging.MethodBreakpoint on in there.OfType<Debugging.MethodBreakpoint>())
        {
            Choice(DebuggingWords.KindMethodBreakpoint, DebuggingWords.KindMethodBreakpoint, on, () => store.Remove(on));
        }
        if (set.Count > 0)
        {
            items.Add(new Separator());
        }
        foreach ((Words name, Debugging.CodeBreakpoint breakpoint) in set)
        {
            items.Add(ToolWindows.ListMenus.Item(set.Count == 1 ? ActionTitles.EditBreakpoint : WindowWords.EditNamedBreakpoint(name), () => ShowBreakpointPopup(breakpoint)));
        }
        return items;

        MenuItem Choice(Words shown, Words named, Debugging.CodeBreakpoint? on, Action toggle)
        {
            MenuItem choice = ToolWindows.ListMenus.Toggle(shown, on is not null, _ => toggle());
            items.Add(choice);
            if (on is not null)
            {
                set.Add((named, on));
            }
            return choice;
        }

        // Its code as the editor draws it.
        void Code(MenuItem choice)
        {
            choice.Classes.Add(StyleClasses.Code);
            choice.FontFeatures = CSharp.Fonts.Features(settings.Ligatures);
        }
    }

    /// <summary>A press on an icon of the gutter's marks: a test's menu, a route's or an .http request's, a run
    /// configuration's, a scene mark's menu or a feature step's test; false where the line has none of these.</summary>
    private bool PressMark(CodeEditor editor, OpenDocument document, GutterClick click)
    {
        if (document.TestMarks.Any(m => m.Line == click.Line))
        {
            ShowTestMenu(editor, document, click.Line);
            return true;
        }
        if (document.RouteMarks.Any(m => m.Line == click.Line))
        {
            if (Passenger.App.Endpoints.HttpFile.Is(document.Path))
            {
                ShowRequestMarkMenu(editor, document, click.Line);
            }
            else
            {
                ShowRouteMarkMenu(editor, document, click.Line);
            }
            return true;
        }
        if (document.RunMarks.Any(m => m.Line == click.Line))
        {
            ShowRunMarkMenu(editor, document, click.Line);
            return true;
        }
        return ShowSceneMarkMenu(editor, document, click.Line) || ShowStepRun(document, click.Line);
    }

    /// <summary>At a stop of the person's own, the Breakpoints window steps aside, its edits kept, so the stop's line it may
    /// stand over is seen; an agent's stop leaves the person's window be.</summary>
    private void StepAsideAtStop(Debugging.DebugSession stopped)
    {
        if (!AgentsOwn && !stopped.AgentDrives && Popup is Debugging.BreakpointsWindow breakpoints)
        {
            breakpoints.Close();
        }
    }

    /// <summary>The Breakpoints window, a breakpoint chosen in it, the XAML and GDScript errors' groups listed only where the
    /// folder has such files.</summary>
    public void ShowBreakpoints(Debugging.Breakpoint? chosen)
    {
        IReadOnlyList<string> files = FileIndex.Files;
        Debugging.BreakpointsWindow window = new(session.Debug.Breakpoints, chosen, ExceptionTypesAsync,
            path => Editors.Find(path) is { HoldsText: true } open ? Task.FromResult<TextSnapshot?>(open.Text.Snapshot)
                : FoundPaths.Askable(path) || sharesOpened.Contains(path) ? BackgroundWork.Run(() => EditorArea.Read(path)) : Task.FromResult<TextSnapshot?>(null),
            (files.Any(Passenger.App.Xaml.XamlService.IsXaml), files.Any(Passenger.App.Godot.GodotScriptAdapter.Takes)), session.Debug.LookOf) { Folder = Folder };
        window.Closed += (_, show) =>
        {
            popups.Close();
            if (show is Debugging.LineBreakpoint line)
            {
                NavigateTo(line.Path, new TextPosition(line.Line, line.Column ?? 0));
            }
            else if (show is Debugging.MethodBreakpoint { Path: { } path } method)
            {
                NavigateTo(path, new TextPosition(method.Line, 0));
            }
        };
        window.ExportRequested += (_, _) => IdeErrors.Observe(ExportBreakpointsAsync());
        window.ImportRequested += (_, _) => IdeErrors.Observe(ImportThenRefill());
        popups.Show(window);

        async Task ImportThenRefill()
        {
            await ImportBreakpointsAsync();
            window.Refill();
        }
    }

    /// <summary>The exception types Add .NET Exception Breakpoints offers: the solution's own, as the language server finds
    /// them, then the runtime's.</summary>
    private async Task<IReadOnlyList<string>> ExceptionTypesAsync()
    {
        IReadOnlyList<string> runtime = await BackgroundWork.Run(Debugging.ExceptionTypes.Runtime);
        IReadOnlyList<string> solution = [];
        if (session.CSharp?.Session is { IsLoaded: true } server)
        {
            try
            {
                solution = Debugging.ExceptionTypes.FromSymbols(await server.SymbolsAsync("Exception"));
            }
            catch (Lsp.LanguageServerFailed)
            {
                // The runtime's still are.
            }
        }
        return [.. solution.Concat(runtime).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The status bar and the title follow the file shown.</summary>
    private void UpdateStatus()
    {
        // The debugger's words for its stop stay through the change of file a stop or a step goes to.
        (Words? Text, ProblemSeverity? Severity, StatusPlace? Place) said = status.Said;
        status.ShowFile(Editors.Active, FolderNamed, Editors.CodeEditor, LanguageLabel());
        if (string.IsNullOrEmpty(status.Shown) && said.Text is { } before && Debugger.Summary is { } stop && before.Shown == stop.Shown)
        {
            status.SayAgain(said);
        }
        ShowTitle();
    }

    /// <summary>The window's title: the solution (or the project opened alone, or the folder) and the file its own
    /// editors show, an editor window in front or not; with nothing open, the Welcome window's.</summary>
    private void ShowTitle()
    {
        string? named = FolderNamed;
        OpenDocument? shown = Editors.ShownInMain;
        Words? file = shown is null ? null : shown.OfNoFile ? shown.Titled : Editors.NameOf(shown);
        this[ShownWords.TitleProperty] = file is null ? named is null ? Passenger.App.Welcome.WelcomeWords.WelcomeTitle : Words.Verbatim(named)
            : named is null ? file : WindowWords.TitleWithFile(Words.Verbatim(named), file);
        FollowInDiscord();
    }

    /// <summary>The file's language, with the language server's state beside it while it is not ready, or the work it
    /// reports under way (its projects loading, and how far) whenever there is some and there is an SDK to load them; a file no server can check says its
    /// language alone, the status bar's hollow mark saying why (<see cref="WhyFileUnchecked"/>).</summary>
    private Words LanguageLabel()
    {
        if (Editors.Active?.DatabaseTab is not null) { return ToolWindowTitles.Database; }
        // A tab of no file names no language of its own.
        Words language = Words.Verbatim(Editors.ActiveFile is { } file ? file.Language.Name : string.Empty);
        if (Editors.ActiveFile is { } active && Web.WebLanguages.LanguageOf(active.Path) is not null)
        {
            if (session.Web?.CannotStart(active) == true)
            {
                return language;
            }
            // A web file's server, not C#'s, is what it waits on; one named as its language is said once (TypeScript's TypeScript).
            return (session.Web?.StateOf(active) ?? session.Web?.DetailOf(active)) is { IsEmpty: false } said
                ? said.English.StartsWith(language.English + " ", StringComparison.Ordinal) ? said : WindowWords.LanguageSaying(language, said)
                : language;
        }
        CSharpService? csharp = session.CSharp;
        // Without an SDK its projects take it loads none, whatever it says of its work: the banner says what is missing.
        Words? work = LoadsNothing && csharp is not ({ IsStopped: true } or { Unavailable: not null }) ? null
            : csharp?.Progress ?? (csharp is { IsReady: false, State: { IsEmpty: false } state } ? state : null);
        return work is null ? language : language.IsEmpty ? work : WindowWords.LanguageSaying(language, work);
    }

    /// <summary>The status bar's caret and Vim mode words worded again, as <see cref="caretWords"/> runs it.</summary>
    private void UpdateCaret() => status.ShowCaret(CaretShown);

    /// <summary>The editor whose caret the status bar words and Find in Files starts from: the one shown, while it shows text.</summary>
    private CodeEditor? CaretShown => Editors.Active is { HoldsText: true } ? Editors.CodeEditor : null;

    private void OnProjectClicked(object? sender, RoutedEventArgs e) => ShowProjectMenu();

    /// <summary>The project badge's two letters: the first two words' initials, or a lone word's first two
    /// letters.</summary>
    internal static string Initials(string name)
    {
        string[] words = name.Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
        string letters = words.Length switch
        {
            0 => "?",
            1 => TextCuts.First(words[0], 2),
            _ => TextCuts.First(words[0], 1) + TextCuts.First(words[1], 1),
        };
        return letters.ToUpperInvariant();
    }
}
