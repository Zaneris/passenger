using Passenger.Core;
using Passenger.Languages;
using Passenger.Vcs;
using Passenger.Workspace.GDScript;
using Passenger.Xaml.Features;
using D = Passenger.App.Settings.SettingsDialog;

namespace Passenger.App.Settings;

/// <summary>Every setting of one value, each declared once: its own row in Settings (none where the dialog builds the row
/// round it), its range or its choices. <see cref="AppSettings.Clamped"/> brings each into what it allows, and the
/// dialog makes each row from here.</summary>
public static class Declared
{
    /// <summary>Every declaration, each adding itself as it is made, so this comes before them.</summary>
    internal static readonly List<Setting> All = [];

    /// <summary>Every declaration, in the order made.</summary>
    public static IReadOnlyList<Setting> Every => All;

    /// <summary>The settings with every value a theme gives filled in as it stands where the person gave none.</summary>
    public static AppSettings InForce(AppSettings settings) => All.Aggregate(settings, (filled, setting) => setting.FilledIn(filled));

    public static readonly ThemeSetting Look = new(code: false, s => s.Look, (s, v) => s with { Look = v },
        new(D.Appearance, SettingsWords.LookLabel, "colour color theme look palette source repository passenger-themes " + string.Join(" ", ThemeSource.FormerlyCarried.Select(n => n.ToLowerInvariant())))
        {
            When = new(s => !(s.FollowSystemContrast && SystemContrast.InForce.High), SettingsWords.HighContrastInstead(ThemeSource.HighContrast)),
        });

    public static readonly ToggleSetting FollowSystemContrast = new(s => s.FollowSystemContrast, (s, v) => s with { FollowSystemContrast = v },
        new(D.AccessibilityPage, SettingsWords.FollowSystemContrastLabel, "high contrast accessibility increase contrast contrast themes low vision aaa colour color blind windows macos gnome",
            SettingsWords.FollowSystemContrastNote(ThemeSource.HighContrast)));

    public static readonly ChoiceSetting<ThemeChoice> Theme = new(s => s.Theme, (s, v) => s with { Theme = v },
        [(ThemeChoice.System, "System"), (ThemeChoice.Dark, "Dark"), (ThemeChoice.Light, "Light")],
        new(D.Appearance, SettingsWords.ThemeLabel, "colour color theme dark light system sync os appearance mode"));

    public static readonly LanguageSetting DisplayLanguage = new(s => s.DisplayLanguage, (s, v) => s with { DisplayLanguage = v },
        new(D.GeneralPage, SettingsWords.Language, SettingsWords.LanguageWords.English, SettingsWords.LanguageNote));

    public static readonly FontSetting WindowFontFamily = new(nameof(AppSettings.WindowFontFamily), s => s.WindowFontFamily, (s, v) => s with { WindowFontFamily = v }, null,
        FontChoices.Window, new(D.Appearance, SettingsWords.WindowFontFamilyLabel, "font family typeface ui interface window words system segoe san francisco inter",
            SettingsWords.WindowFontFamilyNote));

    public static readonly SizeSetting DisplayScale = new(s => s.DisplayScale, (s, v) => s with { DisplayScale = double.IsFinite(v) ? v : 1 }, [1, 1.25, 1.5, 1.75, 2, 2.5, 3],
        new(D.Appearance, SettingsWords.DisplayScaleLabel, "display scale zoom font size bigger larger interface ui accessibility dpi hidpi 4k monitor percent",
            SettingsWords.DisplayScaleNote));

    public static readonly ToggleSetting MainMenuBar = new(s => s.MainMenuBar, (s, v) => s with { MainMenuBar = v },
        new(D.LayoutPage, SettingsWords.MainMenuBarLabel, "main menu bar hamburger file edit view toolbar ribbon menus",
            SettingsWords.MainMenuBarNote));

    public static readonly ThemedChoiceSetting<EditorTabsPlace> EditorTabs = new(s => s.EditorTabs, s => s.TabsPlace(), (s, v) => s with { EditorTabs = v },
        [(EditorTabsPlace.Top, "Top"), (EditorTabsPlace.Left, "Left"), (EditorTabsPlace.Right, "Right")],
        new(D.LayoutPage, SettingsWords.EditorTabsLabel, "editor tabs tab well strip placement position vertical side left right top layout arrangement",
            SettingsWords.EditorTabsNote));

    public static readonly ThemedChoiceSetting<ToolWindowLook> ToolWindowLook = new(s => s.ToolWindowLook, s => s.ToolWindowsAs(), (s, v) => s with { ToolWindowLook = v },
        [(Passenger.App.ToolWindowLook.StripeIcons, "Stripe icons"), (Passenger.App.ToolWindowLook.TitledTabs, "Titled tabs")],
        new(D.LayoutPage, SettingsWords.ToolWindowLookLabel, "tool windows docked tabs titles names stripe icons wells side bottom panels layout arrangement",
            SettingsWords.ToolWindowLookNote));

    public static readonly ThemedChoiceSetting<ClosedToolWindows> ClosedToolWindows = new(s => s.ClosedToolWindows, s => s.ClosedWindows(),
        (s, v) => s with { ClosedToolWindows = v },
        [(Passenger.App.ClosedToolWindows.KeepIcons, "Keep their icons or tabs"), (Passenger.App.ClosedToolWindows.LeaveStripe, "Leave until opened again")],
        new(D.LayoutPage, SettingsWords.ClosedToolWindowsLabel, "tool windows close closed hide remove declutter stripe icons wells view menu reopen layout arrangement",
            SettingsWords.ClosedToolWindowsNote));

    public static readonly ChoiceSetting<WideLayout> WideLayout = new(s => s.WideLayout, (s, v) => s with { WideLayout = v },
        [(Passenger.App.WideLayout.OnceWide, "Once the window is wide"), (Passenger.App.WideLayout.Always, "Always"), (Passenger.App.WideLayout.Never, "Never")],
        new(D.LayoutPage, SettingsWords.WideLayoutLabel, "wide widescreen ultrawide layout full height tall side tool windows sidebars bottom panel between aspect ratio arrangement",
            SettingsWords.WideLayoutNote(Docking.DockHost.WideFrom, Docking.DockHost.WideUntil)));

    public static readonly ThemedChoiceSetting<FindResults> FindResults = new(s => s.FindResults, s => s.FindResultsIn(), (s, v) => s with { FindResults = v },
        [(Passenger.App.FindResults.Popup, "In its popup"), (Passenger.App.FindResults.FindWindow, "Kept in the Find window")],
        new(D.LayoutPage, SettingsWords.FindResultsLabel, "find in files search results matches occurrences find window docked keep kept popup tool window layout arrangement",
            SettingsWords.FindResultsNote));

    public static readonly ToggleSetting PlainFolderIcons = new(s => s.PlainFolderIcons, (s, v) => s with { PlainFolderIcons = v },
        new(D.ExplorerPage, SettingsWords.PlainFolderIconsLabel, "folder folders icon icons plain generic chevron explorer tree commit quiet minimal",
            SettingsWords.PlainFolderIconsNote));

    public static readonly ChoiceSetting<StatePalette> StatePalette = new(s => s.StatePalette, (s, v) => s with { StatePalette = v },
        [(Passenger.App.StatePalette.Theme, "The theme's own"), (Passenger.App.StatePalette.ColourBlindSafe, "Colour-blind safe")],
        new(D.AccessibilityPage, SettingsWords.StatePaletteLabel, "colour color blind blindness deuteranopia protanopia tritanopia red green palette diff test passed failed added changed conflict git accessibility",
            SettingsWords.StatePaletteNote));

    public static readonly ChoiceSetting<SoundCuesPlayed> SoundCues = new(s => s.SoundCues, (s, v) => s with { SoundCues = v },
        [(SoundCuesPlayed.WithScreenReader, "While a screen reader runs"), (SoundCuesPlayed.Always, "Always"), (SoundCuesPlayed.Never, "Never")],
        new(D.AccessibilityPage, SettingsWords.SoundCuesLabel, "sound cue audio signal beep tone screen reader voiceover narrator nvda jaws orca accessibility blind",
            SettingsWords.SoundCuesNote));

