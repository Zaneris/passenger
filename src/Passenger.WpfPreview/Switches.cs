using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Passenger.Core;

namespace Passenger.WpfPreview;

/// <summary>The parts of a WPF page that show one thing at a time, and what shows them (<see cref="PreviewSwitches"/>): a tab
/// control's tabs, an expander, a tree's item. A property a binding gives is let go of first, on what was drawn alone, which
/// the next drawing makes anew: chosen in a preview, a tab is never written to the page's view model.</summary>
internal static class Switches
{
    /// <summary>The parts among the objects a page is made of, each placed where the page's own text writes it.</summary>
    public static IReadOnlyList<PreviewSwitch> In(IEnumerable<DependencyObject> made, Func<object, PreviewPlace?> placeOf)
    {
        List<PreviewSwitch> parts = [];
        foreach (DependencyObject at in made.Distinct())
        {
            switch (at)
            {
                case TabControl tabs:
                    PreviewPlace? holder = placeOf(tabs);
                    for (int i = 0; i < tabs.Items.Count; i++)
                    {
                        int index = i;
                        parts.Add(new PreviewSwitch(tabs, i, tabs.Items[i] is TabItem tab ? placeOf(tab) : null, holder, tabs.SelectedIndex == i, Closes: false, _ => Choose(tabs, index)));
                    }
                    break;
                case Expander expander:
                    parts.Add(Opened(expander, placeOf, Expander.IsExpandedProperty));
                    break;
                case TreeViewItem { HasItems: true } item:
                    parts.Add(Opened(item, placeOf, TreeViewItem.IsExpandedProperty));
                    break;
            }
        }
        return parts;
    }

    /// <summary>The part of a drawn page a press at a point is on: a tab by its header, what opens by the button of its own that
    /// opens it; null for none.</summary>
    public static PreviewSwitch? At(Visual drawn, Point at, IReadOnlyList<PreviewSwitch> parts)
    {
        for (DependencyObject? hit = VisualTreeHelper.HitTest(drawn, at)?.VisualHit; hit is not null; hit = VisualTreeHelper.GetParent(hit))
        {
            if (hit is TabItem tab && ItemsControl.ItemsControlFromItemContainer(tab) is TabControl tabs)
            {
                int index = tabs.ItemContainerGenerator.IndexFromContainer(tab);
                return parts.FirstOrDefault(part => part.Holder == tabs && part.Index == index);
            }
            if (hit is ToggleButton { TemplatedParent: { } opened } && parts.FirstOrDefault(part => part.Closes && part.Holder == opened) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static PreviewSwitch Opened(DependencyObject opened, Func<object, PreviewPlace?> placeOf, DependencyProperty isOpen) =>
        new(opened, 0, placeOf(opened), null, (bool)opened.GetValue(isOpen), Closes: true, open =>
        {
            LetGo(opened, isOpen);
            opened.SetValue(isOpen, open);
        });

    private static void Choose(TabControl tabs, int index)
    {
        for (int i = 0; i < tabs.Items.Count; i++)
        {
            if (tabs.ItemContainerGenerator.ContainerFromIndex(i) is { } tab)
            {
                LetGo(tab, Selector.IsSelectedProperty);
            }
        }
        LetGo(tabs, Selector.SelectedItemProperty);
        LetGo(tabs, Selector.SelectedValueProperty);
        LetGo(tabs, Selector.SelectedIndexProperty);
        tabs.SelectedIndex = index;
    }

    /// <summary>A property's binding let go of where it stands, its value kept: another binding of that value, one way, takes its
    /// place first, so the property never passes through another value the page's own binding would write.</summary>
    private static void LetGo(DependencyObject of, DependencyProperty property)
    {
        if (BindingOperations.GetBindingExpressionBase(of, property) is null)
        {
            return;
        }
        if (of.GetValue(property) is { } held)
        {
            BindingOperations.SetBinding(of, property, new Binding { Source = held, Mode = BindingMode.OneWay });
        }
        else
        {
            BindingOperations.ClearBinding(of, property);
        }
    }
}
