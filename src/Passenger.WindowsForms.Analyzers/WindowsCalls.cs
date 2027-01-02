using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Passenger.Win32;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>The functions an app calls by hand (DllImport, LibraryImport) that aren't there off Windows, at each call reached there.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp, LanguageNames.VisualBasic)]
public sealed class WindowsCalls : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.Unanswered, Rules.Library];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            ConcurrentDictionary<IMethodSymbol, Diagnosed> known = new(SymbolEqualityComparer.Default);
            Reached.Tell(start, [OperationKind.Invocation, OperationKind.MethodReference], asked =>
            {
                IMethodSymbol called = asked is IInvocationOperation call ? call.TargetMethod : ((IMethodReferenceOperation)asked).Method;
                return called.IsStatic && Import(called) is { } import && known.GetOrAdd(called.OriginalDefinition, _ => Of(called, import)) is { Rule: { } rule } what && !Asks.IsForWindows(called)
                    ? Diagnostic.Create(rule, asked.Syntax.GetLocation(), what.Said) : null;
            });
        });
    }

    /// <summary>What is said of a function, nothing where it is there.</summary>
    private sealed class Diagnosed(DiagnosticDescriptor? rule, object[] said)
    {
        public DiagnosticDescriptor? Rule { get; } = rule;

        public object[] Said { get; } = said;
    }

    /// <summary>The library and the function a method stands for; null for a method with code of its own.</summary>
    private static (string Library, string Name, CharSet Letters, bool IsExact)? Import(IMethodSymbol method)
    {
        if (method.GetDllImportData() is { ModuleName: { } module } data)
        {
            return (module, data.EntryPointName ?? method.Name, data.CharacterSet, data.ExactSpelling);
        }
        if (method.PartialImplementationPart is null && !method.IsPartialDefinition)
        {
            return null;
        }
        // The function of a [LibraryImport] is named as it is: its code is written by .NET beside it.
        AttributeData? marked = method.GetAttributes().FirstOrDefault(each => each.AttributeClass is { Name: "LibraryImportAttribute" });
        return marked?.ConstructorArguments.FirstOrDefault().Value is string library
            ? (library, marked.NamedArguments.FirstOrDefault(each => each.Key == "EntryPoint").Value.Value as string ?? method.Name, CharSet.Unicode, true) : null;
    }

    private static Diagnosed Of(IMethodSymbol method, (string Library, string Name, CharSet Letters, bool IsExact) import)
    {
        // One by a number alone ("#61") is known by nobody.
        string name = import.Name.StartsWith("#", System.StringComparison.Ordinal) ? method.Name : import.Name;
        if (WindowsLibraries.IsWindows(import.Library))
        {
            return Answers.Has(import.Library, import.Name, import.Letters, import.IsExact) ? new Diagnosed(null, [])
                : new Diagnosed(Rules.Unanswered, [name, import.Library]);
        }
        // Elsewhere .NET looks for a library by its name alone, so only one that says it is Windows' is told.
        return method.Locations.Any(each => each.IsInSource) && import.Library.EndsWith(".dll", System.StringComparison.OrdinalIgnoreCase) ? new Diagnosed(Rules.Library, [name, import.Library]) : new Diagnosed(null, []);
    }
}
