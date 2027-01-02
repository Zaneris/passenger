using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Fonts.Tables.Cmap;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Terminal;

/// <summary>Draws a <see cref="TerminalSession"/>'s screen in the editor's font and sends it the keys: xterm's
/// encodings for every key (the arrows' application forms when a program asks), or the kitty keyboard protocol's once a
/// program asks for it (<see cref="TerminalKeys"/>), what an input method composes once it commits it (drawn at the
/// cursor until then), the clipboard on Cmd+C and Cmd+V (Ctrl+Shift+C and V, or Ctrl+C with a selection, elsewhere), a
/// drag to select and a double-click for a word, the wheel through the scrollback (or to the program, when it asked for
/// the mouse). The size follows the control's, in whole cells. Web addresses and stack frames are drawn as links, opened
/// by a click (one that drags selects instead); file paths are drawn as text, underlined faintly under the pointer and as
/// links while Cmd (Ctrl elsewhere) is held. Cmd+click (Ctrl+click) opens either.</summary>
public sealed partial class TerminalView : Control, IDrawsText
{
    public static readonly StyledProperty<double> FontSizeProperty =
        AvaloniaProperty.Register<TerminalView, double>(nameof(FontSize), 13);

    public static readonly StyledProperty<FontFamily> FontFamilyProperty = CodeEditor.FontFamilyProperty.AddOwner<TerminalView>();

    public static readonly StyledProperty<bool> CursorBlinkingProperty =
        AvaloniaProperty.Register<TerminalView, bool>(nameof(CursorBlinking));

    public static readonly StyledProperty<CursorShape> CursorStyleProperty =
        AvaloniaProperty.Register<TerminalView, CursorShape>(nameof(CursorStyle), CursorShape.Block);

    public static readonly StyledProperty<CaretBlink> CursorBlinkProperty = CodeEditor.CaretBlinkProperty.AddOwner<TerminalView>();

    public static readonly StyledProperty<double> CursorWidthProperty = CodeEditor.CaretWidthProperty.AddOwner<TerminalView>();

    private const double Pad = 6;

    private readonly Dictionary<int, IBrush> palette = [];
    private TerminalSession? session;
    private double cellWidth = 8;
    private double cellHeight = 16;

    /// <summary>What turns of the wheel too small to make a line add up to, until they make one.</summary>
    private double wheelLines;

    /// <summary>How far below a row's top the terminal's font has its baseline, as its runs are placed on the grid.</summary>
    private double baseline = 12;
    private CharacterToGlyphMap? glyphs;
    private long? heldTop;
    private (long Line, int Column)? anchor;
    private (long Line, int Column)? active;
    private bool selecting;
    private bool selectedWord;
    private bool reportedPress;
    private bool attached;
    private bool cursorOn = true;
    private readonly DispatcherTimer blink;
    private IBrush foreground = Brushes.Transparent;
    private IBrush background = Brushes.Transparent;
    private IBrush cursor = Brushes.Transparent;
    private IBrush selection = Brushes.Transparent;
    private IBrush link = Brushes.Transparent;
    private IBrush linkUnderline = Brushes.Transparent;

    /// <summary>Where the pointer is over the view, for a link to underline as Cmd or Ctrl goes down; null when it is not.</summary>
    private Point? pointer;

    /// <summary>The keys held at the pointer's last move or key, for the link under it found again as output moves it.</summary>
    private KeyModifiers held;

    /// <summary>The link a plain press began on, which its release opens if nothing was dragged.</summary>
    private TerminalLink? pressedLink;

    /// <summary>The cell (counted from 1) the last mouse report named, so a move within it reports nothing.</summary>
    private (int Column, int Row)? reported;

