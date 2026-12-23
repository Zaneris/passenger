namespace Passenger.Core;

/// <summary>The switches of a program's runtime configuration (<see cref="RuntimeConfig.Switch"/>) that shut out what
/// Passenger puts into a program it runs, each named once. A project published with AOT (<c>PublishAot</c>) or trimmed gets
/// them turned off in its ordinary Debug build too.</summary>
[IdentifierHome]
public static class RuntimeSwitches
{
    /// <summary>Off, the runtime calls no startup hook (<see cref="RuntimeVariables.StartupHooks"/>).</summary>
    public const string StartupHooks = "System.StartupHookProvider.IsSupported";

    /// <summary>Off, .NET's libraries make no code as the program runs (Reflection.Emit throws).</summary>
    public const string DynamicCode = "System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported";
}
