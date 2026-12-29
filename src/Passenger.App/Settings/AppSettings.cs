using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Vcs;

namespace Passenger.App.Settings;

/// <summary>What a person has set in Settings: the theme, the editor's and the terminal's font, the shell. Kept in the
/// store's <c>settings.json</c> (only by the window a person uses: a headless IDE starts on the defaults and keeps
/// nothing); a value the file lacks takes its default, and one out of range is brought into it.</summary>
public sealed record AppSettings : IStateDocument<AppSettings>
{
    /// <summary>The smallest font Settings offers; a size read from the file is brought between it and the largest.</summary>
    public const double MinFontSize = ThemeFiles.LeastFontSize;

    public const double MaxFontSize = ThemeFiles.MostFontSize;

    /// <summary>Passenger's own size for the code, where neither the person nor the theme gives one.</summary>
    public const double OwnCodeSize = 13;

    /// <summary>Passenger's own size for rendered Markdown's words, where the person gives none.</summary>
    public const double OwnMarkdownSize = 14;

    /// <summary>The names that soft-wrap at first.</summary>
    public const string DefaultSoftWrapFiles = "*.md; *.txt; *.rst; *.adoc";

    /// <summary>Dark or light, or as the system is.</summary>
    public ThemeChoice Theme { get; init; } = ThemeChoice.System;

    /// <summary>The language Passenger's words are read in, by its tag ("en", "fr"), or null to follow the system's
    /// preferred languages (<see cref="LanguageSetting"/>).</summary>
    public string? DisplayLanguage { get; init; }

    /// <summary>The theme, by its source and name, or null for Passenger's own, each in the dark or light <see cref="Theme"/>
    /// says.</summary>
    public SourcedTheme? Look { get; init; }

    /// <summary>The code's colours, a code colour scheme by its source and name (Dark or Light as the theme is, over the
    /// theme's ground, so the areas stay told apart), or null for the theme's own.</summary>
    public SourcedTheme? ColourScheme { get; init; }

    /// <summary>Whether High Contrast shows in the theme's and the scheme's place while the system asks for high contrast.</summary>
    public bool FollowSystemContrast { get; init; } = true;

    /// <summary>The colours of tests', changes' and signatures' states: the theme's own, or the colour-blind safe palette over it.</summary>
    public StatePalette StatePalette { get; init; }

    /// <summary>Whether a plain folder, one Passenger draws nothing apart for, shows a folder's icon beside its chevron, or its
    /// chevron alone.</summary>
    public bool PlainFolderIcons { get; init; } = true;

    /// <summary>Whether a plain folder's icon is drawn filled rather than as an outline, a solution folder's then as the
    /// outline, so it never passes for a folder on disk; nothing while plain folders show their chevrons alone.</summary>
    public bool FilledFolderIcons { get; init; }

    /// <summary>The theme sources the person added, each as <see cref="ThemeSource"/> keeps it, beside Passenger's themes
    /// repository, which every Passenger lists.</summary>
    [KeepsOrSends]
    public IReadOnlyList<string> ThemeSources { get; init; } = [];

    /// <summary>"Merge main menu with window title", which Linux alone offers: the toolbar is the window's title bar
    /// (its window buttons at its right) rather than a strip under the system's. On at first, since the frame Passenger
    /// draws moves, resizes and maximizes as the window manager's own does on GNOME.</summary>
    public bool MergeMainMenuWithWindowTitle { get; init; } = true;

    /// <summary>How the main menu stands on the toolbar, where the system has no menu bar of its own, as the person set it, or
    /// null where they set none: the theme's, else behind its button (<see cref="MainMenuAs"/>).</summary>
    public MainMenuLook? MainMenuLook { get; init; }

    /// <summary>Where the toolbar's buttons stand as the person set it, or null where they set none: the theme's, else at the
    /// title bar's ends (<see cref="ToolbarAt"/>).</summary>
    public ToolbarPlace? Toolbar { get; init; }

    /// <summary>The window's typeface by its family's name, <see cref="WindowFontNames.SystemUi"/> for the system's own UI
    /// font, or null for the Inter Passenger carries.</summary>
    public string? WindowFontFamily { get; init; }

    /// <summary>The whole interface's scale, on top of the screen's own DPI scaling.</summary>
    public double DisplayScale { get; init; } = 1;

    /// <summary>Where each editor group's tabs stand as the person set it, or null where they set none: the theme's, else
    /// across the top (<see cref="TabsPlace"/>).</summary>
    public EditorTabsPlace? EditorTabs { get; init; }

    /// <summary>How docked tool windows are named as the person set it, or null where they set none: the theme's, else by
    /// stripe icons alone (<see cref="ToolWindowsAs"/>).</summary>
    public ToolWindowLook? ToolWindowLook { get; init; }

    /// <summary>What closing a tool window does to its stripe icon as the person set it, or null where they set none: the
    /// theme's, else keeps it (<see cref="ClosedWindows"/>).</summary>
    public ClosedToolWindows? ClosedToolWindows { get; init; }

    /// <summary>Where Find in Files' results stay as the person set it, or null where they set none: the theme's, else in
    /// its popup alone (<see cref="FindResultsIn"/>).</summary>
    public FindResults? FindResults { get; init; }

    /// <summary>When the side tool windows run the window's whole height, the bottom ones between them.</summary>
    public WideLayout WideLayout { get; init; }

    /// <summary>The code font by its family's name, or null for the one Passenger carries.</summary>
    public string? EditorFontFamily { get; init; }

    /// <summary>The code's size in points as the person set it, or null where they set none: the theme's, else
    /// <see cref="OwnCodeSize"/> (<see cref="CodeSize"/>).</summary>
    public double? EditorFontSize { get; init; }

    /// <summary>The size in points of rendered Markdown's words (What's New, a Markdown file's preview) as the person set it,
    /// by hand or with the wheel's zoom over them, or null where they set none: <see cref="OwnMarkdownSize"/>
    /// (<see cref="MarkdownSize"/>).</summary>
    public double? MarkdownFontSize { get; init; }
    public double EditorLineSpacing { get; init; } = 1.2;

    /// <summary>How broad the editor's caret is, and the terminal's line and underline cursors, in the window's units.</summary>
    public double CaretWidth { get; init; } = Passenger.Editor.Carets.DefaultWidth;
    public bool Ligatures { get; init; }

    /// <summary>How the gutter numbers the lines: not at all (and no gutter), each by its own number, or each by how far it
    /// stands from the caret's line.</summary>
    public Editor.LineNumbering LineNumbers { get; init; } = Editor.LineNumbering.On;

    /// <summary>The navigation bar over each editor of a file with an outline, naming where its caret is.</summary>
    public bool ShowNavigationBar { get; init; } = true;

    /// <summary>Rainbow braces: brackets coloured by how deeply they nest.</summary>
    public bool RainbowBraces { get; init; } = true;

    /// <summary>Vim mode: the code editors take keys by Vim's normal and insert modes before the keymap.</summary>
    public bool VimMode { get; init; }

    /// <summary>Vim mode's Ctrl keys (<see cref="Passenger.Editor.Vim.CtrlKeys"/>) the keymap takes instead, by Vim's names ("&lt;C-r&gt;"),
    /// a space between each; Vim mode takes those not named (<see cref="Declared.VimKeysToKeymap"/>).</summary>
    public string VimKeysToKeymap { get; init; } = string.Empty;

    /// <summary>In XAML, XML, MSBuild's files and HTML, a start tag's '>' writes its end tag after the caret, and "&lt;/"
    /// the open element's name.</summary>
    public bool CloseTags { get; init; } = true;

    /// <summary>Tab steps over a closing bracket or quote the typing help wrote after the one typed, where the caret
    /// stands right before it, rather than indenting; on until turned off.</summary>
    public bool TabStepsOverClosers { get; init; } = true;

    /// <summary>A pasted block's lines move together to the level of the line it is pasted at, as a step of Undo after the paste's;
    /// off, or by Paste as Plain Text, they stand as they came.</summary>
    public bool IndentPasted { get; init; } = true;

    /// <summary>In C#, a method chosen from the completion list by Enter, Tab or a click is written called, its parentheses
    /// after it and the caret between them where it takes arguments; off, its name alone.</summary>
    public bool CompletionParentheses { get; init; } = true;

    /// <summary>In C#, the ';' that ends a statement formats the statement, the '}' that closes a block formats the block,
    /// and Enter between a '{' and its '}' lays the '{' out, as Reformat Code lays them out, joined to the key's step of
    /// Undo; off, all stay as typed.</summary>
    public bool FormatOnType { get; init; } = true;

    /// <summary>The XAML workspace: an Avalonia or WPF file opens beside its preview and, while its app runs, its Live Visual
    /// Tree, an element chosen in any of the three chosen in the others.</summary>
    public bool XamlWorkspace { get; init; }

    /// <summary>On Windows, a Windows Forms form or user control opened whole (from the Explorer, Go to File or the system)
    /// shows its design, the form layout turned to it where it showed the code alone; off, it shows its code. Opened at a
    /// place in its code, it shows its code either way.</summary>
    public bool OpenFormsInDesigner { get; init; } = true;

    /// <summary>Whether the card the pointer brings over C# says the symbol's whole documentation at once, as Quick
    /// Documentation does, rather than offering it.</summary>
    public bool FullDocumentationOnHover { get; init; }

    /// <summary>Parameter name hints: an argument's parameter shown before it where the call does not say it.</summary>
    public bool ParameterHints { get; init; } = true;

    /// <summary>Type name hints: the type of a <c>var</c>, a lambda's parameter or a target-typed <c>new</c> shown
    /// after it where the code does not say it.</summary>
    public bool TypeHints { get; init; } = true;

    /// <summary>Interceptor hints: a mark after the name of each C# call a source generator's interceptor takes the place
    /// of, whose card names the interceptor and whose Go to Declaration gesture goes there.</summary>
    public bool InterceptorHints { get; init; } = true;

