using Passenger.App.LiveTree;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>Where a desktop app runs that a Passenger nobody sees launches (<see cref="LaunchPlan.Unseen"/>), so no window
/// of it reaches the person's screen: an Avalonia app on Avalonia's headless platform, which its inspector gives it before
/// its Main (<see cref="Passenger.Inspector.Wire.UnseenVariable"/>), and a Windows Forms app off Windows on windows its own
/// layer keeps in memory, told so the same way; on Windows every desktop app on a desktop of its own
/// too (<see cref="ChildProcesses.OnDesktopOfItsOwn"/>) but a Windows app package, which Windows starts on the person's;
/// a Mac Catalyst app opened hidden (<see cref="Devices.MacCatalystApps"/>); elsewhere any other desktop app is refused,
/// saying why. Which app that is, is read from what the plan starts
/// (<see cref="DesktopPrograms"/>). A program with no windows of its own (a console's, a web app's) runs as it is; on Linux
/// one not read as a desktop app finds no display (<see cref="NoDisplay"/>).</summary>
public static class UnseenApps
{
    /// <summary>Whether a plan's program starts on a desktop of its own: on Windows a desktop app a Passenger nobody sees
    /// launches outside the Terminal, whose tab starts what it runs itself, but a package's, which Windows starts.</summary>
    public static bool TakesOwnDesktop(LaunchPlan plan) =>
        OperatingSystem.IsWindows() && plan.Console != ConsoleKind.Terminal && plan.Package is null && Hidden(plan) is not null;

    /// <summary>Why a plan's program cannot run here where nobody sees it, its windows bound for the person's screen; null
    /// where it can (an Avalonia app headless, a desktop app on Windows on a desktop of its own), or where people see the
    /// window that runs it. Under <paramref name="watched"/> dotnet watch starts it, which no inspector goes through.</summary>
    public static Words? WhyNot(LaunchPlan plan, string verb, bool watched = false)
    {
        if (plan.Unseen && plan.Package is not null)
        {
            return LaunchWords.CouldNot(verb, plan.ProgramName, Refusals.PackageOpensOnPersonsScreen);
        }
        if (Hidden(plan) is not { } app || TakesOwnDesktop(plan))
        {
            return null;
        }
        Words? past = watched ? LaunchWords.WatchStartsUninspected : app.PastHooks;
        if (past is null && (app.Called == DesktopPrograms.Avalonia && File.Exists(LiveApp.InspectorPath) || DesktopPrograms.BesideFormsLayer(app.File) && File.Exists(LiveApp.WinFormsInspectorPath)))
        {
            return null;
        }
        Words unseen = OperatingSystem.IsWindows() ? LaunchWords.UnseenOnOwnDesktop
            : app.Called == DesktopPrograms.Avalonia ? past ?? LaunchWords.NoInspectorCarried
            : LaunchWords.UnseenOnlyOnWindows(StartupHooks.AvaloniaMajor);
        return LaunchWords.CouldNotUnseen(verb, Path.GetFileNameWithoutExtension(app.File), app.Called, unseen);
    }

    /// <summary>What desktop app a plan starts where nobody is to see it (<see cref="LaunchPlan.DesktopApp"/>); null
    /// for a plan people see run, a Godot game's, a Unity player's or a Mac Catalyst app's (whose launch hides it itself), or
    /// a program with no windows of its own.</summary>
    private static DesktopProgram? Hidden(LaunchPlan plan) =>
        // An app on a device or an emulator opens its windows there, never on this machine's screen.
        plan.Unseen && plan.Godot is null && plan.Unity is null && plan.Device is null && plan.MacCatalyst is null ? plan.DesktopApp() : null;
}
