using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>What of .NET itself works on Windows alone, by .NET's own marks ([SupportedOSPlatform("windows")]) less what Passenger answers elsewhere
/// (<see cref="Areas"/>), at each place that asks it and is reached off Windows. .NET's own check says none of it in a Windows Forms app, as the whole app
/// is made for Windows. So are WebBrowser's and WebView2's members that nobody answers elsewhere, and those whose pages are other ones there. A library of somebody else's is not told of: the SDK marks each one made for Windows Forms.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp, LanguageNames.VisualBasic)]
public sealed class WindowsMembers : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.Member, Rules.OwnPage];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            ConcurrentDictionary<ISymbol, string> known = new(SymbolEqualityComparer.Default);
            Reached.Tell(start, [OperationKind.Invocation, OperationKind.PropertyReference, OperationKind.ObjectCreation, OperationKind.MethodReference, OperationKind.EventReference], asked =>
                Member(asked) is { DeclaringSyntaxReferences.IsEmpty: true } member && known.GetOrAdd(member.OriginalDefinition, Said) is { Length: > 0 } said
                    ? Diagnostic.Create(Areas.IsOwnPage(said, member.ContainingAssembly?.Name ?? string.Empty) ? Rules.OwnPage : Rules.Member, asked.Syntax.GetLocation(), said) : null);
        });
    }

    /// <summary>The member asked, a property's being the half of it that is used, as one may be told or set elsewhere and the other not.</summary>
    private static ISymbol? Member(IOperation asked) => asked switch
    {
        IInvocationOperation { TargetMethod: var method } => method,
        IObjectCreationOperation { Constructor: var made } => made,
        IMethodReferenceOperation { Method: var method } => method,
        IEventReferenceOperation { Event: var raised } => raised,
        IPropertyReferenceOperation { Property: var property } => (asked.Parent is ISimpleAssignmentOperation set && set.Target == asked ? property.SetMethod : property.GetMethod) ?? (ISymbol)property,
        _ => null,
    };

    /// <summary>The name a member is told by where it works on Windows alone; nothing for any other.</summary>
    private static string Said(ISymbol member)
    {
        ISymbol named = (member as IMethodSymbol)?.AssociatedSymbol ?? member;
        string type = named.ContainingType is { } holder ? holder.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat.WithGenericsOptions(SymbolDisplayGenericsOptions.None)) : string.Empty;
        bool isMade = named is IMethodSymbol { MethodKind: MethodKind.Constructor };
        (string own, string assembly) = ($"{named.ContainingType?.Name}.{named.Name}", named.ContainingAssembly?.Name ?? string.Empty);
        if (Areas.IsLackingInWebView2(own, assembly) || Areas.IsOwnPage(own, assembly) || Areas.IsLackingInWebBrowser(own, assembly, member is IMethodSymbol { MethodKind: MethodKind.PropertySet }))
        {
            return own;
        }
        return Asks.IsMarked(member) && Areas.IsLacking(isMade ? type : $"{type}.{named.Name}", assembly) ? isMade ? named.ContainingType!.Name : own : string.Empty;
    }
}