    /// <summary>The light bulb in the gutter beside the caret's line where Show Fixes and Refactorings lists something: wherever
    /// it does, at first; only where it lists a fix; or never.</summary>
    public FixesMarked MarkFixes { get; init; }

    /// <summary>Signposts: a row above each C# type and member saying how many places use it, what implements, overrides or
    /// derives from it, who changed it most, and how complex its control flow is. Each word can be pressed for details.</summary>
    public bool Signposts { get; init; } = true;

    public bool SignpostUsages { get; init; } = true;

    public bool SignpostInheriting { get; init; } = true;

    public bool SignpostAuthors { get; init; } = true;

    /// <summary>Signposts' cognitive complexity of each C# function, in green, yellow or red.</summary>
    public bool SignpostComplexity { get; init; } = true;

    /// <summary>The least score a function shows its complexity at.</summary>
    public int SignpostComplexityMinimum { get; init; } = 3;

    /// <summary>The least score shown in yellow, those under it green.</summary>
    public int SignpostComplexityYellowFrom { get; init; } = 8;

    /// <summary>The least score shown in red, never below <see cref="SignpostComplexityYellowFrom"/>.</summary>
    public int SignpostComplexityRedFrom { get; init; } = 16;

    /// <summary>"Soft-wrap these files": a file whose name matches <see cref="SoftWrapFiles"/> opens with its lines
    /// wrapped at the editor's width (View, Active Editor, Soft-Wrap turns it on and off for one file).</summary>
    public bool SoftWrap { get; init; } = true;

    /// <summary>The names that soft-wrap, as masks: <c>*</c> and <c>?</c> as wildcards, <c>;</c> between
    /// them.</summary>
    public string SoftWrapFiles { get; init; } = DefaultSoftWrapFiles;

    /// <summary>"Use the original line's indent for wrapped fragments": a wrapped line's rows after its first start
    /// where its text does.</summary>
    public bool SoftWrapIndent { get; init; } = true;

    /// <summary>Show whitespaces: spaces drawn as dots and tabs as arrows (View, Active Editor, Show Whitespaces turns
    /// it on and off for one file).</summary>
    public bool ShowWhitespaces { get; init; }

    /// <summary>"Show sticky lines": the headings of the blocks the first line in sight is inside stay at the editor's top as
    /// it scrolls, on at first.</summary>
    public bool StickyLines { get; init; } = true;

    /// <summary>"Maximum sticky lines": the member's, then the innermost of them, never more than a third of the view.</summary>
    public int StickyLineCount { get; init; } = 3;

    /// <summary>"Indentation guides": a line down each block, the caret's stronger, coloured by level at first, each in its
    /// brackets' colour as rainbow braces are.</summary>
    public Editor.GuideStyle IndentGuides { get; init; } = Editor.GuideStyle.Levels;

    /// <summary>"Show line length guide": a line at the column a file's <c>max_line_length</c> names, else at
    /// <see cref="RulerColumn"/>.</summary>
    public bool ShowRuler { get; init; } = true;

    /// <summary>"Line length": the column the line length guide stands at where a file names none, 0 for none.</summary>
    public int RulerColumn { get; init; }

    /// <summary>Show code map: the rows drawn as coloured blocks in a wider scroll bar beside the error stripe, off at
    /// first.</summary>
    public bool ShowCodeMap { get; init; }

    /// <summary>The code map's width, in pixels, which a drag of its left edge sets too.</summary>
    public double CodeMapWidth { get; init; } = Passenger.Editor.CodeEditor.DefaultCodeMapWidth;

    /// <summary>"Change font size with Ctrl+Mouse Wheel" (Command on macOS): off at first, so the wheel only
    /// scrolls.</summary>
    public bool WheelZoom { get; init; }

    /// <summary>The lines a notch of the mouse wheel scrolls as the person set them, or null for the system's
    /// (<see cref="SystemWheel"/>).</summary>
    public int? WheelLines { get; init; }

    /// <summary>"Middle click": what a middle click on the editor's text does with no modifier held, the keymap's gesture at
    /// first (Go to Declaration, a column's drag), or autoscroll.</summary>
    public MiddleClick MiddleClick { get; init; }

    /// <summary>"Reformat on save": a save (File, Save All) first reformats each changed file as Reformat Code does, but one
    /// a language's own on-save formatting takes (Prettier's Run on save, GDScript's Reformat on save).</summary>
    public bool ReformatOnSave { get; init; }

    /// <summary>"Optimize imports on save": a save (File, Save All) first removes a changed C# file's unused usings and sorts
    /// the rest, as Optimize Imports does, before Reformat on save.</summary>
    public bool OptimizeImportsOnSave { get; init; }

    /// <summary>"C# formatter": what lays C# out for Reformat Code, Code Cleanup and Reformat on save, Passenger's own (the
    /// language server's) at first.</summary>
    public CSharpFormatter CSharpFormatter { get; init; }

    /// <summary>"Ensure a final line break on save": every save, autosave too, ends a file with a line break where no
    /// .editorconfig sets <c>insert_final_newline</c> for it.</summary>
    public bool EnsureFinalLineBreak { get; init; }

    public double TerminalFontSize { get; init; } = 13;
    /// <summary>The terminal's own font by its family's name, or null for the code font in force.</summary>
    public string? TerminalFontFamily { get; init; }
    public bool TerminalCopyOnSelection { get; init; }
    public bool TerminalCursorBlinking { get; init; }
    public Passenger.Terminal.CursorShape TerminalCursorStyle { get; init; } = Passenger.Terminal.CursorShape.Block;

    /// <summary>Code Folding, Fold by default: the comments a file begins with fold as it opens (a file keeps the folds
    /// it closed with instead, once it has some).</summary>
    public bool FoldFileHeader { get; init; } = true;

    /// <summary>Fold by default: the usings.</summary>
    public bool FoldImports { get; init; } = true;

    /// <summary>Fold by default: documentation comments.</summary>
    public bool FoldDocComments { get; init; }

    /// <summary>Fold by default: the members' bodies.</summary>
    public bool FoldMethodBodies { get; init; }

    /// <summary>Fold by default: #region to #endregion (Preprocessor regions).</summary>
    public bool FoldPreprocessorRegions { get; init; } = true;

    /// <summary>Fold by default: block comments over several lines, and runs of line comments.</summary>
    public bool FoldComments { get; init; }

    /// <summary>Fold by default: XML elements, in the project files too.</summary>
    public bool FoldXmlTags { get; init; }

    /// <summary>Whether Run runs under dotnet watch, so a save applies its edits to the running program (Hot Reload),
    /// and an edit that cannot be applied restarts it.</summary>
    public bool HotReload { get; init; }

    /// <summary>Hot Reload when debugging (Edit and Continue): Debug launches the program so its code can change as it
    /// runs, Apply Hot Reload Changes applies the edits, and edits made while it is paused are applied as it goes
    /// on.</summary>
    public bool HotReloadWhileDebugging { get; init; } = true;

    /// <summary>"Apply changes to the running program when you save": a save of the person's, never an autosave, applies the
    /// edits that wait, C#, Razor, XAML and form designs alike, to what is run and debugged.</summary>
    public bool HotReloadOnSave { get; init; } = true;

    /// <summary>An edit Hot Reload cannot apply (a rude edit) restarts the debugged program, built again with the same
    /// configuration and breakpoints, without asking; off, the restart is asked first.</summary>
    public bool RestartOnRudeEdit { get; init; } = true;

    /// <summary>"When the debugger stops": what a stop of a program the person debugs (a breakpoint, an exception, a step's
    /// end) does while they are in another program: the window comes to the front, asking for them where the system keeps
    /// the other in front; only asks for them; or nothing. An agent's debugging never brings it forward.</summary>
    public DebuggerStop WhenDebuggerStops { get; init; } = DebuggerStop.ComeForward;

    /// <summary>Whether each stop's line says how long the program ran to it, since its last continue, step or start. On at
    /// first; a look, previewed before Apply.</summary>
    public bool ShowElapsedAtStops { get; init; } = true;

    /// <summary>Whether a stop fades the code ahead of it its values say won't run, and shows the values its locals will take
    /// after the lines ahead, read with none of the program's code run. On at first; a look, previewed before Apply.</summary>
    public bool GreyCodeAhead { get; init; } = true;

    /// <summary>Whether steps and stops keep to the user's own code (Just My Code); off, they go into libraries' code, shown
    /// from its symbols or Source Link or decompiled. On at first; a program debugged takes a change as it runs.</summary>
    public bool JustMyCode { get; init; } = true;

    /// <summary>Whether each program Passenger starts under its .NET debugger records its own code's calls from its start
    /// (step back debugging). On at first; a program takes it as it starts, and stops recording as it is turned off.</summary>
    public bool RecordCalls { get; init; } = true;

    /// <summary>The calls a second each method records at most while a program records, those past it left out and counted;
    /// 0 for no limit. 10,000 at first; a program recording takes a change as it runs.</summary>
    public int RecordedCallsASecond { get; init; } = DefaultRecordedCallsASecond;

    /// <summary>The calls a second each method records at most, as Passenger starts.</summary>
    public const int DefaultRecordedCallsASecond = 10_000;

    /// <summary>Whether a library with no symbols of its own has its PDB fetched from <see cref="SymbolServerAddresses"/>,
    /// its Source Link then giving its own source: a debugged library's before it is decompiled, a theme's for its XAML. On
    /// at first; each debugging session starts with it.</summary>
    [KeepsOrSends]
    public bool SymbolServers { get; init; } = true;

    /// <summary>The symbol servers asked in turn while <see cref="SymbolServers"/> is on, by their addresses, apart by ';':
    /// Microsoft's, for .NET's own, and NuGet.org's at first.</summary>
    [KeepsOrSends]
    public string SymbolServerAddresses { get; init; } = "https://msdl.microsoft.com/download/symbols; https://symbols.nuget.org/download/symbols";