    public static readonly ToggleSetting SoundOnErrorLine = Cue(s => s.SoundOnErrorLine, (s, v) => s with { SoundOnErrorLine = v },
        SettingsWords.SoundOnErrorLineLabel, "error problem line caret");

    public static readonly ToggleSetting SoundOnWarningLine = Cue(s => s.SoundOnWarningLine, (s, v) => s with { SoundOnWarningLine = v },
        SettingsWords.SoundOnWarningLineLabel, "warning problem line caret");

    public static readonly ToggleSetting SoundOnBreakpointLine = Cue(s => s.SoundOnBreakpointLine, (s, v) => s with { SoundOnBreakpointLine = v },
        SettingsWords.SoundOnBreakpointLineLabel, "breakpoint debugger line caret");

    public static readonly ToggleSetting SoundOnFoldedLine = Cue(s => s.SoundOnFoldedLine, (s, v) => s with { SoundOnFoldedLine = v },
        SettingsWords.SoundOnFoldedLineLabel, "fold folded folding collapsed region line caret");

    public static readonly ToggleSetting SoundOnChangedLine = Cue(s => s.SoundOnChangedLine, (s, v) => s with { SoundOnChangedLine = v },
        SettingsWords.SoundOnChangedLineLabel, "change changed modified added git diff line caret");

    public static readonly ToggleSetting SoundOnBuildEnd = Cue(s => s.SoundOnBuildEnd, (s, v) => s with { SoundOnBuildEnd = v },
        SettingsWords.SoundOnBuildEndLabel, "build passed failed succeeded end finished");

    public static readonly ToggleSetting SoundOnTestsEnd = Cue(s => s.SoundOnTestsEnd, (s, v) => s with { SoundOnTestsEnd = v },
        SettingsWords.SoundOnTestsEndLabel, "tests test run passed failed end finished");

    public static readonly ToggleSetting SoundOnDebuggerStop = Cue(s => s.SoundOnDebuggerStop, (s, v) => s with { SoundOnDebuggerStop = v },
        SettingsWords.SoundOnDebuggerStopLabel, "debugger stop stopped breakpoint hit exception step paused");

    public static readonly ToggleSetting SoundOnTerminalFailure = Cue(s => s.SoundOnTerminalFailure, (s, v) => s with { SoundOnTerminalFailure = v },
        SettingsWords.SoundOnTerminalFailureLabel, "terminal shell command failed exit status code error");

    public static readonly ToggleSetting SoundOnSaveRefused = Cue(s => s.SoundOnSaveRefused, (s, v) => s with { SoundOnSaveRefused = v },
        SettingsWords.SoundOnSaveRefusedLabel, "save saving refused read-only held locked write failed");

    /// <summary>A sound cue's row on the Accessibility page, voided while the cues play never.</summary>
    private static ToggleSetting Cue(Func<AppSettings, bool> get, Func<AppSettings, bool, AppSettings> set, Words label, string words) =>
        new(get, set, new(D.AccessibilityPage, label, $"sound cue audio signal {words}")
        {
            When = new(s => s.SoundCues != SoundCuesPlayed.Never, SettingsWords.SoundCuesNever),
        });

    public static readonly ToggleSetting ReopenProjectsOnStartup = new(s => s.ReopenProjectsOnStartup, (s, v) => s with { ReopenProjectsOnStartup = v },
        new(D.GeneralPage, SettingsWords.ReopenProjectsOnStartupLabel, "reopen last solution project folder startup start launch welcome screen recent"));

    public static readonly ChoiceSetting<OpenProjectIn> OpenProjectIn = new(s => s.OpenProjectIn, (s, v) => s with { OpenProjectIn = v }, D.OpenProjectChoices);

    public static readonly ChoiceSetting<ConfirmClosing> ConfirmBeforeClosing = new(s => s.ConfirmBeforeClosing, (s, v) => s with { ConfirmBeforeClosing = v },
        [(ConfirmClosing.Never, "Never"), (ConfirmClosing.WhenQuitting, "When quitting"), (ConfirmClosing.EveryWindow, "Every window")],
        new(D.GeneralPage, SettingsWords.ConfirmBeforeClosingLabel, "confirm ask prompt question before closing close quit exit window are you sure accidental",
            SettingsWords.ConfirmBeforeClosingNote(OperatingSystem.IsMacOS() ? "mac" : "other")));

    public static readonly ToggleSetting SaveOnDeactivation = new(s => s.SaveOnDeactivation, (s, v) => s with { SaveOnDeactivation = v },
        new(D.SavingPage, SettingsWords.SaveOnDeactivationLabel, "autosave files switching to a different application or the built-in terminal focus frame deactivation"));

    public static readonly NumberSetting IdleSeconds = new(s => s.IdleSeconds, (s, v) => s with { IdleSeconds = (int)v }, 1, 3600, 1);

    public static readonly NumberSetting ChordWaitSeconds = new(s => s.ChordWaitSeconds, (s, v) => s with { ChordWaitSeconds = v }, 1, 60, 1,
        new(D.KeymapPage, SettingsWords.ChordWaitSecondsLabel, "keymap shortcut chord prefix first second key keystroke wait time timeout slow accessibility",
            SettingsWords.ChordWaitSecondsNote),
        "seconds");

    public static readonly ToggleSetting CheckForUpdates = new(s => s.CheckForUpdates, (s, v) => s with { CheckForUpdates = v },
        new(D.GeneralPage, SettingsWords.CheckForUpdatesLabel, "updates check new version release newer download github automatic install restart",
            SettingsWords.CheckForUpdatesNote));

    public static readonly ToggleSetting AlwaysSelectOpenedFile = new(s => s.AlwaysSelectOpenedFile, (s, v) => s with { AlwaysSelectOpenedFile = v },
        new(D.ExplorerPage, SettingsWords.AlwaysSelectOpenedFileLabel, "explorer solution view tree follow track sync locate active file tab autoscroll from source",
            SettingsWords.AlwaysSelectOpenedFileNote));

    public static readonly ToggleSetting OpenFilesWithSingleClick = new(s => s.OpenFilesWithSingleClick, (s, v) => s with { OpenFilesWithSingleClick = v },
        new(D.ExplorerPage, SettingsWords.OpenFilesWithSingleClickLabel, "explorer solution view tree one click preview",
            SettingsWords.OpenFilesWithSingleClickNote(KeyWords.Of(ListKeys.OpenKey))));

    public static readonly ToggleSetting OpenProjectFileOnDoubleClick = new(s => s.OpenProjectFileOnDoubleClick, (s, v) => s with { OpenProjectFileOnDoubleClick = v },
        new(D.ExplorerPage, SettingsWords.OpenProjectFileOnDoubleClickLabel, "explorer solution view project csproj fsproj vbproj double click enter expand collapse open project file",
            SettingsWords.OpenProjectFileOnDoubleClickNote(KeyWords.Of(ListKeys.OpenKey))));

    public static readonly ToggleSetting NestFiles = new(s => s.NestFiles, (s, v) => s with { NestFiles = v },
        new(D.ExplorerPage, SettingsWords.NestFilesLabel, "explorer solution view file nesting nested dependent code-behind group appsettings razor",
            SettingsWords.NestFilesNote));

    public static readonly ThemeSetting ColourScheme = new(code: true, s => s.ColourScheme, (s, v) => s with { ColourScheme = v },
        new(D.Appearance, SettingsWords.ColourSchemeLabel, "colour color scheme syntax highlighting code colours editor keywords strings comments " + ThemeSource.FormerScheme.ToLowerInvariant(),
            SettingsWords.ColourSchemeNote));

