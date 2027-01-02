namespace Passenger.Core;

/// <summary>The variables Razor makes in the C# of a component's markup, which nobody wrote: the builder the markup is written to
/// (<c>__builder</c> in BuildRenderTree, <c>__builder2</c> and on in the markup given another component) and the render mode a
/// tag gives (<c>__renderMode</c>). Told by their types as well, so a variable of the person's own whose name begins so stays,
/// as does the <c>__builder</c> a method of theirs takes to write markup with. A page's class holds what runs its tag helpers
/// too, told the same way.</summary>
public static class RazorNames
{
    private const string Builder = "__builder";

    /// <summary>Whether a variable of a frame is Razor's: by its name, its type (null where it could not be read), the frame's
    /// method as metadata names it, and the file its code is in.</summary>
    public static bool IsMade(string variable, string? type, string method, string? file)
    {
        if (!variable.StartsWith("__", StringComparison.Ordinal) || file?.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase) != true)
        {
            return false;
        }
        string? own = type?[(type.LastIndexOf('.') + 1)..];
        return variable == "__renderMode" ? own is null || own.EndsWith("RenderMode", StringComparison.Ordinal)
            : variable == Builder ? IsMarkup(method)
            : variable.StartsWith(Builder, StringComparison.Ordinal) && variable.AsSpan(Builder.Length).IndexOfAnyExceptInRange('0', '9') < 0 && own is null or "RenderTreeBuilder";
    }

    /// <summary>Whether a member of a page's or view's class is one Razor runs its tag helpers with: the runner's own, by its type,
    /// or a tag helper kept under its type's whole name (<c>__Shop_StampTagHelper</c>).</summary>
    public static bool IsMadeMember(string member, string? type) => member.StartsWith("__", StringComparison.Ordinal) && (member == "__tagHelperStringValueBuffer"
        || type is not null && (type.StartsWith("Microsoft.AspNetCore.Razor.Runtime.TagHelpers.", StringComparison.Ordinal)
            || type == "Microsoft.AspNetCore.Razor.TagHelpers.TagHelperAttribute" && member.StartsWith("__tagHelperAttribute_", StringComparison.Ordinal)
            || type.EndsWith("TagHelper", StringComparison.Ordinal) && member.AsSpan(2).SequenceEqual(type.Replace('.', '_'))));

    /// <summary>Whether a method is a component's markup, or a lambda or local function written in it.</summary>
    private static bool IsMarkup(string method) => (CompilerNames.WrittenIn(method)?.Enclosing ?? method) == "BuildRenderTree";
}