    public TerminalView()
    {
        // Blinking is continuous visual work, so it must not hold screenshots or background-work waits.
        blink = new DispatcherTimer(DispatcherPriority.Background) { Interval = CaretBlink.Default.Shown };
        blink.Tick += (_, _) =>
        {
            if (!ShouldBlink)
            {
                RestartBlink();
                return;
            }
            cursorOn = !cursorOn;
            Blinks++;
            blink.Interval = CursorBlink.While(cursorOn);
            InvalidateVisual();
        };
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        // Dark or light, or a theme or colour scheme laid over the application's resources (Settings), changes the brushes.
        Tokens.Follow(this, Refresh);
        AttachedToVisualTree += (_, _) =>
        {
            attached = true;
            Refresh();
            RestartBlink();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            attached = false;
            RestartBlink();
            ForgetDrawings();
        };
        ContextMenu = Menu();
        CodeFonts.Follow(this, FontFamilyProperty);
        Carets.FollowBlink(this, CursorBlinkProperty);
        Carets.FollowWidth(this, CursorWidthProperty);
        AddHandler(TextInputMethodClientRequestedEvent, (_, e) => e.Client = InputMethod);
    }

    /// <summary>The terminal's menu: Copy, Paste, Select All and Clear Buffer, with their keys.</summary>
    private ContextMenu Menu()
    {
        bool mac = OperatingSystem.IsMacOS();
        KeyModifiers clipboard = mac ? KeyModifiers.Meta : KeyModifiers.Control | KeyModifiers.Shift;
        MenuItem copy = new() { [ShownWords.HeaderProperty] = TerminalWords.Copy, InputGesture = new KeyGesture(Key.C, clipboard) };
        copy.Click += (_, _) => Core.UnawaitedWork.Observe(CopyAsync());
        MenuItem paste = new() { [ShownWords.HeaderProperty] = TerminalWords.Paste, InputGesture = new KeyGesture(Key.V, clipboard) };
        paste.Click += (_, _) => Core.UnawaitedWork.Observe(PasteAsync());
        MenuItem clear = new() { [ShownWords.HeaderProperty] = TerminalWords.ClearBuffer, InputGesture = mac ? new KeyGesture(Key.K, KeyModifiers.Meta) : null };
        clear.Click += (_, _) => ClearBuffer();
        MenuItem all = new() { [ShownWords.HeaderProperty] = TerminalWords.SelectAll };
        all.Click += (_, _) => SelectAll();
        ContextMenu menu = new() { Items = { copy, paste, all, new Separator(), clear } };
        menu.Opening += (_, _) =>
        {
            copy.IsEnabled = SelectedText.Length > 0;
            ShownWords.Set(copy, ToolTip.TipProperty, copy.IsEnabled ? null : NothingSelected);
        };
        return menu;
    }

    /// <summary>Why Copy in the terminal's menu is greyed while nothing is selected, in the host's words, which its tip says.</summary>
    public Core.Words? NothingSelected { get; set; }

    /// <summary>Finds the links in a line's text (the rows a wrapped line takes, joined): where each starts in it, how
    /// long it is, what it opens (which only the host reads), and whether it is hidden until Cmd or Ctrl is held. Null for
    /// a terminal with none.</summary>
    public Func<ReadOnlySpan<char>, IReadOnlyList<(int Start, int Length, object Target, bool Hidden)>>? Links { get; set; }

    /// <summary>What a link a program made (OSC 8) opens, by its address, which only the host reads; null for an address
    /// it opens nothing for, which stays text. Null for a terminal whose programs' links are all text.</summary>
    public Func<string, object?>? LinkTo { get; set; }

    /// <summary>The link under the pointer; null when there is none.</summary>
    public TerminalLink? HoveredLink { get; private set; }

    /// <summary>A link was clicked, or Cmd-clicked (Ctrl-clicked elsewhere): the host opens what it names.</summary>
    public event EventHandler<object>? LinkClicked;

    /// <summary>The key that opens a link with a click: Cmd on the Mac, Ctrl elsewhere.</summary>
    private static KeyModifiers LinkKey => Keystroke.Command;

    /// <summary>Clear Buffer: the scrollback and the screen cleared but for the prompt.</summary>
    public void ClearBuffer()
    {
        if (session is null)
        {
            return;
        }
        session.Screen.ClearBuffer();
        ClearSelection();
        heldTop = null;
        RestartBlink();
        FollowInputMethod();
        FollowAccessibleText();
        FollowText(renumbered: true);
    }

    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontFamily FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public bool CopyOnSelection { get; set; }

