using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Passenger.App;

/// <summary>A row whose children take their own widths while they fit and, when the row is narrower, give way in the
/// order the row is read, from the last one back, each down to its least (its MinWidth or <see cref="LeastProperty"/>;
/// its Width when it has one or keeps it, <see cref="KeepsWidthProperty"/>; its item's when it holds a list's; a row's
/// least when it holds a row): a list's row (a frame's place before its method's name, a branch's upstream before its
/// name), the main toolbar (the branch's name before the project's) or a tool window's header (its view switch or tabs
/// before its title). Its words end in an ellipsis (Shell.axaml), so none is cut mid-letter. A child that goes whole
/// (<see cref="GoesWholeProperty"/>) goes only where the row cannot hold every child at its least, a tab but the open
/// one in a row of tabs where it cannot hold each whole (<see cref="HoldsTabs"/>), and <see cref="Lister"/> then shows at
/// its end. A child that grows lays the row out again, full or measured with no bound (<see cref="RoomGiven"/>); one
/// marked to stand at the row's end (<see cref="AtEndProperty"/>) does, a row's detail giving way before its name.</summary>
public sealed class ShrinkingRow : PartsRow
{
    private double[] widths = [];

    /// <summary>The children gone whole as the row was last measured, by their places.</summary>
    private ulong gone;

    /// <summary>In a row of tabs short of room, the place of the one cut at its end against its lister, -1 for none.</summary>
    private int cut = -1;

    /// <summary>The widths, the children gone and the one cut as the row was last arranged: a measure finding others lays it
    /// and its holder out again, as one in other room (its holder's height moved as words changed) is otherwise never
    /// arranged where its holder's place for it stays, its parts' new words drawn in their old widths, cut short.</summary>
    private double[] laid = [];
    private ulong laidGone;
    private int laidCut = -1;

    /// <summary>In a row of tabs, which stood whole as it was last laid out, so they stay as the open one changes.</summary>
    private readonly TabsInSight sight = new();

    private readonly bool holdsTabs;
    private readonly Control? lister;

    /// <summary>The room between two children shown.</summary>
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<ShrinkingRow, double>(nameof(Spacing));

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>The least the row gives way to, its children each at its least, known once it has been measured.</summary>
    public double LeastWidth { get; private set; }

    /// <summary>The width it takes with its children held elsewhere (<see cref="HeldElsewhereProperty"/>) gone, those that give
    /// way first at their least and the rest whole, known once it has been measured: all it keeps at a <see cref="ToolbarRow"/>'s end while its start wants
    /// room.</summary>
    public double KeptWidth { get; private set; }

    /// <summary>The width it takes with every child whole, known once it has been measured.</summary>
    public double WholeWidth { get; private set; }

    /// <summary>The least it narrows to before its first child shown gives a pixel, the others each at its least, known
    /// once it has been measured: as it gives way from its end back, what is read first stays whole longest.</summary>
    public double LeastFirstWhole { get; private set; }

    /// <summary>Whether its children are tabs, one open (a toggle checked, or one a list's presenter holds): where the row
    /// cannot hold them all whole, those with no room go whole as a row of tabs short of room does (<see cref="TabsInSight"/>),
    /// the open one staying whole and those in sight staying as another opens, and the row fills its room, the next cut at
    /// its end against its <see cref="Lister"/>; the open one narrows only once it stands alone.</summary>
    public bool HoldsTabs
    {
        get => holdsTabs;
        init
        {
            holdsTabs = value;
            if (value)
            {
                // Another tab opened may be one gone, which now stays.
                AddHandler(ToggleButton.IsCheckedChangedEvent, (_, _) => InvalidateMeasure());
            }
        }
    }

    /// <summary>A control at its end, shown only while a child has gone whole, its room taken from the others then: a
    /// header's tabs' Hidden Tabs, which lists them. It is held apart from <see cref="Panel.Children"/>, so the panel of a
    /// list, whose children are its list's, has one too.</summary>
    public Control? Lister
    {
        get => lister;
        init
        {
            lister = value;
            if (value is not null)
            {
                LogicalChildren.Add(value);
                VisualChildren.Add(value);
            }
        }
    }

