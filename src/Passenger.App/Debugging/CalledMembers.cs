using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Dap;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Text;
using SymbolKind = Passenger.Lsp.SymbolKind;

namespace Passenger.App.Debugging;

/// <summary>A member a caret is in, as the Timeline's calls take their method from it: its lines (from zero, the editor's), its
/// name as the Timeline's calls name it (<see cref="RecordedCalls.NameOf"/>), and the places inside it written as methods of
/// their own, its lambdas and local functions, whose calls are not its own (each its first line and column and its last,
/// from zero).</summary>
public sealed record CalledMember(int Line, int EndLine, string Name, IReadOnlyList<(int Line, int Column, int EndLine, int EndColumn)> Apart);

/// <summary>The member a caret is in: the innermost method, constructor, operator, accessor, property, local function or
/// lambda round it (the compiler makes each lambda a method, which a recording keeps), or a program's top-level statements,
/// which are its Main.</summary>
public static class CalledMembers
{
    /// <summary>The member a place of C# code is in; null where it is in none.</summary>
    public static CalledMember? At(ParsedText syntax, int offset)
    {
        SyntaxNode root = syntax.Root;
        if (root.FullSpan.Length == 0)
        {
            return null;
        }
        SyntaxNode? at = root.FindToken(Math.Clamp(offset, 0, root.FullSpan.End - 1)).Parent;
        SyntaxNode? member = at?.AncestorsAndSelf().FirstOrDefault(node => IsMember(node) || node is AnonymousFunctionExpressionSyntax);
        if (member is AnonymousFunctionExpressionSyntax lambda)
        {
            // Named as its frame names it: by the member it is written in, past local functions, a field's initializer by its type.
            string? written = lambda.Ancestors().FirstOrDefault(node => IsMember(node) && node is not LocalFunctionStatementSyntax || node is BaseTypeDeclarationSyntax) switch
            {
                BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
                { } outer => NameOf(outer),
                null => null,
            };
            return Spanning(syntax, lambda, lambda.Span, RecordedCalls.LambdaIn(written));
        }
        if (member is not null)
        {
            return Spanning(syntax, member, member.Span, NameOf(member));
        }
        // Top-level statements are Main's, wherever among them the caret is.
        if (at?.AncestorsAndSelf().OfType<GlobalStatementSyntax>().FirstOrDefault() is null)
        {
            return null;
        }
        GlobalStatementSyntax[] statements = [.. root.ChildNodes().OfType<GlobalStatementSyntax>()];
        TextSpan span = TextSpan.FromBounds(statements[0].SpanStart, statements[^1].Span.End);
        return Spanning(syntax, root, span, "Main");
    }

    /// <summary>The innermost method, constructor, property or the like a place of a file is in, by its language server's
    /// <paramref name="outline"/> of the text; the lambdas and local functions of one written in C# (<paramref name="csharp"/>, a
    /// Razor component's) apart.</summary>
    public static CalledMember? Served(IReadOnlyList<DocumentSymbol> outline, TextSnapshot text, int offset, bool csharp)
    {
        ServerLines lines = ServerLines.Of(text);
        if (DocumentSymbol.PathTo(outline, lines.PositionOf(offset)).LastOrDefault(symbol => symbol.Kind
                is SymbolKind.Method or SymbolKind.Constructor or SymbolKind.Property or SymbolKind.Event or SymbolKind.Operator or SymbolKind.Function) is not { } symbol)
        {
            return null;
        }
        (int start, int end) = (lines.OffsetOf(symbol.Range.Start), lines.OffsetOf(symbol.Range.End));
        (int line, int endLine) = (text.GetLineFromOffset(start), text.GetLineFromOffset(end));
        // The server writes a method's parameters after its name.
        string name = symbol.Name.Split('(')[0];
        if (!csharp)
        {
            return new CalledMember(line, endLine, name, []);
        }
        const string before = "class C{";
        ParsedText member = new(CSharpParsing.Parse($"{before}{text.GetText(new TextRange(start, end - start))}}}"), text);
        List<(int, int, int, int)> apart = [];
        foreach (SyntaxNode inside in member.Root.DescendantNodes(node => !IsWrittenApart(node)).Where(IsWrittenApart))
        {
            (int from, int fromColumn) = Place(member, inside.SpanStart - before.Length + start);
            (int to, int toColumn) = Place(member, inside.Span.End - before.Length + start);
            apart.Add((from, fromColumn, to, toColumn));
        }
        return new CalledMember(line, endLine, name, apart);
    }

    private static bool IsMember(SyntaxNode node) =>
        node is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax or BasePropertyDeclarationSyntax;

    /// <summary>A member over a stretch of <paramref name="holder"/>, its lambdas and local functions there apart.</summary>
    private static CalledMember Spanning(ParsedText syntax, SyntaxNode holder, TextSpan span, string name)
    {
        List<(int, int, int, int)> apart = [];
        foreach (SyntaxNode inside in holder.DescendantNodes(span, node => node == holder || !IsWrittenApart(node)))
        {
            if (inside != holder && IsWrittenApart(inside) && span.Contains(inside.Span))
            {
                (int line, int column) = Place(syntax, inside.SpanStart);
                (int endLine, int endColumn) = Place(syntax, inside.Span.End);
                apart.Add((line, column, endLine, endColumn));
            }
        }
        return new CalledMember(syntax.Text.GetLineFromOffset(span.Start), syntax.Text.GetLineFromOffset(span.End), name, apart);
    }

    private static bool IsWrittenApart(SyntaxNode node) => node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax;

    private static (int Line, int Column) Place(ParsedText syntax, int offset)
    {
        int line = syntax.Text.GetLineFromOffset(offset);
        return (line, offset - syntax.Text.GetLineStart(line));
    }

    private static string NameOf(SyntaxNode member) => member switch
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
        ConversionOperatorDeclarationSyntax conversion => $"({conversion.Type})",
        _ => string.Empty,
    };
}
