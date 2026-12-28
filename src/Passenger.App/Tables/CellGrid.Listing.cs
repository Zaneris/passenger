using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Tables;

/// <summary>The grid as a tool window's table (<see cref="Under"/>): its rows under the window's column titles, drawn as
/// every list draws its rows (the window's words, a number in the code's face at its column's right, a muted cell or a
/// method's owner muted, the row under the pointer lit, the chosen ones on their ground beside the chosen mark), each row
/// the thing chosen and acted on: a click chooses one, Shift or a drag a run of them, Enter or a double-click acts on it
/// (<see cref="RowActed"/>), F4 goes to its source (<see cref="RowSourced"/>), and its menu holds the window's items for
/// it (<see cref="RowMenu"/>) before Copy and Copy As, which write the chosen rows whole. None is chosen until a click, a
/// key or the window chooses one.</summary>
public sealed partial class CellGrid
{
    /// <summary>The titles the rows stand under, null for a sheet with a header of its own.</summary>
    private ColumnTitles? titled;

    /// <summary>The row under the pointer, lit; -1 for none.</summary>
    private int hovered = -1;

    /// <summary>The column under the pointer, whose words cut short its tip gives whole; -1 for none.</summary>
    private int hoveredColumn = -1;

    private bool rowChosen;

    /// <summary>Whether the keys came by Tab or the arrows, which a list shows by its ring round the row they stand on.</summary>
    private bool keysShown;

    /// <summary>Each cell's words as laid out under the titles, kept while the columns stay as they are.</summary>
    private readonly Dictionary<long, TextLayout?> rowTexts = [];

    /// <summary>The ring round the row with the keys, drawn over the rows and their bar.</summary>
    private KeysRing? ring;

    /// <summary>Where each column's words begin past the first column's end, nearest of the rows on screen, while the table
    /// scrolls sideways (<see cref="ColumnTitles.Across(CellGrid, double)"/>).</summary>
    private double[] reached = [];

    /// <summary>Each column fitted to its cells and the width its widest cell has asked since the grid last showed no table.</summary>
    private readonly Dictionary<int, double> fitted = [];

    /// <summary>A tool window's table: rows under <paramref name="titles"/>, in the columns they lay.</summary>
    public static CellGrid Under(ColumnTitles titles)
    {
        // The ring round the row with the keys is the grid's own, over its bar and standing out of it as a list row's does.
        CellGrid grid = new() { titled = titles, FocusAdorner = null, ClipToBounds = false };
        grid.gutter = 0;
        grid.ring = new KeysRing(grid);
        grid.VisualChildren.Add(grid.ring);
        titles.HoldRowRoom();
        titles.Laid += (_, _) => grid.InvalidateVisual();
        return grid;
    }

    /// <summary>The cells' words laid out again in the language now in force, the columns fitted to them.</summary>
    private void SayAgain()
    {
        texts.Clear();
        ForgetRowTexts();
        fitted.Clear();
        FitColumns();
        FitAgain();
        InvalidateVisual();
        accessibleText?.Follow(again: true);
    }

    /// <summary>A row acted on by Enter or a double-click, by its place in the table shown.</summary>
    public event EventHandler<int>? RowActed;

    /// <summary>A row whose source is asked for by its key (<see cref="ListKeys.SourceKey"/>), as a list's row is, by its
    /// place in the table shown.</summary>
    public event EventHandler<int>? RowSourced;

    /// <summary>A row edited by its key (<see cref="ListKeys.EditKey"/>), as a list's row is, by its place in the table shown.</summary>
    public event EventHandler<int>? RowEdited;

    /// <summary>The window's items for the chosen rows, at the head of their menu.</summary>
    public Func<IReadOnlyList<Control>>? RowMenu { get; set; }

    /// <summary>The room at the rows' sides and ends, as a list's: their ground inset from the grid's sides.</summary>
    public Thickness RowsPadding { get; set; } = ListRow.Inset;

    /// <summary>The rows chosen, by their places in the table shown, first to last; none while none is.</summary>
    public IReadOnlyList<int> ChosenRows
    {
        get
        {
            if (!rowChosen || table is not { RowCount: > 0 })
            {
                return [];
            }
            (int top, _, int bottom, _) = Chosen;
            return [.. Enumerable.Range(top, bottom - top + 1)];
        }
    }

