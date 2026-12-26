using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>A Windows Forms app that has the package runs and is debugged from the window as any other, and Passenger brings nothing to it: before, every start of one was
/// refused off Windows (WindowsOnlyProjectsTests), as it is still for an app without it.</summary>
[Collection(ProcessAlone.Name)]
public sealed class FormsPackageRunTests
{
    [AvaloniaFact]
    public void An_app_that_has_the_package_runs_and_is_debugged_from_the_window()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "on Windows an app needs no package, and its windows would open on the desktop");
        string folder = PathNames.Canonical(TestFolders.Create("forms-run-")), app = Path.Combine(folder, "App");
        string version = Ui.Await(FormsPackage.PackAsync(folder), "the package", TimeSpan.FromMinutes(4));
        Directory.CreateDirectory(Path.Combine(app, "Properties"));
        File.WriteAllText(Path.Combine(app, "App.csproj"), FormsPackage.Project(version, FormsPackage.Framework, string.Empty, string.Empty));
        string program = Path.Combine(app, "Program.cs");
        File.WriteAllText(program, """
            using System.Runtime.CompilerServices;

            Form shown = new() { Text = "in Passenger" };
            Button press = new() { Text = "Press" };
            int presses = 0;
            press.Click += (_, _) =>
            {
                presses++;
                Console.WriteLine($"pressed {presses}");
            };
            shown.Controls.Add(press);
            shown.Shown += (_, _) => { press.PerformClick(); Console.WriteLine($"shown {shown.Text}"); shown.BeginInvoke(shown.Close); };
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

            // In its own code before any window, and in what a press runs.
            string[] stops = ["Application.Run(shown);", "Console.WriteLine($\"pressed"];
            foreach (string at in stops)
            {
                window.Debugger.Breakpoints.Toggle(program, Line(program, at));
            }
            Ui.Launched(window, window.DebugAsync(), "the app to start under the debugger", TimeSpan.FromMinutes(4));
            foreach (string at in stops)
            {
                Ui.WaitFor(() => window.Debugger.Stop?.Top is { Source.Path: { } path } top && PathNames.Same(path, program) && top.Line == Line(program, at) + 1,
                    () => $"the stop at {at}, not {window.Debugger.Session?.State} at {window.Debugger.Stop?.Top?.Name}:{window.Debugger.Stop?.Top?.Line} ({window.Status})", TimeSpan.FromMinutes(1));
                Ui.Run(window, AppActions.Resume);
            }
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the debugged app to end ({window.Status})", TimeSpan.FromMinutes(1));
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning && !window.Debugger.IsDebugging, "the run to end");
            window.Close();
        }
    }

    /// <summary>The line (from zero) that begins with some code.</summary>
    private static int Line(string file, string code) => Array.FindIndex(File.ReadAllLines(file), line => line.TrimStart().StartsWith(code, StringComparison.Ordinal));

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();
}
