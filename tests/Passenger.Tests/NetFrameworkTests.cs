using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.LiveTree;
using Passenger.App.Mcp;
using Passenger.App.Profiling;
using Passenger.App.Run;
using Passenger.App.Testing;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Profiler;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>.NET Framework projects beside .NET's: a net48 console program, a net48 Windows Forms app, a library of net48
/// and .NET's, and net48 xUnit and NUnit tests. The library's net48 can be chosen and its code read in it; on Windows the solution
/// builds, its programs run and are debugged and its tests pass, what its debugger has not saying why, and elsewhere it compiles
/// while its program's run and its tests are refused, saying .NET Framework runs only on Windows.</summary>
[AboutMacOS("refuses running a .NET Framework program and its tests off Windows, as on macOS")]
public sealed class NetFrameworkTests
{
    /// <summary>Profile greys for the net48 program, Apply Hot Reload Changes until it is debugged, and Debug off Windows with
    /// another refusal, which an agent's debug_start answers too; the library offers its net48 beside .NET's, .NET's
    /// chosen until net48 is.</summary>
    [AvaloniaFact]
    public void A_net_framework_program_greys_what_its_debugger_has_not_and_a_librarys_net48_can_be_chosen()
    {
        string folder = Solution();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.SelectConfiguration("Console48"), () => $"the net48 program's configuration, where there are {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Words refusal = Refusals.NetFrameworkDebuggedOnWindows("Console48", "net48");
            Assert.Equal(OperatingSystem.IsWindows() ? null : refusal.Shown, window.Actions.WhyNot(AppActions.Profile, window.Actions.Context())?.Shown);
            Assert.Equal(OperatingSystem.IsWindows() ? Refusals.NetFrameworkReloadsDebugged(name: "Console48", framework: "net48").Shown : refusal.Shown,
                window.Actions.WhyNot(AppActions.ApplyHotReloadChanges, window.Actions.Context())?.Shown);
            Assert.Equal(OperatingSystem.IsWindows() ? null : refusal.Shown, window.Actions.WhyNot(AppActions.Debug, window.Actions.Context())?.Shown);
            if (!OperatingSystem.IsWindows())
            {
                Words? debugged = Ui.Await(window.DebugAsync(), "Debug of the net48 program to be answered", TimeSpan.FromMinutes(2));
                Assert.Equal(LaunchWords.CannotRunHere("Console48", ProjectWords.NetFrameworkOnWindowsAlone("net48")).English, debugged?.English);
                Task<DebugSnapshot> agents = new PassengerTools(window).DebugStart("Console48");
                Ui.WaitFor(() => agents.IsCompleted, "an agent's debug_start of the net48 program to be answered", TimeSpan.FromMinutes(2));
                Assert.Contains(debugged!.English, agents.Exception?.GetBaseException().Message ?? $"an agent's debug_start went on, as {agents.Status}");
                Assert.False(window.Debugger.IsDebugging, "Debug of a .NET Framework program opened a session off Windows");
            }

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
    /// status bar's list, which off Windows says net48 is for the editor. Then its #if NET48 branches are the code, coloured,
    /// completed with .NET Framework's own members, navigated and checked, in solution-wide analysis too, the choice kept
    /// with the folder; and Run and Debug start net48's build on Windows, .NET's elsewhere (#3730).</summary>
    [AvaloniaFact]
    public void The_framework_chosen_is_read_and_on_windows_a_net_framework_one_runs_and_debugs_too()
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
            Flow.Step("the status bar's list offers net48, saying off Windows that it is for the editor, and .NET's frameworks plainly", () =>
            {
                Ui.Click(window.FindControl<Button>("TargetFrameworkButton")!);
                MenuItem[] items = [.. Assert.IsType<ContextMenu>(window.OpenContextMenu).Items.OfType<MenuItem>()];
                Assert.Equal([OperatingSystem.IsWindows() ? null : WindowWords.FrameworkForEditorAlone.Shown, null, null], items.Select(i => AutomationProperties.GetHelpText(i) is { Length: > 0 } help ? help : null));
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
            string runs = OperatingSystem.IsWindows() ? "net48" : first;
            Flow.Step("Run and Debug start net48 on Windows and .NET's first framework elsewhere, their tips and Edit Configurations naming it", () =>
            {
                // net48's mistake mended, so its build runs.
                Typing.Replace(window, "NotThere", "null");
                TestFolders.Write(folder, "Closed.cs", "internal static class Closed;\n");
                string says = OperatingSystem.IsWindows() ? "Labels.exe.Config says hello" : "older says hello";
                Assert.Contains(LaunchWords.StartsFramework("Labels", runs).Shown, ActionTips.Of(window.FindControl<Button>("RunButton")!), StringComparison.Ordinal);
                Assert.Contains(says, Ran(window), StringComparison.Ordinal);
                Assert.Null(window.Actions.WhyNot(AppActions.Debug, window.Actions.Context())?.Shown);
                Ui.Launched(window, window.DebugAsync(), $"Debug of {runs}'s build", TimeSpan.FromMinutes(3));
                Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the debugged program to end: {window.Debugger.Output()}", TimeSpan.FromMinutes(2));
                Assert.Contains(says, window.Debugger.Output().ToString(), StringComparison.Ordinal);

                RunConfigurationsDialog dialog = window.ShowRunConfigurations();
                string[] offered = [.. dialog.FrameworkBox.ItemsSource!.Cast<object>().Select(o => (o is ComboBoxItem item ? item.Content : o)!.ToString()!)];
                Assert.Equal(LaunchWords.DefaultFramework(runs).Shown, offered[0]);
                Assert.Equal(OperatingSystem.IsWindows() ? ["net48", first, "net11.0"] : [first, "net11.0"], offered[1..]);
                Assert.Equal(!OperatingSystem.IsWindows(), dialog.Note.Contains(LaunchWords.NetFrameworkLeftOut("net48").Shown, StringComparison.Ordinal));
                dialog.Close();
            });
            Flow.Step("another of .NET's chosen runs, and where the configuration names one, that one still does, which the status bar says", () =>
            {
                Ui.Click(window.FindControl<Button>("TargetFrameworkButton")!);
                Ui.Choose(window.OpenContextMenu, "Labels (net11.0)");
                Assert.Contains("newer says hello", Ran(window), StringComparison.Ordinal);

                RunConfiguration names = window.Configuration! with { Name = "Names one", Framework = first, Generated = false };
                window.SetConfigurations([names], names.Name);
                ProjectModel project = Assert.Single(window.Session.Projects);
                window.Session.Frameworks.Choose(project, first);
                window.Session.Frameworks.Choose(project, "net11.0");
                Assert.True(window.Status == LaunchWords.NamesItsFramework(names.Name, first).Shown && window.StatusPlace is not null,
                    $"Nothing leads from the choice to the configuration that goes on running {first}, where the status bar says: {window.Status}");
                Assert.Contains("older says hello", Ran(window), StringComparison.Ordinal);
            });
            Flow.Step("the choice is kept with the folder, and an agent choosing it is told which framework still runs", () =>
            {
                window.Close();
                window = Keeping(folder, state, languageServer: false);
                Ui.WaitFor(() => window.Session.Projects is [{ TargetFrameworks.Count: 3 } project] && window.Session.Frameworks.Of(project) == "net11.0", "net11.0 still chosen in the next window");
                Assert.Contains(first, Ui.Await(new PassengerTools(window).IdeAction(AppActions.TargetFramework, "net48"), "an agent's choice of net48"), StringComparison.Ordinal);
                Assert.Equal(first, window.Session.Frameworks.DotnetOf(window.Session.Projects[0]));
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
            // Visual Studio brings them to a machine, so the project looks for them where there are none.
            + "    <TargetFrameworkRootPath Condition=\"'$(TargetFramework)' == 'net48'\">$(MSBuildProjectDirectory)/none</TargetFrameworkRootPath>\n"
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

    /// <summary>What Run of the chosen configuration wrote, once its program ended.</summary>
    private static string Ran(MainWindow window)
    {
        Ui.Launched(window, window.RunAsync(), "Run of the program", TimeSpan.FromMinutes(3));
        Ui.WaitFor(() => !window.Runner.IsRunning, "the program to end");
        return window.BottomPanel.Run.Document.Snapshot.ToString();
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

    /// <summary>On Windows the window debugs what runs on .NET Framework: a console program, its Debug and Trace lines in its
    /// tab, then in the terminal, where a line typed reaches it; a Windows Forms and a WPF app, each stopped as its window
    /// loads; one that runs already, attached to from the list and let go of; and a test.</summary>
    [AvaloniaFact]
    public void On_windows_net_framework_programs_apps_and_tests_are_debugged_from_the_window()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        string folder = Debugged();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Ask48"), "the programs' configurations");
            Flow.Step("a console program stops at a breakpoint from its first line on, its locals read, its Trace line in its tab", () =>
            {
                Stopped(window, "Ask48", "Ask48/Program.cs", "string asked = ");
                foreach (string recorded in (string[])[AppActions.StepBack, AppActions.RestartToRecord])
                {
                    Assert.Equal(DebuggerWords.RecorderNetFramework.Shown, window.Actions.WhyNot(recorded, window.Actions.Context())?.Shown);
                }
                Ui.Run(window, AppActions.StepOver);
                Ui.WaitFor(() => Row(window, "asked") is { Value: "\"name\"" }, () => $"the local the step made, where Variables shows {Row(window, "asked")?.Value ?? "none"}");
                Ui.Run(window, AppActions.Resume);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the program to end: {window.Debugger.Output()}");
                Assert.Contains("traced name", window.Debugger.Output().ToString(), StringComparison.Ordinal);
            });
            Flow.Step("in the terminal the same program is stopped the same, takes the line typed there, and its tab says how it ended", () =>
            {
                RunConfiguration asks = Assert.Single(window.Configurations, c => c.Name == "Ask48");
                window.SetConfigurations([new RunConfiguration { Name = "Ask in the terminal", Project = asks.Project, Arguments = "asks", Console = ConsoleKind.Terminal }], "Ask in the terminal");
                Ui.Launched(window, window.DebugAsync(), "Debug of the net48 program in the terminal", TimeSpan.FromMinutes(3));
                Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, () => $"the program in the terminal to stop: {window.Debugger.Output()}", TimeSpan.FromMinutes(2));
                Ui.Run(window, AppActions.Resume);
                TerminalRun run = Assert.IsType<TerminalRun>(window.RunInTerminal ?? window.Debugger.Session?.Terminal);
                Ui.WaitFor(() => Lines(run).Contains("name?"), () => $"the program's question on the terminal's screen, which shows:\n{string.Join("\n", Lines(run))}");
                run.Session.Write("Ada\r");
                Assert.Equal(3, Ui.Await(run.Ended, "the program's end in the terminal"));
                Ui.WaitFor(() => Lines(run).Contains("hello Ada"), () => $"the answer on the terminal's screen, which shows:\n{string.Join("\n", Lines(run))}");
                Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end with it");
            });
            Flow.Step("its line's calls are offered to step into, a snapshot point takes its values, and its memory is read", () =>
            {
                window.Debugger.Breakpoints.Clear();
                string program = Path.Combine(window.Folder!, "Ask48", "Program.cs");
                window.Debugger.Breakpoints.ToggleSnapshot(program, LineOf(program, "Trace.WriteLine("));
                Stopped(window, "Ask48", "Ask48/Program.cs", "int sum = ");
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Focus();
                Ui.Run(window, AppActions.SmartStepInto);
                Ui.WaitFor(() => editor.IsChoosing, () => $"the line's calls to be offered: {Ui.Said(window)}");
                Ui.Press(window, "Right");
                Ui.Press(window, "Enter");
                Ui.WaitFor(() => Row(window, "given") is { Value: "5" }, () => $"the stop in Twice, given what Once returned, where Variables shows {Row(window, "given")?.Value ?? "none"}");
                Ui.Run(window, AppActions.StepOut);
                Ui.WaitFor(() => Row(window, "asked")?.MemoryReference is not null, "the text's address, back in Main");
                VariablesList variables = window.DebugWindow.VariablesList;
                variables.SelectedItem = Row(window, "asked");
                Ui.ChooseFromMenu(variables, VariablesList.ViewMemory.English);
                DebugMemoryView memory = window.DebugWindow.GetVisualDescendants().OfType<DebugMemoryView>().Single();
                Ui.WaitFor(() => memory.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && string.Concat(t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? []).Contains("n.a.m.e.", StringComparison.Ordinal)),
                    () => $"the text's bytes, where Memory says {memory.GetVisualDescendants().OfType<EmptyState>().Single().Text}");
                window.Debugger.Breakpoints.Clear();
                Ui.Run(window, AppActions.Resume);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to end");
                Assert.Single(window.BottomPanel.Debug.Snapshots);
            });
            foreach (string app in (string[])["Forms48", "Wpf48"])
            {
                Flow.Step($"{app} stops as its window loads, its window read as this", () => AppStops(window, app, 64));
            }
            WorksInEach(window, 64);
            Flow.Step("a Visual Basic program with a Windows PDB shows, evaluates and imports by its code's names, past an await too", () =>
            {
                string till = Path.Combine(folder, "Till48", "Program.vb");
                window.Debugger.Breakpoints.Toggle(till, LineOf(till, "' past an await"));
                Stopped(window, "Till48", "Till48/Program.vb", "' in a method");
                Ui.WaitFor(() => Row(window, "amount") is { Value: "4" }, () => $"the captured variable as its lambda left it, where Variables shows {Row(window, "amount")?.Value ?? "none"}");
                Assert.Equal("24", Asked("Math.Max(amount, 20) + amount"));
                Assert.DoesNotContain(window.BottomPanel.Debug.Tree.Rows, r => r.Name.Contains('$'));
                Ui.Run(window, AppActions.Resume);
                Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && Row(window, "before") is { Value: "3" }, () => $"the async method's own variable past its await: {window.Debugger.Output()}");
                Assert.Equal("6", Asked("before + name.Length"));
                Assert.DoesNotContain(window.BottomPanel.Debug.Tree.Rows, r => r.Name.Contains('$'));
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to end at Stop");

                string Asked(string expression) => Ui.Await(window.Debugger.Session!.EvaluateAsync(expression, (LiveFrame)window.BottomPanel.Debug.SelectedFrame!, EvaluateContexts.Watch), expression).Result;
            });
            Flow.Step("an app that can't load the inspector runs on, the Live Visual Tree saying why", () => Uninspected(window));
            Flow.Step("an app that runs already is in Attach to Process' list, is attached to, paused and let go of", () =>
            {
                Assert.True(window.SelectConfiguration("Forms48"));
                Ui.Launched(window, window.RunAsync(), "Run of the net48 Windows Forms app", TimeSpan.FromMinutes(2));
                int id = Assert.IsType<int>(window.Runner.ProcessId);
                Assert.True(window.Perform(AppActions.ShowLiveTree), $"The Live Visual Tree did not show: {Ui.Said(window)}");
                Ui.WaitFor(() => window.LiveTree.PlaceholderText == Refusals.NetFrameworkInspectedDebugged(name: "Forms48", framework: "net48").Shown,
                    () => $"the Live Visual Tree to say to debug the app, where it says {window.LiveTree.PlaceholderText}");
                DotnetProcess? listed = null;
                Ui.WaitFor(() => (listed = Ui.Await(window.AttachableAsync(), "the programs to attach to").FirstOrDefault(p => p.Id == id)) is not null, "the app to be listed for Attach to Process");
                Assert.NotNull(listed!.FrameworkVersion);
                Assert.Null(Ui.Await(window.AttachAsync(listed), "the debugger to attach to the app", TimeSpan.FromMinutes(1))?.English);
                Assert.Equal(DebuggerWords.RecorderNetFramework.Shown, window.BottomPanel.Debug.TimelineEmpty().Shown);
                Ui.Run(window, AppActions.Pause);
                Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, () => $"the app attached to, to pause: {window.Debugger.Output()}");
                Ui.Await(window.Debugger.DetachAsync(), "the debugger to let the app go");
                Assert.True(window.Runner.IsRunning, "The app ended as the debugger let go of it");
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the app to end at Stop");
            });
            Flow.Step("a test debugged stops at its breakpoint in VSTest's .NET Framework host, and passes once resumed", () => TestStops(window, 64));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>On Windows .NET Framework's apps and tests of 32 bits, built for x86 or for any processor preferring 32 bits,
    /// are debugged the same, each telling by its pointers' size that it ran as x86.</summary>
    [AvaloniaFact]
    public void On_windows_32_bit_net_framework_apps_and_tests_are_debugged_from_the_window()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        MainWindow window = Ui.OpenFolder(Debugged("<PlatformTarget>x86</PlatformTarget>", "<Prefer32Bit>true</Prefer32Bit>"), languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Wpf48"), "the programs' configurations");
            Flow.Step("a Windows Forms app built for x86 stops as its window loads", () => AppStops(window, "Forms48", 32));
            Flow.Step("a WPF app for any processor, preferring 32 bits, stops as its window loads", () => AppStops(window, "Wpf48", 32));
            WorksInEach(window, 32);
            Flow.Step("a 32-bit app that runs already is listed for Attach to Process, attached to and let go of", () =>
            {
                Assert.True(window.SelectConfiguration("Forms48"));
                Ui.Launched(window, window.RunAsync(), "Run of the 32-bit Windows Forms app", TimeSpan.FromMinutes(2));
                int id = Assert.IsType<int>(window.Runner.ProcessId);
                DotnetProcess? listed = null;
                Ui.WaitFor(() => (listed = Ui.Await(window.AttachableAsync(), "the programs to attach to").FirstOrDefault(p => p.Id == id)) is not null, "the 32-bit app to be listed for Attach to Process");
                Assert.Null(listed!.WhyNot);
                Assert.Null(Ui.Await(window.AttachAsync(listed), "the debugger to attach to the 32-bit app", TimeSpan.FromMinutes(2))?.English);
                Ui.Run(window, AppActions.Pause);
                Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, () => $"the 32-bit app to pause: {window.Debugger.Output()}");
                Ui.Await(window.Debugger.DetachAsync(), "the debugger to let the 32-bit app go");
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the 32-bit app to end at Stop");
            });
            Flow.Step("a process Windows keeps from Passenger is said to need an administrator, never to be no .NET program", () =>
            {
                // The system's own, which Windows gives to nobody.
                const int system = 4;
                Task<DebugSnapshot> asked = new PassengerTools(window).DebugStart(processId: system);
                Ui.WaitFor(() => asked.IsCompleted, "an agent's attach to the system's own process to be answered");
                Assert.Equal(Refusals.Unattached(DotnetProcesses.ProcessNumbered("4"), DotnetProcesses.NeedsAdministrator).English, asked.Exception?.GetBaseException().Message);
            });
            Flow.Step("a test of a project built for x86 stops in VSTest's 32-bit host, and passes once resumed", () => TestStops(window, 32));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>On Windows a program on .NET Framework is profiled from its start to its end, of Passenger's processor and of 32 bits:
    /// its time told by method and by its own lines, how much of it the program was held, and the pages of what .NET Framework
    /// doesn't tell greyed. Its snapshot is kept and opens again.</summary>
    [AvaloniaFact]
    public void On_windows_a_net_framework_program_is_profiled()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        using IDisposable hang = Limits.BeginHang();
        string folder = PathNames.Canonical(TestFolders.Create("netfx-profile-"));
        foreach ((string name, string built) in ((string, string)[])[("Busy", "<PlatformTarget>AnyCPU</PlatformTarget><Prefer32Bit>false</Prefer32Bit>"), ("Busy86", "<PlatformTarget>x86</PlatformTarget>")])
        {
            TestFolders.Write(folder, $"{name}/{name}.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n    <OutputType>Exe</OutputType>\n    {built}\n  </PropertyGroup>\n</Project>\n");
            TestFolders.Write(folder, $"{name}/Program.cs", """
                using System;
                using System.Diagnostics;

                internal static class Program
                {
                    private static double sink;

                    private static void Main(string[] args)
                    {
                        Stopwatch clock = Stopwatch.StartNew();
                        while (clock.ElapsedMilliseconds < 4000 || args.Length > 0)
                        {
                            Heavy();
                            Light();
                        }
                        Console.WriteLine("done " + sink);
                    }

                    private static void Heavy()
                    {
                        Spin(40000);
                        sink++;
                    }

                    private static void Light()
                    {
                        Spin(10000);
                        sink++;
                    }

                    private static void Spin(int times)
                    {
                        for (int i = 0; i < times; i++)
                        {
                            sink += Math.Sqrt(i);
                        }
                    }
                }

                """);
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            foreach (string name in (string[])["Busy", "Busy86"])
            {
                Ui.WaitFor(() => window.SelectConfiguration(name), $"{name}'s configuration");
                Snapshot? before = window.ProfilerView.Snapshot;
                Ui.Launched(window, window.ProfileAsync(), $"Profile of {name}", TimeSpan.FromMinutes(4));
                Ui.WaitFor(() => window.ProfilerView.Snapshot is { } shown && shown != before, () => $"{name}'s end to show its snapshot: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
                Snapshot snapshot = window.ProfilerView.Snapshot!;
                string seen = $"{name}: {snapshot.Samples} samples, held {snapshot.HeldShare:P1}, unwalked {snapshot.Unwalked}, {snapshot.SampleMs:0.0} ms apart\n{string.Join('\n', snapshot.Methods.Select(m => $"{m.Name} {m.Self} {m.Total}"))}";
                TestContext.Current.TestOutputHelper?.WriteLine(seen);
                int heavy = Total("Program.Heavy("), light = Total("Program.Light("), main = Total("Program.Main(");
                Assert.True(snapshot.Milliseconds(main) > 1000 && heavy > light && light > 0 && heavy + light > main / 2, $"The time is not where the program spent it: {seen}");
                Assert.True(snapshot is { CutShort: null, HeldShare: > 0 and < 1, RanWhole: true }, $"The run is not whole, or not said to be held: {seen}");
                Ui.WaitFor(() => window.ProfilerView.OwnLines.Count > 0, () => $"the program's own lines: {seen}");
                Assert.Equal(ProfilerView.HeldSaid(snapshot)!.Shown, Assert.Single(window.ProfilerView.GetVisualDescendants().OfType<TextBlock>(), t => t is { Name: "ProfilerHeld", IsVisible: true }).Text);
                Assert.All((ProfilerPage[])[ProfilerPage.Allocations, ProfilerPage.Collections, ProfilerPage.Async], page =>
                    Assert.False(window.ProfilerView.Pages.GetLogicalDescendants().OfType<ToggleButton>().Single(t => t.Name == $"Profiler{page}").IsEffectivelyEnabled, $"{page} is offered, though .NET Framework tells nothing for it"));
                Assert.DoesNotContain(ProfilingWords.CollectionsRow.English, Enumerable.Range(0, window.ProfilerView.Timeline.Lanes.Count).Select(lane => window.ProfilerView.Timeline.Lanes.NameOf(lane).English));
                Assert.Contains("done", window.BottomPanel.Run.Document.Snapshot.ToString(), StringComparison.Ordinal);
                Assert.Equal(snapshot.Samples, Snapshot.Read(snapshot.TracePath).Samples);
                Assert.Contains(window.ProfilerView.Kept, k => PathNames.Same(k.Path, snapshot.TracePath));

                int Total(string method) => snapshot.Methods.FirstOrDefault(m => m.Name.StartsWith(method, StringComparison.Ordinal))?.Total ?? 0;
            }

            // One that Run started is attached to as it runs, and goes on once its snapshot is read.
            Ui.WaitFor(() => window.SelectConfiguration("Busy"), "Busy's configuration");
            Ui.Launched(window, window.RunAsync("on"), "Run of Busy", TimeSpan.FromMinutes(4));
            Ui.Launched(window, window.AttachProfilerAsync(), "the profiler to attach", TimeSpan.FromMinutes(1));
            Ui.Hold(TimeSpan.FromSeconds(2), "the run being sampled");
            Snapshot attached = Ui.Await(window.SnapshotAsync(), "the attached run's snapshot", TimeSpan.FromMinutes(1)).Snapshot!;
            Assert.True(attached is { CutShort: null, Attached: true, HeldShare: > 0 } && attached.Methods.Any(m => m.Name.StartsWith("Program.Heavy(", StringComparison.Ordinal)), $"{attached.Samples} samples of the attached run");
            Assert.True(window.IsRunning, "The program did not go on after its snapshot");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "the program to end at Stop");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The memory of a program on .NET Framework as it is profiled, a 64-bit one and a 32-bit one: how many objects of its own
    /// it holds, by their type, and what keeps them; two snapshots compared by type, saying in their place why no object is
    /// said to be new, dead or survived; the looks at its threads going on round each, none while its memory is taken, the program
    /// never long still and no dump left. A sampler that ends as it writes one leaves the program running and no dump either.</summary>
    [AvaloniaFact]
    public void On_windows_a_net_framework_programs_memory_is_read_and_compared_by_type()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        using IDisposable hang = Limits.BeginHang();
        string folder = PathNames.Canonical(TestFolders.Create("netfx-heap-"));
        foreach ((string name, string target) in ((string, string)[])[("Hoard", "AnyCPU"), ("Hoard86", "x86")])
        {
            TestFolders.Write(folder, $"{name}/{name}.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net48</TargetFramework>\n"
                + $"    <PlatformTarget>{target}</PlatformTarget>\n    <Prefer32Bit>false</Prefer32Bit>\n  </PropertyGroup>\n</Project>\n");
            TestFolders.Write(folder, $"{name}/Program.cs", """
                using System;
                using System.Collections.Generic;
                using System.Diagnostics;
                using System.Threading;

                internal sealed class Item
                {
                    public byte[] Bytes = new byte[100];
                }

                internal static class Program
                {
                    private static readonly List<Item> Hoarded = new List<Item>();
                    private static long longest;

                    private static void Main()
                    {
                        Add(20000);
                        Thread ticks = new Thread(Tick) { IsBackground = true };
                        ticks.Start();
                        Console.WriteLine("holds " + Hoarded.Count);
                        while (Console.ReadLine() is string line && line != "end")
                        {
                            Add(500);
                            Console.WriteLine("holds " + Hoarded.Count + " longest " + Interlocked.Read(ref longest));
                        }
                    }

                    private static void Add(int count)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            Hoarded.Add(new Item());
                        }
                    }

                    private static void Tick()
                    {
                        Stopwatch since = Stopwatch.StartNew();
                        while (true)
                        {
                            Thread.Sleep(5);
                            Interlocked.Exchange(ref longest, Math.Max(longest, since.ElapsedMilliseconds));
                            since.Restart();
                        }
                    }
                }

                """);
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            foreach (string name in (string[])["Hoard", "Hoard86"])
            {
                Flow.Step($"{name}'s objects are counted and kept by its field, and two snapshots compared by type", () => Compared(name));
            }
            Flow.Step("a sampler that ends as it writes the program's memory leaves the program running, and nothing of it on the disk", () =>
            {
                ProfilingSession.SamplerFault = "endsdumping";
                try
                {
                    Profiled("Hoard");
                    Assert.Null(Ui.Await(window.MemorySnapshotAsync(), "the snapshot's answer", TimeSpan.FromMinutes(1)));
                    Assert.Equal(ProfilingWords.NoMemorySnapshot(ProfilerWords.SamplerGone).Shown, window.Status);
                    Ui.WaitFor(() => !Directory.EnumerateFiles(ProfilingSession.DumpFolder).Any(dump => dump.Contains($"{Environment.ProcessId}-", StringComparison.Ordinal)), "the dump begun to go while the program runs");
                    Grown(20500);
                    Ui.Run(window, AppActions.Stop);
                    Ui.WaitFor(() => !window.IsRunning && window.Session.Profiled is null, "the program to end at Stop");
                    NothingLeft();
                }
                finally
                {
                    ProfilingSession.SamplerFault = null;
                }
            });
        }
        finally
        {
            window.Close();
        }

        void Profiled(string name)
        {
            Ui.WaitFor(() => window.SelectConfiguration(name), $"{name}'s configuration");
            Ui.Launched(window, window.ProfileAsync(), $"Profile of {name}", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => Said().Contains("holds 20000", StringComparison.Ordinal), () => $"{name} to hold its first objects: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
        }

        void Compared(string name)
        {
            Profiled(name);
            MemorySnapshot first = Taken(1);
            HeapType items = first.Types.FirstOrDefault(t => t.Name == "Item")
                ?? throw new InvalidOperationException($"No Item among the {first.Objects} objects of {name}: {string.Join(", ", first.Types.Take(12).Select(t => $"{t.Name} {t.Count}"))}");
            Assert.Equal(20000, items.Count);
            Assert.Contains(first.ObjectsOf(items).KeyRetentionPaths(), path => path.Root is { Kind: RootKind.StaticReference, Name: "Program.Hoarded" });
            Grown(20500);
            MemorySnapshot second = Taken(2);
            MemoryView memory = window.ProfilerView.MemoryPage;
            Ui.Await(memory.CompareWithAsync(first), "the comparison");
            SnapshotComparison compared = memory.Comparison!;
            TypeDelta grown = compared.Types.Single(t => t.Name == "Item");
            Assert.True(grown is { ObjectsDelta: 500, BytesDelta: > 0, Followed: false }, $"Item grew by {grown.ObjectsDelta} objects and {grown.BytesDelta} bytes");
            Assert.Equal(ProfilerWords.MovesUntold.Shown, compared.Unfollowed?.Shown);
            Assert.All((Words[])[ProfilingWords.OpenNewObjects, ProfilingWords.OpenDeadObjects, ProfilingWords.OpenSurvivedObjects], title =>
                Assert.False(memory.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, title.Shown)).IsEffectivelyEnabled, $"{title} is offered, though no object is followed"));
            // Nor does a row's Enter open any, which would put the reason in the summary's place (#3991).
            string? summed = memory.Summary;
            memory.DeltasGrid.Focus();
            Ui.Press(window, "ENTER");
            Ui.Settle();
            Assert.Equal((summed, compared), (memory.Summary, memory.Comparison));
            Assert.All(Enumerable.Range(3, 5).Select(column => memory.DeltasGrid.Table!.Cell(0, column)), cell => Assert.DoesNotContain(cell, char.IsAsciiDigit));
            // One stopped as its dump is written leaves the next its own answer (#3990).
            using CancellationTokenSource giving = new();
            Task<MemorySnapshot?> given = window.MemorySnapshotAsync(giving.Token);
            Ui.PumpUntil(() => Directory.EnumerateFiles(ProfilingSession.DumpFolder, "*", SearchOption.AllDirectories).Any(file => Path.GetFileName(file).Contains($"{Environment.ProcessId}-", StringComparison.Ordinal)),
                "the dump of a third snapshot to be begun", TimeSpan.FromMinutes(1));
            giving.Cancel();
            Ui.Await(given, "the snapshot stopped", TimeSpan.FromMinutes(1));
            Taken(memory.Snapshots.Count + 1);
            Ui.Hold(TimeSpan.FromMilliseconds(500), "the program being sampled after its memory was taken");
            Ui.TypeToRun(window, "end");
            Ui.WaitFor(() => window.ProfilerView.Snapshot is { } shown && shown.TracePath.Contains(name, StringComparison.Ordinal), () => $"{name}'s own snapshot at its end: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Snapshot whole = window.ProfilerView.Snapshot!;
            Assert.Null(whole.CutShort);
            string[][] told = [.. File.ReadLines(whole.TracePath).Select(l => l.Split('\t'))];
            (double From, double To)[] looks = Spans("pass"), clones = Spans("cloned");
            Assert.Equal(4, clones.Length);
            Assert.All(clones, clone =>
            {
                Assert.DoesNotContain(looks, look => look.From < clone.To && clone.From < look.To);
                Assert.True(looks.Any(l => l.To <= clone.From) && looks.Any(l => l.From >= clone.To), "The looks at the threads did not go on round the memory's taking");
            });
            TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {string.Join("; ", clones.Select(c => $"taken in {c.To - c.From:0.0} ms"))}; {first.Phases.Words.English}, {second.Phases.Words.English}; {Said().Split('\n').Last(l => l.StartsWith("holds", StringComparison.Ordinal))}");
            NothingLeft();

            (double From, double To)[] Spans(string kind) => [.. told.Where(l => l[0] == kind).Select(l => (double.Parse(l[1], CultureInfo.InvariantCulture), double.Parse(l[1], CultureInfo.InvariantCulture) + double.Parse(l[2], CultureInfo.InvariantCulture)))];
        }

        MemorySnapshot Taken(int number)
        {
            MemorySnapshot? taken = Ui.Await(window.MemorySnapshotAsync(), "the memory snapshot", TimeSpan.FromMinutes(2));
            Assert.True(taken is { Gone: null } && taken.Number == number, $"No memory snapshot {number}: {window.Status}");
            return taken!;
        }

        void Grown(int holds)
        {
            Ui.TypeToRun(window, "more");
            Ui.WaitFor(() => Said().Contains($"holds {holds}", StringComparison.Ordinal), () => $"the program to go on and hold {holds}: {Said()}", TimeSpan.FromSeconds(30));
        }

        void NothingLeft() => Ui.WaitFor(() => !Directory.EnumerateFileSystemEntries(ProfilingSession.DumpFolder, "*", SearchOption.AllDirectories).Any(left => left.Contains($"{Environment.ProcessId}-", StringComparison.Ordinal)),
            () => $"neither a dump nor anything else left: {string.Join(", ", Directory.EnumerateFileSystemEntries(ProfilingSession.DumpFolder, "*", SearchOption.AllDirectories))}", TimeSpan.FromSeconds(30));

        string Said() => window.BottomPanel.Run.Document.Snapshot.ToString();
    }

    /// <summary>Whatever goes wrong as a program on .NET Framework is profiled, the program is never left held: a sampler ended while it
    /// holds it, or a look that never ends, lets it go on, and its snapshot holds what came before, saying it is cut short. One that
    /// ends at once has a snapshot of nothing, each time. A Windows Forms app, and a program in the terminal, are profiled too.</summary>
    [AvaloniaFact]
    public void On_windows_a_profiled_net_framework_program_is_never_left_held()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        using IDisposable hang = Limits.BeginHang();
        string folder = PathNames.Canonical(TestFolders.Create("netfx-held-"));
        Write("Gone", "Exe", "internal static class Program\n{\n    private static void Main()\n    {\n    }\n}\n");
        Write("Ticks", "Exe", """
            using System;
            using System.Diagnostics;
            using System.Threading;

            internal static class Program
            {
                private static void Main()
                {
                    // A thread that waits for what a person types is held in that wait.
                    new Thread(() => Console.ReadLine()) { IsBackground = true }.Start();
                    Stopwatch since = Stopwatch.StartNew();
                    long longest = 0;
                    for (int tick = 1; ; tick++)
                    {
                        Thread.Sleep(100);
                        longest = Math.Max(longest, since.ElapsedMilliseconds);
                        since.Restart();
                        Console.WriteLine("tick " + tick + " longest " + longest);
                    }
                }
            }

            """);
        Write("Form", "WinExe", """
            using System;
            using System.Windows.Forms;

            internal sealed class Busy : Form
            {
                // It ends by what it has done, not by the clock, which goes on while it is held.
                private int works = 200;

                protected override void OnLoad(EventArgs e)
                {
                    base.OnLoad(e);
                    Timer timer = new Timer { Interval = 10 };
                    timer.Tick += (s, a) => Work();
                    timer.Start();
                }

                private void Work()
                {
                    for (DateTime now = DateTime.UtcNow, ends = now.AddMilliseconds(30); now < ends; now = DateTime.UtcNow)
                    {
                    }
                    if (--works == 0)
                    {
                        Close();
                    }
                }

                [STAThread]
                private static void Main()
                {
                    Application.Run(new Busy());
                }
            }

            """, "<UseWindowsForms>true</UseWindowsForms>");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Flow.Step("a program that ends at once has a snapshot of nothing, ten times over", () =>
            {
                Ui.WaitFor(() => window.SelectConfiguration("Gone"), "Gone's configuration");
                for (int run = 1; run <= 10; run++)
                {
                    Snapshot ended = Profiled("Gone");
                    Assert.True(ended.CutShort is null && ended.Samples < 5, $"Run {run} of a program that ends at once: {ended.Samples} samples, {ended.CutShort}");
                }
            });
            foreach ((string fault, bool attaches) in ((string, bool)[])[("ends", false), ("ends", true), ("stays", false)])
            {
                Flow.Step($"a sampler that {fault} while it holds the program{(attaches ? " attached to" : string.Empty)} leaves it running", () =>
                {
                    Ui.WaitFor(() => window.SelectConfiguration("Ticks"), "Ticks' configuration");
                    ProfilingSession.SamplerFault = fault;
                    try
                    {
                        if (attaches)
                        {
                            Ui.Launched(window, window.RunAsync(), "Run of Ticks", TimeSpan.FromMinutes(2));
                        }
                        Ui.Launched(window, attaches ? window.AttachProfilerAsync() : window.ProfileAsync(), "Ticks to be profiled", TimeSpan.FromMinutes(2));
                    }
                    finally
                    {
                        ProfilingSession.SamplerFault = null;
                    }
                    Ui.WaitFor(() => Ticks().Tick > 5, "the program's first ticks");
                    // The fault comes half a second in; a look that never ends is let go of after five more.
                    Ui.Hold(TimeSpan.FromSeconds(fault == "stays" ? 7 : 2), "the sampler to fail as it holds the program");
                    int then = Ticks().Tick;
                    Ui.WaitFor(() => Ticks().Tick > then + 20, () => $"the program to go on, where it stands at tick {Ticks().Tick} since {then}", TimeSpan.FromSeconds(60));
                    Assert.True(fault == "ends" || Ticks().Longest > 4000, $"The program was never held for long: {Ticks().Longest} ms");
                    Snapshot snapshot = Ui.Await(window.SnapshotAsync(), "the snapshot", TimeSpan.FromMinutes(1)).Snapshot!;
                    Assert.True(snapshot is { CutShort: not null, RanWhole: not true, Samples: > 5 }, $"{snapshot.Samples} samples, cut short: {snapshot.CutShort}");
                    TestContext.Current.TestOutputHelper?.WriteLine($"{fault}: {snapshot.Samples} samples, {snapshot.CutShort}; longest between ticks {Ticks().Longest} ms");
                    Ui.Run(window, AppActions.Stop);
                    Ui.WaitFor(() => !window.IsRunning && window.Session.Profiled is null, "the program to end at Stop");
                });
            }
            Flow.Step("a program each look at which takes long runs four times as long before the next", () =>
            {
                Ui.WaitFor(() => window.SelectConfiguration("Ticks"), "Ticks' configuration");
                ProfilingSession.SamplerFault = "slow";
                try
                {
                    Ui.Launched(window, window.ProfileAsync(), "Ticks to be profiled", TimeSpan.FromMinutes(2));
                }
                finally
                {
                    ProfilingSession.SamplerFault = null;
                }
                Ui.WaitFor(() => Ticks().Tick > 20, "the program's first ticks");
                Snapshot snapshot = Ui.Await(window.SnapshotAsync(), "the snapshot", TimeSpan.FromMinutes(1)).Snapshot!;
                (double From, double Held)[] looks = [.. File.ReadLines(snapshot.TracePath).Select(l => l.Split('\t')).Where(l => l[0] == "pass").Select(l => (double.Parse(l[1], CultureInfo.InvariantCulture), double.Parse(l[2], CultureInfo.InvariantCulture)))];
                Assert.True(looks.Length > 3 && looks.All(l => l.Held > 30), $"The looks were not made slow: {string.Join(", ", looks.Select(l => l.Held))}");
                Assert.All(looks.Zip(looks.Skip(1)), two =>
                    Assert.True(two.Second.From - two.First.From >= 5 * two.First.Held - 0.1, $"Held {two.First.Held} ms at {two.First.From} ms, the program was held again at {two.Second.From} ms"));
                TestContext.Current.TestOutputHelper?.WriteLine($"slow: {looks.Length} looks, held {snapshot.HeldShare:P1}");
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.IsRunning && window.Session.Profiled is null, "the program to end at Stop");
            });
            Flow.Step("a Windows Forms app is profiled down to its own handler", () =>
            {
                Ui.WaitFor(() => window.SelectConfiguration("Form"), "the app's configuration");
                Snapshot snapshot = Profiled("Form");
                TestContext.Current.TestOutputHelper?.WriteLine($"form: {snapshot.Samples} samples, held {snapshot.HeldShare:P1}, unwalked {snapshot.Unwalked}, {string.Join(", ", snapshot.Methods.Where(m => m.Name.Contains("Work", StringComparison.Ordinal) || m.Self > 5).Select(m => $"{m.Name} {m.Self} {m.Total}"))}");
                Assert.True(snapshot.CutShort is null && snapshot.Methods.Any(m => m.Name.StartsWith("Busy.Work(", StringComparison.Ordinal) && m.Total > 0
                    && m.Total > snapshot.Methods.Where(o => o.Name.Contains("DispatchMessage", StringComparison.Ordinal)).Sum(o => o.Self)),
                    $"{snapshot.Samples} samples, {snapshot.CutShort}: {string.Join(", ", snapshot.Methods.Take(20).Select(m => $"{m.Name} {m.Total}"))}");
            });
            Flow.Step("a program in the terminal is profiled there", () =>
            {
                RunConfiguration ticks = Assert.Single(window.Configurations, c => c.Name == "Ticks");
                window.SetConfigurations([new RunConfiguration { Name = "Ticks in the terminal", Project = ticks.Project, Console = ConsoleKind.Terminal }], "Ticks in the terminal");
                Ui.Launched(window, window.ProfileAsync(), "Profile in the terminal", TimeSpan.FromMinutes(2));
                Ui.Hold(TimeSpan.FromSeconds(3), "the run being sampled");
                Snapshot snapshot = Ui.Await(window.SnapshotAsync(), "the snapshot", TimeSpan.FromMinutes(1)).Snapshot!;
                Assert.True(snapshot.CutShort is null && snapshot.Methods.Any(m => m.Name.StartsWith("Program.Main(", StringComparison.Ordinal) && m.Total > 10), $"{snapshot.Samples} samples, {snapshot.CutShort}");
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => window.Session.Profiled is null, "the program to end at Stop");
            });
        }
        finally
        {
            window.Close();
        }

        void Write(string name, string output, string code, string more = "")
        {
            TestFolders.Write(folder, $"{name}/{name}.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n    <OutputType>{output}</OutputType>\n    {more}\n  </PropertyGroup>\n</Project>\n");
            TestFolders.Write(folder, $"{name}/Program.cs", code);
        }

        Snapshot Profiled(string name)
        {
            Snapshot? before = window.ProfilerView.Snapshot;
            Ui.Launched(window, window.ProfileAsync(), $"Profile of {name}", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.ProfilerView.Snapshot is { } shown && shown != before, () => $"{name}'s end to show its snapshot: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => window.Session.Profiled is null, $"{name}'s run to be put away");
            return window.ProfilerView.Snapshot!;
        }

        (int Tick, long Longest) Ticks()
        {
            string? last = window.BottomPanel.Run.Document.Snapshot.ToString().Split('\n').LastOrDefault(l => l.StartsWith("tick ", StringComparison.Ordinal) && l.Contains("longest ", StringComparison.Ordinal));
            string[] words = last?.Trim().Split(' ') ?? ["tick", "0", "longest", "0"];
            return words.Length == 4 ? (int.Parse(words[1], CultureInfo.InvariantCulture), long.Parse(words[3], CultureInfo.InvariantCulture)) : (0, 0);
        }
    }

    /// <summary>Debugs a net48 app where its inspector's file is no assembly.</summary>
    private static void Uninspected(MainWindow window)
    {
        string broken = TestFolders.Create("no-inspector-");
        LiveApp.FrameworkInspectorsIn = broken;
        try
        {
            TestFolders.Write(broken, "wpf/Passenger.Inspector.NetFramework.Wpf.dll", "no assembly");
            Ui.WaitFor(() => window.SelectConfiguration("Wpf48"), "Wpf48's configuration");
            window.Debugger.Breakpoints.Clear();
            Ui.Launched(window, window.DebugAsync(), "Wpf48 under the debugger", TimeSpan.FromMinutes(2));
            Assert.True(window.Perform(AppActions.ShowLiveTree), $"The Live Visual Tree did not show: {Ui.Said(window)}");
            Ui.WaitFor(() => window.LiveApp?.State == LiveAppState.Refused, () => $"the app to be told uninspected, where it is {window.LiveApp?.State}: {window.Debugger.Output()}");
            Assert.Equal(window.LiveApp!.Problem!.Shown, window.LiveTree.PlaceholderText);
            Assert.Contains(nameof(BadImageFormatException), window.LiveApp.Problem.English, StringComparison.Ordinal);
            Assert.True(window.Debugger.IsDebugging, "The app did not run on without its inspector");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "Wpf48 to end at Stop");
        }
        finally
        {
            LiveApp.FrameworkInspectorsIn = null;
            TestFolders.Delete(broken);
        }
    }

    /// <summary>Debugs a net48 app to its window's loading: its window is read as this, the local the step makes holds the bits it
    /// runs with, and once it goes on the Live Visual Tree shows its button, going to where its code or XAML made it. Run
    /// alone, the tree says to start it with Debug.</summary>
    private static void AppStops(MainWindow window, string app, int bits)
    {
        string code = app == "Forms48" ? "Forms48/Program.cs" : "Wpf48/MainWindow.xaml.cs";
        Stopped(window, app, code, "int loaded = ");
        Ui.WaitFor(() => Row(window, "this") is not null, () => $"the window as this: {window.Debugger.Output()}");
        string type = app == "Forms48" ? "System.Windows.Forms.Form" : "System.Windows.Window";
        foreach ((string asked, string answer) in ((string, string)[])[($"typeof({type}).FullName", $"\"{type}\""), ($"(({type})(object)this).Name", "\"\"")])
        {
            Assert.Equal(answer, Ui.Await(window.Debugger.Session!.EvaluateAsync(asked, (LiveFrame)window.BottomPanel.Debug.SelectedFrame!, EvaluateContexts.Watch), asked).Result);
        }
        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => Row(window, "loaded")?.Value == $"{bits}", () => $"{app} to run with {bits} bits, where Variables shows {Row(window, "loaded")?.Value ?? "none"}");
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Running, $"{app} to go on");
        Assert.Equal(DebuggerWords.RecorderNetFramework.Shown, window.BottomPanel.Debug.TimelineEmpty().Shown);
        LiveTreeView tree = window.LiveTree;
        Assert.True(window.Perform(AppActions.ShowLiveTree), $"The Live Visual Tree did not show: {Ui.Said(window)}");
        Ui.WaitFor(() => tree.Rows.Any(r => r.Element is { Type: "Button", Name: "Go" }),
            () => $"the Live Visual Tree to show {app}'s button, where it says {tree.PlaceholderText} over {string.Join(", ", tree.Rows.Select(r => $"{r.Element.Type}#{r.Element.Name}"))}; the app is {window.LiveApp?.State} ({window.LiveApp?.Problem?.English})\n{window.Debugger.Output()}", TimeSpan.FromMinutes(1));
        tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == "Go");
        Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Go", "the button's details");
        Assert.Contains(window.LiveDetails.Details!.Properties, p => p.Name == (app == "Forms48" ? "Text" : "Content") && p.Value.Contains("Press", StringComparison.Ordinal));
        if (app == "Wpf48")
        {
            Ui.Click(window.LiveDetails.GoToSource!);
            Assert.Equal(PathNames.Canonical(Path.Combine(window.Folder!, "Wpf48", "MainWindow.xaml")), window.EditorArea.Active?.Path);
        }
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, $"{app} to end at Stop");
    }

    /// <summary>What the debugger does in a program, held in each kind of project alike (#3700): a console program, a Windows Forms and a WPF app,
    /// and a test.</summary>
    private static void WorksInEach(MainWindow window, int bits)
    {
        RunConfiguration asks = Assert.Single(window.Configurations, c => c.Name == "Ask48");
        window.SetConfigurations([.. window.Configurations.Where(c => c.Name != "Works48"), new RunConfiguration { Name = "Works48", Project = asks.Project, Arguments = "works" }], "Works48");
        foreach (string app in (string[])["Works48", "Forms48", "Wpf48", "Tests48"])
        {
            Flow.Step($"{app}, {bits}-bit, stops where a condition holds, its stack and values read, one set, stepped, an exception stopped at and its Debug and Trace lines read", () => Works(window, app, bits));
        }
    }

    private static void Works(MainWindow window, string app, int bits)
    {
        BreakpointStore breakpoints = window.Debugger.Breakpoints;
        breakpoints.Clear();
        string path = Path.Combine(window.Folder!, app == "Works48" ? "Ask48" : app, "Work.cs");
        int counted = LineOf(path, "// counted");
        breakpoints.SetCondition(breakpoints.Set(path, counted), "given == 2 && sum > given", null);
        DebugSession? before = window.Debugger.Session;
        Task<Words?>? tested = null;
        if (app == "Tests48")
        {
            Ui.WaitFor(() => window.Tests.Tree.Methods.Any(m => m.Name == "Adds"), () => $"the net48 test read from its code: {Ui.Said(window)}");
            tested = window.Tests.RunAsync(window.Folder!, debug: true);
        }
        else
        {
            Assert.True(window.SelectConfiguration(app));
            Ui.Launched(window, window.DebugAsync(), $"Debug of {app}", TimeSpan.FromMinutes(4));
        }
        DebugModel view = window.BottomPanel.Debug;
        PausesWhere(() => Row(window, "given") is { Value: "2" } && window.EditorArea.CodeEditor.LineMarks.Contains(new LineMark(counted, LineMarkKind.ExecutionPoint)), "where its condition holds");
        Assert.Equal($"{2 * bits / 8}", Row(window, "sum")?.Value);
        Assert.Contains(view.Frames, frame => frame.Name.Contains("Go", StringComparison.Ordinal));
        const string Asked = "Twice(given) + sum * 10";
        Assert.Equal($"{4 + 20 * bits / 8}", Ui.Await(window.Debugger.Session!.EvaluateAsync(Asked, (LiveFrame)view.SelectedFrame!, EvaluateContexts.Watch), Asked).Result);
        Assert.True(Ui.Await(window.Debugger.SetValue(Row(window, "sum")!, "40"), "the value to be set"), $"sum could not be set: {Ui.Said(window)}");
        Ui.WaitFor(() => Row(window, "sum") is { Value: "40" }, "the value set, in Variables");
        VariableNode kept = Row(window, "kept")!;
        Ui.Await(view.Tree.Expand(kept), "kept's members");
        DataWatchOffer watched = Ui.Await(window.Debugger.DataWatchAsync(kept.Children!.First(c => c.Name == "Last")), "what a data breakpoint is offered with");
        Words? unwatched = RuntimeInformation.OSArchitecture == Architecture.X64 ? DebuggerWords.NetFrameworkWatchesNoData : window.Debugger.Session!.DataBreakpointsUnavailable;
        Assert.True(unwatched is not null && watched.WhyNot?.English == unwatched.English, $"A data breakpoint is offered with {watched.WhyNot?.English ?? "no refusal"}");

        Ui.Run(window, AppActions.StepInto);
        PausesWhere(() => Row(window, "sum") is null && Row(window, "given") is { Value: "2" }, "in the method stepped into");
        Ui.Run(window, AppActions.StepOut);
        PausesWhere(() => Row(window, "sum") is not null, "back in the method that called it");
        Ui.Run(window, AppActions.StepOver);
        PausesWhere(() => Row(window, "sum") is { Value: "44" }, "with the value set added to");

        breakpoints.Clear();
        ExceptionBreakpoint thrown = breakpoints.AddException("System.InvalidOperationException");
        Ui.Run(window, AppActions.Resume);
        PausesWhere(() => window.Debugger.Stop?.Exception == "InvalidOperationException: turn 2", "at the exception as it is thrown");
        string output = window.Debugger.Output().ToString();
        Assert.True(output.Contains("traced 44", StringComparison.Ordinal) && output.Contains("debugged 44", StringComparison.Ordinal), $"Its Trace and Debug lines aren't both in its tab: {output}");
        breakpoints.Remove(thrown);
        Ui.Run(window, AppActions.Resume);
        if (tested is not null)
        {
            Ui.Await(tested, "the debugged test's run", TimeSpan.FromMinutes(2));
            Assert.All(window.Tests.Tree.Methods.Where(m => m.Name == "Adds"), m => Assert.Equal(TestState.Passed, m.State));
            return;
        }
        Ui.WaitFor(() => window.Debugger.Session?.State != DebugState.Paused, $"{app} to go on");
        if (app != "Works48")
        {
            Ui.Run(window, AppActions.Stop);
        }
        Ui.WaitFor(() => !window.Debugger.IsDebugging, $"{app} to end");

        void PausesWhere(Func<bool> stands, string where)
        {
            bool ended = false;
            Ui.WaitFor(() => (ended = window.Debugger.Session is { State: DebugState.Ended } session && session != before) || window.Debugger.Session?.State == DebugState.Paused && stands(), Where, TimeSpan.FromMinutes(4));
            Assert.False(ended, Where());

            string Where() => $"{app} to stop {where}, where it is {window.Debugger.Session?.State} with {string.Join(", ", view.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value}"))}, "
                + $"{window.Debugger.Stop?.Exception ?? "no exception"}: {Ui.Said(window)}\n{window.Debugger.Output()}";
        }
    }

    /// <summary>Debugs the net48 test: it stops, its local holding the bits its host runs with, and passes once resumed.</summary>
    private static void TestStops(MainWindow window, int bits)
    {
        string path = Path.Combine(window.Folder!, "Tests48", "SumTests.cs");
        window.Debugger.Breakpoints.Toggle(path, LineOf(path, "int sum = "));
        Ui.WaitFor(() => window.Tests.Tree.Methods.Any(m => m.Name == "Adds"), () => $"the net48 test read from its code: {Ui.Said(window)}");
        Task<Words?> tested = window.Tests.RunAsync(window.Folder!, debug: true);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused || tested.IsCompleted, () => $"the test to stop: {window.Debugger.Output()}", TimeSpan.FromMinutes(4));
        Assert.True(window.Debugger.Session?.State == DebugState.Paused, $"The debugged net48 test never stopped: {(tested.IsCompletedSuccessfully ? tested.Result?.English : tested.Status.ToString())}");
        Ui.WaitFor(() => Row(window, "bits")?.Value == $"{bits}", () => $"the test to run with {bits} bits, where Variables shows {Row(window, "bits")?.Value ?? "none"}");
        Ui.Run(window, AppActions.Resume);
        Words? said = Ui.Await(tested, "the debugged test's run", TimeSpan.FromMinutes(2));
        Assert.All(window.Tests.Tree.Methods.Where(m => m.Name == "Adds"), m => Assert.True(m.State == TestState.Passed,
            $"The debugged net48 test is {m.State}, not passed: {m.Details}\n{said?.English}\n{window.Debugger.Output()}"));
    }

    /// <summary>Debugs a configuration with one breakpoint, on the line of a file holding <paramref name="code"/>, until it stops there.</summary>
    private static void Stopped(MainWindow window, string configuration, string file, string code)
    {
        string path = Path.Combine(window.Folder!, file);
        int line = LineOf(path, code);
        window.Debugger.Breakpoints.Toggle(path, line);
        Assert.True(window.SelectConfiguration(configuration));
        Ui.Launched(window, window.DebugAsync(), $"Debug of {configuration}", TimeSpan.FromMinutes(4));
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.EditorArea.CodeEditor.LineMarks.Contains(new LineMark(line, LineMarkKind.ExecutionPoint)),
            () => $"{configuration} to stop on line {line + 1}: {Ui.Said(window)}\n{window.Debugger.Output()}", TimeSpan.FromMinutes(2));
    }

    private static int LineOf(string path, string code) => Array.FindIndex(File.ReadAllLines(path), line => line.Contains(code, StringComparison.Ordinal));

    /// <summary>A row of the stopped frame's own in Variables; null before it is shown.</summary>
    private static VariableNode? Row(MainWindow window, string name) => window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Depth == 0 && r.Name == name);

    private static List<string> Lines(TerminalRun run) => [.. run.Session.Screen.Lines.Select(l => l.Text().TrimEnd())];

    /// <summary>A folder of net48 programs to debug: a console one that traces, or asks its terminal, a Windows Forms and a WPF
    /// app that stay open, a Visual Basic one, and an xUnit test, the C# ones each with a method that works; the console program, the Forms app
    /// and the test built as <paramref name="built"/> says, the WPF app as <paramref name="wpf"/> does.</summary>
    private static string Debugged(string built = "", string wpf = "")
    {
        string folder = PathNames.Canonical(TestFolders.Create("netfx-debug-"));
        TestFolders.Write(folder, "Ask48/Ask48.csproj", Project("<OutputType>Exe</OutputType>", built));
        TestFolders.Write(folder, "Ask48/Program.cs", """
            #define TRACE
            internal static class Program
            {
                private static int Main(string[] args)
                {
                    if (args.Length == 1 && args[0] == "works")
                    {
                        Work.Go();
                        return 0;
                    }
                    string asked = "name";
                    System.Diagnostics.Trace.WriteLine("traced " + asked);
                    int sum = Twice(Once(asked.Length));
                    if (args.Length == 0)
                    {
                        return 0;
                    }
                    System.Console.WriteLine(asked + "?");
                    System.Console.WriteLine("hello " + System.Console.ReadLine());
                    return sum - 7;
                }

                private static int Once(int given)
                {
                    return given + 1;
                }

                private static int Twice(int given)
                {
                    return given * 2;
                }
            }

            """);
        TestFolders.Write(folder, "Forms48/Forms48.csproj", Project("<OutputType>WinExe</OutputType>", "<UseWindowsForms>true</UseWindowsForms>", built));
        TestFolders.Write(folder, "Forms48/Program.cs", """
            using System;
            using System.Windows.Forms;

            internal sealed class MainForm : Form
            {
                protected override void OnLoad(EventArgs e)
                {
                    Controls.Add(new Button { Name = "Go", Text = "Press" });
                    int loaded = IntPtr.Size * 8;
                    Text = "net" + loaded;
                    Work.Go();
                    base.OnLoad(e);
                }

                [STAThread]
                private static void Main() => Application.Run(new MainForm());
            }

            """);
        TestFolders.Write(folder, "Wpf48/Wpf48.csproj", Project("<OutputType>WinExe</OutputType>", "<UseWPF>true</UseWPF>", wpf));
        TestFolders.Write(folder, "Wpf48/App.xaml", """
            <Application x:Class="Wpf48.App" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" StartupUri="MainWindow.xaml" />

            """);
        TestFolders.Write(folder, "Wpf48/App.xaml.cs", "namespace Wpf48\n{\n    public partial class App : System.Windows.Application\n    {\n    }\n}\n");
        TestFolders.Write(folder, "Wpf48/MainWindow.xaml", """
            <Window x:Class="Wpf48.MainWindow" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Title="Wpf48" Width="300" Height="200" Loaded="OnLoaded">
                <Button x:Name="Go" Content="Press" />
            </Window>

            """);
        TestFolders.Write(folder, "Wpf48/MainWindow.xaml.cs", """
            namespace Wpf48
            {
                public partial class MainWindow : System.Windows.Window
                {
                    public MainWindow() => InitializeComponent();

                    private void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
                    {
                        int loaded = System.IntPtr.Size * 8;
                        Title = "net" + loaded;
                        Work.Go();
                    }
                }
            }

            """);
        TestFolders.Write(folder, "Tests48/Tests48.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n"
            + $"    {built}\n  </PropertyGroup>\n  <ItemGroup>\n"
            + $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n"
            + $"    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n"
            + $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n</Project>\n");
        TestFolders.Write(folder, "Tests48/SumTests.cs", "using Xunit;\n\npublic class SumTests\n{\n    [Fact]\n    public void Adds()\n    {\n        int bits = System.IntPtr.Size * 8;\n        int sum = 2 + 2;\n        Work.Go();\n        Assert.Equal(4, sum);\n        Assert.True(bits > 0);\n    }\n}\n");
        foreach (string each in (string[])["Ask48", "Forms48", "Wpf48", "Tests48"])
        {
            TestFolders.Write(folder, $"{each}/Work.cs", """
                using System;
                using System.Diagnostics;

                internal static class Work
                {
                    internal static void Go()
                    {
                        for (int turn = 1; turn <= 3; turn++)
                        {
                            Counted(turn);
                        }
                    }

                    private static int Counted(int given)
                    {
                        Kept kept = new Kept { Last = given };
                        int sum = kept.Last * IntPtr.Size;
                        sum += Twice(given); // counted
                        Trace.WriteLine("traced " + sum);
                        Debug.WriteLine("debugged " + sum);
                        try { throw new InvalidOperationException("turn " + given); }
                        catch (InvalidOperationException) { }
                        return sum;
                    }

                    private static int Twice(int given)
                    {
                        return given * 2;
                    }

                    private sealed class Kept
                    {
                        public int Last;
                    }
                }

                """);
        }
        TestFolders.Write(folder, "Till48/Till48.vbproj", Project("<OutputType>Exe</OutputType>", "<DebugType>full</DebugType>"));
        TestFolders.Write(folder, "Till48/Program.vb", """
            Module Program
                Sub Main()
                    Dim amount As Integer = 3
                    Dim raise As Action = Sub() amount += 1
                    raise()
                    Console.WriteLine(amount) ' in a method
                    LaterAsync("abc").Wait()
                End Sub

                Async Function LaterAsync(name As String) As System.Threading.Tasks.Task(Of Integer)
                    Dim before As Integer = name.Length
                    Await System.Threading.Tasks.Task.Delay(1)
                    Return before ' past an await
                End Function
            End Module

            """);
        TestFolders.Write(folder, "Debugged.slnx", "<Solution>\n  <Project Path=\"Ask48/Ask48.csproj\" />\n  <Project Path=\"Till48/Till48.vbproj\" />\n  <Project Path=\"Forms48/Forms48.csproj\" />\n"
            + "  <Project Path=\"Tests48/Tests48.csproj\" />\n  <Project Path=\"Wpf48/Wpf48.csproj\" />\n</Solution>\n");
        return folder;

        static string Project(params string[] properties) =>
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n    {string.Join("\n    ", properties)}\n  </PropertyGroup>\n</Project>\n";
    }

    /// <summary>Off Windows the solution compiles, its net48 targets too, the net48 program's Run greys saying .NET Framework
    /// runs only on Windows and is refused before anything builds, Debug's tip says it compiles here and is debugged on
    /// Windows, and Run All Tests finds the net48 tests' assemblies but runs none of them, saying why where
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
            // Debug and Profile say the one refusal alike.
            Words undebugged = Refusals.NetFrameworkDebuggedOnWindows("Console48", "net48");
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
