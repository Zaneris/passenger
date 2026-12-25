using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>A program built for x64 on a machine of Arm64's that runs one by emulation, Windows' own or Apple's Rosetta: by
/// its apphost, or the x64 dotnet where it has none, on the x64 .NET installation, which .NET keeps apart from the machine's
/// own, found where an x64 apphost finds it. The Arm64 .NET cannot load its assembly.</summary>
public static class X64Programs
{
    /// <summary>The x64 processor's name, as PlatformTarget, a runtime identifier and .NET's own folders write it.</summary>
    public const string X64 = "x64";

    /// <summary>Whether the machine an SDK of a runtime identifier runs on (win-arm64, osx-arm64) runs x64 programs too.</summary>
    public static bool RunUnder(string sdk) =>
        sdk.EndsWith("-arm64", StringComparison.OrdinalIgnoreCase) && (sdk.StartsWith("win", StringComparison.OrdinalIgnoreCase) || sdk.StartsWith("osx", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a project's evaluation builds a program that runs emulated as an x64 one: its PlatformTarget x64,
    /// under such an SDK.</summary>
    public static bool Builds(IReadOnlyDictionary<string, string> properties) =>
        string.Equals(properties.GetValueOrDefault(MSBuildNames.PlatformTarget), X64, StringComparison.OrdinalIgnoreCase)
        && properties.GetValueOrDefault(MSBuildNames.NETCoreSdkRuntimeIdentifier) is { } sdk && RunUnder(sdk);

    /// <summary>The x64 .NET installation this machine's x64 apphost takes its runtime from, by a program's own variables
    /// (<paramref name="given"/>, its configuration's) over the IDE's.</summary>
    public static string Root(IReadOnlyDictionary<string, string> given)
    {
        string? registered = OperatingSystem.IsWindows() ? X86Programs.Registered(X64) : FirstLine("/etc/dotnet/install_location_x64");
        string installation = OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet") : "/usr/local/share/dotnet";
        return Root(given, Environment.GetEnvironmentVariable, registered, installation);
    }

    /// <summary>The x64 .NET installation an x64 apphost takes its runtime from: the folder DOTNET_ROOT_X64 names, the
    /// program's own (<paramref name="given"/>) over the IDE's (<paramref name="inherited"/>), then the program's own
    /// DOTNET_ROOT; else the one <paramref name="registered"/> for x64, else x64 in the machine's own <paramref name="installation"/>.</summary>
    public static string Root(IReadOnlyDictionary<string, string> given, Func<string, string?> inherited, string? registered, string installation) =>
        X86Programs.Named([RuntimeVariables.RootFor(X64)], given, inherited) ?? (registered is { Length: > 0 } ? registered : Path.Combine(installation, X64));

    private static string? FirstLine(string file)
    {
        try
        {
            return File.ReadLines(file).FirstOrDefault()?.Trim();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>The .NET installation of another processor than the machine's own a program runs on by emulation, and that
/// processor.</summary>
public sealed record EmulatedDotnet(string Root, Architecture Processor);
