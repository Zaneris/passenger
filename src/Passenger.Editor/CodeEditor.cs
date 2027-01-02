using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The code editor: draws a <see cref="TextDocument"/> with a line-number gutter, carets and
/// selections, and turns keys, typing and the mouse into edits. Lines are formatted only when they
/// are on screen and kept while their text and colours stay the same, so a keystroke costs the one
/// line it changed.</summary>
public sealed partial class CodeEditor : Control, IDrawsText
{
    /// <summary>The code font Passenger carries, JetBrains Mono: the editor's, the terminal's and code's wherever the
    /// window shows it, unless Settings puts another in force (<see cref="CodeFonts"/>); named through
    /// <see cref="FallbackFonts"/>, so what it lacks is drawn in the platform's own fallback.</summary>
    public static readonly FontFamily CodeFont = FallbackFonts.Carry(new FontFamily("avares://Passenger.Editor/Fonts#JetBrains Mono"));

    public static readonly StyledProperty<double> FontSizeProperty =
        AvaloniaProperty.Register<CodeEditor, double>(nameof(FontSize), 13);

    public static readonly StyledProperty<double> LineSpacingProperty =
        AvaloniaProperty.Register<CodeEditor, double>(nameof(LineSpacing), 1.2);

    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        AvaloniaProperty.Register<CodeEditor, FontFamily>(nameof(FontFamily), CodeFont);

    public static readonly StyledProperty<CaretBlink> CaretBlinkProperty =
        AvaloniaProperty.Register<CodeEditor, CaretBlink>(nameof(CaretBlink), CaretBlink.Default);

