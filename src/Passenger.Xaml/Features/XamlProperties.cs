using Passenger.Core;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>A property of a XAML element as a person edits it: what the element sets it to (<see cref="Set"/>, null where it
/// sets nothing), its type's name, and what its value is chosen from in place of typing it, if anything.</summary>
public sealed record XamlElementProperty(string Name, XamlSetValue? Set)
{
    /// <summary>The name of the type its value is read as; empty where nothing resolves it.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>The values it takes and no other (an enum's, True and False); null where it is typed.</summary>
    public IReadOnlyList<string>? Choices { get; init; }

    /// <summary>A flags enum's flags; null for any other.</summary>
    public IReadOnlyList<string>? Flags { get; init; }

    /// <summary>Its value is a colour, or a brush written as one.</summary>
    public bool IsColour { get; init; }

    /// <summary>What it is set to is written as elements (<c>&lt;Button.Content&gt;</c>, or the element's own content), which no
    /// text of a value stands for.</summary>
    public bool IsElement => Set?.Kind == XamlValueKind.Element;
}

/// <summary>Every property a XAML element can be given, as the project's types say them: those it sets, in the order written,
/// then the others by name, those its parent gives its children (<c>Grid.Row</c>) included. Values it doesn't set are the
/// running page's to say.</summary>
public static class XamlProperties
{
    private static readonly string[] Truths = ["True", "False"];

    public static IReadOnlyList<XamlElementProperty> Of(XamlFile file, XmlElement element)
    {
        List<XamlElementProperty> found = [];
        HashSet<string> set = new(StringComparer.Ordinal);
        foreach (XamlSetValue value in XamlSetValues.Of(file.Tree, element))
        {
            set.Add(value.Property);
            found.Add(Described(file, PropertyOf(file, element, value), new XamlElementProperty(value.Property, value)));
        }
        if (element.IsPropertyElement || file.ObjectOf(element) is not { } type)
        {
            return found;
        }
        if (file.Dialect.ContentProperty(file.Types, type) is { } content && set.Add(content.Name))
        {
            if (XamlSetValues.ContentOf(file.Tree, element) is { } written)
            {
                found.Add(Described(file, content, new XamlElementProperty(content.Name, new XamlSetValue(content.Name, written, XamlValueKind.Element, null))));
            }
            else
            {
                set.Remove(content.Name);
            }
        }
        List<XamlElementProperty> others = [];
        // Registered as any other, one its class alone sets (Bounds, IsPointerOver) is known by its CLR property.
        HashSet<string> kept = [.. file.Types.MembersOf(type).Where(m => m is { Kind: MemberKind.Property, CanWrite: false }).Select(m => m.Name)];
        kept.Remove("Classes");
        foreach (XamlProperty property in file.Dialect.PropertiesOf(file.Types, type).Where(p => Offered(p) && !kept.Contains(p.Name)))
        {
            Add(property.Name, property);
        }
        if (element.Parent is { } parent && !parent.IsPropertyElement && file.ObjectOf(parent) is { } holder)
        {
            foreach (ClrType owner in file.Types.SelfAndBases(holder))
            {
                foreach (XamlProperty property in file.Dialect.AttachedOf(file.Types, owner).Where(Offered))
                {
                    // WPF attaches some of an element's own to what it holds (FrameworkElement.FlowDirection), listed as its own already.
                    if (file.Dialect.Property(file.Types, type, property.Name)?.Owner != owner && Named(file, element, owner) is { } named)
                    {
                        Add($"{named}.{property.Name}", property);
                    }
                }
            }
        }
        found.AddRange(others.OrderBy(p => p.Name, StringComparer.Ordinal));
        return found;

        void Add(string name, XamlProperty property)
        {
            if (set.Add(name))
            {
                others.Add(Described(file, property, new XamlElementProperty(name, null)));
            }
        }
    }

    private static bool Offered(XamlProperty property) =>
        !property.IsReadOnly && !property.IsHidden && (!property.IsCollection || property.Name == "Classes");

    /// <summary>A type as an element's attributes name it, with its namespace's prefix there; null where none in scope reaches it.</summary>
    private static string? Named(XamlFile file, XmlElement element, ClrType owner) => file.PrefixesAt(element)
        .Where(p => file.KindOf(p.Uri) is XamlNamespaceKind.Mapped or XamlNamespaceKind.Clr)
        .Select(p => XamlRefactorings.Qualified(p.Prefix, owner.Name))
        .OrderBy(name => name.Length)
        .FirstOrDefault(name => file.ResolveType(element, name)?.FullName == owner.FullName);

    /// <summary>The property a value an element sets is of; null for an event's handler and one nothing resolves.</summary>
    private static XamlProperty? PropertyOf(XamlFile file, XmlElement element, XamlSetValue value) => value.Kind == XamlValueKind.Element
        ? element.Children.Where(c => c.IsPropertyElement && XamlSetValues.NameOf(element, c) == value.Property).Select(c => file.PropertyElement(c).Property).FirstOrDefault()
        : element.Attribute(value.Property) is { } attribute ? file.MeaningOf(attribute).Property : null;

    private static XamlElementProperty Described(XamlFile file, XamlProperty? property, XamlElementProperty given)
    {
        if (property is null)
        {
            return given;
        }
        TypeRef type = file.Dialect.ValueTypeOf(property.ValueType);
        string name = XamlValues.ReadAs(file.Types, type);
        given = given with { Type = type.Display };
        if (name == "System.Boolean")
        {
            return given with { Choices = Truths };
        }
        if (XamlCompletion.IsBrushOrColour(name) || name is "Microsoft.Maui.Graphics.Color" or "Microsoft.Maui.Controls.Brush" or "Microsoft.Maui.Controls.SolidColorBrush")
        {
            return given with { IsColour = true };
        }
        if (file.Types.Find(name) is not { Kind: ClrTypeKind.Enum } @enum)
        {
            return given;
        }
        string[] members = [.. @enum.Members.Where(m => m.Kind == MemberKind.Field && m.IsStatic).Select(m => m.Name)];
        return @enum.Attribute("Flags") is null ? given with { Choices = members } : given with { Flags = [.. members.Where(m => m != "None")] };
    }
}
