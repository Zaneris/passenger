using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Testing;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>.NET Framework projects beside .NET's: a net48 console program, a net48 Windows Forms app, a library of net48
/// and .NET's, and net48 xUnit and NUnit tests. The debugger and its tools never take a net48 program, saying why in one
/// refusal, while the library's net48 can be chosen; on Windows the solution builds, its program runs and its tests pass, and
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
