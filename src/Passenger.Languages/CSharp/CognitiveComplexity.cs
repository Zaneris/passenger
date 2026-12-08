using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Languages.CSharp;

/// <summary>A function's score and the source lines that contribute to it. Offsets and lines are for the parsed snapshot.</summary>
public sealed record FunctionComplexity(string Name, int Offset, int RowOffset, int Score, IReadOnlyList<ComplexityLine> Lines);

/// <summary>The sum of the increments on a zero-based line.</summary>
public readonly record struct ComplexityLine(int Line, int Points);

/// <summary>A parse's functions' complexity with the tree and text they were read from, which the next parse's are read
/// beside (<see cref="CognitiveComplexity.Of(ParsedText, FileComplexity?, CancellationToken)"/>).</summary>
public sealed class FileComplexity
{
    private readonly FunctionComplexity[] functions;

    internal FileComplexity(SyntaxNode root, TextSnapshot text, FunctionComplexity[] functions, FunctionPlace[] places, int scored)
    {
        Root = root;
        Text = text;
        this.functions = functions;
        Places = places;
        Scored = scored;
    }

    /// <summary>Each function, in the order they stand in the file.</summary>
    public IReadOnlyList<FunctionComplexity> Functions => functions;

    /// <summary>How many of the functions this read scored itself, the rest taken from the read before it: what a pause in
    /// typing costs, counted.</summary>
    public int Scored { get; }

    internal SyntaxNode Root { get; }

    internal TextSnapshot Text { get; }

    /// <summary>Where each of <see cref="Functions"/> is, in step with them and so in the order their nodes start.</summary>
    internal FunctionPlace[] Places { get; }
}

/// <summary>A function's node's full span and the line its row is: what finds it under a subtree and moves it with one.</summary>
internal readonly record struct FunctionPlace(int Start, int End, int Row);

/// <summary>Each C# function's cognitive complexity read from a parse, by the Cognitive Complexity white paper's rules: a
/// break in the flow (a branch, a loop, a catch, a jump, recursion) adds one, more for each level it nests in, and each run
/// of one logical operator adds one. Read beside the parse before, a member the incremental parse took whole from that tree
/// keeps the functions it had there, moved, as does one parsed anew whose text the change never reached (the parser takes
/// no async method from the tree before), so a pause in typing scores the member typed in, never the file.</summary>
public static class CognitiveComplexity
{
    public static IReadOnlyList<FunctionComplexity> Of(ParsedText parsed, CancellationToken cancel = default) => Of(parsed, null, cancel).Functions;

