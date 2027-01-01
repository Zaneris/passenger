using System;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Fixes;

/// <summary>Where in a program something told stands, by what the compiler makes of the code, alike in C# and Visual Basic.</summary>
internal static class Places
{
    /// <summary>What is told, as the compiler has it: the outermost operation written in the same place.</summary>
    public static IOperation? Asked(SemanticModel model, SyntaxNode at, CancellationToken cancel)
    {
        IOperation? asked = model.GetOperation(at, cancel);
        while (asked is IArgumentOperation or IConversionOperation { IsImplicit: true } or IExpressionStatementOperation && asked.ChildOperations.Count == 1)
        {
            asked = asked.ChildOperations.First();
        }
        return asked;
    }

    /// <summary>The statement something is asked in, where that is one of a block's; null in a function's own expression, and in an <c>if</c> or a function written on one line.</summary>
    public static IOperation? Statement(IOperation asked)
    {
        IOperation each = asked;
        while (each.Parent is not (null or IAnonymousFunctionOperation or IBlockOperation or ISwitchCaseOperation or IConditionalOperation))
        {
            each = each.Parent;
        }
        return each is { IsImplicit: false } and (IExpressionStatementOperation or IVariableDeclarationGroupOperation or IReturnOperation { Kind: OperationKind.Return } or IUsingOperation or ILoopOperation) && Holder(each) is null && !(each.Parent?.Parent is IAnonymousFunctionOperation function && each.Syntax.Parent == function.Syntax && IsOneLine(function.Syntax)) ? each : null;
    }

    /// <summary>The <c>if</c> that has a call as the one thing it does, with no block and nothing to do otherwise.</summary>
    public static IConditionalOperation? Only(IOperation asked)
    {
        IOperation each = asked;
        while (each.Parent is { } parent and not (IAnonymousFunctionOperation or IBlockOperation or IConditionalOperation))
        {
            each = parent;
        }
        return each is IExpressionStatementOperation && Holder(each) is { WhenFalse: null } holder && holder.WhenTrue is not IBlockOperation { Operations.Length: > 1 } ? holder : null;
    }

    /// <summary>The <c>if</c> a statement is in without a block of its own: in Visual Basic, one written on one line.</summary>
    private static IConditionalOperation? Holder(IOperation statement) => (statement.Parent is IBlockOperation block ? block.Parent : statement.Parent) is IConditionalOperation holder && statement.Syntax.Parent == holder.Syntax
        && (statement.Parent == holder || IsOneLine(holder.Syntax)) ? holder : null;

    private static bool IsOneLine(SyntaxNode written)
    {
        FileLinePositionSpan lines = written.GetLocation().GetLineSpan();
        return lines.StartLinePosition.Line == lines.EndLinePosition.Line;
    }

    /// <summary>What of a kind the code at a place is part of; null where it is part of none.</summary>
    public static T? Up<T>(SemanticModel model, SyntaxNode at, CancellationToken cancel) where T : class, IOperation
    {
        for (SyntaxNode? node = at; node is not null; node = node.Parent)
        {
            if (model.GetOperation(node, cancel) is { } asked)
            {
                for (IOperation? each = asked; each is not null; each = each.Parent)
                {
                    if (each is T found)
                    {
                        return found;
                    }
                }
                return null;
            }
        }
        return null;
    }

    /// <summary>The method something is in, a lambda's and a local function's being the one they are written in.</summary>
    public static IMethodSymbol? Method(SemanticModel model, SyntaxNode at, CancellationToken cancel)
    {
        ISymbol? holder = model.GetEnclosingSymbol(at.SpanStart, cancel);
        while (holder is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
        {
            holder = holder.ContainingSymbol;
        }
        return holder as IMethodSymbol;
    }

    /// <summary>Whether a statement is the first of several of a method's own, so that the method can be left before it.</summary>
    public static bool IsFirst(IOperation statement) => statement.Parent is IBlockOperation { Parent: null or IMethodBodyBaseOperation } body
        && body.Operations.Where(each => !each.IsImplicit).Take(2).ToArray() is { Length: 2 } two && two[0] == statement;

    /// <summary>Whether something is asked for its value, and is neither a statement by itself nor what a value is given to.</summary>
    public static bool IsRead(IOperation asked) => asked is not IAssignmentOperation && asked is not (IEventReferenceOperation or IMethodReferenceOperation)
        && asked.Parent is not (IExpressionStatementOperation or IIncrementOrDecrementOperation or IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out }) && (asked.Parent as IAssignmentOperation)?.Target != asked;

    /// <summary>The types of what a value's own code gives besides, which is read after it and has no value without it (<c>Get(out int place)</c>); null where that can't be told.</summary>
    public static ITypeSymbol[]? GivenBesides(SemanticModel model, SyntaxNode value) => model.AnalyzeDataFlow(value) is { Succeeded: true } flow
        ? [.. flow.WrittenInside.Where(each => !flow.DefinitelyAssignedOnEntry.Contains(each) && (flow.ReadOutside.Contains(each) || each is IParameterSymbol { RefKind: RefKind.Out })).Select(each => (each as ILocalSymbol)?.Type ?? (each as IParameterSymbol)?.Type).OfType<ITypeSymbol>()] : null;

    /// <summary>Whether a method can be left with nothing to give: it returns nothing, or a task of nothing. Not the one a program starts by, which would end it before it has
    /// begun, nor one that makes an object, which would be left half made.</summary>
    public static bool CanLeave(IMethodSymbol method) => method.MethodKind == MethodKind.Ordinary && !IsStart(method) && (method.ReturnsVoid || method is { IsAsync: true, ReturnType: INamedTypeSymbol { IsGenericType: false } })
        && method.Parameters.All(each => each.RefKind != RefKind.Out);

    private static bool IsStart(IMethodSymbol method) => method.IsStatic && (method.Name == WellKnownMemberNames.TopLevelStatementsEntryPointMethodName || method.Name.Equals(WellKnownMemberNames.EntryPointMethodName, StringComparison.OrdinalIgnoreCase));
}