    /// <summary>The symbol servers every request for a library's symbols asks, in turn: none while the person has them off,
    /// else those <see cref="Passenger.Core.SymbolKey.Variable"/> names in place of those listed (a stand-in's, or none),
    /// else those listed.</summary>
    public IReadOnlyList<string> SymbolServersInForce() =>
        !SymbolServers ? []
        : Passenger.Core.SymbolKey.StandIns is { } standIns ? [.. standIns.Select(standIn => standIn.AbsoluteUri)]
        : SymbolServerAddresses.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Whether Run, Debug or Profile of a configuration that runs asks first, rather than stopping what runs of it
    /// and starting it again at once: Stop and Rerun, Stop alone, or Cancel. On at first; an agent's start, and one in a
    /// window nobody sees, never asks.</summary>
    public bool AskBeforeRerun { get; init; } = true;

    /// <summary>"Profile async operations": whether Profile and Attach Profiler record the runtime's task events beside the
    /// samples, which the Profiler's Async page reads. Off at first, as they slow a busy program and show on the other pages.</summary>
    public bool ProfileAsyncOperations { get; init; }

    /// <summary>"Open the Build window as a build starts": the Build menu's builds, rebuilds and cleans open the Build
    /// window as they start.</summary>
    public bool OpenBuildWindowOnBuild { get; init; } = true;

    /// <summary>"Open it too for the build before Run, Debug or Profile": that build opens it too, while the setting above
    /// is on. Off at first, so a run's build leaves the bottom panel as it was. A test run's build never opens it.</summary>
    public bool OpenBuildWindowOnImplicitBuild { get; init; }

    /// <summary>"Bring the Build window forward as a build ends": which builds bring the Build window forward as they end,
    /// whatever started them.</summary>
    public BuildResultsMode ShowBuildResults { get; init; } = BuildResultsMode.ForErrors;

    /// <summary>A program to be published with native AOT is looked through by the AOT compiler after each build that succeeds
    /// (<see cref="Workspace.AotReadiness"/>), in the background; off, it is not, for a machine short of memory.</summary>
    public bool AnalyzeForAot { get; init; } = true;

    /// <summary>Solution-wide analysis: every file's errors in Problems as code changes, without a build. On at first
    /// (<see cref="CSharp.CSharpService.SolutionWideByDefault"/>); Settings and the status bar turn it off and on.</summary>
    public bool SolutionWideAnalysis { get; init; } = CSharp.CSharpService.SolutionWideByDefault;

    /// <summary>Autosave on frame deactivation: every changed file saved when the focus goes to another program or to
    /// the terminal.</summary>
    public bool SaveOnDeactivation { get; init; } = true;

    /// <summary>"Save files if the IDE is idle": every changed file saved once no key or click has come for <see
    /// cref="IdleSeconds"/>.</summary>
    public bool SaveWhenIdle { get; init; }

    public int IdleSeconds { get; init; } = 15;

    /// <summary>How long the first key of a shortcut of two keys waits for its second before it is forgotten, in seconds.</summary>
    public double ChordWaitSeconds { get; init; } = 2;

    /// <summary>"Reopen projects on startup": started with nothing named, the window opens the folder or solution
    /// opened last, rather than the Welcome screen.</summary>
    public bool ReopenProjectsOnStartup { get; init; } = true;

    /// <summary>Whether Passenger keeps the folders, solutions and projects opened lately, which the Welcome screen, File,
    /// Recent Solutions and the system's own lists show and a start reopens; off, the list is cleared and nothing new is kept.</summary>
    [KeepsOrSends]
    public bool KeepRecentSolutions { get; init; } = true;

    /// <summary>"Show README when opening a folder": a folder or solution opened with no kept tabs opens its top
    /// README in the Markdown preview until closed.</summary>
    public bool ShowReadmeOnOpen { get; init; } = true;

    /// <summary>"Open project in": where a solution or folder opened from a window that has one goes, a window of its
    /// own, that window's place, or asked each time (Open Solution's This Window and New Window).</summary>
    public OpenProjectIn OpenProjectIn { get; init; } = OpenProjectIn.Ask;

    /// <summary>"Confirm before closing": whether Passenger asks the person before it quits (Exit, the system's Quit, the last
    /// window's close) or before any of its windows closes; never at first.</summary>
    public ConfirmClosing ConfirmBeforeClosing { get; init; } = ConfirmClosing.Never;

    /// <summary>Check IDE updates: the person's window asks GitHub for Passenger's latest release as it starts and once
    /// a day, and an installed Passenger downloads a newer one to install as it restarts. Off, nothing is asked unless
    /// Help, Check for Updates is chosen, and nothing is downloaded at all.</summary>
    [KeepsOrSends]
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>Get preview releases as the person set it, or null where they set none, which follows the copy: on in a
    /// preview, off in a stable release (<see cref="GetsPreviews"/>).</summary>
    [KeepsOrSends]
    public bool? GetPreviewReleases { get; init; }

    /// <summary>Whether a copy of the version <paramref name="running"/> is offered previews.</summary>
    public bool GetsPreviews(string running) => PreviewsFor(running) != Updates.PreviewsTaken.None;

    /// <summary>Which previews a copy of the version <paramref name="running"/> is offered: a preview's copy whose person set
    /// nothing gets them until a stable release is newer, and is on stable releases from there on.</summary>
    public Updates.PreviewsTaken PreviewsFor(string running) => GetPreviewReleases switch
    {
        true => Updates.PreviewsTaken.Every,
        false => Updates.PreviewsTaken.None,
        null => Passenger.Core.VersionOrder.IsPrerelease(running) ? Updates.PreviewsTaken.UntilStable : Updates.PreviewsTaken.None,
    };

    /// <summary>How much of a Run, Build or Debug console's text is kept, in KB, the oldest lines dropped past
    /// it.</summary>
    public int ConsoleBufferKb { get; init; } = ToolWindows.OutputView.DefaultLimitKb;

    /// <summary>The consoles' text size in points as the person set it, or null where they set none: the code's
    /// (<see cref="ConsoleSize"/>).</summary>
    public double? ConsoleFontSize { get; init; }

    /// <summary>The keymap the person's keys follow, Settings' Keymap: Visual Studio's at first, so a settings.json
    /// without one keeps the keys it had.</summary>
    public Passenger.Editor.KeymapPreset Keymap { get; init; } = Passenger.Editor.KeymapPreset.VisualStudio;

    /// <summary>The person's shortcuts over the Visual Studio keymap's, by action, in keymap notation ("meta shift K"); an
    /// empty list unbinds the action.</summary>
    public Dictionary<string, string[]> Shortcuts { get; init; } = [];

    /// <summary>The person's shortcuts over the VS Code keymap's, kept apart from Visual Studio's, so a shortcut set over
    /// one keymap is never put over the other.</summary>
    public Dictionary<string, string[]> VSCodeShortcuts { get; init; } = [];

    /// <summary>The person's shortcuts over the IntelliJ IDEA keymap's, kept apart from the others' as VS Code's are.</summary>
    public Dictionary<string, string[]> IntelliJShortcuts { get; init; } = [];

    /// <summary>The person's shortcuts over the Emacs keymap's, kept apart from the others' as VS Code's are.</summary>
    public Dictionary<string, string[]> EmacsShortcuts { get; init; } = [];

    /// <summary>The person's shortcuts over the keymap they chose (a method, so the settings agents list leave it out).</summary>
    public Dictionary<string, string[]> OwnShortcuts() => Keymap switch
    {
        Passenger.Editor.KeymapPreset.VSCode => VSCodeShortcuts,
        Passenger.Editor.KeymapPreset.IntelliJ => IntelliJShortcuts,
        Passenger.Editor.KeymapPreset.Emacs => EmacsShortcuts,
        _ => Shortcuts,
    };

    /// <summary>These settings with these as the person's shortcuts over the keymap they chose.</summary>
    public AppSettings WithOwnShortcuts(Dictionary<string, string[]> shortcuts) => Keymap switch
    {
        Passenger.Editor.KeymapPreset.VSCode => this with { VSCodeShortcuts = shortcuts },
        Passenger.Editor.KeymapPreset.IntelliJ => this with { IntelliJShortcuts = shortcuts },
        Passenger.Editor.KeymapPreset.Emacs => this with { EmacsShortcuts = shortcuts },
        _ => this with { Shortcuts = shortcuts },
    };

    /// <summary>The live templates as the person left them, by template: a built-in one's changes (its key the shortcut
    /// it ships with), and the whole of each they added (<see cref="TemplateChange"/>).</summary>
    public Dictionary<string, TemplateChange> LiveTemplates { get; init; } = [];

    /// <summary>Postfix Completion: the postfix templates turned off (false), by name; one not named is on.</summary>
    public Dictionary<string, bool> PostfixTemplates { get; init; } = [];

    /// <summary>Enable postfix completion: off, no postfix template is offered or expanded.</summary>
    public bool PostfixCompletion { get; init; } = true;

    /// <summary>Show postfix templates in completion autopopup: the list after a dot offers them, which Tab after one's
    /// name expands either way.</summary>
    public bool PostfixInCompletion { get; init; } = true;

    /// <summary>The terminal's shell, or null for the user's own login shell.</summary>
    public string? TerminalShell { get; init; }

    /// <summary>The Node.js the JavaScript, TypeScript, HTML, CSS and JSON language servers run on, or null for the
    /// first on the PATH as the login shell finds it.</summary>
    public string? NodeInterpreter { get; init; }

    /// <summary>The runtime the web language servers, ESLint and Prettier run on: the one the folder's lockfile says (Bun's
    /// or Deno's, else Node.js), or Node.js, Bun or Deno whatever it says.</summary>
    public RuntimeChoice WebRuntime { get; init; } = RuntimeChoice.FromLockfile;

