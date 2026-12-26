using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>What of a method's code is reached where the system is not Windows: its flow followed with every question of the system
/// (<see cref="Asks"/>) answered as it is answered there, so a place behind such a question, an early return or a variable that holds
/// the answer is not among them.</summary>
internal sealed class OffWindows
{
    private readonly HashSet<ISymbol> written = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ISymbol> followed = new(SymbolEqualityComparer.Default);
    private readonly Action<IOperation> reached;

    private OffWindows(Action<IOperation> reached) => this.reached = reached;

    /// <summary>Tells each operation of a method's flow that is reached off Windows, those of its lambdas and local functions among them where
    /// they are made or named in a place that is.</summary>
    public static void Follow(ControlFlowGraph flow, Action<IOperation> reached) => new OffWindows(reached).Within(flow, ImmutableDictionary<object, object>.Empty);

    private void Within(ControlFlowGraph flow, ImmutableDictionary<object, object> known)
    {
        Written(flow);
        ImmutableDictionary<object, object>?[] entries = new ImmutableDictionary<object, object>?[flow.Blocks.Length];
        Queue<int> left = new();
        Enter(0, known);
        while (left.Count > 0)
        {
            BasicBlock block = flow.Blocks[left.Dequeue()];
            ImmutableDictionary<object, object> now = entries[block.Ordinal]!;
            foreach (IOperation operation in block.Operations)
            {
                now = After(operation, now);
            }
            // What handles a throw may be entered from anywhere in what it is around, so nothing learnt there holds in it. A lambda's own regions end at its root.
            for (ControlFlowRegion region = block.EnclosingRegion; region != flow.Root; region = region.EnclosingRegion!)
            {
                if (region.Kind == ControlFlowRegionKind.Try)
                {
                    foreach (ControlFlowRegion handler in region.EnclosingRegion!.NestedRegions.Where(each => each != region))
                    {
                        Enter(handler.FirstBlockOrdinal, known);
                    }
                }
                else if (region.Kind == ControlFlowRegionKind.Filter)
                {
                    Enter(region.EnclosingRegion!.NestedRegions.First(each => each.Kind == ControlFlowRegionKind.Catch).FirstBlockOrdinal, known);
                }
            }
            bool? condition = block.ConditionKind == ControlFlowConditionKind.None || block.BranchValue is null ? null : Value(block.BranchValue, now) as bool?;
            bool jumpsWhen = block.ConditionKind == ControlFlowConditionKind.WhenTrue;
            if (block.ConditionKind != ControlFlowConditionKind.None && condition != !jumpsWhen)
            {
                Leave(block.ConditionalSuccessor, now);
            }
            if (block.ConditionKind == ControlFlowConditionKind.None || condition != jumpsWhen)
            {
                Leave(block.FallThroughSuccessor, now);
            }
        }
        foreach (BasicBlock block in flow.Blocks.Where(each => entries[each.Ordinal] is not null))
        {
            ImmutableDictionary<object, object> now = entries[block.Ordinal]!;
            foreach (IOperation operation in block.Operations.Concat(block.BranchValue is { } last ? [last] : Enumerable.Empty<IOperation>()))
            {
                foreach (IOperation each in operation.DescendantsAndSelf())
                {
                    Tell(flow, each, now);
                }
                now = After(operation, now);
            }
        }

        void Leave(ControlFlowBranch? branch, ImmutableDictionary<object, object> with)
        {
            if (branch?.Destination is { } to)
            {
                Enter(to.Ordinal, with);
            }
        }

        void Enter(int ordinal, ImmutableDictionary<object, object> with)
        {
            ImmutableDictionary<object, object>? had = entries[ordinal];
            ImmutableDictionary<object, object> both = had is null ? with : had.RemoveRange(had.Where(each => !with.TryGetValue(each.Key, out object? other) || !other.Equals(each.Value)).Select(each => each.Key));
            if (had is null || both.Count != had.Count)
            {
                entries[ordinal] = both;
                left.Enqueue(ordinal);
            }
        }
    }

    private void Tell(ControlFlowGraph flow, IOperation operation, ImmutableDictionary<object, object> known)
    {
        reached(operation);
        if (operation is IFlowAnonymousFunctionOperation made)
        {
            Within(flow.GetAnonymousFunctionControlFlowGraph(made), known.RemoveRange(known.Keys.Where(each => each is not ISymbol)));
        }
        IMethodSymbol? named = operation switch { IInvocationOperation call => call.TargetMethod, IMethodReferenceOperation reference => reference.Method, _ => null };
        if (named is { MethodKind: MethodKind.LocalFunction } local && Home(flow, local.OriginalDefinition) is { } home && followed.Add(local.OriginalDefinition))
        {
            Within(home.GetLocalFunctionControlFlowGraph(local.OriginalDefinition), ImmutableDictionary<object, object>.Empty);
        }
    }

