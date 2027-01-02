/// <summary>Has an app that is its own program (the Passenger.WindowsForms package's) show its windows by this, where a test starts it with .NET's own hook for what runs
/// before a program (DOTNET_STARTUP_HOOKS): the package itself has no way in for a test.</summary>
internal static class StartupHook
{
    public static void Initialize() => AppContext.SetData("Passenger.Forms.Windows", typeof(StartupHook).Assembly.Location);
}
