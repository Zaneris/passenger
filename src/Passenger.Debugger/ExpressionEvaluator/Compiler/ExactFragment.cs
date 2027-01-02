using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Languages.CSharp;

namespace Passenger.Debugger.ExpressionEvaluator.Compiler;

/// <summary>An expression on a value of a generic type, written again to read the value at its exact type. The compiler reads
/// such an expression inside the type's definition, where a member typed by a type parameter offers only what the parameter
/// promises, so Held.Length on a Box&lt;int[]&gt; finds no Length on T; through a cast to the construction, Held is an int[].
/// The compiler can't be given the construction itself: its scope holds a type's arguments as type parameters alone.</summary>
internal static class ExactFragment
{
    /// <summary><paramref name="expression"/> with <c>this</c> and each member of the value it names by itself reached through
    /// <paramref name="exactType"/>, which any scope can name; null where it names none or doesn't parse. A name the expression
    /// declares itself (a lambda's parameter, a pattern's variable) stays that, and a name in a type's place, a pattern, after
    /// a dot or naming an argument or an initialized member is no member of the value.</summary>
    public static string? Of(string expression, string exactType, IReadOnlySet<string> instanceMembers, IReadOnlySet<string> staticMembers)
    {
        if (CodeBrackets.Expression(expression) is not { ContainsDiagnostics: false })
        {
            return null;
        }
        string value = $"(({exactType})(object)this)";
        return Rewritten(expression, name => instanceMembers.Contains(name.Identifier.ValueText) ? $"{value}.{name.WithoutTrivia().ToFullString()}"
            : staticMembers.Contains(name.Identifier.ValueText) ? $"{exactType}.{name.WithoutTrivia().ToFullString()}" : null, value);
    }

    /// <summary><paramref name="expression"/> with each name it reads by itself written as <paramref name="reached"/> gives it,
    /// a name it gives null for left, and each <c>this</c> as <paramref name="own"/>, left where that is null; null where
    /// nothing is written anew. What is no such name is told as <see cref="Of"/> tells it.</summary>
    public static string? Rewritten(string expression, Func<SimpleNameSyntax, string?> reached, string? own)
    {
        if (CodeBrackets.Expression(expression) is not { } fragment)
        {
            return null;
        }
        HashSet<string> declared = [.. fragment.DescendantNodes().Select(Declared).OfType<string>()];
        System.Text.StringBuilder written = new();
        int at = 0;
        foreach (SyntaxNode node in fragment.DescendantNodesAndSelf())
        {
            string? through = node is ThisExpressionSyntax ? own
                : node is SimpleNameSyntax name && !declared.Contains(name.Identifier.ValueText) && ReadsByItself(name) ? reached(name) : null;
            if (through is not null && node.SpanStart >= at)
            {
                written.Append(expression, at, node.SpanStart - at).Append(through);
                at = node.Span.End;
            }
        }
        return at == 0 ? null : written.Append(expression, at, expression.Length - at).ToString();
    }

    private static bool ReadsByItself(SimpleNameSyntax name) => name.FirstAncestorOrSelf<PatternSyntax>() is null && name.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == name,
        MemberBindingExpressionSyntax or NameColonSyntax or NameEqualsSyntax => false,
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } member => member.Right == name,
        _ => !SyntaxFacts.IsInNamespaceOrTypeContext(name),
    };

    private static string? Declared(SyntaxNode node) => node switch
    {
        ParameterSyntax parameter => parameter.Identifier.ValueText,
        SingleVariableDesignationSyntax variable => variable.Identifier.ValueText,
        VariableDeclaratorSyntax local => local.Identifier.ValueText,
        FromClauseSyntax from => from.Identifier.ValueText,
        LetClauseSyntax let => let.Identifier.ValueText,
        JoinClauseSyntax join => join.Identifier.ValueText,
        JoinIntoClauseSyntax into => into.Identifier.ValueText,
        QueryContinuationSyntax continuation => continuation.Identifier.ValueText,
        _ => null,
    };
}
