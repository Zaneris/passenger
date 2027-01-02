using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>Why an Avalonia page's bound texts are blank in its preview: it names the type its bindings read
/// (<c>x:DataType</c>) and sets no data context, design time's or its own. <see cref="Add"/> writes it one in Avalonia's own
/// form, <c>&lt;Design.DataContext&gt;</c> holding an object of that type; null where the type can't be made without
/// arguments, or the page's root can hold none.</summary>
public sealed record DesignData(string Type, TextEdit? Add)
{
    /// <summary>The attached property of Avalonia's designer a page's design-time data is given by.</summary>
    private const string Property = "Design.DataContext";

    /// <summary>What a page's bindings lack in its preview; null where they lack nothing, or the page says too little of them.</summary>
    public static DesignData? Missing(XamlFile file)
    {
        if (file.Dialect is not AvaloniaDialect || file.Tree.Root is not { } root || XamlFile.Directive(root, "DataType") is not { } named
            || NameOf(named.Value) is not { } name || file.DataTypeAt(root) is not { } type
            || root.Attributes.Any(a => a.Name == "DataContext" || a.LocalName == Property) || Holder(root) is not null
            || !file.Tree.Elements.SelectMany(e => e.Attributes).Any(a => Binds(file, a, type)))
        {
            return null;
        }
        return new DesignData(type.Name, type.HasDefaultConstructor && type.GenericParameters.Count == 0 ? Written(file, root, name) : null);
    }

    /// <summary>The design-time data a page's text holds: its element, and the name of what it makes; null for none.</summary>
    public static (TextRange Range, string Type)? In(string text)
    {
        // A page with none of it is not read.
        if (!text.Contains(Property, StringComparison.Ordinal) || XmlTree.Parse(text).Root is not { } root
            || Holder(root) is not { LocalName: Property } holder || holder.Children.FirstOrDefault(c => !c.IsPropertyElement) is not { } made)
        {
            return null;
        }
        return (TextRange.FromBounds(holder.Start, holder.End), made.LocalName);
    }

    /// <summary>A page's text without its design-time data, every other place in it where it was.</summary>
    public static string Without(string text, TextRange data) =>
        string.Concat(text.AsSpan(0, data.Start), string.Concat(text.AsSpan(data.Start, data.Length).ToString().Select(c => c is '\r' or '\n' ? c : ' ')), text.AsSpan(data.End));

    private static XmlElement? Holder(XmlElement root) =>
        root.Children.FirstOrDefault(c => c.IsPropertyElement && c.LocalName.EndsWith(".DataContext", StringComparison.Ordinal));

    /// <summary>Whether an attribute is a binding that reads the page's data context.</summary>
    private static bool Binds(XamlFile file, XmlAttribute attribute, ClrType type) =>
        MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is { LocalName: "Binding" or "CompiledBinding" or "ReflectionBinding" } binding
        && !XamlFile.NamesSource(binding) && CompiledBindings.StartsAtDataContext((binding.Argument(null) ?? binding.Argument("Path"))?.Value) && file.DataTypeOf(attribute)?.FullName == type.FullName;

    /// <summary>A data type's name as an element is written by it (<c>vm:Main</c> of <c>vm:Main</c> or <c>{x:Type vm:Main}</c>);
    /// null for one no element's name says (a generic type's).</summary>
    private static string? NameOf(string value)
    {
        string name = value.Trim();
        if (name.StartsWith('{'))
        {
            name = MarkupExtension.Parse(name, 0, name.Length) is { LocalName: "Type" } type ? (type.Argument(null) ?? type.Argument("TypeName"))?.Value.Trim() ?? string.Empty : string.Empty;
        }
        return name.Length == 0 || name.AsSpan().ContainsAny("(){}, ") ? null : name;
    }

    /// <summary>The data written as the root's first child, a line each at its children's indent.</summary>
    private static TextEdit? Written(XamlFile file, XmlElement root, string name)
    {
        string? prefix = file.UriOf(root, string.Empty) == AvaloniaDialect.Uri ? string.Empty : file.UriOf(root, root.Prefix) == AvaloniaDialect.Uri ? root.Prefix + ":" : null;
        if (prefix is null || !root.IsStartTagClosed || root.IsSelfClosing)
        {
            return null;
        }
        string outer = TextNavigation.IndentBefore(file.Text, root.Start);
        XmlElement? first = root.Children.Count > 0 && file.Text.AsSpan(root.StartTagEnd, root.Children[0].Start - root.StartTagEnd).Contains('\n') ? root.Children[0] : null;
        string detected = (Indentation.Detect(file.Text, 4, markup: true) ?? new IndentOptions()).Unit;
        string indent = first is null ? outer + detected : TextNavigation.IndentBefore(file.Text, first.Start);
        // The page's own step, as its first child stands in from its root.
        string unit = indent.Length > outer.Length && indent.StartsWith(outer, StringComparison.Ordinal) ? indent[outer.Length..] : detected;
        string written = $"\n{indent}<{prefix}{Property}>\n{indent}{unit}<{name} />\n{indent}</{prefix}{Property}>";
        int rest = TextNavigation.LineEnd(file.Text, root.StartTagEnd);
        return new TextEdit(root.StartTagEnd, 0, file.Text.AsSpan(root.StartTagEnd, rest - root.StartTagEnd).IsWhiteSpace() ? written : written + "\n" + indent);
    }
}
