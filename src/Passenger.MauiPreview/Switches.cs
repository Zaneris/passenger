using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Passenger.Core;
using Page = Microsoft.Maui.Controls.Page;
using TabbedPage = Microsoft.Maui.Controls.TabbedPage;
using TabItem = Avalonia.Controls.TabItem;
using Visual = Avalonia.Visual;

namespace Passenger.MauiPreview;

/// <summary>The parts of a MAUI page that show one thing at a time, and what shows them (<see cref="PreviewSwitches"/>): a tabbed
/// page's pages, and a Shell's items, its tabs and the tabs inside one. Bindings to what is chosen are let go of first, on what was drawn alone, which the next drawing makes
/// anew: chosen in a preview, a tab is never written to the page's view model.</summary>
internal static class Switches
{
    /// <summary>The parts of a page and what it holds, each placed where the page's own text writes it.</summary>
    public static IReadOnlyList<PreviewSwitch> In(IVisualTreeElement root, Func<object, PreviewPlace?> placeOf)
    {
        List<PreviewSwitch> parts = [];
        Stack<IVisualTreeElement> next = new([root]);
        while (next.TryPop(out IVisualTreeElement? at))
        {
            switch (at)
            {
                case TabbedPage tabbed:
                    Add(tabbed, [.. tabbed.Children], tabbed.CurrentPage, TabbedPage.SelectedItemProperty, page => tabbed.CurrentPage = page);
                    break;
                case Shell shell:
                    Add(shell, [.. shell.Items], shell.CurrentItem, Shell.CurrentItemProperty, item => shell.CurrentItem = item);
                    foreach (ShellItem item in shell.Items)
                    {
                        Add(item, [.. item.Items], item.CurrentItem, ShellItem.CurrentItemProperty, section => item.CurrentItem = section);
                        foreach (ShellSection section in item.Items)
                        {
                            Add(section, [.. section.Items], section.CurrentItem, ShellSection.CurrentItemProperty, content => section.CurrentItem = content);
                        }
                    }
                    break;
            }
            foreach (IVisualTreeElement child in at.GetVisualChildren().Reverse())
            {
                next.Push(child);
            }
        }
        return parts;

        void Add<T>(BindableObject holder, IReadOnlyList<T> held, T? shown, BindableProperty chosen, Action<T> choose)
            where T : BindableObject
        {
            if (held.Count < 2)
            {
                return;
            }
            PreviewPlace? place = placeOf(holder);
            for (int i = 0; i < held.Count; i++)
            {
                T part = held[i];
                parts.Add(new PreviewSwitch(holder, i, PlaceOf(part), place, ReferenceEquals(shown, part), Closes: false, _ =>
                {
                    holder.RemoveBinding(chosen);
                    choose(part);
                }));
            }
        }

        // MAUI makes the item and the section round a ShellContent written straight into its Shell or TabBar: they stand at its place.
        PreviewPlace? PlaceOf(object part) => placeOf(part) ?? part switch
        {
            ShellItem { Items: [{ } only] } => PlaceOf(only),
            ShellSection { Items: [{ } only] } => PlaceOf(only),
            _ => null,
        };
    }

    /// <summary>The part of a drawn page a press at a point is on: a tab, by its place in the strip of the control the tabbed page
    /// is drawn by; null for none.</summary>
    public static PreviewSwitch? At(TopLevel window, Point at, IReadOnlyList<PreviewSwitch> parts)
    {
        for (Visual? hit = window.InputHitTest(at) as Visual; hit is not null; hit = hit.GetVisualParent())
        {
            if (hit is TabItem tab && ItemsControl.ItemsControlFromItemContainer(tab) is { } strip)
            {
                int index = strip.IndexFromContainer(tab);
                object? holder = HolderOf(strip, parts);
                return parts.FirstOrDefault(part => part.Holder == holder && part.Index == index);
            }
        }
        return null;
    }

    private static object ShellOf(Element item)
    {
        Element at = item;
        while (at is BaseShellItem { Parent: { } parent })
        {
            at = parent;
        }
        return at;
    }

    /// <summary>What a strip of tabs drawn chooses among: a tabbed page's pages, or a Shell's item's tabs, the one strip a Shell
    /// is drawn with (the tabs inside one of them have none).</summary>
    private static object? HolderOf(ItemsControl strip, IReadOnlyList<PreviewSwitch> parts)
    {
        foreach (object holder in parts.Select(part => part.Holder is BaseShellItem { } inside ? ShellOf(inside) : part.Holder).Distinct())
        {
            if (holder is VisualElement { Handler.PlatformView: Visual drawn } && drawn.IsVisualAncestorOf(strip))
            {
                return holder is Shell { CurrentItem: { } item } ? item : holder;
            }
        }
        return null;
    }
}
