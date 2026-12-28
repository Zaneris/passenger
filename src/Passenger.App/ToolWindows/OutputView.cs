using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>A program's or a build's console: the code editor, read-only, its long lines wrapped, following its end while it
/// stands there (<see cref="Follows"/>), with the run toolbar down its left side (rerun, stop, clear) and Find over its text. Output comes
/// through its <see cref="Sink"/> from any thread; standard error is drawn in the error colour, a program's own colours and
/// styles as it set them (in the theme's terminal colours, as the terminal draws them), a build's error and warning lines
/// in their severities' colours, and what a person types goes to the program's <see cref="Input"/> a line at a time, in
/// the input colour. It keeps a cycle buffer of text, the oldest lines dropped past it. Its file locations, web addresses
/// and the folder a publish landed in are links (<see cref="Links"/>), a compiler's message and a stack frame naming its
/// file from the open folder. The IDE's own lines are in the person's language, an agent reading them in English
/// (<see cref="Say"/>, <see cref="ForAgents"/>).</summary>
public sealed class OutputView : DockPanel, IOwnKeys, Editors.IFindsText
{
    /// <summary>The cycle buffer a console keeps by default: 1024 KB of text.</summary>
    public const int DefaultLimitKb = 1024;

    /// <summary>The application's resource holding the consoles' text size in force (<see cref="Settings.AppSettings.ConsoleSize"/>).</summary>
    [IdentifierHome]
    public const string SizeKey = "Passenger.ConsoleFontSize";

    /// <summary>Puts a text size in force for every console's text.</summary>
    public static void UseSize(Application app, double size) => app.Resources[SizeKey] = size;

    /// <summary>The cycle buffer every console keeps, in force (<see cref="UseLimit"/>), and the consoles alive, each of which
    /// takes another as it is chosen: one made anywhere has it from the start.</summary>
    private static int limitInForce = DefaultLimitKb * 1024;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OutputView, object?> consoles = [];

    /// <summary>Puts a cycle buffer, in kilobytes of text, in force for every console.</summary>
    public static void UseLimit(int kilobytes)
    {
        UiThread.Check();
        limitInForce = kilobytes * 1024;
        foreach ((OutputView console, _) in consoles)
        {
            console.Limit = limitInForce;
        }
    }

    /// <summary>An editor showing a console's text (a program's output, a log, a test's details), each made alike: read-only,
    /// in the consoles' size in force, its long lines wrapped short of what is said after a line (a folded run of frames,
    /// how often an entry came again), which so shows whole at the line's end however narrow the console.</summary>
    public static CodeEditor ConsoleEditor(TextDocument document, IHighlighter colours)
    {
        CodeEditor editor = new()
        {
            Document = document,
            IsReadOnly = true,
            ReadOnlyWhy = Refusals.OutputReadOnly,
            LineCommentPrefix = null,
            LineNumbers = LineNumbering.Off,
            ShowErrorStripe = false,
            SoftWrap = true,
            WrapsShortOfFoldLabels = true,
            ScrollsPastEnd = false,
            Highlighter = colours,
        };
        ShownWords.SetName(editor, ToolWindowWords.ConsoleTab);
        editor.Bind(CodeEditor.FontSizeProperty, editor.GetResourceObservable(SizeKey, found => found is double size ? size : TypeRamp.Code), Avalonia.Data.BindingPriority.Style);
        return editor;
    }

    private readonly ConsoleRuns? runs;
    private readonly Button? rerun;
    private readonly Button? stop;
    private readonly Button hotReload;
    private readonly ConsoleColours colours = new();

    /// <summary>The editor, under what the console says while it is empty.</summary>
    private readonly Panel body = new();

    /// <summary>What the console says while it is empty and nothing runs in it, once given words (<see cref="OfferWhenEmpty"/>).</summary>
    private readonly EmptyState empty = new() { IsVisible = false };

    private int limit = limitInForce;
    private ConsoleInput? input;
    private bool running;
    private bool saysEmpty;

    /// <summary>Where the line being typed begins, at the end when none is: output goes in before it.</summary>
    private int typedFrom;

    /// <summary>The console's own edits under way, which are never a Clear.</summary>
    private bool editing;

    /// <summary>The place the console was put at (<see cref="StandAtFirstError"/>), which it stands at though its end shows too,
    /// until it is emptied or scrolled past it to its end.</summary>
    private Anchor? standing;

    /// <summary>The console's own scrolling under way, which says nothing of where the person wants it.</summary>
    private bool moving;

    /// <summary>Whether text was selected as the selection last changed.</summary>
    private bool selecting;

    /// <summary>Its editor, made the first time the console is shown or asked for (<see cref="Editor"/>): a console a run
    /// writes to while its window is hidden keeps its text and colours alone until then, as a window's start makes none.</summary>
    private CodeEditor? editor;

    /// <param name="toolbar">Whether it has the run toolbar: none for a dialog's console, which its own buttons run.</param>
    /// <param name="runs">The window's actions that toolbar's Rerun and Stop ask for (<see cref="ActionRequested"/>): none
    /// in a window whose own toolbar has them for its program (the Debug window's), so one program's are never two of each.</param>
    public OutputView(bool toolbar = true, ConsoleRuns? runs = null)
    {
        consoles.Add(this, null);
        Document = new TextDocument();
        Document.HoldToThread();
        Sink = new ConsoleSink(Flush, limit);
        colours.Links = Links;
        this.runs = runs;
        rerun = runs?.Rerun is { } again ? ToolButtons.Of(again, IconKeys.Rerun, runs.RerunTitle!, Ask) : null;
        stop = runs is null ? null : ToolButtons.Of(runs.Stop, IconKeys.Stop, runs.StopTitle, Ask);
        hotReload = ToolButtons.Waits(ToolButtons.Coloured(AppActions.ApplyHotReloadChanges, IconKeys.HotReload, TokenKeys.HotReload, ActionTitles.ApplyHotReloadChanges, Ask));
        hotReload.IsVisible = false;
        Button clear = ToolButtons.Of(AppActions.ClearConsole, IconKeys.Clear, ActionTitles.ClearConsole, _ => ClearByPerson());
        foldFilter = ToolButtons.Toggle(IconKeys.Problems, ToolWindowWords.GodotErrorsOnly);
        foldFilter.IsVisible = false;
        foldFilter.Click += (_, _) => ShowFiltered(foldFilter.IsChecked == true);
        FollowStop();
        empty.ActionRequested += (_, action) => Ask(action);
        Border tools = ToolBars.Side([.. ((Control?[])[rerun, stop]).OfType<Control>(), hotReload, clear, foldFilter, ToolBars.Gap(), Overlays]);
        if (toolbar)
        {
            Children.Add(tools);
        }
        body.Children.Add(empty);
        Children.Add(body);
        Document.Changed += (_, change) =>
        {
            if (!editing)
            {
                // Another's change ends the line being typed; one that takes text away is a Clear, colours and all.
                if (change.Edits.Any(e => e.Length > 0))
                {
                    colours.Clear();
                    ForgetSaid(all: true);
                    Follow();
                }
                typedFrom = Document.Snapshot.Length;
            }
            KeepAtEnd();
            ShowEmpty();
        };
    }