    /// <summary>The browser a web app's page opens in, and Debug drives to debug a Blazor app's WebAssembly half, with
    /// arguments given every start of it, as one command line (<see cref="Run.PageBrowsers"/>); null for the system's default
    /// browser, and for debugging the Chromium one found (<see cref="Passenger.Core.ChromiumBrowsers"/>).</summary>
    public string? Browser { get; init; }

    /// <summary>The Godot a Godot project's game and editor run on, with arguments given every start of it, as one command
    /// line; null for the one found (<see cref="Passenger.Core.GodotExecutables"/>).</summary>
    public string? GodotExecutable { get; init; }

    /// <summary>Whether a running Godot game's values show after its scripts' members in the code.</summary>
    public bool GodotLiveValues { get; init; } = true;

    /// <summary>Whether the game GUT's and GoDotTest's tests run in shows its window, where it runs headless otherwise.</summary>
    public bool GodotTestsWindowed { get; init; }

    /// <summary>Whether a game Godot's editor plays through Passenger's addon is held at its start and debugged here.</summary>
    public bool GodotDebugPlays { get; init; } = true;

    /// <summary>Whether a node selected in Godot's editor shows here: its scene at the node, its script at its class.</summary>
    public bool GodotSelectionFollows { get; init; } = true;

    /// <summary>The Unity editor New Project makes a Unity project with, its executable with arguments given every start of it,
    /// as one command line; null for the newest Unity 7 installed where Unity Hub installs editors (<see cref="Passenger.Workspace.UnityNewProjects"/>).</summary>
    public string? UnityEditor { get; init; }

    /// <summary>ESLint's "Run for files" at first.</summary>
    public const string DefaultEslintFiles = "**/*.{js,ts,jsx,tsx,cjs,cts,mjs,mts,html,vue}";

    /// <summary>Prettier's "Run for files" at first.</summary>
    public const string DefaultPrettierFiles = "**/*.{js,ts,jsx,tsx,cjs,cts,mjs,mts,json,vue,astro}";

    /// <summary>ESLint: Automatic (the project's own eslint package, found from the file's folder up, and its
    /// configuration), Manual (<see cref="EslintPackage"/>) or Disabled. Its problems are shown as a file is
    /// typed.</summary>
    public ToolConfiguration Eslint { get; init; } = ToolConfiguration.Automatic;

    /// <summary>Manual ESLint configuration's package: the eslint package's folder (…/node_modules/eslint).</summary>
    public string? EslintPackage { get; init; }

    /// <summary>ESLint's "Run for files": the files it checks, a glob of their paths from the folder open.</summary>
    public string EslintFiles { get; init; } = DefaultEslintFiles;

    /// <summary>"Run eslint --fix on save": a save (File, Save All) first fixes what ESLint can fix in each file it checks.</summary>
    public bool EslintFixOnSave { get; init; }

    /// <summary>Prettier: Automatic (the project's own prettier package, found from the file's folder up), Manual (<see
    /// cref="PrettierPackage"/>) or Disabled.</summary>
    public ToolConfiguration Prettier { get; init; } = ToolConfiguration.Automatic;

    /// <summary>Manual Prettier configuration's package: the prettier package's folder (…/node_modules/prettier).</summary>
    public string? PrettierPackage { get; init; }

    /// <summary>Prettier's "Run for files": the files Reformat Code and a save format with it, a glob of their paths from the
    /// folder open.</summary>
    public string PrettierFiles { get; init; } = DefaultPrettierFiles;

    /// <summary>"Run on 'Reformat Code' action": Reformat Code formats the files <see cref="PrettierFiles"/> covers with
    /// Prettier, others with their language server.</summary>
    public bool PrettierOnReformat { get; init; } = true;

    /// <summary>"Run on save": a save (File, Save All) formats each file <see cref="PrettierFiles"/> covers with Prettier first.</summary>
    public bool PrettierOnSave { get; init; }

    /// <summary>Remote JSON Schemas, "Allow downloading JSON Schemas from remote sources": a JSON file's own
    /// <c>$schema</c> on the web is downloaded to check and complete it. Those Passenger carries never are.</summary>
    [KeepsOrSends]
    public bool DownloadJsonSchemas { get; init; } = true;

    /// <summary>Remote Stylesheets, "Allow downloading the stylesheets a page links from the web": a stylesheet a page links
    /// by its address on the web (a CDN's) is downloaded to complete, describe and check its classes. Off until the person
    /// allows it, so a page's links are never fetched unasked.</summary>
    [KeepsOrSends]
    public bool DownloadStylesheets { get; init; }

    /// <summary>"Container engine": the CLI the Containers window, container runs and checks reach the engine through
    /// (<see cref="Containers.EngineCli"/>); Automatically, Docker's where one is found, else on Windows WSL Containers'.</summary>
    public Containers.EngineCli ContainerEngine { get; init; }

    /// <summary>"Complete image tags from Docker Hub": the Dockerfile server asks Docker Hub for an image's tags, naming the
    /// image, as <c>FROM image:</c> is completed. Off, it asks Docker Hub nothing and offers no tags.</summary>
    [KeepsOrSends]
    public bool DockerHubTags { get; init; } = true;

    /// <summary>"Check Dockerfiles with BuildKit": as a Dockerfile opens and is saved, the engine's BuildKit runs its
    /// build checks on it with its own Dockerfile frontend (never a <c># syntax=</c> line's), reading each base image's
    /// metadata from its registry. Off, none runs (a compose file's hints and errors stay). On unless
    /// <c>PASSENGER_BUILDKIT_CHECKS</c> is off (<see cref="Containers.BuildKitChecks"/>).</summary>
    [KeepsOrSends]
    public bool BuildKitChecks { get; init; } = Containers.BuildKitChecks.ByDefault;

    /// <summary>Enable MCP Server: agents reaching the window through its socket (<c>passenger --mcp-attach</c>) are
    /// let in without asking. Off until the person turns it on, since any program running as them could then act with
    /// the IDE's permissions; off, the window asks the person before each agent's first call goes on.</summary>
    public bool McpServer { get; init; }

    /// <summary>The folders whose window lets agents in without asking (the question's Always for this folder), whatever
    /// <see cref="McpServer"/> says; Settings' Agents page lists them, each taken back by Remove. The person's alone:
    /// settings_set refuses it, as it refuses <see cref="McpServer"/>.</summary>
    public IReadOnlyList<string> AgentFolders { get; init; } = [];

    /// <summary>Offer to connect installed agents: Passenger looks for the agents installed on this computer, by their
    /// commands and their own settings files alone, and offers once to connect those that are not (<see
    /// cref="Agents.AgentConnector"/>). Off, it reads none of them, and Settings' Agents page lists none.</summary>
    [KeepsOrSends]
    public bool OfferAgents { get; init; } = true;

    /// <summary>Show activity in Discord: the Discord app on this computer shows "Playing Passenger" with Passenger's
    /// icon and what <see cref="DiscordShows"/> names to whoever can see the person's activity. On at first, naming
    /// nothing of the work; off, Discord is told nothing at all.</summary>
    [KeepsOrSends]
    public bool ShowInDiscord { get; init; } = true;

    /// <summary>What the activity names beyond Passenger: nothing at first (Passenger's own words and how long the solution
    /// has been open); the solution, or the solution and the file, only as the person chooses.</summary>
    [KeepsOrSends]
    public DiscordShown DiscordShows { get; init; } = DiscordShown.PassengerOnly;

    /// <summary>Whether the activity names only Passenger once no key, click or scroll has come for <see
    /// cref="DiscordIdleMinutes"/>.</summary>
    [KeepsOrSends]
    public bool DiscordIdle { get; init; } = true;

    /// <summary>How long without a key, click or scroll counts as idle: 5 minutes at first, up to a day.</summary>
    [KeepsOrSends]
    public int DiscordIdleMinutes { get; init; } = 5;

    /// <summary>A client's verbose protocol trace: every message to and from the C# language servers, the debugger and
    /// VSTest written to lsp.log, dap.log and vstest.log in the logs folder (<see cref="IdeLog.Traces"/>).</summary>
    public bool TraceProtocols { get; init; }

    /// <summary>Every program the IDE runs logged in passenger.log with its exit code and time, not only those that
    /// fail or take a while (<see cref="IdeLog.Programs"/>).</summary>
    public bool LogEveryProgram { get; init; }

    /// <summary>The diff's Highlighting Differences: the words that changed inside changed lines marked, at first; the
    /// diff's Settings changes it for every diff after.</summary>
    public DiffHighlighting DiffHighlighting { get; init; } = DiffHighlighting.Words;

    /// <summary>Whether a diff or a merge opens with its lines soft-wrapped, off at first: what a new one starts with, its
    /// own Settings and Soft-Wrap's keys turning it for that view alone.</summary>
    public bool DiffSoftWrap { get; init; }

    /// <summary>Whether the lists of changed files and the diffs say how many lines each change adds and removes ("+12 −3"),
    /// on at first; off, none are counted for a list.</summary>
    public bool ShowChangedLines { get; init; } = true;

    /// <summary>Where a diff opens (Show Diff, Compare With, a commit's file in the log, Compare Files): a tab of the
    /// editors at first, or a window of its own over the IDE's.</summary>
    public DiffPlace OpenDiffsIn { get; init; } = DiffPlace.Tab;

    /// <summary>What the person's checkout does with changes not yet committed: asked at first, or brought along as git
    /// carries them, or stashed (unstashed again on returning, or left in the stash list); asked wherever git cannot bring
    /// them. The question's Don't ask again sets it to the way chosen.</summary>
    public CheckoutChanges ChangesAtCheckout { get; init; } = CheckoutChanges.Ask;

