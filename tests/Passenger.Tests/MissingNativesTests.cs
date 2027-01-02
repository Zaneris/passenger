using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Passenger.App;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.Tests;

/// <summary>A program whose package has a native library for this system's other processor alone (#3757), as SQLite's older
/// packages have for Intel Macs: said in Problems at the package's reference before anything is built, in the program's
/// console as it starts and in Publish for the system chosen, never holding either up, and moved to the version that has it
/// from its mark. The packages come from a feed in the folder.</summary>
public sealed class MissingNativesTests : IDisposable
{
    internal const string Nest = "Passenger.Nest";
    private const string Keeper = "Passenger.Keeper";
    /// <summary>This system with its own processor, and with the other one.</summary>
    private static readonly string Here = RuntimeInformation.RuntimeIdentifier;
    private static readonly string Other = Here.EndsWith("-arm64", StringComparison.Ordinal) ? Here.Replace("-arm64", "-x64", StringComparison.Ordinal) : Here.Replace("-x64", "-arm64", StringComparison.Ordinal);

    private readonly string folder = PathNames.Canonical(TestFolders.Create("natives-"));

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void A_package_with_no_native_library_here_is_said_before_the_program_stops_and_moved_to_the_version_that_has_one()
    {
        TestProjects.NeedsOwnFeedPacks();
        WriteFeed(folder);
        string app = Write("App", References(Nest));
        string kept = Write("Kept", References(Keeper));
        TestFolders.Write(folder, "Birds.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Kept/Kept.csproj\" />\n</Solution>\n");
        Ui.Await(Restore.RunAsync(Path.Combine(folder, "Birds.slnx")), "the solution's restore");
        string before = File.ReadAllText(app);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Flow.Step("Problems lists it at the reference, or at what brings it in, with the version that has it", () =>
            {
                Ui.WaitFor(() => Row(window, "App")?.Worded?.English == Said(null).English && Row(window, "Kept")?.Worded?.English == Said(Keeper).English,
                    () => $"both programs' package said to have no library for {Here}: [{string.Join(" | ", window.BottomPanel.Problems.ToolsetProblems.Select(p => $"{p.Project}: {p.Message}"))}]");
                Problem row = Row(window, "App")!;
                Assert.True(row is { Severity: ProblemSeverity.Warning, Fixable: true, Unplaced: false } && File.ReadAllLines(app)[row.Position.Line].Contains(Nest, StringComparison.Ordinal),
                    $"App's row is a {row.Severity} at line {row.Position.Line + 1}, which does not name {Nest}, or offers no fix");
                Assert.Contains(Keeper, File.ReadAllLines(kept)[Row(window, "Kept")!.Position.Line], StringComparison.Ordinal);
            });
            Flow.Step("Run starts the program, its console saying it first", () =>
            {
                Ui.Launched(window, window.RunAsync(), "the program", TimeSpan.FromMinutes(2));
                Ui.WaitFor(() => Console(window).Contains(" flew", StringComparison.Ordinal), () => $"the program to run, whatever its package lacks: {window.Status}\n{Console(window)}", TimeSpan.FromMinutes(2));
                string said = Said(Console(window).Contains("Kept flew", StringComparison.Ordinal) ? Keeper : null).English;
                int told = Console(window).IndexOf(said, StringComparison.Ordinal);
                Assert.True(told >= 0 && told < Console(window).IndexOf(" flew", StringComparison.Ordinal), $"The console does not say what its package lacks before it runs:\n{Console(window)}");
            });
            Flow.Step("Publish says it for the system chosen alone, and is not refused", () =>
            {
                PublishDialog dialog = window.ShowPublish(app) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}");
                Ui.WaitFor(() => !dialog.IsReading, "the Publish dialog to read App");
                Assert.True(!dialog.Natives.IsVisible, "Publish warns with no system chosen, where the app may run where its library is");
                dialog.Runtime = Here;
                Ui.WaitFor(() => dialog.Natives.IsVisible && dialog.Natives.GetLogicalDescendants().OfType<Button>().Count() == 1, $"Publish to say what is missing for {Here}, with the version that has it");
                Assert.Equal(Said(null).English, Assert.Single(dialog.Natives.Children.OfType<TextBlock>()).Text);
                Assert.True(dialog.Problem.Length == 0, $"Publish is refused: {dialog.Problem}");
                dialog.Runtime = Other;
                Ui.WaitFor(() => !dialog.Natives.IsVisible, $"nothing said for {Other}, which the package has a library for");
                dialog.Close();
                Ui.Settle();
            });
            Flow.Step("the fix at the reference moves the package, one command of Undo", () =>
            {
                Fix(window, app, Nest);
                Ui.WaitFor(() => File.ReadAllText(app) == before.Replace("Version=\"1.0.0\"", "Version=\"1.2.0\"", StringComparison.Ordinal) && Row(window, "App") is null,
                    () => $"App moved to 1.2.0 and its row gone: {window.Status}\n{File.ReadAllText(app)}");
                Ui.Landed(() => !window.NuGet.IsBusy, "the fix's restore");
                // It changed one open file alone, so it is that file's own step.
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "Include=\"");
                Ui.Run(window, Passenger.Editor.EditorActions.Undo);
                Assert.Equal(before, window.EditorArea.Active!.Text.Snapshot.ToString());
            });
            Flow.Step("Publish's button moves the package, and one that met an error leaves Publish usable", () =>
            {
                window.Perform(AppActions.SaveAll);
                Ui.Settle();
                Ui.Await(Restore.RunAsync(app), "App restored as it was");
                PublishDialog dialog = window.ShowPublish(app) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}");
                Ui.WaitFor(() => !dialog.IsReading, "the Publish dialog to read App");
                dialog.Runtime = Here;
                Ui.WaitFor(() => Moves(dialog) is { IsEnabled: true }, $"the button that moves {Nest}");
                Func<Working?, CancellationToken, Task<Words?>>? saves = window.NuGet.Packages.SaveFirst;
                int errors = IdeErrors.Errors.Count;
                window.NuGet.Packages.SaveFirst = (_, _) => throw new InvalidOperationException("The disk is gone");
                Ui.Click(Moves(dialog)!, settle: false);
                Ui.WaitFor(() => IdeErrors.Errors.Count > errors, "the move to meet its error");
                window.NuGet.Packages.SaveFirst = saves;
                IdeErrors.Clear();
                Ui.WaitFor(() => Moves(dialog) is { IsEnabled: true } && Publishes(dialog).IsEnabled, "Publish and the move offered again after an error");
                Ui.Click(Moves(dialog)!, settle: false);
                Ui.WaitFor(() => File.ReadAllText(app).Contains("Version=\"1.2.0\"", StringComparison.Ordinal) && !dialog.Natives.IsVisible && Publishes(dialog).IsEnabled,
                    () => $"App moved to 1.2.0, nothing left to say of it: {dialog.Problem}\n{File.ReadAllText(app)}");
                dialog.Close();
                Ui.Settle();
            });
            Flow.Step("a package brought in by another is referenced at that version", () =>
            {
                Fix(window, kept, Keeper);
                Ui.WaitFor(() => File.ReadAllText(kept).Contains($"<PackageReference Include=\"{Nest}\" Version=\"1.2.0\" />", StringComparison.Ordinal) && Row(window, "Kept") is null,
                    () => $"Kept referencing {Nest} 1.2.0 and its row gone: {window.Status}\n{File.ReadAllText(kept)}");
                Ui.Landed(() => !window.NuGet.IsBusy, "the fix's restore");
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A feed in a folder, its nuget.config and package cache with it: Passenger.Nest, whose first version with a
    /// library for this processor is 1.2.0, and Passenger.Keeper, which brings in its 1.0.0.</summary>
    internal static void WriteFeed(string folder)
    {
        string feed = Directory.CreateDirectory(Path.Combine(folder, "feed")).FullName;
        foreach ((string version, string[] runtimes) in new (string, string[])[] { ("1.0.0", [Other]), ("1.1.0", [Other]), ("1.2.0", [Other, Here]), ("1.3.0", [Other, Here]) })
        {
            File.WriteAllBytes(Path.Combine(feed, $"{Nest}.{version}.nupkg"), StandInFeed.Package(Nest, version, runtimes.ToDictionary(r => $"runtimes/{r}/native/nest.library", _ => "a library")));
        }
        File.WriteAllBytes(Path.Combine(feed, $"{Keeper}.1.0.0.nupkg"), StandInFeed.Package(Keeper, "1.0.0", dependencies: [(Nest, "1.0.0")]));
        File.WriteAllText(Path.Combine(folder, "nuget.config"),
            "<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"local\" value=\"feed\" />\n  </packageSources>\n"
            + "  <config>\n    <add key=\"globalPackagesFolder\" value=\"packages\" />\n  </config>\n</configuration>\n");
    }

    internal static string References(string package) => $"  <ItemGroup>\n    <PackageReference Include=\"{package}\" Version=\"1.0.0\" />\n  </ItemGroup>\n";

    /// <summary>What is told of Passenger.Nest 1.0.0 here, by the resource Passenger says it with, where the project names it
    /// or what brings it in.</summary>
    internal static Words Said(string? by) => new ProjectMissingNative(null!, Here, Nest, "1.0.0", [], by is null ? [] : [by]).Said(new NativeVersion("1.2.0", Sure: true));

    private string Write(string name, string references)
    {
        TestFolders.Write(folder, $"{name}/Program.cs", $"System.Console.WriteLine(\"{name} flew\");\n");
        TestFolders.Write(folder, $"{name}/{name}.csproj", TestProjects.Console().With(references));
        return Path.Combine(folder, name, $"{name}.csproj");
    }

    private static Problem? Row(MainWindow window, string project) =>
        window.BottomPanel.Problems.ToolsetProblems.SingleOrDefault(p => p.Project == project && p.Message.Contains(Nest, StringComparison.Ordinal));

    /// <summary>The button in Publish that moves the package, where it offers one.</summary>
    private static Button? Moves(PublishDialog dialog) => dialog.Natives.GetLogicalDescendants().OfType<Button>().SingleOrDefault();

    private static Button Publishes(PublishDialog dialog) => dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.IsDefault);

    private static string Console(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    /// <summary>Chooses the fix at a project file's reference, as a person does from its mark.</summary>
    private static void Fix(MainWindow window, string project, string reference)
    {
        window.OpenFile(project);
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.Markers.Any(m => m.Message.Contains(Nest, StringComparison.Ordinal)), () => $"{reference} marked in its project's file: [{string.Join("; ", document.Markers.Select(m => m.Message))}]");
        string fix = PackagesWords.MoveToNative(Words.Verbatim(Nest), Words.Verbatim("1.2.0")).English;
        Ui.PlaceAfter(window.EditorArea.CodeEditor, $"Include=\"{reference[..4]}");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains(fix), () => $"\"{fix}\" offered at the mark: [{string.Join("; ", window.Assist.Offered)}]");
        for (int i = window.Assist.Offered.ToList().IndexOf(fix); i > 0; i--)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
    }
}