    /// <summary>Whether the console follows its end as output comes: while it stands there. Scrolled up, or with text selected (a
    /// match found) where it stood at its end, it stays; scrolled back down, typed into or emptied, it follows again.</summary>
    public bool Follows { get; private set; } = true;

    /// <summary>Follows the end from now on, and goes there.</summary>
    private void Follow()
    {
        standing?.Remove();
        standing = null;
        Follows = true;
        KeepAtEnd();
    }

    /// <summary>Goes to the end while it follows it.</summary>
    private void KeepAtEnd()
    {
        if (Follows && editor is not null)
        {
            Moving(editor.ScrollToEnd);
        }
    }

    /// <summary>Scrolls of the console's own, which <see cref="OnScrolled"/> passes over.</summary>
    private void Moving(Action move)
    {
        bool was = moving;
        moving = true;
        try
        {
            move();
        }
        finally
        {
            moving = was;
        }
    }

    /// <summary>The view was scrolled (the wheel, a key, a match gone to): it follows where that left its end in sight.</summary>
    private void OnScrolled(object? sender, EventArgs e)
    {
        if (moving || editor is not { RowsMoved: false } shown)
        {
            return;
        }
        bool stands = standing is { } at && shown.PointOf(at.Offset).Y >= 0;
        Follows = shown.StandsAtEnd && !stands;
        if (Follows)
        {
            standing?.Remove();
            standing = null;
        }
    }

    /// <summary>Text selected holds the console where it is; let go of, it follows again where it stands at its end.</summary>
    private void OnSelected(object? sender, EventArgs e)
    {
        bool now = editor is { Selections: { } carets } && (carets.HasMultiple || !carets.Primary.IsEmpty);
        if (now != selecting)
        {
            selecting = now;
            Follows = !now && standing is null && editor!.StandsAtEnd;
        }
    }

