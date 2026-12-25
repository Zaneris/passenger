using Microsoft.CodeAnalysis;

namespace Passenger.Roslyn.Extension;

/// <summary>Whether what is outside the solution's code calls a declaration, so that nothing in the code using it says
/// nothing of it: the program's entry point and its type, what takes the place of a library's member (an override, or the
/// member of a library's interface), what an attribute gives the runtime or a framework to call (<see cref="Given"/>), and
/// ASP.NET Core's controllers and hubs with their actions.</summary>
internal static class OutsideCalls
{
    /// <summary>The attributes, or what theirs derive from or implement, by which .NET or a framework calls a member.</summary>
    private static readonly HashSet<string> Given = new(StringComparer.Ordinal)
    {
        "System.Runtime.CompilerServices.ModuleInitializerAttribute",
        "System.Runtime.InteropServices.UnmanagedCallersOnlyAttribute",
        "System.Runtime.InteropServices.JavaScript.JSExportAttribute",
        "Microsoft.JSInterop.JSInvokableAttribute",
        "Microsoft.AspNetCore.Mvc.Routing.IActionHttpMethodProvider",
        "Microsoft.AspNetCore.Mvc.Routing.IRouteTemplateProvider",
    };

    /// <summary>The types ASP.NET Core finds by themselves, calling the public methods of those deriving from them.</summary>
    private static readonly HashSet<string> Found = new(StringComparer.Ordinal)
    {
        "Microsoft.AspNetCore.Mvc.ControllerBase", "Microsoft.AspNetCore.Mvc.RazorPages.PageModel", "Microsoft.AspNetCore.SignalR.Hub",
    };

    /// <summary>Whether something outside the solution's code calls a symbol its code declares.</summary>
    public static bool Reach(ISymbol symbol, Compilation compilation, CancellationToken cancel)
    {
        if (compilation.GetEntryPoint(cancel) is { } entry
            && (SymbolEqualityComparer.Default.Equals(entry, symbol) || SymbolEqualityComparer.Default.Equals(entry.ContainingType, symbol)))
        {
            return true;
        }
        if (symbol.GetAttributes().Any(a => a.AttributeClass is { } given && Kinds(given).Any(Given.Contains)))
        {
            return true;
        }
        return symbol switch
        {
            INamedTypeSymbol type => !type.IsAbstract && Bases(type).Any(Found.Contains),
            { ContainingType: { } type } => TakesALibrarysPlace(symbol, type)
                || symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary, IsStatic: false, DeclaredAccessibility: Accessibility.Public } && Bases(type).Any(Found.Contains),
            _ => false,
        };
    }

    /// <summary>Whether a member overrides a library's, or is what its type gives for a member of a library's interface.</summary>
    private static bool TakesALibrarysPlace(ISymbol member, INamedTypeSymbol type)
    {
        for (ISymbol? at = Overridden(member); at is not null; at = Overridden(at))
        {
            if (IsLibrarys(at))
            {
                return true;
            }
        }
        return member is IMethodSymbol or IPropertySymbol or IEventSymbol && type.TypeKind != TypeKind.Interface
            && type.AllInterfaces.Where(IsLibrarys).SelectMany(face => face.GetMembers())
                .Any(asked => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(asked), member));
    }

    private static ISymbol? Overridden(ISymbol member) => member switch
    {
        IMethodSymbol method => method.OverriddenMethod,
        IPropertySymbol property => property.OverriddenProperty,
        IEventSymbol raised => raised.OverriddenEvent,
        _ => null,
    };

    private static bool IsLibrarys(ISymbol symbol) => symbol.Locations.All(l => !l.IsInSource);

    private static IEnumerable<string> Bases(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? at = type.BaseType; at is not null; at = at.BaseType)
        {
            yield return at.OriginalDefinition.ToDisplayString().Split('<')[0];
        }
    }

    private static IEnumerable<string> Kinds(INamedTypeSymbol attribute) =>
        Bases(attribute).Prepend(attribute.ToDisplayString()).Concat(attribute.AllInterfaces.Select(i => i.ToDisplayString()));
}