    public bool CursorBlinking
    {
        get => GetValue(CursorBlinkingProperty);
        set => SetValue(CursorBlinkingProperty, value);
    }

    public CursorShape CursorStyle
    {
        get => GetValue(CursorStyleProperty);
        set => SetValue(CursorStyleProperty, value);
    }

    /// <summary>How the cursor blinks while it blinks at all: the one in force for every caret (<see cref="Carets"/>) unless given.</summary>
    public CaretBlink CursorBlink
    {
        get => GetValue(CursorBlinkProperty);
        set => SetValue(CursorBlinkProperty, value);
    }

    /// <summary>How many times the cursor has blinked, shown or hidden.</summary>
    public long Blinks { get; private set; }

    /// <summary>A line or underline cursor's breadth: the caret width in force (<see cref="Carets"/>) unless given.</summary>
    public double CursorWidth
    {
        get => GetValue(CursorWidthProperty);
        set => SetValue(CursorWidthProperty, value);
    }

    /// <summary>The shell drawn and typed to.</summary>
    public TerminalSession? Session
    {
        get => session;
        set
        {
            if (session is not null)
            {
                session.Output -= OnOutput;
            }
            // A composition begun for one program is never finished into another's.
            inputMethod?.Discard();
            ForgetComposed();
            session = value;
            reportedPress = false;
            if (session is not null)
            {
                session.Output += OnOutput;
                FitSize();
            }
            heldTop = null;
            RestartBlink();
            FollowInputMethod();
            FollowAccessibleText();
            FollowText(renumbered: true);
        }
    }

    /// <summary>How many lines the view is scrolled back from the bottom.</summary>
    public int ScrolledBack => session is null ? 0 : (int)(session.Screen.ScreenTop - TopLine);

    /// <summary>The number of the line drawn at the top (<see cref="TerminalScreen.LineAt"/>). Scrolled back, it is the
    /// line the person scrolled to, which holds its place as output arrives; else the screen's top row.</summary>
    public long TopLine
    {
        get
        {
            if (session is null)
            {
                return 0;
            }
            TerminalScreen screen = session.Screen;
            return heldTop is { } held ? Math.Clamp(held, screen.FirstLine, screen.ScreenTop) : screen.ScreenTop;
        }
    }

    /// <summary>The middle of a line's cell where it is drawn, in this control's coordinates: where a click lands on it.</summary>
    public Point PointOf(long line, int column) => new(Pad + ((PlaceOf(line, column) + 0.5) * cellWidth), Pad + ((line - TopLine + 0.5) * cellHeight));

    /// <summary>The place, counted from its row's left, a line's cell is drawn at: its column, but on a line holding
    /// right-to-left text, which is drawn in the order read (<see cref="TerminalLine.Order"/>).</summary>
    private int PlaceOf(long line, int column) =>
        Shown(line) is { Order: { } order } && column >= 0 && column < order.Count ? order.PlaceOf(column) : column;

    /// <summary>The column of the cell a line draws at a place counted from its row's left.</summary>
    private int ColumnAt(long line, int place) =>
        Shown(line) is { Order: { } order } && place >= 0 && place < order.Count ? order.ColumnAt(place) : place;

    /// <summary>A line by its number; null for one the session holds no more or not yet.</summary>
    private TerminalLine? Shown(long line) =>
        session is { Screen: { } screen } && line >= screen.FirstLine && line < screen.ScreenTop + screen.Rows ? screen.LineAt(line) : null;

