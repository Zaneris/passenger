using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>The objects an app makes that are Windows components (COM: Excel, a media player, an ActiveX control on a form), each where it is made
/// and that is reached off Windows. A designer's code is read too, as it is where a form's controls are made.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp, LanguageNames.VisualBasic)]
public sealed class WindowsComponents : DiagnosticAnalyzer
{
    /// <summary>The classes that are made off Windows as well: the table of interfaces, the dialogs for files and what completes a box's text.</summary>
    internal static readonly ImmutableArray<Guid> Made =
    [
        new("00000323-0000-0000-C000-000000000046"), new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"), new("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B"), new("00BB2763-6A77-11D0-A535-00C04FD7D062"),
    ];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.Component];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterCompilationStartAction(start =>
        {
            INamedTypeSymbol? control = start.Compilation.GetTypeByMetadataName("System.Windows.Forms.AxHost");
            // One whose types are put in the app's own assembly, as a COMReference's are, has no kind of its own.
            Reached.Tell(start, [OperationKind.ObjectCreation, OperationKind.None], made => made.Type is INamedTypeSymbol type && Name(type, control) is { } name ? Diagnostic.Create(Rules.Component, made.Syntax.GetLocation(), name) : null);
        });
    }

    /// <summary>The component a type stands for; null for one that is .NET's, or that is made elsewhere too.</summary>
    private static string? Name(INamedTypeSymbol type, INamedTypeSymbol? control)
    {
        for (INamedTypeSymbol? each = control is null ? null : type.BaseType; each is not null; each = each.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(each, control))
            {
                return type.Name;
            }
        }
        // Code makes the interface of a component, which names the class.
        INamedTypeSymbol made = type.TypeKind == TypeKind.Interface && Attribute(type, "CoClassAttribute")?.Value is INamedTypeSymbol named ? named : type;
        return made is { IsComImport: true, TypeKind: TypeKind.Class } && !(Attribute(made, "GuidAttribute")?.Value is string id && Guid.TryParse(id, out Guid parsed) && Made.Contains(parsed)) ? type.Name : null;
    }

    private static TypedConstant? Attribute(INamedTypeSymbol type, string name) =>
        type.GetAttributes().FirstOrDefault(each => each.AttributeClass?.Name == name)?.ConstructorArguments is { Length: > 0 } given ? given[0] : null;
}
