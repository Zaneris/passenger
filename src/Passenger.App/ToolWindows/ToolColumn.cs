using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>A tool window's toolbar down its left (the Debug window's): its buttons from the top while they fit, and in a
/// window too short for them all the last ones behind More at its foot. Worked out in the layout from the buttons' own
/// sizes, so hiding none asks for another pass; a button its window hides (Detach while launched) takes no room and is
/// never listed.</summary>
public sealed class ToolColumn : PartsRow
{
    private readonly Button more;
    private readonly List<Control> cut = [];

    /// <summary>Where a button with no room is put: drawn nowhere, the column clipping to itself what a button draws past
    /// its own empty box (its icon), and never hit.</summary>
    private static readonly Rect Nowhere = new(0, -10_000, 0, 0);

    public ToolColumn()
    {
        ClipToBounds = true;
        more = ToolButtons.Of(IconKeys.More, ToolWindowWords.More, () => ShowMore(More, Overflowing, PlacementMode.RightEdgeAlignedTop));
        Children.Add(more);
    }

    public double Spacing { get; init; }

    /// <summary>The buttons the column has no room for, which More lists; none while all fit.</summary>
    public IReadOnlyList<Button> Overflowing => [.. cut.OfType<Button>()];

    /// <summary>More, at the column's foot while some buttons have no room; drawn nowhere otherwise.</summary>
    public Button More => more;

    private IEnumerable<Control> Tools => Children.Where(c => c != more && c.IsVisible);

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0;
        foreach (Control child in Children)
        {
            child.Measure(Size.Infinity);
            width = Math.Max(width, child.DesiredSize.Width);
        }
        Control[] tools = [.. Tools];
        double total = Math.Max(0, tools.Sum(t => t.DesiredSize.Height + Spacing) - Spacing);
        cut.Clear();
        if (total > availableSize.Height)
        {
            double room = availableSize.Height - more.DesiredSize.Height;
            double used = 0;
            int fits = 0;
            while (fits < tools.Length && used + tools[fits].DesiredSize.Height + Spacing <= room)
            {
                used += tools[fits].DesiredSize.Height + Spacing;
                fits++;
            }
            cut.AddRange(tools.Skip(fits));
        }
        return new Size(width, Math.Min(total, availableSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        foreach (Control tool in Tools)
        {
            Show(tool, !cut.Contains(tool));
            if (cut.Contains(tool))
            {
                tool.Arrange(Nowhere);
                continue;
            }
            tool.Arrange(Centred(tool, y, finalSize.Width));
            y += tool.DesiredSize.Height + Spacing;
        }
        Show(more, cut.OfType<Button>().Any());
        more.Arrange(cut.OfType<Button>().Any() ? Centred(more, y, finalSize.Width) : Nowhere);
        return finalSize;
    }

    private static Rect Centred(Control child, double y, double width) =>
        new((width - child.DesiredSize.Width) / 2, y, child.DesiredSize.Width, child.DesiredSize.Height);

    /// <summary>A More button's menu, every toolbar's one way of reaching its buttons with no room (this column's, a row's
    /// gone whole): each button by its tip, doing what a press of it does, a toggle checked as it is, opened at
    /// <paramref name="more"/>.</summary>
    public static void ShowMore(Control more, IEnumerable<Button> overflowing, PlacementMode placement)
    {
        ContextMenu menu = new() { Placement = placement };
        foreach (Button button in overflowing)
        {
            // Named as a screen reader names the button, its action's keys in the menu's column; greyed, its tip says why.
            Words name = ShownWords.Of(button, AutomationProperties.NameProperty) ?? ShownWords.Of(button, ToolTip.TipProperty)
                ?? Words.Verbatim(AutomationProperties.GetName(button) ?? ToolTip.GetTip(button) as string ?? string.Empty);
            Words? whyNot = button.IsEffectivelyEnabled ? null
                : ShownWords.Of(button, ToolTip.TipProperty) ?? (ToolTip.GetTip(button) is string tip ? Words.Verbatim(tip) : name);
            void Press() => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string? action = ActionTips.ActionOf(button);
            MenuItem item = button is ToggleButton toggle ? ListMenus.Toggle(name, toggle.IsChecked == true, _ => Press(), whyNot, action: action)
                : action is not null ? ListMenus.Keyed(name, action, Press, whyNot) : ListMenus.Item(name, Press, whyNot);
            item.Icon = new PathIcon { Data = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(button).OfType<PathIcon>().FirstOrDefault(icon => !icon.Classes.Contains(StyleClasses.Chevron))?.Data };
            menu.Items.Add(item);
        }
        menu.Open(more);
    }
}