    /// <summary>A parse's functions, those under a node taken whole from <paramref name="before"/>'s tree (the functions
    /// of an earlier parse of the file, or null) taken from it and moved to where the node is now.</summary>
    public static FileComplexity Of(ParsedText parsed, FileComplexity? before, CancellationToken cancel = default)
    {
        TextSnapshot text = parsed.Text;
        SyntaxNode root = parsed.Root;
        if (root is not CompilationUnitSyntax unit)
        {
            return new FileComplexity(root, text, [], [], 0);
        }

        List<FunctionComplexity> functions = new(before?.Functions.Count ?? 0);
        List<FunctionPlace> places = new(functions.Capacity);
        int scored = 0;
        // Where the text is as the read before had it: before one offset, and from another on, moved by the change's length.
        (int alike, int alikeAtEnd) = before is null ? (0, 0) : before.Text.AlikeWith(text);
        int unchangedFrom = text.Length - alikeAtEnd;
        int moved = before is null ? 0 : text.Length - before.Text.Length;
        GlobalStatementSyntax[] globals = [.. unit.Members.OfType<GlobalStatementSyntax>()];
        if (globals.Length > 0)
        {
            SyntaxToken start = globals[0].GetFirstToken();
            // No node's, so under none: it starts before every node and ends after them.
            Add("Top-level code", start, start, Score(text, globals, default, cancel), -1, int.MaxValue);
        }
        Stack<(SyntaxNode Node, SyntaxNode? Old)> pending = new();
        pending.Push((unit, before?.Root));
        while (pending.TryPop(out (SyntaxNode Node, SyntaxNode? Old) next))
        {
            cancel.ThrowIfCancellationRequested();
            (SyntaxNode node, SyntaxNode? old) = next;
            if (old is not null && before is not null && (node.IsIncrementallyIdenticalTo(old) || Unchanged(node, old)))
            {
                Take(before, old.FullSpan, node.FullSpan.Start);
            }
            else if (node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
            {
                Function(node);
                Pair(node, old, pending);
            }
            else
            {
                foreach (SyntaxNode each in node.DescendantNodesAndSelf())
                {
                    cancel.ThrowIfCancellationRequested();
                    Function(each);
                }
            }
        }
        return new FileComplexity(root, text, [.. functions], [.. places], scored);

        void Function(SyntaxNode node)
        {
            (SyntaxToken name, SyntaxNode? body, string? caption) = node switch
            {
                MethodDeclarationSyntax method => (method.Identifier, Body(method), null),
                ConstructorDeclarationSyntax constructor => (constructor.Identifier, Body(constructor), null),
                DestructorDeclarationSyntax destructor => (destructor.Identifier, Body(destructor), $"~{destructor.Identifier.ValueText}"),
                OperatorDeclarationSyntax op => (op.OperatorToken, Body(op), $"operator {op.OperatorToken.Text}"),
                ConversionOperatorDeclarationSyntax conversion => (conversion.OperatorKeyword, Body(conversion), $"{conversion.ImplicitOrExplicitKeyword.Text} operator {conversion.Type}"),
                LocalFunctionStatementSyntax local => (local.Identifier, (SyntaxNode?)local.Body ?? local.ExpressionBody, null),
                AccessorDeclarationSyntax accessor => (accessor.Keyword, (SyntaxNode?)accessor.Body ?? accessor.ExpressionBody, null),
                PropertyDeclarationSyntax { ExpressionBody: { } expression } property => (property.Identifier, expression, null),
                IndexerDeclarationSyntax { ExpressionBody: { } expression } indexer => (indexer.ThisKeyword, expression, "this[]"),
                LambdaExpressionSyntax lambda => (lambda.ArrowToken, lambda.Body, "lambda"),
                AnonymousMethodExpressionSyntax anonymous => (anonymous.DelegateKeyword, anonymous.Block, "delegate"),
                TypeDeclarationSyntax { ParameterList: { } } type => (type.Identifier,
                    type.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault(), $"{type.Identifier.ValueText} constructor"),
                _ => default,
            };
            if (name.RawKind == 0 || name.IsMissing)
            {
                return;
            }
            List<SyntaxNode> parts = [];
            if (node is ConstructorDeclarationSyntax { Initializer: { } initializer })
            {
                parts.Add(initializer);
            }
            if (body is not null)
            {
                parts.Add(body);
            }
            (string? Name, int Arity) recursion = node switch
            {
                MethodDeclarationSyntax method => (name.ValueText, method.ParameterList.Parameters.Count),
                LocalFunctionStatementSyntax local => (name.ValueText, local.ParameterList.Parameters.Count),
                _ => default,
            };
            Add(caption ?? name.ValueText, name, node.GetFirstToken(), Score(text, parts, recursion, cancel), node.FullSpan.Start, node.FullSpan.End);
        }

        static SyntaxNode? Body(BaseMethodDeclarationSyntax method) => (SyntaxNode?)method.Body ?? method.ExpressionBody;

        // A node of the same kind over the same text as the one in its place before: wholly before the change, or after it.
        bool Unchanged(SyntaxNode node, SyntaxNode old) => node.RawKind == old.RawKind && node.FullSpan.Length == old.FullSpan.Length
            && ((node.FullSpan.End <= alike && old.FullSpan.Start == node.FullSpan.Start)
                || (node.FullSpan.Start >= unchangedFrom && old.FullSpan.Start == node.FullSpan.Start - moved));

        void Add(string name, SyntaxToken anchor, SyntaxToken start, IReadOnlyList<ComplexityLine> lines, int from, int to)
        {
            int line = text.GetLineFromOffset(start.SpanStart);
            int rowOffset = TextNavigation.IndentEnd(text, text.GetLine(line));
            functions.Add(new FunctionComplexity(name, anchor.SpanStart, rowOffset, lines.Sum(l => l.Points), lines));
            places.Add(new FunctionPlace(from, to, line));
            scored++;
        }

        // The functions of a subtree of the tree before, moved to where it is now: those whose nodes lie in its span.
        void Take(FileComplexity from, TextSpan span, int start)
        {
            FunctionPlace[] were = from.Places;
            int at = Sorted.FirstAtOrAfter(were.AsSpan(), static place => place.Start, span.Start);
            if (at == were.Length || were[at].Start >= span.End)
            {
                return;
            }
            int shift = start - span.Start;
            int first = from.Text.GetLineFromOffset(span.Start);
            int rows = text.GetLineFromOffset(start) - first;
            for (; at < were.Length && were[at].Start < span.End; at++)
            {
                FunctionPlace place = were[at];
                // A function the subtree is inside starts where it does and ends after it.
                if (place.End > span.End)
                {
                    continue;
                }
                FunctionComplexity function = from.Functions[at];
                // A row begun before the subtree is indented by what stands before it, read again; one begun inside moves with it.
                int rowOffset = place.Row == first ? TextNavigation.IndentEnd(text, text.GetLine(place.Row + rows)) : function.RowOffset + shift;
                functions.Add(shift == 0 && rows == 0 && rowOffset == function.RowOffset ? function : function with
                {
                    Offset = function.Offset + shift,
                    RowOffset = rowOffset,
                    Lines = rows == 0 || function.Lines.Count == 0 ? function.Lines : [.. function.Lines.Select(line => line with { Line = line.Line + rows })],
                });
                places.Add(new FunctionPlace(place.Start + shift, place.End + shift, place.Row + rows));
            }
        }
    }

    /// <summary>A namespace's or type's child nodes put to be read next, in order, each beside the node in its place in
    /// the tree before: those the same from the front and from the back, and the rest in turn where as many stand between.</summary>
    private static void Pair(SyntaxNode node, SyntaxNode? old, Stack<(SyntaxNode Node, SyntaxNode? Old)> pending)
    {
        SyntaxNode[] now = [.. node.ChildNodes()];
        SyntaxNode[] was = old is null ? [] : [.. old.ChildNodes()];
        int front = 0;
        while (front < now.Length && front < was.Length && now[front].IsIncrementallyIdenticalTo(was[front]))
        {
            front++;
        }
        int back = 0;
        while (back < now.Length - front && back < was.Length - front && now[^(back + 1)].IsIncrementallyIdenticalTo(was[^(back + 1)]))
        {
            back++;
        }
        bool inTurn = now.Length == was.Length;
        for (int i = now.Length - 1; i >= 0; i--)
        {
            pending.Push((now[i], i >= now.Length - back ? was[i - now.Length + was.Length] : i < front || inTurn ? was[i] : null));
        }
    }

    private static IReadOnlyList<ComplexityLine> Score(TextSnapshot text, IReadOnlyList<SyntaxNode> parts, (string? Name, int Arity) recursion,
        CancellationToken cancel)
    {
        if (parts.Count == 0)
        {
            return [];
        }
        Dictionary<int, int> increments = [];
        Stack<(SyntaxNode Node, int Depth)> pending = new();
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            pending.Push((parts[i], 0));
        }

        bool recursive = false;
        while (pending.TryPop(out (SyntaxNode Node, int Depth) next))
        {
            cancel.ThrowIfCancellationRequested();
            (SyntaxNode node, int depth) = next;
            SyntaxToken branching = node switch
            {
                IfStatementSyntax statement when statement.Parent is not ElseClauseSyntax => statement.IfKeyword,
                SwitchStatementSyntax statement => statement.SwitchKeyword,
                SwitchExpressionSyntax expression => expression.SwitchKeyword,
                ConditionalExpressionSyntax expression => expression.QuestionToken,
                ForStatementSyntax statement => statement.ForKeyword,
                CommonForEachStatementSyntax statement => statement.ForEachKeyword,
                WhileStatementSyntax statement => statement.WhileKeyword,
                DoStatementSyntax statement => statement.DoKeyword,
                CatchClauseSyntax clause => clause.CatchKeyword,
                _ => default,
            };
            if (branching.RawKind != 0)
            {
                Count(branching, depth + 1);
                depth++;
            }
            else if (node is ElseClauseSyntax otherwise)
            {
                Count(otherwise.ElseKeyword, 1);
            }
            else if (node is GotoStatementSyntax jump)
            {
                Count(jump.GotoKeyword, depth + 1);
            }
            else if (Logical(node) is { } logical && !PreviousOperator(node, logical.Left).IsKind(logical.Op.Kind()))
            {
                Count(logical.Op, 1);
            }
            else if (!recursive && recursion.Name is not null && node is InvocationExpressionSyntax call
                && call.ArgumentList.Arguments.Count == recursion.Arity && CalledName(call) is { } called
                && string.Equals(called.Identifier.ValueText, recursion.Name, StringComparison.Ordinal))
            {
                Count(called.Identifier, 1);
                recursive = true;
            }

            // A static local function cannot capture the containing function's context.
            if (node is LocalFunctionStatementSyntax local && local.Modifiers.Any(SyntaxKind.StaticKeyword))
            {
                continue;
            }
            if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
            {
                depth++;
            }
            foreach (SyntaxNodeOrToken child in node.ChildNodesAndTokens().Reverse())
            {
                if (child.AsNode() is { } syntax)
                {
                    pending.Push((syntax, depth));
                }
            }
        }
        return [.. increments.OrderBy(entry => entry.Key).Select(entry => new ComplexityLine(entry.Key, entry.Value))];

        void Count(SyntaxToken token, int points)
        {
            if (!token.IsMissing)
            {
                int line = text.GetLineFromOffset(token.SpanStart);
                increments[line] = increments.GetValueOrDefault(line) + points;
            }
        }
    }