    /// <summary>Whether Local History keeps each version of the open folder's files saved, changed elsewhere, deleted or
    /// moved; off, it keeps nothing new, and what it kept stays to read and put back.</summary>
    [KeepsOrSends]
    public bool KeepLocalHistory { get; init; } = true;

    /// <summary>Highlight Words in a change bar's popup: the words that changed marked in what the lines were and in
    /// the file while the popup is open; the popup's toggle changes it.</summary>
    public bool ChangePopupWords { get; init; } = true;

    /// <summary>When the sound cues play (<see cref="SoundCues"/>): while the system says a screen reader runs, at first, so
    /// a person who sees the screen hears none; always; or never.</summary>
    public SoundCuesPlayed SoundCues { get; init; } = SoundCuesPlayed.WithScreenReader;

    /// <summary>A sound as the caret comes to a line holding an error.</summary>
    public bool SoundOnErrorLine { get; init; } = true;

    /// <summary>A sound as the caret comes to a line holding a warning and no error.</summary>
    public bool SoundOnWarningLine { get; init; } = true;

    /// <summary>A sound as the caret comes to a line holding a breakpoint.</summary>
    public bool SoundOnBreakpointLine { get; init; } = true;

    /// <summary>A sound as the caret comes to a line that begins a folded region.</summary>
    public bool SoundOnFoldedLine { get; init; } = true;

    /// <summary>A sound as the caret comes to a line changed since the last commit.</summary>
    public bool SoundOnChangedLine { get; init; } = true;

    /// <summary>A sound as a build passes or fails, each its own.</summary>
    public bool SoundOnBuildEnd { get; init; } = true;

    /// <summary>A sound as a test run passes or fails, each its own.</summary>
    public bool SoundOnTestsEnd { get; init; } = true;

    /// <summary>A sound as the debugger stops the program the person debugs.</summary>
    public bool SoundOnDebuggerStop { get; init; } = true;

    /// <summary>A sound as a command the person ran in the terminal fails, where its shell tells.</summary>
    public bool SoundOnTerminalFailure { get; init; } = true;

    /// <summary>A sound as a save the person asked for is refused (a read-only file, one another program holds, a write
    /// the system refused).</summary>
    public bool SoundOnSaveRefused { get; init; } = true;

    /// <summary>"Show files with the same names as nested": the Solution view nests files by their nesting rules
    /// (Counter.razor.cs under Counter.razor), on until the Explorer's File Nesting... turns it off.</summary>
    public bool NestFiles { get; init; } = true;

    /// <summary>The Explorer's Always Select Opened File: the file shown chosen in it as another is shown or opened, on
    /// until its options turn it off.</summary>
    public bool AlwaysSelectOpenedFile { get; init; } = true;

    /// <summary>The Explorer's Open Files with Single Click: a plain click on a file's row opens it, the keys left on the
    /// row; off until its options turn it on.</summary>
    public bool OpenFilesWithSingleClick { get; init; }

    /// <summary>The Explorer's double-click or Enter on a project's row opens its project file, its arrow expanding it;
    /// on until turned off, when either expands or collapses the row.</summary>
    public bool OpenProjectFileOnDoubleClick { get; init; } = true;

    /// <summary>The code style for XAML (the XML formatter's options, with an attribute order and empty-element style),
    /// which Reformat Code lays out Avalonia's and WPF's XAML by, a file's .editorconfig over it.</summary>
    public Passenger.Xaml.Features.XamlFormatSettings XamlFormat { get; init; } = new();

    /// <summary>The code style for GDScript beyond its indentation (line length, blank lines, trailing commas), which
    /// Reformat Code lays scripts out by after Godot's style guide, a file's .editorconfig over it.</summary>
    public Passenger.Workspace.GDScript.GDScriptFormatSettings GDScriptFormat { get; init; } = new();

    /// <summary>"Reformat on save": a save (File, Save All) first reformats each changed GDScript as Reformat Code does.</summary>
    public bool GDScriptFormatOnSave { get; init; }

