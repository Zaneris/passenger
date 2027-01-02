using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Passenger.Unity.Analyzers;

/// <summary>ASP.NET calls a page's and an application's methods by their names alone (Page_Load, Application_Start), private ones too, as
/// Unity does a script's messages: the server's finding of an unused private member (IDE0051), whose fix deletes it, is suppressed on
/// them. One that takes what an event gives is never found unused, one that takes nothing is.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AspNetMethods : DiagnosticSuppressor
{
    private static readonly SuppressionDescriptor Called = new("PSW0001", "IDE0051", "ASP.NET calls a page's and an application's methods by their names");

    /// <summary>Those of a page, a user control or a master page, in any letter case, as .NET Framework's TemplateControl lists them.</summary>
    private static readonly HashSet<string> OfPages = new(StringComparer.OrdinalIgnoreCase)
    {
        "OnTransactionAbort", "OnTransactionCommit", "Page_AbortTransaction", "Page_CommitTransaction", "Page_DataBind", "Page_Error", "Page_Init", "Page_InitComplete", "Page_Load",
        "Page_LoadComplete", "Page_PreInit", "Page_PreLoad", "Page_PreRender", "Page_PreRenderComplete", "Page_SaveStateComplete", "Page_Unload",
    };

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } = [Called];

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (Diagnostic diagnostic in context.ReportedDiagnostics)
        {
            if (diagnostic.Location.SourceTree is { } tree
                && tree.GetRoot(context.CancellationToken).FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { } method
                && context.GetSemanticModel(tree).GetDeclaredSymbol(method, context.CancellationToken) is IMethodSymbol symbol && IsCalled(symbol))
            {
                context.ReportSuppression(Suppression.Create(Called, diagnostic));
            }
        }
    }

    /// <summary>Whether ASP.NET calls a method by its name: a page's event, or an application's or a session's in Global.asax's class.</summary>
    private static bool IsCalled(IMethodSymbol method)
    {
        for (INamedTypeSymbol? type = method.ContainingType; type is not null; type = type.BaseType)
        {
            switch (type.ToDisplayString())
            {
                case "System.Web.UI.TemplateControl":
                    return OfPages.Contains(method.Name);
                case "System.Web.HttpApplication":
                    return method.Name.StartsWith("Application_", StringComparison.OrdinalIgnoreCase) || method.Name.StartsWith("Session_", StringComparison.OrdinalIgnoreCase);
            }
        }
        return false;
    }
}
