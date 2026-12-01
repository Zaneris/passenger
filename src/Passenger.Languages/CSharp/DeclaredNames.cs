using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Languages.CSharp;

/// <summary>Where a declaration is named in its code, as the outline goes to it and a symbol's place is told. Compiled into
/// each assembly that reads declarations.</summary>
internal static class DeclaredNames
{
    /// <summary>The token a declaration is named by (an operator's, an indexer's and a conversion's what stands for one, a
    /// field's its first variable's); null for a node that declares nothing.</summary>
    public static SyntaxToken? Of(SyntaxNode node) => node switch
    {
        BaseTypeDeclarationSyntax type => type.Identifier,
        DelegateDeclarationSyntax @delegate => @delegate.Identifier,
        MethodDeclarationSyntax method => method.Identifier,
        ConstructorDeclarationSyntax constructor => constructor.Identifier,
        DestructorDeclarationSyntax destructor => destructor.Identifier,
        OperatorDeclarationSyntax @operator => @operator.OperatorToken,
        ConversionOperatorDeclarationSyntax conversion => conversion.Type.GetFirstToken(),
        PropertyDeclarationSyntax property => property.Identifier,
        EventDeclarationSyntax @event => @event.Identifier,
        IndexerDeclarationSyntax indexer => indexer.ThisKeyword,
        BaseFieldDeclarationSyntax field when field.Declaration.Variables.Count > 0 => field.Declaration.Variables[0].Identifier,
        VariableDeclaratorSyntax variable => variable.Identifier,
        EnumMemberDeclarationSyntax enumMember => enumMember.Identifier,
        LocalFunctionStatementSyntax local => local.Identifier,
        _ => null,
    };
}
