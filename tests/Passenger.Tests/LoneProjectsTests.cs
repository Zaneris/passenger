using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Testing;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A Visual Basic or an F# project no solution names, as <c>dotnet new</c> leaves one, opened by its folder and by
/// its own file: it has its configuration, builds, runs and has its language server's help, as a C# project opened so has.</summary>
public sealed class LoneProjectsTests
{
    private const string Till = """
        Public Class Till
            Private ReadOnly amounts As New List(Of Integer)

            Public Function Add(amount As Integer) As Integer
                amounts.Add(amount)
                Return amounts.Sum() ' stop
            End Function
        End Class

        Module Program
            Sub Main(args As String())
                Console.WriteLine("Total: " & New Till().Add(4))
            End Sub
        End Module

        """;

    [AvaloniaFact]
    public void A_Visual_Basic_project_with_no_solution_opens_as_its_project()
    {
        string project = Project("Till.vbproj", string.Empty, "Program.vb", Till);
        string file = Path.Combine(Path.GetDirectoryName(project)!, "Program.vb");
        Opened(Path.GetDirectoryName(project)!, project, window =>
        {
            Flow.Step("Visual Basic's project opened by its folder runs", () => Runs(window));
            Flow.Step("a member completes after Me and a mistake is marked", () =>
            {
                Assert.Null(window.OpenFile(file));
                Ui.Settle();
                OpenDocument program = window.EditorArea.Active!;
                Ui.WaitFor(() => window.Session.CSharp?.For(program) is CSharpDocument { Contexts.Count: > 0 }, "Program.vb in its project at the language server", Server);
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "amounts.Add(amount)");
                Ui.Press(window, "ENTER");
                window.KeyTextInput("Me");
                window.KeyTextInput(".");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("amounts"), () => $"the class's own members after Me, among {string.Join(", ", window.Assist.CompletionLabels)}", Server);
                window.KeyTextInput("missing()");
                Ui.WaitFor(() => program.Markers.Any(m => m.Kind == MarkerKind.Error && m.Message.Contains("missing", StringComparison.Ordinal)), "the call of no member marked", Server);
            });
        });
        TestFolders.Write(Path.GetDirectoryName(project)!, "Program.vb", Till);
        Opened(project, project, window => Flow.Step("opened by its own file it is debugged", () =>
        {
            Assert.Null(window.OpenFile(file));
            window.Debugger.Breakpoints.Toggle(file, DebuggerTests.LineIn(file, "' stop"));
            DebuggerTests.StartDebugging(window);
            DebuggerTests.WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Tree.Rows.Any(r => r is { Name: "amount", Value: "4" }), "the stop in Add");
        }));
    }

    [AvaloniaFact]
    public void A_Visual_Basic_test_project_with_no_solution_runs_its_tests()
    {
        string folder = PathNames.Canonical(TestFolders.Create("lone-tests-"));
        TestFolders.Write(folder, "SumTests.vb", "Imports Xunit\n\nPublic Class SumTests\n    <Fact>\n    Public Sub Adds()\n        Assert.Equal(4, 2 + 2)\n    End Sub\nEnd Class\n");
        string project = TestFolders.Write(folder, "Till.vbproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n"
            + $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n"
            + $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n</Project>\n");
        Restore.Run(project);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.WorkspaceModel?.ProjectFile == project && window.Projects.Any(p => p.IsTestProject), "the project read as a test project");
            Words? said = Ui.Await(window.Tests.RunAsync(folder), "Run All Tests", TimeSpan.FromMinutes(4));
            Assert.True(window.Tests.Tree.Methods.Any(m => m is { Name: "Adds", State: TestState.Passed }),
                $"The test did not run and pass: {string.Join(", ", window.Tests.Tree.Methods.Select(m => $"{m.Name} {m.State}"))}; {said?.English}");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void An_FSharp_project_with_no_solution_opens_as_its_project()
    {
        string project = Project("Till.fsproj", "<ItemGroup><Compile Include=\"Program.fs\" /></ItemGroup>", "Program.fs", "let total = 4\nprintfn \"Total: %d\" total\n");
        string folder = Path.GetDirectoryName(project)!;
        foreach (string named in (string[])[folder, project])
        {
            Opened(named, project, window =>
            {
                Flow.Step($"F#'s project opened by {(named == folder ? "its folder" : "its own file")} runs", () => Runs(window));
                Flow.Step("a mistake is marked", () =>
                {
                    Assert.Null(window.OpenFile(Path.Combine(folder, "Program.fs")));
                    Ui.Settle();
                    OpenDocument program = window.EditorArea.Active!;
                    Ui.WaitFor(() => window.Session.Web?.For(program) is { Lsp: not null }, "F#'s language server serving Program.fs", Server);
                    Ui.PlaceAfter(window.EditorArea.CodeEditor, "let total = 4");
                    window.KeyTextInput(" + \"four\"");
                    Ui.WaitFor(() => program.Markers.Any(m => m.Kind == MarkerKind.Error), "the text added to a number marked", Server);
                });
            });
            TestFolders.Write(folder, "Program.fs", "let total = 4\nprintfn \"Total: %d\" total\n");
        }
    }

    private static TimeSpan Server => TimeSpan.FromMinutes(2);

    /// <summary>Opens a window on what is named, which is the project's: its one configuration chosen, Run and Debug lit.</summary>
    private static void Opened(string named, string project, Action<MainWindow> then)
    {
        MainWindow window = Ui.OpenFolder(named, autosaves: false);
        try
        {
            Flow.Step($"{Path.GetFileName(named)} opens as its project, its configuration chosen and Run and Debug lit", () =>
            {
                Assert.Equal(project, window.WorkspaceModel?.ProjectFile);
                Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Till"), () => $"the project's configuration, among {string.Join(", ", window.Configurations.Select(c => c.Name))}");
                foreach (string start in (string[])[AppActions.RunProgram, AppActions.Debug, AppActions.Build])
                {
                    Ui.WaitFor(() => window.Actions.WhyNot(start, window.Actions.Context()) is null, () => $"{start} to be lit, where it is greyed: {window.Actions.WhyNot(start, window.Actions.Context())?.English}");
                }
            });
            then(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static void Runs(MainWindow window)
    {
        Ui.Launched(window, window.RunAsync(), "the project's build and run", TimeSpan.FromMinutes(4));
        Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the program to end", TimeSpan.FromMinutes(1));
        Assert.Contains("Total: 4", window.BottomPanel.Run.Document.Snapshot.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A console project alone in a folder of its own, restored.</summary>
    private static string Project(string name, string items, string file, string code)
    {
        string folder = PathNames.Canonical(TestFolders.Create("lone-project-"));
        TestFolders.Write(folder, file, code);
        string project = TestFolders.Write(folder, name, $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  {items}\n</Project>\n");
        Restore.Run(project);
        return project;
    }
}
