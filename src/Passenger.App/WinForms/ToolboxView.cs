using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.WinForms;

/// <summary>A row of the Toolbox: a group, open or not, or an item under it with its picture.</summary>
/// <param name="lacks">Why some of a group's types are not listed; null for one with all, and for an item.</param>
public sealed class ToolboxRow(DesignerSaid group, ToolboxEntry? entry, DesignerSaid? lacks = null) : Observable, ITreeRow
{
    private bool expanded;
    private Bitmap? picture;

    /// <summary>The group it is of, by its heading's English, the same in every language.</summary>
    public string Group { get; } = group.English;

    /// <summary>The group's heading as the person reads it.</summary>
    public Words Heading => group.Said;

    /// <summary>Why some of the group's types are not listed, where some are not.</summary>
    public Words? Lacks => lacks?.Said;

    /// <summary>The item it lists; null for its group's row.</summary>
    public ToolboxEntry? Entry { get; } = entry;

    public int Depth => Entry is null ? 0 : 1;

    public bool Expands => Entry is null;

    public bool IsExpanded
    {
        get => expanded;
        internal set => Set(ref expanded, value);
    }

    /// <summary>The item's picture, read once it is first shown; none where its type gives none.</summary>
    public Bitmap? Picture
    {
        get
        {
            if (picture is null && Entry?.Png is { Length: > 0 } png)
            {
                using MemoryStream bytes = new(png);
                picture = new Bitmap(bytes);
            }
            return picture;
        }
    }

    /// <summary>The group's items' rows, made once.</summary>
    internal List<ToolboxRow> Below { get; } = [];
}

/// <summary>The Toolbox: what can be added to the form whose design is shown, as its designer lists it from the project's
/// build (Windows Forms' controls in their groups, the project's own and its references'), narrowed by its filter (Find's
/// keys), those of its code no build holds yet muted, saying so. Enter or a double-click on an item adds it to the design, into the chosen container (<see cref="AddRequested"/>);
/// a drag of one onto the design adds it where it is dropped (<see cref="Dragging"/>, <see cref="Dropped"/>).</summary>
public sealed class ToolboxView : DockPanel, Docking.IWantsWidth
{
    private readonly TextBox filter = SearchBox.Finding(FormWords.FilterToolbox);
    private readonly TreeRows<ToolboxRow> rows = [];
    private readonly TreeList list;
    private readonly EmptyState placeholder;
    private List<ToolboxRow> top = [];
    private IReadOnlyList<ToolboxEntry>? listed;
    private (ToolboxEntry Entry, Point Start, bool Dragging)? pressed;

    /// <summary>How wide and high an item's picture stands, as Windows Forms draws it.</summary>
    private const double PictureSize = 16;

