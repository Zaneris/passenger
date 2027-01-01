using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Languages.CSharp;

/// <summary>Where what C# declares may be named from.</summary>
public enum NameReach
{
    /// <summary>The body it is declared in alone: a local, a local function, a lambda's parameter.</summary>
    Body,

    /// <summary>Its own project: a private member, or one of a private type.</summary>
    Project,

    /// <summary>Any project that references its own, an internal one's friends among them.</summary>
    Everywhere,
}

/// <summary>Reads from a file's syntax where a name declared in it may be used.</summary>
public static class DeclarationReach
{
    /// <summary>Where the name declared at an offset may be used: a parameter wherever its method is, as a call may name it.</summary>
    public static NameReach Of(ParsedText syntax, int offset)
    {
        NameReach reach = NameReach.Everywhere;
        for (SyntaxNode? at = syntax.Root.FindToken(offset).Parent; at is not null; at = at.Parent)
        {
            if (at is StatementSyntax or AnonymousFunctionExpressionSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax or QueryExpressionSyntax)
            {
                return NameReach.Body;
            }
            if (at is MemberDeclarationSyntax member && IsPrivate(member))
            {
                reach = NameReach.Project;
            }
        }
        return reach;
    }

    /// <summary>Whether a declaration is private to its type, as one is that says no access in a class or struct, or to its file.</summary>
    private static bool IsPrivate(MemberDeclarationSyntax member)
    {
        SyntaxTokenList modifiers = member.Modifiers;
        if (modifiers.Any(SyntaxKind.FileKeyword))
        {
            return true;
        }
        if (member.Parent is not TypeDeclarationSyntax type || member is BaseMethodDeclarationSyntax { Parent: InterfaceDeclarationSyntax }
            || modifiers.Any(SyntaxKind.PublicKeyword) || modifiers.Any(SyntaxKind.InternalKeyword) || modifiers.Any(SyntaxKind.ProtectedKeyword))
        {
            return false;
        }
        if (modifiers.Any(SyntaxKind.PrivateKeyword))
        {
            return true;
        }
        // One that implements an interface's by its name is used as the interface's is, and a partial type's access may stand in another part.
        return type is not InterfaceDeclarationSyntax && !(member is BaseTypeDeclarationSyntax && modifiers.Any(SyntaxKind.PartialKeyword))
            && !member.ChildNodes().OfType<ExplicitInterfaceSpecifierSyntax>().Any();
    }
}