    public static readonly FontSetting EditorFontFamily = new(nameof(AppSettings.EditorFontFamily), s => s.EditorFontFamily, (s, v) => s with { EditorFontFamily = v }, null,
        FontChoices.Code, new(D.EditorPage, SettingsWords.EditorFontFamilyLabel, "font family typeface monospace monospaced code",
            SettingsWords.EditorFontFamilyNote));

    public static readonly NumberSetting EditorFontSize = new(s => s.CodeSize(), (s, v) => s with { EditorFontSize = v },
        AppSettings.MinFontSize, AppSettings.MaxFontSize, 1, new(D.EditorPage, SettingsWords.EditorFontSizeLabel, "font size text",
            SettingsWords.EditorFontSizeNote),
        given: s => s.EditorFontSize is not null);

    public static readonly NumberSetting EditorLineSpacing = new(s => s.EditorLineSpacing, (s, v) => s with { EditorLineSpacing = v }, 0.8, 3, 0.1,
        new(D.EditorPage, SettingsWords.EditorLineSpacingLabel, "font line height"));

    public static readonly NumberSetting CaretWidth = new(s => s.CaretWidth, (s, v) => s with { CaretWidth = v }, 1, 8, 1,
        new(D.EditorPage, SettingsWords.CaretWidthLabel, "caret cursor insertion point text cursor width thickness thick broad bold visibility accessibility terminal",
            SettingsWords.CaretWidthNote), "px");

    public static readonly ToggleSetting Ligatures = new(s => s.Ligatures, (s, v) => s with { Ligatures = v }, new(D.EditorPage, SettingsWords.LigaturesLabel, "font arrows"));

    public static readonly ToggleSetting ShowLineNumbers = new(s => s.ShowLineNumbers, (s, v) => s with { ShowLineNumbers = v },
        new(D.EditorPage, SettingsWords.ShowLineNumbersLabel, "gutter appearance"));

    public static readonly ToggleSetting ShowNavigationBar = new(s => s.ShowNavigationBar, (s, v) => s with { ShowNavigationBar = v },
        new(D.EditorPage, SettingsWords.ShowNavigationBarLabel, "breadcrumbs path namespace type member outline structure jump appearance",
            SettingsWords.ShowNavigationBarNote));

    public static readonly ToggleSetting RainbowBraces = new(s => s.RainbowBraces, (s, v) => s with { RainbowBraces = v },
        new(D.EditorPage, SettingsWords.RainbowBracesLabel, "brackets parentheses colour color nesting"));

    public static readonly ToggleSetting VimMode = new(s => s.VimMode, (s, v) => s with { VimMode = v },
        new(D.TypingPage, SettingsWords.VimModeLabel, "vim vi modal normal insert keys emulation"));

    public static readonly VimKeysSetting VimKeysToKeymap = new(nameof(AppSettings.VimKeysToKeymap), s => s.VimKeysToKeymap, (s, v) => s with { VimKeysToKeymap = v },
        new(D.TypingPage, SettingsWords.VimKeysToKeymapLabel, "vim keys ctrl control conflict keymap redo visual block jump back forward older newer",
            SettingsWords.VimKeysToKeymapNote) { When = new(s => s.VimMode, SettingsWords.VimModeOff) });

    public static readonly ToggleSetting CloseTags = new(s => s.CloseTags, (s, v) => s with { CloseTags = v },
        new(D.TypingPage, SettingsWords.CloseTagsLabel, "auto close closing end tags markup xml xaml html razor blazor msbuild elements"));

    public static readonly ToggleSetting TabStepsOverClosers = new(s => s.TabStepsOverClosers, (s, v) => s with { TabStepsOverClosers = v },
        new(D.TypingPage, SettingsWords.TabStepsOverClosersLabel, "tab out jump outside closing bracket parenthesis brace quote typing smart keys",
            SettingsWords.TabStepsOverClosersNote));

    public static readonly ToggleSetting CompletionParentheses = new(s => s.CompletionParentheses, (s, v) => s with { CompletionParentheses = v },
        new(D.TypingPage, SettingsWords.CompletionParenthesesLabel, "completion parentheses brackets call method invocation arguments autocomplete",
            SettingsWords.CompletionParenthesesNote(KeyWords.Of(Avalonia.Input.Key.Enter), KeyWords.Of(Avalonia.Input.Key.Tab))));

    public static readonly ToggleSetting FormatOnType = new(s => s.FormatOnType, (s, v) => s with { FormatOnType = v },
        new(D.CSharpCodeStylePage, SettingsWords.FormatOnTypeLabel, "format on type as you type typing semicolon brace statement block reformat layout auto c#",
            SettingsWords.FormatOnTypeNote(KeyWords.Of(Avalonia.Input.Key.Enter))));

    public static readonly ToggleSetting XamlWorkspace = new(s => s.XamlWorkspace, (s, v) => s with { XamlWorkspace = v },
        new(D.EditorPage, SettingsWords.XamlWorkspaceLabel,
            "xaml workspace axaml preview designer live visual tree selection properties avalonia wpf layout side by side",
            SettingsWords.XamlWorkspaceNote));

    public static readonly ToggleSetting SolutionWideAnalysis = new(s => s.SolutionWideAnalysis, (s, v) => s with { SolutionWideAnalysis = v },
        new(D.AnalysisPage, SettingsWords.SolutionWideAnalysisLabel, "errors problems whole solution analysis inspections without build cost memory processor slow large",
            SettingsWords.SolutionWideAnalysisNote));

    public static readonly ToggleSetting ParameterHints = new(s => s.ParameterHints, (s, v) => s with { ParameterHints = v },
        new(D.AnalysisPage, SettingsWords.ParameterHintsLabel, "inlay hints parameter names arguments"));

    public static readonly ToggleSetting TypeHints = new(s => s.TypeHints, (s, v) => s with { TypeHints = v },
        new(D.AnalysisPage, SettingsWords.TypeHintsLabel, "inlay hints type names var lambda parameters new inferred"));

    public static readonly ToggleSetting Signposts = new(s => s.Signposts, (s, v) => s with { Signposts = v },
        new(D.AnalysisPage, SettingsWords.SignpostsLabel, "signposts code vision lens usages references implementations overrides inheritors authors git blame hints above declarations",
            SettingsWords.SignpostsNote));

    public static readonly ToggleSetting SignpostUsages = new(s => s.SignpostUsages, (s, v) => s with { SignpostUsages = v },
        new(D.AnalysisPage, SettingsWords.SignpostUsagesLabel, "signposts usages references count") { When = new(s => s.Signposts, SettingsWords.SignpostsOff) });

    public static readonly ToggleSetting SignpostInheriting = new(s => s.SignpostInheriting, (s, v) => s with { SignpostInheriting = v },
        new(D.AnalysisPage, SettingsWords.SignpostInheritingLabel, "signposts implementations overrides inheritors interface abstract virtual")
        { When = new(s => s.Signposts, SettingsWords.SignpostsOff) });

    public static readonly ToggleSetting SignpostAuthors = new(s => s.SignpostAuthors, (s, v) => s with { SignpostAuthors = v },
        new(D.AnalysisPage, SettingsWords.SignpostAuthorsLabel, "signposts authors git blame last changed who") { When = new(s => s.Signposts, SettingsWords.SignpostsOff) });

    public static readonly ToggleSetting SignpostComplexity = new(s => s.SignpostComplexity, (s, v) => s with { SignpostComplexity = v },
        new(D.AnalysisPage, SettingsWords.SignpostComplexityLabel, "signposts cognitive complexity score control flow nesting",
            SettingsWords.SignpostComplexityNote)
        { When = new(s => s.Signposts, SettingsWords.SignpostsOff) });

    private static readonly SettingWhen ComplexityShown = new(s => s.Signposts && s.SignpostComplexity, SettingsWords.ComplexityOff);

