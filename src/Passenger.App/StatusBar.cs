using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.App.Docking;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Where what the status bar says has more to see, and the way there: a click on the words goes, while they are
/// said. <see cref="Name"/> is what the click does, as the tooltip words it after "Click to".</summary>
public sealed record StatusPlace(Words Name, Action Go)
{
    /// <summary>A tool window, shown in its place.</summary>
    public static StatusPlace Window(DockHost dock, string id) => new(SharedWords.OpenWindow(dock[id].Title), () => dock.Show(id));

    /// <summary>Problems on one of its tabs, the first problem <paramref name="which"/> picks chosen.</summary>
    public static StatusPlace Problems(DockHost dock, ProblemsModel problems, ProblemsTab tab, Func<Problem, bool>? which = null) =>
        new(SharedWords.SeeInProblems(ProblemsModel.TitleOf(tab)), () =>
        {
            dock.Show(ToolWindowIds.Problems);
            problems.Reveal(tab, which);
        });

}

/// <summary>Says something in the window's status bar, with where a click on it shows more (none when null).</summary>
public delegate void StatusSay(Words said, StatusPlace? more = null);

/// <summary>The window's status bar: what the last action came to (an error's or a warning's marked with its icon until
/// something else is said, and a link to where it has more to see while it has a place, its whole text on hover), and
/// the file shown's place (its path while nothing is said), caret, line separator, encoding, indent, the context it is
/// analysed in where it has several, and language with the language server's state, each of the file's a widget a click
/// acts on. It says what it is told; what an operation came to is the operation's own answer, never
/// read back from here. What it is told is heard through the window's <see cref="Announcer"/>, what it shows of its own
/// accord (the file's path, Vim's command line, words put back) is not. A UI-thread object of the window.</summary>
public sealed class StatusBar
{
    private readonly Button message;
    private readonly TextBlock text;
    private readonly PathIcon icon;
    private readonly WorkingRing working;
    private readonly TextBlock vimMode;
    private readonly Button caretButton;
    private readonly TextBlock caret;
    private readonly Button indentButton;
    private readonly TextBlock indent;
    private readonly TextBlock language;
    private readonly Button lineSeparator;
    private readonly TextBlock lineEnding;
    private readonly Button encoding;
    private readonly TextBlock encodingText;
    private readonly Button framework;
    private readonly TextBlock frameworkText;
    private readonly Announcer announcer;

    /// <summary>What was said through <see cref="Say(Words, ProblemSeverity?, StatusPlace?, Urgency)"/>, with its mark and place;
    /// anything else said takes the icon and the place away.</summary>
    private (Words Said, StatusPlace? Place)? standing;

    /// <summary>The file and the folder's name the message line last followed (<see cref="ShowFile"/>); null before the first.</summary>
    private (OpenDocument? File, string? Named)? shownFile;

