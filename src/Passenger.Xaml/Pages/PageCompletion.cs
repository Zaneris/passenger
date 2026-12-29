using Passenger.Text;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>What an item of a page's completion is, for its badge.</summary>
public enum PageItemKind
{
    Directive,
    Control,
    Element,
    Property,
    Event,
    Value,
    File,
    Namespace,
    Handler,
}

/// <summary>An item a page's completion offers: what its row says, what it is and is of, what it writes, a snippet's <c>$1</c> where
/// the caret goes, null for its label alone, and its declaration as C# writes it, for the card beside it.</summary>
public sealed record PageItem(string Label, PageItemKind Kind, string? Detail = null, string? Writes = null, string? Code = null)
{
    /// <summary>Whether what goes at the caret it leaves is offered too: an attribute whose value is one of a few, or an event's method.</summary>
    public bool Reopens { get; init; }
}

/// <summary>What may go at a place of a page (<see cref="At"/>): from <paramref name="Start"/> on, narrowed by the characters
/// <paramref name="WordCharacters"/> as much as by a name's.</summary>
public sealed record PageItems(int Start, IReadOnlyList<PageItem> Items, string WordCharacters)
{
    /// <summary>Whether nothing else may go there: a control's own properties or a collection's items, and no element of HTML's.</summary>
    public bool Alone { get; init; }

    /// <summary>For an event's value, the method of a name that is none yet, made in the page's code as it is chosen; it is listed first.</summary>
    public XamlFix? Creates { get; init; }

    private const string RunAtServer = "runat=\"server\"";
    private const string NamePath = ".:-/~\\";

    /// <summary>What Passenger offers at a place of a page, beside HTML's own: directives and what each takes, server controls and
    /// theirs. Null for a place that takes none. <paramref name="controls"/> is null while the project's types are read, and
    /// <paramref name="files"/> gives the application's files of an extension by their addresses.</summary>
    public static PageItems? At(PageFile page, int caret, PageControls? controls, Func<string, IReadOnlyList<string>> files) =>
        page.DirectiveAt(caret) is { } directive ? InDirective(page, directive, caret, controls, files)
        : page.TagAt(caret) is { } tag ? caret <= tag.NameEnd ? Tags(page, tag, controls) : InTag(page, tag, caret, controls)
        : null;