    public static readonly NumberSetting SignpostComplexityMinimum = new(s => s.SignpostComplexityMinimum,
        (s, v) => s with { SignpostComplexityMinimum = (int)v }, 0, int.MaxValue, 1,
        new(D.AnalysisPage, SettingsWords.SignpostComplexityMinimumLabel, "signposts cognitive complexity minimum least score shown hidden",
            SettingsWords.SignpostComplexityMinimumNote)
        { When = ComplexityShown });

    public static readonly NumberSetting SignpostComplexityYellowFrom = new(s => s.SignpostComplexityYellowFrom,
        (s, v) => s with { SignpostComplexityYellowFrom = (int)v }, 0, int.MaxValue, 1,
        new(D.AnalysisPage, SettingsWords.SignpostComplexityYellowFromLabel, "signposts cognitive complexity green yellow threshold score",
            SettingsWords.SignpostComplexityYellowFromNote)
        { When = ComplexityShown }, refused: YellowAboveRed);

    public static readonly NumberSetting SignpostComplexityRedFrom = new(s => s.SignpostComplexityRedFrom,
        (s, v) => s with { SignpostComplexityRedFrom = (int)v }, 0, int.MaxValue, 1,
        new(D.AnalysisPage, SettingsWords.SignpostComplexityRedFromLabel, "signposts cognitive complexity yellow red threshold score",
            SettingsWords.SignpostComplexityRedFromNote)
        { When = ComplexityShown }, refused: YellowAboveRed);

    /// <summary>Why complexity's yellow cannot begin where it does: above where red begins, which leaves no score yellow.</summary>
    private static string? YellowAboveRed(AppSettings s) => s.SignpostComplexityYellowFrom > s.SignpostComplexityRedFrom
        ? $"would have yellow from {s.SignpostComplexityYellowFrom}, above red from {s.SignpostComplexityRedFrom}"
        : null;

    public static readonly ToggleSetting SoftWrapIndent = new(s => s.SoftWrapIndent, (s, v) => s with { SoftWrapIndent = v },
        new(D.EditorPage, SettingsWords.SoftWrapIndentLabel, "soft wrap wrapped indent indentation fragments"));

    public static readonly ToggleSetting ShowWhitespaces = new(s => s.ShowWhitespaces, (s, v) => s with { ShowWhitespaces = v },
        new(D.EditorPage, SettingsWords.ShowWhitespacesLabel, "whitespace spaces tabs dots arrows invisible characters appearance"));

    public static readonly ToggleSetting WheelZoom = new(s => s.WheelZoom, (s, v) => s with { WheelZoom = v },
        new(D.EditorPage, SettingsWords.WheelZoomLabel(KeyWords.Held(Editor.Keystroke.Command, SettingsWords.MouseWheel.Shown)),
            "zoom font size mouse wheel scroll ctrl control command cmd"));

    public static readonly ToggleSetting ReformatOnSave = new(s => s.ReformatOnSave, (s, v) => s with { ReformatOnSave = v },
        new(D.SavingPage, SettingsWords.ReformatOnSaveLabel, "save actions on save format on save reformat code formatting layout c# xaml",
            SettingsWords.ReformatOnSaveNote(SettingsDialog.PlaceOfPage(SettingsDialog.GDScriptCodeStylePage))));

    public static readonly ToggleSetting OptimizeImportsOnSave = new(s => s.OptimizeImportsOnSave, (s, v) => s with { OptimizeImportsOnSave = v },
        new(D.SavingPage, SettingsWords.OptimizeImportsOnSaveLabel, "save actions on save optimize imports usings unused remove sort c#",
            SettingsWords.OptimizeImportsOnSaveNote));

    public static readonly ChoiceSetting<CSharpFormatter> CSharpFormatter = new(s => s.CSharpFormatter, (s, v) => s with { CSharpFormatter = v },
        [(Settings.CSharpFormatter.Passenger, "Passenger's own"), (Settings.CSharpFormatter.DotnetFormat, "dotnet format")],
        new(D.CSharpCodeStylePage, SettingsWords.CSharpFormatterLabel, "c# formatter dotnet format reformat code cleanup on save layout whitespace style analyzers sdk editorconfig",
            SettingsWords.CSharpFormatterNote));

    public static readonly ToggleSetting EnsureFinalLineBreak = new(s => s.EnsureFinalLineBreak, (s, v) => s with { EnsureFinalLineBreak = v },
        new(D.SavingPage, SettingsWords.EnsureFinalLineBreakLabel, "save actions on save final line break newline end of file eol",
            SettingsWords.EnsureFinalLineBreakNote)
        {
            Over = new(["insert_final_newline"]),
        });

    public static readonly ToggleSetting FoldFileHeader = new(s => s.FoldFileHeader, (s, v) => s with { FoldFileHeader = v },
        new(D.CodeFoldingPage, SettingsWords.FoldFileHeaderLabel, $"{D.FoldingWords} comments licence license copyright top",
            SettingsWords.FoldFileHeaderNote));

    public static readonly ToggleSetting FoldImports = new(s => s.FoldImports, (s, v) => s with { FoldImports = v },
        new(D.CodeFoldingPage, SettingsWords.FoldImportsLabel, $"{D.FoldingWords} usings using directives"));

    public static readonly ToggleSetting FoldDocComments = new(s => s.FoldDocComments, (s, v) => s with { FoldDocComments = v },
        new(D.CodeFoldingPage, SettingsWords.FoldDocCommentsLabel, $"{D.FoldingWords} doc xml summary comments"));

    public static readonly ToggleSetting FoldMethodBodies = new(s => s.FoldMethodBodies, (s, v) => s with { FoldMethodBodies = v },
        new(D.CodeFoldingPage, SettingsWords.FoldMethodBodiesLabel, $"{D.FoldingWords} members bodies accessors properties functions"));

    public static readonly ToggleSetting FoldPreprocessorRegions = new(s => s.FoldPreprocessorRegions, (s, v) => s with { FoldPreprocessorRegions = v },
        new(D.CodeFoldingPage, SettingsWords.FoldPreprocessorRegionsLabel, $"{D.FoldingWords} #region endregion directives .net"));

    public static readonly ToggleSetting FoldComments = new(s => s.FoldComments, (s, v) => s with { FoldComments = v },
        new(D.CodeFoldingPage, SettingsWords.FoldCommentsLabel, $"{D.FoldingWords} block comments .net"));

    public static readonly ToggleSetting FoldXmlTags = new(s => s.FoldXmlTags, (s, v) => s with { FoldXmlTags = v },
        new(D.CodeFoldingPage, SettingsWords.FoldXmlTagsLabel, $"{D.FoldingWords} xml elements tags project csproj props axaml xaml"));

    public static readonly ChoiceSetting<XamlAttributeStyle> AttributeStyle = new(s => s.XamlFormat.AttributeStyle, (s, v) => s with { XamlFormat = s.XamlFormat with { AttributeStyle = v } },
        Named<XamlAttributeStyle>(D.AttributeStyles),
        new(D.XamlCodeStylePage, SettingsWords.AttributeStyleLabel, $"{D.XamlWords} attributes format separate lines single line first attribute do not touch",
            SettingsWords.AttributeStyleNote) { Over = Xml("attribute_style") });

    public static readonly ChoiceSetting<XamlAttributeIndent> AttributeIndent = new(s => s.XamlFormat.AttributeIndent, (s, v) => s with { XamlFormat = s.XamlFormat with { AttributeIndent = v } },
        Named<XamlAttributeIndent>(D.AttributeIndents),
        new(D.XamlCodeStylePage, SettingsWords.AttributeIndentLabel, $"{D.XamlWords} attributes indenting indent align first attribute single double")
        {
            Over = Xml("attribute_indent"),
        });

    public static readonly ToggleSetting SpacesAroundEquals = new(s => s.XamlFormat.SpacesAroundEquals, (s, v) => s with { XamlFormat = s.XamlFormat with { SpacesAroundEquals = v } },
        new(D.XamlCodeStylePage, SettingsWords.SpacesAroundEqualsLabel, $"{D.XamlWords} spaces equals") { Over = Xml("spaces_around_eq_in_attribute") });

