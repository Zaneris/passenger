using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Fixes;

/// <summary>A statement taken apart so that it can run on Windows only and what follows it still compiles: the variables it declares or sets that are used
/// after it, and what it gives back.</summary>
internal sealed class Parted
{
    private readonly SyntaxNode statement;
    private readonly (string Name, SyntaxNode Value)? start;
    private readonly Dictionary<SyntaxNode, string> written = [];
    private readonly List<ISymbol> set = [];
    private readonly ITypeSymbol? given;
    private readonly bool takesNull;

    /// <summary>The variables declared in the statement that are used after it.</summary>
    public List<ILocalSymbol> Outer { get; } = [];

    private Parted(SemanticModel model, IOperation operation, (string, SyntaxNode)? start)
    {
        (statement, this.start) = (operation.Syntax, start);
        given = (operation as IReturnOperation)?.ReturnedValue?.Type;
        takesNull = model.GetNullableContext(statement.SpanStart).AnnotationsEnabled();
    }

    /// <summary>A statement's parts; null for one that can't be taken apart.</summary>
    public static Parted? Of(SemanticModel model, IOperation statement)
    {
        IVariableDeclaratorOperation? declared = null;
        if (statement is IVariableDeclarationGroupOperation group && ((declared = Single(group)) is null || declared.Symbol.IsConst || declared.Symbol.RefKind != RefKind.None
            || declared.GetVariableInitializer()?.Value is null or IArrayCreationOperation { IsImplicit: true }))
        {
            return null;
        }
        if (statement is IReturnOperation { ReturnedValue: null } || model.AnalyzeDataFlow(statement.Syntax) is not { Succeeded: true } flow)
        {
            return null;
        }
        Parted parted = new(model, statement, declared is null ? null : (declared.Symbol.Name, declared.GetVariableInitializer()!.Value.Syntax));
        foreach (ISymbol each in flow.VariablesDeclared.Where(each => flow.ReadOutside.Contains(each) || flow.WrittenOutside.Contains(each) || each.Equals(declared?.Symbol, SymbolEqualityComparer.Default)))
        {
            if (each is not ILocalSymbol local || !(each.Equals(declared?.Symbol, SymbolEqualityComparer.Default) || parted.IsWritten(model, local)))
            {
                return null;
            }
            parted.Outer.Add(local);
        }
        parted.set.AddRange(flow.AlwaysAssigned.Where(each => !flow.VariablesDeclared.Contains(each) && !flow.DefinitelyAssignedOnEntry.Contains(each)
            && (flow.ReadOutside.Contains(each) || each is IParameterSymbol { RefKind: RefKind.Out })));
        return parted;
    }

    private static IVariableDeclaratorOperation? Single(IVariableDeclarationGroupOperation group) => group.Declarations is { Length: 1 } declarations && declarations[0].Declarators is { Length: 1 } declarators ? declarators[0] : null;

    /// <summary>Whether a variable is declared where it is handed over (<c>out int place</c>), which its name alone can stand for.</summary>
    private bool IsWritten(SemanticModel model, ILocalSymbol local)
    {
        if (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax().Parent is { } declaration && model.GetOperation(declaration) is IDeclarationExpressionOperation { Expression: ILocalReferenceOperation })
        {
            written.Add(declaration, local.Name);
            return true;
        }
        return false;
    }

    /// <summary>What goes before the question: each variable used later, with the value it keeps elsewhere where that isn't set there.</summary>
    public IEnumerable<SyntaxNode> Before(SyntaxGenerator made, bool isSet) =>
        Outer.Select(each => made.LocalDeclarationStatement(Type(each.Type), each.Name, isSet ? made.DefaultExpression(each.Type) : null)).Concat(isSet ? Values(made, set) : []);

    /// <summary>The statement itself, as it runs on Windows.</summary>
    public SyntaxNode Inside(SyntaxGenerator made)
    {
        SyntaxNode Named(SyntaxNode node) => node.ReplaceNodes(written.Keys.Where(node.Contains), (declaration, _) => made.IdentifierName(written[declaration]).WithTriviaFrom(declaration));
        return start is ({ } name, { } value) ? made.ExpressionStatement(made.AssignmentStatement(made.IdentifierName(name), Named(value).WithoutTrivia())) : Named(statement).WithoutTrivia();
    }

    /// <summary>What there is to do elsewhere at least: what is used later has a value there, and the method gives one back.</summary>
    public IEnumerable<SyntaxNode> Elsewhere(SyntaxGenerator made) => Values(made, Outer.Concat(set)).Concat(given is null ? [] : [made.ReturnStatement(made.DefaultExpression(given))]);

    private static IEnumerable<SyntaxNode> Values(SyntaxGenerator made, IEnumerable<ISymbol> variables) => variables.Select(each =>
        made.ExpressionStatement(made.AssignmentStatement(made.IdentifierName(each.Name), made.DefaultExpression(each is ILocalSymbol local ? local.Type : ((IParameterSymbol)each).Type))));

    private ITypeSymbol Type(ITypeSymbol type) => takesNull && type.IsReferenceType ? type.WithNullableAnnotation(NullableAnnotation.Annotated) : type;
}