    /// <summary>How Reformat Code writes a SQL file's keywords: upper-case unless the person chooses otherwise.</summary>
    public Database.SqlKeywordCase SqlKeywords { get; init; } = Database.SqlKeywordCase.Upper;

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } =
        [StateStore.Unversioned, DiscordKeptAsItWas, MouseShortcutsKept, ThemesFromTheirRepository, CodeSizeOwnOnlyWhereSet, SolutionWideAnalysisOnAtFirst];

    /// <summary><see cref="AgentFolders"/> and <see cref="ThemeSources"/> are sets: a folder let in always (a source added)
    /// from one window while another's Settings takes back a different one stays.</summary>
    public static IReadOnlyList<string> Sets { get; } = [nameof(AgentFolders), nameof(ThemeSources)];

    /// <summary>The settings naming a program Passenger runs, or a package of code it loads (the terminal's shell, the Node.js
    /// the web servers run on, the browser pages open and are debugged in, the Godot games run on, the Unity editor New Project
    /// makes a Unity project with, ESLint's and Prettier's packages): the person's alone to change, which settings_set refuses
    /// an agent.</summary>
    public static IReadOnlySet<string> NamingPrograms { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(TerminalShell), nameof(NodeInterpreter), nameof(Browser), nameof(GodotExecutable), nameof(UnityEditor), nameof(EslintPackage), nameof(PrettierPackage),
    };

    /// <summary>The settings deciding which servers this machine sends requests to of its own accord (the symbol servers a
    /// library's symbols are downloaded from, and whether they are asked): the person's alone to change, which settings_set
    /// refuses an agent.</summary>
    public static IReadOnlySet<string> NamingServers { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(SymbolServers), nameof(SymbolServerAddresses),
    };

    /// <summary>Why a setting (a property's name) is the person's alone to change, in Refusals' words naming it as
    /// settings.json does (<paramref name="name"/>), which settings_set refuses an agent: whether agents are let in and
    /// where, whether Passenger hears of its own releases (security releases among them) and of previews, whether Local History keeps
    /// what an agent's changes write over, whether the solutions opened are kept, a program Passenger runs
    /// (<see cref="NamingPrograms"/>), a server it asks (<see cref="NamingServers"/>); null for one an agent may change.</summary>
    public static Passenger.Core.Words? PersonsAlone(string property, string name) =>
        property == nameof(McpServer) ? Refusals.McpServerIsThePersons
        : property == nameof(AgentFolders) ? Refusals.AgentFoldersAreThePersons
        : property == nameof(CheckForUpdates) ? Refusals.UpdateChecksAreThePersons
        : property == nameof(GetPreviewReleases) ? Refusals.PreviewsAreThePersons
        : property == nameof(KeepLocalHistory) ? Refusals.LocalHistoryIsThePersons
        : property == nameof(KeepRecentSolutions) ? Refusals.RecentSolutionsAreThePersons
        : NamingPrograms.Contains(property) ? Refusals.SettingNamesProgram(name)
        : NamingServers.Contains(property) ? Refusals.SettingNamesServers(name)
        : null;

    /// <summary>The settings a repository may set for its folders in its .passenger's settings.json, over the person's own
    /// (<see cref="RepositorySettingsState"/>): what a save or Reformat does to its files, how its code is checked, how the
    /// person's own Run, Debug and Profile run its programs, and its live templates, entry by entry. None starts, connects,
    /// sends or downloads anything by itself.</summary>
    public static IReadOnlySet<string> ByRepository { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(ReformatOnSave), nameof(OptimizeImportsOnSave), nameof(EnsureFinalLineBreak), nameof(CSharpFormatter), nameof(XamlFormat), nameof(GDScriptFormat),
        nameof(GDScriptFormatOnSave), nameof(SqlKeywords), nameof(EslintFiles), nameof(EslintFixOnSave), nameof(PrettierFiles), nameof(PrettierOnReformat),
        nameof(PrettierOnSave), nameof(SolutionWideAnalysis), nameof(SignpostComplexityMinimum), nameof(SignpostComplexityYellowFrom), nameof(SignpostComplexityRedFrom),
        nameof(HotReload), nameof(HotReloadWhileDebugging), nameof(HotReloadOnSave), nameof(JustMyCode), nameof(RecordCalls),
        nameof(RecordedCallsASecond), nameof(ProfileAsyncOperations), nameof(LiveTemplates),
    };

    /// <summary>Why every other setting is the person's alone, never a repository's, by its property (<see cref="PersonsOwn"/>).</summary>
    public static IReadOnlyDictionary<string, PersonsOwn> NotByRepository { get; } = new Dictionary<string, PersonsOwn>(StringComparer.Ordinal)
    {
        [nameof(Theme)] = PersonsOwn.Everywhere, [nameof(Look)] = PersonsOwn.Everywhere, [nameof(ColourScheme)] = PersonsOwn.Everywhere,
        [nameof(KeepLocalHistory)] = PersonsOwn.Everywhere, [nameof(KeepRecentSolutions)] = PersonsOwn.Everywhere,
        [nameof(DisplayLanguage)] = PersonsOwn.Everywhere, [nameof(FollowSystemContrast)] = PersonsOwn.Everywhere, [nameof(StatePalette)] = PersonsOwn.Everywhere,
        [nameof(DisplayScale)] = PersonsOwn.Everywhere, [nameof(WindowFontFamily)] = PersonsOwn.Everywhere, [nameof(EditorFontFamily)] = PersonsOwn.Everywhere,
        [nameof(ConsoleFontSize)] = PersonsOwn.Everywhere, [nameof(CaretWidth)] = PersonsOwn.Everywhere, [nameof(PlainFolderIcons)] = PersonsOwn.Everywhere,
        [nameof(FilledFolderIcons)] = PersonsOwn.Everywhere, [nameof(Keymap)] = PersonsOwn.Everywhere, [nameof(Shortcuts)] = PersonsOwn.Everywhere,
        [nameof(VSCodeShortcuts)] = PersonsOwn.Everywhere, [nameof(IntelliJShortcuts)] = PersonsOwn.Everywhere, [nameof(EmacsShortcuts)] = PersonsOwn.Everywhere,
        [nameof(TraceProtocols)] = PersonsOwn.Everywhere, [nameof(LogEveryProgram)] = PersonsOwn.Everywhere, [nameof(ContainerEngine)] = PersonsOwn.Everywhere,
        [nameof(MergeMainMenuWithWindowTitle)] = PersonsOwn.Layout, [nameof(MainMenuLook)] = PersonsOwn.Layout, [nameof(Toolbar)] = PersonsOwn.Layout, [nameof(EditorTabs)] = PersonsOwn.Layout,
        [nameof(ToolWindowLook)] = PersonsOwn.Layout, [nameof(ClosedToolWindows)] = PersonsOwn.Layout, [nameof(FindResults)] = PersonsOwn.Layout,
        [nameof(WideLayout)] = PersonsOwn.Layout, [nameof(XamlWorkspace)] = PersonsOwn.Layout, [nameof(OpenDiffsIn)] = PersonsOwn.Layout,
        [nameof(OpenBuildWindowOnBuild)] = PersonsOwn.Layout, [nameof(OpenBuildWindowOnImplicitBuild)] = PersonsOwn.Layout, [nameof(ShowBuildResults)] = PersonsOwn.Layout,
        [nameof(EditorFontSize)] = PersonsOwn.Sight, [nameof(EditorLineSpacing)] = PersonsOwn.Sight, [nameof(Ligatures)] = PersonsOwn.Sight,
        [nameof(LineNumbers)] = PersonsOwn.Sight, [nameof(ShowNavigationBar)] = PersonsOwn.Sight, [nameof(RainbowBraces)] = PersonsOwn.Sight,
        [nameof(IndentGuides)] = PersonsOwn.Sight, [nameof(ShowRuler)] = PersonsOwn.Sight, [nameof(RulerColumn)] = PersonsOwn.Sight, [nameof(MarkdownFontSize)] = PersonsOwn.Sight,
        [nameof(ShowWhitespaces)] = PersonsOwn.Sight, [nameof(ShowCodeMap)] = PersonsOwn.Sight, [nameof(CodeMapWidth)] = PersonsOwn.Sight,
        [nameof(StickyLines)] = PersonsOwn.Sight, [nameof(StickyLineCount)] = PersonsOwn.Sight,
        [nameof(SoftWrap)] = PersonsOwn.Sight, [nameof(SoftWrapFiles)] = PersonsOwn.Sight,
        [nameof(SoftWrapIndent)] = PersonsOwn.Sight, [nameof(FoldFileHeader)] = PersonsOwn.Sight, [nameof(FoldImports)] = PersonsOwn.Sight,
        [nameof(FoldDocComments)] = PersonsOwn.Sight, [nameof(FoldMethodBodies)] = PersonsOwn.Sight, [nameof(FoldPreprocessorRegions)] = PersonsOwn.Sight,
        [nameof(FoldComments)] = PersonsOwn.Sight, [nameof(FoldXmlTags)] = PersonsOwn.Sight, [nameof(FullDocumentationOnHover)] = PersonsOwn.Sight,
        [nameof(ParameterHints)] = PersonsOwn.Sight, [nameof(TypeHints)] = PersonsOwn.Sight, [nameof(InterceptorHints)] = PersonsOwn.Sight, [nameof(MarkFixes)] = PersonsOwn.Sight, [nameof(Signposts)] = PersonsOwn.Sight,
        [nameof(SignpostUsages)] = PersonsOwn.Sight, [nameof(SignpostInheriting)] = PersonsOwn.Sight, [nameof(SignpostAuthors)] = PersonsOwn.Sight,
        [nameof(SignpostComplexity)] = PersonsOwn.Sight, [nameof(ShowElapsedAtStops)] = PersonsOwn.Sight, [nameof(GreyCodeAhead)] = PersonsOwn.Sight,
        [nameof(DiffHighlighting)] = PersonsOwn.Sight, [nameof(DiffSoftWrap)] = PersonsOwn.Sight, [nameof(ShowChangedLines)] = PersonsOwn.Sight, [nameof(ChangePopupWords)] = PersonsOwn.Sight, [nameof(GodotLiveValues)] = PersonsOwn.Sight,
        [nameof(NestFiles)] = PersonsOwn.Sight, [nameof(AlwaysSelectOpenedFile)] = PersonsOwn.Sight, [nameof(TerminalFontSize)] = PersonsOwn.Sight,
        [nameof(TerminalFontFamily)] = PersonsOwn.Sight, [nameof(TerminalCursorStyle)] = PersonsOwn.Sight, [nameof(TerminalCursorBlinking)] = PersonsOwn.Sight,
        [nameof(VimMode)] = PersonsOwn.Hands, [nameof(VimKeysToKeymap)] = PersonsOwn.Hands, [nameof(ChordWaitSeconds)] = PersonsOwn.Hands,
        [nameof(CloseTags)] = PersonsOwn.Hands, [nameof(TabStepsOverClosers)] = PersonsOwn.Hands, [nameof(IndentPasted)] = PersonsOwn.Hands, [nameof(CompletionParentheses)] = PersonsOwn.Hands,
        [nameof(FormatOnType)] = PersonsOwn.Hands, [nameof(PostfixTemplates)] = PersonsOwn.Hands, [nameof(PostfixCompletion)] = PersonsOwn.Hands,
        [nameof(PostfixInCompletion)] = PersonsOwn.Hands, [nameof(WheelZoom)] = PersonsOwn.Hands, [nameof(WheelLines)] = PersonsOwn.Hands, [nameof(MiddleClick)] = PersonsOwn.Hands,
        [nameof(OpenFormsInDesigner)] = PersonsOwn.Hands, [nameof(OpenFilesWithSingleClick)] = PersonsOwn.Hands, [nameof(OpenProjectFileOnDoubleClick)] = PersonsOwn.Hands,
        [nameof(TerminalCopyOnSelection)] = PersonsOwn.Hands, [nameof(SaveOnDeactivation)] = PersonsOwn.Hands, [nameof(SaveWhenIdle)] = PersonsOwn.Hands,
        [nameof(IdleSeconds)] = PersonsOwn.Hands, [nameof(ReopenProjectsOnStartup)] = PersonsOwn.Hands, [nameof(ShowReadmeOnOpen)] = PersonsOwn.Hands, [nameof(OpenProjectIn)] = PersonsOwn.Hands,
        [nameof(GodotTestsWindowed)] = PersonsOwn.Hands, [nameof(GodotDebugPlays)] = PersonsOwn.Hands, [nameof(GodotSelectionFollows)] = PersonsOwn.Hands,
        [nameof(ConsoleBufferKb)] = PersonsOwn.Hands, [nameof(AnalyzeForAot)] = PersonsOwn.Hands,
        [nameof(ConfirmBeforeClosing)] = PersonsOwn.Attention, [nameof(AskBeforeRerun)] = PersonsOwn.Attention, [nameof(RestartOnRudeEdit)] = PersonsOwn.Attention,
        [nameof(ChangesAtCheckout)] = PersonsOwn.Attention, [nameof(WhenDebuggerStops)] = PersonsOwn.Attention, [nameof(SoundCues)] = PersonsOwn.Attention,
        [nameof(SoundOnErrorLine)] = PersonsOwn.Attention, [nameof(SoundOnWarningLine)] = PersonsOwn.Attention, [nameof(SoundOnBreakpointLine)] = PersonsOwn.Attention,
        [nameof(SoundOnFoldedLine)] = PersonsOwn.Attention, [nameof(SoundOnChangedLine)] = PersonsOwn.Attention, [nameof(SoundOnBuildEnd)] = PersonsOwn.Attention,
        [nameof(SoundOnTestsEnd)] = PersonsOwn.Attention, [nameof(SoundOnDebuggerStop)] = PersonsOwn.Attention, [nameof(SoundOnTerminalFailure)] = PersonsOwn.Attention,
        [nameof(SoundOnSaveRefused)] = PersonsOwn.Attention,
        [nameof(TerminalShell)] = PersonsOwn.Reach, [nameof(NodeInterpreter)] = PersonsOwn.Reach, [nameof(Browser)] = PersonsOwn.Reach,
        [nameof(GodotExecutable)] = PersonsOwn.Reach, [nameof(UnityEditor)] = PersonsOwn.Reach, [nameof(EslintPackage)] = PersonsOwn.Reach,
        [nameof(PrettierPackage)] = PersonsOwn.Reach,
        [nameof(SymbolServers)] = PersonsOwn.Reach, [nameof(SymbolServerAddresses)] = PersonsOwn.Reach, [nameof(CheckForUpdates)] = PersonsOwn.Reach,
        [nameof(GetPreviewReleases)] = PersonsOwn.Reach,
        [nameof(WebRuntime)] = PersonsOwn.Reach, [nameof(Eslint)] = PersonsOwn.Reach, [nameof(Prettier)] = PersonsOwn.Reach,
        [nameof(DownloadJsonSchemas)] = PersonsOwn.Reach, [nameof(DownloadStylesheets)] = PersonsOwn.Reach, [nameof(DockerHubTags)] = PersonsOwn.Reach,
        [nameof(BuildKitChecks)] = PersonsOwn.Reach, [nameof(ThemeSources)] = PersonsOwn.Reach, [nameof(ShowInDiscord)] = PersonsOwn.Reach,
        [nameof(DiscordShows)] = PersonsOwn.Reach, [nameof(DiscordIdle)] = PersonsOwn.Reach, [nameof(DiscordIdleMinutes)] = PersonsOwn.Reach,
        [nameof(McpServer)] = PersonsOwn.Agents, [nameof(AgentFolders)] = PersonsOwn.Agents, [nameof(OfferAgents)] = PersonsOwn.Agents,
    };

    /// <summary>A settings.json member's property; null for one these settings have not (a later build's).</summary>
    public static string? PropertyNamed(string member) => Members.GetValueOrDefault(member);

    private static readonly Dictionary<string, string> Members = typeof(AppSettings).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
        .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
        .ToDictionary(p => StateFile.Options.PropertyNamingPolicy!.ConvertName(p.Name), p => p.Name, StringComparer.Ordinal);

    /// <summary>Why a repository may not set a setting (a property's name), in Refusals' words naming it as settings.json does
    /// (<paramref name="name"/>); null for one it may.</summary>
    public static Passenger.Core.Words? NotTheRepositorys(string property, string name) =>
        ByRepository.Contains(property) ? null : Refusals.NotTheRepositorys(name, NotByRepository.GetValueOrDefault(property) switch
        {
            PersonsOwn.Layout => Refusals.PersonsLayout,
            PersonsOwn.Sight => Refusals.PersonsSight,
            PersonsOwn.Hands => Refusals.PersonsHands,
            PersonsOwn.Attention => Refusals.PersonsAttention,
            PersonsOwn.Reach => Refusals.PersonsReach,
            PersonsOwn.Agents => Refusals.PersonsAgents,
            _ => Refusals.PersonsEverywhere,
        });

    /// <summary>The settings declared as saying what Passenger keeps or sends (<see cref="KeepsOrSendsAttribute"/>).</summary>
    public static IReadOnlyList<System.Reflection.PropertyInfo> KeepingOrSending { get; } =
        [.. typeof(AppSettings).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Where(p => p.IsDefined(typeof(KeepsOrSendsAttribute), inherit: false))];

    /// <summary>The settings of a Passenger nobody sees that answers an agent beside a person: the defaults, but keeping and
    /// sending only what <paramref name="persons"/> let theirs (<see cref="KeepingOrSending"/>).</summary>
    public static AppSettings Reaching(AppSettings persons)
    {
        AppSettings reaching = new();
        foreach (System.Reflection.PropertyInfo setting in KeepingOrSending)
        {
            setting.SetValue(reaching, setting.GetValue(persons));
        }
        return reaching;
    }

    /// <summary>The name <see cref="Browser"/> was kept under while it named the browser of debugging alone.</summary>
    private const string FormerBrowser = "debugBrowser";

    /// <summary>The name <see cref="LineNumbers"/> was kept under while the numbers were only shown or not.</summary>
    private const string FormerLineNumbers = "showLineNumbers";

    /// <summary>The name <see cref="MainMenuLook"/> was kept under while no theme gave it, written off where nobody set it.</summary>
    private const string FormerMainMenuBar = "mainMenuBar";

    /// <summary>The name XAML's own choice was kept under while <see cref="HotReloadOnSave"/> was C#'s alone, which a file of the
    /// person's says off for whoever never set it.</summary>
    internal const string FormerXamlOnSave = "xamlHotReloadOnSave";

    /// <summary>A shortcut kept under an action's former id is kept under its id now, unless one is there already, as
    /// <see cref="Clamped"/> reads them: written so, the former id leaves the file, and an action's shortcuts reset stay so.
    /// The browser debugging named is the browser, line numbers kept shown or not are the numbering On or Off, and a main menu
    /// kept as a menu bar is one still, unless one is kept there already. XAML's choice of applying a save is both's: off, it is off for C# too.</summary>
    public static void Renamed(JsonObject settings)
    {
        if (settings.ContainsKey(FormerXamlOnSave))
        {
            JsonNode? xaml = settings[FormerXamlOnSave];
            settings.Remove(FormerXamlOnSave);
            if (xaml is JsonValue kept && kept.TryGetValue(out bool applies))
            {
                settings[StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(HotReloadOnSave))] = applies;
            }
        }
        if (settings.ContainsKey(FormerMainMenuBar))
        {
            JsonNode? shown = settings[FormerMainMenuBar];
            settings.Remove(FormerMainMenuBar);
            string look = StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(MainMenuLook));
            if (shown is JsonValue kept && kept.TryGetValue(out bool bar) && bar && settings[look] is null)
            {
                settings[look] = nameof(Passenger.App.MainMenuLook.MenuBar);
            }
        }
        if (settings.ContainsKey(FormerLineNumbers))
        {
            JsonNode? shown = settings[FormerLineNumbers];
            settings.Remove(FormerLineNumbers);
            string numbers = StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(LineNumbers));
            if (shown is JsonValue kept && kept.TryGetValue(out bool on) && settings[numbers] is null)
            {
                settings[numbers] = (on ? Editor.LineNumbering.On : Editor.LineNumbering.Off).ToString();
            }
        }
        if (settings.ContainsKey(FormerBrowser))
        {
            JsonNode? named = settings[FormerBrowser];
            settings.Remove(FormerBrowser);
            string browser = StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(Browser));
            if (named is not null && settings[browser] is null)
            {
                settings[browser] = named;
            }
        }
        foreach (string property in new[] { nameof(Shortcuts), nameof(VSCodeShortcuts), nameof(IntelliJShortcuts), nameof(EmacsShortcuts) })
        {
            if (settings[StateFile.Options.PropertyNamingPolicy!.ConvertName(property)] is not JsonObject shortcuts)
            {
                continue;
            }
            HashSet<string> own = [.. shortcuts.Where(s => s.Value is not null && !AppActions.Formerly.ContainsKey(s.Key)).Select(s => s.Key)];
            foreach (string former in shortcuts.Select(s => s.Key).Where(AppActions.Formerly.ContainsKey).ToList())
            {
                JsonNode? keys = shortcuts[former];
                shortcuts.Remove(former);
                if (keys is not null && !own.Contains(AppActions.Formerly[former]))
                {
                    shortcuts[AppActions.Formerly[former]] = keys;
                }
            }
        }
    }

    /// <summary>Version 1 to 2: Discord's activity stays as version 1 had it, off at first there. Off stays off, naming only
    /// Passenger should the person turn it on; one the person had turned on keeps what they chose.</summary>
    private static void DiscordKeptAsItWas(JsonObject settings)
    {
        if (settings["showInDiscord"] is JsonValue shown && shown.TryGetValue(out bool on) && on)
        {
            return;
        }
        settings["showInDiscord"] = false;
        settings["discordShows"] = nameof(DiscordShown.PassengerOnly);
    }

    /// <summary>Version 2 to 3: an action's own shortcuts, which now give it its mouse shortcuts too, keep those its keymap
    /// gives it, as version 2 kept them beside the person's keys.</summary>
    private static void MouseShortcutsKept(JsonObject settings)
    {
        foreach ((string property, Passenger.Editor.KeymapPreset preset) in new[]
        {
            (nameof(Shortcuts), Passenger.Editor.KeymapPreset.VisualStudio),
            (nameof(VSCodeShortcuts), Passenger.Editor.KeymapPreset.VSCode),
            (nameof(IntelliJShortcuts), Passenger.Editor.KeymapPreset.IntelliJ),
        })
        {
            if (settings[StateFile.Options.PropertyNamingPolicy!.ConvertName(property)] is not JsonObject shortcuts)
            {
                continue;
            }
            Passenger.Editor.Keymap keymap = AppActions.Keymap(preset, new Dictionary<string, string[]>());
            foreach ((string action, JsonNode? keys) in shortcuts)
            {
                if (keys is JsonArray list)
                {
                    foreach (Passenger.Editor.MouseShortcut gesture in keymap.MouseShortcutsFor(AppActions.Now(action)))
                    {
                        list.Add(gesture.Notation());
                    }
                }
            }
        }
    }

    /// <summary>Version 3 to 4: a theme and a code colour scheme chosen when Passenger carried them are the same from
    /// Passenger's themes repository, where they moved.</summary>
    private static void ThemesFromTheirRepository(JsonObject settings) => ThemeSource.MoveFormerChoices(settings,
        StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(Look)), StateFile.Options.PropertyNamingPolicy.ConvertName(nameof(ColourScheme)));

    /// <summary>Version 4 to 5: the code's size kept as 13, which every earlier version wrote whether or not the person set
    /// it, is left unset, so a theme's size shows; any other size stays the person's.</summary>
    private static void CodeSizeOwnOnlyWhereSet(JsonObject settings)
    {
        string name = StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(EditorFontSize));
        if (settings[name] is JsonValue size && size.TryGetValue(out double points) && points == OwnCodeSize)
        {
            settings.Remove(name);
        }
    }

    /// <summary>Version 5 to 6: solution-wide analysis kept off, which every earlier version wrote whether or not the person
    /// turned it off, is left unset, so it takes the default, on; kept on, it stays on.</summary>
    private static void SolutionWideAnalysisOnAtFirst(JsonObject settings)
    {
        string name = StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(SolutionWideAnalysis));
        if (settings[name] is JsonValue kept && kept.TryGetValue(out bool on) && !on)
        {
            settings.Remove(name);
        }
    }

    /// <summary>The code's size in force: the person's, else the theme's, else Passenger's own.</summary>
    public double CodeSize() => EditorFontSize ?? Themes.Fonts.CodeSize ?? OwnCodeSize;

    /// <summary>Rendered Markdown's words' size in force: the person's, else Passenger's own.</summary>
    public double MarkdownSize() => MarkdownFontSize ?? OwnMarkdownSize;

    /// <summary>The consoles' text size in force: the person's, else the code's.</summary>
    public double ConsoleSize() => ConsoleFontSize ?? CodeSize();

    /// <summary>How the main menu stands on the toolbar: the person's choice, else the theme's, else behind its button.</summary>
    public MainMenuLook MainMenuAs() => MainMenuLook ?? Themes.Layout?.MainMenu ?? Passenger.App.MainMenuLook.Button;

    /// <summary>Where the toolbar's buttons stand: the person's choice, else the theme's, else at the title bar's ends.</summary>
    public ToolbarPlace ToolbarAt() => Toolbar ?? Themes.Layout?.Toolbar ?? ToolbarPlace.TitleBar;

    /// <summary>Where the editor's tabs stand: the person's place, else the theme's, else across the top.</summary>
    public EditorTabsPlace TabsPlace() => EditorTabs ?? Themes.Layout?.EditorTabs ?? EditorTabsPlace.Top;

    /// <summary>How docked tool windows are named: the person's choice, else the theme's, else by stripe icons alone.</summary>
    public ToolWindowLook ToolWindowsAs() => ToolWindowLook ?? Themes.Layout?.ToolWindows ?? Passenger.App.ToolWindowLook.StripeIcons;

    /// <summary>What closing a tool window does to its stripe icon: the person's choice, else the theme's, else keeps it.</summary>
    public ClosedToolWindows ClosedWindows() => ClosedToolWindows ?? Themes.Layout?.ClosedWindows ?? Passenger.App.ClosedToolWindows.KeepIcons;

    /// <summary>Where Find in Files' results stay: the person's choice, else the theme's, else in its popup alone.</summary>
    public FindResults FindResultsIn() => FindResults ?? Themes.Layout?.FindResults ?? Passenger.App.FindResults.Popup;

    /// <summary>A hand-edited or later build's value this build cannot use is brought into range, or back to its default
    /// (each setting of one value as <see cref="Declared"/> says); a shortcut that does not parse is the keymap's to pass over.</summary>
    public AppSettings Clamped()
    {
        AppSettings defaults = new();
        AppSettings clamped = this with
        {
            Shortcuts = Readable(Shortcuts),
            VSCodeShortcuts = Readable(VSCodeShortcuts),
            IntelliJShortcuts = Readable(IntelliJShortcuts),
            EmacsShortcuts = Readable(EmacsShortcuts),
            LiveTemplates = (LiveTemplates ?? []).Where(t => t.Value is not null).ToDictionary(t => t.Key, t => t.Value.Clamped()),
            PostfixTemplates = PostfixTemplates ?? [],
            NodeInterpreter = string.IsNullOrWhiteSpace(NodeInterpreter) ? null : NodeInterpreter.Trim(),
            EslintPackage = string.IsNullOrWhiteSpace(EslintPackage) ? null : EslintPackage.Trim(),
            EslintFiles = string.IsNullOrWhiteSpace(EslintFiles) ? defaults.EslintFiles : EslintFiles.Trim(),
            PrettierPackage = string.IsNullOrWhiteSpace(PrettierPackage) ? null : PrettierPackage.Trim(),
            PrettierFiles = string.IsNullOrWhiteSpace(PrettierFiles) ? defaults.PrettierFiles : PrettierFiles.Trim(),
            SoftWrapFiles = SoftWrapFiles ?? defaults.SoftWrapFiles,
            XamlFormat = (XamlFormat ?? defaults.XamlFormat).Clamped(),
            GDScriptFormat = (GDScriptFormat ?? defaults.GDScriptFormat).Clamped(),
            AgentFolders = [.. (AgentFolders ?? []).Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(Passenger.Core.PathNames.Comparer)],
            Look = Named(Look),
            ColourScheme = Named(ColourScheme),
            ThemeSources = [.. (ThemeSources ?? []).Where(s => s is not null && ThemeSource.Of(s, out _) is { Kind: ThemeSourceKind.Folder or ThemeSourceKind.GitHub or ThemeSourceKind.Web } source
                && source != ThemeSource.Repository).Distinct(StringComparer.Ordinal)],
        };
        foreach (Setting setting in Declared.All)
        {
            clamped = setting.Clamp(clamped);
        }
        return clamped;

        // A theme named by nothing, or by no name, is Passenger's own.
        static SourcedTheme? Named(SourcedTheme? theme) => theme is { Source: { Length: > 0 }, Name: { Length: > 0 } } ? theme : null;

        // A shortcut kept under an action's former id is the action's now (one kept under its id now winning).
        static Dictionary<string, string[]> Readable(Dictionary<string, string[]>? shortcuts) =>
            (shortcuts ?? []).Where(s => s.Value is not null).OrderBy(s => AppActions.Formerly.ContainsKey(s.Key) ? 0 : 1)
                .GroupBy(s => AppActions.Now(s.Key), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last().Value.Where(k => k is not null).ToArray());
    }

    /// <summary>Whether a region of a kind folds as its file opens, as Fold by default says.</summary>
    public bool FoldsByDefault(Passenger.Editor.FoldKind kind) => kind switch
    {
        Passenger.Editor.FoldKind.FileHeader => FoldFileHeader,
        Passenger.Editor.FoldKind.Imports => FoldImports,
        Passenger.Editor.FoldKind.DocComment => FoldDocComments,
        Passenger.Editor.FoldKind.Body => FoldMethodBodies,
        Passenger.Editor.FoldKind.Region => FoldPreprocessorRegions,
        Passenger.Editor.FoldKind.Comment => FoldComments,
        Passenger.Editor.FoldKind.Tag => FoldXmlTags,
        _ => false,
    };

    /// <summary>Whether a file opens soft-wrapped: its name matches one of <see cref="SoftWrapFiles"/>, ignoring case, while
    /// <see cref="SoftWrap"/> is on.</summary>
    public bool WrapsFile(string path)
    {
        if (!SoftWrap)
        {
            return false;
        }
        string name = Path.GetFileName(path);
        foreach (string mask in SoftWrapFiles.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Matches(mask, name))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a name matches a mask whose <c>*</c> stands for any run of characters and <c>?</c> for one.</summary>
    private static bool Matches(ReadOnlySpan<char> mask, ReadOnlySpan<char> name)
    {
        while (mask.Length > 0)
        {
            if (mask[0] == '*')
            {
                for (int skip = 0; skip <= name.Length; skip++)
                {
                    if (Matches(mask[1..], name[skip..]))
                    {
                        return true;
                    }
                }
                return false;
            }
            if (name.Length == 0 || (mask[0] != '?' && char.ToUpperInvariant(mask[0]) != char.ToUpperInvariant(name[0])))
            {
                return false;
            }
            mask = mask[1..];
            name = name[1..];
        }
        return name.Length == 0;
    }
}

