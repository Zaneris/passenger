using Passenger.WindowsForms;

/// <summary>What .NET runs before a program that names this assembly for it (STARTUP_HOOKS, in its runtimeconfig.json): the build of a test project does, as it is a test host's Main
/// that runs, and none of the app's.</summary>
internal static class StartupHook
{
    public static void Initialize() => App.StartUnseen();
}
