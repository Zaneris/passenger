using Passenger.Text;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>Where a page's names lead: a directive's to its code file, its master page, its class or a user control's file; a tag's to its
/// user control's file and its class; an attribute's to the property or event it sets; a handler's to its method.</summary>
public static class PageNavigation
{
    /// <summary>The directives' attributes that name a file, by its address in the site or from the page.</summary>
    private static readonly string[] Files = ["CodeBehind", "CodeFile", "Src", "MasterPageFile", "VirtualPath"];

    /// <summary>What the name at a place is and where it leads; null for a place that names nothing known.</summary>
    /// <param name="isFile">Whether a file is there, asked of a path a page names.</param>
    public static XamlSymbol? At(PageFile page, int offset, PageControls? controls, string path, string root, Func<string, bool> isFile)
    {
        if (page.DirectiveAt(offset) is { } directive)
        {
            if (PageItems.ValueAt(directive.Attributes, offset) is not { Value: { } value } named)
            {
                return null;
            }
            TextRange whole = new(named.ValueStart, value.Length);
            if (Files.Contains(named.Name, StringComparer.OrdinalIgnoreCase))
            {
                return PageConfig.Mapped(value, Path.GetDirectoryName(path)!, root) is { } file && isFile(file) ? new XamlSymbol(whole, value, [FileTarget(file)]) : null;
            }
            return named.Name.Equals("Inherits", StringComparison.OrdinalIgnoreCase) && controls is not null && ClassOf(page, controls) is { } type
                ? new XamlSymbol(whole, value, [XamlNavigation.TypeTarget(type)]) : null;
        }
        if (controls is null || page.TagAt(offset) is not { } tag)
        {
            return null;
        }
        if (offset <= tag.NameEnd)
        {
            TextRange tagged = new(tag.NameStart, tag.Name.Length);
            if (controls.Of(tag) is not { } control)
            {
                return PageItems.PropertyOf(controls, tag) is { } property ? new XamlSymbol(tagged, tag.Name, [XamlNavigation.MemberTarget(property)])
                    : controls.TypeOf(tag) is { } element ? new XamlSymbol(tagged, tag.Name, [XamlNavigation.TypeTarget(element)]) : null;
            }
            // A user control is its file first: its class is beside it, and may be none of its own.
            List<XamlTarget> targets = [];
            if (control.Source is { } source && isFile(source))
            {
                targets.Add(FileTarget(source));
            }
            else if (control.Type is { } type)
            {
                targets.Add(XamlNavigation.TypeTarget(type));
            }
            return targets.Count == 0 ? null : new XamlSymbol(tagged, tag.Name, targets);
        }
        if (controls.TypeOf(tag) is not { } owner)
        {
            return null;
        }
        if (tag.Attributes.FirstOrDefault(a => a.NameStart <= offset && offset <= a.NameEnd) is { } attribute)
        {
            return controls.Attribute(owner, attribute.Name) is { } set ? new XamlSymbol(new TextRange(attribute.NameStart, attribute.Name.Length), attribute.Name, [XamlNavigation.MemberTarget(set.Member)]) : null;
        }
        if (PageItems.ValueAt(tag.Attributes, offset) is not { HasCode: false, Value: { Length: > 0 } written } valued || written.Trim() is not { Length: > 0 } name)
        {
            return null;
        }
        // A control's ID, and what refers to it, is the field the page's code has of it.
        PageProperty? given = controls.Attribute(owner, valued.Name);
        ClrMember? member = given is { IsEvent: true } ? HandlerOf(page, controls, name)
            : valued.Name.Equals("ID", StringComparison.OrdinalIgnoreCase) || given?.Member.Has("IDReferenceProperty") == true ? FieldOf(page, controls, name) : null;
        return member is null ? null : new XamlSymbol(new TextRange(valued.ValueStart + written.IndexOf(name, StringComparison.Ordinal), name.Length), name, [XamlNavigation.MemberTarget(member)]);
    }

    /// <summary>The class a page's code is in, by its directive's Inherits; null for a page of none, or one not known.</summary>
    public static ClrType? ClassOf(PageFile page, PageControls controls) =>
        page.Main?["Inherits"]?.Split(',')[0].Trim() is { Length: > 0 } name ? controls.Types.Find(name, controls.Code) : null;

    /// <summary>The field a page's class, or what it derives from, has a control by.</summary>
    private static ClrMember? FieldOf(PageFile page, PageControls controls, string id) => ClassOf(page, controls) is { } type
        ? controls.Types.SelfAndBases(type).SelectMany(t => t.Members).FirstOrDefault(m => m.Kind is MemberKind.Field or MemberKind.Property && m.Name == id) : null;

    /// <summary>The method of a page's class, or of what it derives from, an event is given to.</summary>
    public static ClrMember? HandlerOf(PageFile page, PageControls controls, string name) => ClassOf(page, controls) is { } type
        ? controls.Types.SelfAndBases(type).SelectMany(t => t.Members).FirstOrDefault(m => m.Kind == MemberKind.Method && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) : null;

    private static XamlTarget FileTarget(string file) => new(XamlTargetKind.File, Path.GetFileName(file)) { Path = file };
}
