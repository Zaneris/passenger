using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Packages;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The versions in Directory.Packages.props no project references (#3769), taken out from the NuGet window: all of
/// them once the person agreed, one from its own line, and a package's with its last reference, each one command of Undo
/// that leaves every other character of the file; one a project the solution leaves out still names stays.</summary>
public sealed class UnreferencedVersionsTests : IDisposable
{
    private const string Kept = "<Project>\n  <!-- Versions, by area -->\n  <PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>\n\n"
        + "  <ItemGroup>\n    <!-- Shared -->\n    <PackageVersion Include=\"Passenger.Sample\" Version=\"1.0.0\" />\n\n";
    private const string Held = "    <PackageVersion Include=\"Passenger.Held\" Version=\"1.0.0\" />\n";
    private const string Alone = "    <PackageVersion Include=\"Passenger.Alone\" Version=\"1.0.0\" />\n";
    private const string Unused = "    <PackageVersion Include=\"Passenger.Unused\" Version=\"1.0.0\" /> <!-- why -->\n";
    private const string End = "  </ItemGroup>\n</Project>";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("unreferenced-"));
    private readonly string props;

    public UnreferencedVersionsTests()
    {
        props = Path.Combine(folder, "Directory.Packages.props");
        string feed = Directory.CreateDirectory(Path.Combine(folder, "feed")).FullName;
        foreach (string id in (string[])["Passenger.Sample", "Passenger.Held", "Passenger.Alone", "Passenger.Unused"])
        {
            File.WriteAllBytes(Path.Combine(feed, $"{id}.1.0.0.nupkg"), StandInFeed.Package(id, "1.0.0"));
        }
        File.WriteAllText(Path.Combine(folder, "nuget.config"), "<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"local\" value=\"feed\" />\n  </packageSources>\n"
            + "  <config>\n    <add key=\"globalPackagesFolder\" value=\"packages\" />\n  </config>\n</configuration>\n");
        File.WriteAllText(props, Kept + Held + Alone + Unused + End);
        string sample = "  <ItemGroup>\n    <PackageReference Include=\"Passenger.Sample\" />\n  </ItemGroup>\n";
        TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library().With(sample));
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Library().With(sample));
        TestFolders.Write(folder, "Tools/Tools.csproj", TestProjects.Library().With("  <ItemGroup>\n    <PackageReference Include=\"Passenger.Held\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Lib/Lib.csproj\" />\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");
    }

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Versions_nothing_references_go_from_the_nuget_window_and_those_a_project_left_out_names_stay()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        NuGetView nuget = window.NuGet;
        nuget.Feed = new FolderFeed(Path.Combine(folder, "feed"));
        string lib = Path.Combine(folder, "Lib", "Lib.csproj");
        string app = Path.Combine(folder, "App", "App.csproj");
        try
        {
            Flow.Step("the packages nothing references are listed, and one a project left out names keeps its version", () =>
            {
                window.Perform(AppActions.ShowNuGet);
                Listed(nuget, "Passenger.Alone", "Passenger.Held", "Passenger.Unused");
                UnreferencedVersions found = Ui.Await(nuget.Packages.UnreferencedAsync(), "what can go");
                Assert.Equal(["Passenger.Alone", "Passenger.Unused"], found.Goes.Select(g => g.Id));
                Assert.True(found.Stays is [{ Id: "Passenger.Held", By: { Unread: false, File: { } by } }] && Path.GetFileName(by) == "Tools.csproj",
                    $"[{string.Join(", ", found.Stays.Select(s => $"{s.Id} by {s.By.File}"))}] stay, not Passenger.Held, which Tools.csproj names");
                Press(window, nuget, "Passenger.Held");
                Assert.True(File.ReadAllText(props) == Kept + Held + Alone + Unused + End, $"Passenger.Held's Remove changed the file, though Tools.csproj names it:\n{File.ReadAllText(props)}");
            });
            Flow.Step("Remove on one's own line takes its version out and nothing else", () =>
            {
                Press(window, nuget, "Passenger.Alone");
                Ui.WaitFor(() => File.ReadAllText(props) == Kept + Held + Unused + End, () => $"Passenger.Alone's line alone gone: {window.Status}\n{File.ReadAllText(props)}");
                Listed(nuget, "Passenger.Held", "Passenger.Unused");
                MigrationsTests.UndoFromExplorer(window, lib);
                Assert.Equal(Kept + Held + Alone + Unused + End, File.ReadAllText(props));
                Listed(nuget, "Passenger.Alone", "Passenger.Held", "Passenger.Unused");
            });
            Flow.Step("Remove Unreferenced takes out all that can go once agreed", () =>
            {
                bool agrees = false;
                int asked = 0;
                window.Confirm = (_, _, _) =>
                {
                    asked++;
                    return Task.FromResult(agrees);
                };
                window.Perform(AppActions.NuGetRemoveUnreferenced);
                Ui.WaitFor(() => asked == 1, "the question over what goes");
                Ui.Settle();
                Assert.Equal(Kept + Held + Alone + Unused + End, File.ReadAllText(props));
                agrees = true;
                window.Perform(AppActions.NuGetRemoveUnreferenced);
                Ui.WaitFor(() => File.ReadAllText(props) == Kept + Held + "     <!-- why -->\n" + End, () => $"both packages gone, the comment and Passenger.Held left: {window.Status}\n{File.ReadAllText(props)}");
                Listed(nuget, "Passenger.Held");
            });
            Flow.Step("a package's version goes with its last reference alone, one command of Undo", () =>
            {
                string before = File.ReadAllText(props);
                Remove(window, nuget, "Lib");
                Assert.Equal(before, File.ReadAllText(props));
                Remove(window, nuget, "App");
                Assert.True(!File.ReadAllText(app).Contains("Passenger.Sample", StringComparison.Ordinal) && File.ReadAllText(props) == before.Replace("    <PackageVersion Include=\"Passenger.Sample\" Version=\"1.0.0\" />\n", string.Empty, StringComparison.Ordinal),
                    $"The last reference went and its version stayed, or more of the file with it:\n{File.ReadAllText(props)}");
                MigrationsTests.UndoFromExplorer(window, app);
                Assert.True(File.ReadAllText(app).Contains("Passenger.Sample", StringComparison.Ordinal) && File.ReadAllText(props) == before, $"One Undo did not take both back:\n{File.ReadAllText(props)}");
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Waits until the window lists exactly these as referenced by nothing, Remove Unreferenced offered with them.</summary>
    private static void Listed(NuGetView nuget, params string[] ids) => Ui.WaitFor(
        () => nuget.Rows.Where(r => r.IsUnused).Select(r => r.Id).Order(StringComparer.Ordinal).SequenceEqual(ids) && nuget.RemoveUnreferencedWhyNot is null,
        () => $"[{string.Join(", ", ids)}] listed as not referenced: [{string.Join(", ", nuget.Rows.Select(r => $"{r.Id}{(r.IsUnused ? " (unused)" : string.Empty)}"))}], {nuget.Status}, {nuget.RemoveUnreferencedWhyNot}");

    /// <summary>Presses Remove on the line of the file giving a package nothing references its version.</summary>
    private static void Press(MainWindow window, NuGetView nuget, string id)
    {
        NuGetTests.ChoosePackage(nuget, nuget.Rows.Single(r => r.Id == id));
        Ui.WaitFor(() => NuGetTests.Action(nuget, "Directory.Packages.props", "Remove") is { IsEnabled: true }, () => $"Remove on {id}'s line: {nuget.Status}");
        Ui.Click(NuGetTests.Action(nuget, "Directory.Packages.props", "Remove")!, settle: false);
        Ui.Landed(() => !nuget.IsBusy, $"{id}'s removal: {window.Status}");
    }

    /// <summary>Takes Passenger.Sample out of a project.</summary>
    private static void Remove(MainWindow window, NuGetView nuget, string project)
    {
        NuGetTests.ChoosePackage(nuget, nuget.Rows.Single(r => r.Id == "Passenger.Sample"));
        ProjectModel model = window.Projects.Single(p => p.Name == project);
        Assert.True(Ui.Landed(nuget.RemoveAsync(model), $"Passenger.Sample taken out of {project}"), $"Passenger.Sample was not taken out of {project}: {nuget.Status}\n{nuget.Log}");
        Ui.WaitFor(() => window.Projects.Single(p => p.Name == project) is { Evaluated.Complete: true } now && now.Packages.All(p => p.Name != "Passenger.Sample"), $"{project} read again without it");
    }
}
