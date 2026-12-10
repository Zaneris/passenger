using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Xaml.Dialects;

/// <summary>The names a MAUI expression declares itself where a place of its code stands, as MAUI's source generator reads
/// its syntax: a lambda's, anonymous method's or local function's parameters and the local function, a variable or
/// pattern's designation an earlier argument, element, operand, condition, clause or statement declares, and a foreach's,
/// catch's, join's or query's own names.</summary>
internal static class MauiExpressionNames
{
    /// <summary>Whether a name is one the code declares where a place of it stands.</summary>
    public static bool Declares(SyntaxNode root, int at, string name)
    {
        if (root.FullSpan.Length == 0)
        {
            return false;
        }
        int place = Math.Max(0, Math.Min(at, root.FullSpan.End - 1));
        SyntaxNode? node = root.FindToken(place).Parent;
        SyntaxNode? previous = null;
        while (node is not null)
        {
            if (DeclaredBy(node, previous, place, name))
            {
                return true;
            }
            // A continuation's body sees no range variable from before its 'into': on to the query around them.
            if (node is QueryContinuationSyntax continuation && previous == continuation.Body)
            {
                SyntaxNode query = continuation;
                while (query.Parent is QueryBodySyntax or QueryContinuationSyntax)
                {
                    query = query.Parent;
                }
                if (query.Parent is QueryExpressionSyntax outer)
                {
                    (previous, node) = (outer, outer.Parent);
                    continue;
                }
            }
            (previous, node) = (node, node.Parent);
        }
        return false;
    }

    /// <summary>Whether a node around a place declares a name there, the place reached from <paramref name="previous"/>.</summary>
    private static bool DeclaredBy(SyntaxNode node, SyntaxNode? previous, int place, string name) => node switch
    {
        SimpleLambdaExpressionSyntax lambda => lambda.Parameter.Identifier.ValueText == name || InBody(lambda.ExpressionBody, place, name),
        ParenthesizedLambdaExpressionSyntax lambda => Named(lambda.ParameterList, name) || InBody(lambda.ExpressionBody, place, name),
        AnonymousMethodExpressionSyntax method => method.ParameterList is { } parameters && Named(parameters, name),
        LocalFunctionStatementSyntax function => function.Identifier.ValueText == name || Named(function.ParameterList, name) || InBody(function.ExpressionBody, place, name),
        BaseArgumentListSyntax arguments => Earlier(arguments.Arguments, place, name),
        TupleExpressionSyntax tuple => Earlier(tuple.Arguments, place, name),
        InitializerExpressionSyntax initializer => Earlier(initializer.Expressions, place, name),
        ExpressionStatementSyntax statement => Shallow(statement.Expression, name, place),
        ForEachStatementSyntax loop => loop.Identifier.ValueText == name && loop.Statement.Span.Contains(place),
        ForEachVariableStatementSyntax loop => loop.Statement.Span.Contains(place) && Shallow(loop.Variable, name, place),
        ForStatementSyntax loop => ForDeclares(loop, name, place),
        UsingStatementSyntax statement => statement.Statement.Span.Contains(place)
            && ((statement.Declaration is { } declaration && Shallow(declaration, name, place)) || (statement.Expression is { } used && Shallow(used, name, place))),
        CatchClauseSyntax clause => clause.Declaration?.Identifier.ValueText == name && clause.Block.Span.Contains(place),
        IfStatementSyntax statement => statement.Statement.Span.Contains(place) && Shallow(statement.Condition, name, place),
        WhileStatementSyntax statement => statement.Statement.Span.Contains(place) && Shallow(statement.Condition, name, place),
        SwitchExpressionArmSyntax arm => Shallow(arm.Pattern, name, place)
            || (arm.WhenClause is { } when && arm.Expression.Span.Contains(place) && Shallow(when, name, place)),
        SwitchSectionSyntax section => section.Labels.OfType<CasePatternSwitchLabelSyntax>().Any(l => Shallow(l.Pattern, name, place))
            || section.Statements.TakeWhile(s => s.SpanStart < place).Any(s => StatementDeclares(s, name, place)),
        BinaryExpressionSyntax binary => binary.Right.Span.Contains(place) && Shallow(binary.Left, name, place),
        ConditionalExpressionSyntax conditional => conditional.WhenTrue.Span.Contains(place) && Shallow(conditional.Condition, name, place),
        JoinClauseSyntax join => join.Identifier.ValueText == name && join.RightExpression.Span.Contains(place),
        QueryBodySyntax body => body.Clauses.TakeWhile(c => c != previous && c.SpanStart < place).Any(c => ClauseDeclares(c, name, place)),
        QueryExpressionSyntax query => previous == query.Body
            && (query.FromClause.Identifier.ValueText == name || Shallow(query.FromClause.Expression, name, place)),
        QueryContinuationSyntax continuation => previous == continuation.Body && continuation.Identifier.ValueText == name,
        BlockSyntax block => block.Statements.Any(s => (s is LocalFunctionStatementSyntax function && function.Identifier.ValueText == name)
            || (s.SpanStart < place && StatementDeclares(s, name, place))),
        _ => false,
    };