    /// <summary>The text chosen by a drag, rows joined where the text wrapped; empty when nothing is chosen.</summary>
    public string SelectedText
    {
        get
        {
            if (session is null || Ordered() is not var ((startLine, startColumn), (endLine, endColumn)))
            {
                return string.Empty;
            }
            TerminalScreen screen = session.Screen;
            StringBuilder text = new();
            // Lines gone from the scrollback's front take what they chose with them.
            for (long line = Math.Max(startLine, screen.FirstLine); line <= Math.Min(endLine, screen.ScreenTop + screen.Rows - 1); line++)
            {
                TerminalLine row = screen.LineAt(line);
                int from = line == startLine ? startColumn : 0;
                int to = line == endLine ? endColumn + 1 : row.Cells.Length;
                text.Append(row.Text(from, to, wrapping: line < endLine && row.Wrapped));
                if (line < endLine && !row.Wrapped)
                {
                    text.Append('\n');
                }
            }
            return text.ToString();
        }
    }

    /// <summary>Chooses lines of the scrollback and screen together, by their numbers, as a drag over them does.</summary>
    public void Select(long fromLine, int fromColumn, long toLine, int toColumn)
    {
        anchor = (fromLine, fromColumn);
        active = (toLine, toColumn);
        InvalidateVisual();
        FollowAccessibleText();
    }

    /// <summary>Selects the scrollback and the screen to the last line with text.</summary>
    public void SelectAll()
    {
        if (session?.Screen is not { } screen)
        {
            return;
        }
        long last = screen.ScreenTop + screen.Rows - 1;
        while (last > screen.FirstLine && screen.TextOf(last, last) is [] or [{ Length: 0 }])
        {
            last--;
        }
        Select(screen.FirstLine, 0, last, screen.Columns - 1);
    }

    public void ClearSelection()
    {
        anchor = null;
        active = null;
        InvalidateVisual();
        FollowAccessibleText();
    }

    /// <summary>Scrolls the view through the scrollback: up a positive number of lines, down a negative one.</summary>
    public void ScrollLines(int lines)
    {
        if (session is null)
        {
            return;
        }
        TerminalScreen screen = session.Screen;
        long to = Math.Clamp(TopLine - lines, screen.FirstLine, screen.ScreenTop);
        heldTop = to < screen.ScreenTop ? to : null;
        RestartBlink();
        FollowInputMethod();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FontSizeProperty || change.Property == FontFamilyProperty || change.Property == LetterForms.LanguageProperty)
        {
            Measure();
            FitSize();
            InvalidateVisual();
        }
        else if (change.Property == CursorBlinkingProperty || change.Property == CursorStyleProperty || change.Property == IsVisibleProperty
            || change.Property == CursorBlinkProperty)
        {
            RestartBlink();
        }
        else if (change.Property == CursorWidthProperty)
        {
            InvalidateVisual();
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        FitSize();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        RestartBlink();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        inputMethod?.Discard();
        ForgetComposed();
        RestartBlink();
    }

    /// <summary>Whether the cursor blinks now: a program's ask or the setting's, and never where the system's blink in force
    /// keeps carets shown.</summary>
    private bool ShouldBlink => attached && IsEffectivelyVisible && IsFocused && CursorBlink.Blinks
        && session is { IsRunning: true, Screen.CursorVisible: true }
        && TopLine == session.Screen.ScreenTop && (session.Screen.RequestedCursorBlinking ?? CursorBlinking);

    private void RestartBlink()
    {
        cursorOn = true;
        blink.Stop();
        if (ShouldBlink)
        {
            blink.Interval = CursorBlink.Shown;
            blink.Start();
        }
        InvalidateVisual();
    }

    private void Refresh()
    {
        palette.Clear();
        pens.Clear();
        foreground = Find(TokenKeys.Terminal_Foreground) ?? Brushes.Transparent;
        background = Find(TokenKeys.Terminal_Background) ?? Brushes.Transparent;
        cursor = Find(TokenKeys.Terminal_Cursor) ?? foreground;
        selection = Find(TokenKeys.Terminal_Selection) ?? Brushes.Transparent;
        searchMatch = Find(TokenKeys.Editor_SearchMatch) ?? Brushes.Transparent;
        searchCurrent = Find(TokenKeys.Editor_SearchCurrent) ?? searchMatch;
        link = Find(TokenKeys.Syntax_Link) ?? Brushes.Transparent;
        linkUnderline = Find(TokenKeys.Editor_LinkUnderline) ?? link;
        Measure();
        FitSize();
        InvalidateVisual();
    }

