using System.Text.RegularExpressions;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>The names in a page's data binding, <c>Eval("Customer.Name")</c> and <c>Bind("Name")</c>: the properties of what a template or a
/// list is bound to, which C# sees as text alone.</summary>
public static partial class PageBinding
{
    /// <summary>Whether a name is being written at the end of a text, a call's opening quote before it.</summary>
    public static bool IsNaming(string before) => Naming().IsMatch(before);

    /// <summary>The properties a binding's name may go on with at a place: of the item's type, or of what the names before a dot lead to.
    /// Null for a place in no binding's name, or where the item's type isn't known.</summary>
    public static PageItems? At(PageFile page, int offset, PageControls controls)
    {
        if (Naming().Match(page.Text[..offset]) is not { Success: true } naming || ItemAt(page, controls, offset) is not { } type)
        {
            return null;
        }
        string[] path = naming.Groups["path"].Value.Split('.');
        foreach (string name in path[..^1])
        {
            if (Properties(controls, type).FirstOrDefault(p => p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } step || controls.Types.Resolve(step.Type) is not { } next)
            {
                return null;
            }
            type = next;
        }
        return new PageItems(offset - path[^1].Length, [.. Properties(controls, type).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new PageItem(p.Name, PageItemKind.Property, p.Type.Display, Code: PageNamed.Declared(p)))], string.Empty) { Alone = true };
    }

    private static IEnumerable<ClrMember> Properties(PageControls controls, ClrType type) => controls.Types.MembersOf(type)
        .Where(m => m is { Kind: MemberKind.Property, IsStatic: false, IsPublic: true, Parameters.Count: 0 }).DistinctBy(m => m.Name);

    /// <summary>What a place in a page is bound to an item of: the ItemType of the nearest control above it that says one, else what the
    /// method its SelectMethod names gives.</summary>
    private static ClrType? ItemAt(PageFile page, PageControls controls, int offset)
    {
        for (PageTag? at = page.Tags.LastOrDefault(t => t.Start < offset); at is not null; at = at.Parent)
        {
            if (PageScript.IsEnded(at, offset))
            {
                continue;
            }
            if (Said(at, "ItemType") is { } named)
            {
                return controls.Types.Find(named);
            }
            if (Said(at, "SelectMethod") is { } method)
            {
                return PageNavigation.HandlerOf(page, controls, method)?.Type is { Arguments: [{ } item] } ? controls.Types.Resolve(item) : null;
            }
        }
        return null;
    }

    private static string? Said(PageTag tag, string attribute) =>
        tag.Attributes.FirstOrDefault(a => a.Name.Equals(attribute, StringComparison.OrdinalIgnoreCase)) is { HasCode: false, Value: { } value } && value.Trim() is { Length: > 0 } said ? said : null;

    [GeneratedRegex("\\b(Eval|Bind)\\s*\\(\\s*\"(?<path>[\\w.]*)\\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.RightToLeft)]
    private static partial Regex Naming();
}
