using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A package that doesn't say it works with native AOT is marked, quietly, at its reference and in the NuGet
/// window, in a project held to AOT alone; one that says so, and a project for neither, have nothing.</summary>
public sealed class UnstatedPackagesTests : IDisposable
{
    private const string Silent = "Passenger.Silent", Stating = "Passenger.Stating", Bringing = "Passenger.Bringing", Brought = "Passenger.Brought";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("unstated-"));

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void A_package_that_does_not_say_it_works_with_aot_is_marked_quietly_in_a_project_for_aot_alone()
    {
        TestProjects.NeedsOwnFeedPacks();
        WriteFeed();
        // The analyzers' package isn't in this feed: what the project is for is said to its evaluation, not to its restore.
        string app = Write("App", "<IsAotCompatible Condition=\"'$(MSBuildRestoreSessionId)' == ''\">true</IsAotCompatible>");
        string plain = Write("Plain", "");
        TestFolders.Write(folder, "Both.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Plain/Plain.csproj\" />\n</Solution>\n");
        Ui.Await(Restore.RunAsync(Path.Combine(folder, "Both.slnx")), "the solution's restore");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Flow.Step("its reference has a quiet mark, as has that of what brings it in, and no warning is counted", () =>
            {
                UnstatedPackage silent = new(app, Silent, "1.0.0", [], ForAot: true);
                OpenDocument project = Opened(window, app);
                Ui.WaitFor(() => project.Markers.Count(m => m.Kind == MarkerKind.Info) == 2, () => $"two references marked, not [{string.Join("; ", project.Markers.Select(m => $"{m.Kind} {m.Message}"))}]");
                string text = project.Text.Snapshot.ToString();
                Assert.Equal([(Silent, silent.Said.English), (Bringing, UnstatedPackage.ByReference([silent with { Id = Brought, BroughtBy = [Bringing] }]).Single().Said.English)],
                    project.Markers.OrderBy(m => m.Range.Start).Select(m => (text.Substring(m.Range.Start, m.Range.Length), m.Message)));
                Assert.DoesNotContain(window.BottomPanel.Problems.ToolsetProblems, p => p.Message.Contains(Silent, StringComparison.Ordinal));
            });
            Flow.Step("a project for neither says nothing of the same packages", () =>
            {
                OpenDocument project = Opened(window, plain);
                Ui.Landed(() => window.Session.UnstatedPackages.Looked.IsCompleted, "what the packages leave unsaid to be read");
                Assert.Empty(project.Markers);
                Assert.All(window.Session.UnstatedPackages.Now, p => Assert.Equal(app, p.Project));
            });
            Flow.Step("the NuGet window's row has it, and the row of one that says so has not", () =>
            {
                Ui.Run(window, AppActions.ShowNuGet);
                Ui.WaitFor(() => window.NuGet.Rows.Any(r => r.Id == Silent && r.Unstated is not null), () => $"{Silent}'s row to say it, among {string.Join(", ", window.NuGet.Rows.Select(r => $"{r.Id} {r.Unstated?.Id}"))}");
                Assert.Null(window.NuGet.Rows.Single(r => r.Id == Stating).Unstated);
                string tag = App.ToolWindows.ToolWindowWords.AotUnstatedTag.Shown;
                Ui.WaitFor(() => window.NuGet.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == tag && t.IsEffectivelyVisible) == 1, "its row alone tagged, of those the projects reference");
            });
        }
        finally
        {
            window.Close();
        }
    }

    private static OpenDocument Opened(MainWindow window, string path)
    {
        window.OpenFile(path);
        Ui.Settle();
        return window.EditorArea.Active!;
    }

    private void WriteFeed()
    {
        string feed = Directory.CreateDirectory(Path.Combine(folder, "feed")).FullName;
        // .NET's own assemblies say they work with AOT; Passenger's says nothing.
        File.WriteAllBytes(Path.Combine(feed, $"{Silent}.1.0.0.nupkg"), StandInFeed.Package(Silent, "1.0.0", library: typeof(PathNames).Assembly.Location));
        File.WriteAllBytes(Path.Combine(feed, $"{Stating}.1.0.0.nupkg"), StandInFeed.Package(Stating, "1.0.0", library: typeof(System.Text.Json.JsonSerializer).Assembly.Location));
        File.WriteAllBytes(Path.Combine(feed, $"{Bringing}.1.0.0.nupkg"), StandInFeed.Package(Bringing, "1.0.0", library: typeof(System.Text.Json.JsonSerializer).Assembly.Location, dependencies: [(Brought, "1.0.0")]));
        File.WriteAllBytes(Path.Combine(feed, $"{Brought}.1.0.0.nupkg"), StandInFeed.Package(Brought, "1.0.0", library: typeof(Text.TextSnapshot).Assembly.Location));
        File.WriteAllText(Path.Combine(folder, "nuget.config"),
            "<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"local\" value=\"feed\" />\n  </packageSources>\n"
            + "  <config>\n    <add key=\"globalPackagesFolder\" value=\"packages\" />\n  </config>\n</configuration>\n");
    }

    private string Write(string name, string properties)
    {
        string framework = $"net{Environment.Version.Major}.0";
        TestFolders.Write(folder, $"{name}/Program.cs", "System.Console.WriteLine();\n");
        return TestFolders.Write(folder, $"{name}/{name}.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{framework}</TargetFramework>\n    {properties}\n  </PropertyGroup>\n"
            + $"  <ItemGroup>\n    <PackageReference Include=\"{Silent}\" Version=\"1.0.0\" />\n    <PackageReference Include=\"{Stating}\" Version=\"1.0.0\" />\n    <PackageReference Include=\"{Bringing}\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n");
    }
}
