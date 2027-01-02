using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Languages.CSharp;

namespace Passenger.Languages.WinForms;

/// <summary>A part of a class as a file declares it, for whether the Toolbox would offer the class: its full name, the types it
/// derives from as short names, whether anything of it says it isn't offered (abstract, generic, or its attributes), and
/// whether it declares a constructor of no arguments, or any other.</summary>
public sealed record DeclaredClass(string FullName, IReadOnlyList<string> Bases, bool Hidden, bool Plain, bool Constructed);

/// <summary>The components a project's own code declares, read from its files alone: what its Toolbox will list once the
/// project is built.</summary>
public static class DeclaredComponents
{
    /// <summary>Windows Forms' bases a control or component of one's own derives from that the Toolbox lists none of.</summary>
    private static readonly string[] Bases = ["Component", "Control", "UserControl", "ContainerControl", "ScrollableControl", "ButtonBase", "ListControl", "TextBoxBase", "UpDownBase"];

    /// <summary>The classes a file declares with a type they derive from, or a part of one, none nested in another.</summary>
    public static IReadOnlyList<DeclaredClass> Of(string text)
    {
        // Most files declare no class deriving from any; one that does writes both.
        if (!text.Contains("class ", StringComparison.Ordinal))
        {
            return [];
        }
        List<DeclaredClass> found = [];
        foreach (ClassDeclarationSyntax type in ((CompilationUnitSyntax)CSharpParsing.Parse(text).GetRoot())
            .DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<ClassDeclarationSyntax>())
        {
            List<ConstructorDeclarationSyntax> constructors = [.. type.Members.OfType<ConstructorDeclarationSyntax>().Where(c => !c.Modifiers.Any(SyntaxKind.StaticKeyword))];
            found.Add(new DeclaredClass(
                string.Join('.', type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()).Append(type.Identifier.ValueText)),
                [.. (type.BaseList?.Types ?? []).Select(b => Short(b.Type))],
                type.Modifiers.Any(SyntaxKind.AbstractKeyword) || type.Modifiers.Any(SyntaxKind.StaticKeyword) || type.TypeParameterList is not null
                    || type.AttributeLists.SelectMany(l => l.Attributes).Any(Hides),
                constructors.Any(c => c.ParameterList.Parameters.Count == 0 && c.Modifiers.Any(SyntaxKind.PublicKeyword)),
                constructors.Count > 0 || type.ParameterList is not null));
        }
        return found;
    }

    /// <summary>The full names of the classes of a project (<paramref name="parts"/>, of all its files) that are components the
    /// Toolbox would offer: one made with no arguments, not hidden from it, deriving from one of Windows Forms' or a library's
    /// (<paramref name="known"/>, by their short names), itself or by another class of the project's.</summary>
    public static IReadOnlyList<string> Offered(IEnumerable<DeclaredClass> parts, IReadOnlySet<string> known)
    {
        ILookup<string, DeclaredClass> classes = parts.ToLookup(p => p.FullName, StringComparer.Ordinal);
        Dictionary<string, List<string>> bases = [];
        foreach (IGrouping<string, DeclaredClass> type in classes)
        {
            string name = type.Key[(type.Key.LastIndexOf('.') + 1)..];
            if (!bases.TryGetValue(name, out List<string>? of))
            {
                bases[name] = of = [];
            }
            of.AddRange(type.SelectMany(p => p.Bases));
        }
        return [.. classes.Where(c => c.All(p => !p.Hidden) && (c.Any(p => p.Plain) || c.All(p => !p.Constructed)) && Derives([.. c.SelectMany(p => p.Bases)], [])).Select(c => c.Key)
            .Order(StringComparer.Ordinal)];

        bool Derives(IReadOnlyList<string> from, HashSet<string> passed) =>
            from.Any(b => known.Contains(b) || Bases.Contains(b) || bases.TryGetValue(b, out List<string>? own) && passed.Add(b) && Derives(own, passed));
    }

    /// <summary>Whether an attribute keeps its class out of the Toolbox: ToolboxItem, DesignTimeVisible or Browsable of false.</summary>
    private static bool Hides(AttributeSyntax attribute) => Hides(Short(attribute.Name)) && attribute.ArgumentList?.Arguments is [{ Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.FalseLiteralExpression } }];

    /// <summary>Whether an attribute of a short name, given false, does.</summary>
    internal static bool Hides(string attribute) =>
        attribute is "ToolboxItem" or "ToolboxItemAttribute" or "DesignTimeVisible" or "DesignTimeVisibleAttribute" or "Browsable" or "BrowsableAttribute";

    private static string Short(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => type.ToString(),
    };
}