    /// <summary>Each column the titles fit to its cells (<see cref="ColumnTitles.FitsCells"/>) as wide as its widest number
    /// in the code's face and its room, only ever widening while the grid shows a table, so a number that gains and loses
    /// a digit moves no column; as its title once the grid shows none.</summary>
    private void FitColumns()
    {
        if (titled is not { } titles)
        {
            return;
        }
        if (table is null)
        {
            foreach (int column in fitted.Keys)
            {
                titles.Fit(column, 0);
            }
            fitted.Clear();
            return;
        }
        int rows = Math.Min(table.RowCount, SampledCells / Math.Max(1, table.ColumnCount));
        for (int column = 0; column < table.ColumnCount; column++)
        {
            if (!titles.FitsCells(column))
            {
                continue;
            }
            int longest = 0;
            for (int row = 0; row < rows; row++)
            {
                longest = Math.Max(longest, Shown(table.Cell(row, column)).Length);
            }
            (double left, double right) = titles.RoomOf(column);
            double wide = Math.Max(fitted.GetValueOrDefault(column), Math.Ceiling(longest * charWidth) + left + right);
            fitted[column] = wide;
            titles.Fit(column, wide);
        }
    }

    /// <summary>The ring round the row with the keys drawn again where it moved.</summary>
    private void RingMoved() => ring?.InvalidateVisual();

    /// <summary>Where the ring round the row with the keys stands: round its ground, while the keys came by Tab or the arrows
    /// and no row is chosen, as a list's ring stands round its row; null while none shows.</summary>
    private Rect? KeysRowGround()
    {
        if (rowChosen || !keysShown || !IsFocused || table is not { RowCount: > 0 } || caret.Row >= table.RowCount)
        {
            return null;
        }
        Rect body = Body;
        double y = body.Y + (caret.Row * RowHeight) - scroll.Y;
        return y + RowHeight <= body.Y || y >= body.Bottom ? null
            : new Rect(RowsPadding.Left, y, Math.Max(0, Bounds.Width - RowsPadding.Left - RowsPadding.Right), RowHeight);
    }

    /// <summary>The ring round the row with the keys, over the rows and their bar, standing out past the grid's edge as an
    /// adorner's ring stands out past its control's.</summary>
    private sealed class KeysRing(CellGrid grid) : Control
    {
        static KeysRing()
        {
            IsHitTestVisibleProperty.OverrideDefaultValue<KeysRing>(false);
            ClipToBoundsProperty.OverrideDefaultValue<KeysRing>(false);
        }

        public override void Render(DrawingContext context)
        {
            if (grid.KeysRowGround() is { } ground)
            {
                FocusRing.Draw(context, ground, (grid.palette ??= Palette.From(grid)).Corners.TopLeft, Tokens.Brush(grid, TokenKeys.Focus));
            }
        }
    }

    /// <summary>Whether the grid draws a tool window's rows under its titles, rather than a sheet of its own.</summary>
    private bool Lists => titled is not null;

    /// <summary>Gives the rows the keys, the first chosen where none is, as a filter's Down hands them on.</summary>
    public void HoldKeys()
    {
        if (Lists && !rowChosen && table is { RowCount: > 0 })
        {
            ChooseRows(0, 0);
        }
        Focus();
    }

    /// <summary>Acts on the chosen row as Enter does there; false where none is chosen.</summary>
    public bool ActOnChosen()
    {
        if (!rowChosen || table is not { RowCount: > 0 })
        {
            return false;
        }
        RowActed?.Invoke(this, caret.Row);
        return true;
    }

    /// <summary>The rows from <paramref name="from"/> to <paramref name="to"/> chosen whole, the last scrolled into view.</summary>
    private void ChooseRows(int from, int to)
    {
        bool first = !rowChosen;
        (int Row, int Column) was = caret;
        rowChosen = true;
        anchor = Clamp((from, 0));
        SetCaret(Clamp((to, Math.Max(0, (table?.ColumnCount ?? 1) - 1))));
        if (first && caret == was)
        {
            // A first row chosen where the cell chosen stood is a choice made all the same.
            CaretMoved?.Invoke(this, EventArgs.Empty);
        }
        Reveal((caret.Row, 0));
        InvalidateVisual();
        RingMoved();
        ReaderMoved();
    }

    /// <summary>The row at a height in the grid, -1 past the last.</summary>
    private int RowAt(double y)
    {
        int row = (int)Math.Floor((y - HeaderHeight + scroll.Y) / RowHeight);
        return table is not null && row >= 0 && row < table.RowCount ? row : -1;
    }

