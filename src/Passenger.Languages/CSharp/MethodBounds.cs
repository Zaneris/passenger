using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Text;

namespace Passenger.Languages.CSharp;

/// <summary>Where the method a debugger's frame stopped in is written in a C# file, read from its parse: the lambda or local
/// function holding the place it stopped at, or a query clause's expression the compiler makes a lambda of, each a method of
/// its own; else the member holding it, with its lambdas and local functions; an accessor apart from its property's others; an
/// expression-bodied property's body or a property's initializer alone; a field's declaration, its initializer; a primary
/// constructor's parameters and base call; and every top-level statement of the file, which are one method. Only there does a
/// name mean what an evaluation in that frame reads.</summary>
public static class MethodBounds
{
    /// <summary>The method holding a place (line and column from zero, the editor's) of the file's text; null where the place
    /// is in no code that runs (a type's own words, a namespace's) or past the text's end.</summary>
    public static TextRange? At(ParsedText parsed, int line, int column)
    {
        if (line < 0 || line >= parsed.Text.LineCount)
        {
            return null;
        }
        LineSpan held = parsed.Text.GetLine(line);
        SyntaxNode root = parsed.Root;
        SyntaxToken token = root.FindToken(Math.Min(held.Start + Math.Clamp(column, 0, held.Length), Math.Max(0, root.FullSpan.End - 1)));
        for (SyntaxNode? node = token.Parent; node is not null; node = node.Parent)
        {
            switch (node)
            {
                case AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax:
                    return Of(node.Span);
                case ExpressionSyntax body when IsQueryLambda(body):
                    return Of(node.Span);
                case AccessorDeclarationSyntax or BaseMethodDeclarationSyntax or BaseFieldDeclarationSyntax
                    or ArrowExpressionClauseSyntax { Parent: BasePropertyDeclarationSyntax } or EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax }:
                    return Of(node.Span);
                case GlobalStatementSyntax global:
                    return TopLevel(global);
                case TypeDeclarationSyntax { ParameterList: { } parameters } type:
                    TextSpan header = TextSpan.FromBounds(parameters.SpanStart, type.BaseList?.Span.End ?? parameters.Span.End);
                    return header.Contains(token.SpanStart) ? Of(header) : null;
                case MemberDeclarationSyntax:
                    return null;
            }
        }
        return null;
    }

    /// <summary>The innermost loop a line (from zero, the editor's) stands in within its method, by its first and last lines;
    /// null where it stands in none, or past the text's end.</summary>
    public static (int First, int Last)? LoopAt(ParsedText parsed, int line)
    {
        if (line < 0 || line >= parsed.Text.LineCount)
        {
            return null;
        }
        LineSpan held = parsed.Text.GetLine(line);
        SyntaxNode root = parsed.Root;
        SyntaxToken token = root.FindToken(Math.Min(TextNavigation.IndentEnd(parsed.Text, held), Math.Max(0, root.FullSpan.End - 1)));
        for (SyntaxNode? node = token.Parent; node is not null; node = node.Parent)
        {
            switch (node)
            {
                case WhileStatementSyntax or DoStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax:
                    return (parsed.Text.GetLineFromOffset(node.SpanStart), parsed.Text.GetLineFromOffset(node.Span.End));
                case AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax:
                    return null;
            }
        }
        return null;
    }

    /// <summary>Every name the member a line (from zero, the editor's) stands in declares for its code alone: its parameters and
    /// locals, those of its lambdas, local functions and queries, and its class's primary constructor's parameters. A bare name
    /// among them may not be the type's member of that name. Null where the line stands in no member's code.</summary>
    public static IReadOnlySet<string>? NamesIn(ParsedText parsed, int line)
    {
        if (line < 0 || line >= parsed.Text.LineCount)
        {
            return null;
        }
        LineSpan held = parsed.Text.GetLine(line);
        SyntaxNode root = parsed.Root;
        SyntaxNode? node = root.FindToken(Math.Min(TextNavigation.IndentEnd(parsed.Text, held), Math.Max(0, root.FullSpan.End - 1))).Parent;
        while (node is not (null or MemberDeclarationSyntax))
        {
            node = node.Parent;
        }
        if (node is null or BaseTypeDeclarationSyntax or BaseNamespaceDeclarationSyntax)
        {
            return null;
        }
        // A setter's own.
        HashSet<string> names = new(StringComparer.Ordinal) { "value" };
        IEnumerable<SyntaxNode> code = node is GlobalStatementSyntax ? node.Parent!.ChildNodes().OfType<GlobalStatementSyntax>() : [node];
        foreach (SyntaxNode within in code)
        {
            foreach (SyntaxNode declares in within.DescendantNodes())
            {
                if (Declared(declares) is { } name)
                {
                    names.Add(name.ValueText);
                }
            }
        }
        foreach (ParameterSyntax parameter in node.Ancestors().OfType<TypeDeclarationSyntax>().Where(t => t is not RecordDeclarationSyntax).SelectMany(t => t.ParameterList?.Parameters ?? []))
        {
            names.Add(parameter.Identifier.ValueText);
        }
        return names;
    }

    /// <summary>Whether what an expression written on a line (from zero, the editor's) names there is what a frame stopped at
    /// <paramref name="stop"/> reads by it: written in the frame's own method, or in a lambda or local function of it that declares
    /// none of its names, or in no method (a field's line) of a type the frame's member is in and declares none of them. False
    /// in any other method, whose own of that name is another.</summary>
    public static bool Reads(ParsedText parsed, TextPosition stop, int line, string expression)
    {
        if (line < 0 || line >= parsed.Text.LineCount || At(parsed, stop.Line, stop.Column) is not { } method)
        {
            return false;
        }
        LineSpan held = parsed.Text.GetLine(line);
        int written = parsed.Text.GetText(held.Start, held.Length).IndexOf(expression, StringComparison.Ordinal);
        int at = written >= 0 ? held.Start + written : TextNavigation.IndentEnd(parsed.Text, held);
        SyntaxNode root = parsed.Root;
        int last = Math.Max(0, root.FullSpan.End - 1);
        HashSet<string> names = [.. SyntaxFactory.ParseExpression(expression).DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Where(n => n.Parent is not MemberAccessExpressionSyntax member || member.Expression == n).Select(n => n.Identifier.ValueText)];
        if (method.Start <= at && at <= method.End)
        {
            for (SyntaxNode? node = root.FindToken(Math.Min(at, last)).Parent; node is not null && (node.SpanStart > method.Start || node.Span.End < method.End); node = node.Parent)
            {
                if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax && node.DescendantNodes().Any(d => Declared(d) is { } own && names.Contains(own.ValueText)))
                {
                    return false;
                }
            }
            return true;
        }
        MemberDeclarationSyntax? around = root.FindToken(Math.Min(at, last)).Parent?.FirstAncestorOrSelf<MemberDeclarationSyntax>();
        return around is BaseFieldDeclarationSyntax or BaseTypeDeclarationSyntax && (around as BaseTypeDeclarationSyntax ?? around.Parent) is { } type
            && type.Span.Contains(method.Start) && NamesIn(parsed, stop.Line) is { } declared && !names.Overlaps(declared);
    }

    /// <summary>The name a node declares for the code round it; null for one that declares none.</summary>
    private static SyntaxToken? Declared(SyntaxNode node) => node switch
    {
        VariableDeclaratorSyntax variable => variable.Identifier,
        ParameterSyntax parameter => parameter.Identifier,
        SingleVariableDesignationSyntax designation => designation.Identifier,
        ForEachStatementSyntax loop => loop.Identifier,
        CatchDeclarationSyntax caught => caught.Identifier,
        FromClauseSyntax from => from.Identifier,
        LetClauseSyntax let => let.Identifier,
        JoinClauseSyntax join => join.Identifier,
        JoinIntoClauseSyntax into => into.Identifier,
        QueryContinuationSyntax continuation => continuation.Identifier,
        _ => null,
    };

    /// <summary>Where the expression begins that the query clause a line (from zero) begins with gives the compiler as a
    /// lambda's body, on that line: a breakpoint on the line stops there each time the clause runs, as one inside a lambda
    /// does; null where the line begins no such clause.</summary>
    public static int? QueryClauseOn(ParsedText parsed, int line)
    {
        if (line < 0 || line >= parsed.Text.LineCount)
        {
            return null;
        }
        LineSpan held = parsed.Text.GetLine(line);
        int code = TextNavigation.IndentEnd(parsed.Text, held);
        if (code >= held.End)
        {
            return null;
        }
        SyntaxToken first = parsed.Root.FindToken(code);
        ExpressionSyntax? body = first.SpanStart != code ? null : first.Parent switch
        {
            WhereClauseSyntax where => where.Condition,
            SelectClauseSyntax select => select.Expression,
            OrderByClauseSyntax order => order.Orderings.FirstOrDefault()?.Expression,
            LetClauseSyntax let => let.Expression,
            GroupClauseSyntax group => group.ByExpression,
            JoinClauseSyntax join => join.LeftExpression,
            FromClauseSyntax from => from.Expression,
            _ => null,
        };
        return body is not null && IsQueryLambda(body) && body.SpanStart < held.End ? body.SpanStart : null;
    }

    /// <summary>Whether an expression is one a query clause gives the compiler as a lambda's body: a where's condition, a
    /// select's, an ordering's, a let's, a group's element and key, a join's two keys, and the sequence of every from but the
    /// query's first, whose sequence, as a join's, the code around the query reads.</summary>
    private static bool IsQueryLambda(ExpressionSyntax expression) => expression.Parent switch
    {
        WhereClauseSyntax or SelectClauseSyntax or OrderingSyntax or LetClauseSyntax or GroupClauseSyntax => true,
        JoinClauseSyntax join => expression != join.InExpression,
        FromClauseSyntax { Parent: QueryBodySyntax } => true,
        _ => false,
    };

    /// <summary>From the first top-level statement beside one to the last: the file's Main.</summary>
    private static TextRange TopLevel(GlobalStatementSyntax global)
    {
        TextSpan span = global.Span;
        foreach (SyntaxNode beside in global.Parent?.ChildNodes() ?? [])
        {
            if (beside is GlobalStatementSyntax statement)
            {
                span = TextSpan.FromBounds(Math.Min(span.Start, statement.SpanStart), Math.Max(span.End, statement.Span.End));
            }
        }
        return Of(span);
    }

    private static TextRange Of(TextSpan span) => TextRange.FromBounds(span.Start, span.End);
}
