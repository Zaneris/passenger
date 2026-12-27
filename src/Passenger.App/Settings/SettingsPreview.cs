namespace Passenger.App.Settings;

/// <summary>What an open Settings dialog changes of the look, shown before Apply over the settings in force (<see
/// cref="SettingsStore.Effective"/>): only the looks it changed since it last applied, so another window's change
/// meanwhile shows beside it, and a font or a language Settings refuses shown as the last one it took. Behaviour waits for
/// Apply. Disposed as the dialog closes, the settings in force show again.</summary>
public sealed class SettingsPreview : IDisposable
{
    private readonly SettingsStore store;
    private AppSettings from;
    private AppSettings to;
    private bool disposed;

    internal SettingsPreview(SettingsStore store)
    {
        this.store = store;
        from = to = store.Value;
    }

    /// <summary>Shows what the dialog's options change of the look from the settings it last applied.</summary>
    public void Update(AppSettings applied, AppSettings working)
    {
        if (disposed)
        {
            return;
        }
        AppSettings shown = working.Clamped();
        if (Declared.EditorFontFamily.Refused(applied, working) is not null)
        {
            shown = shown with { EditorFontFamily = to.EditorFontFamily };
        }
        if (Declared.WindowFontFamily.Refused(applied, working) is not null)
        {
            shown = shown with { WindowFontFamily = to.WindowFontFamily };
        }
        if (Declared.TerminalFontFamily.Refused(applied, working) is not null)
        {
            shown = shown with { TerminalFontFamily = to.TerminalFontFamily };
        }
        if (Declared.DisplayLanguage.Refused(applied, working) is not null)
        {
            shown = shown with { DisplayLanguage = to.DisplayLanguage };
        }
        from = applied;
        to = shown;
        store.RefreshPreview();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        store.EndPreview(this);
    }

