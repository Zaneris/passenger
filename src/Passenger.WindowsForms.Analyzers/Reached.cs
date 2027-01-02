using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>Tells of the operations of some kinds that are reached off Windows. Only the flow of a method that has one to tell of is followed.</summary>
internal static class Reached
{
    /// <param name="told">What there is to tell of an operation where it is reached; null for nothing.</param>
    public static void Tell(CompilationStartAnalysisContext start, ImmutableArray<OperationKind> kinds, Func<IOperation, Diagnostic?> told) => start.RegisterOperationBlockStartAction(block =>
    {
        if (Asks.IsForWindows(block.OwningSymbol))
        {
            return;
        }
        Dictionary<SyntaxNode, Diagnostic>? found = null;
        object held = new();
        block.RegisterOperationAction(asked =>
        {
            if (told(asked.Operation) is { } diagnostic)
            {
                lock (held)
                {
                    (found ??= [])[asked.Operation.Syntax] = diagnostic;
                }
            }
        }, kinds);
        block.RegisterOperationBlockEndAction(end =>
        {
            if (found is null)
            {
                return;
            }
            HashSet<SyntaxNode> reached = [];
            foreach (IOperation body in end.OperationBlocks)
            {
                OffWindows.Follow(end.GetControlFlowGraph(body), each =>
                {
                    if (found.ContainsKey(each.Syntax))
                    {
                        reached.Add(each.Syntax);
                    }
                });
            }
            foreach (SyntaxNode at in reached.OrderBy(each => each.SpanStart))
            {
                end.ReportDiagnostic(found[at]);
            }
        });
    });
}
