using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Tables;

/// <summary>The grid as a tool window's table (<see cref="Under"/>): its rows under the window's column titles, drawn as
/// every list draws its rows (the window's words, a number in the code's face at its column's right, a muted cell muted,
/// the row under the pointer lit, the chosen ones on their ground beside the chosen mark), each row the thing chosen and
/// acted on: a click chooses one, Shift or a drag a run of them, Enter or a double-click acts on it
/// (<see cref="RowActed"/>), and its menu holds the window's items for it (<see cref="RowMenu"/>) before Copy and Copy As,
/// which write the chosen rows whole. None is chosen until a click, a key or the window chooses one.</summary>
public sealed partial class CellGrid
{
    /// <summary>The titles the rows stand under, null for a sheet with a header of its own.</summary>
    private ColumnTitles? titled;

    /// <summary>The row under the pointer, lit; -1 for none.</summary>
    private int hovered = -1;

    private bool rowChosen;

    /// <summary>Whether the keys came by Tab or the arrows, which a list shows by its ring round the row they stand on.</summary>
    private bool keysShown;

    /// <summary>Each cell's words as laid out under the titles, kept while the columns stay as they are.</summary>
    private readonly Dictionary<long, TextLayout?> rowTexts = [];

    /// <summary>A tool window's table: rows under <paramref name="titles"/>, in the columns they lay.</summary>
    public static CellGrid Under(ColumnTitles titles)
    {
        // The ring round the row with the keys is the grid's own, drawn standing out of the grid as a list row's does.
        CellGrid grid = new() { titled = titles, FocusAdorner = null, ClipToBounds = false };
        grid.gutter = 0;
        // The rows' chosen mark and ground stand inside the titles' inset, so each row's first words keep clear of the mark.
        titles.HoldInset(ColumnTitles.OverList);
        titles.Laid += (_, _) => grid.InvalidateVisual();
        // Its rows' words are said in the language in force, which may change while it shows them.
        grid.AttachedToVisualTree += (_, _) => UiLanguage.Changed += grid.SayAgain;
        grid.DetachedFromVisualTree += (_, _) => UiLanguage.Changed -= grid.SayAgain;
        return grid;
    }

    /// <summary>The rows' words laid out again in the language now in force.</summary>
    private void SayAgain(object? sender, EventArgs e)
    {
        ForgetRowTexts();
        InvalidateVisual();
        accessibleText?.Follow(again: true);
    }

    /// <summary>A row acted on by Enter or a double-click, by its place in the table shown.</summary>
    public event EventHandler<int>? RowActed;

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

    /// <summary>How wide a number's column is to hold <paramref name="number"/> in the code's face and its cells' room.</summary>
    public double NumberRoom(string number) => Math.Ceiling(number.Length * charWidth) + (2 * (titled?.CellInset ?? Pad));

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
        rowChosen = true;
        anchor = Clamp((from, 0));
        SetCaret(Clamp((to, Math.Max(0, (table?.ColumnCount ?? 1) - 1))));
        Reveal((caret.Row, 0));
        InvalidateVisual();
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
        Hover(RowAt(at.Y));
    }

    /// <summary>The row under the pointer lit, its tip given the grid.</summary>
    private void Hover(int row)
    {
        if (row == hovered)
        {
            return;
        }
        hovered = row;
        ShownWords.Set(this, ToolTip.TipProperty, row >= 0 ? table?.RowTip(row) : null);
        // Its tip stands clear of the row, as a list's row's does.
        SetValue(PointerTips.OverProperty, row >= 0 ? new Rect(0, Body.Y + (row * RowHeight) - scroll.Y, Bounds.Width, RowHeight) : null);
        InvalidateVisual();
    }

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

    /// <summary>The rows on screen as a list draws them, each cell's words in its column as the titles lay them.</summary>
    private void RenderList(DrawingContext context, Palette colours)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (table is not { RowCount: > 0, ColumnCount: > 0 } shown)
        {
            return;
        }
        double[] edges = FollowTitles();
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
                    ChosenMark.DrawRow(context, ground, colours.Corners, key => Tokens.Brush(this, key));
                }
                else if (row == hovered)
                {
                    context.DrawRectangle(colours.Hover, null, new RoundedRect(ground, colours.Corners));
                }
                if (!rowChosen && keysShown && IsFocused && row == caret.Row)
                {
                    FocusRing.Draw(context, ground, colours.Corners.TopLeft, Tokens.Brush(this, TokenKeys.Focus));
                }
                for (int column = 0; column < shown.ColumnCount && column + 1 < edges.Length; column++)
                {
                    DrawListCell(context, shown, row, column, edges[column], edges[column + 1], y, colours);
                }
            }
        }
    }

    private void DrawListCell(DrawingContext context, Table shown, int row, int column, double left, double right, double y, Palette colours)
    {
        double inset = titled!.CellInset;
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
            text = words.Length == 0 ? null : number
                ? new TextLayout(words, shown.IsStrong(row, column) ? bold : plain, TypeRamp.Code, brush, textTrimming: TextTrimming.CharacterEllipsis, maxWidth: Math.Max(1, right - left - (2 * inset)), maxLines: 1)
                : new TextLayout(words, shown.IsStrong(row, column) ? colours.StrongFace : colours.WordsFace, TypeRamp.Body, brush, textTrimming: TextTrimming.CharacterEllipsis, maxWidth: Math.Max(1, right - left - (2 * inset)),
                    maxLines: 1, letterSpacing: WindowTracking.At(TypeRamp.Body));
            rowTexts[key] = text;
        }
        if (text is null)
        {
            return;
        }
        double x = number ? right - inset - text.WidthIncludingTrailingWhitespace : left + inset;
        text.Draw(context, new Point(Math.Max(left + inset, x), y + Math.Round((RowHeight - text.Height) / 2)));
    }
}
