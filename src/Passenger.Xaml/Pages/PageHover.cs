using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>What a name in a page is: its declaration as C# writes it, what to say of it beside that, and the type that says it, by
/// which its assembly is told; and where the name stands.</summary>
public sealed record PageNamed(TextRange Range, string? Code, Words? Said, ClrType? Type)
{
    /// <summary>What a control's tag, its attribute or an element that writes its property names at a place; null for anything else.</summary>
    public static PageNamed? At(PageFile page, int offset, PageControls controls)
    {
        if (page.TagAt(offset) is not { } tag)
        {
            return null;
        }
        PageControl? control = controls.Of(tag);
        if (offset <= tag.NameEnd)
        {
            TextRange name = new(tag.NameStart, tag.Name.Length);
            if (control is null)
            {
                return PageItems.PropertyOf(controls, tag) is { } written ? new PageNamed(name, Declared(written), null, written.DeclaringType) : null;
            }
            return control.Type is { } type ? new PageNamed(name, Declared(type), control.Source is { } file ? Words.Verbatim(Path.GetFileName(file)) : null, type)
                : control.Missing ? null
                : new PageNamed(name, null, control.Source is { } source ? PageWords.UserControlUnbuilt(file: Words.Verbatim(Path.GetFileName(source))) : PageWords.ControlUnbuilt(name: Words.Verbatim(tag.Name)), null);
        }
        return control?.Type is { } owner && tag.Attributes.FirstOrDefault(a => a.NameStart <= offset && offset <= a.NameEnd) is { } attribute && controls.Attribute(owner, attribute.Name) is { } property
            ? new PageNamed(new TextRange(attribute.NameStart, attribute.Name.Length), Declared(property.Member), null, property.Member.DeclaringType) : null;
    }

    internal static string Declared(ClrType type) => $"class {type.FullName.Replace('+', '.')}";

    internal static string Declared(ClrMember member) =>
        $"{(member.Kind == MemberKind.Event ? "event " : string.Empty)}{member.Type.Display} {member.DeclaringType.Name}.{member.Name}";
}