    private IBrush? Find(string key) => Tokens.Find(this, key);

    private void Measure()
    {
        Typeface typeface = new(FontFamily);
        cellWidth = CodeEditor.MeasureFont(typeface, FontSize).CharWidth;
        cellHeight = Math.Ceiling(FontSize * 1.25);
        using (TextLine? probe = Shape("M".AsMemory(), typeface, FontSize, Brushes.Transparent))
        {
            baseline = probe is null ? cellHeight : Placed(probe, 0).At.Y + probe.Baseline;
        }
        glyphs = typeface.GlyphTypeface.CharacterToGlyphMap;
        ForgetDrawings();
    }

    /// <summary>The screen as many whole cells as fit, the shell told of a change.</summary>
    private void FitSize()
    {
        if (session is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }
        int columns = Math.Max(2, (int)((Bounds.Width - (Pad * 2)) / cellWidth));
        int rows = Math.Max(1, (int)((Bounds.Height - (Pad * 2)) / cellHeight));
        bool reflows = columns != session.Screen.Columns;
        if (reflows)
        {
            // A reflow numbers the lines again: what was chosen, and the place scrolled back to, are other lines now.
            anchor = null;
            active = null;
            heldTop = null;
        }
        bool resized = reflows || rows != session.Screen.Rows;
        session.Resize(columns, rows);
        InvalidateVisual();
        FollowInputMethod();
        FollowAccessibleText();
        if (resized)
        {
            FollowText(renumbered: reflows);
        }
    }

    /// <summary>New output shows at the bottom, but for a person reading back through the scrollback, whose top line
    /// is held by its number, so the place holds as lines arrive below it; a program that clears the scrollback leaves
    /// nothing to read back through, and the view follows the output again.</summary>
    private void OnOutput(object? sender, EventArgs e)
    {
        if (session is { Screen.Scrollback.Count: 0 })
        {
            heldTop = null;
        }
        if (HoveredLink is not null)
        {
            HoverLink(held);
        }
        RestartBlink();
        FollowInputMethod();
        FollowAccessibleText();
        FollowText();
    }

    /// <summary>Whether a line's cell is drawn in a run with its neighbours: one code point a column wide that the
    /// terminal's font has, linked or not. A wide character, a letter with its marks or one another font draws is drawn
    /// alone, fitted to its cells.</summary>
    private bool InRun(TerminalLine line, int column) => line.Cells[column] is { Width: 1 } cell && line.IsOneCodePoint(column)
        && (cell.Rune < 0x7f || glyphs?.ContainsGlyph(cell.Rune) == true);

    /// <summary>The link holding the cell under a point, if any.</summary>
    private TerminalLink? LinkAt(Point at)
    {
        if (Links is null || session is null)
        {
            return null;
        }
        TerminalScreen screen = session.Screen;
        int row = (int)Math.Floor((at.Y - Pad) / cellHeight);
        int place = (int)Math.Floor((at.X - Pad) / cellWidth);
        long line = TopLine + row;
        if (row < 0 || row >= screen.Rows || place < 0 || place >= screen.Columns || line >= screen.ScreenTop + screen.Rows)
        {
            return null;
        }
        int column = ColumnAt(line, place);
        LinksAround(screen, line, out _);
        foreach (TerminalLink found in foundLinks)
        {
            bool afterStart = line > found.FromLine || (line == found.FromLine && column >= found.FromColumn);
            bool beforeEnd = line < found.ToLine || (line == found.ToLine && column <= found.ToColumn);
            if (afterStart && beforeEnd)
            {
                return found;
            }
        }
        return null;
    }

