using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Design;
using System.Windows.Forms.Design.Behavior;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>The surface's components as the design names and places them: each by its name, a part a container makes of its
/// own (a SplitContainer's Panel1) by its full name through its holder's ("splitContainer1.Panel1"); each under the
/// component holding it, a control under its parent, a strip's item under its strip or menu item, a list's column under its
/// list; those that draw nothing and belong to no other in the tray (none's). Shown ones have their box in the frame, the
/// rest (a tab page not chosen, a menu's items, a column) none.</summary>
internal static class Components
{
    /// <summary>A component's name as the design knows it: its full name where a container's own part is it.</summary>
    public static string NameOf(IComponent component, Control root) => component == root ? string.Empty
        : component.Site is INestedSite { FullName: { } full } ? full : component.Site?.Name ?? string.Empty;

    /// <summary>A component by its name as the design knows it, the root's empty; null where the form has none of it.</summary>
    public static IComponent? Find(IDesignerHost host, Control root, string name)
    {
        if (name.Length == 0)
        {
            return root;
        }
        if (host.Container.Components[name] is { } held)
        {
            return held;
        }
        return Controls(root).FirstOrDefault(c => Own(c) && NameOf(c, root) == name);
    }

    private static IEnumerable<Control> Controls(Control holder)
    {
        foreach (Control control in holder.Controls)
        {
            yield return control;
            foreach (Control inside in Controls(control))
            {
                yield return inside;
            }
        }
    }

    /// <summary>The component a component belongs to, by its name: a control's parent's, a strip item's strip's or menu item's,
    /// a column's list's; null for one in the tray, which belongs to none, and for the root.</summary>
    public static string? OwnerOf(IComponent component, Control root) => component switch
    {
        _ when component == root => null,
        Control { Parent: { } parent } => Named(parent, root),
        ToolStripItem { OwnerItem: { } item } => Named(item, root),
        ToolStripItem { Owner: { } strip } => Named(strip, root),
        ColumnHeader { ListView: { } list } => Named(list, root),
        DataGridViewColumn { DataGridView: { } grid } => Named(grid, root),
        _ => null,
    };

    /// <summary>The name of the nearest component a control or item is or lies in that the design names.</summary>
    private static string Named(IComponent component, Control root)
    {
        for (object? at = component; at is not null; at = at is Control control ? control.Parent : null)
        {
            if (at == root)
            {
                return string.Empty;
            }
            if (at is IComponent { Site: not null } sited)
            {
                return NameOf(sited, root);
            }
        }
        return string.Empty;
    }

    /// <summary>Every component's box: the root's, then what each control holds in turn (its controls, a strip's items and
    /// their items), then the rest of the container's (the tray's, a list's columns).</summary>
    public static List<DesignedBox> Boxes(IDesignerHost host, Control root, Point origin, int bar)
    {
        Size bars = Passenger.Inspector.WinForms.ControlDrawing.BarsOf(root);
        List<DesignedBox> boxes =
        [
            new DesignedBox(string.Empty, root.GetType().Name, null, 0, 0, root.ClientSize.Width + bars.Width, bar + root.ClientSize.Height + bars.Height, true)
            {
                DefaultEvent = DefaultEvent(root),
                Stopped = Stopped.Of(root, host),
                ClientX = 0,
                ClientY = bar,
                ClientWidth = root.ClientSize.Width,
                ClientHeight = root.ClientSize.Height,
                Scaling = Scaling(root),
                Snaps = Snaps(root, host, root.Parent is { } frame ? Framed(frame.RectangleToScreen(root.Bounds), origin) : Rectangle.Empty),
            },
        ];
        HashSet<IComponent> placed = [root];
        Walk(root, host, root, origin, boxes, placed, shown: true);
        foreach (IComponent rest in host.Container.Components.Cast<IComponent>().Where(c => !placed.Contains(c)))
        {
            string? owner = OwnerOf(rest, root);
            if (owner is null && TypeDescriptor.GetAttributes(rest)[typeof(DesignTimeVisibleAttribute)] is DesignTimeVisibleAttribute { Visible: false })
            {
                continue;
            }
            // A tray component's box is drawn nowhere; its place says where it stands in the tray.
            Point tray = TypeDescriptor.GetProperties(rest)["TrayLocation"]?.GetValue(rest) is Point kept ? kept : Point.Empty;
            boxes.Add(Box(rest, root, owner, new Rectangle(tray, Size.Empty), false));
        }
        return boxes;
    }