    public static readonly ToggleSetting SpaceAfterLastAttribute = new(s => s.XamlFormat.SpaceAfterLastAttribute,
        (s, v) => s with { XamlFormat = s.XamlFormat with { SpaceAfterLastAttribute = v } },
        new(D.XamlCodeStylePage, SettingsWords.SpaceAfterLastAttributeLabel, $"{D.XamlWords} space tag header") { Over = Xml("space_after_last_attribute") });

    public static readonly ToggleSetting SpaceBeforeSelfClosing = new(s => s.XamlFormat.SpaceBeforeSelfClosing,
        (s, v) => s with { XamlFormat = s.XamlFormat with { SpaceBeforeSelfClosing = v } },
        new(D.XamlCodeStylePage, SettingsWords.SpaceBeforeSelfClosingLabel, $"{D.XamlWords} space self closing empty") { Over = Xml("space_before_self_closing") });

    public static readonly ToggleSetting KeepLineBreaks = new(s => s.XamlFormat.KeepLineBreaks, (s, v) => s with { XamlFormat = s.XamlFormat with { KeepLineBreaks = v } },
        new(D.XamlCodeStylePage, SettingsWords.KeepLineBreaksLabel, $"{D.XamlWords} line breaks keep user") { Over = Xml("keep_user_linebreaks") });

    public static readonly NumberSetting MaxBlankLines = new(s => s.XamlFormat.MaxBlankLines, (s, v) => s with { XamlFormat = s.XamlFormat with { MaxBlankLines = (int)v } },
        0, XamlFormatSettings.MostBlankLines, 1, new(D.XamlCodeStylePage, SettingsWords.MaxBlankLinesLabel, $"{D.XamlWords} blank lines empty")
        {
            Over = Xml("max_blank_lines_between_tags"),
        });

    public static readonly ToggleSetting MultilineElementsOnNewLine = new(s => s.XamlFormat.MultilineElementsOnNewLine,
        (s, v) => s with { XamlFormat = s.XamlFormat with { MultilineElementsOnNewLine = v } },
        new(D.XamlCodeStylePage, SettingsWords.MultilineElementsOnNewLineLabel, $"{D.XamlWords} tags line breaks multiline")
        {
            Over = Xml("linebreak_before_multiline_elements"),
        });

    public static readonly ToggleSetting SinglelineElementsOnNewLine = new(s => s.XamlFormat.SinglelineElementsOnNewLine,
        (s, v) => s with { XamlFormat = s.XamlFormat with { SinglelineElementsOnNewLine = v } },
        new(D.XamlCodeStylePage, SettingsWords.SinglelineElementsOnNewLineLabel, $"{D.XamlWords} tags line breaks single line")
        {
            Over = Xml("linebreak_before_singleline_elements"),
        });

    public static readonly ToggleSetting BreaksInsideElementsWithChildren = new(s => s.XamlFormat.BreaksInsideElementsWithChildren,
        (s, v) => s with { XamlFormat = s.XamlFormat with { BreaksInsideElementsWithChildren = v } },
        new(D.XamlCodeStylePage, SettingsWords.BreaksInsideElementsWithChildrenLabel,
            $"{D.XamlWords} tag content line breaks children") { Over = Xml("linebreaks_inside_tags_for_elements_with_child_elements") });

    public static readonly ToggleSetting BreaksInsideMultilineElements = new(s => s.XamlFormat.BreaksInsideMultilineElements,
        (s, v) => s with { XamlFormat = s.XamlFormat with { BreaksInsideMultilineElements = v } },
        new(D.XamlCodeStylePage, SettingsWords.BreaksInsideMultilineElementsLabel, $"{D.XamlWords} tag content line breaks multiline")
        {
            Over = Xml("linebreaks_inside_tags_for_multiline_elements"),
        });

    public static readonly ChoiceSetting<XamlContentIndent> ChildIndent = new(s => s.XamlFormat.ChildIndent, (s, v) => s with { XamlFormat = s.XamlFormat with { ChildIndent = v } },
        Named<XamlContentIndent>(D.ContentIndents),
        new(D.XamlCodeStylePage, SettingsWords.ChildIndentLabel, $"{D.XamlWords} indent children elements tag content")
        {
            Over = Xml("indent_child_elements"),
        });

    public static readonly ChoiceSetting<XamlContentIndent> TextIndent = new(s => s.XamlFormat.TextIndent, (s, v) => s with { XamlFormat = s.XamlFormat with { TextIndent = v } },
        Named<XamlContentIndent>(D.ContentIndents),
        new(D.XamlCodeStylePage, SettingsWords.TextIndentLabel, $"{D.XamlWords} indent text tag content") { Over = Xml("indent_text") });

    public static readonly ToggleSetting BlankLineAfterProcessingInstructions = new(s => s.XamlFormat.BlankLineAfterProcessingInstructions,
        (s, v) => s with { XamlFormat = s.XamlFormat with { BlankLineAfterProcessingInstructions = v } },
        new(D.XamlCodeStylePage, SettingsWords.BlankLineAfterProcessingInstructionsLabel, $"{D.XamlWords} processing instructions xml declaration blank line")
        {
            Over = Xml("blank_line_after_pi"),
        });

    public static readonly ToggleSetting WrapTags = new(s => s.XamlFormat.WrapTags, (s, v) => s with { XamlFormat = s.XamlFormat with { WrapTags = v } },
        new(D.XamlCodeStylePage, SettingsWords.WrapTagsLabel, $"{D.XamlWords} wrap long lines tags margin")
        {
            Over = Xml("wrap_tags_and_pi"),
        });

    public static readonly ToggleSetting WrapAroundElements = new(s => s.XamlFormat.WrapAroundElements, (s, v) => s with { XamlFormat = s.XamlFormat with { WrapAroundElements = v } },
        new(D.XamlCodeStylePage, SettingsWords.WrapAroundElementsLabel, $"{D.XamlWords} wrap long lines elements margin")
        {
            Over = Xml("wrap_around_elements"),
        });

    public static readonly NumberSetting RightMargin = new(s => s.XamlFormat.RightMargin, (s, v) => s with { XamlFormat = s.XamlFormat with { RightMargin = (int)v } },
        0, XamlFormatSettings.WidestMargin, 1,
        new(D.XamlCodeStylePage, SettingsWords.RightMarginLabel, $"{D.XamlWords} right margin columns wrap hard max line length")
        {
            When = new(s => s.XamlFormat.WrapTags || s.XamlFormat.WrapAroundElements, SettingsWords.WrapTagsOff),
            Over = Xml("max_line_length", "max_line_length"),
        });

    public static readonly ToggleSetting ReorderAttributes = new(s => s.XamlFormat.ReorderAttributes,
        (s, v) => s with { XamlFormat = s.XamlFormat with { ReorderAttributes = v } },
        new(D.XamlCodeStylePage, SettingsWords.ReorderAttributesLabel, $"{D.XamlWords} attributes order ordering sort reorder xaml styler x:name grid",
            SettingsWords.ReorderAttributesNote)
        {
            Over = new(["xaml_enable_attribute_reordering"], Language.Xaml),
        });

    public static readonly LinesSetting AttributeOrder = new(s => s.XamlFormat.AttributeOrder, (s, v) => s with { XamlFormat = s.XamlFormat with { AttributeOrder = v } },
        ';', 210, new(D.XamlCodeStylePage, SettingsWords.AttributeOrderLabel, $"{D.XamlWords} attributes order ordering rule groups xaml styler")
        {
            When = new(s => s.XamlFormat.ReorderAttributes, SettingsWords.ReorderAttributesOff),
            Over = new(["xaml_attribute_ordering_rule_groups"], Language.Xaml),
        });

    public static readonly ToggleSetting CollapseEmptyElements = new(s => s.XamlFormat.CollapseEmptyElements,
        (s, v) => s with { XamlFormat = s.XamlFormat with { CollapseEmptyElements = v } },
        new(D.XamlCodeStylePage, SettingsWords.CollapseEmptyElementsLabel, $"{D.XamlWords} empty element end tag self closing collapse xaml styler")
        {
            Over = new(["xaml_remove_ending_tag_of_empty_element"], Language.Xaml),
        });