    /// <summary>The flow a local function is written in: this one, or one this is inside of.</summary>
    private static ControlFlowGraph? Home(ControlFlowGraph? flow, IMethodSymbol local)
    {
        while (flow is not null && !flow.LocalFunctions.Contains(local))
        {
            flow = flow.Parent;
        }
        return flow;
    }

    /// <summary>The variables a flow writes more than once, or lets another write, of which nothing is known.</summary>
    private void Written(ControlFlowGraph flow)
    {
        HashSet<ISymbol> once = new(SymbolEqualityComparer.Default);
        foreach (IOperation operation in flow.Blocks.SelectMany(block => block.Operations.Concat(block.BranchValue is { } last ? [last] : Enumerable.Empty<IOperation>())).SelectMany(each => each.DescendantsAndSelf()))
        {
            if (operation is ILocalReferenceOperation { Local: var local } read && (IsWrite(read) is not { } plainly || !plainly && !once.Add(local)))
            {
                written.Add(local);
            }
        }

        // Null for a write by another hand (ref, out, ++, +=), false for one by a plain assignment, true for none.
        static bool? IsWrite(ILocalReferenceOperation read) => read.Parent switch
        {
            ISimpleAssignmentOperation set when set.Target == read => set.IsRef ? null : false,
            ICompoundAssignmentOperation or IIncrementOrDecrementOperation or IDeconstructionAssignmentOperation or ITupleOperation or IAddressOfOperation => null,
            IArgumentOperation { Parameter.RefKind: not RefKind.None } => null,
            _ => true,
        };
    }

    private ImmutableDictionary<object, object> After(IOperation operation, ImmutableDictionary<object, object> known)
    {
        (object? key, IOperation? value) = operation switch
        {
            IFlowCaptureOperation capture => (capture.Id, capture.Value),
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation { Target: ILocalReferenceOperation { Local: var local } } set } => (written.Contains(local) ? null : local, set.Value),
            ISimpleAssignmentOperation { Target: ILocalReferenceOperation { Local: var local } } set => (written.Contains(local) ? null : (object)local, set.Value),
            _ => (null, null),
        };
        return key is null ? known : Value(value!, known) is { } learnt ? known.SetItem(key, learnt) : known.Remove(key);
    }

    /// <summary>What an expression comes to off Windows, a bool or a whole number; null where that isn't known.</summary>
    private static object? Value(IOperation operation, ImmutableDictionary<object, object> known)
    {
        if (operation.ConstantValue is { HasValue: true, Value: bool or int })
        {
            return operation.ConstantValue.Value;
        }
        switch (operation)
        {
            case ILocalReferenceOperation read:
                return known.TryGetValue(read.Local, out object? kept) ? kept : null;
            case IFlowCaptureReferenceOperation read:
                return known.TryGetValue(read.Id, out object? held) ? held : null;
            case IParenthesizedOperation around:
                return Value(around.Operand, known);
            case IConversionOperation { OperatorMethod: null } conversion:
                return Value(conversion.Operand, known);
            case IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null } not:
                return Value(not.Operand, known) is bool one ? !one : null;
            case IBinaryOperation { OperatorMethod: null } pair:
                return Both(pair.OperatorKind, Value(pair.LeftOperand, known), Value(pair.RightOperand, known));
            case IIsPatternOperation asked:
                return Matches(asked.Pattern, Value(asked.Value, known));
            default:
                return Asks.Answer(operation);
        }
    }

    private static object? Both(BinaryOperatorKind kind, object? left, object? right) => kind switch
    {
        BinaryOperatorKind.And or BinaryOperatorKind.ConditionalAnd => left is false || right is false ? false : left is true && right is true ? true : null,
        BinaryOperatorKind.Or or BinaryOperatorKind.ConditionalOr => left is true || right is true ? true : left is false && right is false ? false : null,
        BinaryOperatorKind.Equals => left is null || right is null ? null : left.Equals(right),
        BinaryOperatorKind.NotEquals => left is null || right is null ? null : !left.Equals(right),
        _ => null,
    };

    private static object? Matches(IPatternOperation pattern, object? value) => value is null ? null : pattern switch
    {
        IConstantPatternOperation constant => Value(constant.Value, ImmutableDictionary<object, object>.Empty) is { } wanted ? wanted.Equals(value) : null,
        INegatedPatternOperation not => Matches(not.Pattern, value) is bool one ? !one : null,
        IBinaryPatternOperation pair => Both(pair.OperatorKind, Matches(pair.LeftPattern, value), Matches(pair.RightPattern, value)),
        _ => null,
    };
}
