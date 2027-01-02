using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Globalization;
using System.Reflection;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>A component's properties and events as Windows Forms' property grid shows them (each browsable one by name, its
/// value through its type converter in the person's culture, the designers' shadows in force), each event with its
/// handler's declaration as the form's code is to write one: data the design's model reads and edits the form by.</summary>
internal static class Inspecting
{
    /// <summary>The culture values are written in, as the request drawn asks.</summary>
    public static CultureInfo Culture { get; set; } = CultureInfo.CurrentCulture;

    /// <summary>A component's properties; <paramref name="written"/> says whether the form's code sets one, by its dotted
    /// name, which shows it set (an extender's is set where its provider's code says).</summary>
    public static List<DesignProperty> Properties(IComponent component, IDesignerHost host, Func<string, bool> written, Func<Type, string> spell) =>
        [.. TypeDescriptor.GetProperties(component, [BrowsableAttribute.Yes]).Cast<PropertyDescriptor>().Where(p => OwnForms.Lists(component.GetType(), p.Name)).OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => Asked(p.Name, () => Listed(component, component, p, p.Name, host, written, spell, depth: 0, remade: false), new DesignProperty(p.Name, CategoryAttribute.Default.Category, p.PropertyType.Name, string.Empty) { ReadOnly = true }))];

    /// <summary>What a property of a control answers, or something else where that fails: a control's own type converters and editors run here, whose author never saw them in a
    /// designer, and what they throw costs the property what it asked for and never the design.</summary>
    private static T Asked<T>(string path, Func<T> asks, T otherwise)
    {
        try
        {
            return asks();
        }
        catch (Exception failed)
        {
            StandardOutput.Log.WriteLine($"{path} is listed without what it threw at: {failed}");
            return otherwise;
        }
    }

    /// <summary>What components have in common, the last of them inspected and the rest beside it, each as <paramref name="list"/>
    /// lists it: as Windows Forms' property grid of several objects shows them, the properties every one has by one name and of
    /// one type whose attributes let them be merged, collections left out; and so their events.</summary>
    public static DesignTogether Together(IReadOnlyList<(string Field, IComponent Component)> beside, IComponent inspected, Func<string, IComponent, Inspection> list)
    {
        List<IComponent> all = [.. beside.Select(b => b.Component), inspected];
        return new DesignTogether(Shared(c => TypeDescriptor.GetProperties(c, [BrowsableAttribute.Yes]).Cast<PropertyDescriptor>().Where(p => !typeof(ICollection).IsAssignableFrom(p.PropertyType)), p => p.PropertyType),
            Shared(c => TypeDescriptor.GetEvents(c, [BrowsableAttribute.Yes]).Cast<EventDescriptor>(), e => e.EventType),
            [.. beside.Select(b => list(b.Field, b.Component)).Select(l => l with { Properties = [.. l.Properties.Select(Bare)], Events = [.. l.Events.Select(e => e with { Description = null })] })]);

        List<string> Shared<T>(Func<IComponent, IEnumerable<T>> of, Func<T, Type> typed) where T : MemberDescriptor
        {
            HashSet<(string, string, Type)>? shared = null;
            foreach (IComponent component in all)
            {
                HashSet<(string, string, Type)> own = [.. of(component).Where(m => m.Attributes[typeof(MergablePropertyAttribute)] is not MergablePropertyAttribute { AllowMerge: false }).Select(m => (m.Name, m.DisplayName, typed(m)))];
                shared?.IntersectWith(own);
                shared ??= own;
            }
            return [.. shared!.Select(m => m.Item1).Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>A property without what the same one of the component inspected says as well.</summary>
    private static DesignProperty Bare(DesignProperty property) =>
        property with { Choices = null, Description = null, Adds = null, Parts = property.Parts is { } parts ? [.. parts.Select(Bare)] : null };

    /// <summary>A property of a component as the grid lists it, browsable or not, without its parts, as data about its type.</summary>
    public static DesignProperty Described(IComponent component, PropertyDescriptor property, IDesignerHost host, Func<Type, string> spell) =>
        Listed(component, component, property, property.Name, host, _ => false, spell, depth: 0, remade: false) with { Parts = null };

    /// <summary>A property as the grid lists it, of <paramref name="owner"/> (the component, or a value whose part it is), its
    /// parts with it where its type lists them, down to a depth the grid opens; a part of a value its converter makes again
    /// whole (<paramref name="remade"/>, a font's Bold) takes a value typed, as the grid gives the value made with it.</summary>
    private static DesignProperty Listed(IComponent component, object owner, PropertyDescriptor property, string path, IDesignerHost host, Func<string, bool> written,
        Func<Type, string> spell, int depth, bool remade)
    {
        Context context = new(component, property, host, owner);
        TypeConverter converter = property.Converter;
        object? value = Read(property, owner);
        bool content = property.SerializationVisibility == DesignerSerializationVisibility.Content;
        bool typed = !content && Asked(path, () => converter.CanConvertFrom(context, typeof(string)), false);
        IReadOnlyList<string>? choices = !typed ? null : Asked<IReadOnlyList<string>?>(path, () => converter.GetStandardValuesSupported(context) && converter.GetStandardValues(context) is { } standard
            ? [.. standard.Cast<object?>().Where(OwnForms.Names).Select(v => Written(converter, context, v)).Distinct()] : null, null);
        bool exclusive = choices is not null && Asked(path, () => converter.GetStandardValuesExclusive(context), false);
        Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        IReadOnlyList<DesignProperty>? parts = null;
        if (depth < 2 && value is not null && Asked(path, () => converter.GetPropertiesSupported(context) ? converter.GetProperties(context, value) : null, null) is { Count: > 0 } listed)
        {
            bool whole = !property.IsReadOnly && Asked(path, () => converter.GetCreateInstanceSupported(context), false);
            parts = [.. listed.Cast<PropertyDescriptor>().Where(p => p.IsBrowsable && OwnForms.Lists(value.GetType(), p.Name)).OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => Listed(component, value, p, $"{path}.{p.Name}", host, written, spell, depth + 1, whole))];
        }
        IComponent? provider = property.Attributes[typeof(ExtenderProvidedPropertyAttribute)] is ExtenderProvidedPropertyAttribute { Provider: IComponent giver } ? giver : null;
        bool extended = provider is not null;
        // A collection of components the code fills through another (a tab control's pages, its Controls) still takes them.
        bool edited = content || Asked(path, () => property.GetEditor(typeof(System.Drawing.Design.UITypeEditor)), null) is CollectionEditor;
        (IReadOnlyList<string>? lines, IReadOnlyList<string>? adds) = edited && value is IList items ? Asked(path, () => Collected(property, items, owner), (null, null)) : (null, null);
        lines = content ? lines : null;
        return new DesignProperty(path, property.Category, type.Name, Written(converter, context, value))
        {
            Set = extended || depth > 0 ? Serialized(property, owner) && (depth == 0 || written(path[..path.IndexOf('.')])) : written(path),
            ReadOnly = property.IsReadOnly && !remade || !typed,
            Choices = choices,
            Exclusive = exclusive,
            Description = property.Description is { Length: > 0 } said ? said : null,
            Parenthesized = property.Attributes[typeof(ParenthesizePropertyNameAttribute)] is ParenthesizePropertyNameAttribute { NeedParenthesis: true },
            Shown = property.DisplayName != property.Name ? property.DisplayName : null,
            Provider = provider?.Site is { } site ? site is INestedSite { FullName: { } full } ? full : site.Name : null,
            Argb = value is System.Drawing.Color colour ? (uint)colour.ToArgb() : null,
            Flags = type.IsEnum && type.IsDefined(typeof(FlagsAttribute), inherit: false)
                ? [.. Enum.GetValues(type).Cast<object>().Where(OwnForms.Names).Where(v => Convert.ToInt64(v, CultureInfo.InvariantCulture) is var bits and > 0 && (bits & (bits - 1)) == 0)
                    .Select(v => Enum.GetName(type, v)!).Distinct()]
                : null,
            Parts = parts,
            Lines = lines,
            LinesOf = lines is null ? null : AddedAs(value!),
            Adds = adds,
            Picture = depth == 0 && !property.IsReadOnly && IsPicture(type),
            Content = content,
            TypeWritten = spell(type),
            Enum = type.IsEnum,
            DesignOnly = property.DesignTimeOnly,
            Kept = property.DesignTimeOnly ? FormResources.Framework(type) : null,
            Default = property.Attributes[typeof(DefaultValueAttribute)] is DefaultValueAttribute { Value: var given } ? Written(converter, context, OwnForms.Default(property, given)) : null,
        };
    }

    /// <summary>What a collection's editor makes of its items: a list of words' lines, or the types of component it adds; a
    /// strip's items those its designers offer where it stands (a menu's, a tool strip's, a status strip's), a grid's columns
    /// each kind of column, as their editors offer them only with a person's dialog open.</summary>
    private static (IReadOnlyList<string>? Lines, IReadOnlyList<string>? Adds) Collected(PropertyDescriptor property, IList items, object owner)
    {
        if (items is System.Windows.Forms.ToolStripItemCollection)
        {
            System.Windows.Forms.Design.ToolStripItemDesignerAvailability where = owner switch
            {
                System.Windows.Forms.MenuStrip => System.Windows.Forms.Design.ToolStripItemDesignerAvailability.MenuStrip,
                System.Windows.Forms.StatusStrip => System.Windows.Forms.Design.ToolStripItemDesignerAvailability.StatusStrip,
                System.Windows.Forms.ToolStripDropDownItem or System.Windows.Forms.ContextMenuStrip => System.Windows.Forms.Design.ToolStripItemDesignerAvailability.ContextMenuStrip,
                _ => System.Windows.Forms.Design.ToolStripItemDesignerAvailability.ToolStrip,
            };
            // What the strips' own menu of new items offers there, a progress bar among them, which says nothing of where itself.
            Type[] standard = typeof(System.Windows.Forms.Design.ControlDesigner).Assembly.GetType("System.Windows.Forms.Design.ToolStripDesignerUtils")
                ?.GetMethod("GetStandardItemTypes", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, [owner]) as Type[] ?? [];
            return (null, Kinds(typeof(System.Windows.Forms.ToolStripItem), t => standard.Contains(t) || TypeDescriptor.GetAttributes(t)[typeof(System.Windows.Forms.Design.ToolStripItemDesignerAvailabilityAttribute)]
                is System.Windows.Forms.Design.ToolStripItemDesignerAvailabilityAttribute offered && (offered.ItemAdditionVisibility & where) != 0));
        }
        if (items is System.Windows.Forms.DataGridViewColumnCollection)
        {
            return (null, Kinds(typeof(System.Windows.Forms.DataGridViewColumn), _ => true));
        }
        if (property.GetEditor(typeof(System.Drawing.Design.UITypeEditor)) is not CollectionEditor editor
            || typeof(CollectionEditor).GetMethod("CreateNewItemTypes", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(editor, null) is not Type[] made)
        {
            return (null, null);
        }
        if (made.All(t => t == typeof(string) || t == typeof(object)))
        {
            return AddedAs(items) is null ? (null, null) : ([.. items.Cast<object?>().Select(i => i?.ToString() ?? string.Empty)], null);
        }
        IReadOnlyList<string> adds = [.. made.Where(t => typeof(IComponent).IsAssignableFrom(t) && !t.IsAbstract).Select(t => t.AssemblyQualifiedName ?? t.FullName!)];
        return (null, adds.Count > 0 ? adds : null);
    }

    /// <summary>What a list of words takes an array of at once, as C# writes it: objects where it does, else words; null where it takes neither.</summary>
    private static string? AddedAs(object items)
    {
        Type[] taken = [.. items.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.Name == "AddRange" && m.GetParameters().Length == 1).Select(m => m.GetParameters()[0].ParameterType)];
        return taken.Any(t => t.IsAssignableFrom(typeof(object[]))) ? "object" : taken.Any(t => t.IsAssignableFrom(typeof(string[]))) ? "string" : null;
    }

    /// <summary>Windows Forms' own types of a kind made by a constructor of no arguments that a test lets through, by their
    /// full names with their assembly's, in their names' order.</summary>
    private static List<string> Kinds(Type kind, Func<Type, bool> offered) =>
        [.. kind.Assembly.GetExportedTypes().Where(t => kind.IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) is not null && OwnForms.Has(t) && offered(t))
            .OrderBy(t => t.Name, StringComparer.Ordinal).Select(t => t.AssemblyQualifiedName ?? t.FullName!)];

    /// <summary>A component's events by name in the order its serializer writes them hooked.</summary>
    public static List<string> EventOrder(IComponent component) => [.. TypeDescriptor.GetEvents(component).Sort().Cast<EventDescriptor>().Select(e => e.Name)];

    /// <summary>A component's events; <paramref name="spell"/> names a type as the designer file does, <paramref name="declare"/>
    /// as the form's code declares a handler.</summary>
    public static List<DesignEvent> Events(IComponent component, IEventBindingService events, Func<Type, string> spell, Func<Type, string> declare, bool nullable) =>
        [.. TypeDescriptor.GetEvents(component, [BrowsableAttribute.Yes]).Cast<EventDescriptor>().Where(e => OwnForms.Lists(component.GetType(), e.Name)).OrderBy(e => e.Name, StringComparer.Ordinal)
            .Select(e => new DesignEvent(e.Name, e.Category)
            {
                Handler = events.GetEventProperty(e).GetValue(component) as string,
                Description = e.Description is { Length: > 0 } said ? said : null,
                Delegate = spell(e.EventType),
            } is var listed ? Asked(e.Name, () => Signed(listed, e.EventType, declare, nullable), listed) : listed)];

    /// <summary>An event with its handler's return type and parameters as the form's code declares them; as it is where its
    /// type is no delegate.</summary>
    private static DesignEvent Signed(DesignEvent listed, Type handler, Func<Type, string> spell, bool nullable)
    {
        if (handler.GetMethod("Invoke") is not { } invoke)
        {
            return listed;
        }
        NullabilityInfoContext nullability = new();
        return listed with
        {
            Returns = invoke.ReturnType == typeof(void) ? "void" : spell(invoke.ReturnType),
            Parameters = string.Join(", ", invoke.GetParameters().Select(p =>
                $"{spell(p.ParameterType)}{(nullable && !p.ParameterType.IsValueType && nullability.Create(p).WriteState == NullabilityState.Nullable ? "?" : string.Empty)} {p.Name}")),
        };
    }

    private static bool IsPicture(Type type) => typeof(System.Drawing.Image).IsAssignableFrom(type) || typeof(System.Drawing.Icon).IsAssignableFrom(type);

    private static object? Read(PropertyDescriptor property, object component)
    {
        try
        {
            return property.GetValue(component);
        }
        catch (Exception unread)
        {
            // As the grid shows it: whatever the control throws stands in the value's place.
            StandardOutput.Log.WriteLine($"{property.Name} has no value: {unread}");
            return $"({unread.Message})";
        }
    }

    private static bool Serialized(PropertyDescriptor property, object component) => Asked(property.Name, () => property.ShouldSerializeValue(component), false);

    private static string Written(TypeConverter converter, ITypeDescriptorContext context, object? value) => Asked(context.PropertyDescriptor?.Name ?? string.Empty, () =>
    {
        try
        {
            return converter.ConvertToString(context, Culture, value) ?? string.Empty;
        }
        catch (Exception unwritten) when (unwritten is NotSupportedException or ArgumentException or InvalidOperationException or FormatException)
        {
            return value?.ToString() ?? string.Empty;
        }
    }, value?.GetType().Name ?? string.Empty);

    /// <summary>What a type converter asks of where a value stands: the component, the property, the object it is of (the
    /// component, or a value whose part it is), the surface's services.</summary>
    private sealed class Context(IComponent component, PropertyDescriptor property, IDesignerHost host, object owner) : ITypeDescriptorContext
    {
        public IContainer? Container => host.Container;

        public object? Instance => owner == component ? component : owner;

        public PropertyDescriptor? PropertyDescriptor => property;

        public object? GetService(Type serviceType) => host.GetService(serviceType);

        public void OnComponentChanged()
        {
        }

        public bool OnComponentChanging() => true;
    }
}