    public static readonly ToggleSetting GDScriptWrapLongLines = new(s => s.GDScriptFormat.WrapLongLines,
        (s, v) => s with { GDScriptFormat = s.GDScriptFormat with { WrapLongLines = v } },
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptWrapLongLinesLabel, $"{D.GDScriptWords} wrap long lines line length brackets arguments arrays multiline",
            SettingsWords.GDScriptWrapLongLinesNote) { Over = GDScript("max_line_length") });

    public static readonly NumberSetting GDScriptLineLength = new(s => s.GDScriptFormat.LineLength,
        (s, v) => s with { GDScriptFormat = s.GDScriptFormat with { LineLength = (int)v } },
        GDScriptFormatSettings.ShortestLine, GDScriptFormatSettings.LongestLine, 1,
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptLineLengthLabel, $"{D.GDScriptWords} line length columns max right margin hard wrap 100 80",
            SettingsWords.GDScriptLineLengthNote)
        {
            When = new(s => s.GDScriptFormat.WrapLongLines, SettingsWords.WrapLongLinesOff),
            Over = GDScript("max_line_length"),
        });

    public static readonly NumberSetting GDScriptBlankLines = new(s => s.GDScriptFormat.BlankLinesAroundFunctions,
        (s, v) => s with { GDScriptFormat = s.GDScriptFormat with { BlankLinesAroundFunctions = (int)v } }, 1, 2, 1,
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptBlankLinesLabel, $"{D.GDScriptWords} blank lines empty functions classes methods",
            SettingsWords.GDScriptBlankLinesNote) { Over = GDScript("gdscript_blank_lines_around_functions") });

    public static readonly ToggleSetting GDScriptTrailingCommas = new(s => s.GDScriptFormat.TrailingCommas,
        (s, v) => s with { GDScriptFormat = s.GDScriptFormat with { TrailingCommas = v } },
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptTrailingCommasLabel, $"{D.GDScriptWords} trailing comma arrays dictionaries enums",
            SettingsWords.GDScriptTrailingCommasNote) { Over = GDScript("gdscript_trailing_comma") });

    public static readonly ToggleSetting GDScriptFormatOnSave = new(s => s.GDScriptFormatOnSave, (s, v) => s with { GDScriptFormatOnSave = v },
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptFormatOnSaveLabel, $"{D.GDScriptWords} save actions on save format on save",
            SettingsWords.GDScriptFormatOnSaveNote));

    public static readonly ChoiceSetting<Database.SqlKeywordCase> SqlKeywords = new(s => s.SqlKeywords, (s, v) => s with { SqlKeywords = v },
        Named<Database.SqlKeywordCase>(D.SqlKeywordCases),
        new(D.SqlCodeStylePage, SettingsWords.SqlKeywordsLabel, "sql keywords case upper lower as written select from where reformat code style console",
            SettingsWords.SqlKeywordsNote));

    public static readonly ChoiceSetting<BuildResultsMode> ShowBuildResults = new(s => s.ShowBuildResults, (s, v) => s with { ShowBuildResults = v },
        Named<BuildResultsMode>(D.BuildResultsChoices),
        new(D.BuildPage, SettingsWords.ShowBuildResultsLabel,
            "build tool window results after completed finished failed errors warnings always never toolset presentation"));

    /// <summary>Whether a repository's tests run continuously (<see cref="Testing.ContinuousTests"/>): off until the person says,
    /// asked the first time they run tests in it.</summary>
    public static readonly FirstTimeQuestion ContinuousTesting = new("continuousTesting", QuestionScope.Repository,
        "Test Continuously?",
        "Passenger can build this repository's tests in a folder of its own as you save, and run again only the tests that run "
        + "what changed, each line showing whether its tests pass. It takes a little more memory than the tests take, and tests "
        + $"that write to a database, files or containers do so at each save. {SettingsDialog.PlaceOfPage(SettingsDialog.TestsPage)} changes it later.",
        "Turn On", "Not Now")
    {
        Default = false,
        Row = new(D.TestsPage, SettingsWords.ContinuousTestingLabel, "continuous testing tests rerun run again save background build affected covered coverage unit",
            SettingsWords.ContinuousTestingNote),
    };

    public static readonly ToggleSetting HotReloadWhileDebugging = new(s => s.HotReloadWhileDebugging, (s, v) => s with { HotReloadWhileDebugging = v },
        new(D.HotReloadPage, SettingsWords.HotReloadWhileDebuggingLabel, "hot reload edit and continue enc debug apply changes paused running alt f10"));

    public static readonly ToggleSetting HotReload = new(s => s.HotReload, (s, v) => s with { HotReload = v },
        new(D.HotReloadPage, SettingsWords.HotReloadLabel, "hot reload dotnet watch run apply changes on save running without debugging"));

    public static readonly ToggleSetting HotReloadOnSave = new(s => s.HotReloadOnSave, (s, v) => s with { HotReloadOnSave = v },
        new(D.HotReloadPage, SettingsWords.HotReloadOnSaveLabel, "hot reload save apply changes debug edit and continue"));

    public static readonly ToggleSetting XamlHotReloadOnSave = new(s => s.XamlHotReloadOnSave, (s, v) => s with { XamlHotReloadOnSave = v },
        new(D.HotReloadPage, SettingsWords.XamlHotReloadOnSaveLabel,
            "hot reload xaml axaml save apply changes running app avalonia wpf windows forms winforms designer design run debug"));

    public static readonly ToggleSetting RestartOnRudeEdit = new(s => s.RestartOnRudeEdit, (s, v) => s with { RestartOnRudeEdit = v },
        new(D.HotReloadPage, SettingsWords.RestartOnRudeEditLabel, "hot reload rude edit restart ask always never dotnet watch"));

    /// <summary>Whether a save tidies C# files, asked at the person's first save of one in a repository: Reformat on save,
    /// Optimize imports on save and a final line break, each as its box says, one an .editorconfig decides left to it.</summary>
    public static readonly FirstTimeQuestion SaveFormatting = new("saveFormatting", QuestionScope.Repository,
        "Tidy C# Files as You Save?",
        "Passenger can tidy each C# file as you save it, before writing it, each change one step of Undo; autosave never does. "
        + $"What you choose applies in every folder, and {SettingsDialog.PlaceOfPage(SettingsDialog.SavingPage)} changes it later.",
        "Turn On", "Not Now")
    {
        Settings = [ReformatOnSave, OptimizeImportsOnSave, EnsureFinalLineBreak],
    };

    /// <summary>Whether Run runs with Hot Reload, asked at the person's first Run or Debug in a repository of a program Hot
    /// Reload reaches.</summary>
    public static readonly FirstTimeQuestion RunWithHotReload = new("hotReload", QuestionScope.Repository,
        "Run with Hot Reload?",
        "Passenger can run your programs with Hot Reload: a save applies your changes to the program as it runs, without starting "
        + "it again, and a change it cannot apply starts it again. Debugging applies them as it always does. It applies to Run in "
        + $"every folder, and {SettingsDialog.PlaceOfPage(SettingsDialog.HotReloadPage)} changes it later.",
        "Run with Hot Reload", "Not Now")
    {
        Settings = [HotReload],
    };

    /// <summary>Whether to sign commits, asked once at the person's first commit that git's config signs nothing of, its words
    /// naming the key found and the git configs Commit Signing… may set, which its Set Up… opens on that key.</summary>
    public static readonly FirstTimeQuestion CommitSigning = new("commitSigning", QuestionScope.State,
        "Sign Your Commits?",
        "Git signs none of your commits, and a signature shows a commit is yours.",
        "Set Up…", "Not Now");

    /// <summary>Whether Passenger is Godot's script editor, asked once as the first Godot project opens, its words naming the
    /// Godot found and the settings file it writes, which Write Settings writes (as Make Passenger Godot's Script Editor…
    /// does later).</summary>
    public static readonly FirstTimeQuestion GodotScriptEditor = new("godotScriptEditor", QuestionScope.State,
        "Make Passenger Godot's Script Editor?",
        "Godot's editor can open its C# scripts and its other scripts in Passenger, at their line, in the window on their project.",
        "Write Settings", "Not Now");

    /// <summary>Every first-time question.</summary>
    public static IReadOnlyList<FirstTimeQuestion> Questions { get; } = [ContinuousTesting, SaveFormatting, RunWithHotReload, CommitSigning, GodotScriptEditor];

    public static readonly ChoiceSetting<DebuggerStop> WhenDebuggerStops = new(s => s.WhenDebuggerStops, (s, v) => s with { WhenDebuggerStops = v },
        [(DebuggerStop.ComeForward, "Bring Passenger to the front"), (DebuggerStop.AskForAttention, "Ask for attention"), (DebuggerStop.Nothing, "Nothing")],
        new(D.DebuggerPage, SettingsWords.WhenDebuggerStopsLabel, "debugger debug stop stopped breakpoint hit exception step paused front foreground activate focus raise bring window attention bounce dock taskbar flash",
            SettingsWords.WhenDebuggerStopsNote(OperatingSystem.IsMacOS() ? "mac" : "other")));

    public static readonly ToggleSetting ShowElapsedAtStops = new(s => s.ShowElapsedAtStops, (s, v) => s with { ShowElapsedAtStops = v },
        new(D.DebuggerPage, SettingsWords.ShowElapsedAtStopsLabel,
            "perftips perf tips elapsed time timing duration milliseconds ms since last stop step breakpoint debugger performance",
            SettingsWords.ShowElapsedAtStopsNote));

    public static readonly ToggleSetting GreyCodeAhead = new(s => s.GreyCodeAhead, (s, v) => s with { GreyCodeAhead = v },
        new(D.DebuggerPage, SettingsWords.GreyCodeAheadLabel,
            "debugger stop branch branches ahead predict prediction dead unreachable grey gray fade faded if else switch condition values ahead inline",
            SettingsWords.GreyCodeAheadNote));

    public static readonly ToggleSetting AskBeforeRerun = new(s => s.AskBeforeRerun, (s, v) => s with { AskBeforeRerun = v },
        new(D.RunPage, SettingsWords.AskBeforeRerunLabel,
            "run debug profile again rerun restart running already stop confirm ask prompt question one copy instance accidental",
            SettingsWords.AskBeforeRerunNote));

    public static readonly NumberSetting ConsoleBufferKb = new(s => s.ConsoleBufferKb, (s, v) => s with { ConsoleBufferKb = (int)v }, 16, 102_400, 64,
        new(D.RunPage, SettingsWords.ConsoleBufferKbLabel, "console cycle buffer size output limit lines run debug build kb"), "KB");

    public static readonly NumberSetting ConsoleFontSize = new(s => s.ConsoleSize(), (s, v) => s with { ConsoleFontSize = v },
        AppSettings.MinFontSize, AppSettings.MaxFontSize, 1, new(D.RunPage, SettingsWords.ConsoleFontSizeLabel,
            "console output font size text zoom larger smaller run build debug tests logs aspire containers",
            SettingsWords.ConsoleFontSizeNote),
        given: s => s.ConsoleFontSize is not null, same: ("Same as the editor", s => s with { ConsoleFontSize = null }));

    public static readonly ChoiceSetting<ToolConfiguration> Eslint = new(s => s.Eslint, (s, v) => s with { Eslint = v });

    public static readonly ToggleSetting EslintFixOnSave = new(s => s.EslintFixOnSave, (s, v) => s with { EslintFixOnSave = v },
        new(D.EslintPage, SettingsWords.EslintFixOnSaveLabel, $"{D.EslintWords} fix on save actions on save autofix",
            SettingsWords.EslintFixOnSaveNote));

    public static readonly ChoiceSetting<ToolConfiguration> Prettier = new(s => s.Prettier, (s, v) => s with { Prettier = v });

    public static readonly ToggleSetting PrettierOnReformat = new(s => s.PrettierOnReformat, (s, v) => s with { PrettierOnReformat = v },
        new(D.PrettierPage, SettingsWords.PrettierOnReformatLabel, $"{D.PrettierWords} run on reformat code action"));

    public static readonly ToggleSetting PrettierOnSave = new(s => s.PrettierOnSave, (s, v) => s with { PrettierOnSave = v },
        new(D.PrettierPage, SettingsWords.PrettierOnSaveLabel, $"{D.PrettierWords} run on save actions on save",
            SettingsWords.PrettierOnSaveNote));

    public static readonly ToggleSetting DownloadJsonSchemas = new(s => s.DownloadJsonSchemas, (s, v) => s with { DownloadJsonSchemas = v },
        new(D.WebPage, SettingsWords.DownloadJsonSchemasLabel,
            "json schema schemas remote download web http https schemastore $schema validation completion",
            SettingsWords.DownloadJsonSchemasNote));

    public static readonly ToggleSetting DownloadStylesheets = new(s => s.DownloadStylesheets, (s, v) => s with { DownloadStylesheets = v },
        new(D.WebPage, SettingsWords.DownloadStylesheetsLabel,
            "css stylesheet stylesheets class classes remote download web http https cdn bootstrap link completion html razor blazor",
            SettingsWords.DownloadStylesheetsNote));

    public static readonly ChoiceSetting<RuntimeChoice> WebRuntime = new(s => s.WebRuntime, (s, v) => s with { WebRuntime = v },
        [(RuntimeChoice.FromLockfile, "As the folder's lockfile says"), (RuntimeChoice.Node, "Node.js"), (RuntimeChoice.Bun, "Bun"), (RuntimeChoice.Deno, "Deno")],
        new(D.WebPage, SettingsWords.WebRuntimeLabel, "runtime node nodejs bun deno lockfile bun.lock deno.lock javascript typescript language server eslint prettier",
            SettingsWords.WebRuntimeNote));

    public static readonly ChoiceSetting<Containers.EngineCli> ContainerEngine = new(s => s.ContainerEngine, (s, v) => s with { ContainerEngine = v },
        [(Containers.EngineCli.Automatic, "Docker's CLI, else WSL Containers"), (Containers.EngineCli.Docker, "Docker's CLI (docker)"),
            (Containers.EngineCli.Wslc, "WSL Containers (wslc)")],
        new(D.DockerPage, SettingsWords.ContainerEngineLabel, "container engine docker podman wsl wslc wsl containers windows cli context runtime compose",
            SettingsWords.ContainerEngineNote));

    public static readonly ToggleSetting DockerHubTags = new(s => s.DockerHubTags, (s, v) => s with { DockerHubTags = v },
        new(D.DockerPage, SettingsWords.DockerHubTagsLabel,
            "docker hub dockerfile containerfile image images tag tags from completion registry remote download web network",
            SettingsWords.DockerHubTagsNote));

    public static readonly ToggleSetting BuildKitChecks = new(s => s.BuildKitChecks, (s, v) => s with { BuildKitChecks = v },
        new(D.DockerPage, SettingsWords.BuildKitChecksLabel,
            "buildkit buildx build check checks lint rules warnings dockerfile containerfile base image images metadata registry registries network engine",
            SettingsWords.BuildKitChecksNote));

    public static readonly NumberSetting TerminalFontSize = new(s => s.TerminalFontSize, (s, v) => s with { TerminalFontSize = v },
        AppSettings.MinFontSize, AppSettings.MaxFontSize, 1, new(D.TerminalPage, SettingsWords.TerminalFontSizeLabel, "font size shell"));

    public static readonly FontSetting TerminalFontFamily = new(nameof(AppSettings.TerminalFontFamily), s => s.TerminalFontFamily, (s, v) => s with { TerminalFontFamily = v },
        "Same as the editor", FontChoices.Code, new(D.TerminalPage, SettingsWords.TerminalFontFamilyLabel, "font family typeface monospace monospaced shell"));

    public static readonly ProgramSetting TerminalShell = new(s => s.TerminalShell, (s, v) => s with { TerminalShell = v },
        () => Passenger.Terminal.TerminalSession.DefaultShell().App, new(D.TerminalPage, SettingsWords.TerminalShellLabel, "shell zsh bash powershell program"));

    public static readonly ProgramSetting Browser = new(s => s.Browser, (s, v) => s with { Browser = v },
        () => Run.PageBrowsers.SystemDefault,
        new(D.RunPage, Run.PageBrowsers.Row, "browser browsers chrome edge firefox safari chromium brave open page url launch web app blazor webassembly wasm debug debugger",
            SettingsWords.BrowserNote));

    public static readonly ProgramSetting GodotExecutable = new(s => s.GodotExecutable, (s, v) => s with { GodotExecutable = v },
        () => Run.GodotLaunch.Found(null) is { Exists: true } found ? found.Executable : "Not found",
        new(D.GodotPage, SettingsWords.GodotExecutableLabel, "godot godot4 engine game editor executable path program dotnet mono csharp c# scene environment variable",
            SettingsWords.GodotExecutableNote(Core.GodotExecutables.Variable, Core.GodotExecutables.Variable4)),
        Run.GodotLaunch.DescribedAsync);

    public static readonly ToggleSetting GodotLiveValues = new(s => s.GodotLiveValues, (s, v) => s with { GodotLiveValues = v },
        new(D.GodotPage, SettingsWords.GodotLiveValuesLabel, "godot live values members fields properties variables hints inline running game sparkline",
            SettingsWords.GodotLiveValuesNote));

    public static readonly ToggleSetting GodotTestsWindowed = new(s => s.GodotTestsWindowed, (s, v) => s with { GodotTestsWindowed = v },
        new(D.GodotPage, SettingsWords.GodotTestsWindowedLabel, "godot tests gut godottest window headless visible run unit",
            SettingsWords.GodotTestsWindowedNote));

    public static readonly ToggleSetting GodotDebugPlays = new(s => s.GodotDebugPlays, (s, v) => s with { GodotDebugPlays = v },
        new(D.GodotPage, SettingsWords.GodotDebugPlaysLabel, "godot editor play addon debug attach breakpoint held start",
            SettingsWords.GodotDebugPlaysNote));

    public static readonly ToggleSetting GodotSelectionFollows = new(s => s.GodotSelectionFollows, (s, v) => s with { GodotSelectionFollows = v },
        new(D.GodotPage, SettingsWords.GodotSelectionFollowsLabel, "godot editor selection scene dock node outline follow addon",
            SettingsWords.GodotSelectionFollowsNote));

    public static readonly ToggleSetting TerminalCopyOnSelection = new(s => s.TerminalCopyOnSelection, (s, v) => s with { TerminalCopyOnSelection = v },
        new(D.TerminalPage, SettingsWords.TerminalCopyOnSelectionLabel, "copy selection clipboard mouse drag word"));

    public static readonly ToggleSetting TerminalCursorBlinking = new(s => s.TerminalCursorBlinking, (s, v) => s with { TerminalCursorBlinking = v },
        new(D.TerminalPage, SettingsWords.TerminalCursorBlinkingLabel, "cursor caret blink blinking", SettingsWords.TerminalCursorBlinkingNote));

    public static readonly ChoiceSetting<Passenger.Terminal.CursorShape> TerminalCursorStyle = new(s => s.TerminalCursorStyle, (s, v) => s with { TerminalCursorStyle = v },
        [(Passenger.Terminal.CursorShape.Block, "Block"), (Passenger.Terminal.CursorShape.Bar, "Line"), (Passenger.Terminal.CursorShape.Underline, "Underline")],
        new(D.TerminalPage, SettingsWords.TerminalCursorStyleLabel, "cursor caret type style shape block line bar underline", SettingsWords.TerminalCursorStyleNote));

    public static readonly ToggleSetting McpServer = new(s => s.McpServer, (s, v) => s with { McpServer = v },
        new(D.AgentsPage, SettingsWords.McpServerLabel, D.McpWords,
            SettingsWords.McpServerNote));

    public static readonly ChoiceSetting<DiscordShown> DiscordShows = new(s => s.DiscordShows, (s, v) => s with { DiscordShows = v },
        Named<DiscordShown>(D.DiscordChoices));

    public static readonly NumberSetting DiscordIdleMinutes = new(s => s.DiscordIdleMinutes, (s, v) => s with { DiscordIdleMinutes = (int)v }, 1, 24 * 60, 1);

    public static readonly ToggleSetting TraceProtocols = new(s => s.TraceProtocols, (s, v) => s with { TraceProtocols = v },
        new(D.DiagnosticsPage, SettingsWords.TraceProtocolsLabel,
            "trace log lsp dap json-rpc language server debugger adapter vstest tests messages verbose mcp agent calls",
            SettingsWords.TraceProtocolsNote));

    public static readonly ToggleSetting LogEveryProgram = new(s => s.LogEveryProgram, (s, v) => s with { LogEveryProgram = v },
        new(D.DiagnosticsPage, SettingsWords.LogEveryProgramLabel, "debug log processes programs commands git dotnet exit code time",
            SettingsWords.LogEveryProgramNote));

    public static readonly ChoiceSetting<Passenger.Editor.KeymapPreset> Keymap = new(s => s.Keymap, (s, v) => s with { Keymap = v });

    public static readonly ChoiceSetting<DiffPlace> OpenDiffsIn = new(s => s.OpenDiffsIn, (s, v) => s with { OpenDiffsIn = v },
        [(DiffPlace.Tab, "An editor tab"), (DiffPlace.Window, "A separate window")],
        new(D.VersionControlPage, SettingsWords.OpenDiffsInLabel, "diff diffs show diff compare with revision branch commit log files window tab editor separate git vcs",
            SettingsWords.OpenDiffsInNote));

    public static readonly ChoiceSetting<DiffHighlighting> DiffHighlighting = new(s => s.DiffHighlighting, (s, v) => s with { DiffHighlighting = v },
        Vcs.DiffView.HighlightingWays,
        new(D.VersionControlPage, SettingsWords.DiffHighlightingLabel, "diff highlight highlighting differences words characters lines inline changed git vcs",
            SettingsWords.DiffHighlightingNote));

    public static readonly ChoiceSetting<CheckoutChanges> ChangesAtCheckout = new(s => s.ChangesAtCheckout, (s, v) => s with { ChangesAtCheckout = v },
        [(CheckoutChanges.Ask, "Ask"), (CheckoutChanges.Bring, "Bring them along"), (CheckoutChanges.StashAndReturn, "Stash them, unstashed on return"),
            (CheckoutChanges.Stash, "Stash them")],
        new(D.VersionControlPage, SettingsWords.ChangesAtCheckoutLabel,
            "checkout check out switch branch revision uncommitted changes local modifications stash shelve discard bring carry keep smart git vcs",
            SettingsWords.ChangesAtCheckoutNote));

    /// <summary>The keys XAML's layout is said over by: the XML formatter's (<c>xml_</c>, read under <c>resharper_xml_</c>
    /// too), and any <paramref name="more"/> after it.</summary>
    private static EditorConfigOver Xml(string key, params string[] more) => new(["xml_" + key, .. more], Language.Xaml) { Aliases = ["resharper_xml_" + key] };

    /// <summary>A key a script's layout is said over by.</summary>
    private static EditorConfigOver GDScript(string key) => new([key], Language.GDScript);

    /// <summary>An enum's values with the names Settings gives them, in the enum's order.</summary>
    private static (T Value, string Name)[] Named<T>(string[] names) where T : struct, Enum => [.. Enum.GetValues<T>().Zip(names)];
}