    private static PageItems? InDirective(PageFile page, PageDirective directive, int caret, PageControls? controls, Func<string, IReadOnlyList<string>> files)
    {
        if (directive.Name.Length > 0 && caret <= directive.NameStart + directive.Name.Length || directive.Name.Length == 0 && directive.Attributes.Count == 0)
        {
            bool main = page.Main is { } own && own != directive;
            return new PageItems(Math.Min(caret, directive.NameStart), [.. PageDirectives.Names.Where(n => !main || !PageDirectives.IsMain(n)).Select(n => new PageItem(n, PageItemKind.Directive))], string.Empty);
        }
        if (ValueAt(directive.Attributes, caret) is { } valued)
        {
            IReadOnlyList<PageItem> values = (directive.Name.ToUpperInvariant(), valued.Name.ToUpperInvariant()) switch
            {
                (_, "MASTERPAGEFILE") => Files(".master"),
                ("REGISTER", "SRC") or ("REFERENCE", "CONTROL") => Files(".ascx"),
                ("REFERENCE", "PAGE") => Files(".aspx"),
                ("MASTERTYPE" or "PREVIOUSPAGETYPE" or "REFERENCE", "VIRTUALPATH") => [.. Files(".master"), .. Files(".aspx"), .. Files(".ascx")],
                ("IMPORT" or "REGISTER", "NAMESPACE") => [.. (controls?.Types.Namespaces ?? []).Select(n => new PageItem(n, PageItemKind.Namespace))],
                ("REGISTER" or "ASSEMBLY", "ASSEMBLY" or "NAME") => [.. (controls?.Types.Assemblies ?? []).Select(a => a.Name).Append(controls?.Types.AssemblyName).OfType<string>().Distinct(StringComparer.Ordinal)
                    .Select(n => new PageItem(n, PageItemKind.Namespace))],
                _ => [.. PageDirectives.TakenBy(directive.Name).Where(t => t.Name.Equals(valued.Name, StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Values).Select(v => new PageItem(v, PageItemKind.Value))],
            };
            return values.Count == 0 ? null : new PageItems(valued.ValueStart, values, NamePath + "#");
        }
        HashSet<string> written = [with(StringComparer.OrdinalIgnoreCase), .. directive.Attributes.Where(a => a.Value is not null).Select(a => a.Name)];
        return AttributesAt(directive.Attributes, caret, [.. PageDirectives.TakenBy(directive.Name).Where(t => !written.Contains(t.Name))
            .Select(t => new PageItem(t.Name, PageItemKind.Property, null, $"{t.Name}=\"$1\""))]);

        IReadOnlyList<PageItem> Files(string extension) => [.. files(extension).Select(f => new PageItem(f, PageItemKind.File))];
    }

    /// <summary>The tags that may stand where one is begun: a control's own properties, a collection's items, else every control.</summary>
    private static PageItems? Tags(PageFile page, PageTag tag, PageControls? controls)
    {
        if (controls is null)
        {
            return null;
        }
        bool bare = tag.Attributes.Count == 0, alone = false;
        List<PageItem> items = [];
        if (tag.Parent is { } parent && Held(controls, parent) is var (elements, item) && (elements is not null || item is not null))
        {
            alone = true;
            items.AddRange((elements ?? []).Select(e => new PageItem(e.Name, PageItemKind.Element, e.Type.Display, null, PageNamed.Declared(e))));
            items.AddRange(item is null ? [] : controls.Items(item).Select(i => new PageItem($"{i.Prefix}:{i.Type.Name}", PageItemKind.Control, i.Type.Namespace, null, PageNamed.Declared(i.Type))));
        }
        else
        {
            foreach (string prefix in controls.Prefixes)
            {
                items.AddRange(controls.Under(prefix).Select(c => new PageItem($"{prefix}:{c.Name}", PageItemKind.Control, c.Type?.Namespace ?? Path.GetFileName(c.Source),
                    bare ? $"{prefix}:{c.Name} ID=\"$1\" {RunAtServer}" : null, c.Type is { } type ? PageNamed.Declared(type) : null)));
            }
        }
        return items.Count == 0 ? null : new PageItems(tag.NameStart, items, ":.-") { Alone = alone };
    }

    /// <summary>What an element's tags hold where that isn't a page's content: a control's properties as elements, or its default
    /// property's or its own collection's items; neither where anything may stand there, or what may isn't known.</summary>
    private static (IReadOnlyList<ClrMember>? Elements, ClrType? Item) Held(PageControls controls, PageTag parent)
    {
        if (controls.Of(parent) is { } control)
        {
            if (control.Type is not { } type || controls.InsideOf(type) is not { AsProperties: true } inside)
            {
                return (null, null);
            }
            return inside.Default is { } taken && !controls.IsTemplate(taken) ? ([], ItemOf(controls, taken)) : ([.. controls.OfferedIn(type)], null);
        }
        return PropertyOf(controls, parent) is { } property && !controls.IsTemplate(property) ? (null, ItemOf(controls, property)) : (null, null);
    }

    private static ClrType? ItemOf(PageControls controls, ClrMember property) => controls.Types.Resolve(property.Type) is { } collection ? controls.ItemOf(collection) : null;

    /// <summary>The property an element with no prefix writes, of the control it stands in; null for an element of HTML's.</summary>
    internal static ClrMember? PropertyOf(PageControls controls, PageTag tag) =>
        tag is { Prefix: null, Parent: { } parent } && controls.Of(parent)?.Type is { } type && controls.InsideOf(type) is { AsProperties: true }
            ? controls.ElementsOf(type).FirstOrDefault(e => e.Name.Equals(tag.Name, StringComparison.OrdinalIgnoreCase)) : null;

    private static PageItems? InTag(PageFile page, PageTag tag, int caret, PageControls? controls)
    {
        ClrType? type = controls?.TypeOf(tag);
        if (ValueAt(tag.Attributes, caret) is { } valued)
        {
            if (valued.Name.Equals("runat", StringComparison.OrdinalIgnoreCase))
            {
                return new PageItems(valued.ValueStart, [new PageItem("server", PageItemKind.Value)], string.Empty);
            }
            if (type is null || valued.HasCode || controls!.Attribute(type, valued.Name) is not { } property)
            {
                return null;
            }
            if (property.IsEvent)
            {
                return PageHandlers.Offered(page, tag, valued, property, controls);
            }
            IReadOnlyList<PageItem> values = property.Member.Has("IDReferenceProperty")
                ? [.. page.Tags.Where(t => t.RunsAtServer && t != tag).SelectMany(t => t.Attributes.Where(a => a.Name.Equals("ID", StringComparison.OrdinalIgnoreCase) && a.Value is { Length: > 0 })
                    .Select(a => new PageItem(a.Value!, PageItemKind.Value, t.Name))).DistinctBy(i => i.Label, StringComparer.OrdinalIgnoreCase)]
                : [.. controls.ValuesOf(property).Select(v => new PageItem(v, PageItemKind.Value, property.Member.Type.Display))];
            return values.Count == 0 ? null : new PageItems(valued.ValueStart, values, string.Empty);
        }
        HashSet<string> written = [with(StringComparer.OrdinalIgnoreCase), .. tag.Attributes.Where(a => a.Value is not null).Select(a => a.Name)];
        List<PageItem> items = type is null ? [] : [.. controls!.AttributesOf(type).Where(p => p.Browsable && !written.Contains(p.Name)).DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new PageItem(p.Name, p.IsEvent ? PageItemKind.Event : PageItemKind.Property, p.Member.Type.Display, $"{p.Name}=\"$1\"", PageNamed.Declared(p.Member)) { Reopens = p.IsEvent || controls.ValuesOf(p).Count > 0 })];
        if (!written.Contains("runat"))
        {
            items.Add(new PageItem("runat", PageItemKind.Property, null, RunAtServer));
        }
        return AttributesAt(tag.Attributes, caret, items);
    }

    internal static PageAttribute? ValueAt(IReadOnlyList<PageAttribute> attributes, int caret) => attributes.FirstOrDefault(a => a.Value is not null && a.ValueStart <= caret && caret <= a.ValueEnd);

    /// <summary>The attributes for a name being written at a place, or none written there yet.</summary>
    private static PageItems? AttributesAt(IReadOnlyList<PageAttribute> attributes, int caret, IReadOnlyList<PageItem> items) =>
        items.Count == 0 ? null : new PageItems(attributes.FirstOrDefault(a => a.NameStart <= caret && caret <= a.NameEnd)?.NameStart ?? caret, items, "-");
}