    /// <summary>The room a tab takes from its start to its icon's end: the least a tab cut at a row's end shows
    /// (<see cref="TabsInSight.Fit"/>), so it says there are more rather than standing as a sliver. A tab showing no icon
    /// of its own (words alone, a window's page, its × a button's) is never cut, its words stopping mid-letter: whole, or
    /// gone behind Hidden Tabs.</summary>
    public static double LeadOf(Control tab, bool down = false)
    {
        if (!tab.GetVisualDescendants().OfType<RowIcon>().Any(icon => icon.IsVisible
            && icon.GetVisualAncestors().TakeWhile(holder => holder != tab).All(holder => holder is not Button)))
        {
            return double.PositiveInfinity;
        }
        Thickness padding = tab switch
        {
            Border border => border.Padding,
            TemplatedControl templated => templated.Padding,
            _ => default,
        };
        return (down ? tab.Margin.Top + padding.Top : tab.Margin.Left + padding.Left) + RowIcon.Size;
    }

    /// <summary>The children gone whole as the row was last measured, in their order.</summary>
    public IReadOnlyList<Control> GoneWhole => [.. Children.Where((_, i) => Gone(i))];

    static ShrinkingRow()
    {
        AffectsMeasure<ShrinkingRow>(SpacingProperty);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        widths = new double[Children.Count];
        double total = 0;
        double kept = 0;
        int keeping = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            Control child = Children[i];
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            widths[i] = child.IsVisible ? child.DesiredSize.Width : 0;
            total += widths[i];
            if (child.IsVisible && !GetHeldElsewhere(child))
            {
                kept += child is IGivesWayFirst first ? Math.Min(widths[i], LeastOf(first, child)) : widths[i];
                keeping++;
            }
        }
        (double, double, double, double) told = (LeastWidth, KeptWidth, WholeWidth, LeastFirstWhole);
        KeptWidth = kept + Spacing * Math.Max(0, keeping - 1);
        WholeWidth = total + Spacing * Math.Max(0, Children.Count(c => c.IsVisible) - 1);
        lister?.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        double listerWidth = lister?.DesiredSize.Width ?? 0;
        gone = 0;
        double standing = 0;
        int standIns = 0;
        for (int i = 0; i < Math.Min(Children.Count, 64); i++)
        {
            if (Children[i].IsVisible && GetStandsInFor(Children[i]) is not null)
            {
                gone |= 1UL << i;
                standing += widths[i];
                standIns++;
                total -= widths[i];
                WholeWidth -= widths[i] + Spacing;
                KeptWidth -= widths[i] + Spacing;
                widths[i] = 0;
            }
        }
        int shown = 0;
        int staying = 0;
        double least = 0;
        double staysLeast = 0;
        double firstCut = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsVisible && !Gone(i))
            {
                double its = LeastOf(Children[i], i);
                firstCut = shown == 0 ? widths[i] - its : firstCut;
                least += its;
                shown++;
                if (!Goes(Children[i]))
                {
                    staysLeast += its;
                    staying++;
                }
            }
        }
        double gaps = Spacing * Math.Max(0, shown - 1);
        least += gaps;
        LeastFirstWhole = least + firstCut;
        // At its least every child that goes has gone, so its lister shows, where one may.
        bool listsAtLeast = lister is not null && staying < shown;
        LeastWidth = staysLeast + standing + (listsAtLeast ? listerWidth : 0) + Spacing * Math.Max(0, staying + standIns + (listsAtLeast ? 1 : 0) - 1);
        if (told != (LeastWidth, KeptWidth, WholeWidth, LeastFirstWhole))
        {
            TellHolder();
        }
        // Those that go whole go, last first, before another is cut below its least; of tabs, those out of sight.
        double listed = 0;
        cut = -1;
        double[] whole = [.. widths];
        bool[] going = new bool[Math.Min(Children.Count, 64)];
        if (holdsTabs)
        {
            int[] tabs = [.. Enumerable.Range(0, going.Length).Where(i => Children[i].IsVisible)];
            TabsInSight.Fitted fitted = sight.Fit([.. tabs.Select(i => (object)Children[i])], [.. tabs.Select(i => widths[i] + Spacing)],
                [.. tabs.Select(i => LeadOf(Children[i]) + Spacing)], Array.FindIndex(tabs, i => IsOpenTab(Children[i])), availableSize.Width + Spacing, lister is null ? 0 : listerWidth + Spacing, fills: true);
            for (int k = 0; k < tabs.Length; k++)
            {
                going[tabs[k]] = !fitted.Standing[k];
            }
            cut = fitted.Cut >= 0 ? tabs[fitted.Cut] : -1;
        }
        for (int i = going.Length - 1; i >= 0 && (holdsTabs || least + listed > availableSize.Width); i--)
        {
            if (Children[i].IsVisible && (holdsTabs ? going[i] : Goes(Children[i]) && GetGoesWith(Children[i]) is null))
            {
                GoWhole(i);
                for (int j = 0; j < going.Length; j++)
                {
                    if (Children[j].IsVisible && !Gone(j) && GetGoesWith(Children[j]) == Children[i])
                    {
                        GoWhole(j);
                    }
                }
            }
        }

        void GoWhole(int i)
        {
            least -= LeastOf(Children[i], i) + (gaps > 0 ? Spacing : 0);
            gone |= 1UL << i;
            gaps = Math.Max(0, gaps - Spacing);
            total -= widths[i];
            widths[i] = 0;
            shown--;
            listed = lister is null ? 0 : listerWidth + (shown > 0 ? Spacing : 0);
            for (int j = 0; j < going.Length; j++)
            {
                if (Children[j].IsVisible && GetStandsInFor(Children[j]) == Children[i])
                {
                    ComeIn(j);
                }
            }
        }

        // One standing in for a child just gone, back at its whole width.
        void ComeIn(int i)
        {
            widths[i] = Children[i].DesiredSize.Width;
            gone &= ~(1UL << i);
            total += widths[i];
            double gap = shown > 0 ? Spacing : 0;
            least += widths[i] + gap;
            gaps += gap;
            shown++;
        }
        double room = Math.Max(0, availableSize.Width - gaps - listed);
        double excess = double.IsInfinity(room) ? 0 : total - room;
        // One that gives way first does so before any other gives a pixel, and before the row takes the room it frees.
        double free = Children.OfType<IGivesWayFirst>().Sum(c => c.LeavesFree);
        double before = double.IsInfinity(room) ? 0 : total - Math.Max(0, room - free);
        for (int i = Children.Count - 1; i >= 0 && before > 0; i--)
        {
            if (Children[i] is IGivesWayFirst first)
            {
                double give = Math.Min(before, Math.Max(0, widths[i] - LeastOf(first, Children[i])));
                widths[i] -= give;
                before -= give;
                excess -= give;
            }
        }
        for (int i = Children.Count - 1; i >= 0 && excess > 0; i--)
        {
            if (Children[i] is IGivesWayFirst)
            {
                continue;
            }
            double give = Math.Min(excess, Math.Max(0, widths[i] - Math.Max(Least(Children[i], i), Readable(Children[i]))));
            widths[i] -= give;
            excess -= give;
        }
        // Every other at its least: one kept whole that goes whole narrows to its own least first, last first.
        for (int i = Children.Count - 1; i >= 0 && excess > 0; i--)
        {
            if (Children[i].IsVisible && KeptLeast(Children[i]) is { } own)
            {
                double give = Math.Min(excess, Math.Max(0, widths[i] - own));
                widths[i] -= give;
                excess -= give;
            }
        }
        // Then one that keeps a readable room gives it up, last first, down to its least.
        for (int i = Children.Count - 1; i >= 0 && excess > 0; i--)
        {
            if (Children[i].IsVisible && Readable(Children[i]) > 0 && Children[i] is not IGivesWayFirst)
            {
                double give = Math.Min(excess, Math.Max(0, widths[i] - Least(Children[i], i)));
                widths[i] -= give;
                excess -= give;
            }
        }
        // Then one kept whole gives way too, last first, ending in its ellipsis, not at the row's edge.
        for (int i = Children.Count - 1; i >= 0 && excess > 0; i--)
        {
            if (Children[i].IsVisible && GetKeepsWidth(Children[i]))
            {
                double give = Math.Min(excess, widths[i]);
                widths[i] -= give;
                excess -= give;
            }
        }
        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsVisible && HandsBack(Children[i]))
            {
                RoomGiven.Measure(Children[i], widths[i], availableSize.Height);
                HandBack(i, whole);
            }
        }
        double height = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsVisible && HandsBack(Children[i]))
            {
                height = Math.Max(height, Children[i].DesiredSize.Height);
                continue;
            }
            // The tab cut at the row's end is laid out whole, drawn as far as the room goes.
            RoomGiven.Measure(Children[i], i == cut ? whole[i] : widths[i], availableSize.Height);
            height = Math.Max(height, Children[i].DesiredSize.Height);
            if (Children[i] is IGivesWayFirst)
            {
                // It gives way by whole parts (a menu's title), so it may want less than it was given: no gap after it.
                widths[i] = Math.Min(widths[i], Children[i].DesiredSize.Width);
            }
        }
        if (lister is not null && gone != 0)
        {
            height = Math.Max(height, lister.DesiredSize.Height);
        }
        // A row of tabs short of room fills it, the cut one taking what the others leave before the lister.
        if (cut >= 0 && widths.Sum() + gaps + listed + Spacing >= availableSize.Width)
        {
            cut = -1;
        }
        // Avalonia arranges no row measured again in other room while its place stays: its parts would keep their old widths.
        if (!widths.AsSpan().SequenceEqual(laid) || gone != laidGone || cut != laidCut)
        {
            InvalidateArrange();
            (this.GetVisualParent() as Layoutable)?.InvalidateArrange();
        }
        return new Size(cut >= 0 ? availableSize.Width : widths.Sum() + gaps + listed, height);
    }

    /// <summary>What deals the room to this row by its widths, one of which has changed, deals it again: a row it stands in or
    /// is held by a part of (<see cref="RowIn"/>), a toolbar's or a tool window's bar. Measured again alone, as its words
    /// changed with the language, the row would keep the room given before, as it asks no other than that.</summary>
    private void TellHolder()
    {
        for (Visual? at = this.GetVisualParent(); at is not null; at = at.GetVisualParent())
        {
            if (at is ShrinkingRow or ToolbarRow or ToolWindows.ToolFlow)
            {
                ((Layoutable)at).InvalidateMeasure();
                return;
            }
            if (at is not (Avalonia.Controls.Presenters.ContentPresenter or Avalonia.Controls.Presenters.ItemsPresenter or ContentControl or ItemsControl or Panel { Children.Count: 1 }))
            {
                return;
            }
        }
    }

    /// <summary>The room a child just measured takes less than it was cut to, given to those before it that are cut, the
    /// nearest first, up to what each wants (<paramref name="whole"/>).</summary>
    private void HandBack(int i, double[] whole)
    {
        double left = Math.Max(0, widths[i] - Children[i].DesiredSize.Width);
        widths[i] -= left;
        for (int j = i - 1; j >= 0 && left > 0; j--)
        {
            double taken = Children[j].IsVisible && !Gone(j) ? Math.Min(left, Math.Max(0, whole[j] - widths[j])) : 0;
            widths[j] += taken;
            left -= taken;
        }
    }

    /// <summary>Whether a child goes whole where the row has no room for it: one marked so, or a tab not open in a row of
    /// tabs.</summary>
    private bool Goes(Control child) => MarkedGoing(child) || (holdsTabs && !IsOpenTab(child));

    /// <summary>Whether a child is marked to go whole, as one held elsewhere or going with another is.</summary>
    private static bool MarkedGoing(Control child) => GetGoesWhole(child) || GetHeldElsewhere(child) || GetGoesWith(child) is not null;

    /// <summary>Whether a child is the open tab: a toggle checked, or one its list's presenter holds.</summary>
    private static bool IsOpenTab(Control child) => child switch
    {
        ToggleButton tab => tab.IsChecked == true,
        _ => ItemOf(child) is ToggleButton { IsChecked: true },
    };

    /// <summary>The least a child that gives way first gives way to, its margin in it.</summary>
    private static double LeastOf(IGivesWayFirst first, Control child) => first.LeastWidth + child.Margin.Left + child.Margin.Right;

    /// <summary>The least a child shown takes in the row, at most what it wants.</summary>
    private double LeastOf(Control child, int i) =>
        Math.Min(widths[i], child is IGivesWayFirst first ? LeastOf(first, child) : KeptLeast(child) ?? Least(child, i));

    /// <summary>The least a child kept whole that goes whole narrows to before it goes, its margin in it: its own (declared,
    /// or its row's), or none, as one with no least of its own is never cut.</summary>
    private static double? KeptLeast(Control child)
    {
        if (!GetKeepsWidth(child) || !MarkedGoing(child))
        {
            return null;
        }
        double least = Declared(child);
        if (RowIn(child) is { } row)
        {
            least = Math.Max(least, row.LeastWidth);
        }
        return least > 0 ? least + child.Margin.Left + child.Margin.Right : null;
    }

    /// <summary>The least a child gives way to in a row, past its MinWidth, which leaves it as it is anywhere else: a closable
    /// tab's few letters, its ellipsis and its ×.</summary>
    public static readonly AttachedProperty<double> LeastProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, double>("Least");

    public static double GetLeast(Control child) => child.GetValue(LeastProperty);

    public static void SetLeast(Control child, double value) => child.SetValue(LeastProperty, value);

    private double Least(Control child, int i)
    {
        if (!double.IsNaN(child.Width) || GetKeepsWidth(child))
        {
            return widths[i];
        }
        double least = Declared(child);
        if (ItemOf(child) is { } item)
        {
            least = Math.Max(least, Declared(item) + item.Margin.Left + item.Margin.Right);
        }
        if (RowIn(child) is { } row)
        {
            least = Math.Max(least, row.LeastWidth);
        }
        else if (least <= 0 && Goes(child))
        {
            // Nothing says how far it may be cut, so it is never cut: whole, or gone.
            return widths[i];
        }
        return least + child.Margin.Left + child.Margin.Right;
    }

    private static double Declared(Control child) => Math.Max(child.MinWidth, child.GetValue(LeastProperty));

    /// <summary>A row of parts a child is or holds (a window's tabs, as a list's panel), whose least is the child's.</summary>
    private static ShrinkingRow? RowIn(Control? child) => child switch
    {
        ShrinkingRow row => row,
        ItemsControl { ItemsPanelRoot: ShrinkingRow row } => row,
        // A panel whose one child is a row (a header's Strip, its tabs laid in a row of tabs).
        Panel { Children: [ShrinkingRow row] } => row,
        ContentControl { Content: Control content } => RowIn(content),
        Avalonia.Controls.Presenters.ContentPresenter { Child: { } content } => RowIn(content),
        _ => null,
    };

    /// <summary>The room a child keeps, past its least, until every child kept whole that goes whole is at its own least:
    /// a commit's subject, cut to its first letters only once its ref's label has narrowed. Its least still decides when
    /// one goes whole.</summary>
    public static readonly AttachedProperty<double> ReadableProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, double>("Readable");

    public static double GetReadable(Control child) => child.GetValue(ReadableProperty);

    public static void SetReadable(Control child, double value) => child.SetValue(ReadableProperty, value);

    /// <summary>The readable room a child keeps, its margin in it; 0 for none.</summary>
    private static double Readable(Control child) => GetReadable(child) is > 0 and var room ? room + child.Margin.Left + child.Margin.Right : 0;

    /// <summary>A child that gives way last, so those before it give way first: a package's version and its tags after its
    /// name, which is cut before them; only where every other is at its least is it cut too. One that goes whole too, with
    /// a least of its own (a commit's ref label and its badge), narrows to that least first, and goes once the row cannot
    /// hold it there.</summary>
    public static readonly AttachedProperty<bool> KeepsWidthProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, bool>("KeepsWidth");

    public static bool GetKeepsWidth(Control child) => child.GetValue(KeepsWidthProperty);

    public static void SetKeepsWidth(Control child, bool value) => child.SetValue(KeepsWidthProperty, value);

    /// <summary>A child that gives way by whole parts, so it may take less than it is cut to (a ref's label, its remote's
    /// name gone for its initial): the room it leaves goes back to those before it that are cut.</summary>
    public static readonly AttachedProperty<bool> HandsBackProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, bool>("HandsBack");

    public static bool GetHandsBack(Control child) => child.GetValue(HandsBackProperty);

    public static void SetHandsBack(Control child, bool value) => child.SetValue(HandsBackProperty, value);

    /// <summary>Whether a child hands back the room it leaves: one marked so, or a row of tabs, which gives way by whole
    /// tabs, so what follows it (a tool window header's button after its tabs) stands right after its last.</summary>
    private static bool HandsBack(Control child) => GetHandsBack(child) || RowIn(child) is { HoldsTabs: true };

    /// <summary>A child that stands at the row's end, it and those after it, the room the row has beyond its children's
    /// between them and those before: a row's detail (<see cref="ListRow.DetailText"/>), which, after its name, still gives
    /// way first.</summary>
    public static readonly AttachedProperty<bool> AtEndProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, bool>("AtEnd");

    public static bool GetAtEnd(Control child) => child.GetValue(AtEndProperty);

    public static void SetAtEnd(Control child, bool value) => child.SetValue(AtEndProperty, value);

    /// <summary>A child that goes whole where the row cannot hold every child at its least, the last first, before any is
    /// cut below its least: out of sight, as the main menu's titles go behind its button. One with no least of its own is
    /// never cut.</summary>
    public static readonly AttachedProperty<bool> GoesWholeProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, bool>("GoesWhole");

    public static bool GetGoesWhole(Control child) => child.GetValue(GoesWholeProperty);

    public static void SetGoesWhole(Control child, bool value) => child.SetValue(GoesWholeProperty, value);

    /// <summary>A child that goes whole with another child of its row that goes whole, never before or without it, wherever
    /// it stands: a bar's rule with the group after it, so none is left at the bar's end, or a pager's First Page with its
    /// Last Page.</summary>
    public static readonly AttachedProperty<Control?> GoesWithProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, Control?>("GoesWith");

    public static Control? GetGoesWith(Control child) => child.GetValue(GoesWithProperty);

    public static void SetGoesWith(Control child, Control? value) => child.SetValue(GoesWithProperty, value);

    /// <summary>A child in sight only while another child of its row that goes whole has gone, in whose place it stands: a
    /// button that opens what the row has no room for.</summary>
    public static readonly AttachedProperty<Control?> StandsInForProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, Control?>("StandsInFor");

    public static Control? GetStandsInFor(Control child) => child.GetValue(StandsInForProperty);

    public static void SetStandsInFor(Control child, Control? value) => child.SetValue(StandsInForProperty, value);

    /// <summary>A child whose action is held elsewhere too (a header's Close and Hide, which its Options hold): it goes
    /// whole as one that goes whole does, the last first, and in a <see cref="ToolbarRow"/>'s end group before the start
    /// group's first part gives way (<see cref="LeastFirstWhole"/>), so a header's title stays whole while it can.</summary>
    public static readonly AttachedProperty<bool> HeldElsewhereProperty = AvaloniaProperty.RegisterAttached<ShrinkingRow, Control, bool>("HeldElsewhere");

    public static bool GetHeldElsewhere(Control child) => child.GetValue(HeldElsewhereProperty);

    public static void SetHeldElsewhere(Control child, bool value) => child.SetValue(HeldElsewhereProperty, value);

    /// <summary>Whether a child has gone whole as its row was last measured, so what it shows is shown elsewhere.</summary>
    public static bool HasGone(Control child) => child.GetVisualParent() is ShrinkingRow row && row.Gone(row.Children.IndexOf(child));

    /// <summary>A child leaving its row stands as it did before the row had it, one gone whole in sight again.</summary>
    public static void Bring(Control child) => Show(child, true);

    private bool Gone(int i) => i is >= 0 and < 64 && (gone & (1UL << i)) != 0;

    /// <summary>An item a list's container holds (a row's panel of an ItemsControl's tabs), or a holder's content (a tool
    /// window header's view switch), whose least width is its holder's.</summary>
    private static Control? ItemOf(Control child) => child switch
    {
        Avalonia.Controls.Presenters.ContentPresenter { Child: { } item } => item,
        ContentControl { Content: Control item } => item,
        _ => null,
    };

    protected override Size ArrangeOverride(Size finalSize)
    {
        (laid, laidGone, laidCut) = (widths, gone, cut);
        double x = 0;
        for (int i = 0; i < Children.Count && i < widths.Length; i++)
        {
            Control child = Children[i];
            if (GetAtEnd(child) && (i == 0 || !GetAtEnd(Children[i - 1])))
            {
                x = Math.Max(x, finalSize.Width - EndWidth(i));
            }
            // A tab may go whole then open, so stay, in a row of tabs.
            if (i != cut && (holdsTabs || MarkedGoing(child) || GetStandsInFor(child) is not null || IsPassedOver(child)))
            {
                Show(child, !Gone(i));
            }
            if (holdsTabs)
            {
                child.Clip = null;
            }
            if (Gone(i))
            {
                if (i != cut)
                {
                    child.Arrange(default);
                }
                continue;
            }
            child.Arrange(new Rect(x, 0, widths[i], finalSize.Height));
            // Narrowed to nothing, or to less than its ellipsis takes, it is seen by nobody: the keys and a reader pass it over too.
            if (child.IsVisible && i != cut && (child.Bounds.Width <= 0 || child.Bounds.Height <= 0))
            {
                Show(child, false);
            }
            x += widths[i] + (child.IsVisible ? Spacing : 0);
        }
        double listerAt = cut >= 0 && lister is not null ? finalSize.Width - lister.DesiredSize.Width : x;
        if (cut >= 0 && cut < Children.Count)
        {
            // Laid out whole after the others and drawn as far as the room goes, so its start shows there are more.
            Control cutTab = Children[cut];
            double drawn = listerAt - Spacing - x - cutTab.Margin.Left;
            Show(cutTab, drawn > 0, cut: true);
            cutTab.Arrange(drawn > 0 ? new Rect(x, 0, cutTab.DesiredSize.Width, finalSize.Height) : default);
            cutTab.Clip = drawn > 0 ? new Avalonia.Media.RectangleGeometry(new Rect(0, 0, drawn, finalSize.Height)) : null;
        }
        if (lister is not null)
        {
            Show(lister, gone != 0);
            lister.Arrange(gone != 0 ? new Rect(listerAt, 0, lister.DesiredSize.Width, finalSize.Height) : default);
        }
        if (holdsTabs)
        {
            sight.Saw([.. Children.Where(child => child.IsVisible)], Children.Where((child, i) => child.IsVisible && !Gone(i)));
        }
        return finalSize;
    }

    /// <summary>The room the children from <paramref name="first"/> on take, laid side by side as the row lays them.</summary>
    private double EndWidth(int first)
    {
        double width = 0;
        bool any = false;
        for (int i = first; i < Children.Count && i < widths.Length; i++)
        {
            if (!Gone(i) && Children[i].IsVisible)
            {
                width += widths[i] + (any ? Spacing : 0);
                any = true;
            }
        }
        return width;
    }
}

/// <summary>A child of a <see cref="ShrinkingRow"/> that gives way before the others do, down to its least: the main
/// menu's bar, its menus going behind its button one by one before the project's and branch's names narrow.</summary>
public interface IGivesWayFirst
{
    /// <summary>The least it takes, known once it has been measured.</summary>
    double LeastWidth { get; }

    /// <summary>The room beside the row it gives way to keep free while it has more to give (the title bar's caption,
    /// which moves the window).</summary>
    double LeavesFree { get; }
}
