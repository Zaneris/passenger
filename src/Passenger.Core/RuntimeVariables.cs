namespace Passenger.Core;

/// <summary>The environment variables of .NET's runtime, its host and WPF that Passenger sets or reads in the programs it
/// starts, each named once. Framework-free, since it is linked into what Passenger puts inside another program, which
/// never loads Passenger's own assemblies.</summary>
[IdentifierHome]
public static class RuntimeVariables
{
    /// <summary>dotnetup's data folder, which holds the .NET it keeps for the person.</summary>
    public const string DotnetupData = "DOTNET_DOTNETUP_DATA_DIR";

    /// <summary>The runtime's list of startup hooks, each an assembly it calls before the program's Main; Passenger's own
    /// go first through StartupHooks.First.</summary>
    public const string StartupHooks = "DOTNET_STARTUP_HOOKS";

    /// <summary>"1" holds the runtime at its start, before the program's first instruction, until a diagnostic client
    /// (a debugger attaching, a profiler) lets it go; the variable stays in the program's environment for every program it
    /// starts, so HeldStart's let-go clears it there.</summary>
    public const string DefaultDiagnosticPortSuspend = "DOTNET_DefaultDiagnosticPortSuspend";

    /// <summary>A diagnostic port the runtime connects to as it starts: its address, then connect or listen, then
    /// suspend or nosuspend.</summary>
    public const string DiagnosticPorts = "DOTNET_DiagnosticPorts";

    /// <summary>"0" turns every diagnostic the runtime offers off: its debugger, its diagnostic port and its profiling.</summary>
    public const string EnableDiagnostics = "DOTNET_EnableDiagnostics";

    /// <summary>"0" turns the runtime's debugger off alone.</summary>
    public const string EnableDiagnosticsDebugger = "DOTNET_EnableDiagnostics_Debugger";

    /// <summary>"0" turns the runtime's diagnostic port off alone.</summary>
    public const string EnableDiagnosticsIpc = "DOTNET_EnableDiagnostics_IPC";

    /// <summary><see cref="ModifiableAssembliesDebug"/> lets a debugger change the program's unoptimized code as it runs (Hot
    /// Reload), read by the runtime as each module loads.</summary>
    public const string ModifiableAssemblies = "DOTNET_MODIFIABLE_ASSEMBLIES";

    /// <summary>The value of <see cref="ModifiableAssemblies"/> that opens a program's code to Hot Reload.</summary>
    public const string ModifiableAssembliesDebug = "debug";

    /// <summary>Whether a value of <see cref="ModifiableAssemblies"/> opens a program's code to Hot Reload, in any letter case
    /// as the runtime reads it; null for a program that sets none.</summary>
    public static bool HotReloadable(string? value) => string.Equals(value, ModifiableAssembliesDebug, StringComparison.OrdinalIgnoreCase);

    /// <summary>"1" lets the runtime load the profiler <see cref="Profiler"/> names as it starts.</summary>
    public const string EnableProfiling = "DOTNET_ENABLE_PROFILING";

    /// <summary>The class id of the profiler the runtime loads, from the library <see cref="ProfilerPath"/> names.</summary>
    public const string Profiler = "DOTNET_PROFILER";

    /// <summary>The library the runtime loads its profiler from.</summary>
    public const string ProfilerPath = "DOTNET_PROFILER_PATH";

    /// <summary>"1" lets the runtime load the profiler <see cref="ClrProfiler"/> names as it starts, the name every .NET reads
    /// (<see cref="EnableProfiling"/> only from .NET 11).</summary>
    public const string ClrEnableProfiling = "CORECLR_ENABLE_PROFILING";

    /// <summary>The class id of the profiler the runtime loads, from the library <see cref="ClrProfilerPath"/> names.</summary>
    public const string ClrProfiler = "CORECLR_PROFILER";

    /// <summary>The library the runtime loads its profiler from, by the name every .NET reads.</summary>
    public const string ClrProfilerPath = "CORECLR_PROFILER_PATH";

    /// <summary>"0" has the runtime collect garbage with the workstation collector, "1" with the server one.</summary>
    public const string GcServer = "DOTNET_gcServer";

    /// <summary>How the host rolls a program forward onto a later framework than it names (Major, LatestPatch), over its
    /// runtime configuration's rollForward.</summary>
    public const string RollForward = "DOTNET_ROLL_FORWARD";

    /// <summary>"1" lets the host roll a program forward onto a prerelease runtime when no release one will do.</summary>
    public const string RollForwardToPrerelease = "DOTNET_ROLL_FORWARD_TO_PRERELEASE";

    /// <summary>The stack each thread the runtime starts is given, in bytes written in hex, the thread pool's too.</summary>
    public const string ThreadStackSize = "DOTNET_Thread_DefaultStackSize";

    /// <summary>How hard the runtime's GC compacts a heap left fragmented, from 0 (its default) to 9.</summary>
    public const string ConserveMemory = "DOTNET_GCConserveMemory";

    /// <summary>The .NET command line a build's tools and the SDK's own programs run under, as the command line gives it to
    /// MSBuild.</summary>
    public const string HostPath = "DOTNET_HOST_PATH";

    /// <summary>The folder of the .NET installation a program's apphost takes its runtime from, before the system's own.</summary>
    public const string Root = "DOTNET_ROOT";

    /// <summary><see cref="Root"/> for an apphost of one processor ("arm64", a runtime identifier's), which an apphost from
    /// .NET 6 on reads before <see cref="Root"/>.</summary>
    public static string RootFor(string processor) => $"{Root}_{processor.ToUpperInvariant()}";

    /// <summary>What a 32-bit apphost before .NET 6 reads on 64-bit Windows in <see cref="Root"/>'s place.</summary>
    public const string RootX86 = "DOTNET_ROOT(x86)";

    /// <summary>"1" lets .NET's console write a program's colours (Console.ForegroundColor, the console logger's) into a
    /// pipe, as it does into a terminal: a console of Passenger's reads them.</summary>
    public const string AnsiColorRedirection = "DOTNET_SYSTEM_CONSOLE_ALLOW_ANSI_COLOR_REDIRECTION";

    /// <summary>"1" has WPF record where in its XAML each object was made (VisualDiagnostics.GetXamlSourceInfo) and
    /// raise BindingDiagnostics.BindingFailed, and .NET MAUI record its XAML's places too (Microsoft.Maui.VisualDiagnostics);
    /// read as either first loads XAML, so it stays in the environment.</summary>
    public const string XamlDiagnosticsSourceInfo = "ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO";

    /// <summary>"1" lets WPF tell of each element joining or leaving its tree (VisualDiagnostics.EnableVisualTreeChanged) with no
    /// debugger attached and Windows not in its developer mode.</summary>
    public const string XamlDiagnosticsTreeChanges = "ENABLE_XAML_DIAGNOSTICS_VISUAL_TREE_NOTIFICATIONS";
}