    /// <summary>Whether its editor has been made, as the console was shown or asked for.</summary>
    public bool HasEditor => editor is not null;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ = Editor;
    }

    /// <summary>Makes the editor over the text so far, its caret at the end, which it follows as the output grows.</summary>
    private CodeEditor MakeEditor()
    {
        CodeEditor made = ConsoleEditor(Document, colours);
        editor = made;
        made.Decorations.SetLineAnnotations(foldNotes);
        made.Links = Links.On;
        made.LinkClicked += (_, link) => LinkClicked?.Invoke(this, (LinkTarget)link.Target);
        made.ContextMenuRequested += (_, at) => ShowMenu(at);
        // Ahead of the editor's own handling, which a read-only editor gives nothing to.
        made.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        made.AddHandler(TextInputEvent, OnText, RoutingStrategies.Tunnel);
        body.Children.Insert(0, made);
        made.MarksCaretLine = !empty.IsVisible;
        made.Selections = SelectionSet.Single(typedFrom);
        made.ScrollToEnd();
        made.ScrollChanged += OnScrolled;
        made.SelectionChanged += OnSelected;
        return made;
    }

    /// <summary>A link in the output was clicked: a file's place or a folder to open, or an address for the browser.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>The output's file locations, web addresses and the folder a publish landed in, found as it is drawn; its
    /// folders are where a relative path is looked for.</summary>
    public ConsoleLinks Links { get; } = new();

    /// <summary>Avalonia's debug overlays in the app the console runs, shown while one with the inspector in it runs.</summary>
    public OverlaysButton Overlays { get; } = new() { MenuPlacement = PlacementMode.RightEdgeAlignedTop };

    /// <summary>Has the console say, while it is empty and nothing runs in it, what shows in it and offer the action that
    /// fills it, named with its keys in the keymap in force; a press asks for it (<see cref="ActionRequested"/>).</summary>
    public void OfferWhenEmpty(Words words, string action, Words title)
    {
        empty.Say(words);
        empty.Offer(action, title);
        saysEmpty = true;
        ShowEmpty();
    }

    /// <summary>One of the window's actions asked for: the one the empty console offers, by its link, or what a button of its
    /// toolbar or a link of its bars runs (Rerun, Stop, Apply Hot Reload Changes).</summary>
    public event EventHandler<string>? ActionRequested;

    private void Ask(string action) => ActionRequested?.Invoke(this, action);

    private void ShowEmpty()
    {
        empty.IsVisible = saysEmpty && !running && Document.Snapshot.Length == 0;
        if (editor is not null)
        {
            // Its caret's line drawn under the words would stand there as an empty bar.
            editor.MarksCaretLine = !empty.IsVisible;
        }
    }

    /// <summary>Shows Apply Hot Reload Changes while the program runs with Hot Reload, with what waits for it
    /// (<see cref="ToolButtons.Waiting"/>).</summary>
    public void ShowHotReload(bool on, Words? waiting)
    {
        hotReload.IsVisible = on;
        ToolButtons.Waiting(hotReload, waiting);
    }

    /// <summary>Whether Apply Hot Reload Changes shows.</summary>
    public bool ShowsHotReload => hotReload.IsVisible;

    /// <summary>The bar over the console saying why its program is not running though its run goes on, and its words; made
    /// the first time it is shown.</summary>
    private Banner? waiting;

    private Button? waitingRerun;

    /// <summary>Shows over the console why its program is not running though its run goes on, with Stop after the words, and
    /// Rerun where <paramref name="rerun"/> says a start now would run it, which do what the toolbar's do; null takes it away.</summary>
    public void ShowWaiting(Words? said, bool rerun = false)
    {
        UiThread.Check();
        if (said is null)
        {
            waiting?.Say(null);
            return;
        }
        if (waiting is null || waitingRerun is null)
        {
            waiting = new Banner();
            waiting.Link(ActionTitles.Stop, () => Ask(runs?.Stop ?? AppActions.Stop));
            waitingRerun = waiting.Link(ActionTitles.Rerun, () => Ask(runs?.Rerun ?? AppActions.Rerun));
            Children.Insert(Children.IndexOf(body), waiting);
        }
        waiting.Say(said);
        waitingRerun.IsVisible = rerun && rerunRefused is null;
    }

    /// <summary>What the bar over the console says of its program, null while it shows none.</summary>
    public string? Waiting => waiting?.Said;

    /// <summary>The bar over the console offering what its run's words ask of the project, and what its link does; made the
    /// first time it is shown.</summary>
    private Banner? offer;

    private Button? offerLink;

    private Action? offered;

    private Words? offerSaid;

    private Words? offerLinkSaid;

    /// <summary>Shows over the console words offering a change with a link that makes it, until the console is emptied;
    /// null takes it away.</summary>
    public void ShowOffer(Words? said, Words? link = null, Action? make = null)
    {
        UiThread.Check();
        string? before = Offered;
        offered = make;
        offerSaid = make is null ? null : said;
        offerLinkSaid = make is null ? null : link;
        if (said is null || make is null)
        {
            offer?.Say(null);
        }
        else
        {
            if (offer is null || offerLink is null)
            {
                offer = new Banner();
                offerLink = offer.Link(link, TakeOffer);
                Children.Insert(Children.IndexOf(body), offer);
            }
            ShownWords.Set(offerLink, ContentControl.ContentProperty, link);
            offer.Say(said);
        }
        if (before != Offered || said is not null)
        {
            OfferChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private QuestionPlace? question;

    /// <summary>Where a question about the console's program stands, over the console.</summary>
    public QuestionPlace Question
    {
        get
        {
            if (question is null)
            {
                question = new QuestionPlace();
                Children.Insert(Children.IndexOf(body), question.Banner);
            }
            return question;
        }
    }

    /// <summary>What the offer over the console says, null while it shows none.</summary>
    public string? Offered => offer?.Said;

    /// <summary>What the offer's link says, while there is one.</summary>
    public string? OfferLink => Offered is null ? null : offerLink?.Content as string;

    /// <summary>The words the offer over the console says and its link's, null while it shows none: for another view to
    /// show the same offer, said again as the language changes.</summary>
    public (Words Said, Words? Link)? OfferWords => Offered is null || offerSaid is null ? null : (offerSaid, offerLinkSaid);

    /// <summary>The offer over the console shown, changed or taken away.</summary>
    public event EventHandler? OfferChanged;

    /// <summary>Makes the change the console offers, as its link does.</summary>
    public void TakeOffer() => offered?.Invoke();

    /// <summary>A program's text as it reached the console, its colour codes gone, a batch at a time, with the stretches
    /// of it each of its streams wrote.</summary>
    public event EventHandler<ConsoleWritten>? Written;

    public TextDocument Document { get; }

    /// <summary>The console's editor, made the first time it is shown or asked for.</summary>
    public CodeEditor Editor => editor ?? MakeEditor();

    private Editors.FindBar? find;

    /// <summary>The editor's own Find over the console's text (case, whole words, regular expressions, every match marked),
    /// made over it the first time it is asked for.</summary>
    public Editors.FindBar Find
    {
        get
        {
            if (find is null)
            {
                find = new Editors.FindBar { [DockProperty] = Dock.Top };
                Children.Insert(Children.IndexOf(body), find);
                find.Attach(Editor);
            }
            return find;
        }
    }

    /// <summary>Opens Find over the console.</summary>
    public void OpenFind() => Find.Open(replace: false);

    /// <summary>Where programs write to this console, from any thread.</summary>
    public ConsoleSink Sink { get; }

    /// <summary>How much text the console keeps, in characters; past it the oldest lines go.</summary>
    public int Limit
    {
        get => limit;
        set
        {
            limit = Math.Max(1, value);
            Sink.Limit = limit;
            Trim();
        }
    }

    /// <summary>Where the console's typing goes: the running program's input, or null when nothing will read it. The
    /// program's end, or the end of its input (Ctrl+D), sets it back to null.</summary>
    public ConsoleInput? Input
    {
        get => input;
        set
        {
            UiThread.Check();
            input = value;
            InputEnded = false;
            if (value is null)
            {
                // What was typed and never sent stays as text, no longer a line being typed.
                typedFrom = Document.Snapshot.Length;
            }
        }
    }

    /// <summary>Whether the program's input was ended here (<see cref="EndOfInput"/>), so it reads no more, until another
    /// input is given.</summary>
    public bool InputEnded { get; private set; }

    /// <summary>The key that ends the program's input: Control with D, on every system.</summary>
    public static readonly Keystroke EndOfInput = new(Key.D, KeyModifiers.Control);

    /// <summary>The console's menu: Copy the selection, Select All, and Clear All.</summary>
    private void ShowMenu(Point? at)
    {
        ContextMenu menu = new()
        {
            PlacementTarget = Editor,
            Items =
            {
                ListMenus.Keyed(SharedWords.Copy, EditorActions.Copy, () => Editor.TryExecute(EditorActions.Copy), Editor.Selections.Primary.IsEmpty ? Refusals.NothingSelected : null),
                ListMenus.Keyed(ToolWindowWords.SelectAll, EditorActions.SelectAll, () => Editor.TryExecute(EditorActions.SelectAll)),
                new Separator(),
                ListMenus.Keyed(ActionTitles.ClearConsole, AppActions.ClearConsole, ClearByPerson),
            },
        };
        if (at is null)
        {
            menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
            menu.PlacementRect = new Rect(Editor.PointOf(Editor.Selections.Primary.Caret), new Size(1, Editor.LineHeight));
        }
        Menu = menu;
        menu.Closed += (_, _) => Menu = null;
        menu.Open(Editor);
    }

    /// <summary>The console's menu while it is open.</summary>
    public ContextMenu? Menu { get; private set; }

    /// <summary>Adds text the IDE writes as it stands (a command line, a program's or a tool's own words) after everything
    /// written before it, at once, beginning a line of its own where a program's line is unfinished; in the error colour
    /// when it says what went wrong. Words the IDE says of itself go through <see cref="Say"/>.</summary>
    public void Append(string text, bool error = false) => Put(text, error, ownLine: true);

    /// <summary>The lines the IDE said of itself (<see cref="Say"/>), in order: where each stands, its words, and the text
    /// shown for them, which an agent reads in English while the console still shows it so (<see cref="ForAgents"/>).</summary>
    private readonly List<(AnchoredRange At, Words Said, string Shown)> said = [];

    /// <summary>Adds a line of the IDE's own words (how a run ended, why it could not start, what Hot Reload did) as
    /// <see cref="Append"/> adds text, in the person's language, an agent reading it in English (<see cref="ForAgents"/>).</summary>
    public void Say(Words line, bool error = false) => Say([line], error);

    /// <summary>Adds lines of the IDE's own words in one change of the console, as <see cref="Say(Words, bool)"/> adds one:
    /// a burst of them (an app's failed bindings as its window opens).</summary>
    public void Say(IReadOnlyList<Words> lines, bool error = false)
    {
        List<ConsoleSaid> told = [];
        StringBuilder text = new();
        foreach (Words line in lines)
        {
            string shown = line.Shown;
            if (!line.IsVerbatim && shown.Length > 0)
            {
                told.Add(new ConsoleSaid(text.Length, line, shown));
            }
            text.Append(shown).Append('\n');
        }
        Put(text.ToString(), error, ownLine: true);
        Remember(typedFrom - text.Length, told);
    }

    /// <summary>Makes the last <paramref name="word"/> of a line the IDE says (<see cref="Say(Words, bool)"/>) a link to
    /// <paramref name="target"/>, as the person reads both.</summary>
    public void LinkSaid(Words line, Words word, LinkTarget target)
    {
        (string shown, string link) = (line.Shown, word.Shown);
        if (link.Length > 0 && shown.LastIndexOf(link, StringComparison.Ordinal) is int at and >= 0)
        {
            Links.Claim(shown, at, link.Length, target);
        }
    }

    /// <summary>Keeps where the lines the IDE said stand in text just put in at <paramref name="at"/>, for an agent's reading.</summary>
    private void Remember(int at, IReadOnlyList<ConsoleSaid> lines)
    {
        foreach (ConsoleSaid line in lines.Where(l => at + l.Start >= 0))
        {
            said.Add((Document.RangeAt(new TextRange(at + line.Start, line.Shown.Length), AnchorGravity.After, AnchorGravity.Before), line.Said, line.Shown));
        }
    }

    /// <summary>The console's text as an agent reads it, what is on its way taken in first: each line the IDE said
    /// (<see cref="Say"/>) in English where it still reads as it was shown, the rest as written.</summary>
    public TextSnapshot ForAgents()
    {
        Flush();
        TextSnapshot text = Document.Snapshot;
        List<TextEdit> english = [];
        foreach ((AnchoredRange at, Words words, string shown) in said)
        {
            TextRange range = at.Range;
            if (range.Length != shown.Length || text.GetText(range.Start, range.Length) != shown)
            {
                continue;
            }
            string written = words.English;
            if (written != shown)
            {
                english.Add(new TextEdit(range.Start, range.Length, written));
            }
        }
        return english.Count == 0 ? text : text.Apply(english);
    }

    /// <summary>Lets go of the lines said whose text is gone: all of them where the console was emptied, else those its
    /// oldest lines took with them, which lead the list.</summary>
    private void ForgetSaid(bool all)
    {
        int gone = 0;
        while (gone < said.Count && (all || said[gone].At.Range.Length < said[gone].Shown.Length))
        {
            said[gone++].At.Remove();
        }
        said.RemoveRange(0, gone);
    }

    /// <summary>Adds text the IDE shows after everything written before it, at once: a line of its own where
    /// <paramref name="ownLine"/>, else straight after what stands before it, as the person's end of input ends the line
    /// they typed.</summary>
    private void Put(string text, bool error, bool ownLine)
    {
        UiThread.Check();
        Flush(unended: true);
        if (fold?.LetGo() is { } unfinished)
        {
            Insert(unfinished, [new ConsoleRun(0, unfinished.Length, ConsoleStream.Error)]);
        }
        if (ownLine && text.Length > 0 && typedFrom > 0 && Document.Snapshot[typedFrom - 1] != '\n' && !text.StartsWith('\n'))
        {
            text = "\n" + text;
        }
        Insert(text, [new ConsoleRun(0, text.Length, error ? ConsoleStream.Error : ConsoleStream.System)]);
    }

    /// <summary>Empties the console: its text, what is still on its way, and the line being typed, for another program's
    /// output.</summary>
    public void Clear() => Clear(sameProgram: false);

    /// <summary>Clear Console: empties it of what its program has written so far, by its button, its menu or the action.</summary>
    public void ClearByPerson() => Clear(sameProgram: true);

    /// <summary>Empties the console, for another program's output or, by Clear Console, the same program's, whose containers' paths
    /// and addresses its links keep (<see cref="ConsoleLinks.Forget"/>).</summary>
    private void Clear(bool sameProgram)
    {
        UiThread.Check();
        Sink.Drop();
        Document.Clear();
        ShowOffer(null);
        Links.Forget(sameProgram);
        ForgetFolds();
    }

    /// <summary>Takes in what waits in the sink now, rather than at the next frame: before the IDE says a program
    /// ended or stopped, or reads what it wrote. A line a program has not ended yet stays held back for its end.</summary>
    public void Flush() => Flush(unended: false);

    /// <summary>Has the console stand at the first line saying an error, past the empty ones its message may begin with, where a
    /// build first said it rather than its summary saying it again: the caret at the line's start, the view brought to it as every jump brings one
    /// (<see cref="CodeEditor.GoTo(TextPosition)"/>), the console staying there as more comes until it is emptied. False where no line
    /// names one, the console following its end as before.</summary>
    public bool StandAtFirstError()
    {
        Flush(unended: true);
        TextSnapshot text = Document.Snapshot;
        char[] reading = System.Buffers.ArrayPool<char>.Shared.Rent(ConsoleColours.LongestLine);
        try
        {
            for (int line = 0; line < text.LineCount; line++)
            {
                LineSpan span = text.GetLine(line);
                if (span.Length is 0 or > ConsoleColours.LongestLine)
                {
                    continue;
                }
                text.CopyTo(span.Start, reading.AsSpan(0, span.Length));
                if (Run.BuildOutput.SaysError(reading.AsSpan(0, span.Length)))
                {
                    standing?.Remove();
                    standing = Document.AnchorAt(span.Start, AnchorGravity.After);
                    Follows = false;
                    Moving(() => Editor.GoTo(new TextPosition(line, 0)));
                    return true;
                }
            }
            return false;
        }
        finally
        {
            System.Buffers.ArrayPool<char>.Shared.Return(reading);
        }
    }

    /// <summary>Takes in what waits in the sink, with the lines a program has not ended where <paramref name="unended"/>.</summary>
    private void Flush(bool unended)
    {
        UiThread.Check();
        if (Sink.Take(unended) is not { } batch)
        {
            return;
        }
        if (fold is null)
        {
            (string shown, List<ConsoleRun> shownRuns, List<ConsoleSaid> said) = Shown(batch.Text, batch.Runs, batch.Said);
            Insert(shown, shownRuns);
            Remember(typedFrom - shown.Length, said);
        }
        else
        {
            InsertFolded(batch.Text, batch.Runs);
        }
        if (Written is not { } written)
        {
            return;
        }
        if (batch.Runs.TrueForAll(r => r.Stream != ConsoleStream.System))
        {
            written(this, new ConsoleWritten(batch.Text, batch.Runs));
            return;
        }
        StringBuilder text = new();
        List<ConsoleRun> runs = [];
        foreach (ConsoleRun run in batch.Runs.Where(r => r.Stream != ConsoleStream.System))
        {
            runs.Add(run with { Start = text.Length });
            text.Append(batch.Text, run.Start, run.Length);
        }
        written(this, new ConsoleWritten(text.ToString(), runs));
    }

    /// <summary>A batch as the console shows it: each whole line of a program's as its links show it
    /// (<see cref="ConsoleLinks.Shown"/>), a compiler's message or a stack frame naming its file from the open folder, the
    /// runs and the IDE's own lines moved with it; the IDE's own lines, and a line the batch does not hold whole, as written.</summary>
    private (string Text, List<ConsoleRun> Runs, List<ConsoleSaid> Said) Shown(string text, List<ConsoleRun> runs, List<ConsoleSaid> said)
    {
        if (!Links.MayShow(text))
        {
            return (text, runs, said);
        }
        // A batch begun inside a line the console holds the start of carries that line on, which it does not hold whole.
        bool atLineStart = typedFrom == 0 || Document.Snapshot[typedFrom - 1] == '\n';
        int start = atLineStart ? 0 : text.IndexOf('\n') + 1;
        List<(int Start, ShownLine Line)> changed = [];
        int run = 0;
        for (int end = atLineStart || start > 0 ? text.IndexOf('\n', start) : -1; end >= 0; end = text.IndexOf('\n', start))
        {
            while (run < runs.Count && runs[run].Start + runs[run].Length <= start)
            {
                run++;
            }
            bool programs = true;
            for (int r = run; programs && r < runs.Count && runs[r].Start < end; r++)
            {
                programs = runs[r].Stream != ConsoleStream.System;
            }
            if (programs && Links.MayShow(text.AsSpan(start, end - start)) && Links.Shown(text[start..end]) is { } line)
            {
                changed.Add((start, line));
            }
            start = end + 1;
        }
        if (changed.Count == 0)
        {
            return (text, runs, said);
        }
        StringBuilder shown = new(text.Length);
        int done = 0;
        foreach ((int from, ShownLine line) in changed)
        {
            shown.Append(text, done, from - done).Append(line.Text);
            done = from + line.Written.Length;
        }
        shown.Append(text, done, text.Length - done);
        // The places asked of it come in order, so each line changed before them is passed once.
        int next = 0;
        int moved = 0;
        int Map(int at)
        {
            while (next < changed.Count && at >= changed[next].Start + changed[next].Line.Written.Length)
            {
                moved += changed[next].Line.Text.Length - changed[next].Line.Written.Length;
                next++;
            }
            return next < changed.Count && at > changed[next].Start ? changed[next].Start + moved + changed[next].Line.Map(at - changed[next].Start) : at + moved;
        }
        List<ConsoleRun> runsShown = new(runs.Count);
        foreach (ConsoleRun each in runs)
        {
            int from = Map(each.Start);
            if (Map(each.Start + each.Length) - from is > 0 and int length)
            {
                runsShown.Add(each with { Start = from, Length = length });
            }
        }
        (next, moved) = (0, 0);
        List<ConsoleSaid> saidShown = [.. said.Select(line => line with { Start = Map(line.Start) })];
        return (shown.ToString(), runsShown, saidShown);
    }

    private readonly ToggleButton foldFilter;
    private Godot.GodotConsoleFold? fold;

    /// <summary>The entries folded, each with the stretch of the console's text it was first shown in, in the order shown.</summary>
    private readonly List<(Godot.GodotFoldEntry Entry, AnchoredRange At)> folds = [];

    /// <summary>The stretch each folded entry was first shown in, and those of them that came again, whose counts are said.</summary>
    private readonly Dictionary<Godot.GodotFoldEntry, AnchoredRange> foldAt = [];
    private readonly HashSet<Godot.GodotFoldEntry> counted = [];

    private IReadOnlyList<LineAnnotation> foldNotes = [];

    /// <summary>The console with only the entries folded, shown while the filter is on.</summary>
    private CodeEditor? filtered;

    /// <summary>The fold of a Godot game's errors and warnings the console's program writes (<see cref="Godot.GodotConsoleFold"/>):
    /// each shown once where first seen, its count and the time of its last after its first line, the other lines as
    /// written, and the filter beside the toolbar's buttons; null for a program whose output is shown as it is.</summary>
    public Godot.GodotConsoleFold? Fold
    {
        get => fold;
        set
        {
            UiThread.Check();
            fold = value;
            ForgetFolds();
            foldFilter.IsVisible = value is not null;
            if (value is null && foldFilter.IsChecked == true)
            {
                foldFilter.IsChecked = false;
                ShowFiltered(false);
            }
        }
    }

    /// <summary>The filter that shows only the entries folded.</summary>
    public ToggleButton FoldFilter => foldFilter;

    /// <summary>What the console shows while the filter is on, or null.</summary>
    public TextDocument? Filtered => filtered?.Document;

    /// <summary>The words after each folded entry's first line that came again: its line and words.</summary>
    public IReadOnlyList<LineAnnotation> FoldNotes => foldNotes;

    /// <summary>A batch folded: the stretches the fold keeps put in after the start of an entry it held from the last batch,
    /// each stream's colour carried, the entries it saw first anchored where they were put, and the counts written again.</summary>
    private void InsertFolded(string text, IReadOnlyList<ConsoleRun> runs)
    {
        // The game's own prints come on standard output, which may be read between the lines of an error's entry.
        Godot.GodotFolded taken = fold!.Take(text, DateTime.Now, at => !runs.Any(r => r.Stream != ConsoleStream.Error && at >= r.Start && at < r.Start + r.Length));
        StringBuilder kept = new(taken.Held);
        List<ConsoleRun> keptRuns = taken.Held.Length > 0 ? [new ConsoleRun(0, taken.Held.Length, ConsoleStream.Error)] : [];
        foreach ((int start, int length) in taken.Kept)
        {
            foreach (ConsoleRun run in runs)
            {
                int from = Math.Max(run.Start, start);
                int to = Math.Min(run.Start + run.Length, start + length);
                if (to > from)
                {
                    keptRuns.Add(run with { Start = kept.Length + (from - start), Length = to - from });
                }
            }
            kept.Append(text, start, length);
        }
        Insert(kept.ToString(), keptRuns);
        int began = typedFrom - kept.Length;
        foreach ((Godot.GodotFoldEntry entry, int at) in taken.Made)
        {
            AnchoredRange shown = Document.MarkAt(new TextRange(Math.Max(0, began + at), Math.Min(entry.Text.Length, kept.Length - at)));
            folds.Add((entry, shown));
            foldAt[entry] = shown;
            if (entry.Count > 1)
            {
                counted.Add(entry);
            }
        }
        foreach (Godot.GodotFoldEntry entry in taken.Again)
        {
            if (foldAt.ContainsKey(entry))
            {
                counted.Add(entry);
            }
        }
        if (taken.Made.Count > 0 || taken.Again.Count > 0 || folds.Count > 0)
        {
            ShowFolds(rebuild: taken.Made.Count > 0);
        }
    }

    /// <summary>The counts after the entries that came again, an entry trimmed away from the console let go (it shows anew
    /// when it next comes); and the filtered console's text again where an entry came. What it walks is what was trimmed
    /// and what came again, never every entry shown, which a game that errs anew every frame makes thousands of.</summary>
    private void ShowFolds(bool rebuild)
    {
        // The console drops its oldest text first, so the entries trimmed away lead the list.
        int gone = 0;
        while (gone < folds.Count && folds[gone].At.Range.Length == 0)
        {
            (Godot.GodotFoldEntry entry, AnchoredRange at) = folds[gone++];
            at.Remove();
            foldAt.Remove(entry);
            counted.Remove(entry);
            fold?.Forget(entry);
        }
        folds.RemoveRange(0, gone);
        List<LineAnnotation> notes = [];
        TextSnapshot text = Document.Snapshot;
        foreach (Godot.GodotFoldEntry entry in counted.Where(e => e.Count > 1))
        {
            notes.Add(new LineAnnotation(text.GetLineFromOffset(foldAt[entry].Range.Start), Counted(entry), entry.Warning ? LineAnnotationLook.Muted : LineAnnotationLook.Error));
        }
        notes.Sort((a, b) => a.Line.CompareTo(b.Line));
        foldNotes = notes;
        editor?.Decorations.SetLineAnnotations(notes);
        // The rows may have wrapped again short of the counts' room, the line at the top kept there.
        KeepAtEnd();
        if (filtered is not null)
        {
            ShowFiltered(true, rebuild);
        }
    }

    /// <summary>What an entry that came again says after its first line: how many times, and when it last came.</summary>
    public static Words Counted(Godot.GodotFoldEntry entry) => ToolWindowWords.CameAgain(entry.Count, entry.Last);

    private void ForgetFolds()
    {
        foreach ((_, AnchoredRange at) in folds)
        {
            at.Remove();
        }
        folds.Clear();
        foldAt.Clear();
        counted.Clear();
        fold?.Clear();
        foldNotes = [];
        editor?.Decorations.SetLineAnnotations([]);
        if (filtered is not null)
        {
            ShowFiltered(true, rebuild: true);
        }
    }

    /// <summary>The filter on: the entries alone, in the order first seen, each with its count; off, the whole console.</summary>
    private void ShowFiltered(bool on, bool rebuild = true)
    {
        if (!on)
        {
            if (filtered is not null)
            {
                body.Children.Remove(filtered);
                // Its colours hear the console's links, which outlive it.
                filtered.Highlighter = null;
                filtered = null;
            }
            Editor.IsVisible = true;
            return;
        }
        if (filtered is null)
        {
            filtered = ConsoleEditor(new TextDocument(), new FoldColours(this));
            filtered.Links = Links.On;
            filtered.LinkClicked += (_, link) => LinkClicked?.Invoke(this, (LinkTarget)link.Target);
            body.Children.Insert(0, filtered);
            rebuild = true;
        }
        Editor.IsVisible = false;
        IReadOnlyList<Godot.GodotFoldEntry> entries = fold?.Entries ?? [];
        if (rebuild)
        {
            StringBuilder text = new();
            foreach (Godot.GodotFoldEntry entry in entries)
            {
                text.Append(entry.Text);
                if (!entry.Text.EndsWith('\n'))
                {
                    text.Append('\n');
                }
            }
            filtered.Document.IsReadOnly = false;
            filtered.Document.Rewrite(0, filtered.Document.Snapshot.Length, text.ToString());
            filtered.Document.IsReadOnly = true;
        }
        List<LineAnnotation> notes = [];
        int line = 0;
        foreach (Godot.GodotFoldEntry entry in entries)
        {
            notes.Add(new LineAnnotation(line, Counted(entry), entry.Warning ? LineAnnotationLook.Muted : LineAnnotationLook.Error));
            line += entry.Text.TrimEnd('\n').Split('\n').Length;
        }
        filtered.Decorations.SetLineAnnotations(notes);
    }

    /// <summary>The filtered console's colours: each entry in its severity's, its links over them.</summary>
    private sealed class FoldColours(OutputView view) : IHighlighter
    {
        /// <summary>Its links' changes, as the disk's answers for their paths land.</summary>
        public event EventHandler? Changed
        {
            add => view.Links.Changed += value;
            remove => view.Links.Changed -= value;
        }

        public IReadOnlyList<SyntaxSpan> GetSpans(TextSnapshot text, int start, int length)
        {
            List<SyntaxSpan> found = [];
            int end = start + length;
            bool warning = false;
            for (int line = 0; line < text.LineCount && text.GetLineStart(line) < end; line++)
            {
                LineSpan span = text.GetLine(line);
                string written = text.GetText(span.Start, span.Length);
                if (Godot.GodotConsoleFold.IsHeader(written))
                {
                    warning = written.AsSpan(0, written.IndexOf(": ", StringComparison.Ordinal)).EndsWith("WARNING", StringComparison.Ordinal);
                }
                if (span.Start + span.Length >= start && span.Length > 0)
                {
                    found.Add(new SyntaxSpan(span.Start, span.Length, warning ? TokenKind.BuildWarning : TokenKind.BuildError));
                }
            }
            IReadOnlyList<SyntaxSpan> linked = view.Links.GetSpans(text, start, length);
            return linked.Count == 0 ? found : ConsoleColours.Under(found, linked);
        }
    }

    /// <summary>Whether Rerun stays there while what it reruns runs (the Run window's stops the program and runs it again);
    /// the Build window's waits for its build.</summary>
    public bool RerunsWhileRunning { get; init; }

    public void SetRunning(bool running)
    {
        this.running = running;
        FollowStop();
        FollowRerun();
        ShowEmpty();
    }

    /// <summary>Why Rerun cannot start what the console ran again now (its folder no longer trusted), Rerun greyed saying
    /// so; null where it can.</summary>
    public Words? RerunRefused
    {
        get => rerunRefused;
        set
        {
            UiThread.Check();
            rerunRefused = value;
            FollowRerun();
        }
    }

    private Words? rerunRefused;

    /// <summary>The name of the program it shows, which its Rerun and Stop name (<see cref="ProgramButton"/>); null for none.</summary>
    public string? Program
    {
        get => program?.English;
        set
        {
            UiThread.Check();
            program = value is null ? null : Words.Verbatim(value);
            FollowRerun();
            FollowStop();
        }
    }

    private Words? program;

    private void FollowRerun()
    {
        if (rerun is null)
        {
            return;
        }
        ActionTips.Rename(rerun, program is null ? runs!.RerunTitle! : ProgramButton.Rerun(runs!.Rerun!, program).Said);
        // Under the action's name and keys, which the keymap in force says again as it changes.
        ActionTips.About(rerun, rerunRefused);
        rerun.IsEnabled = rerunRefused is null && (!running || RerunsWhileRunning);
    }

    /// <summary>Why its Stop cannot end what it runs now, as its button greys: nothing runs in it; null where it can.</summary>
    public Words? WhyNotStop => running ? null : Refusals.NothingRunning;

    private void FollowStop()
    {
        if (stop is not null)
        {
            ActionTips.Rename(stop, program is null ? runs!.StopTitle : ProgramButton.Stop(runs!.Stop, program).Said);
            ActionTips.About(stop, WhyNotStop);
            stop.IsEnabled = WhyNotStop is null;
        }
    }

    /// <summary>Puts text in before the line being typed (at the end when there is none), its error runs coloured, and
    /// keeps the console within its limit.</summary>
    private void Insert(string text, IReadOnlyList<ConsoleRun> runs)
    {
        if (text.Length == 0)
        {
            return;
        }
        int at = typedFrom;
        // With no editor yet there is no caret to keep: the one made later starts at the end.
        Selection caret = editor?.Selections.Primary ?? new Selection(at, at);
        bool following = editor is not null && !editor.Selections.HasMultiple && caret.IsEmpty && caret.Caret >= at;
        int typedCaret = caret.Caret - at;
        Edit(at, 0, text);
        colours.Insert(at, text.Length, Coloured(at, runs));
        typedFrom += text.Length;
        Trim();
        if (following)
        {
            // A caret at the end, or in the line being typed, stays where it was in that line, which is never scrolled to.
            Moving(() =>
            {
                Vector at = editor!.ScrollOffset;
                editor.Selections = SelectionSet.Single(typedFrom + typedCaret);
                if (!Follows)
                {
                    editor.ScrollTo(at);
                }
            });
        }
    }

    /// <summary>The stretches of a batch put in at an offset that are drawn in colours of their own: standard error's in the
    /// error colour, and a program's own colours and styles (<see cref="TerminalColours.Look"/>) over its stream's.</summary>
    private static IEnumerable<SyntaxSpan> Coloured(int at, IReadOnlyList<ConsoleRun> runs)
    {
        foreach (ConsoleRun run in runs)
        {
            bool error = run.Stream == ConsoleStream.Error;
            TokenKind? kind = run.Style == CellStyle.Plain ? null
                : TextLooks.KindOf(TerminalColours.Look(run.Style, error ? TokenKeys.Syntax_ErrorOutput : TokenKeys.Editor_Text, TokenKeys.Editor_Background));
            if ((kind ?? (error ? TokenKind.ErrorOutput : null)) is { } coloured)
            {
                yield return new SyntaxSpan(at + run.Start, run.Length, coloured);
            }
        }
    }

    /// <summary>Drops the oldest lines once the text is past the limit, down to a sixteenth below it, from a line's start where
    /// one is near enough: a program writing without pause moves the text along now and then, never at every batch, whose
    /// every row on screen a cut at the top moves and so draws again.</summary>
    private void Trim()
    {
        TextSnapshot text = Document.Snapshot;
        if (text.Length <= limit)
        {
            return;
        }
        int over = text.Length - (limit - (limit / 16));
        int line = text.GetLineFromOffset(over);
        int cut = text.GetLineStart(line) == over || line + 1 >= text.LineCount ? over : text.GetLineStart(line + 1);
        cut = Math.Min(cut, typedFrom);
        if (cut <= 0)
        {
            return;
        }
        if (Follows || editor is null)
        {
            Edit(0, cut, string.Empty);
        }
        else
        {
            Moving(() => editor.HoldTop(() => Edit(0, cut, string.Empty)));
        }
        colours.Trim(cut);
        typedFrom -= cut;
        ForgetSaid(all: false);
    }

    private void Edit(int start, int length, string text)
    {
        editing = true;
        try
        {
            if (start == Document.Snapshot.Length && length == 0)
            {
                Document.Append(text);
            }
            else
            {
                Document.Rewrite(start, length, text);
            }
        }
        finally
        {
            editing = false;
        }
    }

    private void OnText(object? sender, TextInputEventArgs e)
    {
        if (input is null || string.IsNullOrEmpty(e.Text))
        {
            return;
        }
        Type(e.Text);
        e.Handled = true;
    }

    /// <summary>The keys a console with a program's input takes: Enter sends the line, Backspace takes back what was typed,
    /// Ctrl+D (Rider's Send EOF, on every platform) ends the input, and Paste types the clipboard.</summary>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (InputKey(e) is { } typed)
        {
            typed();
            e.Handled = true;
        }
    }

    /// <summary>The keys the console takes for its program's input while its editor has the keys, ahead of the IDE's
    /// keymap.</summary>
    public bool TakesKey(KeyEventArgs e) => editor is { IsFocused: true } && InputKey(e) is not null;

    /// <summary>What a key does to the program's input, null with none waiting or for a key it leaves to the keymap.</summary>
    private Action? InputKey(KeyEventArgs e) =>
        input is null ? null
        : e.Key == Key.Enter && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift ? SendLine
        : e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None ? Backspace
        : Keystroke.From(e) == EndOfInput ? EndInput
        : AppActions.Keymap().ActionFor(new Shortcut(Keystroke.From(e))) is EditorActions.Paste ? InputEdit(EditorActions.Paste)
        : null;

    /// <summary>What an editor action does to the program's input, as the console's keys do: Paste types the clipboard,
    /// Backspace takes back what was typed and New Line sends the line; null with none waiting or for one the output
    /// refuses.</summary>
    private Action? InputEdit(string action) =>
        input is null ? null
        : action switch
        {
            EditorActions.Paste => () => IdeErrors.Observe(PasteAsync()),
            EditorActions.Backspace => Backspace,
            EditorActions.NewLine => SendLine,
            _ => null,
        };

    /// <summary>Whether an editor action run on <paramref name="at"/> (the Edit menu's, Find Action's) goes to the program's
    /// input: only at the console's own editor, while a program reads it.</summary>
    public bool TakesEdit(CodeEditor at, string action) => at == editor && InputEdit(action) is not null;

    /// <summary>Runs an editor action on the program's input where it takes it (<see cref="TakesEdit"/>); false
    /// elsewhere.</summary>
    public bool EditInput(CodeEditor at, string action)
    {
        if (at != editor || InputEdit(action) is not { } edit)
        {
            return false;
        }
        edit();
        return true;
    }

    /// <summary>Text typed at the end of the line being typed, the caret after it.</summary>
    private void Type(string typed)
    {
        string text = new([.. typed.Where(c => c >= ' ' && c != '\u007f')]);
        if (text.Length == 0)
        {
            return;
        }
        int end = Document.Snapshot.Length;
        Follow();
        Edit(end, 0, text);
        colours.Insert(end, text.Length, [new SyntaxSpan(end, text.Length, TokenKind.UserInput)]);
        Editor.Selections = SelectionSet.Single(Document.Snapshot.Length);
    }

    private void SendLine()
    {
        TextSnapshot text = Document.Snapshot;
        string line = text.GetText(typedFrom, text.Length - typedFrom);
        Follow();
        Edit(text.Length, 0, "\n");
        typedFrom = Document.Snapshot.Length;
        Editor.Selections = SelectionSet.Single(typedFrom);
        input?.Send(line + "\n");
    }

    private void Backspace()
    {
        int end = Document.Snapshot.Length;
        if (end == typedFrom)
        {
            return;
        }
        Follow();
        int length = end - typedFrom >= 2 && char.IsLowSurrogate(Document.Snapshot[end - 1]) && char.IsHighSurrogate(Document.Snapshot[end - 2]) ? 2 : 1;
        Edit(end - length, length, string.Empty);
        colours.Remove(end - length);
        Editor.Selections = SelectionSet.Single(Document.Snapshot.Length);
    }

    /// <summary>Send EOF: what was typed goes without a line break, "^D" is shown, and the program's input ends.</summary>
    private void EndInput()
    {
        if (input is not { } ending)
        {
            return;
        }
        TextSnapshot text = Document.Snapshot;
        if (text.Length > typedFrom)
        {
            ending.Send(text.GetText(typedFrom, text.Length - typedFrom));
        }
        typedFrom = text.Length;
        Follow();
        Input = null;
        InputEnded = true;
        Put("^D\n", error: false, ownLine: false);
        ending.Close();
    }

    private async Task PasteAsync()
    {
        if (await ClipboardText.ReadAsync(this) is not { Length: > 0 } pasted)
        {
            return;
        }
        string[] lines = pasted.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (int i = 0; i < lines.Length && input is not null; i++)
        {
            Type(lines[i]);
            if (i < lines.Length - 1)
            {
                SendLine();
            }
        }
    }

    /// <summary>The console's coloured stretches (standard error, a program's own colours, what was typed), in order and
    /// apart. They are kept in offsets from the start of all the console has held since it was last cleared, so dropping
    /// its oldest lines moves none of them, and a line's colours are found by halving. A line naming a build's or a compiler's problem is found
    /// as it is drawn, in its severity's colour over the stream's, as every console showing a build draws it.</summary>
    private sealed class ConsoleColours : IHighlighter
    {
        /// <summary>Lines longer than this are never read for a problem, as output written without line breaks.</summary>
        public const int LongestLine = 4096;

        private readonly List<SyntaxSpan> spans = [];
        private readonly char[] reading = new char[LongestLine];
        private ConsoleLinks? links;

        /// <summary>How much text has been dropped from the start since the console was cleared.</summary>
        private int dropped;

        public event EventHandler? Changed;

        /// <summary>The console's links, drawn over the streams' colours (a stack trace's frames in standard error too).</summary>
        public ConsoleLinks? Links
        {
            set
            {
                links = value;
                if (value is not null)
                {
                    value.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>Text put in at an offset: the stretches from there on move after it, and those given are coloured.</summary>
        public void Insert(int at, int length, IEnumerable<SyntaxSpan> coloured)
        {
            int index = First(at + dropped);
            for (int i = index; i < spans.Count; i++)
            {
                spans[i] = spans[i] with { Start = spans[i].Start + length };
            }
            foreach (SyntaxSpan given in coloured)
            {
                SyntaxSpan span = given with { Start = given.Start + dropped };
                if (index > 0 && spans[index - 1].Kind == span.Kind && spans[index - 1].End == span.Start)
                {
                    spans[index - 1] = spans[index - 1] with { Length = spans[index - 1].Length + span.Length };
                }
                else
                {
                    spans.Insert(index++, span);
                }
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Text from an offset to the end was taken away (a character typed, taken back).</summary>
        public void Remove(int from)
        {
            int at = from + dropped;
            for (int i = spans.Count - 1; i >= 0 && spans[i].End > at; i--)
            {
                if (spans[i].Start >= at)
                {
                    spans.RemoveAt(i);
                }
                else
                {
                    spans[i] = spans[i] with { Length = at - spans[i].Start };
                }
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The oldest text, to an offset, was dropped.</summary>
        public void Trim(int length)
        {
            dropped += length;
            int gone = First(dropped);
            spans.RemoveRange(0, gone);
            if (spans.Count > 0 && spans[0].Start < dropped)
            {
                spans[0] = new SyntaxSpan(dropped, spans[0].End - dropped, spans[0].Kind);
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Clear()
        {
            spans.Clear();
            dropped = 0;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public IReadOnlyList<SyntaxSpan> GetSpans(TextSnapshot text, int start, int length)
        {
            int end = start + length + dropped;
            List<SyntaxSpan> found = [];
            for (int i = First(start + dropped); i < spans.Count && spans[i].Start < end; i++)
            {
                found.Add(spans[i] with { Start = spans[i].Start - dropped });
            }
            if (Problems(text, start, length) is { } problems)
            {
                found = Under(found, problems);
            }
            IReadOnlyList<SyntaxSpan> linked = links?.GetSpans(text, start, length) ?? [];
            return linked.Count == 0 ? found : ConsoleColours.Under(found, linked);
        }

        /// <summary>The lines over a stretch that name a problem, each whole in its severity's colour; null for none.</summary>
        private List<SyntaxSpan>? Problems(TextSnapshot text, int start, int length)
        {
            List<SyntaxSpan>? found = null;
            int end = start + length;
            for (int line = text.GetLineFromOffset(start); line < text.LineCount && text.GetLineStart(line) < end; line++)
            {
                LineSpan span = text.GetLine(line);
                if (span.Length == 0 || span.Length > LongestLine)
                {
                    continue;
                }
                Span<char> chars = reading.AsSpan(0, span.Length);
                text.CopyTo(span.Start, chars);
                if (Run.BuildOutput.SeverityOf(chars) is { } severity)
                {
                    (found ??= []).Add(new SyntaxSpan(span.Start, span.Length, severity == Run.ProblemSeverity.Error ? TokenKind.BuildError : TokenKind.BuildWarning));
                }
            }
            return found;
        }

        /// <summary>Colours with others laid over them (a problem's line over a stream's, a link over both): a stretch one
        /// above covers is that one's alone.</summary>
        public static List<SyntaxSpan> Under(List<SyntaxSpan> below, IReadOnlyList<SyntaxSpan> above)
        {
            List<SyntaxSpan> merged = [.. above];
            foreach (SyntaxSpan span in below)
            {
                int from = span.Start;
                foreach (SyntaxSpan over in above)
                {
                    if (over.End <= from)
                    {
                        continue;
                    }
                    if (over.Start >= span.End)
                    {
                        break;
                    }
                    if (over.Start > from)
                    {
                        merged.Add(span with { Start = from, Length = over.Start - from });
                    }
                    from = over.End;
                }
                if (from < span.End)
                {
                    merged.Add(span with { Start = from, Length = span.End - from });
                }
            }
            merged.Sort((a, b) => a.Start.CompareTo(b.Start));
            return merged;
        }

        /// <summary>The first stretch reaching past an offset: they are in order and apart.</summary>
        private int First(int offset) => Passenger.Core.Sorted.FirstAfter(spans, static s => s.End, offset);
    }
}

/// <summary>The window's actions a console's Rerun and Stop ask for, with what their buttons say while it shows no program:
/// those of the window it stands in, which act on what it shows, Rerun none where nothing there starts its program again.</summary>
public sealed record ConsoleRuns(string? Rerun, Words? RerunTitle, string Stop, Words StopTitle)
{
    /// <summary>The Run window's, each of its tabs' (a part's, a copy's), on the program it shows.</summary>
    public static ConsoleRuns RunWindow { get; } = new(AppActions.RunWindowRerun, ActionTitles.Rerun, AppActions.RunWindowStop, ActionTitles.Stop);

    /// <summary>The Build window's: its last build again, and Cancel Build.</summary>
    public static ConsoleRuns BuildWindow { get; } = new(AppActions.RerunBuild, ActionTitles.RerunBuild, AppActions.CancelBuild, ActionTitles.CancelBuild);

    /// <summary>An AppHost's log in the Aspire window: the AppHost stopped, which a run of it starts again.</summary>
    public static ConsoleRuns AspireAppHost { get; } = new(null, null, AppActions.AspireStopAppHost, ActionTitles.AspireStopAppHost);
}
