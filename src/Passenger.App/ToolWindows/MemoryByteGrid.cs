using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using TextRun = Avalonia.Controls.Documents.Run;

namespace Passenger.App.ToolWindows;

/// <summary>At most one page of hex and text cells, both selecting the same byte: the arrows, Home and End move the choice
/// within the page, past its edges and with Page Up and Page Down asking the page before or after; the byte chosen is
/// told a screen reader, and Copy takes the bytes the data inspector reads, or the byte's address from the menu.</summary>
internal sealed class MemoryByteGrid : ScrollViewer, ITakesEdits
{
    private const int RowSize = 16;
    private const int HexStart = 28;
    private const int AsciiStart = HexStart + RowSize * 3 + 1;
    private readonly TextBlock[] rows = new TextBlock[16];
    private ulong address;
    private byte[] bytes = [];
    private bool[] changes = [];
    private int selected;
    private int width = 1;

    public MemoryByteGrid()
    {
        Focusable = true;
        ShownWords.Set(this, AutomationProperties.NameProperty, ToolWindowWords.MemoryBytes);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        StackPanel lines = new() { Margin = new Thickness(Gaps.Normal) };
        TextBlock heading = Line();
        ShownWords.Set(heading, TextBlock.TextProperty, ToolWindowWords.MemoryHeading);
        heading.Classes.Add(StyleClasses.Muted);
        lines.Children.Add(heading);
        for (int i = 0; i < rows.Length; i++)
        {
            int index = i;
            TextBlock row = rows[i] = Line();
            row.PointerPressed += (_, e) => Pick(row, index, e);
            lines.Children.Add(row);
        }
        Content = lines;
        AddHandler(KeyDownEvent, Move, RoutingStrategies.Tunnel);
        ContextMenu menu = new();
        menu.Opening += (_, e) =>
        {
            e.Cancel = bytes.Length == 0;
            menu.ItemsSource = new Control[]
            {
                ListMenus.Keyed(SharedWords.Copy, EditorActions.Copy, Copy),
                ListMenus.Item(ToolWindowWords.CopyAddress, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, MemoryAddresses.Show(address + (ulong)selected)))),
            };
        };
        ContextMenu = menu;
    }

    public event EventHandler<int>? ByteSelected;

    /// <summary>The page asked to move by a distance in bytes, the byte at the index given chosen in it once read.</summary>
    public event EventHandler<(int Distance, int Selected)>? PageAsked;

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public void Show(ulong start, byte[] data, bool[] changed, int selection)
    {
        if (address != start)
        {
            Offset = default;
        }
        address = start;
        bytes = data;
        changes = changed;
        selected = selection;
        Paint();
        Tell();
    }

    public void MarkWidth(int count)
    {
        if (width != count)
        {
            int repaint = Math.Max(width, count);
            width = count;
            PaintSelection(selected, repaint);
        }
    }

    private static TextBlock Line()
    {
        return new TextBlock { TextWrapping = TextWrapping.NoWrap, Classes = { StyleClasses.Code } };
    }

    private void Pick(TextBlock row, int index, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
        {
            return;
        }
        TextHitTestResult hit = row.TextLayout.HitTestPoint(e.GetPosition(row));
        if (!hit.IsInside)
        {
            return;
        }
        int position = hit.TextPosition;
        int column = position >= AsciiStart ? position - AsciiStart
            : position >= HexStart && position < AsciiStart - 1 ? (position - HexStart) / 3 : -1;
        if (column >= 0 && column < RowSize && index * RowSize + column < bytes.Length)
        {
            Focus();
            Choose(index * RowSize + column);
            e.Handled = true;
        }
    }

    private void Move(object? sender, KeyEventArgs e)
    {
        if (bytes.Length == 0)
        {
            return;
        }
        if (AppActions.Presses(EditorActions.Copy, e))
        {
            Copy();
            e.Handled = true;
            return;
        }
        bool far = e.KeyModifiers.HasFlag(Keystroke.Command);
        int last = bytes.Length - 1;
        int rowStart = selected - selected % RowSize;
        int? to = e.Key switch
        {
            Key.Left => selected - 1,
            Key.Right => selected + 1,
            Key.Up => selected - RowSize,
            Key.Down => selected + RowSize,
            Key.Home => far ? 0 : rowStart,
            Key.End => far ? last : Math.Min(rowStart + RowSize - 1, last),
            _ => null,
        };
        int? page = e.Key switch { Key.PageUp => -RowSize * rows.Length, Key.PageDown => RowSize * rows.Length, _ => null };
        if (page is int distance)
        {
            PageAsked?.Invoke(this, (distance, selected));
        }
        else if (to is < 0)
        {
            // Past the page's first row: the row before is read, the choice standing where it moved to.
            PageAsked?.Invoke(this, (-RowSize, to.Value + RowSize));
        }
        else if (to > last)
        {
            PageAsked?.Invoke(this, (RowSize, to.Value - RowSize));
        }
        else if (to is int index)
        {
            Choose(index);
            rows[selected / RowSize].BringIntoView();
        }
        else
        {
            return;
        }
        e.Handled = true;
    }

    /// <summary>The bytes the data inspector reads, from the one chosen, in hexadecimal.</summary>
    bool ITakesEdits.Takes(string action) => action == EditorActions.Copy;

    void ITakesEdits.Execute(string action) => Copy();

    private void Copy() => IdeErrors.Observe(ClipboardText.CopyAsync(this,
        string.Join(' ', bytes.Skip(selected).Take(width).Select(value => value.ToString("X2", CultureInfo.InvariantCulture)))));

    private void Choose(int index)
    {
        int before = selected;
        selected = index;
        PaintSelection(before, width);
        if (before / RowSize != index / RowSize || before % RowSize + width > RowSize || index % RowSize + width > RowSize)
        {
            PaintSelection(index, width);
        }
        ByteSelected?.Invoke(this, index);
        Tell();
    }

    /// <summary>The byte chosen as a screen reader hears it: its address and value, and its character where it shows one.</summary>
    private void Tell()
    {
        if (selected >= bytes.Length || !IsKeyboardFocusWithin)
        {
            return;
        }
        byte value = bytes[selected];
        string at = MemoryAddresses.Show(address + (ulong)selected);
        string hex = value.ToString("X2", CultureInfo.InvariantCulture);
        Words said = value is >= 33 and <= 126 ? ToolWindowWords.ByteShowing(at, hex, ((char)value).ToString()) : ToolWindowWords.ByteChosen(at, hex);
        Announcer.Of(TopLevel.GetTopLevel(this))?.Tell(said, Urgency.Polite, this);
    }

    private void PaintSelection(int start, int count)
    {
        for (int row = start / RowSize; row <= (start + count - 1) / RowSize && row * RowSize < bytes.Length; row++)
        {
            PaintAt(row);
        }
    }

    private void Paint()
    {
        for (int i = 0; i < rows.Length; i++)
        {
            PaintAt(i);
        }
    }

    private void PaintAt(int index)
    {
        TextBlock row = rows[index];
        int start = index * RowSize;
        row.IsVisible = start < bytes.Length;
        row.Inlines!.Clear();
        if (row.IsVisible)
        {
            PaintRow(row, start, Math.Min(RowSize, bytes.Length - start));
        }
    }

    private void PaintRow(TextBlock row, int start, int count)
    {
        row.Inlines!.Add(new TextRun(string.Create(CultureInfo.InvariantCulture, $"{MemoryAddresses.Show(address + (ulong)start)}  +{start:X5}  ")));
        for (int i = start; i < start + count; i++)
        {
            AddByte(row, i, bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            row.Inlines.Add(new TextRun(" "));
        }
        row.Inlines.Add(new TextRun(new string(' ', (RowSize - count) * 3 + 1)));
        for (int i = start; i < start + count; i++)
        {
            byte value = bytes[i];
            AddByte(row, i, value is >= 32 and <= 126 ? ((char)value).ToString() : ".");
        }
    }

    private void AddByte(TextBlock row, int index, string text)
    {
        TextRun run = new(text);
        if (changes[index])
        {
            run.Bind(TextElement.ForegroundProperty, row.GetResourceObservable(TokenKeys.Debug_Changed));
        }
        if (index >= selected && index < selected + width)
        {
            run.Bind(TextElement.BackgroundProperty, row.GetResourceObservable(index == selected ? TokenKeys.TextSelection : TokenKeys.Selected));
        }
        row.Inlines!.Add(run);
    }
}
