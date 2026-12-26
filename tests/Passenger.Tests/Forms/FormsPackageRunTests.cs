using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>A Windows Forms app that has the package runs from the window as any other, and Passenger brings nothing to it: before, every start of one was refused off Windows
/// (WindowsOnlyProjectsTests), as it is still for an app without it.</summary>
public sealed class FormsPackageRunTests
{
    [AvaloniaFact]
    public void An_app_that_has_the_package_runs_from_the_window()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "on Windows an app needs no package, and its windows would open on the desktop");
        string folder = PathNames.Canonical(TestFolders.Create("forms-run-")), app = Path.Combine(folder, "App");
        string version = Ui.Await(FormsPackage.PackAsync(folder), "the package", TimeSpan.FromMinutes(4));
        Directory.CreateDirectory(Path.Combine(app, "Properties"));
        File.WriteAllText(Path.Combine(app, "App.csproj"), FormsPackage.Project(version, FormsPackage.Framework, string.Empty, string.Empty));
        File.WriteAllText(Path.Combine(app, "Program.cs"), """
            using System.Runtime.CompilerServices;

            Form shown = new() { Text = "in Passenger" };
            shown.Shown += (_, _) => { Console.WriteLine($"shown {shown.Text}"); shown.BeginInvoke(shown.Close); };
            Application.Run(shown);

            internal static class Guard
            {
                // Before anything of a window: one that lost the hook on its way here would open on the person's screen.
                [ModuleInitializer]
                internal static void Hold()
                {
                    if (AppContext.GetData("Passenger.Forms.Windows") is null)
                    {
                        Environment.Exit(3);
                    }
                }
            }
            """);
        // Shown to nobody, by .NET's own hook for what runs before a program.
        File.WriteAllText(Path.Combine(app, "Properties", "launchSettings.json"), $$"""
            { "profiles": { "App": { "commandName": "Project", "environmentVariables": { "{{RuntimeVariables.StartupHooks}}": "{{FormsAppRun.Built("FormsUnseen")}}", "PASSENGER_UNSEEN_PIPE": "nobody-in-passenger", "HOME": "{{folder}}", "CFFIXED_USER_HOME": "{{folder}}" } } } }
            """);
        // As a person's window, since one nobody sees starts no such app; the app itself is seen by nobody.
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, Unseen = false };
        window.Show();
        window.OpenFolder(folder);
        try
        {
            Ui.Settle();
            Ui.WaitFor(() => window.Configurations.Count > 0, "the app's configuration", TimeSpan.FromMinutes(2));
            Assert.Null(window.WhyNotHere(window.Configurations[0]));
            Ui.Launched(window, window.RunAsync(), "the app to start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), () => $"the app to end: {Output(window)}", TimeSpan.FromMinutes(2));
            Assert.Contains("shown in Passenger", Output(window), StringComparison.Ordinal);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            window.Close();
        }
    }

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();
}
