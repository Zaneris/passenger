using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0018: .NET's ResolveLinkTarget (File's, Directory's or a FileSystemInfo's) asked for a link's final target,
/// its returnFinalTarget not the constant false, called or named as a method group, anywhere but inside FileLinks, whose
/// End follows a link's chain. Looked at wherever FileLinks can be reached.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LinkChains() : HomeOnlyRule(Rules.LinkChain, "Passenger.Core.FileLinks", OperationKind.Invocation, OperationKind.MethodReference)
{
    protected override Func<IOperation, object[]?>? Finder(Compilation compilation)
    {
        INamedTypeSymbol?[] owners = [.. new[] { "System.IO.File", "System.IO.Directory", "System.IO.FileSystemInfo" }.Select(compilation.GetTypeByMetadataName)];
        if (owners.Any(o => o is null))
        {
            return null;
        }
        return operation =>
        {
            IMethodSymbol? method = operation switch
            {
                IInvocationOperation call => call.TargetMethod,
                IMethodReferenceOperation named => named.Method,
                _ => null,
            };
            if (method is not { Name: "ResolveLinkTarget" } || !owners.Any(o => Symbols.Same(method.ContainingType, o)))
            {
                return null;
            }
            bool oneLink = operation is IInvocationOperation invoked
                && invoked.Arguments.Any(a => a.Parameter?.Name == "returnFinalTarget" && a.Value.ConstantValue is { HasValue: true, Value: false });
            return oneLink ? null : [$"{method.ContainingType.Name}.ResolveLinkTarget"];
        };
    }
}
