namespace Passenger.Debugger;

/// <summary>The runtime of the program debugged, told by what it was reached through: .NET's, by dbgshim or a device's relay,
/// or .NET Framework's, which the metahost Windows carries names by its version (<see cref="FrameworkDebugging"/>). Whatever
/// the two do otherwise is a member here, asked where it matters: never a module's name, nor the framework a project
/// names.</summary>
internal sealed record DebuggedRuntime
{
    /// <summary>.NET's own runtime.</summary>
    public static DebuggedRuntime Dotnet { get; } = new();

    /// <summary>.NET Framework's, of the version the metahost gives (v4.0.30319).</summary>
    public static DebuggedRuntime NetFramework(string version) => new() { FrameworkVersion = version };

    /// <summary>The version of .NET Framework's runtime; null for .NET's.</summary>
    public string? FrameworkVersion { get; private init; }

    private bool IsFramework => FrameworkVersion is not null;

    /// <summary>The module that defines the primitives, tasks and cultures.</summary>
    public string CoreLibrary => IsFramework ? "mscorlib.dll" : "System.Private.CoreLib.dll";

    /// <summary>Whether what the process is told only once it has announced itself (exceptions outside the user's code) is told
    /// then: a process its debugging interface started itself refuses it before.</summary>
    public bool TellsAtItsStart => IsFramework;
}
