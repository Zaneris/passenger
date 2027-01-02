using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Languages.CSharp;

namespace Passenger.Debugger;

/// <summary>Whether an expression evaluated at a stop may change a local of the program's, by its syntax alone: a breakpoint's is asked at each
/// hit, and read once. What a method it calls writes, only the call tells (<see cref="ManagedDebugger.PlacesGiven"/>).</summary>
internal sealed class ExpressionWrites
{
    /// <summary>The most expressions remembered, past any a person's breakpoints and watches hold.</summary>
    private const int Most = 1_000;

    private readonly Dictionary<string, bool> _known = [];

    /// <summary>Whether it has an assignment in it, a step up or down, a ref, an out or an address taken. One nested too deeply to read is evaluated
    /// by nothing.</summary>
    public bool May(string expression)
    {
        if (!_known.TryGetValue(expression, out bool may))
        {
            if (_known.Count >= Most)
            {
                _known.Clear();
            }
            _known[expression] = may = CodeBrackets.Expression(expression)?.DescendantNodesAndSelf().Any(node => node switch
            {
                // What an object made, or a record's copy, is given is no local's; an array's or a list's element may be an assignment itself.
                AssignmentExpressionSyntax { Parent.RawKind: (int)SyntaxKind.ObjectInitializerExpression or (int)SyntaxKind.WithInitializerExpression } => false,
                AssignmentExpressionSyntax or RefExpressionSyntax => true,
                ArgumentSyntax argument => argument.RefKindKeyword.Kind() is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword,
                _ => node.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression or SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression or SyntaxKind.AddressOfExpression,
            }) == true;
        }
        return may;
    }
}