    private static DesignedBox Box(IComponent component, Control root, string? owner, Rectangle at, bool holds) =>
        new(NameOf(component, root), component is Absent { Stands: { } stop } ? stop.Type : component.GetType().Name, owner, at.X, at.Y, at.Width, at.Height, holds)
        {
            DefaultEvent = DefaultEvent(component),
            Place = ListOf(component) is { } list ? list.IndexOf(component) : null,
            Places = ListOf(component)?.Count ?? 0,
            Control = component is Control,
            TabPlace = (component as Control)?.TabIndex,
            Text = component is ToolStripItem and not ToolStripSeparator ? ((ToolStripItem)component).Text : null,
            Items = component switch
            {
                StatusStrip => new DesignItems("Items", typeof(ToolStripStatusLabel).FullName!),
                MenuStrip or ToolStripDropDown => new DesignItems("Items", typeof(ToolStripMenuItem).FullName!),
                ToolStrip => new DesignItems("Items", typeof(ToolStripButton).FullName!),
                ToolStripDropDownItem => new DesignItems("DropDownItems", typeof(ToolStripMenuItem).FullName!),
                _ => null,
            },
            Laid = component switch
            {
                Control control => new DesignBounds(control.Left, control.Top, control.Width, control.Height),
                ToolStripItem item => new DesignBounds(item.Bounds.X, item.Bounds.Y, item.Width, item.Height),
                _ => null,
            },
            Tray = TypeDescriptor.GetProperties(component)["TrayLocation"]?.GetValue(component) is Point place ? new DesignBounds(place.X, place.Y, 0, 0) : null,
            Scaling = component is Control scaled ? Scaling(scaled) : null,
        };

    /// <summary>What Windows Forms' scaling changes of a control besides its bounds, as it stands.</summary>
    public static DesignScaling Scaling(Control control) =>
        new(Sides(control.Margin), Sides(control.Padding), [control.MinimumSize.Width, control.MinimumSize.Height], [control.MaximumSize.Width, control.MaximumSize.Height])
        {
            Dimensions = control is ContainerControl container ? [container.CurrentAutoScaleDimensions.Width, container.CurrentAutoScaleDimensions.Height] : null,
            Border = ControlStyling.Adorned(control),
            FixedWidth = ControlStyling.Styled(control, ControlStyles.FixedWidth),
            FixedHeight = ControlStyling.Styled(control, ControlStyles.FixedHeight),
        };

    private static int[] Sides(Padding padding) => [padding.Left, padding.Top, padding.Right, padding.Bottom];

    /// <summary>The list a component is an item of, in order (a strip's or a menu item's items, a list's or a grid's columns, a
    /// tab control's pages); none for one of no such list.</summary>
    public static System.Collections.IList? ListOf(IComponent component) => component switch
    {
        ToolStripItem { OwnerItem: ToolStripDropDownItem menu } => menu.DropDownItems,
        ToolStripItem { Owner: { } strip } => strip.Items,
        ColumnHeader { ListView: { } list } => list.Columns,
        DataGridViewColumn { DataGridView: { } grid } => grid.Columns,
        TabPage { Parent: TabControl tabs } => tabs.TabPages,
        _ => null,
    };

    /// <summary>The boxes of what a control holds: its controls (those not shown, a tab page not chosen, with none), a strip's
    /// items and the items under them. A designer's own controls are left out, a strip's Type Here sited as its strip and a
    /// context menu's stand-in menu, whose item is sited as the menu's part.</summary>
    private static void Walk(Control holder, IDesignerHost host, Control root, Point origin, List<DesignedBox> boxes, HashSet<IComponent> placed, bool shown)
    {
        if (holder is ToolStrip strip && Own(strip))
        {
            Items(strip.Items, strip, host, root, origin, boxes, placed, shown);
        }
        foreach (Control control in holder.Controls.Cast<Control>().Where(c => !Hosted(c, holder)))
        {
            bool drawn = shown && control.IsHandleCreated && Visible(control);
            if (Own(control))
            {
                placed.Add(control);
                Rectangle at = drawn ? Framed(control.Parent!.RectangleToScreen(control.Bounds), origin) : Rectangle.Empty;
                Rectangle? client = drawn ? Framed(control.RectangleToScreen(control.ClientRectangle), origin) : null;
                boxes.Add(Box(control, root, Named(holder, root), at, host.GetDesigner(control) is ParentControlDesigner) with
                {
                    Snaps = drawn ? Snaps(control, host, at) : null,
                    Stopped = Stopped.Of(control, host),
                    Tab = shown && control is TabPage page && holder is TabControl { IsHandleCreated: true } tabs ? TabOf(tabs, page, origin) : null,
                    ClientX = client?.X,
                    ClientY = client?.Y,
                    ClientWidth = client?.Width,
                    ClientHeight = client?.Height,
                });
            }
            Walk(control, host, root, origin, boxes, placed, drawn);
        }
    }

