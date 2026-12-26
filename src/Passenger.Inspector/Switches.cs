using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.Core;

namespace Passenger.Inspector;

/// <summary>The parts of an Avalonia page that show one thing at a time, and what shows them (<see cref="PreviewSwitches"/>): a
/// tab control's tabs, a tabbed or carousel page's pages, a carousel's items, an expander, a tree's item. A property a
/// binding gives is let go of first, on what the designer drew alone, which its next load makes anew: chosen in a preview,
/// a tab is never written to the page's view model.</summary>
internal static class Switches
{
    /// <summary>The parts among the objects a page is made of, each placed where the page's own text writes it.</summary>
    public static IReadOnlyList<PreviewSwitch> In(IEnumerable<AvaloniaObject> made, Func<object, PreviewPlace?> placeOf)
    {
        List<PreviewSwitch> parts = [];
        foreach (AvaloniaObject at in made)
        {
            switch (at)
            {
                // A tabbed page's own tabs are the page's to choose.
                case SelectingItemsControl { TemplatedParent: not SelectingMultiPage } items and (TabControl or Carousel):
                    Add(items, [.. items.Items], items.SelectedIndex, index => Choose(items, index));
                    break;
                case SelectingMultiPage paged:
                    Add(paged, [.. paged.Pages?.Cast<object?>() ?? []], paged.SelectedIndex, index => Choose(paged, index));
                    break;
                case Expander expander:
                    parts.Add(Opened(expander, Expander.IsExpandedProperty));
                    break;
                case TreeViewItem { ItemCount: > 0 } item:
                    parts.Add(Opened(item, TreeViewItem.IsExpandedProperty));
                    break;
            }
        }
        return parts;

        void Add(AvaloniaObject holder, IReadOnlyList<object?> held, int chosen, Action<int> choose)
        {
            PreviewPlace? place = placeOf(holder);
            for (int i = 0; i < held.Count; i++)
            {
                int index = i;
                parts.Add(new PreviewSwitch(holder, i, held[i] is Control part ? placeOf(part) : null, place, chosen == i, Closes: false, _ => choose(index)));
            }
        }

        PreviewSwitch Opened(AvaloniaObject opened, AvaloniaProperty<bool> isOpen) => new(opened, 0, placeOf(opened), null, opened.GetValue(isOpen) is true, Closes: true, open =>
        {
            LetGo(opened, isOpen);
            opened.SetValue(isOpen, open);
        });
    }

    /// <summary>The part of a drawn page a press at a point is on: a tab by its header, what opens by the button of its own that
    /// opens it; null for none. Found by the layout as it stands, as a hit test of Avalonia's goes by what was last rendered,
    /// which a tab only just shown isn't yet.</summary>
    public static PreviewSwitch? At(TopLevel top, Point at, IReadOnlyList<PreviewSwitch> parts)
    {
        return Inspector.Below(top).Reverse().Select(PartOf).FirstOrDefault(part => part is not null);

        PreviewSwitch? PartOf(Visual shown)
        {
            if (shown is TabItem tab && ItemsControl.ItemsControlFromItemContainer(tab) is TabControl tabs && IsUnder(tab))
            {
                int index = tabs.IndexFromContainer(tab);
                object holder = tabs.TemplatedParent is SelectingMultiPage paged ? paged : tabs;
                return parts.FirstOrDefault(part => part.Holder == holder && part.Index == index);
            }
            return shown is ToggleButton { TemplatedParent: { } opened } && IsUnder(shown) ? parts.FirstOrDefault(part => part.Closes && part.Holder == opened) : null;
        }

        bool IsUnder(Visual shown) => shown.IsEffectivelyVisible && shown.GetSelfAndVisualAncestors().All(v => (v != shown && !v.ClipToBounds)
            || (top.TranslatePoint(at, v) is { } inside && new Rect(v.Bounds.Size).Contains(inside)));
    }

    private static void Choose(SelectingItemsControl items, int index)
    {
        for (int i = 0; i < items.ItemCount; i++)
        {
            if (items.ContainerFromIndex(i) is { } container)
            {
                LetGo(container, SelectingItemsControl.IsSelectedProperty);
            }
        }
        LetGo(items, SelectingItemsControl.SelectedItemProperty);
        LetGo(items, SelectingItemsControl.SelectedValueProperty);
        LetGo(items, SelectingItemsControl.SelectedIndexProperty);
        items.SelectedIndex = index;
    }

    private static void Choose(SelectingMultiPage paged, int index)
    {
        LetGo(paged, SelectingMultiPage.SelectedIndexProperty);
        LetGo(paged, SelectingMultiPage.SelectedPageProperty);
        paged.SelectedIndex = index;
    }

    /// <summary>A property's binding let go of where it stands, so what is chosen here is never written through it.</summary>
    private static void LetGo(AvaloniaObject of, AvaloniaProperty property) => (BindingOperations.GetBindingExpressionBase(of, property) as IDisposable)?.Dispose();
}