    /// <summary>The link under the pointer takes the hand when a click opens it: always for one drawn as a link, for a
    /// hidden one while Cmd or Ctrl is held.</summary>
    private void HoverLink(KeyModifiers modifiers)
    {
        bool keyed = modifiers.HasFlag(LinkKey) != held.HasFlag(LinkKey);
        held = modifiers;
        TerminalLink? over = pointer is { } at && !selecting ? LinkAt(at) : null;
        if (over == HoveredLink && !(keyed && over is { Hidden: true }))
        {
            return;
        }
        bool hand = over is not null && (!over.Hidden || modifiers.HasFlag(LinkKey));
        Cursor = new Cursor(hand ? StandardCursorType.Hand : StandardCursorType.Ibeam);
        HoveredLink = over;
        InvalidateVisual();
    }

    /// <summary>A cell's colour, as <see cref="TerminalColours"/> names it: the theme's for the sixteen named ones, else
    /// the colour itself.</summary>
    private IBrush Colour(int colour, IBrush fallback)
    {
        if (colour == CellStyle.Default)
        {
            return fallback;
        }
        if (palette.TryGetValue(colour, out IBrush? known))
        {
            return known;
        }
        IBrush brush = TerminalColours.Token(colour) is { } token ? Find(token) ?? fallback
            : new SolidColorBrush(Color.FromUInt32(0xFF000000 | (uint)TerminalColours.Rgb(colour)!.Value));
        palette[colour] = brush;
        return brush;
    }

    private ((long Line, int Column) Start, (long Line, int Column) End)? Ordered()
    {
        if (anchor is not { } a || active is not { } b || a == b)
        {
            return null;
        }
        return (a.Line, a.Column).CompareTo((b.Line, b.Column)) <= 0 ? (a, b) : (b, a);
    }

    /// <summary>The line (by its number) and column of the cell drawn under a point.</summary>
    private (long Line, int Column) CellAt(Point at)
    {
        TerminalScreen screen = session!.Screen;
        int row = Math.Clamp((int)((at.Y - Pad) / cellHeight), 0, screen.Rows - 1);
        int place = Math.Clamp((int)((at.X - Pad) / cellWidth), 0, screen.Columns - 1);
        return (TopLine + row, ColumnAt(TopLine + row, place));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        selectedWord = false;
        reportedPress = false;
        Focus();
        if (session is null)
        {
            return;
        }
        PointerPointProperties pressed = e.GetCurrentPoint(this).Properties;
        if (pressed.IsLeftButtonPressed && e.KeyModifiers.HasFlag(LinkKey) && LinkAt(e.GetPosition(this)) is { } clicked)
        {
            LinkClicked?.Invoke(this, clicked.Target);
            e.Handled = true;
            return;
        }
        pressedLink = pressed.IsLeftButtonPressed && e.KeyModifiers == KeyModifiers.None && e.ClickCount == 1 && session.Screen.MouseTracking == MouseTracking.None
            ? LinkAt(e.GetPosition(this)) is { Hidden: false } plain ? plain : null
            : null;
        if (session.Screen.MouseTracking != MouseTracking.None && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            SendMouse(e.GetPosition(this), pressed.IsRightButtonPressed ? 2 : pressed.IsMiddleButtonPressed ? 1 : 0, release: false);
            reportedPress = true;
            e.Handled = true;
            return;
        }
        if (!pressed.IsLeftButtonPressed)
        {
            return;
        }
        (long line, int column) = CellAt(e.GetPosition(this));
        if (e.ClickCount == 2)
        {
            ClearSelection();
            if (e.KeyModifiers == KeyModifiers.None && session.Screen.MouseTracking == MouseTracking.None
                && LinkAt(e.GetPosition(this)) is { Hidden: false })
            {
                e.Handled = true;
                return;
            }
            SelectWord(line, column);
            selectedWord = SelectedText.Length > 0;
            e.Handled = true;
            return;
        }
        anchor = (line, column);
        active = (line, column);
        selecting = true;
        e.Pointer.Capture(this);
        InvalidateVisual();
        FollowAccessibleText();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        pointer = e.GetPosition(this);
        if (selecting && session is not null)
        {
            active = CellAt(e.GetPosition(this));
            InvalidateVisual();
            FollowAccessibleText();
        }
        else if (session is not null)
        {
            ReportMove(e);
        }
        HoverLink(e.KeyModifiers);
    }

