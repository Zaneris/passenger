using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Drawing.Design;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.Design;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>The Toolbox's items: Windows Forms' own, in the groups its designers have always listed them under (the rest it
/// offers under More Controls), then the components of the project's assembly and of each assembly it references that
/// builds on Windows Forms, a group each; every one public (the project's own internal ones too), made by a constructor of no
/// arguments, offered by its <c>[ToolboxItem]</c> and seen at design time, with its <c>[ToolboxBitmap]</c>'s picture.</summary>
internal static class Toolbox
{
    private static readonly (DesignerSaid Group, string[] Names)[] Groups =
    [
        (DesignerSays.CommonControls, ["Button", "CheckBox", "CheckedListBox", "ComboBox", "DateTimePicker", "Label", "LinkLabel", "ListBox", "ListView", "MaskedTextBox",
            "MonthCalendar", "NotifyIcon", "NumericUpDown", "PictureBox", "ProgressBar", "RadioButton", "RichTextBox", "TextBox", "ToolTip", "TreeView", "WebBrowser"]),
        (DesignerSays.Containers, ["FlowLayoutPanel", "GroupBox", "Panel", "SplitContainer", "TabControl", "TableLayoutPanel"]),
        (DesignerSays.MenusAndToolbars, ["ContextMenuStrip", "MenuStrip", "StatusStrip", "ToolStrip", "ToolStripContainer"]),
        (DesignerSays.Data, ["BindingNavigator", "BindingSource", "DataGridView"]),
        (DesignerSays.Components, ["ErrorProvider", "HelpProvider", "ImageList", "Timer"]),
        (DesignerSays.Printing, ["PageSetupDialog", "PrintDialog", "PrintPreviewControl", "PrintPreviewDialog"]),
        (DesignerSays.Dialogs, ["ColorDialog", "FolderBrowserDialog", "FontDialog", "OpenFileDialog", "SaveFileDialog"]),
    ];

    /// <summary>Every item, Windows Forms' first, and what of a library's could not be read; <paramref name="designed"/> (the class on the surface) is left out.</summary>
    public static (List<ToolboxEntry> Items, List<ToolboxLack> Lacks) Listed(Assembly? project, Type designed)
    {
        Dictionary<string, Type> framework = OwnKinds().Where(Placed).ToDictionary(t => t.Name, StringComparer.Ordinal);
        List<ToolboxEntry> listed = [];
        List<ToolboxLack> left = [];
        foreach ((DesignerSaid group, string[] names) in Groups)
        {
            foreach (string name in names)
            {
                if (framework.Remove(name, out Type? type))
                {
                    listed.Add(Entry(type, group));
                }
            }
        }
        listed.AddRange(framework.Values.OrderBy(t => t.Name, StringComparer.Ordinal).Select(t => Entry(t, DesignerSays.MoreControls)));
        foreach (Assembly assembly in Builds(project))
        {
            string name = assembly.GetName().Name ?? string.Empty;
            DesignerSaid group = DesignerSays.AssemblyComponents(name);
            Exception? lacks = null;
            foreach (Type type in TypesOf(assembly, assembly != project, ref lacks).OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                try
                {
                    if (type != designed && !typeof(Form).IsAssignableFrom(type) && Offered(type))
                    {
                        listed.Add(Entry(type, group));
                    }
                }
                catch (Exception unread)
                {
                    // Its attributes are made here, the library's own among them, whose code may throw anything.
                    StandardOutput.Log.WriteLine($"{type.FullName} is not listed in the Toolbox: {unread}");
                    lacks ??= unread;
                }
            }
            if (lacks is not null)
            {
                left.Add(new ToolboxLack(group, Stopped.Said(name, lacks)));
            }
        }
        return (listed, left);
    }

    /// <summary>An assembly's types, those others see alone where asked, less those that can't be read, as one built on a type only .NET Framework has, or on a library that isn't there.</summary>
    /// <param name="lacks">Why the first of those can't be.</param>
    private static IReadOnlyList<Type> TypesOf(Assembly assembly, bool seen, ref Exception? lacks)
    {
        try
        {
            return seen ? assembly.GetExportedTypes() : assembly.GetTypes();
        }
        catch (Exception unread)
        {
            // Asked for all of them, .NET gives those it can read with why it can't the rest; asked for those others see, it throws at the first.
            StandardOutput.Log.WriteLine($"{assembly.GetName().Name}'s types are listed as far as they can be read: {unread}");
            try
            {
                return [.. assembly.GetTypes().Where(t => !seen || t.IsVisible)];
            }
            catch (ReflectionTypeLoadException partly)
            {
                lacks = partly.LoaderExceptions.OfType<Exception>().FirstOrDefault() ?? unread;
                return [.. partly.Types.OfType<Type>().Where(t => !seen || t.IsVisible)];
            }
            catch (Exception none)
            {
                lacks = none;
                return [];
            }
        }
    }

    /// <summary>Windows Forms' own kinds a design may hold, as a Toolbox item would make them (<see cref="Offered"/>): those
    /// its Toolbox lists and the bases and parts it lists none of.</summary>
    public static IEnumerable<Type> OwnKinds() => typeof(Form).Assembly.GetExportedTypes().Where(t => OwnForms.Has(t) && Offered(t));

    /// <summary>Whether Windows Forms means one of its own kinds to be placed from the Toolbox: it describes it itself (its
    /// <c>[SRDescription]</c>, the Toolbox's tip), as it does every control and component it offers a person; a base (Control,
    /// UserControl) and a part another control places (a DataGridView's editing controls, a ToolStripContainer's panels)
    /// describe none of their own.</summary>
    private static bool Placed(Type type) => type.IsDefined(typeof(DescriptionAttribute), inherit: false);

    /// <summary>The project's assembly and those it references that build on Windows Forms and are none of .NET's own.</summary>
    private static IEnumerable<Assembly> Builds(Assembly? project)
    {
        if (project is null)
        {
            yield break;
        }
        yield return project;
        string framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string desktop = Path.GetDirectoryName(typeof(Form).Assembly.Location)!;
        foreach (Assembly taken in Types.Referenced(project, " for the Toolbox"))
        {
            if (taken is { IsDynamic: false } && Path.GetDirectoryName(taken.Location) is { } folder && folder != framework && folder != desktop
                && taken.GetReferencedAssemblies().Any(r => r.Name == "System.Windows.Forms"))
            {
                yield return taken;
            }
        }
    }

    /// <summary>Whether a type is a Toolbox item: a component made by a constructor of no arguments, not abstract nor generic,
    /// offered by its <c>[ToolboxItem]</c> and seen at design time.</summary>
    private static bool Offered(Type type)
    {
        if (!typeof(IComponent).IsAssignableFrom(type) || type.IsAbstract || type.IsGenericTypeDefinition || type.IsNested && !type.IsNestedPublic
            || type.GetConstructor(Type.EmptyTypes) is null)
        {
            return false;
        }
        AttributeCollection attributes = TypeDescriptor.GetAttributes(type);
        return !ToolboxItemAttribute.None.Equals(attributes[typeof(ToolboxItemAttribute)])
            && attributes[typeof(DesignTimeVisibleAttribute)] is not DesignTimeVisibleAttribute { Visible: false }
            && attributes[typeof(BrowsableAttribute)] is not BrowsableAttribute { Browsable: false };
    }

    private static ToolboxEntry Entry(Type type, DesignerSaid group) => new(type.Name, type.AssemblyQualifiedName ?? type.FullName!, group)
    {
        Png = Picture(type),
        Description = TypeDescriptor.GetAttributes(type)[typeof(DescriptionAttribute)] is DescriptionAttribute { Description: { Length: > 0 } said } ? said : null,
    };

    /// <summary>A new one of a type made by a container's designer as a drop or a pick of the Toolbox makes it, its Toolbox
    /// item making it and its designer setting it up: placed at a point of the screen where <paramref name="placed"/>, else
    /// where the container's designer puts one, sized as its designer sizes one, its tab index and order set.</summary>
    public static IComponent[] Made(ParentControlDesigner designer, Type type, Point at, bool placed)
    {
        MethodInfo create = typeof(ParentControlDesigner).GetMethod("CreateToolCore", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new DesignerException(DesignerSays.NoToolboxItemsHere);
        return create.Invoke(designer, [ItemOf(type), at.X, at.Y, 0, 0, placed, false]) as IComponent[] ?? [];
    }

    /// <summary>An item of a type made and added to a component's collection (a strip's items, a menu item's, a list's
    /// columns, a tab control's pages), as its collection editor makes one: through the host, its designer setting it up.</summary>
    public static IComponent ItemAdded(IDesignerHost host, Control root, IComponent owner, string collection, Type type)
    {
        PropertyDescriptor property = TypeDescriptor.GetProperties(owner)[collection] ?? throw new DesignerException(DesignerSays.HasNo(owner.GetType().Name, collection));
        if (property.GetValue(owner) is not IList items)
        {
            throw new DesignerException(DesignerSays.TakesNoItems(collection));
        }
        IComponent made = host.CreateComponent(type);
        if (made is ToolStripItem item)
        {
            // A strip item's designer sets itself up for the strip's own Type Here, which no surface here shows: it is named instead.
            if (item is not ToolStripSeparator && string.IsNullOrEmpty(item.Text))
            {
                TypeDescriptor.GetProperties(item)["Text"]?.SetValue(item, Components.NameOf(item, root));
            }
        }
        else
        {
            (host.GetDesigner(made) as IComponentInitializer)?.InitializeNewComponent(new Hashtable());
        }
        IComponentChangeService? changes = host.GetService(typeof(IComponentChangeService)) as IComponentChangeService;
        changes?.OnComponentChanging(owner, property);
        items.Add(made);
        changes?.OnComponentChanged(owner, property, null, null);
        return made;
    }

    /// <summary>A type's <c>[ToolboxBitmap]</c> as a PNG; none where it gives none.</summary>
    internal static byte[]? Picture(Type type)
    {
        try
        {
            if (TypeDescriptor.GetAttributes(type)[typeof(ToolboxBitmapAttribute)] is not ToolboxBitmapAttribute given || given.GetImage(type, large: false) is not { } image)
            {
                return null;
            }
            // The attribute's own image, which Windows Forms 8 keeps for its later asks, is left to it: disposed, those fail.
            using MemoryStream png = new();
            image.Save(png, ImageFormat.Png);
            return png.ToArray();
        }
        catch (Exception unread)
        {
            StandardOutput.Log.WriteLine($"{type.Name}'s Toolbox picture did not read: {unread}");
            return null;
        }
    }

    /// <summary>The Toolbox item that makes a type, as the Toolbox makes it: its <c>[ToolboxItem]</c>'s own item where that type
    /// is found, else a plain one, which sizes a label to its text as the one it names but .NET does not carry would.</summary>
    public static ToolboxItem ItemOf(Type type)
    {
        if (TypeDescriptor.GetAttributes(type)[typeof(ToolboxItemAttribute)] is ToolboxItemAttribute { ToolboxItemTypeName: { Length: > 0 } named } attribute)
        {
            Type? itemType = null;
            try
            {
                itemType = attribute.ToolboxItemType;
            }
            catch (Exception missing) when (missing is TypeLoadException or FileNotFoundException or ArgumentException)
            {
                StandardOutput.Log.WriteLine($"{type.Name}'s Toolbox item {named} is not found: {missing.Message}");
            }
            if (itemType is not null && itemType != typeof(ToolboxItem) && Activator.CreateInstance(itemType, type) is ToolboxItem own)
            {
                return own;
            }
            if (named.Contains("AutoSizeToolboxItem", StringComparison.Ordinal))
            {
                return new AutoSized(type);
            }
        }
        return new ToolboxItem(type);
    }

    /// <summary>A control that sizes itself to its text from the Toolbox: a label's AutoSize set as it is made.</summary>
    private sealed class AutoSized(Type type) : ToolboxItem(type)
    {
        protected override IComponent[]? CreateComponentsCore(IDesignerHost host, IDictionary defaultValues)
        {
            IComponent[]? made = base.CreateComponentsCore(host, defaultValues);
            foreach (IComponent component in made ?? [])
            {
                TypeDescriptor.GetProperties(component)["AutoSize"]?.SetValue(component, true);
            }
            return made;
        }
    }
}
