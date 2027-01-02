using System.Collections.Immutable;
using System.Reflection.Metadata.Ecma335;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Languages.CSharp;

namespace Passenger.Debugger.ExpressionEvaluator.Compiler;

/// <summary>How an expression reaches what a Visual Basic frame's code names and its compiler keeps elsewhere: a variable a
/// lambda captured or a state machine carries (<c>$VB$Closure_0.$VB$Local_amount</c>, as <see cref="SpelledNames"/> spells
/// it), a Static local, and in a lambda, an async method or an iterator the code's own Me. The C# compiler an expression
/// goes to finds its own compiler's by itself, and none of these.</summary>
internal sealed class CapturedNames(ModuleMetadataReader module)
{
    private readonly Dictionary<string, string> reached = new(StringComparer.Ordinal);
    private string? me;
    private HashSet<string> members = [];

    /// <summary>The frame's own parameters and locals, which hide a member of their name.</summary>
    private HashSet<string> frames = [];
    private string? returned;
    private string own = "this";

    /// <summary>What a frame of <paramref name="method"/> with these locals keeps so, of the slots a state machine has in
    /// scope there; null for a frame whose names all stand as they are. Asked of Visual Basic's frames alone.</summary>
    public static CapturedNames? Of(ModuleMetadataReader module, PEMethodSymbol method, ImmutableArray<LocalSymbol> locals, ImmutableSortedSet<int> inScope,
        Func<NamedTypeSymbol, HashSet<string>> instanceMembers)
    {
        CapturedNames names = new(module) { frames = [.. method.Parameters.Select(parameter => parameter.Name), .. locals.Select(local => local.Name).OfType<string>()] };
        // A temporary of the compiler's own has no name to be reached by.
        foreach (LocalSymbol local in locals.Where(local => !string.IsNullOrEmpty(local.Name)))
        {
            if (local.Type is NamedTypeSymbol closure && IsMade(closure))
            {
                names.Add(local.Name, closure, null, instanceMembers);
            }
            else if (local.Name == method.Name)
            {
                // A function's own variable for what it returns, which hides the function from a call of it.
                names.returned = method.Name;
                names.own = method.IsStatic ? Named(method.ContainingType) : "this";
            }
        }
        if (!method.IsStatic && IsMade(method.ContainingType))
        {
            names.Add("this", method.ContainingType, inScope, instanceMembers);
        }
        foreach ((string name, string field, bool shared) in module.StaticLocalsIn(MetadataTokens.GetToken(method.Handle)))
        {
            names.reached.TryAdd(name, $"{(shared ? Named(method.ContainingType) : "this")}.{SpelledNames.Of(field)}");
        }
        return names.reached.Count > 0 || names.me is not null || names.returned is not null ? names : null;
    }

    /// <summary>An expression with each such name written as it is reached; as given where it holds none.</summary>
    public string Rewritten(string expression) => ExactFragment.Rewritten(expression, Reached, me) ?? expression;

    private string? Reached(SimpleNameSyntax name) => name.Identifier.ValueText is var written && written == returned && name.Parent is InvocationExpressionSyntax ? $"{own}.{written}"
        : reached.TryGetValue(written, out string? path) ? path
        : me is not null && members.Contains(written) && !frames.Contains(written) ? $"{me}.{name.WithoutTrivia().ToFullString()}" : null;

    private void Add(string path, NamedTypeSymbol type, ImmutableSortedSet<int>? inScope, Func<NamedTypeSymbol, HashSet<string>> instanceMembers)
    {
        foreach (FieldSymbol field in type.GetMembers().OfType<FieldSymbol>().Where(field => !field.IsStatic))
        {
            // A generic closure's field is its definition's, its type as constructed.
            MadeName made = field.OriginalDefinition is PEFieldSymbol defined ? MadeName.Of(module.FieldName(MetadataTokens.GetToken(defined.Handle))) : default;
            if (inScope is not null && made.Slot is { } slot && !inScope.Contains(slot))
            {
                continue;
            }
            string there = $"{path}.{field.Name}";
            switch (made.Kind)
            {
                case MadeKind.Variable:
                    reached.TryAdd(made.Variable!, there);
                    break;
                case MadeKind.This or MadeKind.Link when field.Type is NamedTypeSymbol closure && IsMade(closure):
                    Add(there, closure, null, instanceMembers);
                    break;
                case MadeKind.This when me is null && field.Type is NamedTypeSymbol written:
                    me = there;
                    members = instanceMembers(written);
                    break;
            }
        }
    }

    /// <summary>Whether a type is a closure or a state machine of the Visual Basic compiler's.</summary>
    private static bool IsMade(NamedTypeSymbol type) => MadeName.Of(type.Name).Kind is MadeKind.Closure or MadeKind.StateMachine;

    private static string Named(NamedTypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
}
