using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>A symbol of a site's C# as a page may name it: its kind by its documentation id's letter (T, M, F, P, E), the type it is or
/// is a member of, and its own name.</summary>
public sealed record PageSymbol(char Kind, string Type, string Name)
{
    /// <summary>The symbol of a documentation id; null for one no page names.</summary>
    public static PageSymbol? Of(string id)
    {
        if (id.Length < 3 || id[1] != ':' || id[0] is not ('T' or 'M' or 'F' or 'P' or 'E'))
        {
            return null;
        }
        string named = id[2..].Split('(')[0];
        int dot = named.LastIndexOf('.');
        return id[0] == 'T' ? new PageSymbol('T', named, named[(dot + 1)..]) : dot > 0 ? new PageSymbol(id[0], named[..dot], named[(dot + 1)..]) : null;
    }
}

/// <summary>Where a page names a symbol of its site's C#: a method given to an event, a control's field by its ID and by what refers to
/// that, a control's property or event by its attribute or element, a class by the page's Inherits or a control's tag.</summary>
public static class PageUses
{
    /// <summary>The directives' attributes that name a class.</summary>
    private static readonly string[] Classes = ["Inherits", "Class", "TypeName"];

    /// <summary>The ranges that are the symbol's own name, in the page's order: what a rename of it writes over.</summary>
    public static IReadOnlyList<TextRange> Of(PageFile page, PageControls controls, PageSymbol symbol)
    {
        List<TextRange> found = [];
        if (symbol.Kind == 'T')
        {
            foreach (PageAttribute named in page.Directives.SelectMany(d => d.Attributes).Where(a => Classes.Contains(a.Name, StringComparer.OrdinalIgnoreCase)))
            {
                if (named.Value is { } value && value.Split(',')[0] is var type && type.Trim() == symbol.Type)
                {
                    found.Add(new TextRange(named.ValueStart + type.TrimEnd().Length - symbol.Name.Length, symbol.Name.Length));
                }
            }
        }
        bool ofPage = PageNavigation.ClassOf(page, controls) is { } own && controls.Types.SelfAndBases(own).Any(t => IsNamed(t, symbol.Type));
        foreach (PageTag tag in page.Tags)
        {
            if (symbol.Kind == 'T')
            {
                if (tag.Prefix is not null && controls.Of(tag) is { Source: null, Type: { } made } && IsNamed(made, symbol.Type))
                {
                    AddName(page, tag, tag.NameStart + tag.Prefix.Length + 1, found);
                }
                continue;
            }
            if (symbol.Kind is 'P' && PageItems.PropertyOf(controls, tag) is { } written && Is(written, symbol))
            {
                AddName(page, tag, tag.NameStart, found);
            }
            if (controls.TypeOf(tag) is not { } owner)
            {
                continue;
            }
            foreach (PageAttribute attribute in tag.Attributes)
            {
                bool isId = attribute.Name.Equals("ID", StringComparison.OrdinalIgnoreCase);
                PageProperty? set = controls.Attribute(owner, attribute.Name);
                if (attribute is { HasCode: false, Value: { } value } && value.Trim() == symbol.Name && ofPage
                    && (symbol.Kind == 'M' ? set is { IsEvent: true } : symbol.Kind is 'F' or 'P' && tag.RunsAtServer && (isId || set?.Member.Has("IDReferenceProperty") == true) && HasControl(page, symbol.Name)))
                {
                    found.Add(new TextRange(attribute.ValueStart + value.IndexOf(symbol.Name, StringComparison.Ordinal), symbol.Name.Length));
                }
                if (symbol.Kind is 'P' or 'E' && set is not null && Is(set.Member, symbol) && attribute.Name.EndsWith(symbol.Name, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(new TextRange(attribute.NameEnd - symbol.Name.Length, symbol.Name.Length));
                }
            }
        }
        return [.. found.Distinct().OrderBy(r => r.Start)];
    }

    private static bool HasControl(PageFile page, string id) =>
        page.Tags.Any(t => t.RunsAtServer && t.Attributes.Any(a => a.Name.Equals("ID", StringComparison.OrdinalIgnoreCase) && a.Value?.Trim() == id));

    private static bool Is(ClrMember member, PageSymbol symbol) => member.Name == symbol.Name && IsNamed(member.DeclaringType, symbol.Type);

    /// <summary>Whether a type is one a documentation id names, which writes a nested type's '+' as a '.'.</summary>
    private static bool IsNamed(ClrType type, string named) => type.FullName.Replace('+', '.') == named;

    /// <summary>An element's name from a place in its start tag on, and in the tag that ends it.</summary>
    private static void AddName(PageFile page, PageTag tag, int start, List<TextRange> found)
    {
        found.Add(new TextRange(start, tag.NameEnd - start));
        if (tag.EndName is { } ends)
        {
            found.Add(new TextRange(ends + start - tag.NameStart, tag.NameEnd - start));
        }
    }
}
