using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Languages.CSharp;

namespace Passenger.App.Debugging;

/// <summary>The member a caret is in, as the Timeline's calls take their method from it: the innermost method, constructor,
/// operator, accessor, property or local function round it (a lambda's calls are its method's, as a recording keeps them), or a
/// top-level program's statements, which are its Main; its lines (from zero, the editor's) and its name.</summary>
public static class CalledMembers
{
    public static (int Line, int EndLine, string Name)? At(ParsedText syntax, int offset)
    {
        SyntaxNode root = syntax.Root;
        if (root.FullSpan.Length == 0)
        {
            return null;
        }
        SyntaxNode? at = root.FindToken(Math.Clamp(offset, 0, root.FullSpan.End - 1)).Parent;
        SyntaxNode? member = at?.AncestorsAndSelf().FirstOrDefault(node => node is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax
            or BasePropertyDeclarationSyntax);
        if (member is null)
        {
            // Top-level statements are Main's, wherever among them the caret is.
            if (at?.AncestorsAndSelf().OfType<GlobalStatementSyntax>().FirstOrDefault() is null)
            {
                return null;
            }
            GlobalStatementSyntax[] statements = [.. root.ChildNodes().OfType<GlobalStatementSyntax>()];
            return (syntax.Text.GetLineFromOffset(statements[0].SpanStart), syntax.Text.GetLineFromOffset(statements[^1].Span.End), "Main");
        }
        string name = member switch
        {
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText,
            DestructorDeclarationSyntax destructor => destructor.Identifier.ValueText,
            LocalFunctionStatementSyntax local => local.Identifier.ValueText,
            AccessorDeclarationSyntax { Parent.Parent: PropertyDeclarationSyntax property } => property.Identifier.ValueText,
            AccessorDeclarationSyntax { Parent.Parent: EventDeclarationSyntax declared } => declared.Identifier.ValueText,
            AccessorDeclarationSyntax => "this",
            PropertyDeclarationSyntax property => property.Identifier.ValueText,
            EventDeclarationSyntax declared => declared.Identifier.ValueText,
            BasePropertyDeclarationSyntax => "this",
            OperatorDeclarationSyntax op => op.OperatorToken.ValueText,
            ConversionOperatorDeclarationSyntax conversion => conversion.Type.ToString(),
            _ => string.Empty,
        };
        return (syntax.Text.GetLineFromOffset(member.SpanStart), syntax.Text.GetLineFromOffset(member.Span.End), name);
    }
}