/// <summary>Declares that a setting says whether, or what, Passenger keeps of the person's work, sends, fetches or reads of
/// other programs: a Passenger nobody sees that answers beside a person takes theirs, never its default
/// (<see cref="AppSettings.Reaching"/>).</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class KeepsOrSendsAttribute : Attribute;

/// <summary>Why a setting is the person's alone, never a repository's (<see cref="AppSettings.NotByRepository"/>).</summary>
public enum PersonsOwn
{
    /// <summary>In force in every window at once: the look, the language, the keys, the logs.</summary>
    Everywhere,

    /// <summary>How the person's windows are laid out.</summary>
    Layout,

    /// <summary>How the person sees the code.</summary>
    Sight,

    /// <summary>How the person types and works.</summary>
    Hands,

    /// <summary>What Passenger asks the person, or calls on their attention for.</summary>
    Attention,

    /// <summary>A program, server or host it names, or what it reaches on the network.</summary>
    Reach,

    /// <summary>What agents are let do.</summary>
    Agents,
}

/// <summary>The choices for "Bring the Build window forward as a build ends", in the order Settings lists them.</summary>
public enum BuildResultsMode
{
    Always,
    ForWarningsOrErrors,
    ForErrors,
    Never,
}

/// <summary>The runtime the web language servers, ESLint and Prettier run on, in the order Settings lists them.</summary>
public enum RuntimeChoice
{
    /// <summary>The one the folder's lockfile says (<see cref="Passenger.Workspace.NodeProjects.RuntimeOf"/>).</summary>
    FromLockfile,

