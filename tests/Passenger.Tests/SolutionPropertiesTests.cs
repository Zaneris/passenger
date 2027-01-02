using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>What a project's post-build steps and imports are told of the solution (#4350): a build by project gives each project the five
/// properties MSBuild's own build of the solution gives it, so that a step that copies into the solution's folder does, whichever build runs it.</summary>
public sealed class SolutionPropertiesTests
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("solution-given-"));

    /// <summary>The solution's folder, whose name has a space, as the folders of old solutions do.</summary>
    private string Work => Path.Combine(folder, "My Work");

    /// <summary>A project that appends what it is given to a file of its own once it is built, its step's text in quotes as people write it.</summary>
    private void Written(string name, string project) => TestFolders.Write(Work, $"{name}/{name}.csproj", project.Replace("</Project>", """
          <Target Name="Record" AfterTargets="Build">
            <WriteLinesToFile File="$(MSBuildProjectDirectory)/given.txt" Lines="$(SolutionDir)|$(SolutionPath)|$(SolutionFileName)|$(SolutionName)|$(SolutionExt)" />
            <Exec Command="echo built&gt; &quot;$(SolutionDir)$(MSBuildProjectName).txt&quot;" Condition="'$(SolutionDir)' != '' And '$(SolutionDir)' != '*Undefined*'" />
          </Target>
        </Project>
        """, StringComparison.Ordinal));

    /// <summary>What each build of a project since was given, which is then forgotten, with what its step wrote.</summary>
    private string[] Given(string name)
    {
        string file = Path.Combine(Work, name, "given.txt");
        string[] lines = File.Exists(file) ? File.ReadAllLines(file) : [];
        File.Delete(file);
        File.Delete(Path.Combine(Work, name + ".txt"));
        return lines;
    }

    [AvaloniaFact]
    public void A_build_by_project_gives_what_the_solutions_build_gives()
    {
        Written("Lib", TestProjects.Library());
        string code = TestFolders.Write(Work, "Lib/Said.cs", "namespace Lib;\n\npublic static class Said\n{\n    public const string Words = \"said\";\n}\n");
        Written("App", TestProjects.Console().With("  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(Work, "App/Program.cs", "System.Console.WriteLine(Lib.Said.Words);\n");
        Written("Tool", TestProjects.Console());
        TestFolders.Write(Work, "Tool/Program.cs", "System.Console.WriteLine(1);\n");
        TestFolders.Write(Work, "Plain/Plain.csproj", TestProjects.Console());
        TestFolders.Write(Work, "Plain/Program.cs", "System.Console.WriteLine(3);\n");
        string alone = TestFolders.Write(Work, "Alone.slnx", "<Solution>\n  <Project Path=\"Plain/Plain.csproj\" />\n</Solution>\n");
        string solution = TestFolders.Write(Work, "Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n  <Project Path=\"Tool/Tool.csproj\" />\n</Solution>\n");
        string filter = TestFolders.Write(Work, "Some.slnf", "{ \"solution\": { \"path\": \"Shop.slnx\", \"projects\": [ \"App/App.csproj\", \"Lib/Lib.csproj\" ] } }");
        string whole = string.Empty;
        InWindow(solution, window =>
        {
            Flow.Step("the solution's build says what each project is given", () =>
            {
                Succeeds(Ui.Await(window.BuildAsync(), "the solution's build", TimeSpan.FromMinutes(4)));
                whole = Assert.Single(Given("App"));
                Assert.Equal($"{Work}{Path.DirectorySeparatorChar}|{solution}|Shop.slnx|Shop|.slnx", whole);
                Assert.Equal(whole, Assert.Single(Given("Lib")));
            });
            Flow.Step("Run after a change gives the program and what it references the same", () =>
            {
                TestFolders.Write(Work, "Lib/Said.cs", File.ReadAllText(code).Replace("said", "told", StringComparison.Ordinal));
                Runs(window);
                Assert.True(File.Exists(Path.Combine(Work, "App.txt")) && File.Exists(Path.Combine(Work, "Lib.txt")), "A step that writes into the solution's folder wrote elsewhere");
                Assert.Equal([whole], Given("App"));
                Assert.Equal([whole], Given("Lib"));
            });
            Flow.Step("projects built side by side are given the same", () =>
            {
                TestFolders.Write(Work, "Lib/Said.cs", File.ReadAllText(code).Replace("told", "heard", StringComparison.Ordinal));
                TestFolders.Write(Work, "Tool/Program.cs", "System.Console.WriteLine(2);\n");
                Succeeds(Ui.Await(window.Builds.BuildTestsAsync([.. ((string[])["App", "Tool"]).Select(n => Path.Combine(Work, n, n + ".csproj"))], TestContext.Current.CancellationToken), "the build of two", TimeSpan.FromMinutes(4)));
                Assert.All((string[])["App", "Tool", "Lib"], n => Assert.Equal([whole], Given(n).Distinct()));
            });
            Flow.Step("a publish gives the same, and says none of it in its command", () =>
            {
                PublishRequest request = new(Path.Combine(Work, "App", "App.csproj"), null) { Folder = Path.Combine(folder, "Out") };
                Succeeds(Ui.Await(window.Builds.PublishAsync(request, TestContext.Current.CancellationToken), "the publish", TimeSpan.FromMinutes(4)));
                Assert.Equal([whole], Given("App"));
                Assert.Equal([whole], Given("Lib"));
                Assert.DoesNotContain(MSBuildNames.SolutionDir, string.Join(' ', request.Arguments(false)), StringComparison.Ordinal);
            });
        });
        InWindow(filter, window => Flow.Step("a filter's projects are given its solution's", () =>
        {
            TestFolders.Write(Work, "Lib/Said.cs", File.ReadAllText(code).Replace("heard", "read", StringComparison.Ordinal));
            Runs(window);
            Assert.Equal([whole], Given("App"));
        }));
        InWindow(alone, window => Flow.Step("a program with no step of its own, started again with nothing changed, is not built again", () =>
        {
            Runs(window);
            Runs(window);
            Assert.Contains(BuildWords.UpToDate("Plain").Shown, window.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);
        }));
        InWindow(Path.Combine(Work, "App", "App.csproj"), window => Flow.Step("a project opened without a solution is given none", () =>
        {
            TestFolders.Write(Work, "App/Program.cs", "System.Console.WriteLine(Lib.Said.Words + 1);\n");
            Runs(window);
            Assert.All(Assert.Single(Given("App")).Split('|'), value => Assert.True(value is "" or "*Undefined*", value));
        }));
    }

    private static void InWindow(string opened, Action<MainWindow> then)
    {
        MainWindow window = Ui.OpenFolder(opened, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects.Count > 0 && window.Projects.All(p => p.IsEvaluated) && window.Session.Configurations.Chosen is not null, "the projects to be read", TimeSpan.FromMinutes(2));
            then(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static void Runs(MainWindow window)
    {
        Ui.Launched(window, window.RunAsync(), "the program", TimeSpan.FromMinutes(3));
        Ui.WaitFor(() => !window.IsRunning, "the program to end", TimeSpan.FromMinutes(1));
    }

    private static void Succeeds(BuildOutcome built) => Assert.True(built.Succeeded, $"{built.Message.English}\n{string.Join('\n', built.Output)}");
}