    private static bool Named(BaseParameterListSyntax parameters, string name) => parameters.Parameters.Any(p => p.Identifier.ValueText == name);

    /// <summary>Whether an expression body holding the place declares the name before it.</summary>
    private static bool InBody(SyntaxNode? body, int place, string name) => body is not null && body.Span.Contains(place) && Shallow(body, name, place);

    /// <summary>Whether a part before the one holding the place declares the name.</summary>
    private static bool Earlier(IEnumerable<SyntaxNode> parts, int place, string name) =>
        parts.TakeWhile(p => p.SpanStart < place).Any(p => !p.Span.Contains(place) && Shallow(p, name, place));

    /// <summary>Whether a query clause before the place declares the name.</summary>
    private static bool ClauseDeclares(QueryClauseSyntax clause, string name, int place) => clause switch
    {
        FromClauseSyntax from => from.Identifier.ValueText == name || Shallow(from.Expression, name, place),
        LetClauseSyntax let => let.Identifier.ValueText == name || Shallow(let.Expression, name, place),
        JoinClauseSyntax join => (join.Into is { } into ? into.Identifier.ValueText == name : join.Identifier.ValueText == name)
            || Shallow(join.InExpression, name, place) || Shallow(join.LeftExpression, name, place) || Shallow(join.RightExpression, name, place),
        WhereClauseSyntax where => Shallow(where.Condition, name, place),
        _ => false,
    };

    /// <summary>Whether a for loop's header declares the name before the place.</summary>
    private static bool ForDeclares(ForStatementSyntax loop, string name, int place) =>
        (loop.Declaration is { } declaration && Shallow(declaration, name, place))
        || (loop.Condition is { } condition && condition.SpanStart < place && Shallow(condition, name, place))
        || loop.Initializers.Concat(loop.Incrementors).Any(e => e.SpanStart < place && Shallow(e, name, place));

    /// <summary>Whether a statement before the place declares the name, but one whose names stay in its own scope.</summary>
    private static bool StatementDeclares(StatementSyntax statement, string name, int place) =>
        statement is not (BlockSyntax or LocalFunctionStatementSyntax or ForStatementSyntax or ForEachStatementSyntax or ForEachVariableStatementSyntax
            or UsingStatementSyntax or WhileStatementSyntax or DoStatementSyntax or LockStatementSyntax or FixedStatementSyntax or CheckedStatementSyntax
            or UnsafeStatementSyntax)
        && Shallow(statement, name, place, statement);

    /// <summary>Whether a node declares the name as a variable or designation before the place, not inside a nested scope
    /// (a block, statement, clause, arm, lambda or query) below it.</summary>
    private static bool Shallow(SyntaxNode node, string name, int place, SyntaxNode? root = null)
    {
        SyntaxNode top = root ?? node;
        return node.DescendantNodesAndSelf(n => n == top || n is not (BlockSyntax or StatementSyntax or ElseClauseSyntax or CatchClauseSyntax
                or SwitchSectionSyntax or SwitchExpressionArmSyntax or LambdaExpressionSyntax or AnonymousMethodExpressionSyntax or QueryExpressionSyntax))
            .Any(d => d switch
            {
                VariableDeclaratorSyntax declarator => declarator.SpanStart < place && declarator.Identifier.ValueText == name,
                SingleVariableDesignationSyntax designation => designation.SpanStart < place && designation.Identifier.ValueText == name,
                _ => false,
            });
    }
}
