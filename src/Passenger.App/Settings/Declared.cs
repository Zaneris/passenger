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
    /// <summary>Where Save and Save All are in the menus, which a Saving row's note names.</summary>
    private static Words Saves => MainMenu.PlaceOf("File", ActionTitles.Save);

    private static Words SavesAll => MainMenu.PlaceOf("File", ActionTitles.SaveAll);

    /// <summary>Every declaration, each adding itself as it is made, so this comes before them.</summary>
    internal static readonly List<Setting> All = [];

    /// <summary>Every declaration, in the order made.</summary>
    public static IReadOnlyList<Setting> Every => All;

    /// <summary>The settings with every value a theme gives filled in as it stands where the person gave none.</summary>
    public static AppSettings InForce(AppSettings settings) => All.Aggregate(settings, (filled, setting) => setting.FilledIn(filled));

    /// <summary>The .editorconfig keys that decide what no setting does, how lines are indented and what is at their ends, said
    /// on the row that tells where.</summary>
    public static readonly EditorConfigOver Indentation = new(["indent_style", "indent_size", "tab_width", "trim_trailing_whitespace"]);

    public static readonly ThemeSetting Look = new(code: false, s => s.Look, (s, v) => s with { Look = v },
        new(D.Appearance, SettingsWords.LookLabel, SettingsWords.LookWords(Words.Verbatim(string.Join(" ", ThemeSource.FormerlyCarried.Select(n => n.ToLowerInvariant())))))
        {
            When = new(s => !(s.FollowSystemContrast && SystemContrast.InForce.High), SettingsWords.HighContrastInstead(ThemeSource.HighContrast)),
        });

    public static readonly ChoiceSetting<ThemeChoice> Theme = new(s => s.Theme, (s, v) => s with { Theme = v },
        [(ThemeChoice.System, SettingsWords.ThemeSystemChoice), (ThemeChoice.Dark, SettingsWords.ThemeDarkChoice), (ThemeChoice.Light, SettingsWords.ThemeLightChoice)],
        new(D.Appearance, SettingsWords.ThemeLabel, SettingsWords.ThemeWords));

    public static readonly ThemeSetting ColourScheme = new(code: true, s => s.ColourScheme, (s, v) => s with { ColourScheme = v },
        new(D.Appearance, SettingsWords.ColourSchemeLabel, SettingsWords.ColourSchemeWords(Words.Verbatim(ThemeSource.FormerScheme.ToLowerInvariant())),
            SettingsWords.ColourSchemeNote));

    public static readonly FontSetting WindowFontFamily = new(nameof(AppSettings.WindowFontFamily), s => s.WindowFontFamily, (s, v) => s with { WindowFontFamily = v }, null,
        FontChoices.Window, new(D.Appearance, SettingsWords.WindowFontFamilyLabel, SettingsWords.WindowFontFamilyWords,
            SettingsWords.WindowFontFamilyNote));

    /// <summary>The least display scale: there, on a screen the system draws at 100%, the lowercase of the type ramp's
    /// smallest steps (<see cref="TypeRamp.Badge"/>'s bold m, <see cref="TypeRamp.Caption"/>'s e, a and s) still stands five
    /// pixels high, each stroke and counter a pixel of its own; any smaller and their counters fill in.</summary>
    public const double LeastDisplayScale = 0.75;

    public static readonly SizeSetting DisplayScale = new(s => s.DisplayScale, (s, v) => s with { DisplayScale = double.IsFinite(v) ? v : 1 },
        [LeastDisplayScale, 0.8, 0.9, 1, 1.25, 1.5, 1.75, 2, 2.5, 3],
        new(D.Appearance, SettingsWords.DisplayScaleLabel, SettingsWords.DisplayScaleWords,
            SettingsWords.DisplayScaleNote(BelowLeastScale)), BelowLeastScale);

    /// <summary>Why the display scale goes no lower than the type ramp's least, which its note and its refusal both say.</summary>
    private static Words BelowLeastScale => SettingsWords.DisplayScaleLeast(Numbers.Percent(LeastDisplayScale * 100, 0));

    public static readonly ThemedChoiceSetting<MainMenuLook> MainMenuLook = new(s => s.MainMenuLook, s => s.MainMenuAs(), (s, v) => s with { MainMenuLook = v },
        [(Passenger.App.MainMenuLook.Button, SettingsWords.MainMenuLookButtonChoice), (Passenger.App.MainMenuLook.MenuBar, SettingsWords.MainMenuLookMenuBarChoice)],
        new(D.LayoutPage, SettingsWords.MainMenuLookLabel, SettingsWords.MainMenuLookWords,
            SettingsWords.MainMenuLookNote));

    public static readonly ThemedChoiceSetting<ToolbarPlace> Toolbar = new(s => s.Toolbar, s => s.ToolbarAt(), (s, v) => s with { Toolbar = v },
        [(ToolbarPlace.TitleBar, SettingsWords.ToolbarTitleBarChoice), (ToolbarPlace.Row, SettingsWords.ToolbarRowChoice)],
        new(D.LayoutPage, SettingsWords.ToolbarLabel, SettingsWords.ToolbarWords,
            OperatingSystem.IsMacOS() ? SettingsWords.ToolbarNoteInTitleBar : SettingsWords.ToolbarNote));

    public static readonly ThemedChoiceSetting<EditorTabsPlace> EditorTabs = new(s => s.EditorTabs, s => s.TabsPlace(), (s, v) => s with { EditorTabs = v },
        [(EditorTabsPlace.Top, SettingsWords.EditorTabsTopChoice), (EditorTabsPlace.Left, SettingsWords.EditorTabsLeftChoice), (EditorTabsPlace.Right, SettingsWords.EditorTabsRightChoice)],
        new(D.LayoutPage, SettingsWords.EditorTabsLabel, SettingsWords.EditorTabsWords,
            SettingsWords.EditorTabsNote));

    public static readonly ThemedChoiceSetting<ToolWindowLook> ToolWindowLook = new(s => s.ToolWindowLook, s => s.ToolWindowsAs(), (s, v) => s with { ToolWindowLook = v },
        [(Passenger.App.ToolWindowLook.StripeIcons, SettingsWords.ToolWindowLookStripeIconsChoice), (Passenger.App.ToolWindowLook.TitledTabs, SettingsWords.ToolWindowLookTitledTabsChoice)],
        new(D.LayoutPage, SettingsWords.ToolWindowLookLabel, SettingsWords.ToolWindowLookWords,
            SettingsWords.ToolWindowLookNote));

    public static readonly ThemedChoiceSetting<ClosedToolWindows> ClosedToolWindows = new(s => s.ClosedToolWindows, s => s.ClosedWindows(),
        (s, v) => s with { ClosedToolWindows = v },
        [(Passenger.App.ClosedToolWindows.KeepIcons, SettingsWords.ClosedToolWindowsKeepIconsChoice), (Passenger.App.ClosedToolWindows.LeaveStripe, SettingsWords.ClosedToolWindowsLeaveStripeChoice)],
        new(D.LayoutPage, SettingsWords.ClosedToolWindowsLabel, SettingsWords.ClosedToolWindowsWords,
            SettingsWords.ClosedToolWindowsNote(MainMenu.PlaceOf("View", MainMenu.TitleOf(MainMenu.ToolWindows)))));

    public static readonly ChoiceSetting<WideLayout> WideLayout = new(s => s.WideLayout, (s, v) => s with { WideLayout = v },
        [(Passenger.App.WideLayout.OnceWide, SettingsWords.WideLayoutOnceWideChoice), (Passenger.App.WideLayout.Always, SettingsWords.WideLayoutAlwaysChoice), (Passenger.App.WideLayout.Never, SettingsWords.WideLayoutNeverChoice)],
        new(D.LayoutPage, SettingsWords.WideLayoutLabel, SettingsWords.WideLayoutWords,
            SettingsWords.WideLayoutNote(Docking.DockHost.WideFrom, Docking.DockHost.WideUntil)));

    public static readonly ThemedChoiceSetting<FindResults> FindResults = new(s => s.FindResults, s => s.FindResultsIn(), (s, v) => s with { FindResults = v },
        [(Passenger.App.FindResults.Popup, SettingsWords.FindResultsPopupChoice), (Passenger.App.FindResults.FindWindow, SettingsWords.FindResultsFindWindowChoice)],
        new(D.LayoutPage, SettingsWords.FindResultsLabel, SettingsWords.FindResultsWords,
            SettingsWords.FindResultsNote));

    public static readonly ToggleSetting FollowSystemContrast = new(s => s.FollowSystemContrast, (s, v) => s with { FollowSystemContrast = v },
        new(D.AccessibilityPage, SettingsWords.FollowSystemContrastLabel, SettingsWords.FollowSystemContrastWords,
            SettingsWords.FollowSystemContrastNote(ThemeSource.HighContrast)));

    public static readonly ChoiceSetting<StatePalette> StatePalette = new(s => s.StatePalette, (s, v) => s with { StatePalette = v },
        [(Passenger.App.StatePalette.Theme, SettingsWords.StatePaletteThemeChoice), (Passenger.App.StatePalette.ColourBlindSafe, SettingsWords.StatePaletteColourBlindSafeChoice)],
        new(D.AccessibilityPage, SettingsWords.StatePaletteLabel, SettingsWords.StatePaletteWords,
            SettingsWords.StatePaletteNote));

    public static readonly ChoiceSetting<SoundCuesPlayed> SoundCues = new(s => s.SoundCues, (s, v) => s with { SoundCues = v },
        [(SoundCuesPlayed.WithScreenReader, SettingsWords.SoundCuesWithScreenReaderChoice), (SoundCuesPlayed.Always, SettingsWords.SoundCuesAlwaysChoice), (SoundCuesPlayed.Never, SettingsWords.SoundCuesNeverChoice)],
        new(D.AccessibilityPage, SettingsWords.SoundCuesLabel, SettingsWords.SoundCuesWords,
            SettingsWords.SoundCuesNote));

    public static readonly ToggleSetting SoundOnErrorLine = Cue(s => s.SoundOnErrorLine, (s, v) => s with { SoundOnErrorLine = v },
        SettingsWords.SoundOnErrorLineLabel, SettingsWords.SoundOnErrorLineWords);

    public static readonly ToggleSetting SoundOnWarningLine = Cue(s => s.SoundOnWarningLine, (s, v) => s with { SoundOnWarningLine = v },
        SettingsWords.SoundOnWarningLineLabel, SettingsWords.SoundOnWarningLineWords);

    public static readonly ToggleSetting SoundOnBreakpointLine = Cue(s => s.SoundOnBreakpointLine, (s, v) => s with { SoundOnBreakpointLine = v },
        SettingsWords.SoundOnBreakpointLineLabel, SettingsWords.SoundOnBreakpointLineWords);

    public static readonly ToggleSetting SoundOnFoldedLine = Cue(s => s.SoundOnFoldedLine, (s, v) => s with { SoundOnFoldedLine = v },
        SettingsWords.SoundOnFoldedLineLabel, SettingsWords.SoundOnFoldedLineWords);

    public static readonly ToggleSetting SoundOnChangedLine = Cue(s => s.SoundOnChangedLine, (s, v) => s with { SoundOnChangedLine = v },
        SettingsWords.SoundOnChangedLineLabel, SettingsWords.SoundOnChangedLineWords);

    public static readonly ToggleSetting SoundOnBuildEnd = Cue(s => s.SoundOnBuildEnd, (s, v) => s with { SoundOnBuildEnd = v },
        SettingsWords.SoundOnBuildEndLabel, SettingsWords.SoundOnBuildEndWords);

    public static readonly ToggleSetting SoundOnTestsEnd = Cue(s => s.SoundOnTestsEnd, (s, v) => s with { SoundOnTestsEnd = v },
        SettingsWords.SoundOnTestsEndLabel, SettingsWords.SoundOnTestsEndWords);

    public static readonly ToggleSetting SoundOnDebuggerStop = Cue(s => s.SoundOnDebuggerStop, (s, v) => s with { SoundOnDebuggerStop = v },
        SettingsWords.SoundOnDebuggerStopLabel, SettingsWords.SoundOnDebuggerStopWords);

    public static readonly ToggleSetting SoundOnTerminalFailure = Cue(s => s.SoundOnTerminalFailure, (s, v) => s with { SoundOnTerminalFailure = v },
        SettingsWords.SoundOnTerminalFailureLabel, SettingsWords.SoundOnTerminalFailureWords);

    public static readonly ToggleSetting SoundOnSaveRefused = Cue(s => s.SoundOnSaveRefused, (s, v) => s with { SoundOnSaveRefused = v },
        SettingsWords.SoundOnSaveRefusedLabel, SettingsWords.SoundOnSaveRefusedWords);

    /// <summary>A sound cue's row on the Accessibility page, voided while the cues play never.</summary>
    private static ToggleSetting Cue(Func<AppSettings, bool> get, Func<AppSettings, bool, AppSettings> set, Words label, Words words) =>
        new(get, set, new(D.AccessibilityPage, label, SettingsWords.CueWords(words))
        {
            When = new(s => s.SoundCues != SoundCuesPlayed.Never, SettingsWords.SoundCuesNever),
        });

    public static readonly LanguageSetting DisplayLanguage = new(s => s.DisplayLanguage, (s, v) => s with { DisplayLanguage = v },
        new(D.GeneralPage, SettingsWords.Language, SettingsWords.LanguageWords, SettingsWords.LanguageNote(OperatingSystem.IsMacOS() ? "mac" : "other")));

    public static readonly ToggleSetting KeepRecentSolutions = new(s => s.KeepRecentSolutions, (s, v) => s with { KeepRecentSolutions = v },
        new(D.GeneralPage, SettingsWords.KeepRecentSolutionsLabel, SettingsWords.KeepRecentSolutionsWords,
            SettingsWords.KeepRecentSolutionsNote(menu: MainMenu.PlaceOf("File", MenuTitles.RecentSolutions),
                os: OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "mac" : "other")));

    public static readonly ToggleSetting ReopenProjectsOnStartup = new(s => s.ReopenProjectsOnStartup, (s, v) => s with { ReopenProjectsOnStartup = v },
        new(D.GeneralPage, SettingsWords.ReopenProjectsOnStartupLabel, SettingsWords.ReopenProjectsOnStartupWords)
        {
            When = new(s => s.KeepRecentSolutions, SettingsWords.RecentSolutionsUnkept),
        });

    public static readonly ToggleSetting ShowReadmeOnOpen = new(s => s.ShowReadmeOnOpen, (s, v) => s with { ShowReadmeOnOpen = v },
        new(D.GeneralPage, SettingsWords.ShowReadmeOnOpenLabel, SettingsWords.ShowReadmeOnOpenWords, SettingsWords.ShowReadmeOnOpenNote));

    public static readonly ChoiceSetting<OpenProjectIn> OpenProjectIn = new(s => s.OpenProjectIn, (s, v) => s with { OpenProjectIn = v }, D.OpenProjectChoices);

    public static readonly ChoiceSetting<ConfirmClosing> ConfirmBeforeClosing = new(s => s.ConfirmBeforeClosing, (s, v) => s with { ConfirmBeforeClosing = v },
        [(ConfirmClosing.Never, SettingsWords.ConfirmBeforeClosingNeverChoice), (ConfirmClosing.WhenQuitting, SettingsWords.ConfirmBeforeClosingWhenQuittingChoice), (ConfirmClosing.EveryWindow, SettingsWords.ConfirmBeforeClosingEveryWindowChoice)],
        new(D.GeneralPage, SettingsWords.ConfirmBeforeClosingLabel, SettingsWords.ConfirmBeforeClosingWords,
            SettingsWords.ConfirmBeforeClosingNote(OperatingSystem.IsMacOS() ? ActionTitles.QuitPassenger : MainMenu.PlaceOf("File", ActionTitles.Exit))));

    public static readonly ToggleSetting CheckForUpdates = new(s => s.CheckForUpdates, (s, v) => s with { CheckForUpdates = v },
        new(D.GeneralPage, SettingsWords.CheckForUpdatesLabel, SettingsWords.CheckForUpdatesWords,
            SettingsWords.CheckForUpdatesNote));

    public static readonly ToggleSetting GetPreviewReleases = new(s => s.GetsPreviews(Product.Version), (s, v) => s with { GetPreviewReleases = v },
        new(D.GeneralPage, SettingsWords.GetPreviewReleasesLabel, SettingsWords.GetPreviewReleasesWords, SettingsWords.GetPreviewReleasesNote),
        follows: (s => s.GetPreviewReleases is not null, s => s with { GetPreviewReleases = null }));

    public static readonly ChoiceSetting<DiscordShown> DiscordShows = new(s => s.DiscordShows, (s, v) => s with { DiscordShows = v },
        Named<DiscordShown>(D.DiscordChoices));

    public static readonly NumberSetting DiscordIdleMinutes = new(s => s.DiscordIdleMinutes, (s, v) => s with { DiscordIdleMinutes = (int)v }, 1, 24 * 60, 1);

    public static readonly ToggleSetting TraceProtocols = new(s => s.TraceProtocols, (s, v) => s with { TraceProtocols = v },
        new(D.DiagnosticsPage, SettingsWords.TraceProtocolsLabel,
            SettingsWords.TraceProtocolsWords,
            SettingsWords.TraceProtocolsNote(MainMenu.PlaceOf("Help", ActionTitles.ShowLog(FileManager.Name)))));

    public static readonly ToggleSetting LogEveryProgram = new(s => s.LogEveryProgram, (s, v) => s with { LogEveryProgram = v },
        new(D.DiagnosticsPage, SettingsWords.LogEveryProgramLabel, SettingsWords.LogEveryProgramWords,
            SettingsWords.LogEveryProgramNote));

    public static readonly FontSetting EditorFontFamily = new(nameof(AppSettings.EditorFontFamily), s => s.EditorFontFamily, (s, v) => s with { EditorFontFamily = v }, null,
        FontChoices.Code, new(D.EditorPage, SettingsWords.EditorFontFamilyLabel, SettingsWords.EditorFontFamilyWords,
            SettingsWords.EditorFontFamilyNote));

    public static readonly NumberSetting EditorFontSize = new(s => s.CodeSize(), (s, v) => s with { EditorFontSize = v },
        AppSettings.MinFontSize, AppSettings.MaxFontSize, 1, new(D.EditorPage, SettingsWords.EditorFontSizeLabel, SettingsWords.EditorFontSizeWords,
            SettingsWords.EditorFontSizeNote(MainMenu.PlaceOf("View/Active Editor", ActionTitles.ResetFontSize))),
        given: s => s.EditorFontSize is not null);

    public static readonly NumberSetting EditorLineSpacing = new(s => s.EditorLineSpacing, (s, v) => s with { EditorLineSpacing = v }, 0.8, 3, 0.1,
        new(D.EditorPage, SettingsWords.EditorLineSpacingLabel, SettingsWords.EditorLineSpacingWords));

    public static readonly ToggleSetting Ligatures = new(s => s.Ligatures, (s, v) => s with { Ligatures = v }, new(D.EditorPage, SettingsWords.LigaturesLabel, SettingsWords.LigaturesWords));

    public static readonly NumberSetting WheelLines = new(s => s.WheelLines ?? SystemWheel.System.Lines, (s, v) => s with { WheelLines = (int)v },
        1, SystemWheel.Most, 1, new(D.EditorPage, SettingsWords.WheelLinesLabel, SettingsWords.WheelLinesWords, SettingsWords.WheelLinesNote),
        given: s => s.WheelLines is not null, same: (SettingsWords.FromTheSystem, s => s with { WheelLines = null }));

    public static readonly ToggleSetting WheelZoom = new(s => s.WheelZoom, (s, v) => s with { WheelZoom = v },
        new(D.EditorPage, SettingsWords.WheelZoomLabel(KeyWords.Held(Editor.Keystroke.Command, SettingsWords.MouseWheel)),
            SettingsWords.WheelZoomWords));

    public static readonly NumberSetting MarkdownFontSize = new(s => s.MarkdownSize(), (s, v) => s with { MarkdownFontSize = v },
        AppSettings.MinFontSize, AppSettings.MaxFontSize, 1, new(D.EditorPage, SettingsWords.MarkdownFontSizeLabel, SettingsWords.MarkdownFontSizeWords,
            SettingsWords.MarkdownFontSizeNote(ActionTitles.WhatsNew, KeyWords.Held(Editor.Keystroke.Command, SettingsWords.MouseWheel))),
        given: s => s.MarkdownFontSize is not null);

    public static readonly ChoiceSetting<MiddleClick> MiddleClick = new(s => s.MiddleClick, (s, v) => s with { MiddleClick = v },
        [(Passenger.App.Settings.MiddleClick.Gesture, SettingsWords.MiddleClickGestureChoice), (Passenger.App.Settings.MiddleClick.Autoscroll, SettingsWords.MiddleClickAutoscrollChoice)],
        new(D.EditorPage, SettingsWords.MiddleClickLabel, SettingsWords.MiddleClickWords, SettingsWords.MiddleClickNote));

    public static readonly NumberSetting CaretWidth = new(s => s.CaretWidth, (s, v) => s with { CaretWidth = v }, 1, 8, 1,
        new(D.EditorPage, SettingsWords.CaretWidthLabel, SettingsWords.CaretWidthWords,
            SettingsWords.CaretWidthNote), SettingsWords.UnitPixels);

    public static readonly ChoiceSetting<Editor.LineNumbering> LineNumbers = new(s => s.LineNumbers, (s, v) => s with { LineNumbers = v },
        [(Editor.LineNumbering.Off, SettingsWords.LineNumbersOff), (Editor.LineNumbering.On, SettingsWords.LineNumbersOn),
            (Editor.LineNumbering.Relative, SettingsWords.LineNumbersRelative)],
        new(D.EditorPage, SettingsWords.LineNumbersLabel, SettingsWords.LineNumbersWords,
            SettingsWords.LineNumbersNote(number: Words.Code(":set number"), relativenumber: Words.Code(":set relativenumber"))));

    public static readonly ToggleSetting ShowNavigationBar = new(s => s.ShowNavigationBar, (s, v) => s with { ShowNavigationBar = v },
        new(D.EditorPage, SettingsWords.ShowNavigationBarLabel, SettingsWords.ShowNavigationBarWords,
            SettingsWords.ShowNavigationBarNote));

    public static readonly ToggleSetting ShowWhitespaces = new(s => s.ShowWhitespaces, (s, v) => s with { ShowWhitespaces = v },
        new(D.EditorPage, SettingsWords.ShowWhitespacesLabel, SettingsWords.ShowWhitespacesWords));

    public static readonly ToggleSetting StickyLines = new(s => s.StickyLines, (s, v) => s with { StickyLines = v },
        new(D.EditorPage, SettingsWords.StickyLinesLabel, SettingsWords.StickyLinesWords, SettingsWords.StickyLinesNote));

    public static readonly NumberSetting StickyLineCount = new(s => s.StickyLineCount, (s, v) => s with { StickyLineCount = (int)v }, 1, Editor.CodeEditor.MostStickyLines, 1,
        new(D.EditorPage, SettingsWords.StickyLineCountLabel, SettingsWords.StickyLineCountWords, SettingsWords.StickyLineCountNote)
        {
            When = new(s => s.StickyLines, SettingsWords.StickyLinesOff),
        });

    public static readonly ChoiceSetting<Editor.GuideStyle> IndentGuides = new(s => s.IndentGuides, (s, v) => s with { IndentGuides = v },
        [(Editor.GuideStyle.Off, SettingsWords.GuidesOff), (Editor.GuideStyle.Plain, SettingsWords.GuidesPlain),
            (Editor.GuideStyle.Levels, SettingsWords.GuidesLevels)],
        new(D.EditorPage, SettingsWords.IndentGuidesLabel, SettingsWords.IndentGuidesWords));

    public static readonly ToggleSetting ShowRuler = new(s => s.ShowRuler, (s, v) => s with { ShowRuler = v },
        new(D.EditorPage, SettingsWords.ShowRulerLabel, SettingsWords.ShowRulerWords));

    public static readonly NumberSetting RulerColumn = new(s => s.RulerColumn, (s, v) => s with { RulerColumn = (int)v }, 0, 1000, 1,
        new(D.EditorPage, SettingsWords.RulerColumnLabel, SettingsWords.RulerColumnWords, SettingsWords.RulerColumnNote)
        {
            When = new(s => s.ShowRuler, SettingsWords.ShowRulerOff),
            Over = new(["max_line_length"]),
        }, SettingsWords.UnitColumns);

    public static readonly ToggleSetting ShowCodeMap = new(s => s.ShowCodeMap, (s, v) => s with { ShowCodeMap = v },
        new(D.EditorPage, SettingsWords.ShowCodeMapLabel, SettingsWords.ShowCodeMapWords, SettingsWords.ShowCodeMapNote));

    public static readonly NumberSetting CodeMapWidth = new(s => s.CodeMapWidth, (s, v) => s with { CodeMapWidth = v },
        Passenger.Editor.CodeEditor.LeastCodeMapWidth, Passenger.Editor.CodeEditor.MostCodeMapWidth, 10,
        new(D.EditorPage, SettingsWords.CodeMapWidthLabel, SettingsWords.CodeMapWidthWords) { When = new(s => s.ShowCodeMap, SettingsWords.CodeMapOff) },
        SettingsWords.UnitPixels);

    public static readonly ToggleSetting RainbowBraces = new(s => s.RainbowBraces, (s, v) => s with { RainbowBraces = v },
        new(D.EditorPage, SettingsWords.RainbowBracesLabel, SettingsWords.RainbowBracesWords));

    public static readonly ToggleSetting SoftWrapIndent = new(s => s.SoftWrapIndent, (s, v) => s with { SoftWrapIndent = v },
        new(D.EditorPage, SettingsWords.SoftWrapIndentLabel, SettingsWords.SoftWrapIndentWords));

    public static readonly ToggleSetting XamlWorkspace = new(s => s.XamlWorkspace, (s, v) => s with { XamlWorkspace = v },
        new(D.EditorPage, SettingsWords.XamlWorkspaceLabel,
            SettingsWords.XamlWorkspaceWords,
            SettingsWords.XamlWorkspaceNote));

    public static readonly ToggleSetting OpenFormsInDesigner = new(s => s.OpenFormsInDesigner, (s, v) => s with { OpenFormsInDesigner = v },
        new(D.EditorPage, SettingsWords.OpenFormsInDesignerLabel, SettingsWords.OpenFormsInDesignerWords,
            SettingsWords.OpenFormsInDesignerNote(ToolWindowTitles.Explorer, ActionTitles.GoToFile, ToolWindowTitles.Toolbox, ActionTitles.FormCodeOnly)));

    public static readonly ToggleSetting VimMode = new(s => s.VimMode, (s, v) => s with { VimMode = v },
        new(D.TypingPage, SettingsWords.VimModeLabel, SettingsWords.VimModeWords));

    public static readonly VimKeysSetting VimKeysToKeymap = new(nameof(AppSettings.VimKeysToKeymap), s => s.VimKeysToKeymap, (s, v) => s with { VimKeysToKeymap = v },
        new(D.TypingPage, SettingsWords.VimKeysToKeymapLabel, SettingsWords.VimKeysToKeymapWords,
            SettingsWords.VimKeysToKeymapNote) { When = new(s => s.VimMode, SettingsWords.VimModeOff) });

    public static readonly ToggleSetting CloseTags = new(s => s.CloseTags, (s, v) => s with { CloseTags = v },
        new(D.TypingPage, SettingsWords.CloseTagsLabel, SettingsWords.CloseTagsWords));

    public static readonly ToggleSetting TabStepsOverClosers = new(s => s.TabStepsOverClosers, (s, v) => s with { TabStepsOverClosers = v },
        new(D.TypingPage, SettingsWords.TabStepsOverClosersLabel, SettingsWords.TabStepsOverClosersWords,
            SettingsWords.TabStepsOverClosersNote));

    public static readonly ToggleSetting IndentPasted = new(s => s.IndentPasted, (s, v) => s with { IndentPasted = v },
        new(D.TypingPage, SettingsWords.IndentPastedLabel, SettingsWords.IndentPastedWords,
            SettingsWords.IndentPastedNote(Editor.EditorActionTitles.PasteAsPlainText)));

    public static readonly ToggleSetting CompletionParentheses = new(s => s.CompletionParentheses, (s, v) => s with { CompletionParentheses = v },
        new(D.TypingPage, SettingsWords.CompletionParenthesesLabel, SettingsWords.CompletionParenthesesWords,
            SettingsWords.CompletionParenthesesNote(KeyWords.Of(Avalonia.Input.Key.Enter), KeyWords.Of(Avalonia.Input.Key.Tab))));

    public static readonly ToggleSetting SolutionWideAnalysis = new(s => s.SolutionWideAnalysis, (s, v) => s with { SolutionWideAnalysis = v },
        new(D.AnalysisPage, SettingsWords.SolutionWideAnalysisLabel, SettingsWords.SolutionWideAnalysisWords,
            SettingsWords.SolutionWideAnalysisNote));

    public static readonly ToggleSetting FullDocumentationOnHover = new(s => s.FullDocumentationOnHover, (s, v) => s with { FullDocumentationOnHover = v },
        new(D.AnalysisPage, SettingsWords.FullDocumentationOnHoverLabel, SettingsWords.FullDocumentationOnHoverWords));

    public static readonly ChoiceSetting<FixesMarked> MarkFixes = new(s => s.MarkFixes, (s, v) => s with { MarkFixes = v },
        [(FixesMarked.FixesAndRefactorings, SettingsWords.MarkFixesAllChoice), (FixesMarked.Fixes, SettingsWords.MarkFixesFixesChoice), (FixesMarked.Never, SettingsWords.MarkFixesNeverChoice)],
        new(D.AnalysisPage, SettingsWords.MarkFixesLabel, SettingsWords.MarkFixesWords, SettingsWords.MarkFixesNote));

    public static readonly ToggleSetting ParameterHints = new(s => s.ParameterHints, (s, v) => s with { ParameterHints = v },
        new(D.AnalysisPage, SettingsWords.ParameterHintsLabel, SettingsWords.ParameterHintsWords));

    public static readonly ToggleSetting TypeHints = new(s => s.TypeHints, (s, v) => s with { TypeHints = v },
        new(D.AnalysisPage, SettingsWords.TypeHintsLabel, SettingsWords.TypeHintsWords));

    public static readonly ToggleSetting InterceptorHints = new(s => s.InterceptorHints, (s, v) => s with { InterceptorHints = v },
        new(D.AnalysisPage, SettingsWords.InterceptorHintsLabel, SettingsWords.InterceptorHintsWords));

    public static readonly ToggleSetting Signposts = new(s => s.Signposts, (s, v) => s with { Signposts = v },
        new(D.AnalysisPage, SettingsWords.SignpostsLabel, SettingsWords.SignpostsWords,
            SettingsWords.SignpostsNote));

    public static readonly ToggleSetting SignpostUsages = new(s => s.SignpostUsages, (s, v) => s with { SignpostUsages = v },
        new(D.AnalysisPage, SettingsWords.SignpostUsagesLabel, SettingsWords.SignpostUsagesWords) { When = new(s => s.Signposts, SettingsWords.SignpostsOff) });

    public static readonly ToggleSetting SignpostInheriting = new(s => s.SignpostInheriting, (s, v) => s with { SignpostInheriting = v },
        new(D.AnalysisPage, SettingsWords.SignpostInheritingLabel, SettingsWords.SignpostInheritingWords)
        { When = new(s => s.Signposts, SettingsWords.SignpostsOff) });

    public static readonly ToggleSetting SignpostAuthors = new(s => s.SignpostAuthors, (s, v) => s with { SignpostAuthors = v },
        new(D.AnalysisPage, SettingsWords.SignpostAuthorsLabel, SettingsWords.SignpostAuthorsWords) { When = new(s => s.Signposts, SettingsWords.SignpostsOff) });

    public static readonly ToggleSetting SignpostComplexity = new(s => s.SignpostComplexity, (s, v) => s with { SignpostComplexity = v },
        new(D.AnalysisPage, SettingsWords.SignpostComplexityLabel, SettingsWords.SignpostComplexityWords,
            SettingsWords.SignpostComplexityNote)
        { When = new(s => s.Signposts, SettingsWords.SignpostsOff) });

    private static readonly SettingWhen ComplexityShown = new(s => s.Signposts && s.SignpostComplexity, SettingsWords.ComplexityOff);

    public static readonly NumberSetting SignpostComplexityMinimum = new(s => s.SignpostComplexityMinimum,
        (s, v) => s with { SignpostComplexityMinimum = (int)v }, 0, int.MaxValue, 1,
        new(D.AnalysisPage, SettingsWords.SignpostComplexityMinimumLabel, SettingsWords.SignpostComplexityMinimumWords,
            SettingsWords.SignpostComplexityMinimumNote)
        { When = ComplexityShown });

    public static readonly NumberSetting SignpostComplexityYellowFrom = new(s => s.SignpostComplexityYellowFrom,
        (s, v) => s with { SignpostComplexityYellowFrom = (int)v }, 0, int.MaxValue, 1,
        new(D.AnalysisPage, SettingsWords.SignpostComplexityYellowFromLabel, SettingsWords.SignpostComplexityYellowFromWords,
            SettingsWords.SignpostComplexityYellowFromNote)
        { When = ComplexityShown }, refused: YellowAboveRed);

    public static readonly NumberSetting SignpostComplexityRedFrom = new(s => s.SignpostComplexityRedFrom,
        (s, v) => s with { SignpostComplexityRedFrom = (int)v }, 0, int.MaxValue, 1,
        new(D.AnalysisPage, SettingsWords.SignpostComplexityRedFromLabel, SettingsWords.SignpostComplexityRedFromWords,
            SettingsWords.SignpostComplexityRedFromNote)
        { When = ComplexityShown }, refused: YellowAboveRed);

    /// <summary>Why complexity's yellow cannot begin where it does: above where red begins, which leaves no score yellow.</summary>
    private static Words? YellowAboveRed(AppSettings s) => s.SignpostComplexityYellowFrom > s.SignpostComplexityRedFrom
        ? SettingsWords.ComplexityYellowAboveRed(s.SignpostComplexityYellowFrom, s.SignpostComplexityRedFrom)
        : null;

    public static readonly ToggleSetting FoldFileHeader = new(s => s.FoldFileHeader, (s, v) => s with { FoldFileHeader = v },
        new(D.CodeFoldingPage, SettingsWords.FoldFileHeaderLabel, SettingsWords.FoldFileHeaderWords(SettingsWords.FoldingWords)));

    public static readonly ToggleSetting FoldImports = new(s => s.FoldImports, (s, v) => s with { FoldImports = v },
        new(D.CodeFoldingPage, SettingsWords.FoldImportsLabel, SettingsWords.FoldImportsWords(SettingsWords.FoldingWords)));

    public static readonly ToggleSetting FoldDocComments = new(s => s.FoldDocComments, (s, v) => s with { FoldDocComments = v },
        new(D.CodeFoldingPage, SettingsWords.FoldDocCommentsLabel, SettingsWords.FoldDocCommentsWords(SettingsWords.FoldingWords)));

    public static readonly ToggleSetting FoldMethodBodies = new(s => s.FoldMethodBodies, (s, v) => s with { FoldMethodBodies = v },
        new(D.CodeFoldingPage, SettingsWords.FoldMethodBodiesLabel, SettingsWords.FoldMethodBodiesWords(SettingsWords.FoldingWords)));

    public static readonly ToggleSetting FoldPreprocessorRegions = new(s => s.FoldPreprocessorRegions, (s, v) => s with { FoldPreprocessorRegions = v },
        new(D.CodeFoldingPage, SettingsWords.FoldPreprocessorRegionsLabel, SettingsWords.FoldPreprocessorRegionsWords(SettingsWords.FoldingWords)));

    public static readonly ToggleSetting FoldComments = new(s => s.FoldComments, (s, v) => s with { FoldComments = v },
        new(D.CodeFoldingPage, SettingsWords.FoldCommentsLabel, SettingsWords.FoldCommentsWords(SettingsWords.FoldingWords)));

    public static readonly ToggleSetting FoldXmlTags = new(s => s.FoldXmlTags, (s, v) => s with { FoldXmlTags = v },
        new(D.CodeFoldingPage, SettingsWords.FoldXmlTagsLabel, SettingsWords.FoldXmlTagsWords(SettingsWords.FoldingWords)));

    public static readonly ToggleSetting SaveOnDeactivation = new(s => s.SaveOnDeactivation, (s, v) => s with { SaveOnDeactivation = v },
        new(D.SavingPage, SettingsWords.SaveOnDeactivationLabel, SettingsWords.SaveOnDeactivationWords));

    public static readonly NumberSetting IdleSeconds = new(s => s.IdleSeconds, (s, v) => s with { IdleSeconds = (int)v }, 1, 3600, 1);

    public static readonly ToggleSetting ReformatOnSave = new(s => s.ReformatOnSave, (s, v) => s with { ReformatOnSave = v },
        new(D.SavingPage, SettingsWords.ReformatOnSaveLabel, SettingsWords.ReformatOnSaveWords,
            SettingsWords.ReformatOnSaveNote(Saves, SavesAll, SettingsDialog.PlaceOf(SettingsDialog.GDScriptCodeStylePage))));

    public static readonly ToggleSetting OptimizeImportsOnSave = new(s => s.OptimizeImportsOnSave, (s, v) => s with { OptimizeImportsOnSave = v },
        new(D.SavingPage, SettingsWords.OptimizeImportsOnSaveLabel, SettingsWords.OptimizeImportsOnSaveWords,
            SettingsWords.OptimizeImportsOnSaveNote(Saves, SavesAll)));

    public static readonly ToggleSetting EnsureFinalLineBreak = new(s => s.EnsureFinalLineBreak, (s, v) => s with { EnsureFinalLineBreak = v },
        new(D.SavingPage, SettingsWords.EnsureFinalLineBreakLabel, SettingsWords.EnsureFinalLineBreakWords,
            SettingsWords.EnsureFinalLineBreakNote)
        {
            Over = new(["insert_final_newline"]),
        });

    public static readonly ChoiceSetting<CSharpFormatter> CSharpFormatter = new(s => s.CSharpFormatter, (s, v) => s with { CSharpFormatter = v },
        [(Settings.CSharpFormatter.Passenger, SettingsWords.CSharpFormatterPassengerChoice), (Settings.CSharpFormatter.DotnetFormat, SettingsWords.CSharpFormatterDotnetFormatChoice)],
        new(D.CSharpCodeStylePage, SettingsWords.CSharpFormatterLabel, SettingsWords.CSharpFormatterWords,
            SettingsWords.CSharpFormatterNote));

    public static readonly ToggleSetting FormatOnType = new(s => s.FormatOnType, (s, v) => s with { FormatOnType = v },
        new(D.CSharpCodeStylePage, SettingsWords.FormatOnTypeLabel, SettingsWords.FormatOnTypeWords,
            SettingsWords.FormatOnTypeNote(KeyWords.Of(Avalonia.Input.Key.Enter))));

    public static readonly ChoiceSetting<XamlAttributeStyle> AttributeStyle = new(s => s.XamlFormat.AttributeStyle, (s, v) => s with { XamlFormat = s.XamlFormat with { AttributeStyle = v } },
        Named<XamlAttributeStyle>(D.AttributeStyles),
        new(D.XamlCodeStylePage, SettingsWords.AttributeStyleLabel, SettingsWords.AttributeStyleWords(SettingsWords.XamlWords),
            SettingsWords.AttributeStyleNote) { Over = Xml("attribute_style") });

    public static readonly ChoiceSetting<XamlAttributeIndent> AttributeIndent = new(s => s.XamlFormat.AttributeIndent, (s, v) => s with { XamlFormat = s.XamlFormat with { AttributeIndent = v } },
        Named<XamlAttributeIndent>(D.AttributeIndents),
        new(D.XamlCodeStylePage, SettingsWords.AttributeIndentLabel, SettingsWords.AttributeIndentWords(SettingsWords.XamlWords))
        {
            Over = Xml("attribute_indent"),
        });

    public static readonly ToggleSetting SpacesAroundEquals = new(s => s.XamlFormat.SpacesAroundEquals, (s, v) => s with { XamlFormat = s.XamlFormat with { SpacesAroundEquals = v } },
        new(D.XamlCodeStylePage, SettingsWords.SpacesAroundEqualsLabel, SettingsWords.SpacesAroundEqualsWords(SettingsWords.XamlWords)) { Over = Xml("spaces_around_eq_in_attribute") });

    public static readonly ToggleSetting SpaceAfterLastAttribute = new(s => s.XamlFormat.SpaceAfterLastAttribute,
        (s, v) => s with { XamlFormat = s.XamlFormat with { SpaceAfterLastAttribute = v } },
        new(D.XamlCodeStylePage, SettingsWords.SpaceAfterLastAttributeLabel, SettingsWords.SpaceAfterLastAttributeWords(SettingsWords.XamlWords)) { Over = Xml("space_after_last_attribute") });

    public static readonly ToggleSetting SpaceBeforeSelfClosing = new(s => s.XamlFormat.SpaceBeforeSelfClosing,
        (s, v) => s with { XamlFormat = s.XamlFormat with { SpaceBeforeSelfClosing = v } },
        new(D.XamlCodeStylePage, SettingsWords.SpaceBeforeSelfClosingLabel, SettingsWords.SpaceBeforeSelfClosingWords(SettingsWords.XamlWords)) { Over = Xml("space_before_self_closing") });

    public static readonly ToggleSetting KeepLineBreaks = new(s => s.XamlFormat.KeepLineBreaks, (s, v) => s with { XamlFormat = s.XamlFormat with { KeepLineBreaks = v } },
        new(D.XamlCodeStylePage, SettingsWords.KeepLineBreaksLabel, SettingsWords.KeepLineBreaksWords(SettingsWords.XamlWords)) { Over = Xml("keep_user_linebreaks") });

    public static readonly NumberSetting MaxBlankLines = new(s => s.XamlFormat.MaxBlankLines, (s, v) => s with { XamlFormat = s.XamlFormat with { MaxBlankLines = (int)v } },
        0, XamlFormatSettings.MostBlankLines, 1, new(D.XamlCodeStylePage, SettingsWords.MaxBlankLinesLabel, SettingsWords.MaxBlankLinesWords(SettingsWords.XamlWords))
        {
            Over = Xml("max_blank_lines_between_tags"),
        });

    public static readonly ToggleSetting MultilineElementsOnNewLine = new(s => s.XamlFormat.MultilineElementsOnNewLine,
        (s, v) => s with { XamlFormat = s.XamlFormat with { MultilineElementsOnNewLine = v } },
        new(D.XamlCodeStylePage, SettingsWords.MultilineElementsOnNewLineLabel, SettingsWords.MultilineElementsOnNewLineWords(SettingsWords.XamlWords))
        {
            Over = Xml("linebreak_before_multiline_elements"),
        });

    public static readonly ToggleSetting SinglelineElementsOnNewLine = new(s => s.XamlFormat.SinglelineElementsOnNewLine,
        (s, v) => s with { XamlFormat = s.XamlFormat with { SinglelineElementsOnNewLine = v } },
        new(D.XamlCodeStylePage, SettingsWords.SinglelineElementsOnNewLineLabel, SettingsWords.SinglelineElementsOnNewLineWords(SettingsWords.XamlWords))
        {
            Over = Xml("linebreak_before_singleline_elements"),
        });

    public static readonly ToggleSetting BreaksInsideElementsWithChildren = new(s => s.XamlFormat.BreaksInsideElementsWithChildren,
        (s, v) => s with { XamlFormat = s.XamlFormat with { BreaksInsideElementsWithChildren = v } },
        new(D.XamlCodeStylePage, SettingsWords.BreaksInsideElementsWithChildrenLabel,
            SettingsWords.BreaksInsideElementsWithChildrenWords(SettingsWords.XamlWords)) { Over = Xml("linebreaks_inside_tags_for_elements_with_child_elements") });

    public static readonly ToggleSetting BreaksInsideMultilineElements = new(s => s.XamlFormat.BreaksInsideMultilineElements,
        (s, v) => s with { XamlFormat = s.XamlFormat with { BreaksInsideMultilineElements = v } },
        new(D.XamlCodeStylePage, SettingsWords.BreaksInsideMultilineElementsLabel, SettingsWords.BreaksInsideMultilineElementsWords(SettingsWords.XamlWords))
        {
            Over = Xml("linebreaks_inside_tags_for_multiline_elements"),
        });

    public static readonly ChoiceSetting<XamlContentIndent> ChildIndent = new(s => s.XamlFormat.ChildIndent, (s, v) => s with { XamlFormat = s.XamlFormat with { ChildIndent = v } },
        Named<XamlContentIndent>(D.ContentIndents),
        new(D.XamlCodeStylePage, SettingsWords.ChildIndentLabel, SettingsWords.ChildIndentWords(SettingsWords.XamlWords))
        {
            Over = Xml("indent_child_elements"),
        });

    public static readonly ChoiceSetting<XamlContentIndent> TextIndent = new(s => s.XamlFormat.TextIndent, (s, v) => s with { XamlFormat = s.XamlFormat with { TextIndent = v } },
        Named<XamlContentIndent>(D.ContentIndents),
        new(D.XamlCodeStylePage, SettingsWords.TextIndentLabel, SettingsWords.TextIndentWords(SettingsWords.XamlWords)) { Over = Xml("indent_text") });

    public static readonly ToggleSetting BlankLineAfterProcessingInstructions = new(s => s.XamlFormat.BlankLineAfterProcessingInstructions,
        (s, v) => s with { XamlFormat = s.XamlFormat with { BlankLineAfterProcessingInstructions = v } },
        new(D.XamlCodeStylePage, SettingsWords.BlankLineAfterProcessingInstructionsLabel, SettingsWords.BlankLineAfterProcessingInstructionsWords(SettingsWords.XamlWords))
        {
            Over = Xml("blank_line_after_pi"),
        });

    public static readonly ToggleSetting WrapTags = new(s => s.XamlFormat.WrapTags, (s, v) => s with { XamlFormat = s.XamlFormat with { WrapTags = v } },
        new(D.XamlCodeStylePage, SettingsWords.WrapTagsLabel, SettingsWords.WrapTagsWords(SettingsWords.XamlWords))
        {
            Over = Xml("wrap_tags_and_pi"),
        });

    public static readonly ToggleSetting WrapAroundElements = new(s => s.XamlFormat.WrapAroundElements, (s, v) => s with { XamlFormat = s.XamlFormat with { WrapAroundElements = v } },
        new(D.XamlCodeStylePage, SettingsWords.WrapAroundElementsLabel, SettingsWords.WrapAroundElementsWords(SettingsWords.XamlWords))
        {
            Over = Xml("wrap_around_elements"),
        });

    public static readonly NumberSetting RightMargin = new(s => s.XamlFormat.RightMargin, (s, v) => s with { XamlFormat = s.XamlFormat with { RightMargin = (int)v } },
        0, XamlFormatSettings.WidestMargin, 1,
        new(D.XamlCodeStylePage, SettingsWords.RightMarginLabel, SettingsWords.RightMarginWords(SettingsWords.XamlWords))
        {
            When = new(s => s.XamlFormat.WrapTags || s.XamlFormat.WrapAroundElements, SettingsWords.WrapTagsOff),
            Over = Xml("max_line_length", "max_line_length"),
        });

    public static readonly ToggleSetting ReorderAttributes = new(s => s.XamlFormat.ReorderAttributes,
        (s, v) => s with { XamlFormat = s.XamlFormat with { ReorderAttributes = v } },
        new(D.XamlCodeStylePage, SettingsWords.ReorderAttributesLabel, SettingsWords.ReorderAttributesWords(SettingsWords.XamlWords),
            SettingsWords.ReorderAttributesNote)
        {
            Over = new(["xaml_enable_attribute_reordering"], Language.Xaml),
        });

    public static readonly LinesSetting AttributeOrder = new(s => s.XamlFormat.AttributeOrder, (s, v) => s with { XamlFormat = s.XamlFormat with { AttributeOrder = v } },
        ';', 210, new(D.XamlCodeStylePage, SettingsWords.AttributeOrderLabel, SettingsWords.AttributeOrderWords(SettingsWords.XamlWords))
        {
            When = new(s => s.XamlFormat.ReorderAttributes, SettingsWords.ReorderAttributesOff),
            Over = new(["xaml_attribute_ordering_rule_groups"], Language.Xaml),
        });

    public static readonly ToggleSetting CollapseEmptyElements = new(s => s.XamlFormat.CollapseEmptyElements,
        (s, v) => s with { XamlFormat = s.XamlFormat with { CollapseEmptyElements = v } },
        new(D.XamlCodeStylePage, SettingsWords.CollapseEmptyElementsLabel, SettingsWords.CollapseEmptyElementsWords(SettingsWords.XamlWords))
        {
            Over = new(["xaml_remove_ending_tag_of_empty_element"], Language.Xaml),
        });

    public static readonly ToggleSetting GDScriptWrapLongLines = new(s => s.GDScriptFormat.WrapLongLines,
        (s, v) => s with { GDScriptFormat = s.GDScriptFormat with { WrapLongLines = v } },
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptWrapLongLinesLabel, SettingsWords.GDScriptWrapLongLinesWords(SettingsWords.GDScriptWords),
            SettingsWords.GDScriptWrapLongLinesNote) { Over = GDScript("max_line_length") });

    public static readonly NumberSetting GDScriptLineLength = new(s => s.GDScriptFormat.LineLength,
        (s, v) => s with { GDScriptFormat = s.GDScriptFormat with { LineLength = (int)v } },
        GDScriptFormatSettings.ShortestLine, GDScriptFormatSettings.LongestLine, 1,
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptLineLengthLabel, SettingsWords.GDScriptLineLengthWords(SettingsWords.GDScriptWords),
            SettingsWords.GDScriptLineLengthNote)
        {
            When = new(s => s.GDScriptFormat.WrapLongLines, SettingsWords.WrapLongLinesOff),
            Over = GDScript("max_line_length"),
        });

    public static readonly NumberSetting GDScriptBlankLines = new(s => s.GDScriptFormat.BlankLinesAroundFunctions,
        (s, v) => s with { GDScriptFormat = s.GDScriptFormat with { BlankLinesAroundFunctions = (int)v } }, 1, 2, 1,
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptBlankLinesLabel, SettingsWords.GDScriptBlankLinesWords(SettingsWords.GDScriptWords),
            SettingsWords.GDScriptBlankLinesNote) { Over = GDScript("gdscript_blank_lines_around_functions") });

    public static readonly ToggleSetting GDScriptTrailingCommas = new(s => s.GDScriptFormat.TrailingCommas,
        (s, v) => s with { GDScriptFormat = s.GDScriptFormat with { TrailingCommas = v } },
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptTrailingCommasLabel, SettingsWords.GDScriptTrailingCommasWords(SettingsWords.GDScriptWords),
            SettingsWords.GDScriptTrailingCommasNote) { Over = GDScript("gdscript_trailing_comma") });

    public static readonly ToggleSetting GDScriptFormatOnSave = new(s => s.GDScriptFormatOnSave, (s, v) => s with { GDScriptFormatOnSave = v },
        new(D.GDScriptCodeStylePage, SettingsWords.GDScriptFormatOnSaveLabel, SettingsWords.GDScriptFormatOnSaveWords(SettingsWords.GDScriptWords),
            SettingsWords.GDScriptFormatOnSaveNote(Saves, SavesAll)));

    public static readonly ChoiceSetting<Database.SqlKeywordCase> SqlKeywords = new(s => s.SqlKeywords, (s, v) => s with { SqlKeywords = v },
        Named<Database.SqlKeywordCase>(D.SqlKeywordCases),
        new(D.SqlCodeStylePage, SettingsWords.SqlKeywordsLabel, SettingsWords.SqlKeywordsWords,
            SettingsWords.SqlKeywordsNote));

    public static readonly ToggleSetting AlwaysSelectOpenedFile = new(s => s.AlwaysSelectOpenedFile, (s, v) => s with { AlwaysSelectOpenedFile = v },
        new(D.ExplorerPage, SettingsWords.AlwaysSelectOpenedFileLabel, SettingsWords.AlwaysSelectOpenedFileWords,
            SettingsWords.AlwaysSelectOpenedFileNote));

    public static readonly ToggleSetting OpenFilesWithSingleClick = new(s => s.OpenFilesWithSingleClick, (s, v) => s with { OpenFilesWithSingleClick = v },
        new(D.ExplorerPage, SettingsWords.OpenFilesWithSingleClickLabel, SettingsWords.OpenFilesWithSingleClickWords,
            SettingsWords.OpenFilesWithSingleClickNote(KeyWords.Of(ListKeys.OpenKey))));

    public static readonly ToggleSetting OpenProjectFileOnDoubleClick = new(s => s.OpenProjectFileOnDoubleClick, (s, v) => s with { OpenProjectFileOnDoubleClick = v },
        new(D.ExplorerPage, SettingsWords.OpenProjectFileOnDoubleClickLabel, SettingsWords.OpenProjectFileOnDoubleClickWords,
            SettingsWords.OpenProjectFileOnDoubleClickNote(KeyWords.Of(ListKeys.OpenKey))));

    public static readonly ToggleSetting NestFiles = new(s => s.NestFiles, (s, v) => s with { NestFiles = v },
        new(D.ExplorerPage, SettingsWords.NestFilesLabel, SettingsWords.NestFilesWords,
            SettingsWords.NestFilesNote));

    public static readonly ToggleSetting PlainFolderIcons = new(s => s.PlainFolderIcons, (s, v) => s with { PlainFolderIcons = v },
        new(D.ExplorerPage, SettingsWords.PlainFolderIconsLabel, SettingsWords.PlainFolderIconsWords,
            SettingsWords.PlainFolderIconsNote));

    public static readonly ToggleSetting FilledFolderIcons = new(s => s.FilledFolderIcons, (s, v) => s with { FilledFolderIcons = v },
        new(D.ExplorerPage, SettingsWords.FilledFolderIconsLabel, SettingsWords.FilledFolderIconsWords,
            SettingsWords.FilledFolderIconsNote) { When = new(s => s.PlainFolderIcons, SettingsWords.PlainFolderIconsOff) });

    public static readonly ProgramSetting TerminalShell = new(s => s.TerminalShell, (s, v) => s with { TerminalShell = v },
        () => Passenger.Terminal.TerminalSession.DefaultShell().App, new(D.TerminalPage, SettingsWords.TerminalShellLabel, SettingsWords.TerminalShellWords,
            SettingsWords.TerminalShellNote), ShellDescribedAsync, offered: () => Passenger.Terminal.InstalledShells.FindAsync());

    /// <summary>What a shell's line starts, said under its row as Godot's and Unity's rows say theirs: that its program is not
    /// there where it is not, else nothing; found off the window's thread, as a name is looked for on the PATH.</summary>
    private static Task<Words> ShellDescribedAsync(string? line) => BackgroundWork.Run(() =>
        line is not null && Run.CommandLine.Split(line) is [var program, ..] && (Path.IsPathRooted(program) ? !Programs.Runs(program) : Programs.Command(program) is null)
            ? SettingsWords.ShellNotThere(Words.Verbatim(program)) : Words.Verbatim(string.Empty));

    public static readonly FontSetting TerminalFontFamily = new(nameof(AppSettings.TerminalFontFamily), s => s.TerminalFontFamily, (s, v) => s with { TerminalFontFamily = v },
        SettingsWords.SameAsEditor, FontChoices.Code, new(D.TerminalPage, SettingsWords.TerminalFontFamilyLabel, SettingsWords.TerminalFontFamilyWords));

    public static readonly NumberSetting TerminalFontSize = new(s => s.TerminalFontSize, (s, v) => s with { TerminalFontSize = v },
        AppSettings.MinFontSize, AppSettings.MaxFontSize, 1, new(D.TerminalPage, SettingsWords.TerminalFontSizeLabel, SettingsWords.TerminalFontSizeWords));

    public static readonly ChoiceSetting<Passenger.Terminal.CursorShape> TerminalCursorStyle = new(s => s.TerminalCursorStyle, (s, v) => s with { TerminalCursorStyle = v },
        [(Passenger.Terminal.CursorShape.Block, SettingsWords.TerminalCursorStyleBlockChoice), (Passenger.Terminal.CursorShape.Bar, SettingsWords.TerminalCursorStyleBarChoice), (Passenger.Terminal.CursorShape.Underline, SettingsWords.TerminalCursorStyleUnderlineChoice)],
        new(D.TerminalPage, SettingsWords.TerminalCursorStyleLabel, SettingsWords.TerminalCursorStyleWords, SettingsWords.TerminalCursorStyleNote));

    public static readonly ToggleSetting TerminalCursorBlinking = new(s => s.TerminalCursorBlinking, (s, v) => s with { TerminalCursorBlinking = v },
        new(D.TerminalPage, SettingsWords.TerminalCursorBlinkingLabel, SettingsWords.TerminalCursorBlinkingWords, SettingsWords.TerminalCursorBlinkingNote));

    public static readonly ToggleSetting TerminalCopyOnSelection = new(s => s.TerminalCopyOnSelection, (s, v) => s with { TerminalCopyOnSelection = v },
        new(D.TerminalPage, SettingsWords.TerminalCopyOnSelectionLabel, SettingsWords.TerminalCopyOnSelectionWords));

    public static readonly ChoiceSetting<DiffPlace> OpenDiffsIn = new(s => s.OpenDiffsIn, (s, v) => s with { OpenDiffsIn = v },
        [(DiffPlace.Tab, SettingsWords.OpenDiffsInTabChoice), (DiffPlace.Window, SettingsWords.OpenDiffsInWindowChoice)],
        new(D.VersionControlPage, SettingsWords.OpenDiffsInLabel, SettingsWords.OpenDiffsInWords,
            SettingsWords.OpenDiffsInNote));

    public static readonly ChoiceSetting<DiffHighlighting> DiffHighlighting = new(s => s.DiffHighlighting, (s, v) => s with { DiffHighlighting = v },
        [.. Vcs.DiffView.HighlightingWays.Select(w => (w.Value, (Words)w.Name))],
        new(D.VersionControlPage, SettingsWords.DiffHighlightingLabel, SettingsWords.DiffHighlightingWords,
            SettingsWords.DiffHighlightingNote));

    public static readonly ToggleSetting DiffSoftWrap = new(s => s.DiffSoftWrap, (s, v) => s with { DiffSoftWrap = v },
        new(D.VersionControlPage, SettingsWords.DiffSoftWrapLabel, SettingsWords.DiffSoftWrapWords, SettingsWords.DiffSoftWrapNote));

    public static readonly ToggleSetting ShowChangedLines = new(s => s.ShowChangedLines, (s, v) => s with { ShowChangedLines = v },
        new(D.VersionControlPage, SettingsWords.ShowChangedLinesLabel, SettingsWords.ShowChangedLinesWords, SettingsWords.ShowChangedLinesNote));

    public static readonly ChoiceSetting<CheckoutChanges> ChangesAtCheckout = new(s => s.ChangesAtCheckout, (s, v) => s with { ChangesAtCheckout = v },
        [(CheckoutChanges.Ask, SettingsWords.ChangesAtCheckoutAskChoice), (CheckoutChanges.Bring, SettingsWords.ChangesAtCheckoutBringChoice), (CheckoutChanges.StashAndReturn, SettingsWords.ChangesAtCheckoutStashAndReturnChoice),
            (CheckoutChanges.Stash, SettingsWords.ChangesAtCheckoutStashChoice)],
        new(D.VersionControlPage, SettingsWords.ChangesAtCheckoutLabel,
            SettingsWords.ChangesAtCheckoutWords,
            SettingsWords.ChangesAtCheckoutNote));

    public static readonly ToggleSetting KeepLocalHistory = new(s => s.KeepLocalHistory, (s, v) => s with { KeepLocalHistory = v },
        new(D.VersionControlPage, SettingsWords.KeepLocalHistoryLabel, SettingsWords.KeepLocalHistoryWords,
            SettingsWords.KeepLocalHistoryNote(MainMenu.PlaceOf("File", MenuTitles.LocalHistory))));


    public static readonly ChoiceSetting<BuildResultsMode> ShowBuildResults = new(s => s.ShowBuildResults, (s, v) => s with { ShowBuildResults = v },
        Named<BuildResultsMode>(D.BuildResultsChoices),
        new(D.BuildPage, SettingsWords.ShowBuildResultsLabel,
            SettingsWords.ShowBuildResultsWords));

    public static readonly ToggleSetting AnalyzeForAot = new(s => s.AnalyzeForAot, (s, v) => s with { AnalyzeForAot = v },
        new(D.BuildPage, SettingsWords.AnalyzeForAotLabel, SettingsWords.AnalyzeForAotWords, SettingsWords.AnalyzeForAotNote));

    public static readonly ToggleSetting AskBeforeRerun = new(s => s.AskBeforeRerun, (s, v) => s with { AskBeforeRerun = v },
        new(D.RunPage, SettingsWords.AskBeforeRerunLabel,
            SettingsWords.AskBeforeRerunWords,
            SettingsWords.AskBeforeRerunNote));

    public static readonly ToggleSetting ProfileAsyncOperations = new(s => s.ProfileAsyncOperations, (s, v) => s with { ProfileAsyncOperations = v },
        new(D.RunPage, SettingsWords.ProfileAsyncOperationsLabel,
            SettingsWords.ProfileAsyncOperationsWords,
            SettingsWords.ProfileAsyncOperationsNote));

    public static readonly ProgramSetting Browser = new(s => s.Browser, (s, v) => s with { Browser = v },
        () => Run.PageBrowsers.SystemDefault,
        new(D.RunPage, SettingsWords.BrowserLabel, SettingsWords.BrowserWords,
            SettingsWords.BrowserNote));

    public static readonly NumberSetting ConsoleBufferKb = new(s => s.ConsoleBufferKb, (s, v) => s with { ConsoleBufferKb = (int)v }, 16, 102_400, 64,
        new(D.RunPage, SettingsWords.ConsoleBufferKbLabel, SettingsWords.ConsoleBufferKbWords), SettingsWords.UnitKilobytes);

    public static readonly NumberSetting ConsoleFontSize = new(s => s.ConsoleSize(), (s, v) => s with { ConsoleFontSize = v },
        AppSettings.MinFontSize, AppSettings.MaxFontSize, 1, new(D.RunPage, SettingsWords.ConsoleFontSizeLabel,
            SettingsWords.ConsoleFontSizeWords,
            SettingsWords.ConsoleFontSizeNote),
        given: s => s.ConsoleFontSize is not null, same: (SettingsWords.SameAsEditor, s => s with { ConsoleFontSize = null }));

    public static readonly ChoiceSetting<DebuggerStop> WhenDebuggerStops = new(s => s.WhenDebuggerStops, (s, v) => s with { WhenDebuggerStops = v },
        [(DebuggerStop.ComeForward, SettingsWords.WhenDebuggerStopsComeForwardChoice), (DebuggerStop.AskForAttention, SettingsWords.WhenDebuggerStopsAskForAttentionChoice), (DebuggerStop.Nothing, SettingsWords.WhenDebuggerStopsNothingChoice)],
        new(D.DebuggerPage, SettingsWords.WhenDebuggerStopsLabel, SettingsWords.WhenDebuggerStopsWords,
            SettingsWords.WhenDebuggerStopsNote(OperatingSystem.IsMacOS() ? "mac" : "other")));

    public static readonly ToggleSetting JustMyCode = new(s => s.JustMyCode, (s, v) => s with { JustMyCode = v },
        new(D.DebuggerPage, SettingsWords.JustMyCodeLabel,
            SettingsWords.JustMyCodeWords,
            SettingsWords.JustMyCodeNote));

    public static readonly ToggleSetting RecordCalls = new(s => s.RecordCalls, (s, v) => s with { RecordCalls = v },
        new(D.DebuggerPage, SettingsWords.RecordCallsLabel,
            SettingsWords.RecordCallsWords,
            SettingsWords.RecordCallsNote));

    public static readonly NumberSetting RecordedCallsASecond = new(s => s.RecordedCallsASecond, (s, v) => s with { RecordedCallsASecond = (int)v }, 0, 1_000_000, 1_000,
        new(D.DebuggerPage, SettingsWords.RecordedCallsASecondLabel, SettingsWords.RecordedCallsASecondWords, SettingsWords.RecordedCallsASecondNote)
        {
            When = new(s => s.RecordCalls, SettingsWords.RecordCallsOff),
        }, SettingsWords.UnitASecond);

    public static readonly ToggleSetting SymbolServers = new(s => s.SymbolServers, (s, v) => s with { SymbolServers = v },
        new(D.DebuggerPage, SettingsWords.SymbolServersLabel,
            SettingsWords.SymbolServersWords,
            SettingsWords.SymbolServersNote));

    public static readonly LinesSetting SymbolServerAddresses = new(s => s.SymbolServerAddresses, (s, v) => s with { SymbolServerAddresses = v },
        ';', 64, new(D.DebuggerPage, SettingsWords.SymbolServerAddressesLabel, SettingsWords.SymbolServerAddressesWords)
        {
            When = new(s => s.SymbolServers, SettingsWords.SymbolServersOff),
        }, refused: UnreachedSymbolServer);

    /// <summary>Why a symbol server listed will not do: one that is neither HTTPS nor http on this machine.</summary>
    private static Words? UnreachedSymbolServer(AppSettings s) =>
        s.SymbolServerAddresses.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(a => SymbolKey.Server(a) is null) is { } insecure
            ? SettingsWords.SymbolServerNotHttps(Words.Code(insecure)) : null;

    public static readonly ToggleSetting ShowElapsedAtStops = new(s => s.ShowElapsedAtStops, (s, v) => s with { ShowElapsedAtStops = v },
        new(D.DebuggerPage, SettingsWords.ShowElapsedAtStopsLabel,
            SettingsWords.ShowElapsedAtStopsWords,
            SettingsWords.ShowElapsedAtStopsNote));

    public static readonly ToggleSetting GreyCodeAhead = new(s => s.GreyCodeAhead, (s, v) => s with { GreyCodeAhead = v },
        new(D.DebuggerPage, SettingsWords.GreyCodeAheadLabel,
            SettingsWords.GreyCodeAheadWords,
            SettingsWords.GreyCodeAheadNote));

    public static readonly ToggleSetting HotReloadWhileDebugging = new(s => s.HotReloadWhileDebugging, (s, v) => s with { HotReloadWhileDebugging = v },
        new(D.HotReloadPage, SettingsWords.HotReloadWhileDebuggingLabel, SettingsWords.HotReloadWhileDebuggingWords));

    public static readonly ToggleSetting HotReload = new(s => s.HotReload, (s, v) => s with { HotReload = v },
        new(D.HotReloadPage, SettingsWords.HotReloadLabel, SettingsWords.HotReloadWords));

    public static readonly ToggleSetting HotReloadOnSave = new(s => s.HotReloadOnSave, (s, v) => s with { HotReloadOnSave = v },
        new(D.HotReloadPage, SettingsWords.HotReloadOnSaveLabel, SettingsWords.HotReloadOnSaveWords, SettingsWords.HotReloadOnSaveNote));

    public static readonly ToggleSetting RestartOnRudeEdit = new(s => s.RestartOnRudeEdit, (s, v) => s with { RestartOnRudeEdit = v },
        new(D.HotReloadPage, SettingsWords.RestartOnRudeEditLabel, SettingsWords.RestartOnRudeEditWords));

    /// <summary>Whether a repository's tests run continuously (<see cref="Testing.ContinuousTests"/>): off until the person says,
    /// asked over the results of the first tests they run in it.</summary>
    public static readonly FirstTimeQuestion ContinuousTesting = new("continuousTesting", QuestionScope.Repository,
        SettingsWords.ContinuousTestingAsked, SettingsWords.ContinuousTestingYes, SettingsWords.NotNow)
    {
        Default = false,
        Row = new(D.TestsPage, SettingsWords.ContinuousTestingLabel, SettingsWords.ContinuousTestingWords,
            SettingsWords.ContinuousTestingNote),
    };

    public static readonly ChoiceSetting<Containers.EngineCli> ContainerEngine = new(s => s.ContainerEngine, (s, v) => s with { ContainerEngine = v },
        [(Containers.EngineCli.Automatic, SettingsWords.ContainerEngineAutomaticChoice), (Containers.EngineCli.Docker, SettingsWords.ContainerEngineDockerChoice),
            (Containers.EngineCli.Wslc, SettingsWords.ContainerEngineWslcChoice)],
        new(D.DockerPage, SettingsWords.ContainerEngineLabel, SettingsWords.ContainerEngineWords,
            SettingsWords.ContainerEngineNote));

    public static readonly ToggleSetting DockerHubTags = new(s => s.DockerHubTags, (s, v) => s with { DockerHubTags = v },
        new(D.DockerPage, SettingsWords.DockerHubTagsLabel,
            SettingsWords.DockerHubTagsWords,
            SettingsWords.DockerHubTagsNote));

    public static readonly ToggleSetting BuildKitChecks = new(s => s.BuildKitChecks, (s, v) => s with { BuildKitChecks = v },
        new(D.DockerPage, SettingsWords.BuildKitChecksLabel,
            SettingsWords.BuildKitChecksWords,
            SettingsWords.BuildKitChecksNote));

    public static readonly ProgramSetting GodotExecutable = new(s => s.GodotExecutable, (s, v) => s with { GodotExecutable = v },
        () => Run.GodotLaunch.Found(null) is { Exists: true } found ? Words.Verbatim(found.Executable) : SettingsWords.NotFound,
        new(D.GodotPage, SettingsWords.GodotExecutableLabel, SettingsWords.GodotExecutableWords,
            SettingsWords.GodotExecutableNote(Core.GodotExecutables.Variable, Core.GodotExecutables.Variable4)),
        Run.GodotLaunch.DescribedAsync);

    public static readonly ToggleSetting GodotLiveValues = new(s => s.GodotLiveValues, (s, v) => s with { GodotLiveValues = v },
        new(D.GodotPage, SettingsWords.GodotLiveValuesLabel, SettingsWords.GodotLiveValuesWords,
            SettingsWords.GodotLiveValuesNote));

    public static readonly ToggleSetting GodotTestsWindowed = new(s => s.GodotTestsWindowed, (s, v) => s with { GodotTestsWindowed = v },
        new(D.GodotPage, SettingsWords.GodotTestsWindowedLabel, SettingsWords.GodotTestsWindowedWords,
            SettingsWords.GodotTestsWindowedNote));

    public static readonly ToggleSetting GodotDebugPlays = new(s => s.GodotDebugPlays, (s, v) => s with { GodotDebugPlays = v },
        new(D.GodotPage, SettingsWords.GodotDebugPlaysLabel, SettingsWords.GodotDebugPlaysWords,
            SettingsWords.GodotDebugPlaysNote));

    public static readonly ToggleSetting GodotSelectionFollows = new(s => s.GodotSelectionFollows, (s, v) => s with { GodotSelectionFollows = v },
        new(D.GodotPage, SettingsWords.GodotSelectionFollowsLabel, SettingsWords.GodotSelectionFollowsWords,
            SettingsWords.GodotSelectionFollowsNote));

    public static readonly ProgramSetting UnityEditor = new(s => s.UnityEditor, (s, v) => s with { UnityEditor = v },
        () => Unity.UnityEditorChoice.Found(null) is { } found ? Words.Verbatim(found.Executable) : SettingsWords.NotFound,
        new(D.UnityPage, SettingsWords.UnityEditorLabel, SettingsWords.UnityEditorWords, SettingsWords.UnityEditorNote(SupportedVersions.Unity.Least)),
        Unity.UnityEditorChoice.DescribedAsync);

    public static readonly ChoiceSetting<RuntimeChoice> WebRuntime = new(s => s.WebRuntime, (s, v) => s with { WebRuntime = v },
        [(RuntimeChoice.FromLockfile, SettingsWords.WebRuntimeFromLockfileChoice), (RuntimeChoice.Node, SettingsWords.WebRuntimeNodeChoice), (RuntimeChoice.Bun, SettingsWords.WebRuntimeBunChoice), (RuntimeChoice.Deno, SettingsWords.WebRuntimeDenoChoice)],
        new(D.WebPage, SettingsWords.WebRuntimeLabel, SettingsWords.WebRuntimeWords,
            SettingsWords.WebRuntimeNote));

    public static readonly ToggleSetting DownloadJsonSchemas = new(s => s.DownloadJsonSchemas, (s, v) => s with { DownloadJsonSchemas = v },
        new(D.WebPage, SettingsWords.DownloadJsonSchemasLabel,
            SettingsWords.DownloadJsonSchemasWords,
            SettingsWords.DownloadJsonSchemasNote));

    public static readonly ToggleSetting DownloadStylesheets = new(s => s.DownloadStylesheets, (s, v) => s with { DownloadStylesheets = v },
        new(D.WebPage, SettingsWords.DownloadStylesheetsLabel,
            SettingsWords.DownloadStylesheetsWords,
            SettingsWords.DownloadStylesheetsNote));

    public static readonly ChoiceSetting<ToolConfiguration> Eslint = new(s => s.Eslint, (s, v) => s with { Eslint = v });

    public static readonly ToggleSetting EslintFixOnSave = new(s => s.EslintFixOnSave, (s, v) => s with { EslintFixOnSave = v },
        new(D.EslintPage, SettingsWords.EslintFixOnSaveLabel, SettingsWords.EslintFixOnSaveWords(SettingsWords.EslintWords),
            SettingsWords.EslintFixOnSaveNote(Saves, SavesAll)));

    public static readonly ChoiceSetting<ToolConfiguration> Prettier = new(s => s.Prettier, (s, v) => s with { Prettier = v });

    public static readonly ToggleSetting PrettierOnReformat = new(s => s.PrettierOnReformat, (s, v) => s with { PrettierOnReformat = v },
        new(D.PrettierPage, SettingsWords.PrettierOnReformatLabel, SettingsWords.PrettierOnReformatWords(SettingsWords.PrettierWords)));

    public static readonly ToggleSetting PrettierOnSave = new(s => s.PrettierOnSave, (s, v) => s with { PrettierOnSave = v },
        new(D.PrettierPage, SettingsWords.PrettierOnSaveLabel, SettingsWords.PrettierOnSaveWords(SettingsWords.PrettierWords),
            SettingsWords.PrettierOnSaveNote(Saves, SavesAll)));

    public static readonly ToggleSetting OfferAgents = new(s => s.OfferAgents, (s, v) => s with { OfferAgents = v },
        new(D.AgentsPage, SettingsWords.OfferAgentsLabel, SettingsWords.McpWords,
            SettingsWords.OfferAgentsNote));

    public static readonly ToggleSetting McpServer = new(s => s.McpServer, (s, v) => s with { McpServer = v },
        new(D.AgentsPage, SettingsWords.McpServerLabel, SettingsWords.McpWords,
            SettingsWords.McpServerNote));

    public static readonly NumberSetting ChordWaitSeconds = new(s => s.ChordWaitSeconds, (s, v) => s with { ChordWaitSeconds = v }, 1, 60, 1,
        new(D.KeymapPage, SettingsWords.ChordWaitSecondsLabel, SettingsWords.ChordWaitSecondsWords,
            SettingsWords.ChordWaitSecondsNote),
        SettingsWords.UnitSeconds);

    public static readonly ChoiceSetting<Passenger.Editor.KeymapPreset> Keymap = new(s => s.Keymap, (s, v) => s with { Keymap = v });

    /// <summary>Whether a save reformats C# files, asked as the person first reformats a whole one in a repository by hand.</summary>
    public static readonly FirstTimeQuestion SaveFormatting = new("saveFormatting", QuestionScope.Repository,
        SettingsWords.SaveFormattingAsked, SettingsWords.SaveFormattingYes, SettingsWords.NotNow)
    {
        Setting = ReformatOnSave,
    };

    /// <summary>Whether Run runs with Hot Reload, asked as the person first saves, in a repository, C# that a program running
    /// without it runs.</summary>
    public static readonly FirstTimeQuestion RunWithHotReload = new("hotReload", QuestionScope.Repository,
        SettingsWords.RunWithHotReloadAsked,
        SettingsWords.RunWithHotReloadYes, SettingsWords.NotNow)
    {
        Setting = HotReload,
    };

    /// <summary>Whether Passenger is Godot's script editor, asked once as the first Godot project opens, its words naming the
    /// Godot found and the settings file it writes, which Write Settings writes (as Make Passenger Godot's Script Editor…
    /// does later).</summary>
    public static readonly FirstTimeQuestion GodotScriptEditor = new("godotScriptEditor", QuestionScope.State,
        SettingsWords.GodotScriptEditorAsked, SettingsWords.GodotScriptEditorYes, SettingsWords.NotNow) { Later = AppActions.GodotScriptEditor };

    /// <summary>Every first-time question.</summary>
    public static IReadOnlyList<FirstTimeQuestion> Questions { get; } = [ContinuousTesting, SaveFormatting, RunWithHotReload, GodotScriptEditor];

    /// <summary>The keys XAML's layout is said over by: the XML formatter's (<c>xml_</c>, read under <c>resharper_xml_</c>
    /// too), and any <paramref name="more"/> after it.</summary>
    private static EditorConfigOver Xml(string key, params string[] more) => new(["xml_" + key, .. more], Language.Xaml) { Aliases = ["resharper_xml_" + key] };

    /// <summary>A key a script's layout is said over by.</summary>
    private static EditorConfigOver GDScript(string key) => new([key], Language.GDScript);

    /// <summary>An enum's values with the names Settings gives them, in the enum's order.</summary>
    private static (T Value, Words Name)[] Named<T>(Words[] names) where T : struct, Enum => [.. Enum.GetValues<T>().Zip(names)];
}