    public ToolboxView()
    {
        TypedText.Hear(filter, Relist);
        Children.Add(ToolBars.Filter(filter));
        list = new TreeList { Classes = { StyleClasses.Tree }, ItemsSource = rows };
        ListFilter.Over(filter, list, () => rows.FirstOrDefault(r => r.Entry is not null));
        ReusedRows.Use(list, Row);
        TreeKeys.Attach<ToolboxRow>(list, Toggle, row =>
        {
            if (row.Entry is { } entry)
            {
                AddRequested?.Invoke(this, entry);
            }
            return row.Entry is not null;
        });
        list.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        list.AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        list.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        list.AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(), RoutingStrategies.Bubble, handledEventsToo: true);
        placeholder = new EmptyState();
        Children.Add(new Panel { Children = { list, placeholder } });
        list.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextElement.FontFamilyProperty || e.Property == TextElement.FontSizeProperty)
            {
                FollowWidth();
            }
        };
        Show([], Refusals.NoFormDesign);
    }

    /// <summary>As wide as the list needs for every group's heading and item's name whole, which the frame gives the window
    /// where it has the room, the names cut where it has not; 0 while it lists nothing.</summary>
    public double WidthWanted { get; private set; }

    public event EventHandler? WidthWantedChanged;

    /// <summary>An item to add to the design, into its chosen container.</summary>
    public event EventHandler<ToolboxEntry>? AddRequested;

    /// <summary>An item dragged on, at the pointer the event carries; ended with <see cref="Dropped"/>, or with
    /// <see cref="DragLost"/> where the pointer was taken from it.</summary>
    public event EventHandler<(ToolboxEntry Entry, PointerEventArgs Pointer)>? Dragging;

    /// <summary>A drag ended with no drop.</summary>
    public event EventHandler? DragLost;

    /// <summary>A dragged item let go of, at the pointer the event carries.</summary>
    public event EventHandler<(ToolboxEntry Entry, PointerEventArgs Pointer)>? Dropped;

    /// <summary>The rows listed, as the filter and the groups opened leave them.</summary>
    public IReadOnlyList<ToolboxRow> Rows => rows;

    /// <summary>What the window says in place of rows; null while it lists some.</summary>
    public string? Said => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>The item of the row chosen; null for a group's or none.</summary>
    public ToolboxEntry? Chosen => (list.SelectedItem as ToolboxRow)?.Entry;

    /// <summary>The filter's words.</summary>
    public string Filter
    {
        get => filter.Text ?? string.Empty;
        set => filter.Text = value;
    }

    /// <summary>Chooses an item's row by its name, opening its group.</summary>
    public void Choose(string name)
    {
        if (top.SelectMany(g => g.Below).FirstOrDefault(r => r.Entry?.Name == name) is not { } row)
        {
            return;
        }
        ToolboxRow group = top.First(g => g.Below.Contains(row));
        if (!group.IsExpanded)
        {
            Toggle(group);
        }
        list.SelectedItem = row;
    }

    /// <summary>Shows a design's items, each group open as it was by its name; none says why (<paramref name="why"/>). The
    /// items shown already (the design drawn again) keep their rows, and with them the row chosen and the keys.</summary>
    /// <param name="entries">The items.</param>
    /// <param name="why">Why there are none.</param>
    /// <param name="lacks">Why some of a library's types are not among them, which its group's row says.</param>
    public void Show(IReadOnlyList<ToolboxEntry> entries, Words? why, IReadOnlyList<ToolboxLack>? lacks = null)
    {
        UiThread.Check();
        if (ReferenceEquals(entries, listed))
        {
            if (top.Count == 0)
            {
                placeholder.Say(why ?? Refusals.NoFormDesign);
            }
            return;
        }
        listed = entries;
        HashSet<string> closed = [.. top.Where(g => !g.IsExpanded).Select(g => g.Group)];
        top = [];
        foreach (IGrouping<string, ToolboxEntry> group in entries.GroupBy(e => e.Group.English))
        {
            DesignerSaid heading = group.First().Group;
            ToolboxRow row = new(heading, null, lacks?.FirstOrDefault(l => l.Group.English == group.Key)?.Why) { IsExpanded = !closed.Contains(group.Key) };
            row.Below.AddRange(group.Select(e => new ToolboxRow(heading, e)));
            top.Add(row);
        }
        placeholder.Say(top.Count == 0 ? why ?? Refusals.NoFormDesign : null);
        Relist();
        FollowWidth();
    }

    /// <summary>The rows' words measured again in the list's font as it is now: a group's heading strong after its chevron,
    /// an item's name after its indent and picture, with what stands across a row in the list.</summary>
    private void FollowWidth()
    {
        Typeface plain = new(TextElement.GetFontFamily(list));
        Typeface strong = new(plain.FontFamily, FontStyle.Normal, FontWeight.SemiBold);
        double size = TextElement.GetFontSize(list);
        double widest = 0;
        foreach (ToolboxRow group in top)
        {
            widest = Math.Max(widest, Measured(group.Heading.Shown, strong));
            foreach (ToolboxRow item in group.Below)
            {
                widest = Math.Max(widest, ListRow.Indent(1).Left + PictureSize + Gaps.Normal + Measured(item.Entry!.Name, plain));
            }
        }
        double wanted = widest <= 0 ? 0 : Math.Ceiling(RowExpander.Column + widest + Gaps.Normal + ListRow.TreePadding.Left + ListRow.TreePadding.Right
            + list.Padding.Left + list.Padding.Right + list.BorderThickness.Left + list.BorderThickness.Right);
        if (wanted != WidthWanted)
        {
            WidthWanted = wanted;
            WidthWantedChanged?.Invoke(this, EventArgs.Empty);
        }

        double Measured(string words, Typeface face)
        {
            using TextLayout layout = new(words, face, size, null, letterSpacing: WindowTracking.At(size));
            return layout.WidthIncludingTrailingWhitespace;
        }
    }

    /// <summary>Opens or closes a group's row, as a click on its chevron does.</summary>
    public void Toggle(ToolboxRow row)
    {
        if (row.IsExpanded || row.Expands)
        {
            row.IsExpanded = !row.IsExpanded;
            rows.Follow(row, () => Matching(row));
        }
    }

    /// <summary>Every group opened.</summary>
    public void ExpandAll()
    {
        top.ForEach(r => r.IsExpanded = true);
        Relist();
    }

    /// <summary>Every group closed.</summary>
    public void CollapseAll()
    {
        top.ForEach(r => r.IsExpanded = false);
        Relist();
    }

    /// <summary>The groups the filter opened, closed again as it is cleared, as every filtered tree's are.</summary>
    private readonly FilterOpenings<ToolboxRow, string> openings = new(r => r.Group, r => r.IsExpanded, (r, open) => r.IsExpanded = open);

    /// <summary>A group's items the filter keeps, those its words name nearest first.</summary>
    private List<ToolboxRow> Matching(ToolboxRow group) => Filter.Trim() is not { Length: > 0 } typed ? [.. group.Below]
        : [.. group.Below.Where(r => TypedWords.Of(typed).Fit(r.Entry!.Name)).OrderBy(r => ListFilter.Rank(r.Entry!.Name, typed))];

    /// <summary>The rows listed again, the one chosen (or another design's row of its item) chosen still, with the keys
    /// where the list had them.</summary>
    private void Relist()
    {
        ToolboxRow? chosen = list.SelectedItem as ToolboxRow;
        bool held = list.IsKeyboardFocusWithin;
        rows.Clear();
        List<ToolboxRow> shown = [.. top.Where(g => Filter.Length == 0 || Matching(g).Count > 0)
            .OrderBy(g => Filter.Length == 0 ? 0 : ListFilter.Rank(Matching(g)[0].Entry!.Name, Filter.Trim()))];
        if (Filter.Length > 0)
        {
            openings.Filter(top, shown);
        }
        else
        {
            openings.Clear(top);
        }
        rows.InsertRange(0, TreeRows<ToolboxRow>.Shown(shown, Matching));
        list.SelectedItem = chosen is null ? null : rows.FirstOrDefault(r => r == chosen || r.Group == chosen.Group && r.Entry?.Name == chosen.Entry?.Name);
        if (held && list.SelectedItem is not null)
        {
            ListKeys.Hold(list);
        }
        if (top.Count > 0)
        {
            placeholder.Say(rows.Count == 0 ? FormWords.NothingFits : null);
        }
        placeholder.IsVisible = rows.Count == 0;
        list.IsVisible = rows.Count > 0;
        if (rows.Count == 0 && top.Count > 0)
        {
            placeholder.Say(FormWords.NothingNamedLike(Words.Verbatim(Filter.Trim())));
        }
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        pressed = e.GetCurrentPoint(list).Properties.IsLeftButtonPressed && (e.Source as Visual)?.DataContext is ToolboxRow { Entry: { } entry }
            ? (entry, e.GetPosition(list), false)
            : null;
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (pressed is not { } press)
        {
            return;
        }
        if (press.Dragging || Docking.DragGesture.Drags(e.GetPosition(list) - press.Start))
        {
            if (!press.Dragging)
            {
                HeldDrag.Begin(this, EndDrag);
            }
            pressed = press with { Dragging = true };
            Dragging?.Invoke(this, (press.Entry, e));
        }
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (pressed is { Dragging: true } press)
        {
            pressed = null;
            Dropped?.Invoke(this, (press.Entry, e));
            return;
        }
        pressed = null;
    }

    private void EndDrag()
    {
        bool dragging = pressed is { Dragging: true };
        pressed = null;
        if (dragging)
        {
            DragLost?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A row for whichever row the list hands its container: a group's chevron and name; an item's picture and name,
    /// its description in its tip.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<ToolboxRow>(Toggle);
        DockPanel.SetDock(chevron, Dock.Left);
        Image picture = new() { Width = PictureSize, Height = PictureSize, Margin = new Thickness(0, 0, Gaps.Normal, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapInterpolationMode(picture, BitmapInterpolationMode.None);
        DockPanel.SetDock(picture, Dock.Left);
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        DockPanel row = new() { Children = { chevron, picture, name } };
        return row.Showing<ToolboxRow>(shown =>
        {
            chevron.Expands = shown.Expands;
            chevron.IsOpen = shown.IsExpanded;
            row.Margin = ListRow.Indent(shown.Depth);
            name.Classes.Set(StyleClasses.Strong, shown.Entry is null);
            name.Classes.Set(StyleClasses.Muted, shown.Entry is { Unbuilt: true });
            ShownWords.Set(name, TextBlock.TextProperty, shown.Entry is { } item ? Words.Verbatim(item.Name) : shown.Heading);
            picture.Source = shown.Picture;
            picture.IsVisible = shown.Entry is not null;
            ShownWords.Set(row, ToolTip.TipProperty, shown.Entry is { } entry
                ? entry.Unbuilt ? FormWords.BuildToUse(Words.Verbatim(entry.Name)) : entry.Description is { } said ? FormWords.ToolboxTip(Words.Verbatim(entry.Name), Words.Verbatim(said)) : Words.Verbatim(entry.Name) : shown.Lacks);
        });
    }
}
