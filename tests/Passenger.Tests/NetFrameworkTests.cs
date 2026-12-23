using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Testing;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>.NET Framework projects beside .NET's: a net48 console program, a net48 Windows Forms app, a library of net48
/// and .NET's, and net48 xUnit and NUnit tests. The debugger and its tools never take a net48 program, saying why in one
/// refusal, while the library's net48 can be chosen and its code read in it; on Windows the solution builds, its program runs and its tests pass, and
/// elsewhere it compiles while its program's run and its tests are refused, saying .NET Framework runs only on Windows.</summary>
[AboutMacOS("refuses running a .NET Framework program and its tests off Windows, as on macOS")]
public sealed class NetFrameworkTests
{
    /// <summary>Debug, Profile and Apply Hot Reload Changes grey for the net48 program with the one refusal, which Debug's
    /// start and an agent's debug_start answer where the program runs; the library offers its net48 beside .NET's, .NET's
    /// chosen until net48 is.</summary>
    [AvaloniaFact]
    public void A_net_framework_program_greys_debug_profile_and_hot_reload_with_one_refusal_and_a_librarys_net48_can_be_chosen()
    {
        string folder = Solution();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.SelectConfiguration("Console48"), () => $"the net48 program's configuration, where there are {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Words refusal = Refusals.NetFrameworkUndebugged("Console48", "net48");
            foreach (string action in (string[])[AppActions.Debug, AppActions.Profile, AppActions.ApplyHotReloadChanges])
            {
                Assert.Equal(refusal.Shown, window.Actions.WhyNot(action, window.Actions.Context())?.Shown);
            }
            Words? debugged = Ui.Await(window.DebugAsync(), "Debug of the net48 program to be answered", TimeSpan.FromMinutes(2));
            Assert.Equal(OperatingSystem.IsWindows() ? refusal.English : LaunchWords.CannotRunHere("Console48", ProjectWords.NetFrameworkOnWindowsAlone("net48")).English,
                debugged?.English);
            Assert.False(window.Debugger.IsDebugging, "Debug of a .NET Framework program opened a session");
            Task<DebugSnapshot> agents = new PassengerTools(window).DebugStart("Console48");
            Ui.WaitFor(() => agents.IsCompleted, "an agent's debug_start of the net48 program to be answered", TimeSpan.FromMinutes(2));
            Assert.Contains(debugged!.English, agents.Exception?.GetBaseException().Message ?? $"an agent's debug_start went on, as {agents.Status}");
            Assert.False(window.Debugger.IsDebugging, "An agent's debug_start of a .NET Framework program opened a session");

            ProjectModel Library() => Assert.Single(window.Session.Projects, p => p.Name == "Lib");
            Ui.WaitFor(() => Library().TargetFrameworks.Count == 2, () => $"the library's two frameworks, where it has {string.Join(", ", Library().TargetFrameworks)}");
            ProjectModel library = Library();
            Assert.Equal(["net48", TestProjects.Framework], TargetFrameworkChoices.Offered(library));
            Assert.Equal(TestProjects.Framework, window.Session.Frameworks.Of(library));
            window.Session.Frameworks.Choose(library, "net48");
            Assert.Equal("net48", window.Session.Frameworks.Of(library));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The code of a project of net48 and two of .NET's, net48 first (#3529): .NET's first is chosen until net48 is, from the
    /// status bar's list, which says net48 is for the editor. Then its #if NET48 branches are the code, coloured, completed
    /// with .NET Framework's own members, navigated and checked, in solution-wide analysis too, the choice kept with the
    /// folder; and Run goes on running .NET's build, Edit Configurations naming it.</summary>
    [AvaloniaFact]
    public void The_code_of_a_net_framework_target_is_read_where_chosen_while_run_and_debug_take_dotnets()
    {
        const string first = TestProjects.Framework;
        string folder = Labels();
        string state = TestFolders.Create("netfx-state-");
        MainWindow window = Keeping(folder, state);
        try
        {
            string path = Path.Combine(folder, "Labels.cs");
            window.OpenFile(path);
            OpenDocument document = window.EditorArea.Active!;
            CodeEditor editor = window.EditorArea.CodeEditor;
            Flow.Step("the first framework Passenger debugs is chosen, its branch the code", () =>
            {
                Ui.WaitFor(() => window.CSharpService?.IsReady == true && document.ProjectContexts.Count == 3, "the language server to say Labels.cs is compiled for all three frameworks", TimeSpan.FromMinutes(3));
                Assert.Equal(["Labels (net48)", $"Labels ({first})", "Labels (net11.0)"], document.ProjectContexts);
                Ui.WaitFor(() => window.TargetFrameworkShown == first && Disabled(document, "net48 says") && !Disabled(document, "older says"),
                    () => $"{first}'s branch parsed as the code (the status bar shows {window.TargetFrameworkShown ?? "nothing"})");
            });
            Flow.Step("the status bar's list offers net48, saying it is for the editor, and .NET's frameworks plainly", () =>
            {
                Ui.Click(window.FindControl<Button>("TargetFrameworkButton")!);
                MenuItem[] items = [.. Assert.IsType<ContextMenu>(window.OpenContextMenu).Items.OfType<MenuItem>()];
                Assert.Equal([WindowWords.FrameworkForEditorAlone.Shown, null, null], items.Select(i => AutomationProperties.GetHelpText(i) is { Length: > 0 } help ? help : null));
                Ui.Choose(window.OpenContextMenu, "Labels (net48)");
                Ui.WaitFor(() => window.TargetFrameworkShown == "net48" && document.ProjectContext == "Labels (net48)", "net48 chosen");
            });
            Flow.Step("net48's branch is the code: coloured, and checked against .NET Framework's assemblies, its one mistake alone listed", () =>
            {
                Ui.WaitFor(() => !Disabled(document, "net48 says") && Disabled(document, "older says"), "net48's branch parsed as the code, and .NET's as disabled text");
                Ui.WaitFor(() => Codes(window, document) is ["CS0103"], () => $"the mistake in net48's branch alone listed, where the file has [{string.Join(", ", Codes(window, document))}]", TimeSpan.FromMinutes(2));
            });
            Flow.Step("completion offers a member only .NET Framework has, and Go to Declaration goes into its branch", () =>
            {
                Ui.PlaceAfter(editor, "SetupInformation.");
                Ui.Run(window, AppActions.Complete);
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("PrivateBinPath"), () => $"PrivateBinPath, which .NET Framework's AppDomainSetup alone has, offered among [{string.Join(", ", window.Assist.CompletionLabels.Take(20))}]");
                Ui.Press(window, "ESCAPE");
                Ui.PlaceAfter(editor, "return Fram");
                Ui.Run(window, AppActions.GoToDeclaration);
                int declared = document.Text.Snapshot.ToString().IndexOf("class Framework", StringComparison.Ordinal);
                Ui.WaitFor(() => editor.CaretPosition.Line == document.Text.Snapshot.GetPosition(declared).Line, () => $"the caret on Framework's declaration, in net48's code alone (it is on line {editor.CaretPosition.Line + 1})");
            });
            Flow.Step("solution-wide analysis lists a closed file's mistake in net48's code", () =>
            {
                string closed = Path.Combine(folder, "Closed.cs");
                ProblemsTests.AnalyseSolution(window);
                string[] Listed() => [.. (window.BottomPanel.Problems.SolutionProblems ?? []).Where(p => p.Path is { } at && PathNames.Same(at, closed)).Select(p => p.Message)];
                Ui.WaitFor(() => window.CSharpService is { IsAnalysing: false } && Listed().Any(m => m.Contains("NotInFramework", StringComparison.Ordinal)),
                    () => $"Closed.cs's mistake in net48's code, where Problems lists [{string.Join("; ", Listed())}]", TimeSpan.FromMinutes(2));
            });
            Flow.Step("Run starts .NET's first framework, Debug stays lit, and Edit Configurations names that framework", () =>
            {
                Assert.Null(window.Actions.WhyNot(AppActions.Debug, window.Actions.Context())?.Shown);
                Ui.Launched(window, window.RunAsync(), "Run of the project while net48 is chosen for the editor", TimeSpan.FromMinutes(3));
                Ui.WaitFor(() => !window.Runner.IsRunning, "the program to end");
                string output = window.BottomPanel.Run.Document.Snapshot.ToString();
                Assert.True(output.Contains("older says hello", StringComparison.Ordinal), $"Run did not run {first}'s build:\n{output}");

                RunConfigurationsDialog dialog = window.ShowRunConfigurations();
                string[] offered = [.. dialog.FrameworkBox.ItemsSource!.Cast<object>().Select(o => (o is ComboBoxItem item ? item.Content : o)!.ToString()!)];
                Assert.Equal(LaunchWords.DefaultFramework(first).Shown, offered[0]);
                Assert.Equal(OperatingSystem.IsWindows() ? ["net48", first, "net11.0"] : [first, "net11.0"], offered[1..]);
                Assert.Equal(!OperatingSystem.IsWindows(), dialog.Note.Contains(LaunchWords.NetFrameworkLeftOut("net48").Shown, StringComparison.Ordinal));
                dialog.Close();
            });
            Flow.Step("a test debugged for .NET leaves its .NET Framework run out, one of .NET Framework alone staying to be refused", () =>
            {
                TestItem Test(string name, string framework) => new(Path.Combine(folder, "Tests.csproj"), $"Shop.{name}", name) { Framework = framework };
                List<TestItem> tests = [Test("Adds", "net48"), Test("Adds", first)];
                Assert.NotNull(TestController.LeaveOutUndebugged(tests));
                Assert.Equal(first, Assert.Single(tests).Framework);
                tests.Add(Test("OnWindows", "net48"));
                Assert.Null(TestController.LeaveOutUndebugged(tests));
                Assert.Equal(2, tests.Count);
            });
            Flow.Step("the choice is kept with the folder, and an agent choosing it is told which framework still runs", () =>
            {
                window.Close();
                window = Keeping(folder, state, languageServer: false);
                Ui.WaitFor(() => window.Session.Projects is [{ TargetFrameworks.Count: 3 } project] && window.Session.Frameworks.Of(project) == "net48", "net48 still chosen in the next window");
                Assert.Equal(first, window.Session.Frameworks.RunOf(window.Session.Projects[0]));
                Assert.Contains(first, Ui.Await(new PassengerTools(window).IdeAction(AppActions.TargetFramework, "net48"), "an agent's choice of net48"), StringComparison.Ordinal);
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Where .NET Framework's reference assemblies were never restored, net48 chosen shows one error that says so, in the
    /// file and once for its project in solution-wide analysis, not one on every type; .NET's code is checked as ever.</summary>
    [AvaloniaFact]
    public void Missing_reference_assemblies_are_said_once_in_place_of_an_error_on_every_type()
    {
        string folder = PathNames.Canonical(TestFolders.Create("unreferenced-"));
        TestFolders.Write(folder, "nuget.config", "<configuration>\n  <packageSources><clear /><add key=\"local\" value=\"feed\" /></packageSources>\n"
            + "  <config><add key=\"globalPackagesFolder\" value=\"packages\" /></config>\n</configuration>\n");
        Directory.CreateDirectory(Path.Combine(folder, "feed"));
        TestFolders.Write(folder, "Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFrameworks>net48;net11.0</TargetFrameworks>\n"
            + "  </PropertyGroup>\n</Project>\n");
        string path = TestFolders.Write(folder, "One.cs", "public class One\n{\n    public string Name() => \"one\";\n}\n");
        TestFolders.Write(folder, "Two.cs", "public class Two\n{\n    public int Count() => 2;\n}\n");
        TestFolders.Write(folder, "Three.cs", "public class Three\n{\n    public bool Is() => true;\n}\n");
        MainWindow window = Keeping(folder, TestFolders.Create("netfx-state-"));
        try
        {
            window.OpenFile(path);
            OpenDocument document = window.EditorArea.Active!;
            Ui.WaitFor(() => window.CSharpService?.IsReady == true && document.ProjectContexts.Count == 2, "the language server to say One.cs is compiled for both frameworks", TimeSpan.FromMinutes(3));
            ProblemsTests.AnalyseSolution(window);
            MultiTargetedXamlTests.Choose(window, "Lib (net48)");
            string said = AssistWords.NetFrameworkUnreferenced("Lib", "net48").English;
            string[] Marked() => [.. document.Markers.Where(m => m.Kind == MarkerKind.Error).Select(m => m.Said)];
            Ui.WaitFor(() => Marked() is [{ } only] && only == said, () => $"the file marked once, that net48's reference assemblies are missing, where it is marked [{string.Join("; ", Marked())}]", TimeSpan.FromMinutes(2));
            string[] Listed() => [.. (window.BottomPanel.Problems.SolutionProblems ?? []).Where(p => p.Severity == ProblemSeverity.Error).Select(p => $"{Path.GetFileName(p.Path)}: {p.Message}")];
            Ui.WaitFor(() => window.CSharpService is { IsAnalysing: false } && Listed().Order(StringComparer.Ordinal).SequenceEqual([$"Lib.csproj: {said}", $"One.cs: {said}"]),
                () => $"Problems listing it once for the project and once for the file open, where it lists [{string.Join("; ", Listed())}]", TimeSpan.FromMinutes(2));

            MultiTargetedXamlTests.Choose(window, "Lib (net11.0)");
            Ui.WaitFor(() => Marked().Length == 0 && Listed().Length == 0, () => $"nothing wrong with net11.0 chosen, where Problems lists [{string.Join("; ", Listed())}]", TimeSpan.FromMinutes(2));
        }
        finally
        {
            window.Close();
        }
    }

    private static string?[] Codes(MainWindow window, OpenDocument document) => [.. window.CSharpService?.For(document)?.Diagnostics.Where(d => d.Severity == Passenger.Lsp.DiagnosticSeverity.Error).Select(d => d.Code?.ToString()) ?? []];

    /// <summary>Whether the file's own parse colours the code at <paramref name="code"/> as disabled.</summary>
    private static bool Disabled(OpenDocument document, string code)
    {
        Passenger.Text.TextSnapshot text = document.Text.Snapshot;
        int at = text.ToString().IndexOf(code, StringComparison.Ordinal);
        Passenger.Text.LineSpan line = text.GetLine(text.GetLineFromOffset(at));
        return document.Syntax!.GetSpans(text, line.Start, line.EndIncludingBreak - line.Start).Any(s => s.Kind == TokenKind.Excluded && s.Start <= at && s.End > at);
    }

    private static MainWindow Keeping(string folder, string state, bool languageServer = true)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = languageServer, Autosaves = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    /// <summary>A console program of net48 and two of .NET's, a branch of its code each target's, net48's with one mistake in
    /// the file and one in a file of its own.</summary>
    private static string Labels()
    {
        string folder = PathNames.Canonical(TestFolders.Create("labels-"));
        TestFolders.Write(folder, "Labels.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n"
            + $"    <TargetFrameworks>net48;{TestProjects.Framework};net11.0</TargetFrameworks>\n    <LangVersion>preview</LangVersion>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Labels.cs", """
            internal static class Labels
            {
                private static void Main() => System.Console.WriteLine(Label() + " says hello");

                private static string Label()
                {
            #if NET48
                    // net48 says
                    return Framework.Where() + NotThere;
            #elif NET11_0_OR_GREATER
                    return "newer";
            #else
                    // older says
                    return "older";
            #endif
                }
            }

            #if NET48
            internal static class Framework
            {
                public static string Where() => System.AppDomain.CurrentDomain.SetupInformation.ConfigurationFile;
            }
            #endif

            """);
        TestFolders.Write(folder, "Closed.cs", """
            internal static class Closed
            {
            #if NET48
                private static int Mistake() => NotInFramework;
            #endif
            }

            """);
        return folder;
    }

    /// <summary>On Windows the solution builds, the net48 program runs, saying its words in the Run window, and Run All Tests
    /// runs the net48 xUnit and NUnit tests through VSTest's .NET Framework host, both passing.</summary>
    [AvaloniaFact]
    public void On_windows_a_net_framework_solution_builds_its_program_runs_and_its_xunit_and_nunit_tests_pass()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        string folder = Solution();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the .NET Framework solution's build", TimeSpan.FromMinutes(4));
            Assert.True(built.Succeeded, $"The .NET Framework solution did not build: {built.Message.English}\n{string.Join("\n", built.Output)}");
            Ui.WaitFor(() => window.SelectConfiguration("Console48"), () => $"the net48 program's configuration, where there are {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Ui.Launched(window, window.RunAsync(), "Run of the net48 program", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => !window.Runner.IsRunning, "the net48 program to end");
            string output = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(output.Contains("net48 says hello", StringComparison.Ordinal), $"Run of the net48 program did not show what it wrote:\n{output}");

            Ui.WaitFor(() => window.Tests.Tree.Methods.Count(m => m.Name == "Adds") == 2, () => $"the net48 xUnit and NUnit tests read from their code: {Ui.Said(window)}");
            Ui.Launched(window, window.Tests.RunAsync(window.Folder!), "Run All Tests over the net48 xUnit and NUnit tests", TimeSpan.FromMinutes(4));
            Assert.All(window.Tests.Tree.Methods.Where(m => m.Name == "Adds"), m => Assert.Equal(TestState.Passed, m.State));
            Assert.StartsWith("Tests passed: 2, failed: 0 of 2", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Off Windows the solution compiles, its net48 targets too, the net48 program's Run greys saying .NET Framework
    /// runs only on Windows and is refused before anything builds, Debug's tip says it compiles here and runs and tests on
    /// Windows, never debugged, and Run All Tests finds the net48 tests' assemblies but runs none of them, saying why where
    /// their tests are missed.</summary>
    [AvaloniaFact]
    public void Off_windows_a_net_framework_programs_run_and_its_tests_are_refused_saying_it_runs_only_on_windows()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), ".NET Framework runs on Windows");
        string folder = Solution();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the .NET Framework solution's build", TimeSpan.FromMinutes(4));
            Assert.True(built.Succeeded, $"The .NET Framework solution did not compile off Windows: {built.Message.English}\n{string.Join("\n", built.Output)}");
            Ui.WaitFor(() => window.SelectConfiguration("Console48"), () => $"the net48 program's configuration, where there are {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Words windows = ProjectWords.NetFrameworkOnWindowsAlone("net48");
            Assert.Equal(windows.Shown, window.Actions.WhyNot(AppActions.RunProgram, window.Actions.Context())?.Shown);
            Ui.Settle();
            Button run = window.FindControl<Button>("RunButton")!;
            Assert.True(!run.IsEnabled && Ui.WordsOf(run, ToolTip.TipProperty)?.Contains(windows.Shown, StringComparison.Ordinal) == true,
                $"Run stays lit, or its tip says \"{Ui.WordsOf(run, ToolTip.TipProperty)}\", for a .NET Framework program it refuses to start off Windows");
            // The debugger's tools say one refusal, which names both: Debug and Profile alike.
            Words undebugged = Refusals.NetFrameworkNotDebuggedOffWindows("Console48", "net48");
            Assert.Equal(undebugged.Shown, window.Actions.WhyNot(AppActions.Debug, window.Actions.Context())?.Shown);
            Assert.Equal(undebugged.Shown, window.Actions.WhyNot(AppActions.Profile, window.Actions.Context())?.Shown);
            Assert.Contains(undebugged.Shown, Ui.WordsOf(window.FindControl<Button>("DebugButton")!, ToolTip.TipProperty), StringComparison.Ordinal);
            Assert.Equal(LaunchWords.CannotRunHere("Console48", windows).English, Ui.Await(window.RunAsync(), "Run of the net48 program to be refused")?.English);

            Ui.WaitFor(() => window.Tests.Tree.Methods.Any(m => m.Name == "Adds"), () => $"the net48 test read from its code: {Ui.Said(window)}");
            Words? tested = Ui.Await(window.Tests.RunAsync(window.Folder!, build: false), "Run All Tests over the net48 tests", TimeSpan.FromMinutes(2));
            Assert.True(tested?.English.Contains(windows.English, StringComparison.Ordinal) == true, $"The net48 tests' run did not say .NET Framework runs only on Windows: {tested?.English}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A folder of a net48 console program, a net48 Windows Forms app, a library of net48 and .NET's newest, and net48
    /// xUnit and NUnit tests, in a solution, their code in the C# 7.3 a .NET Framework target compiles by default.</summary>
    private static string Solution()
    {
        string folder = PathNames.Canonical(TestFolders.Create("netfx-"));
        TestFolders.Write(folder, "Console48/Console48.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n"
            + "    <OutputType>Exe</OutputType>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Console48/Program.cs", "internal static class Program\n{\n    private static void Main() => System.Console.WriteLine(\"net48 says hello\");\n}\n");
        TestFolders.Write(folder, "Lib/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n"
            + $"    <TargetFrameworks>net48;{TestProjects.Framework}</TargetFrameworks>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Lib/Greeter.cs", "namespace Lib\n{\n    public static class Greeter\n    {\n        public static string Greet() => \"hello\";\n    }\n}\n");
        TestFolders.Write(folder, "Tests48/Tests48.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n"
            + "  </PropertyGroup>\n  <ItemGroup>\n"
            + $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n"
            + $"    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n"
            + $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n</Project>\n");
        TestFolders.Write(folder, "Tests48/SumTests.cs", "using Xunit;\n\npublic class SumTests\n{\n    [Fact]\n    public void Adds() => Assert.Equal(4, 2 + 2);\n}\n");
        TestFolders.Write(folder, "Units48/Units48.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n"
            + "  </PropertyGroup>\n  <ItemGroup>\n"
            + $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n"
            + $"    <PackageReference Include=\"NUnit\" Version=\"{TestPackages.NUnitFour}\" />\n"
            + $"    <PackageReference Include=\"NUnit3TestAdapter\" Version=\"{TestPackages.NUnitFourAdapter}\" />\n  </ItemGroup>\n</Project>\n");
        TestFolders.Write(folder, "Units48/SumTests.cs", "using NUnit.Framework;\n\npublic class SumTests\n{\n    [Test]\n    public void Adds() => Assert.That(2 + 2, Is.EqualTo(4));\n}\n");
        TestFolders.Write(folder, "Forms48/Forms48.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n"
            + "    <OutputType>WinExe</OutputType>\n    <UseWindowsForms>true</UseWindowsForms>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Forms48/Program.cs", "using System;\nusing System.Windows.Forms;\n\ninternal static class Program\n{\n    [STAThread]\n"
            + "    private static void Main() => Application.Run(new Form { Text = \"net48\" });\n}\n");
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Console48/Console48.csproj\" />\n  <Project Path=\"Forms48/Forms48.csproj\" />\n"
            + "  <Project Path=\"Lib/Lib.csproj\" />\n  <Project Path=\"Tests48/Tests48.csproj\" />\n  <Project Path=\"Units48/Units48.csproj\" />\n</Solution>\n");
        return folder;
    }
}