    Node,

    Bun,

    Deno,
}

/// <summary>How ESLint and Prettier are configured, in the order Settings lists them.</summary>
public enum ToolConfiguration
{
    /// <summary>Not run.</summary>
    Disabled,

    /// <summary>The project's own package, found from each file's folder up, and its own configuration files.</summary>
    Automatic,

    /// <summary>The package Settings names, for every file the glob covers.</summary>
    Manual,
}

/// <summary>The choices for "When the debugger stops", in the order Settings lists them.</summary>
public enum DebuggerStop
{
    ComeForward,
    AskForAttention,
    Nothing,
}

/// <summary>The choices for "Open project in", in the order Settings lists them.</summary>
public enum OpenProjectIn
{
    NewWindow,
    CurrentWindow,
    Ask,
}

/// <summary>The choices for "Confirm before closing", in the order Settings lists them.</summary>
public enum ConfirmClosing
{
    Never,
    WhenQuitting,
    EveryWindow,
}

/// <summary>What lays C# out, in the order Settings lists them: Passenger's own (the C# language server), or the SDK's
/// dotnet format.</summary>
public enum CSharpFormatter
{
    Passenger,
    DotnetFormat,
}

/// <summary>What a checkout does with changes not yet committed, in the order Settings lists them.</summary>
public enum CheckoutChanges
{
    Ask,
    Bring,
    StashAndReturn,
    Stash,
}

/// <summary>Where a diff opens, in the order Settings lists them.</summary>
public enum DiffPlace
{
    Window,
    Tab,
}

/// <summary>What a middle click on the editor's text does with no modifier held, in the order Settings lists them.</summary>
public enum MiddleClick
{
    Gesture,
    Autoscroll,
}

/// <summary>The lines the light bulb stands beside, in the order Settings lists them.</summary>
public enum FixesMarked
{
    FixesAndRefactorings,
    Fixes,
    Never,
}

/// <summary>When the sound cues play, in the order Settings lists them.</summary>
public enum SoundCuesPlayed
{
    WithScreenReader,
    Always,
    Never,
}

/// <summary>What Discord's activity names beyond Passenger, in the order Settings lists them.</summary>
public enum DiscordShown
{
    PassengerOnly,
    Solution,
    SolutionAndFile,
}
