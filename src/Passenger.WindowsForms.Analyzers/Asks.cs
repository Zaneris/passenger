using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>The ways a program asks which system it runs on, and says that a member of its own is Windows' alone.</summary>
internal static class Asks
{
    private const string Windows = "windows", Versioning = "System.Runtime.Versioning";

    /// <summary>What .NET answers to a question of the system where that is macOS or Linux; null for anything else.</summary>
    public static object? Answer(IOperation operation)
    {
        // Environment.OSVersion.Platform says Unix on both.
        const int Unix = 4;
        return operation switch
        {
            IInvocationOperation { TargetMethod: var method } call when IsOf(method, "System", "OperatingSystem") =>
                method.Name is "IsWindows" or "IsWindowsVersionAtLeast" || method.Name is "IsOSPlatform" or "IsOSPlatformVersionAtLeast" && NamesWindows(call.Arguments.FirstOrDefault()?.Value) ? false : null,
            IInvocationOperation { TargetMethod: { Name: "IsOSPlatform" } method } call when IsOf(method, "System.Runtime.InteropServices", "RuntimeInformation") =>
                call.Arguments.FirstOrDefault()?.Value is IPropertyReferenceOperation { Property: { Name: "Windows", ContainingType.Name: "OSPlatform" } } ? false : null,
            IPropertyReferenceOperation { Property: { Name: "Platform" } platform } when IsOf(platform, "System", "OperatingSystem") => Unix,
            IInvocationOperation { TargetMethod: var guard } => IsGuard(guard) ? false : null,
            IPropertyReferenceOperation { Property: var guard } => IsGuard(guard) ? false : null,
            IFieldReferenceOperation { Field: var guard } => IsGuard(guard) ? false : null,
            _ => null,
        };
    }

    private static bool NamesWindows(IOperation? argument) => argument?.ConstantValue is { HasValue: true, Value: string name } && name.Equals(Windows, StringComparison.OrdinalIgnoreCase);

    private static bool IsOf(ISymbol member, string space, string type) => member.ContainingType is { } holder && holder.Name == type && holder.ContainingNamespace?.ToDisplayString() == space;

    /// <summary>Whether a program says of a member that it is true on Windows alone ([SupportedOSPlatformGuard("windows")]).</summary>
    private static bool IsGuard(ISymbol member) => Platforms(member, "SupportedOSPlatformGuardAttribute") is { Length: > 0 } named && named.All(IsWindows);

    /// <summary>Whether a program says of a member, or of a type it is in, that it runs on Windows alone. What the SDK says of the whole of an assembly
    /// built for Windows is not asked: it says so of every Windows Forms app.</summary>
    public static bool IsForWindows(ISymbol? member)
    {
        for (ISymbol? each = member; each is not null and not INamespaceSymbol; each = (each as IMethodSymbol)?.AssociatedSymbol ?? each.ContainingSymbol)
        {
            if (Platforms(each, "SupportedOSPlatformAttribute") is { Length: > 0 } named)
            {
                return named.All(IsWindows);
            }
        }
        return false;
    }

    /// <summary>Whether .NET says of a member of its own that it works on Windows alone: of the member, a type it is in or its whole assembly, the nearest one's word.</summary>
    public static bool IsMarked(ISymbol member)
    {
        for (ISymbol? each = member; each is not null; each = (each as IMethodSymbol)?.AssociatedSymbol ?? each.ContainingSymbol)
        {
            if (Platforms(each, "SupportedOSPlatformAttribute") is { Length: > 0 } named)
            {
                return named.All(IsWindows);
            }
        }
        return false;
    }

    private static bool IsWindows(string platform) => platform.StartsWith(Windows, StringComparison.OrdinalIgnoreCase);

    private static string[] Platforms(ISymbol member, string attribute) =>
        [.. member.GetAttributes().Where(each => each.AttributeClass?.Name == attribute && each.AttributeClass.ContainingNamespace.ToDisplayString() == Versioning)
            .Select(each => each.ConstructorArguments.FirstOrDefault().Value as string).OfType<string>()];
}