    public StatusBar(Button message, TextBlock text, PathIcon icon, WorkingRing working, TextBlock vimMode, Button caretButton, TextBlock caret, Button indentButton,
        TextBlock indent, TextBlock language, Button lineSeparator, TextBlock lineEnding, Button encoding, TextBlock encodingText, Button framework,
        TextBlock frameworkText, Announcer announcer)
    {
        this.announcer = announcer;
        this.message = message;
        this.text = text;
        this.icon = icon;
        this.working = working;
        this.vimMode = vimMode;
        ShownWords.Set(vimMode, ToolTip.TipProperty, WindowWords.VimModeTip(SettingsDialog.PlaceOf(SettingsDialog.TypingPage, SettingsWords.VimModeLabel)));
        this.caretButton = caretButton;
        this.caret = caret;
        this.indentButton = indentButton;
        this.indent = indent;
        this.language = language;
        this.lineSeparator = lineSeparator;
        this.lineEnding = lineEnding;
        this.encoding = encoding;
        this.encodingText = encodingText;
        this.framework = framework;
        this.frameworkText = frameworkText;
        Announcer.Live(text, Urgency.Polite);
        text.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBlock.TextProperty)
            {
                return;
            }
            if (text.Text != standing?.Said.Shown)
            {
                standing = null;
                icon.IsVisible = false;
            }
            Placed();
        };
        message.Click += (_, _) => Place?.Go();
    }

    /// <summary>What the status bar says now: told by whatever finished last, heard, and said again in the language a change
    /// puts in force; words it shows of its own accord (a folder's name, Vim's command line) verbatim.</summary>
    public Words? Text
    {
        get => text.Text is not { } shown ? null
            : ShownWords.Of(text, TextBlock.TextProperty) is { } said && said.Shown == shown ? said : Words.Verbatim(shown);
        set => Tell(value, Urgency.Polite);
    }

    /// <summary>What the status bar shows now, as the person reads it.</summary>
    public string? Shown => text.Text;

    /// <summary>Says something, heard the way <paramref name="urgency"/> says; the same words said again keep their mark and
    /// place, and verbatim words it shows already keep the words they were given, said again as the language changes.</summary>
    public void Tell(Words? said, Urgency urgency)
    {
        if (text.Text != said?.Shown || said is { IsVerbatim: false })
        {
            ShownWords.Set(text, TextBlock.TextProperty, said);
        }
        Heard(said, urgency);
    }

    /// <summary>Whether what it says is an error, a warning or neither, as its icon shows it.</summary>
    public ProblemSeverity? Severity => icon.IsVisible ? (ProblemSeverity?)icon.Tag : null;

    /// <summary>Where a click on what it says goes, while it says it; null when it goes nowhere.</summary>
    public StatusPlace? Place => standing?.Place;

    /// <summary>Says something, an error or a warning with its icon, and where a click on it shows more: heard at once for
    /// an error, else the way <paramref name="urgency"/> says; said again in the language a change puts in force.</summary>
    public void Say(Words said, ProblemSeverity? severity, StatusPlace? more = null, Urgency urgency = Urgency.Polite)
    {
        Show(said, severity, more);
        Heard(said, severity == ProblemSeverity.Error ? Urgency.Assertive : urgency);
    }

    /// <summary>What is said heard, the status bar's words marked as read so.</summary>
    private void Heard(Words? said, Urgency urgency)
    {
        Announcer.Live(text, urgency);
        announcer.Tell(said, urgency);
    }

    /// <summary>Shows something said, unheard: words put back, or a stage heard only where it is not a tick.</summary>
    private void Show(Words said, ProblemSeverity? severity, StatusPlace? more)
    {
        standing = (said, more);
        // Set whether or not these words were given last, as the same words said again show over others said since.
        ShownWords.Set(text, TextBlock.TextProperty, said);
        Placed();
        if (severity is not { } kind)
        {
            icon.IsVisible = false;
            return;
        }
        bool error = kind == ProblemSeverity.Error;
        icon.Bind(PathIcon.DataProperty, icon.GetResourceObservable(error ? IconKeys.Error : IconKeys.Problems));
        icon.Bind(PathIcon.ForegroundProperty, icon.GetResourceObservable(error ? TokenKeys.StatusBar_Error : TokenKeys.StatusBar_Warning));
        icon.Tag = kind;
        icon.IsVisible = true;
    }

    /// <summary>What it says now, with its mark and place, for what covers it a while and puts it back (a chord's prompt).</summary>
    public (Words? Text, ProblemSeverity? Severity, StatusPlace? Place) Said => (Text, Severity, Place);

    /// <summary>Puts back what <see cref="Said"/> gave.</summary>
    public void SayAgain((Words? Text, ProblemSeverity? Severity, StatusPlace? Place) said)
    {
        if (said.Text is not { } words)
        {
            ShownWords.Set(text, TextBlock.TextProperty, null);
            return;
        }
        Show(words, said.Severity, said.Place);
    }

    /// <summary>Where what it says ends, as a caret's rectangle in <paramref name="over"/>'s coordinates: where an input
    /// method's window opens for Vim mode's command line shown there; null while it is out of sight or in another window.</summary>
    public Avalonia.Rect? EndIn(Avalonia.Visual over)
    {
        if (!text.IsEffectivelyVisible)
        {
            return null;
        }
        double end = Math.Min(text.TextLayout.WidthIncludingTrailingWhitespace, text.Bounds.Width);
        return Avalonia.VisualExtensions.TranslatePoint(text, new Avalonia.Point(end, 0), over) is { } at ? new Avalonia.Rect(at, new Avalonia.Size(1, text.Bounds.Height)) : null;
    }

    /// <summary>The words a link while they have a place (the hand, the link's look under the pointer, a key's reach), and
    /// their whole on hover, which a narrow bar cuts.</summary>
    private void Placed()
    {
        StatusPlace? place = Place;
        message.Classes.Set(StyleClasses.Place, place is not null);
        string? said = text.Text;
        // A button to a screen reader only while a press on it goes somewhere, named by the words, which are met either way.
        AutomationProperties.SetAccessibilityView(message, place is null ? AccessibilityView.Raw : AccessibilityView.Default);
        AutomationProperties.SetName(message, said);
        message[ShownWords.TipProperty] = string.IsNullOrEmpty(said) ? null : place is null ? Words.Verbatim(said) : WindowWords.ClickTo(Words.Verbatim(said), place.Name);
    }

    /// <summary>An action's work begun, at a new stage, or ended: its stage said beside the turning ring while it is under
    /// way, the ring there while any work is. An ended work's stage still standing gives way to the stage of the work still
    /// under way, else to what it told it came to (unheard, as the window heard that as it was told), else to nothing; words
    /// said since it began stand.</summary>
    public void ShowWork(WorkChange change, Working? latest)
    {
        working.IsVisible = latest is not null;
        if (!change.Ended)
        {
            Show(change.Work.Stage, null, null);
            Announcer.Live(text, Urgency.Polite);
            announcer.TellStage(change.Work.Stage);
        }
        else if (standing is { } stood && ReferenceEquals(stood.Said, change.Work.Stage))
        {
            if ((latest?.Stage ?? change.Work.Told) is { } next)
            {
                Show(next, null, null);
            }
            else
            {
                standing = null;
                ShownWords.Set(text, TextBlock.TextProperty, null);
            }
        }
    }

    /// <summary>Whether what it says now is the stage a work under way said last.</summary>
    public bool Says(Working work) => standing is { } stood && ReferenceEquals(stood.Said, work.Stage);

    /// <summary>The file shown, or none: with none the message line names the open folder as the window names it
    /// (<paramref name="named"/>, its solution's name), or says there is no solution; with one, its path names it, so the
    /// message line is left for messages. Only another file or name shown changes the message line: the same one shown again
    /// leaves what was said.</summary>
    public void ShowFile(OpenDocument? active, string? named, CodeEditor editor, Words languageLabel)
    {
        if (shownFile != (active, named))
        {
            shownFile = (active, named);
            ShownWords.Set(text, TextBlock.TextProperty, active is not null ? Words.Verbatim(string.Empty) : named is null ? WindowWords.NoSolution : Words.Verbatim(named));
        }
        ShowStorage(active);
        OpenDocument? textual = Textual(active);
        indentButton.IsVisible = textual is not null;
        indent[ShownWords.TextProperty] = textual?.Indentation.Shown;
        indentButton[ShownWords.TipProperty] = textual?.Indentation.Tip(textual.Language.Name);
        ShowContext(textual);
        ShowLanguage(languageLabel);
        ShowCaret(textual is null ? null : editor);
    }

    /// <summary>The file shown while it is text: a workbook's or an asset preview's tab holds none, so it has no breaks,
    /// encoding, indent or caret.</summary>
    private static OpenDocument? Textual(OpenDocument? active) => active is { HoldsText: true } ? active : null;

    /// <summary>The file's line separator and encoding, which a click there offers others of.</summary>
    public void ShowStorage(OpenDocument? shown)
    {
        OpenDocument? active = Textual(shown);
        lineSeparator.IsVisible = active is not null;
        encoding.IsVisible = active is not null;
        lineEnding.Text = active?.Separator.ToString() ?? string.Empty;
        encodingText.Text = active?.EncodingName ?? string.Empty;
        lineSeparator[ShownWords.TipProperty] = active?.SeparatorTip;
        encoding[ShownWords.TipProperty] = active?.EncodingTip;
    }

    /// <summary>The context a file in several of the server's projects is analysed in, which a click offers the others of:
    /// the target framework alone (Roslyn names a multi-targeted project's "Lib (net10.0)") when they are one project's,
    /// else the project's name too; nothing for a file in one.</summary>
    private void ShowContext(OpenDocument? textual)
    {
        if (textual is not { ProjectContexts.Count: > 1, ProjectContext: { } chosen })
        {
            framework.IsVisible = false;
            frameworkText.Text = string.Empty;
            framework[ShownWords.TipProperty] = null;
            return;
        }
        string shown = textual.ProjectContexts.Select(ProjectContext.ProjectOf).Distinct(StringComparer.Ordinal).Count() == 1
            && ProjectContext.FrameworkOf(chosen) is { } only ? only : chosen;
        framework.IsVisible = true;
        frameworkText.Text = shown;
        // Named as the action it runs, with its keys while the keymap gives it any, what it is analysed as under them.
        ActionTips.Set(framework, AppActions.TargetFramework, ActionTitles.TargetFramework, WindowWords.AnalysedAs(textual.Name, chosen));
        framework[ShownWords.NameProperty] = WindowWords.TargetFrameworkNamed(shown);
    }

    /// <summary>The context the file shown is analysed in, as its widget says it; null while it shows none.</summary>
    public string? Context => framework.IsVisible ? frameworkText.Text : null;

    /// <summary>The file's language, with the language server's state or work beside it as the window words it.</summary>
    public void ShowLanguage(Words label) => ShownWords.SetText(language, label);

    /// <summary>The caret's line and column, the carets there are, or what is selected, with Vim's mode before it while Vim
    /// mode is on; nothing with no file shown.</summary>
    public void ShowCaret(CodeEditor? editor)
    {
        ShowVimMode(editor);
        caretButton.IsVisible = editor is not null;
        if (editor is null)
        {
            ShownWords.Set(caret, TextBlock.TextProperty, Words.Verbatim(string.Empty));
            shownCaret = default;
            return;
        }
        // Vim's visual mode shows its cursor's place and all it selects, a block's rows as one.
        TextPosition? cursor = editor.VimCursorPosition;
        TextPosition at = cursor ?? editor.CaretPosition;
        int carets = cursor is null ? editor.Selections.Count : 1;
        int selected = cursor is not null ? editor.Selections.Items.Sum(s => s.Length) : carets > 1 ? 0 : editor.Selections.Primary.Length;
        if (shownCaret == (at, carets, selected) && caret.Text is { Length: > 0 })
        {
            return;
        }
        shownCaret = (at, carets, selected);
        string line = (at.Line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string column = (at.Column + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        ShownWords.Set(caret, TextBlock.TextProperty, carets > 1 ? WindowWords.Carets(carets) : selected > 0 ? WindowWords.CaretSelected(line, column, selected) : Words.Verbatim($"{line}:{column}"));
    }

    /// <summary>Vim's mode in the editor shown, with the keys of a command typed so far ("NORMAL 2d"); nothing with Vim mode
    /// off. Worded again only when either changes.</summary>
    private void ShowVimMode(CodeEditor? editor)
    {
        ShowCommandLine(editor);
        (VimMode? Mode, string Pending) now = (editor?.VimModeShown, editor?.VimPending ?? string.Empty);
        if (now == shownMode)
        {
            return;
        }
        shownMode = now;
        vimMode.IsVisible = now.Mode is not null;
        Words words = now.Mode switch
        {
            VimMode.Normal => WindowWords.VimNormal,
            VimMode.Insert => WindowWords.VimInsert,
            VimMode.Visual => WindowWords.VimVisual,
            VimMode.VisualLine => WindowWords.VimVisualLine,
            VimMode.VisualBlock => WindowWords.VimVisualBlock,
            VimMode.Replace => WindowWords.VimReplace,
            _ => Words.Verbatim(string.Empty),
        };
        ShownWords.Set(vimMode, TextBlock.TextProperty, now.Pending.Length > 0 ? WindowWords.VimModeTyping(words, Words.Verbatim(now.Pending)) : words);
    }

    /// <summary>Vim mode's command line in the editor shown in the place of what the status bar says, what it said put back
    /// once the line closes unless the command said something of its own. A line longer than the bar is cut at its start,
    /// so what is being typed stays in sight.</summary>
    public void ShowCommandLine(CodeEditor? editor)
    {
        string? line = editor?.VimCommandLine;
        if (line == shownLine)
        {
            return;
        }
        if (shownLine is null)
        {
            coveredBy = Said;
        }
        text.TextTrimming = line is null ? TextTrimming.CharacterEllipsis : TextTrimming.LeadingCharacterEllipsis;
        if (line is not null)
        {
            ShownWords.Set(text, TextBlock.TextProperty, Words.Verbatim(line));
            icon.IsVisible = false;
        }
        else if (text.Text == shownLine && coveredBy is { } covered)
        {
            SayAgain(covered);
        }
        shownLine = line;
    }

    /// <summary>The command line shown, and what the status bar said before it.</summary>
    private string? shownLine;

    private (Words? Text, ProblemSeverity? Severity, StatusPlace? Place)? coveredBy;

    /// <summary>The Vim mode and command the status bar words.</summary>
    private (VimMode? Mode, string Pending) shownMode = (null, string.Empty);

    /// <summary>What the caret's words say: a move that changes none of it words nothing again.</summary>
    private (TextPosition At, int Carets, int Selected) shownCaret;
}