    /// <summary>The settings in force with the looks this dialog changed put over them: the window's, the code's and what
    /// is drawn over it, the lines changed files say, the terminal's font and cursor, and the consoles' size.</summary>
    internal AppSettings Over(AppSettings saved) => saved with
    {
        Theme = Shown(from.Theme, to.Theme, saved.Theme),
        Look = Shown(from.Look, to.Look, saved.Look),
        WindowFontFamily = Shown(from.WindowFontFamily, to.WindowFontFamily, saved.WindowFontFamily),
        DisplayLanguage = Shown(from.DisplayLanguage, to.DisplayLanguage, saved.DisplayLanguage),
        DisplayScale = Shown(from.DisplayScale, to.DisplayScale, saved.DisplayScale),
        EditorTabs = Shown(from.EditorTabs, to.EditorTabs, saved.EditorTabs),
        ToolWindowLook = Shown(from.ToolWindowLook, to.ToolWindowLook, saved.ToolWindowLook),
        WideLayout = Shown(from.WideLayout, to.WideLayout, saved.WideLayout),
        Toolbar = Shown(from.Toolbar, to.Toolbar, saved.Toolbar),
        MainMenuLook = Shown(from.MainMenuLook, to.MainMenuLook, saved.MainMenuLook),
        MergeMainMenuWithWindowTitle = Shown(from.MergeMainMenuWithWindowTitle, to.MergeMainMenuWithWindowTitle, saved.MergeMainMenuWithWindowTitle),
        ColourScheme = Shown(from.ColourScheme, to.ColourScheme, saved.ColourScheme),
        FollowSystemContrast = Shown(from.FollowSystemContrast, to.FollowSystemContrast, saved.FollowSystemContrast),
        StatePalette = Shown(from.StatePalette, to.StatePalette, saved.StatePalette),
        PlainFolderIcons = Shown(from.PlainFolderIcons, to.PlainFolderIcons, saved.PlainFolderIcons),
        FilledFolderIcons = Shown(from.FilledFolderIcons, to.FilledFolderIcons, saved.FilledFolderIcons),
        EditorFontFamily = Shown(from.EditorFontFamily, to.EditorFontFamily, saved.EditorFontFamily),
        EditorFontSize = Shown(from.EditorFontSize, to.EditorFontSize, saved.EditorFontSize),
        MarkdownFontSize = Shown(from.MarkdownFontSize, to.MarkdownFontSize, saved.MarkdownFontSize),
        EditorLineSpacing = Shown(from.EditorLineSpacing, to.EditorLineSpacing, saved.EditorLineSpacing),
        ShowChangedLines = Shown(from.ShowChangedLines, to.ShowChangedLines, saved.ShowChangedLines),
        CaretWidth = Shown(from.CaretWidth, to.CaretWidth, saved.CaretWidth),
        WheelLines = Shown(from.WheelLines, to.WheelLines, saved.WheelLines),
        Ligatures = Shown(from.Ligatures, to.Ligatures, saved.Ligatures),
        LineNumbers = Shown(from.LineNumbers, to.LineNumbers, saved.LineNumbers),
        ShowNavigationBar = Shown(from.ShowNavigationBar, to.ShowNavigationBar, saved.ShowNavigationBar),
        RainbowBraces = Shown(from.RainbowBraces, to.RainbowBraces, saved.RainbowBraces),
        ParameterHints = Shown(from.ParameterHints, to.ParameterHints, saved.ParameterHints),
        TypeHints = Shown(from.TypeHints, to.TypeHints, saved.TypeHints),
        InterceptorHints = Shown(from.InterceptorHints, to.InterceptorHints, saved.InterceptorHints),
        Signposts = Shown(from.Signposts, to.Signposts, saved.Signposts),
        SignpostUsages = Shown(from.SignpostUsages, to.SignpostUsages, saved.SignpostUsages),
        SignpostInheriting = Shown(from.SignpostInheriting, to.SignpostInheriting, saved.SignpostInheriting),
        SignpostAuthors = Shown(from.SignpostAuthors, to.SignpostAuthors, saved.SignpostAuthors),
        SignpostComplexity = Shown(from.SignpostComplexity, to.SignpostComplexity, saved.SignpostComplexity),
        SignpostComplexityMinimum = Shown(from.SignpostComplexityMinimum, to.SignpostComplexityMinimum, saved.SignpostComplexityMinimum),
        SignpostComplexityYellowFrom = Shown(from.SignpostComplexityYellowFrom, to.SignpostComplexityYellowFrom, saved.SignpostComplexityYellowFrom),
        SignpostComplexityRedFrom = Shown(from.SignpostComplexityRedFrom, to.SignpostComplexityRedFrom, saved.SignpostComplexityRedFrom),
        ShowElapsedAtStops = Shown(from.ShowElapsedAtStops, to.ShowElapsedAtStops, saved.ShowElapsedAtStops),
        GreyCodeAhead = Shown(from.GreyCodeAhead, to.GreyCodeAhead, saved.GreyCodeAhead),
        SoftWrap = Shown(from.SoftWrap, to.SoftWrap, saved.SoftWrap),
        SoftWrapFiles = Shown(from.SoftWrapFiles, to.SoftWrapFiles, saved.SoftWrapFiles),
        SoftWrapIndent = Shown(from.SoftWrapIndent, to.SoftWrapIndent, saved.SoftWrapIndent),
        StickyLines = Shown(from.StickyLines, to.StickyLines, saved.StickyLines),
        StickyLineCount = Shown(from.StickyLineCount, to.StickyLineCount, saved.StickyLineCount),
        IndentGuides = Shown(from.IndentGuides, to.IndentGuides, saved.IndentGuides),
        ShowRuler = Shown(from.ShowRuler, to.ShowRuler, saved.ShowRuler),
        RulerColumn = Shown(from.RulerColumn, to.RulerColumn, saved.RulerColumn),
        ShowWhitespaces = Shown(from.ShowWhitespaces, to.ShowWhitespaces, saved.ShowWhitespaces),
        ShowCodeMap = Shown(from.ShowCodeMap, to.ShowCodeMap, saved.ShowCodeMap),
        CodeMapWidth = Shown(from.CodeMapWidth, to.CodeMapWidth, saved.CodeMapWidth),
        TerminalFontSize = Shown(from.TerminalFontSize, to.TerminalFontSize, saved.TerminalFontSize),
        ConsoleFontSize = Shown(from.ConsoleFontSize, to.ConsoleFontSize, saved.ConsoleFontSize),
        TerminalFontFamily = Shown(from.TerminalFontFamily, to.TerminalFontFamily, saved.TerminalFontFamily),
        TerminalCursorStyle = Shown(from.TerminalCursorStyle, to.TerminalCursorStyle, saved.TerminalCursorStyle),
        TerminalCursorBlinking = Shown(from.TerminalCursorBlinking, to.TerminalCursorBlinking, saved.TerminalCursorBlinking),
    };

    private static T Shown<T>(T applied, T working, T saved) => EqualityComparer<T>.Default.Equals(applied, working) ? saved : working;
}
