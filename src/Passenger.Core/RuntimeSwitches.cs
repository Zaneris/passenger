namespace Passenger.Core;

/// <summary>The switches of a program's runtime configuration (<see cref="RuntimeConfig.Switch"/>) that shut out what
/// Passenger puts into a program it runs, each named once. A project published with AOT (<c>PublishAot</c>) or trimmed gets
/// them turned off in its ordinary Debug build too.</summary>
[IdentifierHome]
public static class RuntimeSwitches
{
    /// <summary>Off, the runtime calls no startup hook (<see cref="RuntimeVariables.StartupHooks"/>).</summary>
    public const string StartupHooks = "System.StartupHookProvider.IsSupported";

    /// <summary>Off, no EventSource written in C# tells a profiler or a listener anything (the runtime's task events, its
    /// metrics, Passenger's own of an Avalonia app's frames); the runtime's own events go on.</summary>
    public const string EventSource = "System.Diagnostics.Tracing.EventSource.IsSupported";

    /// <summary>Off, .NET's libraries make no code as the program runs (Reflection.Emit throws).</summary>
    public const string DynamicCode = "System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported";
}