    /// <summary>A page's tab in the frame, as its tab control draws it; none for one scrolled out of its row.</summary>
    private static DesignBounds? TabOf(TabControl tabs, TabPage page, Point origin)
    {
        Rectangle tab = Rectangle.Intersect(tabs.GetTabRect(tabs.TabPages.IndexOf(page)), tabs.ClientRectangle);
        return tab.IsEmpty ? null : Framed(tabs.RectangleToScreen(tab), origin) is var at ? new DesignBounds(at.X, at.Y, at.Width, at.Height) : null;
    }

    /// <summary>Whether a control is a strip item's own (a tool strip's text box), sited under its item's name: the item is the design's.</summary>
    private static bool Hosted(Control control, Control holder) => holder is ToolStrip strip && strip.Items.OfType<ToolStripControlHost>().Any(h => h.Control == control);

    /// <summary>Whether a control is one of the design's, sited as itself.</summary>
    private static bool Own(Control control) => control.Site?.Component == control;

    /// <summary>A strip's or a menu item's items, a box each (the designer's own, a strip's Type Here, sited in no container,
    /// left out): one the strip shows where it is, the rest, a menu's or one the strip has no room for, with none.</summary>
    private static void Items(ToolStripItemCollection items, IComponent owner, IDesignerHost host, Control root, Point origin, List<DesignedBox> boxes, HashSet<IComponent> placed, bool shown)
    {
        foreach (ToolStripItem item in items.Cast<ToolStripItem>().Where(i => i.Site is not null))
        {
            placed.Add(item);
            // Visible says false for any item of a strip whose window is never shown; one out of room is placed in the overflow's menu.
            Rectangle at = shown && owner is ToolStrip strip && item.Available && item.Placement == ToolStripItemPlacement.Main ? Framed(strip.RectangleToScreen(item.Bounds), origin) : Rectangle.Empty;
            boxes.Add(Box(item, root, Named(owner, root), at, false));
            if (item is ToolStripDropDownItem { HasDropDownItems: true } menu)
            {
                Items(menu.DropDownItems, menu, host, root, origin, boxes, placed, shown: false);
            }
        }
    }

    /// <summary>The lines a control's designer snaps by, each placed in the frame from the control's window, which Windows
    /// Forms measures them from; none where its designer gives none.</summary>
    private static List<DesignSnap>? Snaps(Control control, IDesignerHost host, Rectangle window)
    {
        if (host.GetDesigner(control) is not ControlDesigner designer)
        {
            return null;
        }
        try
        {
            return [.. designer.SnapLines.Cast<SnapLine>().Select(l => new DesignSnap(l.SnapLineType.ToString(), (l.IsVertical ? window.X : window.Y) + l.Offset, l.Filter))];
        }
        catch (Exception unread) when (unread is InvalidOperationException or NullReferenceException or ArgumentException)
        {
            // A designer that cannot say its lines leaves the control to be placed freely.
            StandardOutput.Log.WriteLine($"{control.Site?.Name}'s snap lines did not read: {unread.Message}");
            return null;
        }
    }

    /// <summary>Whether a control is shown as the design has it: the designer's shadowed Visible aside, its window's style.</summary>
    private static bool Visible(Control control) => Passenger.Inspector.WinForms.ControlDrawing.Shows(control);

    internal static Rectangle Framed(Rectangle screen, Point origin) => new(screen.X - origin.X, screen.Y - origin.Y, screen.Width, screen.Height);

    /// <summary>The event a double click on a component hooks, as its type's <c>[DefaultEvent]</c> says.</summary>
    private static string? DefaultEvent(object component) => TypeDescriptor.GetDefaultEvent(component)?.Name;

    /// <summary>Shows the tab page a component lies in (a page itself, or what one holds), as a design shows the page of what is chosen.</summary>
    public static void Reveal(IComponent? component)
    {
        for (Control? at = component as Control; at is not null; at = at.Parent)
        {
            if (at is TabPage page && page.Parent is TabControl tabs && tabs.SelectedTab != page)
            {
                tabs.SelectedTab = page;
            }
        }
    }
}