    /// <summary>Whether what the editor fades (the code map under the pointer) eases, or switches at once where the system
    /// asks for less motion (Passenger.App's StillMotion styles set it off).</summary>
    public static readonly StyledProperty<bool> EasesProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(Eases), true);

    public static readonly StyledProperty<double> CaretWidthProperty =
        AvaloniaProperty.Register<CodeEditor, double>(nameof(CaretWidth), Carets.DefaultWidth);

    /// <summary>Space between the gutter's edge and the line numbers, and after them.</summary>
    private const double GutterPadLeft = 14;
    private const double GutterPadRight = 22;
    /// <summary>The room between the gutter and the text, the theme's <c>Passenger.EditorTextPadding</c>.</summary>
    private double TextPadLeft => palette.TextPadding;

    /// <summary>Drawn by the host's ScrollBar theme; "stripe" marks the bar that carries the error stripe.</summary>
    private readonly ScrollBar vertical = new() { Orientation = Orientation.Vertical, AllowAutoHide = false, Classes = { StyleClasses.Stripe } };
    private readonly ScrollBar horizontal = new() { Orientation = Orientation.Horizontal, AllowAutoHide = true };
    private readonly DispatcherTimer blink;
    private TextDocument document = new();
    private SelectionSet selections = SelectionSet.Single(0);

    /// <summary>The selections Select Next Occurrence took from carets' words, while they stand: its next copies, and
    /// Select All's, are whole words. Any other change of the selections is a set of its own, ending this.</summary>
    private SelectionSet? wordOccurrences;

    /// <summary>The text the carets are offsets in: the document's, but while a change is told to those who heard of it
    /// before this editor carried its carets through it (mid-edit, or someone else's edit).</summary>
    private TextSnapshot caretsText;
    private IHighlighter? highlighter;
    private Vector scroll;
    private double widestLine;

    /// <summary>Whether the text changed since the last frame, whose lines then set the horizontal extent afresh.</summary>
    private bool widestStale;
    private bool caretOn = true;
    private bool updatingBars;
    private bool editing;
    /// <summary>A GoTo waiting for layout: the place it goes to at its start, and the range it brings across
    /// (<see cref="GoTo(TextRange)"/>; empty for a place alone).</summary>
    private TextRange? pendingGoTo;

    /// <summary>Where <see cref="GoTo(TextPosition)"/> last put the caret on screen: in which text, the caret, the view's top it went from,
    /// its top since, whether the jump left the view still (<see cref="PlaceFor"/>), and the caret's row then.</summary>
    private (TextSnapshot Text, int Caret, double From, double Top, bool Still, int Row)? placed;
    private bool pendingEnd;
    private bool ligatures;
    private Metrics metrics;
    private Palette palette;
    private bool rainbowBraces = true;
    private IndentOptions indent = new();
    private (TextRunProperties Value, TextRunProperties Error, TextRunProperties Changed) annotationRuns;

    public CodeEditor()
    {
        // An editor belongs to the thread it is made on: made on another than the window's, its every change would throw.
        Dispatcher.UIThread.VerifyAccess();
        Focusable = true;
        ClipToBounds = true;
        Cursor = IbeamCursor;
        stripe = new ErrorStripe(this);
        codeMap = new CodeMap(this) { IsVisible = false };
        sticky = new StickyRows(this);
        overlay = new Painted(DrawOverlay);
        activeGuide = new Painted(DrawActiveGuide);
        rulerBelow = new Painted(DrawRulerBelow);
        prepareFrame = _ => PrepareFrame();
        WheelZoom.Over(this, () => ZoomsWithWheel, points => ZoomRequested?.Invoke(this, points));
        AddLayers();
        VisualChildren.Add(vertical);
        VisualChildren.Add(horizontal);
        VisualChildren.Add(stripe);
        VisualChildren.Add(codeMap);
        LogicalChildren.Add(vertical);
        LogicalChildren.Add(horizontal);
        LogicalChildren.Add(stripe);
        LogicalChildren.Add(codeMap);
        vertical.PropertyChanged += OnScrollBarChanged;
        horizontal.PropertyChanged += OnScrollBarChanged;
        // Started only while focused: a timer running holds the editor, and all it shows, from the dispatcher.
        blink = new DispatcherTimer(DispatcherPriority.Background) { Interval = CaretBlink.Default.Shown };
        blink.Tick += (_, _) =>
        {
            caretOn = !caretOn;
            Blinks++;
            blink.Interval = CaretBlink.While(caretOn);
            RedrawOverlay();
        };
        decorations = new DocumentDecorations(document);
        ownsDecorations = true;
        decorations.Changed += OnDecorationsChanged;
        document.ChangedFirst += OnChangedFirst;
        document.Changed += OnDocumentChanged;
        caretsText = document.Snapshot;
        // Dark or light, or a theme or colour scheme laid over the application's resources (Settings), changes the brushes.
        Tokens.Follow(this, () =>
        {
            if (palette is not { } shown || !Palette.From(this).SameAs(shown) || GutterBrushesChanged())
            {
                RefreshStyle();
            }
        });
        AddHandler(TextInputMethodClientRequestedEvent, (_, e) => e.Client = InputMethod);
        metrics = Metrics.Measure(Typeface, FontSize, LineSpacing);
        palette = Palette.Default;
        numberRuns = (
            RunWith(palette.LineNumberCurrent),
            RunWith(palette.LineNumber));
        annotationRuns = (ItalicRunWith(palette.Annotation), ItalicRunWith(palette.Error), ItalicRunWith(palette.ChangedValue));
        CodeFonts.Follow(this, FontFamilyProperty);
        Carets.FollowBlink(this, CaretBlinkProperty);
        Carets.FollowWidth(this, CaretWidthProperty);
    }

    /// <summary>Raised when the view scrolls, and when the rows under it move with the view kept on them
    /// (<see cref="RowsMoved"/>).</summary>
    public event EventHandler? ScrollChanged;

    /// <summary>Text this editor put on the clipboard (a copy, a cut, Vim's yank), and whether it was whole lines.</summary>
    public event EventHandler<CopiedText>? Copied;

    /// <summary>Raised when any caret or selection changes, by an edit or a move.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>A press on the text whose gesture the keymap gives an action not the editor's own (Cmd+click's): the caret
    /// is put at the press first, for the host to run the action there.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>What runs a click whose gesture also starts a drag, let go where it was pressed (Alt-click beside Alt-drag's
    /// column), given the selection the press fell inside, else the caret at the press: true where the host ran the action,
    /// false where it cannot run there, the press then the start of a column, as its drag leaves it.</summary>
    public Func<string, bool>? ClickRuns { get; set; }

    /// <summary>The pointer has rested on the text: the offset under it and where it is, for a hover
    /// card. Raised once per rest; moving off clears it (<see cref="HoverEnded"/>).</summary>
    public event EventHandler<HoverEventArgs>? Hovered;

    public event EventHandler? HoverEnded;

    /// <summary>The pointer has rested on the gutter beside a line (from zero): where it is, for the card of what the
    /// gutter shows there. Raised once per rest; moving off clears it (<see cref="HoverEnded"/>).</summary>
    public event EventHandler<GutterClick>? GutterHovered;

    /// <summary>The context menu is asked for: by a right-click on the text, at its point, or from the keyboard (the menu
    /// key, Shift+F10), with no point, at the caret.</summary>
    public event EventHandler<Point?>? ContextMenuRequested;

    /// <summary>Asks for the context menu at the caret, as the keyboard's menu key does.</summary>
    public void RequestContextMenu() => ContextMenuRequested?.Invoke(this, null);

    /// <summary>Text arrived from the keyboard and was typed into the document, so completion and
    /// signature help can decide whether to open.</summary>
    public event EventHandler<string>? Typed;

    /// <summary>What is drawn on the text shown: the document's own when the host gave them with it (<see cref="Show"/>), so
    /// every editor of the document reads the same, else this editor's for the text it was given.</summary>
    public DocumentDecorations Decorations => decorations;

    private DocumentDecorations decorations;

    /// <summary>Whether <see cref="decorations"/> were made for this editor alone, let go of with the text.</summary>
    private bool ownsDecorations;

    /// <summary>The markers drawn over the text (sorted), from the language service, carried with the text.</summary>
    public MarkerList Markers => decorations.Markers;

    public void SetMarkers(IReadOnlyList<Marker> markers) => decorations.SetMarkers(markers);

    /// <summary>The lines that differ from another text, from the host: on the error stripe, and with
    /// <see cref="ChangeBackgrounds"/> as the lines' tints.</summary>
    public IReadOnlyList<ChangeMark> ChangeMarks => decorations.ChangeMarks;

    public void SetChangeMarks(IReadOnlyList<ChangeMark> marks) => decorations.SetChangeMarks(marks);

    private readonly AnchoredList<InlineChange> inlineChanges = new(c => c.Range, (c, range) => c with { Range = range });

    /// <summary>The words that changed inside changed lines (sorted), drawn over the lines' tint in a stronger colour; they
    /// move with edits until the host sets them again. This editor's own, as what a diff's side or a change's popup marks.</summary>
    public IReadOnlyList<InlineChange> InlineChanges => inlineChanges.Items;

    public void SetInlineChanges(IReadOnlyList<InlineChange> changes)
    {
        if (changes.Count == 0 && inlineChanges.Count == 0)
        {
            return;
        }
        inlineChanges.Set(document, [.. changes.OrderBy(c => c.Range.Start)]);
        RedrawChanged();
    }

    /// <summary>The bookmarked lines, marked on the error stripe.</summary>
    public IReadOnlyList<int> Bookmarks => decorations.Bookmarks;

    public void SetBookmarks(IReadOnlyList<int> lines) => decorations.SetBookmarks(lines);

    /// <summary>Whether the change marks tint whole lines; a mark with no lines is then a rule between two.</summary>
    public bool ChangeBackgrounds { get; set; }

    /// <summary>Whether the caret's line is drawn on a ground of its own while nothing is selected.</summary>
    public bool MarksCaretLine
    {
        get => marksCaretLine;
        set
        {
            if (value != marksCaretLine)
            {
                marksCaretLine = value;
                RedrawChanged();
            }
        }
    }

    private bool marksCaretLine = true;

    /// <summary>Text after lines' code, from the host.</summary>
    public IReadOnlyList<LineAnnotation> LineAnnotations => decorations.LineAnnotations;

    public void SetLineAnnotations(IReadOnlyList<LineAnnotation> annotations) => decorations.SetLineAnnotations(annotations);

    /// <summary>The ranges drawn faded (<see cref="DocumentDecorations.Faded"/>).</summary>
    public IReadOnlyList<TextRange> Faded => decorations.Faded;

    /// <summary>Reads decorations other than the ones shown, letting go of those if they were this editor's alone, and draws
    /// what they hold.</summary>
    private void Decorate(DocumentDecorations shown, bool owned)
    {
        if (!ReferenceEquals(shown, decorations))
        {
            decorations.Changed -= OnDecorationsChanged;
            if (ownsDecorations)
            {
                decorations.Release();
            }
            decorations = shown;
            decorations.Changed += OnDecorationsChanged;
            ForgetLinks();
            ForgetRowsAbove();
        }
        ownsDecorations = owned;
        wrappedHints = decorations.InlayHints;
        stripeBuild = null;
    }

    /// <summary>Draws what the decorations were set to: lines with hints drawn otherwise wrapped again, the rows of other
    /// folds and rows above lines, which keep the view's place (<see cref="KeepPlace"/>).</summary>
    private void OnDecorationsChanged(object? sender, DecorationKind kind)
    {
        if (wrapsShortOfFoldLabels && kind is DecorationKind.Folds or DecorationKind.Annotations)
        {
            FollowFoldLabelRoom();
        }
        switch (kind)
        {
            case DecorationKind.RowsAbove:
                rowShape++;
                KeepPlace();
                FollowInputMethod();
                break;
            case DecorationKind.InlayHints:
                HintList before = wrappedHints;
                wrappedHints = decorations.InlayHints;
                FollowHints(before, wrappedHints);
                FollowInputMethod();
                break;
            case DecorationKind.Folds:
                HideFoldPreview();
                if (!foldingHere)
                {
                    KeepPlace();
                }
                UpdateScrollBars();
                ScrollWithinRows();
                FollowInputMethod();
                break;
        }
        if (kind == DecorationKind.Links)
        {
            ForgetLinks();
        }
        // The gutter's columns read change marks and bookmarks; a fold moves rows; a row's key holds no address found in it.
        if (kind is DecorationKind.ChangeMarks or DecorationKind.Bookmarks or DecorationKind.Folds or DecorationKind.Links)
        {
            Redraw();
        }
        else
        {
            RedrawChanged();
        }
    }

    /// <summary>A press on the gutter at a line (from zero) that none of its columns took: the host's. With a handler, a
    /// click there no longer selects the line.</summary>
    public event EventHandler<GutterClick>? GutterClicked;

    /// <summary>Where a line's number is drawn, in the editor's coordinates: what a popup about the line is placed beside.</summary>
    public Point GutterPoint(int line) => new(GutterWidth, TopOf(line) + metrics.LineHeight - scroll.Y);

    /// <summary>Where a line's rows begin and end down the editor, in its coordinates: what a popup about the line stands clear of.</summary>
    public (double Top, double Foot) SpanOf(int line) => (TopOf(line) - scroll.Y, BottomOf(line) - scroll.Y);

    /// <summary>The middle of a host's column of the gutter at a line, in the editor's coordinates: where a click on what
    /// it draws there lands.</summary>
    public Point GutterColumnPoint(IGutterColumn column, int line)
    {
        (double left, double width) = StripOf(column);
        return new Point(left + (width / 2), TopOf(line) - scroll.Y + (metrics.LineHeight / 2));
    }

    /// <summary>The middle of a fold's chevron at a line, in the editor's coordinates.</summary>
    public Point FoldPoint(int line) => new(GutterWidth - (FoldWidth / 2), TopOf(line) - scroll.Y + (metrics.LineHeight / 2));

    /// <summary>Whether a point (in the editor's coordinates) is on a host's column of the gutter.</summary>
    public bool IsOnGutterColumn(IGutterColumn column, Point at)
    {
        (double left, double width) = StripOf(column);
        return ShowsNumbers && at.X >= left && at.X < left + width;
    }

    /// <summary>The markers at an offset, for a tooltip.</summary>
    public IEnumerable<Marker> MarkersAt(int offset) =>
        Markers.Where(m => m.Range.Start <= offset && (offset < m.Range.End || (m.Range.Length == 0 && offset == m.Range.Start)));

    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    /// <summary>How the caret blinks while the editor has the keys: the one in force (<see cref="Carets"/>) unless given.</summary>
    public CaretBlink CaretBlink
    {
        get => GetValue(CaretBlinkProperty);
        set => SetValue(CaretBlinkProperty, value);
    }

    /// <summary>Whether what the editor fades eases (<see cref="EasesProperty"/>).</summary>
    public bool Eases
    {
        get => GetValue(EasesProperty);
        set => SetValue(EasesProperty, value);
    }

    /// <summary>The line caret's width: the one in force (<see cref="Carets"/>) unless given.</summary>
    public double CaretWidth
    {
        get => GetValue(CaretWidthProperty);
        set => SetValue(CaretWidthProperty, value);
    }

    public double LineSpacing
    {
        get => GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    public FontFamily FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    /// <summary>How Enter, Tab, Shift+Tab, Backspace and a paste indent, and how wide a tab is drawn.</summary>
    public IndentOptions Indent
    {
        get => indent;
        set
        {
            bool redraw = value.TabWidth != indent.TabWidth;
            indent = value;
            if (redraw)
            {
                RefreshStyle();
            }
        }
    }

    /// <summary>Whether a pasted block takes the document's indentation; off where indentation is the text's own (Markdown's
    /// code blocks, plain text).</summary>
    public bool ReindentsPaste { get; set; } = true;

    /// <summary>Whether a pasted block's lines move to the level it lands on.</summary>
    public bool MovesPaste { get; set; } = true;

    /// <summary>What strings hold of the white space beginning the lines of what was just pasted from one offset to another, as the
    /// host tells of the file shown: it stays as it was copied.</summary>
    public Func<int, int, PastedStrings?>? StringsOfPaste { get; set; }

    /// <summary>A block with no indentation of its own was pasted, now at the level it lands on: its range, for the host to lay
    /// out by its language's rules, joined to that step of Undo (<see cref="FormatPasted"/>).</summary>
    public event EventHandler<TextRange>? PastedFlat;

    /// <summary>Whether brackets take a colour by their depth (rainbow braces), or the text's.</summary>
    public bool RainbowBraces
    {
        get => rainbowBraces;
        set
        {
            if (rainbowBraces != value)
            {
                rainbowBraces = value;
                RefreshStyle();
            }
        }
    }

    /// <summary>Whether the font may join characters into ligatures (=> drawn as one arrow); off by default, so every
    /// character stays the one typed.</summary>
    public bool Ligatures
    {
        get => ligatures;
        set
        {
            if (ligatures != value)
            {
                ligatures = value;
                RefreshStyle();
            }
        }
    }

    public WordStop WordStop { get; set; } = OperatingSystem.IsMacOS() ? WordStop.End : WordStop.Start;

    /// <summary>What a line comment starts with in this document's language, or null for none.</summary>
    public string? LineCommentPrefix { get; set; } = "//";

    /// <summary>What a block comment starts and ends with in this document's language, or null for none. A language with
    /// no line comment comments a line with it.</summary>
    public (string Start, string End)? BlockComment { get; set; } = ("/*", "*/");

    /// <summary>Which markup this document's language is, whose tags Enter's indentation follows; none for code.</summary>
    public MarkupKind Markup { get; set; }

    /// <summary>Whether typing in <see cref="Markup"/> completes end tags: a start tag's '>' writes its end tag after the
    /// caret, and "&lt;/" the open element's name (<see cref="TextEditing.CloseTag"/>), each a step of Undo of its own.</summary>
    public bool ClosesTags { get; set; } = true;

    public bool IsReadOnly { get; set; }

    /// <summary>Why the text refuses changes while <see cref="IsReadOnly"/>, in the host's words, which Vim mode says as it
    /// refuses one; null for none.</summary>
    public Words? ReadOnlyWhy { get; set; }

    /// <summary>Raised from the editor, bubbling to its window, as it refuses text typed while <see cref="IsReadOnly"/> (a
    /// key's, an input method's), so the host says <see cref="ReadOnlyWhy"/> as it does for a key changing the
    /// text.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> TypingRefusedEvent =
        RoutedEvent.Register<CodeEditor, RoutedEventArgs>("TypingRefused", RoutingStrategies.Bubble);

    /// <summary>How the gutter numbers the lines; a console's output goes without numbers or gutter.</summary>
    public LineNumbering LineNumbers
    {
        get => lineNumbers;
        set
        {
            if (lineNumbers == value)
            {
                return;
            }
            // Off and on change the gutter's width; on and relative only the numbers drawn.
            if ((lineNumbers == LineNumbering.Off) != (value == LineNumbering.Off))
            {
                InvalidateArrange();
            }
            lineNumbers = value;
            Redraw();
        }
    }

    private LineNumbering lineNumbers = LineNumbering.On;

    /// <summary>Whether the gutter shows, its numbers with it.</summary>
    private bool ShowsNumbers => lineNumbers != LineNumbering.Off;

    /// <summary>Whether the scroll bars show when there is more to see; a few lines shown as a picture of a place go
    /// without, a long line cut at the edge.</summary>
    public bool ShowScrollBars { get; set; } = true;

    /// <summary>Whether the view scrolls on until the last line stands at its top, which leaves room below the end of a text
    /// being written; one only read (a console's output) stops with its last line at the bottom, and doesn't scroll while all
    /// of it fits.</summary>
    public bool ScrollsPastEnd { get; init; } = true;

    /// <summary>How far the view scrolls down in place of its own end (<see cref="ScrollsPastEnd"/>), as whoever keeps
    /// several views level says for each; null for its own.</summary>
    public Func<double>? ScrollsDownTo { get; set; }

    /// <summary>What <see cref="ScrollsDownTo"/> says has changed: the view is brought back within it, and its bar follows.</summary>
    public void ScrollEndMoved()
    {
        if (scroll.Y > MaxScrollY)
        {
            ScrollTo(scroll);
        }
        else
        {
            UpdateScrollBars();
        }
    }

    /// <summary>Scrolls so the last line sits at the bottom of the view, as output follows its end; not yet laid out (a
    /// console written to while its window is hidden), once it is.</summary>
    public void ScrollToEnd()
    {
        if (Bounds.Height <= 0)
        {
            pendingEnd = true;
            return;
        }
        ScrollTo(new Vector(0, LastAtFoot));
    }

    /// <summary>Whether the last line is in the view, or the view isn't laid out yet.</summary>
    public bool StandsAtEnd => Bounds.Height <= 0 || pendingEnd || scroll.Y > LastAtFoot - metrics.LineHeight;

    /// <summary>The view's top that puts the last line at the bottom, clear of the sideways bar drawn over the view's foot;
    /// zero where the text fits.</summary>
    public double LastAtFoot => Math.Max(0, (RowCount * metrics.LineHeight) - Viewport.Height + horizontal.DesiredSize.Height);

    /// <summary>The keymap whose gestures of the mouse pressed on an editor's text run, the window's in force: set on a
    /// window, every editor there follows it, unless it has a <see cref="Keymap"/> of its own.</summary>
    public static readonly AttachedProperty<Func<Keymap>?> GesturesProperty =
        AvaloniaProperty.RegisterAttached<CodeEditor, AvaloniaObject, Func<Keymap>?>("Gestures", inherits: true);

    public static Func<Keymap>? GetGestures(AvaloniaObject host) => host.GetValue(GesturesProperty);

    public static void SetGestures(AvaloniaObject host, Func<Keymap>? gestures) => host.SetValue(GesturesProperty, gestures);

    /// <summary>When set, the editor resolves its own key presses and gestures; an IDE leaves it null and sends actions in
    /// through <see cref="TryExecute"/> from one window-wide keymap, whose gestures it gives (<see cref="GesturesProperty"/>).</summary>
    public Keymap? Keymap
    {
        get => ownKeys?.Keymap;
        set => ownKeys = value is null ? null : new KeymapDispatcher(value);
    }

    /// <summary>The text shown, with decorations of this editor's own; <see cref="Show"/> shows a document's own.</summary>
    public TextDocument Document
    {
        get => document;
        set => ShowText(value, null);
    }

    private void ShowText(TextDocument value, DocumentDecorations? shared)
    {
        VerifyAccess();
        value.HoldToThread();
        KeepWraps();
        StopWrapping();
        document.ChangedFirst -= OnChangedFirst;
        document.Changed -= OnDocumentChanged;
        ForgetSplitBlocks();
        ForgetTypedClosers();
        guides.Forget();
        sought.Forget();
        caretSeen = false;
        document = value;
        document.ChangedFirst += OnChangedFirst;
        document.Changed += OnDocumentChanged;
        lineShape++;
        codeMap.Forget();
        // A template's places, a composition, a GoTo waiting for layout and the folds are offsets in the text left behind.
        EndSnippet();
        CancelChoices();
        pendingGoTo = null;
        placed = null;
        usages.Clear();
        UsagesKept = false;
        inlineChanges.Clear();
        highlights.Clear();
        hovered.Release();
        pressed.Release();
        HideFoldPreview();
        Decorate(shared ?? new DocumentDecorations(value), owned: shared is null);
        EndComposition();
        selections = SelectionSet.Single(0);
        caretsText = value.Snapshot;
        leaning = [];
        wrapLeaning = [];
        nextWrapLeaning = null;
        wraps = KeptWraps(value.Snapshot);
        rowMap = null;
        awaitedY = null;
        scroll = default;
        widestLine = 0;
        measuredWidth = 0;
        ForgetLines();
        InvalidateArrange();
        Redraw();
        FollowInputMethod();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public IHighlighter? Highlighter
    {
        get => highlighter;
        set
        {
            if (highlighter is not null)
            {
                highlighter.Changed -= OnHighlighterChanged;
            }
            highlighter = value;
            if (highlighter is not null)
            {
                highlighter.Changed += OnHighlighterChanged;
            }
            toldShowing = null;
            colouring++;
            guides.Forget();
            sought.Forget();
            codeMap.Forget();
            Redraw();
        }
    }

    public SelectionSet Selections
    {
        get => selections;
        set => SetSelections(value, reveal: true);
    }

    /// <summary>The primary caret's line and column, both from zero.</summary>
    public TextPosition CaretPosition => document.Snapshot.GetPosition(selections.Primary.Caret);

    public Vector ScrollOffset => scroll;

    public double LineHeight => metrics.LineHeight;

    private Typeface Typeface => new(FontFamily);

    private double GutterWidth => ShowsNumbers ? NumbersRight + columnRoom.Right + FoldWidth : 4;

    /// <summary>Where the line numbers end: past the columns left of them and the numbers' widest.</summary>
    private double NumbersRight => columnRoom.Left + (Math.Max(2, Digits(document.Snapshot.LineCount)) * metrics.CharWidth);

    private double TextLeft => GutterWidth + TextPadLeft;

    private Size Viewport => new(Math.Max(0, Bounds.Width - GutterWidth), Bounds.Height);

    /// <summary>Puts the primary caret at a line and column (from zero) and scrolls only as far as the place needs
    /// (<see cref="PlaceFor"/>), as every jump does: opening a file at a position, a declaration, a link, a search's match, a
    /// debugger's stop.</summary>
    public void GoTo(TextPosition position)
    {
        int offset = document.Snapshot.GetOffset(position);
        SetSelections(SelectionSet.Single(offset), reveal: false);
        ScrollToPlace(offset);
        WentTo?.Invoke(this, offset);
    }

    /// <summary>How many characters of what leads to a range a jump to it shows before it, where it brings it across.</summary>
    private const int LeadIn = 16;

    /// <summary>Goes to a range's start as <see cref="GoTo(TextPosition)"/> does, the whole range in sight where it fits the
    /// view's width: one that would end past the view's right edge is brought across to stand a little in from its left,
    /// what leads to it before it, as a match far along a long line is shown.</summary>
    public void GoTo(TextRange range)
    {
        GoTo(document.Snapshot.GetPosition(range.Start));
        if (pendingGoTo is not null)
        {
            pendingGoTo = range;
            return;
        }
        BringAcross(range);
    }

    /// <summary>How long the lines a link named stay marked.</summary>
    private static readonly TimeSpan ShownLinesMarked = TimeSpan.FromSeconds(3);

    /// <summary>The lines a link named, marked for a moment as the caret's line is; null for none.</summary>
    private (int First, int Last)? shownLines;

    private DispatcherTimer? shownLinesEnd;

    /// <summary>The lines marked as a link's, while they are (<see cref="ShowLines"/>).</summary>
    public (int First, int Last)? ShownLines => shownLines;

    /// <summary>After a jump to a link's first line: as many of the lines to its last as fit brought into view, the first never out
    /// of it, and all of them marked for a moment, without a selection that typing would replace; an edit ends the mark.</summary>
    public void ShowLines(int first, int last)
    {
        last = Math.Min(last, document.Snapshot.LineCount - 1);
        if (last <= first)
        {
            return;
        }
        shownLines = (first, last);
        shownLinesEnd ??= new DispatcherTimer(ShownLinesMarked, DispatcherPriority.Background, (_, _) => LetGoOfShownLines());
        shownLinesEnd.Stop();
        shownLinesEnd.Start();
        if (pendingGoTo is null)
        {
            BringLines(first, last);
        }
        RedrawChanged();
    }

    private void LetGoOfShownLines()
    {
        shownLinesEnd?.Stop();
        if (shownLines is not null)
        {
            shownLines = null;
            RedrawChanged();
        }
    }

    /// <summary>Scrolls down until the last line's end is in sight, or the first is the first one seen.</summary>
    private void BringLines(int first, int last)
    {
        TextSnapshot text = document.Snapshot;
        int from = text.GetLineStart(first);
        int end = text.GetLine(last).End;
        double top = RowOfOffset(text, from, LeansBack(from)).Row * metrics.LineHeight;
        double foot = (RowOfOffset(text, end, LeansBack(end)).Row + 1) * metrics.LineHeight;
        double y = Math.Min(foot - (Viewport.Height - horizontal.DesiredSize.Height), top);
        Span<int> lines = stackalloc int[MostStickyLines];
        // The headings pinned over the view's first rows would stand on the first line.
        y = Math.Min(y, top - (StickyAt(y, lines) * metrics.LineHeight));
        if (y > scroll.Y)
        {
            ScrollTo(new Vector(scroll.X, y));
        }
    }

    /// <summary>Scrolls a range that would end past the view's right edge across, to stand <see cref="LeadIn"/> characters in
    /// from its left, or as far as its line's end lets it; one in sight stays where it is.</summary>
    public void BringAcross(TextRange range)
    {
        TextSnapshot text = document.Snapshot;
        double width = Viewport.Width - TextPadLeft - RightRoom;
        if (range.Length == 0 || Bounds.Width <= 0 || Place(text, range.End, LeansBack(range.End)).X <= scroll.X + width)
        {
            return;
        }
        double last = ReachAcross(text.GetLineFromOffset(range.End));
        double start = Place(text, range.Start, LeansBack(range.Start)).X;
        ScrollTo(new Vector(Math.Max(0, Math.Min(start - (LeadIn * metrics.CharWidth), last + (metrics.CharWidth * 4) - width)), scroll.Y));
    }

    /// <summary>Has the view scroll across as far as a line runs, drawn yet or not: where the line ends, across.</summary>
    public double ReachAcross(int line)
    {
        TextSnapshot text = document.Snapshot;
        int end = text.GetLineStart(line) + text.GetLine(line).Length;
        double last = Place(text, end, LeansBack(end)).X;
        widestLine = Math.Max(widestLine, last);
        return last;
    }

    /// <summary>Raised as <see cref="GoTo(TextPosition)"/> takes the caret to a place, with its offset, for a view laid over the text to
    /// show that place too.</summary>
    public event EventHandler<int>? WentTo;

    /// <summary>The rows a place a jump leaves the view still for stands clear of the view's top and foot, where there is
    /// text beyond them.</summary>
    private const int StillMargin = 2;

    /// <summary>Whether an offset's row stands in a view whose top is at <paramref name="top"/>, clear of the lines pinned
    /// there and of its edges by <see cref="StillMargin"/> rows (fewer in a view too short for them).</summary>
    private bool StandsInView(int offset, double top)
    {
        if (Bounds.Height <= 0 || pendingGoTo is not null || awaitedY is not null)
        {
            return false;
        }
        double row = RowOfOffset(document.Snapshot, offset, LeansBack(offset)).Row * metrics.LineHeight;
        double usable = Viewport.Height - horizontal.DesiredSize.Height;
        Span<int> lines = stackalloc int[MostStickyLines];
        double pinned = StickyAt(top, lines) * metrics.LineHeight;
        double margin = Math.Min(StillMargin * metrics.LineHeight, Math.Max(0, (usable - pinned - metrics.LineHeight) / 2));
        double above = pinned + (top > 0 ? margin : 0);
        double below = top < MaxScrollY ? margin : 0;
        return row >= top + above && row + metrics.LineHeight <= top + usable - below;
    }

    /// <summary>Where the view's top goes for a jump to an offset from a view whose top stood at <paramref name="from"/>, and
    /// whether that leaves the view still: a text that fits the view at its top, its first line whole under what stands above
    /// it (a diff's header); a place that already stands in the view, clear of its edges, where it is; elsewhere the place a
    /// third of the way down (<see cref="ThirdDown"/>).</summary>
    private (double Top, bool Still) PlaceFor(int offset, double from) =>
        Fits ? (0, true) : StandsInView(offset, from) ? (from, true) : (ThirdDown(offset), false);

    /// <summary>Whether the text's rows all fit the view, the horizontal scroll bar's room left out.</summary>
    private bool Fits => RowCount * metrics.LineHeight <= Viewport.Height - horizontal.DesiredSize.Height;

    /// <summary>The view's top that puts an offset a third of the way down, never past where the last line stands at the
    /// view's foot.</summary>
    private double ThirdDown(int offset)
    {
        double y = RowOfOffset(document.Snapshot, offset, LeansBack(offset)).Row * metrics.LineHeight;
        double lastAtFoot = Math.Max(0, RowCount * metrics.LineHeight - Viewport.Height);
        return Math.Min(y - Viewport.Height / 3, lastAtFoot);
    }

    /// <summary>Scrolls to show an offset as <see cref="GoTo(TextPosition)"/> does (<see cref="PlaceFor"/>); not laid out yet, the first
    /// arrange does it, leaving the carets as they stand then (a selection made after the GoTo).</summary>
    private void ScrollToPlace(int offset)
    {
        if (Bounds.Height <= 0)
        {
            pendingGoTo = new TextRange(offset, 0);
            return;
        }
        double from = scroll.Y;
        (double top, bool still) = PlaceFor(offset, from);
        ScrollTo(new Vector(scroll.X, top));
        Reveal(offset);
        placed = (document.Snapshot, offset, from, scroll.Y, still, RowOfOffset(document.Snapshot, offset, LeansBack(offset)).Row);
    }

    /// <summary>Rows come or gone (folds landing, rows above lines) that moved the caret's row, while neither the view, the caret
    /// nor the text has moved since a <see cref="GoTo(TextPosition)"/>: a view it left still is placed again as the jump would place it
    /// from where it went from (<see cref="PlaceFor"/>), one it scrolled keeps the caret a third of the way down; else the view's top
    /// line stays, as it does where rows were only said again (a language put in force) in a view resized since the jump.</summary>
    private void KeepPlace()
    {
        RowMap? before = rowMap;
        int row = placed is { } jumped && ReferenceEquals(jumped.Text, document.Snapshot) && Bounds.Height > 0
            ? RowOfOffset(document.Snapshot, jumped.Caret, LeansBack(jumped.Caret)).Row : -1;
        if (placed is not { } at || row < 0 || row == at.Row || at.Caret != selections.Primary.Caret || at.Top != scroll.Y)
        {
            // Asking for the caret's row made the rows anew; the top line is the one it was in those before.
            rowMap = before;
            KeepTopLine(() => { }, onlyMoved: true);
            return;
        }
        double y = Math.Clamp(at.Still ? PlaceFor(at.Caret, at.From).Top : Fits ? 0 : ThirdDown(at.Caret), 0, MaxScrollY);
        placed = at with { Top = y, Row = row };
        scroll = new Vector(scroll.X, y);
        UpdateScrollBars();
        RedrawChanged();
        TellRowsMoved();
    }

    /// <summary>Shows a document with the carets and scroll it was left at, as switching back to a
    /// tab does, its lines wrapped or not as they were (the scroll is in its rows as they were), drawn with its
    /// decorations, which every editor showing it reads, or with ones of this editor's own.</summary>
    public void Show(TextDocument shown, SelectionSet carets, Vector offset, bool wrapped = false, DocumentDecorations? decorated = null)
    {
        LetGoOfShownLines();
        ShowText(shown, decorated);
        softWrap = wrapped;
        if (!wrapped)
        {
            wraps = null;
        }
        // Without its wraps kept, the rows the host kept come once the lines above them are wrapped.
        awaitedY = wrapped && wraps is null && offset.Y > 0 ? offset.Y : null;
        selections = carets.Clamp(shown.Snapshot.Length);
        caretsText = shown.Snapshot;
        leaning = [];
        wrapLeaning = [];
        // Kept for rows the text may no longer have (its file reloaded shorter while its tab was hidden or closed).
        scroll = new Vector(offset.X, WithinRows(offset.Y));
        UpdateScrollBars();
        Redraw();
        FollowInputMethod();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lets go of the text and colours shown, whose changes reach this editor no more, and of all drawn from them,
    /// leaving an empty text until another is shown: a split or a diff that closed is then held by nothing it showed, and
    /// an edit to the file no longer maps its carets or redraws it.</summary>
    public void Detach()
    {
        blink.Stop();
        hover?.Stop();
        Highlighter = null;
        StringsOfPaste = null;
        Document = new TextDocument();
        SetHighlights([], -1);
        SetUsageHighlights([]);
        stripeBuild = null;
        stripeDrawn = default;
    }

    private readonly AnchoredList<TextRange> highlights = new(r => r, (_, range) => range);

    /// <summary>Ranges a search found (sorted), drawn behind the text, the current one stronger; they move with edits until
    /// the search sets them again.</summary>
    public IReadOnlyList<TextRange> Highlights => highlights.Items;

    public int CurrentHighlight { get; private set; } = -1;

    public void SetHighlights(IReadOnlyList<TextRange> ranges, int current)
    {
        highlights.Set(document, ranges);
        CurrentHighlight = current;
        RedrawChanged();
    }

    /// <summary>The caret jumped in the file, leaving a place (the offset given) for the host's history of places: by a jump of
    /// Vim's, by Go to Line, or by a click, a scrollbar's mark, a pinned line or a step of Find that took it <see cref="FarLines"/> off.</summary>
    public event EventHandler<int>? Jumped;

    /// <summary>The most lines apart two places are near: the caret moved no further leaves no place, as an arrow key leaves none.</summary>
    public const int FarLines = 10;

    /// <summary>Tells of the place the caret has left (<see cref="Jumped"/>) where it now stands far from it; whether it does.</summary>
    public bool TellLeft(int from)
    {
        TextSnapshot text = document.Snapshot;
        if (Math.Abs(text.GetLineFromOffset(Math.Min(from, text.Length)) - text.GetLineFromOffset(selections.Primary.Caret)) <= FarLines)
        {
            return false;
        }
        Jumped?.Invoke(this, from);
        return true;
    }

    /// <summary>Goes to a place asked for by its line (<see cref="GoTo(TextPosition)"/>), the place left told of however near.</summary>
    public void JumpTo(TextPosition position)
    {
        int from = selections.Primary.Caret;
        GoTo(position);
        Jumped?.Invoke(this, from);
    }

    /// <summary>Selects a range a step of Find goes to (<see cref="Select"/>), the place it left told of where that is far.</summary>
    public void StepTo(TextRange range)
    {
        int from = selections.Primary.Caret;
        Select(range);
        TellLeft(from);
    }

    /// <summary>Selects a range and scrolls it into view, as finding it does.</summary>
    public void Select(TextRange range)
    {
        SetSelections(SelectionSet.Single(new Selection(range.Start, range.End)), reveal: true);
    }

    /// <summary>Where an offset's caret would stand, as the top of its row, in this control's
    /// coordinates: what a popup anchors to, and where a click lands on that offset.</summary>
    public Point PointOf(int offset)
    {
        (int row, double x) = Place(document.Snapshot, offset, LeansBack(offset));
        return new Point(TextLeft - scroll.X + x, (row * metrics.LineHeight) - scroll.Y);
    }

    /// <summary>How many rows the text takes on screen: its lines less the folded ones, each wrapped line counted for every
    /// row soft wrap makes of it.</summary>
    public int RowsShown => RowCount;

    /// <summary>The first and last lines (from zero) the rows on screen show, for a host that works only on what is seen.</summary>
    public (int First, int Last) LinesShown
    {
        get
        {
            int count = document.Snapshot.LineCount;
            (int firstRow, int lastRow) = RowsInView;
            RowMap rows = Rows;
            return (Math.Clamp(rows.LineOfRow(firstRow).Line, 0, Math.Max(0, count - 1)), Math.Clamp(rows.LineOfRow(lastRow).Line, 0, Math.Max(0, count - 1)));
        }
    }

    /// <summary>Adds the lines (from zero) the rows on screen show, and those of <paramref name="beyond"/> rows either side
    /// of them, to <paramref name="runs"/> as runs of lines one after another, in order: a line a fold hides is in none, for
    /// a host that works only on what is seen.</summary>
    public void AddLinesShown(int beyond, List<(int First, int Last)> runs)
    {
        int count = document.Snapshot.LineCount;
        (int firstRow, int lastRow) = RowsInView;
        RowMap rows = Rows;
        int from = runs.Count;
        int last = Math.Min(lastRow + beyond, rows.Count - 1);
        for (int row = Math.Max(0, firstRow - beyond); row <= last; row++)
        {
            int line = rows.LineOfRow(row).Line;
            if (line >= count || (runs.Count > from && line <= runs[^1].Last))
            {
                continue;
            }
            if (runs.Count > from && line == runs[^1].Last + 1)
            {
                runs[^1] = (runs[^1].First, line);
            }
            else
            {
                runs.Add((line, line));
            }
        }
    }

    /// <summary>The first and last rows (from zero) the view reaches, the last perhaps past the text's.</summary>
    private (int First, int Last) RowsInView
    {
        get
        {
            int first = Math.Max(0, (int)(scroll.Y / metrics.LineHeight));
            return (first, Math.Max(first, (int)((scroll.Y + Math.Max(Bounds.Height, metrics.LineHeight)) / metrics.LineHeight)));
        }
    }

    public void ScrollTo(Vector offset)
    {
        double maxY = MaxScrollY;
        double maxX = MaxScrollX;
        Vector clamped = new(Math.Clamp(offset.X, 0, maxX), Math.Clamp(offset.Y, 0, maxY));
        if (clamped == scroll)
        {
            return;
        }
        viewScrolled |= clamped.Y != scroll.Y;
        scroll = clamped;
        awaitedY = null;
        HideFoldPreview();
        UpdateScrollBars();
        Scrolled();
        FollowInputMethod();
        ScrollChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        vertical.Measure(availableSize);
        horizontal.Measure(availableSize);
        standing.Measure(availableSize);
        sticky.Measure(availableSize);
        double width = double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width;
        double height = double.IsInfinity(availableSize.Height) ? 400 : availableSize.Height;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double barWidth = vertical.DesiredSize.Width;
        double barHeight = horizontal.DesiredSize.Height;
        Rect bar = new(finalSize.Width - barWidth, 0, barWidth, Math.Max(0, finalSize.Height - barHeight));
        vertical.Arrange(bar);
        stripe.Arrange(bar);
        standing.Arrange(new Rect(finalSize));
        sticky.Arrange(new Rect(finalSize));
        ArrangeCodeMap(bar);
        horizontal.Arrange(new Rect(GutterWidth, finalSize.Height - barHeight, Math.Max(0, finalSize.Width - GutterWidth - RightRoom), barHeight));
        UpdateScrollBars();
        if (pendingEnd && finalSize.Height > 0)
        {
            pendingEnd = false;
            Dispatcher.UIThread.Post(ScrollToEnd);
        }
        if (pendingGoTo is { } waiting)
        {
            pendingGoTo = null;
            Dispatcher.UIThread.Post(() =>
            {
                int length = document.Snapshot.Length;
                ScrollToPlace(Math.Min(waiting.Start, length));
                BringAcross(TextRange.FromBounds(Math.Min(waiting.Start, length), Math.Min(waiting.End, length)));
                if (shownLines is { } named)
                {
                    BringLines(named.First, Math.Min(named.Last, document.Snapshot.LineCount - 1));
                }
            });
        }
        // The gutter's width, and with it the caret's x, follows the text's line count and the font.
        FollowInputMethod();
        return finalSize;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FontSizeProperty || change.Property == LineSpacingProperty || change.Property == FontFamilyProperty || change.Property == LetterForms.LanguageProperty)
        {
            // A zoom keeps the line at the top of the view there.
            KeepTopLine(() =>
            {
                metrics = Metrics.Measure(Typeface, FontSize, LineSpacing);
                RefreshStyle();
                foldLabelRoom = wrapsShortOfFoldLabels ? FoldLabelRoom() : 0;
            });
        }
        else if (change.Property == CaretBlinkProperty)
        {
            RestartBlink();
            RedrawOverlay();
        }
        else if (change.Property == CaretWidthProperty)
        {
            RedrawOverlay();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RefreshStyle();
        RestartBlink();
        // A modifier pressed or let go anywhere in the window may begin or end a gesture held over the text of any split.
        keysHeard = TopLevel.GetTopLevel(this);
        keysHeard?.AddHandler(KeyDownEvent, HeardKeys, RoutingStrategies.Tunnel, handledEventsToo: true);
        keysHeard?.AddHandler(KeyUpEvent, HeardKeys, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>The window whose keys the editor hears while it is shown in it.</summary>
    private TopLevel? keysHeard;

    /// <summary>Gone from the screen (its popup, dialog or window closed), it stops its timers, which would hold it from the
    /// dispatcher for as long as they ran.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        blink.Stop();
        hover?.Stop();
        keysHeard?.RemoveHandler(KeyDownEvent, HeardKeys);
        keysHeard?.RemoveHandler(KeyUpEvent, HeardKeys);
        keysHeard = null;
        pointer = null;
        DropReach();
        EndAutoscroll();
        ForgetEndingPress();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        RestartBlink();
        // The selections take the focused look.
        Redraw();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        blink.Stop();
        // A gesture's key let go while another window has the keys goes unheard.
        DropReach();
        EndAutoscroll();
        ownKeys?.Reset();
        document.BreakUndoGroup();
        Redraw();
    }

    /// <summary>A command would have made more carets than <see cref="SelectionSet.MaxCount"/> and made that many at most,
    /// or none: the host says so.</summary>
    public event EventHandler? CaretLimitReached;

    private void SetSelections(SelectionSet value, bool reveal)
    {
        if (value.Count > SelectionSet.MaxCount)
        {
            // From anywhere else (a host's set, a column drag): the most the editor keeps, around the primary.
            int from = Math.Clamp(value.PrimaryIndex - (SelectionSet.MaxCount / 2), 0, value.Count - SelectionSet.MaxCount);
            value = SelectionSet.Create([.. value.Items.Skip(from).Take(SelectionSet.MaxCount)], value.PrimaryIndex - from);
            CaretLimitReached?.Invoke(this, EventArgs.Empty);
        }
        SelectionSet clamped = VimSettled(value.Clamp(document.Snapshot.Length));
        leaning = nextLeaning ?? Emptied(leaning);
        nextLeaning = null;
        wrapLeaning = nextWrapLeaning ?? Emptied(wrapLeaning);
        nextWrapLeaning = null;
        UnfoldAroundCarets(clamped);
        bool changed = !clamped.SameAs(selections) || clamped.PrimaryIndex != selections.PrimaryIndex;
        selections = clamped;
        caretsText = document.Snapshot;
        FollowSplitBlocks();
        FollowTypedClosers();
        CheckSnippet();
        if (reveal)
        {
            Reveal(selections.Primary.Caret);
        }
        RestartBlink();
        RedrawChanged();
        FollowInputMethod();
        if (changed)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A set of places a caret leans at, empty: the one given while it is, as most moves leave it.</summary>
    private static HashSet<int> Emptied(HashSet<int> set) => set.Count == 0 ? set : [];

    /// <summary>Scrolls just enough to show <paramref name="offset"/>, keeping room beside it (<see cref="RoomBeside"/>) and
    /// in Vim mode the rows 'scrolloff' asks for round it (<see cref="RowsKept"/>).</summary>
    private void Reveal(int offset)
    {
        if (Bounds.Height <= 0)
        {
            return;
        }
        TextSnapshot text = document.Snapshot;
        (int row, double caretX) = Place(text, offset, LeansBack(offset));
        double top = row * metrics.LineHeight;
        double y = scroll.Y;
        Size viewport = Viewport;
        double usable = RowsHeight;
        (int above, int below) = RowsKept;
        if (above + below > 0)
        {
            int least = Math.Max(0, row - above);
            int most = Math.Max(row, Math.Min(row + below, LastVimRow(text)));
            if (least * metrics.LineHeight < y + StickyHeight - 0.5)
            {
                y = TopOver(least);
            }
            else if ((most + 1) * metrics.LineHeight > y + usable + 0.5)
            {
                y = ((most + 1) * metrics.LineHeight) - usable;
            }
        }
        else if (top < y || (top < y + (StickyRoom * metrics.LineHeight) && top < y + StickyHeight))
        {
            y = TopShowing(row, text.GetLineFromOffset(offset));
        }
        else if (top + metrics.LineHeight > y + usable)
        {
            y = top + metrics.LineHeight - usable;
        }
        double x = scroll.X;
        (double left, double right) = RoomBeside;
        if (caretX - left < x - (vim is null ? 0 : 0.5))
        {
            x = Math.Max(0, caretX - left);
        }
        else if (caretX + right > x + viewport.Width - TextPadLeft - RightRoom)
        {
            x = caretX + right - (viewport.Width - TextPadLeft - RightRoom);
        }
        widestLine = Math.Max(widestLine, caretX);
        ScrollTo(new Vector(x, y));
        HoldClear(offset);
    }

    private void RestartBlink()
    {
        caretOn = true;
        blink.Stop();
        if (IsFocused && CaretBlink.Blinks)
        {
            blink.Interval = CaretBlink.Shown;
            blink.Start();
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        FollowLineShape(e);
        LetGoOfShownLines();
        guides.Edited(e.Edits.Count > 0 ? e.Edits[0].Start : 0);
        codeMap.Follow(e);
        // What was offered to choose among is the text left behind.
        CancelChoices();
        FollowUsages();
        FollowLinkEdits();
        HideFoldPreview();
        vimView?.Marks.Rebase(e.After, vimView.KeepsFinalLineBreak);
        vimView?.Heard(e, own: followingVim || vim is not { Mode: VimMode.Normal });
        if (!editing)
        {
            leaning = [];
            wrapLeaning = [];
            selections = TextEditing.MapThrough(selections, e.Edits).Clamp(e.After.Length);
            caretsText = e.After;
            FollowInputMethod();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            // Fewer rows may leave the view past the last (another split deleting, the file reloaded shorter).
            ScrollWithinRows();
        }
        widestStale = true;
        if (e.After.LineCount != e.Before.LineCount)
        {
            // An arrange draws the ground again, and the compositor every row: only the gutter's width needs one, the extent none.
            if (ShowsNumbers && Math.Max(2, Digits(e.After.LineCount)) != Math.Max(2, Digits(e.Before.LineCount)))
            {
                InvalidateArrange();
            }
            else
            {
                UpdateScrollBars();
            }
        }
        RedrawChanged();
    }

    private void OnHighlighterChanged(object? sender, EventArgs e)
    {
        if (highlighter is not { KeptColours: true })
        {
            coloursMoved = true;
            TextSnapshot now = document.Snapshot;
            if (highlighter?.ChangedWithin is { } range && !coloursMovedAll && (coloursMovedIn is null || ReferenceEquals(coloursMovedIn, now)))
            {
                coloursMovedWithin = coloursMovedWithin is { } was ? TextRange.FromBounds(Math.Min(was.Start, range.Start), Math.Max(was.End, range.End)) : range;
                coloursMovedIn = now;
            }
            else
            {
                coloursMovedAll = true;
            }
        }
        Dispatcher.UIThread.Post(Recolour);
    }

    /// <summary>Whether the highlighter has been changed since the last <see cref="Recolour"/> without saying it kept every
    /// colour it had given.</summary>
    private bool coloursMoved;

    /// <summary>Where those changes said their colours may differ, in the text they were raised in (<see cref="coloursMovedIn"/>),
    /// unless one did not say (<see cref="coloursMovedAll"/>).</summary>
    private TextRange? coloursMovedWithin;
    private TextSnapshot? coloursMovedIn;
    private bool coloursMovedAll;

    /// <summary>New colours for the same text: the lines are formatted again, each found again if its colours stayed. When
    /// the lines drawn keep every colour they have (a parse that finds what a key carried them to, or that says so), nothing
    /// is drawn again but a bracket pair the parse told anew.</summary>
    private void Recolour()
    {
        if (BracesChanged())
        {
            RedrawChanged();
        }
        bool moved = coloursMoved;
        TextRange? within = coloursMovedAll || !ReferenceEquals(coloursMovedIn, document.Snapshot) ? null : coloursMovedWithin;
        coloursMoved = false;
        coloursMovedWithin = null;
        coloursMovedIn = null;
        coloursMovedAll = false;
        if (!moved)
        {
            return;
        }
        // What the highlighter tells of brackets and strings may have moved with its colours: the guides are read again.
        guides.Recoloured(within?.Start ?? 0);
        sought.Recoloured(within?.Start ?? 0);
        sticky.Recolour();
        if (within is { } range)
        {
            // Only the rows the change reached are made again; the map, showing more lines than the view, paints its own.
            codeMap.Forget(document.Snapshot.GetLineFromOffset(range.Start), document.Snapshot.GetLineFromOffset(Math.Min(range.End, document.Snapshot.Length)));
            RefreshMap();
            if (views.Drop(document.Snapshot, range))
            {
                RedrawChanged();
            }
            return;
        }
        codeMap.Forget();
        RefreshMap();
        if (views.Keep(document.Snapshot, Colours))
        {
            return;
        }
        colouring++;
        RedrawChanged();
    }

    private void OnScrollBarChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (updatingBars || e.Property != RangeBase.ValueProperty)
        {
            return;
        }
        ScrollTo(sender == vertical ? new Vector(scroll.X, vertical.Value) : new Vector(horizontal.Value, scroll.Y));
    }

    private void UpdateScrollBars()
    {
        updatingBars = true;
        Size viewport = Viewport;
        double maxY = MaxScrollY;
        vertical.Maximum = maxY;
        vertical.ViewportSize = viewport.Height;
        vertical.LargeChange = viewport.Height;
        vertical.SmallChange = metrics.LineHeight;
        vertical.Value = scroll.Y;
        // The stripe is its track, so it stays with nothing to scroll; with soft wrap too, so the wrap width never shifts.
        vertical.IsVisible = ShowScrollBars && (showErrorStripe || softWrap || RowCount * metrics.LineHeight > viewport.Height);
        double maxX = MaxScrollX;
        horizontal.Maximum = maxX;
        horizontal.ViewportSize = viewport.Width - MapRoom;
        horizontal.LargeChange = viewport.Width;
        horizontal.SmallChange = metrics.CharWidth * 4;
        horizontal.Value = scroll.X;
        horizontal.IsVisible = ShowScrollBars && maxX > 0;
        updatingBars = false;
    }

    /// <summary>How far the view scrolls down: to where the last row stands at its top, or at its bottom
    /// (<see cref="ScrollsPastEnd"/>), or as far as <see cref="ScrollsDownTo"/> says.</summary>
    private double MaxScrollY => ScrollsDownTo is { } end ? Math.Max(0, end()) : ScrollsPastEnd ? Math.Max(0, (RowCount - 1) * metrics.LineHeight) : LastAtFoot;

    /// <summary>A scroll's height brought within the rows: from past the last, to where the last stands at the view's foot,
    /// so as many show as fit; as it is while soft wrap waits for the width that makes them.</summary>
    private double WithinRows(double y)
    {
        double max = softWrap && Wraps is null ? y : MaxScrollY;
        return y <= max ? y : Math.Min(max, Math.Max(0, (RowCount * metrics.LineHeight) - Viewport.Height));
    }

    /// <summary>Brings the view back within the rows once they are fewer (a shorter text, lines folded): past the last row
    /// it would draw nothing, not even the gutter, until scrolled.</summary>
    private void ScrollWithinRows()
    {
        double y = WithinRows(scroll.Y);
        if (y < scroll.Y)
        {
            ScrollTo(new Vector(scroll.X, y));
        }
    }

    /// <summary>How far the view scrolls sideways: to the widest line drawn and a little more, or nowhere while the lines
    /// wrap to the view.</summary>
    private double MaxScrollX => softWrap && Wraps is not null ? 0 : Math.Max(0, widestLine + TextPadLeft + metrics.CharWidth * 4 - Viewport.Width + MapRoom);

    private void RefreshStyle()
    {
        // The font and the tab are what the wraps measured with.
        look++;
        Restyles++;
        palette = Palette.From(this);
        hintRun = null;
        runProperties.Clear();
        runLooks.Clear();
        controlMarks = null;
        numberRuns = (
            RunWith(palette.LineNumberCurrent),
            RunWith(palette.LineNumber));
        annotationRuns = (ItalicRunWith(palette.Annotation), ItalicRunWith(palette.Error), ItalicRunWith(palette.ChangedValue));
        ForgetGutterLook();
        ForgetLines();
        // The stripe and the map paint with the palette too, so they are drawn again with the next frame.
        stripeDrawn = default;
        codeMap.Forget();
        InvalidateArrange();
        Redraw();
    }

    private static int Digits(int value) => value < 10 ? 1 : (int)Math.Floor(Math.Log10(value)) + 1;

    /// <summary>A monospaced font's line height at a size and the width of a character, measured over ten as a line of the
    /// editor is laid out: the cell the editor's columns and the terminal's take.</summary>
    public static (double LineHeight, double CharWidth) MeasureFont(Typeface typeface, double fontSize)
    {
        GenericTextRunProperties props = new(typeface, fontSize);
        using TextLine probe = TextFormatter.Current.FormatLine(
            new SingleRun("MMMMMMMMMM", props), 0, double.PositiveInfinity, new LineProperties(props, 4))!;
        return (probe.Height, probe.WidthIncludingTrailingWhitespace / 10);
    }

    /// <summary>The font's measures at a size: the height of a line and the width of a character,
    /// both whole pixels so lines and columns land on the pixel grid.</summary>
    private readonly record struct Metrics(double LineHeight, double CharWidth, double FontSize)
    {
        public static Metrics Measure(Typeface typeface, double fontSize, double spacing)
        {
            (double height, double charWidth) = MeasureFont(typeface, fontSize);
            return new Metrics(Math.Ceiling(height * spacing), charWidth, fontSize);
        }
    }
}
