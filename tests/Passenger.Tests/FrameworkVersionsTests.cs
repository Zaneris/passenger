using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Passenger.App;
using Passenger.App.Packages;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Packages whose versions Directory.Packages.props gives by target framework (#3596), over a folder feed: the
/// Updates tab judges each framework's version by itself, in the line it is kept to, and Update writes the one entry that
/// framework takes, the others as they were; what another condition decides is left alone and said.</summary>
public sealed class FrameworkVersionsTests : IDisposable
{
    private const string Newer = "net11.0";
    private const string Kept = "Passenger.Kept";
    private const string Behind = "Passenger.Behind";
    private const string Shared = "Passenger.Shared";
    private const string Named = "Passenger.Named";
    private const string Configured = "Passenger.Configured";

    private static readonly string Props = $"""
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
            <NamedVersion>11.0.0</NamedVersion>
            <NamedVersion Condition="'$(TargetFramework)' == '{TestProjects.Framework}'">10.0.0</NamedVersion>
          </PropertyGroup>
          <ItemGroup>
            <PackageVersion Include="{Shared}" Version="1.0.0" />
          </ItemGroup>
          <ItemGroup Condition="'$(TargetFramework)' == '{TestProjects.Framework}'">
            <PackageVersion Include="{Behind}" Version="10.0.0" />
            <PackageVersion Include="{Kept}" Version="10.0.1" />
            <PackageVersion Include="{Named}" Version="$(NamedVersion)" />
          </ItemGroup>
          <ItemGroup Condition="$([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', '{Newer}'))">
            <PackageVersion Include="{Behind}" Version="11.0.0" />
            <PackageVersion Include="{Kept}" Version="11.0.1" />
            <PackageVersion Include="{Named}" Version="$(NamedVersion)" />
          </ItemGroup>
          <ItemGroup>
            <PackageVersion Include="{Configured}" Version="10.0.0" Condition="'$(Configuration)' == 'Release'" />
            <PackageVersion Include="{Configured}" Version="10.0.1" Condition="'$(Configuration)' != 'Release'" />
          </ItemGroup>
        </Project>

        """.ReplaceLineEndings("\r\n");

    private readonly string folder = TestFolders.Create("nuget-frameworks-");
    private readonly string feed;
    private readonly string props;

    public FrameworkVersionsTests()
    {
        feed = Path.Combine(folder, "feed");
        Directory.CreateDirectory(feed);
        foreach (string version in new[] { "10.0.0", "10.0.1", "11.0.0", "11.0.1" })
        {
            foreach (string id in new[] { Named, Kept, Configured })
            {
                PackagesTests.Package(feed, id, version);
            }
            // As EF Core's: a major version is for its own .NET and newer.
            PackagesTests.Package(feed, Behind, version, version.StartsWith("11", StringComparison.Ordinal) ? Newer : TestProjects.Framework);
        }
        PackagesTests.Package(feed, Configured, "10.0.2");
        PackagesTests.Package(feed, Shared, "1.0.0");
        PackagesTests.Package(feed, Shared, "2.0.0");
        File.WriteAllText(Path.Combine(folder, "nuget.config"), """
            <configuration>
              <packageSources>
                <clear />
                <add key="local" value="feed" />
              </packageSources>
              <config>
                <add key="globalPackagesFolder" value="packages" />
              </config>
            </configuration>
            """);
        props = Path.Combine(folder, "Directory.Packages.props");
        // With a byte order mark and CRLF, so what a change leaves of the file shows byte for byte.
        File.WriteAllText(props, Props, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Project("Lib", $"{TestProjects.Framework};{Newer}", Behind, Kept, Named, Shared, Configured);
        Project("Tool", TestProjects.Framework, Behind);
    }

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>In one window: the list has a line for each framework of what is behind and nothing of what is not, a
    /// framework's Update writes its entry alone, Undo puts it back, a version picked goes past the line only there, and
    /// Update All moves every framework in its line as one command.</summary>
    [AvaloniaFact]
    public async Task Each_frameworks_version_is_judged_by_itself_and_moved_where_it_is_written()
    {
        await Restore.RunAsync(Path.Combine(folder, "Lib", "Lib.csproj"));
        await Restore.RunAsync(Path.Combine(folder, "Tool", "Tool.csproj"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            NuGetView nuget = window.NuGet;
            nuget.Feed = new FolderFeed(feed);
            window.Perform(AppActions.ShowNuGet);
            Ui.Settle();
            Flow.Step("the Updates tab lists each framework's version with the newest of its own line", () => Lists(nuget));
            Flow.Step("a framework's Update writes its entry alone and one Undo puts it back", () => Updates(window, nuget));
            Flow.Step("each line says what its Update does and one a picked version is not for is greyed saying so", () => Says(nuget));
            Flow.Step("a version picked takes one framework past its line, the other left as it is", () => Picks(window, nuget));
            Flow.Step("a package a project lacks goes in as a reference alone, its frameworks' versions as they were", () => Installs(window));
            Flow.Step("a move in every framework at once is refused naming what each has", () => Refuses(window));
            Flow.Step("Update All moves every framework in its own line as one command", () => UpdatesAll(window, nuget));
        }
        finally
        {
            window.Close();
        }
    }

    private void Lists(NuGetView nuget)
    {
        ShowUpdates(nuget);
        string listed = string.Join("; ", nuget.Rows.Select(r => $"{r.Id} {string.Join(", ", r.Own.Select(v => $"{v.Named} {v.At.Given}>{v.MovesTo}"))}"));
        Assert.True(!nuget.Rows.Any(r => r.Id == Kept), $"{Kept}, the newest of each framework's line, is listed as an update: {listed}");
        Assert.Equal([(TestProjects.Framework, "10.0.0", "10.0.1"), (Newer, "11.0.0", "11.0.1")], Row(nuget, Behind).Own.Select(v => (v.Named, v.At.Given!, v.MovesTo!)));
        Assert.Equal([(TestProjects.Framework, "10.0.0", "10.0.1"), (Newer, "11.0.0", "11.0.1")], Row(nuget, Named).Own.Select(v => (v.Named, v.At.Given!, v.MovesTo!)));
        Assert.True(Row(nuget, Shared) is { Own.Count: 0, UpdateVersion: "2.0.0" }, $"{Shared}, one version for every framework, stands as: {listed}");
        PackageRow configured = Row(nuget, Configured);
        Assert.True(configured.HeldBack is not null && configured.MovesTo is null && configured.Own.All(v => v.Scope == CentralScope.Apart),
            $"{Configured}, whose version the configuration decides, stands as: {listed}, held back: {configured.HeldBack?.English}");
        TextBlock[] lines = [.. Ui.Row(nuget.PackageList, Row(nuget, Behind)).GetLogicalDescendants().OfType<ShrinkingRow>().Skip(1).Where(l => l.IsVisible).Select(l => l.Children.OfType<TextBlock>().First())];
        Assert.Equal([TestProjects.Framework, Newer], lines.Select(l => l.Text));
    }

    private void Updates(MainWindow window, NuGetView nuget)
    {
        Dictionary<string, byte[]> before = Files();
        Choose(nuget, Behind);
        Click(nuget, TestProjects.Framework, () => Read(props) != Props);
        Assert.Equal(Props.Replace($"\"{Behind}\" Version=\"10.0.0\"", $"\"{Behind}\" Version=\"10.0.1\"", StringComparison.Ordinal), Read(props));
        using (FileStream assets = File.OpenRead(Path.Combine(folder, "Lib", "obj", "project.assets.json")))
        {
            RestoredVersions restored = RestoredVersions.Read(assets);
            Assert.True(restored.Of(TestProjects.Framework, Behind) == "10.0.1" && restored.Of(Newer, Behind) == "11.0.0",
                $"The restore after the update took {restored.Of(TestProjects.Framework, Behind)} and {restored.Of(Newer, Behind)}");
        }
        MigrationsTests.UndoFromExplorer(window, Path.Combine(folder, "Lib", "Lib.csproj"));
        IsAsBefore(before, "the update of one framework");
    }

    /// <summary>Until a version is picked each line goes to its own framework's newest and the box names none; once one is, each
    /// that moves goes to it, and the framework it is not for says why it can't.</summary>
    private static void Says(NuGetView nuget)
    {
        ShowUpdates(nuget);
        Choose(nuget, Behind);
        ComboBox box = nuget.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.Name == "Versions");
        Assert.True(box.SelectedItem is ComboBoxItem, $"With no version picked the box says {box.SelectedItem}, which net10.0's Update does not go to");
        Assert.Equal(Moves("10.0.0", "10.0.1"), NuGetTests.ShownVersion(nuget, TestProjects.Framework));
        Assert.Equal(Moves("11.0.0", "11.0.1"), NuGetTests.ShownVersion(nuget, Newer));

        NuGetTests.Choose(nuget, "11.0.1");
        string update = ToolWindowWords.UpdatePackage.Shown;
        Ui.WaitFor(() => NuGetTests.Action(nuget, TestProjects.Framework, update) is { IsEnabled: false }, () => $"the Update of {TestProjects.Framework} to a version for {Newer} alone greyed");
        Assert.Equal(ToolWindowWords.VersionNotFor(id: Words.Verbatim(Behind), version: Words.Verbatim("11.0.1"), supported: Words.Verbatim(Newer), framework: Words.Verbatim(TestProjects.Framework)).Shown,
            ToolTip.GetTip(NuGetTests.Action(nuget, TestProjects.Framework, update)!));
        Assert.Equal(Moves("10.0.0", "11.0.1"), NuGetTests.ShownVersion(nuget, TestProjects.Framework));
        Assert.True(NuGetTests.Action(nuget, Newer, update) is { IsEnabled: true }, $"{Newer} can't take the version made for it");

        static string Moves(string from, string to) => ToolWindowWords.VersionMovesTo(Words.Verbatim(from), Words.Verbatim(to)).Shown;
    }

    private void Picks(MainWindow window, NuGetView nuget)
    {
        ShowUpdates(nuget);
        Choose(nuget, Named);
        NuGetTests.Choose(nuget, "11.0.1");
        Click(nuget, TestProjects.Framework, () => Read(props) != Props);
        Assert.Equal(Props.Replace(">10.0.0</NamedVersion>", ">11.0.1</NamedVersion>", StringComparison.Ordinal), Read(props));
        MigrationsTests.UndoFromExplorer(window, Path.Combine(folder, "Lib", "Lib.csproj"));
        Ui.Landed(() => Read(props) == Props, "the property back at its version");
    }

    private void Installs(MainWindow window)
    {
        string tool = Path.Combine(folder, "Tool", "Tool.csproj");
        string before = Read(tool);
        FolderPackages packages = window.Session.Packages;
        PackageOutcome outcome = Ui.Await(packages.InstallAsync(window.Projects.Single(p => p.Name == "Tool"), Kept, "11.0.1"), "the package put in Tool");
        Assert.True(outcome is { Done: true, Kept: not null }, $"{Kept} put in Tool came to: {outcome.Ending.English}\n{string.Join("\n", outcome.Said.Select(l => l.English))}");
        Assert.Equal(Props, Read(props));
        Assert.Contains($"<PackageReference Include=\"{Kept}\" />", Read(tool), StringComparison.Ordinal);
        MigrationsTests.UndoFromExplorer(window, Path.Combine(folder, "Lib", "Lib.csproj"));
        Ui.Landed(() => Read(tool) == before, "the reference taken back");
    }

    private void Refuses(MainWindow window)
    {
        PackageOutcome outcome = Ui.Await(window.Session.Packages.InstallAsync(window.Projects.Single(p => p.Name == "Lib"), Behind, "11.0.1"), "the refusal");
        Words why = PackagesWords.NamesFrameworks(id: Words.Verbatim(Behind), file: Words.Verbatim(Path.GetFileName(props)), versions: Words.Verbatim($"{TestProjects.Framework} 10.0.0, {Newer} 11.0.0"));
        Assert.Equal(why.English, outcome.Failure(PackagesWords.UpdateFailed)?.English);
        Assert.Equal(Props, Read(props));
    }

    private void UpdatesAll(MainWindow window, NuGetView nuget)
    {
        ShowUpdates(nuget);
        Dictionary<string, byte[]> before = Files();
        Assert.Equal(5, before.Count);
        Assert.True(window.Perform(AppActions.NuGetUpdateAll), $"Update All could not run: {nuget.UpdateAllWhyNot}");
        Ui.Landed(() => !nuget.IsBusy && Read(props) != Props, $"Update All's end: {nuget.Status}\n{nuget.Log}");
        string moved = Props.Replace(">10.0.0</NamedVersion>", ">10.0.1</NamedVersion>", StringComparison.Ordinal).Replace(">11.0.0</NamedVersion>", ">11.0.1</NamedVersion>", StringComparison.Ordinal)
            .Replace($"\"{Behind}\" Version=\"10.0.0\"", $"\"{Behind}\" Version=\"10.0.1\"", StringComparison.Ordinal)
            .Replace($"\"{Behind}\" Version=\"11.0.0\"", $"\"{Behind}\" Version=\"11.0.1\"", StringComparison.Ordinal)
            .Replace($"\"{Shared}\" Version=\"1.0.0\"", $"\"{Shared}\" Version=\"2.0.0\"", StringComparison.Ordinal);
        Assert.True(Read(props) == moved, $"Update All left {Path.GetFileName(props)} as:\n{Read(props)}\n{nuget.Status}\n{nuget.Log}");
        MigrationsTests.UndoFromExplorer(window, Path.Combine(folder, "Lib", "Lib.csproj"));
        IsAsBefore(before, "Update All over both frameworks");
    }

    /// <summary>The files a change of packages may write: the versions', each project's and its lock file, by their paths.</summary>
    private Dictionary<string, byte[]> Files() => new[] { props }.Concat(Directory.GetFiles(folder, "*.csproj", SearchOption.AllDirectories))
        .Concat(Directory.GetFiles(folder, "packages.lock.json", SearchOption.AllDirectories)).ToDictionary(f => f, File.ReadAllBytes);

    private static void IsAsBefore(Dictionary<string, byte[]> before, string what)
    {
        Ui.WaitFor(() => before.All(f => File.ReadAllBytes(f.Key).AsSpan().SequenceEqual(f.Value)), () => $"Undo of {what} to give back every byte of "
            + string.Join(", ", before.Where(f => !File.ReadAllBytes(f.Key).AsSpan().SequenceEqual(f.Value)).Select(f => Path.GetFileName(f.Key))));
    }

    private static string Read(string path) => File.ReadAllText(path);

    private static PackageRow Row(NuGetView nuget, string id) =>
        nuget.Rows.FirstOrDefault(r => r.Id == id) ?? throw new Xunit.Sdk.XunitException($"Updates lists no {id}: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] ({nuget.Status})");

    /// <summary>The Updates tab chosen anew, its check of every package ended.</summary>
    private static void ShowUpdates(NuGetView nuget)
    {
        nuget.ShowUpdates();
        Ui.WaitFor(() => nuget.ShowsUpdates && nuget.Rows.Count >= 4, () => $"the Updates tab's check: {nuget.Status}, {nuget.Rows.Count} rows");
        Ui.Settle();
    }

    private static void Choose(NuGetView nuget, string id)
    {
        Ui.Click(Ui.Row(nuget.PackageList, Row(nuget, id)));
        Ui.Landed(() => nuget.Selected?.Id == id && nuget.Versions.Count > 0, $"{id} chosen and its versions read");
    }

    /// <summary>The Update on a framework's line, among the chosen package's projects.</summary>
    private static void Click(NuGetView nuget, string framework, Func<bool> landed)
    {
        Ui.Click(NuGetTests.Action(nuget, framework, ToolWindowWords.UpdatePackage.Shown)
            ?? throw new Xunit.Sdk.XunitException($"No Update on {framework}'s line of {nuget.Selected?.Id}: [{string.Join(", ", nuget.ProjectNames)}]"), settle: false);
        Ui.Landed(() => !nuget.IsBusy && landed(), $"the update for {framework}: {nuget.Status}\n{nuget.Log}");
    }

    /// <summary>A project referencing packages, with no reference to the framework itself, so it restores without the targeting
    /// pack of one the SDK does not carry.</summary>
    private void Project(string name, string frameworks, params string[] packages)
    {
        Directory.CreateDirectory(Path.Combine(folder, name));
        string property = frameworks.Contains(';', StringComparison.Ordinal) ? "TargetFrameworks" : "TargetFramework";
        File.WriteAllText(Path.Combine(folder, name, $"{name}.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <{property}>{frameworks}</{property}>\n"
            + "    <DisableImplicitFrameworkReferences>true</DisableImplicitFrameworkReferences>\n    <RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>\n  </PropertyGroup>\n  <ItemGroup>\n"
            + string.Concat(packages.Select(id => $"    <PackageReference Include=\"{id}\" />\n")) + "  </ItemGroup>\n</Project>\n");
    }
}