    private static SimpleNameSyntax? CalledName(InvocationExpressionSyntax call) => call.Expression switch
    {
        SimpleNameSyntax name => name,
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } member => member.Name,
        _ => null,
    };

    private static (SyntaxNode Left, SyntaxToken Op, SyntaxNode Right)? Logical(SyntaxNode node) => node switch
    {
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression) =>
            (binary.Left, binary.OperatorToken, binary.Right),
        BinaryPatternSyntax pattern => (pattern.Left, pattern.OperatorToken, pattern.Right),
        _ => null,
    };

    /// <summary>Finds the preceding operator in source order within the same logical expression or pattern.</summary>
    private static SyntaxToken PreviousOperator(SyntaxNode node, SyntaxNode left)
    {
        SyntaxToken preceding = default;
        while (Logical(Unwrap(left)) is { } logical)
        {
            preceding = logical.Op;
            left = logical.Right;
        }
        if (preceding.RawKind != 0)
        {
            return preceding;
        }
        for (SyntaxNode? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ParenthesizedExpressionSyntax or ParenthesizedPatternSyntax)
            {
                node = parent;
                continue;
            }
            if (Logical(parent) is not { } outer)
            {
                break;
            }
            if (outer.Right == node)
            {
                return outer.Op;
            }
            node = parent;
        }
        return default;
    }

    private static SyntaxNode Unwrap(SyntaxNode node)
    {
        while (true)
        {
            switch (node)
            {
                case ParenthesizedExpressionSyntax expression:
                    node = expression.Expression;
                    break;
                case ParenthesizedPatternSyntax pattern:
                    node = pattern.Pattern;
                    break;
                default:
                    return node;
            }
        }
    }
}
