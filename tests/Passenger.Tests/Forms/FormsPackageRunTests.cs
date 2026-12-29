using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests.Forms;

/// <summary>A Windows Forms app that has the package runs and is debugged from the window as any other, and Passenger brings nothing to it: before, every start of one was
/// refused off Windows; one of an app without it offers it, as one step of Undo (#3536). What either of the two kinds of app keeps in LocalDB is there at its next start (#3748).</summary>
[AboutMacOS]
[Collection(ProcessAlone.Name)]
public sealed class FormsPackageRunTests
{
    /// <summary>A call that only Windows has, run there alone with another way elsewhere: the next thing typed is that other way (#3099).</summary>
    [AvaloniaFact]
    public void The_caret_goes_to_what_is_to_be_written_for_macos_and_linux()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "for Windows such a call is only a suggestion, and none is needed");
        string folder = PathNames.Canonical(TestFolders.Create("forms-caret-")), program = Path.Combine(folder, "Program.cs");
        string version = Ui.Await(FormsPackage.PackAsync(folder), "the package", TimeSpan.FromMinutes(4));
        File.WriteAllText(Path.Combine(folder, "App.csproj"), FormsPackage.Project(version, FormsPackage.Framework, string.Empty, string.Empty));
        File.WriteAllText(program, "using System.Runtime.InteropServices;\n\ninternal static class Program\n{\n    [DllImport(\"kernel32.dll\")]\n    private static extern nint CreateRemoteThread(nint program);\n\n"
            + "    private static void Main()\n    {\n        CreateRemoteThread(0);\n        Application.Run(new Form());\n    }\n}\n");
        Ui.Await(Restore.RunAsync(Path.Combine(folder, "App.csproj")), "the restore", TimeSpan.FromMinutes(4));
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(program);
            CodeEditor editor = window.EditorArea.CodeEditor;
            string title = XDocument.Load(Path.Combine(Debugging.Helpers.Debuggees.Root, "src", "Passenger.WindowsForms.Fixes", "Titles.resx")).Root!.Elements("data")
                .Single(each => each.Attribute("name")?.Value == "Otherwise").Element("value")!.Value;
            Ui.WaitFor(() => window.CSharpService?.For(window.EditorArea.Active!)?.Diagnostics.Any(each => each.Code?.ToString() == "PWF1001") == true, "the call to be told", TimeSpan.FromMinutes(3));
            Ui.PlaceAfter(editor, "        CreateRemoteThread");
            Ui.ShowFixes(window);
            Ui.WaitFor(() => window.Assist.Offered.Contains(title), () => $"another way elsewhere to be offered, where there is {string.Join("; ", window.Assist.Offered)}");
            Ui.Settle();
            for (int at = window.Assist.Offered.ToList().IndexOf(title); at > 0; at--)
            {
                Ui.Press(window, "DOWN");
            }
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("else", StringComparison.Ordinal), "the else to be written");
            Ui.Settle();
            Ui.Press(window, "ENTER");
            window.KeyTextInput("Elsewhere();");
            Assert.Matches(@"else\s*\{\s*Elsewhere\(\);\s*\}", editor.Document.Snapshot.ToString());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void An_app_that_has_the_package_runs_and_is_debugged_from_the_window()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "on Windows an app needs no package, and its windows would open on the desktop");
        string folder = PathNames.Canonical(TestFolders.Create("forms-run-")), app = Path.Combine(folder, "App");
        string version = Ui.Await(FormsPackage.PackAsync(folder), "the package", TimeSpan.FromMinutes(4));
        Directory.CreateDirectory(Path.Combine(app, "Properties"));
        // As dotnet new makes one: no package, and nothing said of other systems.
        string project = Path.Combine(app, "App.csproj");
        File.WriteAllText(project, FormsPackage.Project(version, FormsPackage.Framework, string.Empty, FormsPackage.Of("Microsoft.Data.SqlClient") + FormsPackage.Of("Microsoft.Bcl.Cryptography"))
            .Replace("    <EnableWindowsTargeting>true</EnableWindowsTargeting>\n", string.Empty, StringComparison.Ordinal)
            .Replace($"    <PackageReference Include=\"{FormsPackage.Id}\" Version=\"{version}\" Condition=\"'$(Without)' != 'true'\" />\n", string.Empty, StringComparison.Ordinal));
        string bare = File.ReadAllText(project);
        Assert.DoesNotContain(FormsPackage.Id, bare, StringComparison.Ordinal);
        string program = Path.Combine(app, "Program.cs");
        File.WriteAllText(program, """
            using System.Runtime.CompilerServices;
            using Microsoft.Data.SqlClient;

            Form shown = new() { Text = "in Passenger" };
            Button press = new() { Text = "Press" };
            int presses = 0;
            press.Click += (_, _) =>
            {
                presses++;
                Console.WriteLine($"pressed {presses}");
            };
            shown.Controls.Add(press);
            shown.Shown += (_, _) => { press.PerformClick(); Console.WriteLine($"shown {shown.Text}"); Console.WriteLine($"start {Data.Start()} of the database"); shown.BeginInvoke(shown.Close); };
            Application.Run(shown);

            internal static class Data
            {
                private const string Server = @"Data Source=(LocalDB)\MSSQLLocalDB;Integrated Security=True;";

                internal static object Start()
                {
                    using (SqlConnection server = new(Server))
                    {
                        server.Open();
                        using SqlCommand make = new("IF DB_ID('Starts') IS NULL CREATE DATABASE Starts", server);
                        make.ExecuteNonQuery();
                    }
                    using SqlConnection own = new(Server + "Initial Catalog=Starts");
                    own.Open();
                    using SqlCommand count = new("IF OBJECT_ID('starts') IS NULL CREATE TABLE starts (id int IDENTITY PRIMARY KEY); INSERT INTO starts DEFAULT VALUES; SELECT COUNT(*) FROM starts", own);
                    return count.ExecuteScalar();
                }
            }

            """ + Guard);
        FormsDataApp.Write(folder, version, FormsPackage.Framework);
        File.WriteAllText(Path.Combine(folder, FormsDataApp.Name, "Guard.cs"), "using System.Runtime.CompilerServices;\n\n" + Guard);
        // Shown to nobody, by .NET's own hook for what runs before a program; of a person with a home of the test's.
        Dictionary<string, string> unseen = new()
        {
            [RuntimeVariables.StartupHooks] = FormsAppRun.Built("FormsUnseen"), ["PASSENGER_UNSEEN_PIPE"] = "nobody-in-passenger", ["HOME"] = folder, ["CFFIXED_USER_HOME"] = folder,
            ["XDG_DATA_HOME"] = Path.Combine(folder, "data"), ["XDG_CONFIG_HOME"] = Path.Combine(folder, "config"), [SqlServerRig.FolderVariable] = Path.Combine(folder, "databases"),
        };
        foreach (string each in (string[])["App", FormsDataApp.Name])
        {
            File.WriteAllText(Path.Combine(folder, each, "Properties", "launchSettings.json"), $$"""{ "profiles": { "{{each}}": { "commandName": "Project", "environmentVariables": {{JsonSerializer.Serialize(unseen)}} } } }""");
        }
        // As a person's window, since one nobody sees starts no such app; the app itself is seen by nobody.
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, Unseen = false };
        window.Show();
        window.OpenFolder(folder);
        try
        {
            Ui.Settle();
            Ui.WaitFor(() => window.Configurations.Count > 0, "the app's configuration", TimeSpan.FromMinutes(2));
            Assert.Null(window.WhyNotHere(window.Configurations[0]));
            Task<Words?> run = window.RunAsync();
            Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any() || run.IsCompleted, "Run to offer the package", TimeSpan.FromMinutes(1));
            ConfirmDialog offer = DialogButtonsTests.Check(Assert.Single(window.OwnedWindows.OfType<ConfirmDialog>()));
            Ui.Press(offer, "ENTER");
            Ui.Launched(window, run, "the app to start", TimeSpan.FromMinutes(6));
            string given = File.ReadAllText(project);
            Assert.Contains($"<PackageReference Include=\"{FormsPackage.Id}\" Version=\"{version}\" />", given, StringComparison.Ordinal);
            Assert.Contains("<EnableWindowsTargeting>true</EnableWindowsTargeting>", given, StringComparison.Ordinal);
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), () => $"the app to end: {Output(window)}", TimeSpan.FromMinutes(2));
            Assert.Contains("shown in Passenger", Output(window), StringComparison.Ordinal);
            Assert.Contains("start 1 of the database", Output(window), StringComparison.Ordinal);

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

            // The app of typed data sets, whose database's file its project brings.
            Assert.True(window.SelectConfiguration(window.Configurations.Single(each => each.Name.StartsWith(FormsDataApp.Name, StringComparison.Ordinal)).Name));
            foreach (int start in (int[])[1, 2])
            {
                window.BottomPanel.Run.Clear();
                Ui.Launched(window, window.RunAsync(), "the app of typed data sets to start", TimeSpan.FromMinutes(4));
                Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), () => $"start {start} of the app of typed data sets to end: {Output(window)}", TimeSpan.FromMinutes(2));
                Assert.Contains(FormsDataApp.Told(start), Output(window), StringComparison.Ordinal);
            }

            // Published as the dialog opens: for this system, as what a person of it opens.
            PublishDialog publish = window.ShowPublish(Path.Combine(app, "App.csproj")) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}");
            Ui.WaitFor(() => !publish.IsReading, "the Publish dialog to read how the app publishes", TimeSpan.FromMinutes(1));
            Assert.Equal((FormsPackage.Machine, string.Empty), (publish.Runtime, publish.Problem));
            Ui.WaitFor(() => publish.Destination?.Contains(FormsPackage.Machine, StringComparison.Ordinal) == true, () => $"the folder of a publish for this system, not {publish.Destination}", TimeSpan.FromMinutes(1));
            string landing = publish.Destination!;
            Assert.Null(Ui.Await(publish.PublishAsync(), "the publish to start", TimeSpan.FromMinutes(1)));
            Ui.WaitFor(() => window.LastPublish is { IsCompleted: true }, () => $"the publish to end ({window.Status})", TimeSpan.FromMinutes(4));
            string published = OperatingSystem.IsMacOS() ? Path.Combine(landing, "App.app", "Contents", "MacOS", "App") : Path.Combine(landing, "App");
            Assert.True(File.Exists(published) && File.Exists(OperatingSystem.IsMacOS() ? published : Path.Combine(landing, "install.sh")), window.BottomPanel.Build.Document.Snapshot.ToString());
            // Started as a person starts it, it has what it saved under Run and under Debug.
            ProcessStartInfo own = ChildProcesses.Command(published, []);
            foreach ((string name, string value) in unseen)
            {
                own.Environment[name] = value;
            }
            ChildResult ended = Ui.Await(ChildProcesses.RunAsync(own), "the published app to end", TimeSpan.FromMinutes(1));
            Assert.Contains("start 3 of the database", ended.Output + ended.Error, StringComparison.Ordinal);

            // The package and what the project says with it are one step, taken back in the project's file as in any it changed, after the publish's profile.
            window.OpenFile(project);
            Ui.Settle();
            window.Confirm = (_, _, _) => Task.FromResult(true);
            string[] profiles = Directory.GetFiles(Path.Combine(app, "Properties"), "*.pubxml", SearchOption.AllDirectories);
            Assert.NotEmpty(profiles);
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => !profiles.Any(File.Exists), () => $"Undo to take the publish's profile away ({window.Status})");
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(project) == bare, () => $"one Undo to take the package out again, where the status bar says {window.Status} and the project is\n{File.ReadAllText(project)}");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning && !window.Debugger.IsDebugging, "the run to end");
            window.Close();
        }
    }

    /// <summary>Of an app's own code, before anything of a window: one that lost the hook on its way here would open on the person's screen.</summary>
    private const string Guard = """
        internal static class Guard
        {
            [ModuleInitializer]
            internal static void Hold()
            {
                if (AppContext.GetData("Passenger.Forms.Windows") is null)
                {
                    Environment.Exit(3);
                }
            }
        }
        """;

    /// <summary>The line (from zero) that begins with some code.</summary>
    private static int Line(string file, string code) => Array.FindIndex(File.ReadAllLines(file), line => line.TrimStart().StartsWith(code, StringComparison.Ordinal));

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();
}