    /// <summary>A move reported as the program asked: with a button held under 1002 (drags), with or without one under
    /// 1003 (every move), once as the pointer comes into another cell; Shift keeps it the person's, as for a press.</summary>
    private void ReportMove(PointerEventArgs e)
    {
        MouseTracking tracking = session!.Screen.MouseTracking;
        PointerPointProperties held = e.GetCurrentPoint(this).Properties;
        int? button = held.IsLeftButtonPressed ? 0 : held.IsMiddleButtonPressed ? 1 : held.IsRightButtonPressed ? 2 : null;
        if (tracking is not (MouseTracking.Drag or MouseTracking.Any) || (button is null && tracking != MouseTracking.Any)
            || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            return;
        }
        Point at = e.GetPosition(this);
        if (ReportedCell(at) != reported)
        {
            SendMouse(at, (button ?? MouseReports.NoButton) + MouseReports.Motion, release: false);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        pointer = null;
        HoverLink(KeyModifiers.None);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        HoverLink(e.KeyModifiers);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        bool copy = e.InitialPressMouseButton == MouseButton.Left && (selectedWord || (selecting && anchor != active));
        if (session is not null && reportedPress)
        {
            SendMouse(e.GetPosition(this), e.InitialPressMouseButton switch { MouseButton.Middle => 1, MouseButton.Right => 2, _ => 0 }, release: true);
        }
        reportedPress = false;
        selecting = false;
        e.Pointer.Capture(null);
        if (pressedLink is { } link && anchor == active && LinkAt(e.GetPosition(this)) == link)
        {
            ClearSelection();
            LinkClicked?.Invoke(this, link.Target);
        }
        pressedLink = null;
        selectedWord = false;
        if (copy && CopyOnSelection)
        {
            Core.UnawaitedWork.Observe(CopyAsync());
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (session is null)
        {
            return;
        }
        wheelLines += WheelSteps.Rows(e, new Size(cellWidth, cellHeight), session.Screen.Rows, across: false).Y;
        int lines = (int)wheelLines;
        if (lines == 0)
        {
            return;
        }
        wheelLines -= lines;
        TerminalScreen screen = session.Screen;
        if (screen.MouseTracking != MouseTracking.None)
        {
            for (int i = 0; i < Math.Abs(lines); i++)
            {
                SendMouse(e.GetPosition(this), lines > 0 ? 64 : 65, release: false);
            }
        }
        else if (screen.IsAlternate)
        {
            // A full-screen program with no mouse of its own (less, man) scrolls by its arrow keys.
            string arrow = lines > 0 ? "\x1b[A" : "\x1b[B";
            session.Write(string.Concat(Enumerable.Repeat(arrow, Math.Abs(lines))));
        }
        else
        {
            ScrollLines(lines);
        }
        e.Handled = true;
    }

    /// <summary>A mouse report in the form the program asked for: SGR's (1006), else the original's.</summary>
    private void SendMouse(Point at, int button, bool release)
    {
        (int column, int row) = ReportedCell(at);
        reported = (column, row);
        if (MouseReports.Of(button, column, row, release, session!.Screen.SgrMouse) is { } report)
        {
            session.Write(report);
        }
    }

    /// <summary>The cell drawn under a point as a mouse report names it, its column and row counted from 1: the cell the
    /// program wrote there, wherever its row draws it.</summary>
    private (int Column, int Row) ReportedCell(Point at)
    {
        (long line, int column) = CellAt(at);
        return (column + 1, (int)(line - TopLine) + 1);
    }

    private void SelectWord(long line, int column)
    {
        Cell[] cells = session!.Screen.LineAt(line).Cells;
        static bool Word(Cell cell) => cell.Rune != 0 && (char.IsLetterOrDigit(char.ConvertFromUtf32(cell.Rune), 0) || cell.Rune is '_' or '-' or '.' or '/' or '~');
        if (!Word(cells[column]))
        {
            return;
        }
        int from = column;
        int to = column;
        while (from > 0 && Word(cells[from - 1]))
        {
            from--;
        }
        while (to + 1 < cells.Length && Word(cells[to + 1]))
        {
            to++;
        }
        Select(line, from, line, to);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (session is null || string.IsNullOrEmpty(e.Text))
        {
            return;
        }
        e.Handled = true;
        if (inputMethod?.Keeps(e.Text, Write) != true)
        {
            Write(e.Text);
        }
    }

    private void Write(string text)
    {
        inputMethod?.Committed();
        ForgetComposed();
        Typed();
        session?.Write(text);
        FollowInputMethod();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (session is null || e.Key == Key.ImeProcessed)
        {
            // A key the input method takes is its own: a composition's letter, a candidate's number, the Enter committing it.
            return;
        }
        if (e.Key is Key.LWin or Key.RWin or Key.LeftCtrl or Key.RightCtrl)
        {
            // Cmd or Ctrl going down over a link underlines it, as moving the pointer with it held does.
            HoverLink(e.KeyModifiers);
        }
        KeyModifiers mods = e.KeyModifiers;
        bool mac = OperatingSystem.IsMacOS();
        if ((mac && mods == KeyModifiers.Meta && e.Key == Key.C) || (!mac && mods == (KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.C)
            || (!mac && mods == KeyModifiers.Control && e.Key == Key.C && SelectedText.Length > 0))
        {
            Core.UnawaitedWork.Observe(CopyAsync());
            e.Handled = true;
            return;
        }
        if ((mac && mods == KeyModifiers.Meta && e.Key == Key.V) || (!mac && mods == (KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.V)
            || (mods == KeyModifiers.Shift && e.Key == Key.Insert))
        {
            Core.UnawaitedWork.Observe(PasteAsync());
            e.Handled = true;
            return;
        }
        if (mac && mods == KeyModifiers.Meta && e.Key == Key.K)
        {
            ClearBuffer();
            e.Handled = true;
            return;
        }
        if (mods == KeyModifiers.Shift && e.Key is Key.PageUp or Key.PageDown)
        {
            ScrollLines((e.Key == Key.PageUp ? 1 : -1) * Math.Max(1, session.Screen.Rows - 1));
            e.Handled = true;
            return;
        }
        if (mac && mods.HasFlag(KeyModifiers.Meta))
        {
            // Cmd's keys are the IDE's and the Mac's, never the shell's.
            return;
        }
        if (KeymapDispatcher.IsAltGrTyping(e))
        {
            // Its character comes as text input, which handling the key here would keep from coming.
            return;
        }
        if (TerminalKeys.Of(e.Key, mods, e.PhysicalKey, session.Screen.ApplicationCursorKeys, session.Screen.NewLineMode, session.Screen.KeyboardFlags, altSendsEscape: !mac,
            conPty: OperatingSystem.IsWindows()) is { } sequence)
        {
            Typed();
            session.Write(sequence);
            e.Handled = true;
        }
    }

    private void Typed()
    {
        heldTop = null;
        if (anchor is not null)
        {
            ClearSelection();
        }
        RestartBlink();
    }

    /// <summary>Copies the selection to the clipboard.</summary>
    public async Task CopyAsync()
    {
        if (SelectedText is { Length: > 0 } text)
        {
            await ClipboardText.CopyAsync(this, text);
        }
    }

    /// <summary>Types the clipboard's text into the shell.</summary>
    public async Task PasteAsync()
    {
        if (await ClipboardText.ReadAsync(this) is { Length: > 0 } text)
        {
            Typed();
            session?.Paste(text);
        }
    }
}

/// <summary>A link on the terminal's lines, from its first cell to its last by line number (<see cref="TerminalScreen.LineAt"/>)
/// and column, what it opens, and whether it is drawn as text until Cmd or Ctrl is held (a file path's).</summary>
public sealed record TerminalLink(long FromLine, int FromColumn, long ToLine, int ToColumn, object Target, bool Hidden);
