using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>What is wrong in a page's directives and server controls, each only where all that could make it right is known: a control
/// whose type isn't read, a value code gives, and what a control builds of its tags by code of its own are said nothing of.</summary>
public static class PageDiagnostics
{
    public static IReadOnlyList<XamlDiagnostic> Of(PageFile page, PageControls? controls)
    {
        List<XamlDiagnostic> found = [];
        foreach (PageDirective directive in page.Directives.Where(d => d.Name.Length > 0 && !PageDirectives.IsKnown(d.Name)))
        {
            found.Add(new XamlDiagnostic(new TextRange(directive.NameStart, directive.Name.Length), XamlSeverity.Error, PageWords.DirectiveUnknown(name: Words.Verbatim(directive.Name))));
        }
        if (controls is not null)
        {
            foreach (PageTag tag in page.Tags)
            {
                Tag(page, tag, controls, found);
            }
        }
        return found;
    }

    private static void Tag(PageFile page, PageTag tag, PageControls controls, List<XamlDiagnostic> found)
    {
        TextRange name = new(tag.NameStart, tag.Name.Length);
        if (tag is { Prefix: not null, Ended: false, Attributes.Count: 0 })
        {
            // Being written.
            return;
        }
        if (tag.Prefix is not { } prefix)
        {
            InnerElement(tag, name, controls, found);
            return;
        }
        if (!controls.Knows(prefix))
        {
            // Other markup's prefixes (svg's, a namespace's) are the browser's: only what the server is asked to make may be wrong.
            if (tag.RunsAtServer)
            {
                found.Add(new XamlDiagnostic(new TextRange(tag.NameStart, prefix.Length), XamlSeverity.Warning, PageWords.PrefixUnknown(prefix: Words.Verbatim(prefix))));
            }
            return;
        }
        if (controls.Of(tag) is not { } control)
        {
            return;
        }
        if (control.Missing)
        {
            found.Add(new XamlDiagnostic(name, XamlSeverity.Error, PageWords.ControlUnknown(name: Words.Verbatim(tag.LocalName), prefix: Words.Verbatim(prefix))));
            return;
        }
        bool isControl = control.Source is not null || control.Type is { } made && controls.Types.IsA(made, "System.Web.UI.Control");
        // Said once the tag is ended: one being written has yet to say so.
        if (isControl && !tag.Attributes.Any(a => a.Name.Equals("runat", StringComparison.OrdinalIgnoreCase)) && tag.Ended && InContent(tag, controls))
        {
            found.Add(new XamlDiagnostic(name, XamlSeverity.Warning, PageWords.NotRunAtServer(name: Words.Verbatim(tag.Name), attribute: Words.Code("runat=\"server\""))));
        }
        if (control.Type is not { } type || !controls.IsWhole(type))
        {
            return;
        }
        foreach (PageAttribute attribute in tag.Attributes.Where(a => !a.Name.Equals("runat", StringComparison.OrdinalIgnoreCase) && !a.Name.Contains(':')))
        {
            PageProperty? property = controls.Attribute(type, attribute.Name);
            if (property is null)
            {
                if (!controls.TakesAny(type) && attribute.Value is not null && !Reaches(controls, type, attribute.Name))
                {
                    found.Add(new XamlDiagnostic(new TextRange(attribute.NameStart, attribute.Name.Length), XamlSeverity.Error, PageWords.PropertyUnknown(name: Words.Verbatim(attribute.Name), type: Words.Verbatim(type.Name))));
                }
            }
            else if (property.IsEvent)
            {
                if (attribute is { HasCode: false, Value: { Length: > 0 } handler } && PageHandlers.Lacks(page, controls, handler.Trim(), out ClrType owner))
                {
                    found.Add(new XamlDiagnostic(new TextRange(attribute.ValueStart, handler.Length), XamlSeverity.Error, PageWords.HandlerUnknown(name: Words.Verbatim(handler.Trim()), type: Words.Verbatim(owner.Name)))
                    {
                        Fixes = PageHandlers.Creates(controls, owner, handler.Trim(), property.Member) is { } create ? [create] : [],
                    });
                }
            }
            else if (attribute is { HasCode: false, Value: { } value } && controls.Refuses(property, value))
            {
                found.Add(new XamlDiagnostic(new TextRange(attribute.ValueStart, value.Length), XamlSeverity.Error,
                    PageWords.ValueRefused(value: Words.Verbatim(value), property: Words.Verbatim(property.Name), type: Words.Verbatim(property.Member.Type.Display))));
            }
        }
    }

    /// <summary>Whether a tag stands in a page's or a template's own content, where each tag says for itself that the server makes it:
    /// the tags a control builds of its own (a table's rows) needn't, nor do those of one whose type isn't known.</summary>
    private static bool InContent(PageTag tag, PageControls controls)
    {
        for (PageTag? at = tag.Parent; at is not null; at = at.Parent)
        {
            if (PageItems.PropertyOf(controls, at) is { } property)
            {
                return controls.IsTemplate(property);
            }
            if (controls.Of(at) is { } control)
            {
                return control.Type is { } type && controls.InsideOf(type) is { AsProperties: false };
            }
        }
        return true;
    }

    /// <summary>Whether an attribute names a member of a control all the same, one a page isn't offered.</summary>
    private static bool Reaches(PageControls controls, ClrType type, string name) =>
        controls.Types.MembersOf(type).Any(m => m.Name.Equals(name.Split('-')[0], StringComparison.OrdinalIgnoreCase));

    /// <summary>An element with no prefix where a control takes its own properties alone, which names none.</summary>
    private static void InnerElement(PageTag tag, TextRange name, PageControls controls, List<XamlDiagnostic> found)
    {
        if (tag.Name.Length > 0 && tag.Parent is { } parent && controls.Of(parent)?.Type is { } type && controls.IsWhole(type) && controls.InsideOf(type) is { AsProperties: true, Default: null }
            && !Reaches(controls, type, tag.Name))
        {
            found.Add(new XamlDiagnostic(name, XamlSeverity.Error, PageWords.PropertyUnknown(name: Words.Verbatim(tag.Name), type: Words.Verbatim(type.Name))));
        }
    }
}