    /// <summary>The columns' edges as the titles lay them, the cells laid out again where they moved.</summary>
    private double[] FollowTitles()
    {
        double[] edges = titled!.Edges(this);
        if (!edges.AsSpan().SequenceEqual(lefts))
        {
            lefts = edges;
            widths = [.. Enumerable.Range(0, edges.Length - 1).Select(i => edges[i + 1] - edges[i])];
            ForgetRowTexts();
        }
        return edges;
    }

    private void ForgetRowTexts()
    {
        foreach (TextLayout? text in rowTexts.Values)
        {
            text?.Dispose();
        }
        rowTexts.Clear();
    }

    private void ListPressed(PointerPressedEventArgs e)
    {
        PointerPoint point = e.GetCurrentPoint(this);
        Focus();
        int row = RowAt(point.Position.Y);
        if (row < 0)
        {
            return;
        }
        if (point.Properties.IsRightButtonPressed)
        {
            (int top, _, int bottom, _) = Chosen;
            if (!rowChosen || row < top || row > bottom)
            {
                ChooseRows(row, row);
            }
            return;
        }
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }
        e.Handled = true;
        bool extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift) && rowChosen;
        ChooseRows(extend ? anchor.Row : row, row);
        if (e.ClickCount == 2 && !extend)
        {
            RowActed?.Invoke(this, row);
            return;
        }
        choosing = true;
        e.Pointer.Capture(this);
    }

    private void ListMoved(Point at)
    {
        if (choosing && table is { RowCount: > 0 } shown)
        {
            int to = Math.Clamp((int)Math.Floor((at.Y - HeaderHeight + scroll.Y) / RowHeight), 0, shown.RowCount - 1);
            if (to != caret.Row)
            {
                ChooseRows(anchor.Row, to);
            }
            return;
        }
        Hover(RowAt(at.Y), ColumnUnder(at.X));
    }

    /// <summary>The column whose cells stand at an x, the first where it is held in place as the table scrolls sideways;
    /// -1 past them or over a column gone under the first.</summary>
    private int ColumnUnder(double x)
    {
        if (titled is not { } titles || table is null)
        {
            return -1;
        }
        double[] edges = FollowTitles();
        double held = titles.Held;
        if (edges.Length > 1 && x >= edges[0] + held && x < edges[1] + held)
        {
            return 0;
        }
        for (int column = 1; column + 1 < edges.Length; column++)
        {
            if (x >= edges[column] && x < edges[column + 1])
            {
                return titles.Gone(column) ? -1 : column;
            }
        }
        return -1;
    }

    /// <summary>The row under the pointer lit, its tip given the grid: the row's own, else the whole words of the cell under
    /// the pointer where its column cuts them short.</summary>
    private void Hover(int row, int column = -1)
    {
        if (row == hovered && column == hoveredColumn)
        {
            return;
        }
        bool moved = row != hovered;
        hovered = row;
        hoveredColumn = column;
        ShownWords.Set(this, ToolTip.TipProperty, row >= 0 ? table?.RowTip(row) ?? CutWords(row, column) : null);
        if (moved)
        {
            // Its tip stands clear of the row, as a list's row's does.
            SetValue(PointerTips.OverProperty, row >= 0 ? new Rect(0, Body.Y + (row * RowHeight) - scroll.Y, Bounds.Width, RowHeight) : null);
            InvalidateVisual();
        }
    }

    /// <summary>A cell's whole words where its column cuts them short, as a label cut short gives its own
    /// (<see cref="TrimmedTip"/>); null where they stand whole.</summary>
    private Words? CutWords(int row, int column) =>
        table is not null && column >= 0 && rowTexts.TryGetValue(((long)row << 16) | (uint)column, out TextLayout? text) && text?.TextLines.Any(line => line.HasCollapsed) == true
            ? Words.Verbatim(table.Cell(row, column))
            : null;

    /// <summary>Up, Down, the Page keys, Home and End choose a row (Shift a run to it), from the row the keys stand on, or the
    /// first where none is chosen and no ring shows the keys; Enter acts on it; Copy and Select All as the menu's.</summary>
    private void ListKey(KeyEventArgs e)
    {
        if (table is not { RowCount: > 0 } shown)
        {
            return;
        }
        KeyModifiers command = Keystroke.Command;
        if (e.Key is Key.C or Key.A && e.KeyModifiers == command)
        {
            e.Handled = Execute(e.Key == Key.C ? EditorActions.Copy : EditorActions.SelectAll);
            return;
        }
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = ActOnChosen();
            return;
        }
        if (e.Key is ListKeys.SourceKey or ListKeys.EditKey && e.KeyModifiers == KeyModifiers.None)
        {
            if (rowChosen && (e.Key == ListKeys.SourceKey ? RowSourced : RowEdited) is { } acted)
            {
                acted(this, caret.Row);
                e.Handled = true;
            }
            return;
        }
        if ((e.KeyModifiers & ~(KeyModifiers.Shift | command)) != KeyModifiers.None)
        {
            return;
        }
        int page = Math.Max(1, (int)(Body.Height / RowHeight) - 1);
        int last = shown.RowCount - 1;
        int? to = e.Key switch
        {
            Key.Up => caret.Row - 1,
            Key.Down => caret.Row + 1,
            Key.PageUp => caret.Row - page,
            Key.PageDown => caret.Row + page,
            Key.Home => 0,
            Key.End => last,
            _ => null,
        };
        if (to is not int row)
        {
            return;
        }
        // A key moves on from the row the keys stand on where its ring shows it, as a list's does.
        row = rowChosen || keysShown ? Math.Clamp(row, 0, last) : e.Key == Key.End ? last : 0;
        ChooseRows(e.KeyModifiers.HasFlag(KeyModifiers.Shift) && rowChosen ? anchor.Row : row, row);
        e.Handled = true;
    }

    /// <summary>The rows' menu: the window's items for the chosen ones, then Copy and Copy As of them, at the pointer or,
    /// from the keys, under the chosen row.</summary>
    private void ShowListMenu(Point? at)
    {
        if (table is null)
        {
            return;
        }
        List<Control> items = [.. RowMenu?.Invoke() ?? []];
        if (items.Count > 0)
        {
            items.Add(new Separator());
        }
        items.Add(ListMenus.Keyed(TableWords.Copy, EditorActions.Copy, () => Execute(EditorActions.Copy), WhyNotCopy(EditorActions.Copy)));
        items.Add(ListMenus.Sub(TableWords.CopyAs, [.. CopyFormats.Where(f => f.Action != AppActions.CopyAsInserts)
            .Select(f => ListMenus.Keyed(f.Title, f.Action, () => Execute(f.Action), WhyNotCopy(f.Action)))]));
        ContextMenu menu = new() { PlacementTarget = this, ItemsSource = items };
        if (at is null)
        {
            menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
            menu.PlacementRect = new Rect(RowsPadding.Left, Body.Top + (caret.Row * RowHeight) - scroll.Y, 1, RowHeight);
        }
        Menu = menu;
        menu.Closed += (_, _) => Menu = Menu == menu ? null : Menu;
        menu.Open(this);
    }

    /// <summary>The rows on screen as a list draws them, each cell's words in its column as the titles lay them; where the
    /// table is scrolled sideways past its first column held in place, that column and the chosen mark stand at its left
    /// edge and each other column goes whole once the first reaches its words, as the titles' do, the rows on screen
    /// telling the titles where their words begin (<see cref="ColumnTitles.RowsReach"/>).</summary>
    private void RenderList(DrawingContext context, Palette colours)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (table is not { RowCount: > 0, ColumnCount: > 0 } shown)
        {
            return;
        }
        double[] edges = FollowTitles();
        ColumnTitles titles = titled!;
        double held = titles.Held;
        bool across = titles.IsAcross;
        if (across)
        {
            if (reached.Length != shown.ColumnCount)
            {
                reached = new double[shown.ColumnCount];
            }
            Array.Fill(reached, double.PositiveInfinity);
        }
        Rect body = Body;
        int firstRow = Math.Min(shown.RowCount, (int)(scroll.Y / RowHeight));
        int lastRow = Math.Min(shown.RowCount - 1, (int)((scroll.Y + body.Height) / RowHeight));
        (int top, _, int bottom, _) = Chosen;
        Thickness padding = RowsPadding;
        using (context.PushClip(new Rect(0, body.Y, Bounds.Width, body.Height)))
        {
            for (int row = firstRow; row <= lastRow; row++)
            {
                double y = body.Y + (row * RowHeight) - scroll.Y;
                Rect ground = new(padding.Left, y, Math.Max(0, Bounds.Width - padding.Left - padding.Right), RowHeight);
                if (rowChosen && row >= top && row <= bottom)
                {
                    ChosenMark.DrawRow(context, ground, colours.Corners, key => Tokens.Brush(this, key), held);
                }
                else if (row == hovered)
                {
                    context.DrawRectangle(colours.Hover, null, new RoundedRect(ground, colours.Corners));
                }
                for (int column = 0; column < shown.ColumnCount && column + 1 < edges.Length; column++)
                {
                    double shift = column == 0 ? held : 0;
                    (TextLayout? text, double x) = LaidCell(shown, row, column, edges[column] + shift, edges[column + 1] + shift, colours);
                    if (across && column > 0)
                    {
                        reached[column] = Math.Min(reached[column], x - edges[1]);
                    }
                    if (text is not null && (column == 0 || !titles.Gone(column)))
                    {
                        text.Draw(context, new Point(x, y + Math.Round((RowHeight - text.Height) / 2)));
                    }
                }
            }
        }
        if (across)
        {
            titles.RowsReach(reached);
        }
    }

    /// <summary>Where a cell's words stand as the grid now draws them, in its own coordinates: none for a cell off screen or
    /// empty, or gone under the first column as the table scrolls sideways (<see cref="ColumnTitles.Across(CellGrid, double)"/>).</summary>
    public Rect? WordsAt(int row, int column)
    {
        if (titled is not { } titles || table is not { } shown || row < 0 || row >= shown.RowCount || column < 0 || column >= shown.ColumnCount || (column > 0 && titles.Gone(column)))
        {
            return null;
        }
        double[] edges = FollowTitles();
        Rect body = Body;
        double y = body.Y + (row * RowHeight) - scroll.Y;
        if (column + 1 >= edges.Length || y + RowHeight <= body.Y || y >= body.Bottom)
        {
            return null;
        }
        double shift = column == 0 ? titles.Held : 0;
        (TextLayout? text, double x) = LaidCell(shown, row, column, edges[column] + shift, edges[column + 1] + shift, palette ??= Palette.From(this));
        return text is null ? null : new Rect(x, y, text.WidthIncludingTrailingWhitespace, RowHeight);
    }

    /// <summary>Where a chosen row's mark stands as the grid now draws it, in its own coordinates; none for a row not chosen
    /// or off screen.</summary>
    public Rect? ChosenMarkAt(int row)
    {
        (int top, _, int bottom, _) = Chosen;
        Rect body = Body;
        double y = body.Y + (row * RowHeight) - scroll.Y;
        if (titled is not { } titles || !rowChosen || row < top || row > bottom || y + RowHeight <= body.Y || y >= body.Bottom)
        {
            return null;
        }
        Thickness padding = RowsPadding;
        return ChosenMark.RowBar(new Rect(padding.Left, y, Math.Max(0, Bounds.Width - padding.Left - padding.Right), RowHeight), (palette ??= Palette.From(this)).Corners, titles.Held);
    }

    /// <summary>A cell's words laid out for its column, kept while the columns stay as they are, and where they begin: at the
    /// column's right for a number, else at its start; none and past every edge for an empty cell.</summary>
    private (TextLayout? Text, double X) LaidCell(Table shown, int row, int column, double left, double right, Palette colours)
    {
        (double inset, double end) = titled!.RoomOf(column);
        bool number = shown.IsNumber(row, column);
        long key = ((long)row << 16) | (uint)column;
        if (!rowTexts.TryGetValue(key, out TextLayout? text))
        {
            if (rowTexts.Count >= KeptTexts)
            {
                ForgetRowTexts();
            }
            string words = Shown(shown.Cell(row, column));
            IBrush brush = shown.IsMuted(row, column) || shown.IsAbsent(row, column) ? colours.Muted : colours.RowText;
            int muted = Math.Min(words.Length, shown.MutedBefore(row, column));
            text = words.Length == 0 ? null : number
                ? new TextLayout(words, shown.IsStrong(row, column) ? bold : plain, TypeRamp.Code, brush, textTrimming: TextTrimming.CharacterEllipsis, maxWidth: Math.Max(1, right - left - inset - end), maxLines: 1)
                : new TextLayout(words, shown.IsStrong(row, column) ? colours.StrongFace : colours.WordsFace, TypeRamp.Body, brush, textTrimming: TextTrimming.CharacterEllipsis, maxWidth: Math.Max(1, right - left - inset - end),
                    maxLines: 1, letterSpacing: WindowTracking.At(TypeRamp.Body),
                    textStyleOverrides: muted > 0 ? [new ValueSpan<TextRunProperties>(0, muted, new GenericTextRunProperties(colours.WordsFace, TypeRamp.Body, foregroundBrush: colours.Muted,
                        cultureInfo: CultureInfo.CurrentCulture))] : null);
            rowTexts[key] = text;
        }
        if (text is null)
        {
            return (null, double.PositiveInfinity);
        }
        double x = number ? right - end - text.WidthIncludingTrailingWhitespace : left + inset;
        return (text, Math.Max(left + inset, x));
    }
}
