using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Mcp;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A program to be published with native AOT is looked through by the compiler after a build, with nothing
/// published and its output left as the build made it: what it finds is held by the window's session, kept for a program
/// built to the same, and given up for whatever the person starts; what it finds in a package stands at the calls that bring it. Skipped where the compiler's packages aren't here.</summary>
public sealed class AotReadinessTests(AotReadinessTests.Apps apps) : IClassFixture<AotReadinessTests.Apps>
{
    private const string Kept = "Passenger.Kept";

    private const string Books = """
        using Kept;

        Console.WriteLine("Books");
        Console.WriteLine("Three: "
            + Ledger.Write(3));
        Later.Read();

        internal static class Later
        {
            public static void Read()
            {
                Console.WriteLine(Ledger.Write(4));
                Console.WriteLine(Ledger.Count("System.String") + System.Text.Json.JsonSerializer.Serialize(3));
            }
        }

        """;

    /// <summary>What the package's library is made of: two things native AOT can't be sure of, in two methods, and one it can.</summary>
    private const string Library = """
        namespace Kept;

        public static class Ledger
        {
            public static string Write<T>(T value) => System.Text.Json.JsonSerializer.Serialize(value);
            public static int Count(string type) => System.Type.GetType(type)!.GetMethods().Length;
        }
        """;

    [AvaloniaFact]
    public void A_built_aot_app_is_looked_through_in_the_background_once_for_what_it_was_built_to()
    {
        Assert.SkipWhen(AotFixTests.Lacks is not null, $"No app is looked through for native AOT here: {AotFixTests.Lacks} is not in the package folder");
        using IDisposable hang = Limits.BeginHang();
        MainWindow window = apps.Open("Books/Program.cs");
        AotReadiness readiness = window.Session.AotReadiness;
        string till = At("Till/Till.csproj"), shop = At("Shop/Shop.csproj"), ledger = At("Books/Books.csproj");
        AotProgram Of(string project) => readiness.Now.FirstOrDefault(p => PathNames.Same(p.Project, project))
            ?? throw new Xunit.Sdk.XunitException($"{Path.GetFileName(project)} was not looked through, only [{string.Join(", ", readiness.Now.Select(p => p.Project))}]: {string.Join('\n', Ui.Shared(IdeLog.PathOf(IdeLog.Ide)).Split('\n').Where(l => l.Contains("AOT", StringComparison.Ordinal)))}");
        string kept = StateStore.CacheIn(StateStore.DefaultRoot, "aot", FileNames.Hash(till, 16) + ".json");
        Flow.Step("what it finds stands at the line of the app's code, whole, and nothing is left beside the app's output", () =>
        {
            Built(window, BuildKind.Build);
            Dictionary<string, DateTime> output = Output();
            Settled(readiness);
            AotProgram found = Of(till);
            int line = File.ReadAllLines(apps.PathOf("Till/Program.cs")).IndexOf("Console.WriteLine(JsonSerializer.Serialize(ada));") + 1;
            Assert.True(!found.Partial && found.Findings.Any(f => f.Code == "IL3050" && f.Line == line && Path.GetFileName(f.File) == "Program.cs"),
                $"Till's call at line {line} is not among [{string.Join("; ", found.Findings.Select(f => $"{f.Code} {f.File}:{f.Line} {f.Member}"))}]");
            Assert.False(Of(shop).Partial);
            Dictionary<string, DateTime> after = Output();
            Assert.True(output.OrderBy(o => o.Key, StringComparer.Ordinal).SequenceEqual(after.OrderBy(o => o.Key, StringComparer.Ordinal)),
                $"The looks wrote to the apps' output: {string.Join("; ", after.Except(output).Concat(output.Except(after)).Select(o => o.Key).Distinct())}");
        });
        Flow.Step("what it finds in a package stands at each call that brings it in, at its statement, and at no other", () =>
        {
            AotProgram found = Of(ledger);
            Assert.Equal([("Count", Line("Ledger.Count(")), ("Write", Line("\"Three: \"")), ("Write", Line("Ledger.Write(4)"))], found.Calls.Where(c => c.From == Kept).Select(c => (c.Site.Called, c.Site.Line)).Order());
            AotCall[] writes = [.. found.Calls.Where(c => c.Site.Called == "Write")];
            Assert.True(writes[0].Findings.Count > 0 && writes[0].Findings.SequenceEqual(writes[1].Findings), "two calls of one method don't each have all that it brings");
            Assert.Empty(found.Unplaced);

            static int Line(string code) => Array.FindIndex(Books.Split('\n'), l => l.Contains(code, StringComparison.Ordinal)) + 1;
        });
        Flow.Step("Problems lists all of it in a group of its own, files not open too, with the endpoints whose JSON is not known, and says how much before a publish", () => Listed(window, till, shop, ledger));
        Flow.Step("the calls are marked where they are written, in the warning .NET has at the line where it has one, and follow what is edited", () => Marked(window));
        Flow.Step("the package's reference says what the compiler found, in place of what its author left unsaid", () =>
        {
            window.OpenFile(ledger);
            Ui.WaitFor(() => window.Session.UnstatedPackages.Now is [{ Id: Kept, Found: { Count: > 0, Unplaced: 0 } }], () => $"the compiler's word of {Kept}, not [{string.Join("; ", window.Session.UnstatedPackages.Now)}]");
            Ui.WaitFor(() => window.EditorArea.Active!.Markers.Any(m => m.Kind == MarkerKind.Info && m.Message == window.Session.UnstatedPackages.Now[0].Said.English), "its reference's mark");
        });
        Flow.Step("a program built to the same is not looked through again", () =>
        {
            DateTime written = File.GetLastWriteTimeUtc(kept);
            Built(window, BuildKind.Rebuild);
            Settled(readiness);
            Assert.True(File.GetLastWriteTimeUtc(kept) == written && Of(till).Findings.Count > 0, "Till rebuilt with nothing changed was looked through again, or lost what was found");
        });
        Flow.Step("a look gives way at once to a build, and is made after it", () =>
        {
            window.OpenFile(apps.PathOf("Till/Program.cs"));
            Ui.Settle();
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "// Changed.\n")]);
            Built(window, BuildKind.Build);
            Ui.PumpUntil(() => readiness.IsLooking, "Till, changed, to be looked through");
            string hash = Of(till).Hash;
            Task<BuildOutcome> building = window.BuildAsync();
            Assert.False(readiness.IsLooking, "A look went on beside a build");
            Assert.True(Ui.Await(building, "the build", Restore.Limit).Succeeded, "the build failed");
            Settled(readiness);
            Assert.NotEqual(hash, Of(till).Hash);
        });
        Flow.Step("a build made by Run or Debug has the app looked through too, once it was started", () =>
        {
            Assert.True(window.SelectConfiguration("Books"), $"Books is not among {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            foreach (string start in (string[])[AppActions.RunProgram, AppActions.Debug])
            {
                window.OpenFile(At("Books/Program.cs"));
                Ui.Settle();
                window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "// Started.\n")]);
                string hash = Of(ledger).Hash;
                Assert.True(window.Perform(start), $"{start} did not start");
                Ui.PumpUntil(() => readiness.IsSettled && Of(ledger).Hash != hash, $"Books, built by {start}, to be looked through", TimeSpan.FromMinutes(3));
                Assert.Equal(3, Of(ledger).Calls.Count(c => c.From == Kept));
                if (window.Debugger.IsDebugging)
                {
                    // It stands where its JSON fails, as .NET has it fail in an app for native AOT however it is run.
                    Assert.True(window.Perform(AppActions.Stop));
                }
                Ui.PumpUntil(() => !window.IsRunning && !window.Debugger.IsDebugging, $"Books, started by {start}, to end");
            }
        });
        Flow.Step("with too little memory to lead anything back, each package still has its count, and says the calls are not known", () =>
        {
            long held = Of(ledger).Held;
            readiness.Bound = held * 4 / 5;
            Changed(window, ledger, "Books/Program.cs");
            Assert.False(Of(ledger).LedBack);
            // What the whole took is more than a look without its links needs, and the next goes straight to that one.
            readiness.Bound = held;
            Changed(window, ledger, "Books/Program.cs");
            AotProgram found = Of(ledger);
            Assert.True(found is { LedBack: false, Partial: false, Calls.Count: 0, Unplaced: [{ From: Kept, Findings.Count: > 0 }] }, $"held {held} before: {found}");
            Ui.WaitFor(() => window.Session.UnstatedPackages.Now is [{ Id: Kept, Found: { Count: > 0, LedBack: false } }], "its package's count");
        });
        Flow.Step("a look cut short even so says in Problems that it is a part", () =>
        {
            readiness.Bound = 30L << 20;
            Changed(window, ledger, "Books/Program.cs");
            Assert.True(Of(ledger).Partial);
            string name = Path.GetFileNameWithoutExtension(ledger);
            Ui.WaitFor(() => window.BottomPanel.Problems.AotProblems!.Any(p => p.Worded == PackagesWords.AotCutShort(project: Words.Verbatim(name), size: Sizes.Words(readiness.Bound), count: Of(ledger).Findings.Count)),
                () => $"Problems to say so, not [{string.Join("; ", window.BottomPanel.Problems.AotProblems!.Select(p => p.Message))}]");
            readiness.Bound = AotCompiler.Bound;
        });
        Flow.Step("turned off, nothing is said, and a build has nothing looked through", () =>
        {
            window.ApplySettings(window.Settings with { AnalyzeForAot = false });
            Assert.Empty(readiness.Now);
            Built(window, BuildKind.Build);
            Assert.True(readiness.IsSettled && readiness.Now.Count == 0, "A build had an app looked through with the setting off");
        });
        window.ApplySettings(window.Settings with { AnalyzeForAot = true });
        window.Close();
    }

    /// <summary>A linker of the project's own choosing, which the SDK looks for as for the system's, stands in for a system without one.</summary>
    [AvaloniaFact]
    public void An_app_says_before_anything_is_built_that_the_system_has_no_linker_for_it()
    {
        Assert.SkipWhen(AotFixTests.Lacks is not null, $"The SDK looks for no linker here: {AotFixTests.Lacks} is not in the package folder");
        Assert.SkipWhen(OperatingSystem.IsWindows(), "On Windows the SDK looks for Visual Studio's tools whatever a project says, so none can stand in for them");
        using IDisposable hang = Limits.BeginHang();
        const string Absent = "no-such-linker";
        MainWindow window = apps.Open("Till/Till.csproj", languageServer: false);
        string till = At("Till/Till.csproj");
        MissingAotTools tools = window.Session.MissingAotTools;
        Words said = new MissingAotTool(till, Host.AotTool.Linker, [Absent]).Said;
        Ui.Await(tools.Looked, "the apps' tools to be looked for", TimeSpan.FromMinutes(1));
        Assert.DoesNotContain(tools.Now, m => m.Names.Contains(Absent));

        CodeEditor editor = window.EditorArea.CodeEditor;
        int at = editor.Document.Snapshot.ToString().IndexOf("<PublishAot>", StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(at, 0, $"<CppCompilerAndLinker>{Absent}</CppCompilerAndLinker>")]);
        Ui.Run(window, AppActions.SaveAll);
        Ui.WaitFor(() => window.BottomPanel.Problems.AotProblems?.Any(p => p.Worded == said && PathNames.Same(p.Path!, till)) == true,
            () => $"the missing linker in Problems, not [{string.Join("; ", tools.Now)}]", TimeSpan.FromMinutes(1));
        PublishDialog dialog = window.ShowPublish(till)!;
        Assert.Equal([said], dialog.Beforehand);
        dialog.Close();

        window.OpenFile(till);
        Ui.Run(window, EditorActions.Undo);
        Ui.Run(window, AppActions.SaveAll);
        Ui.WaitFor(() => !tools.Now.Any(m => m.Names.Contains(Absent)), "nothing said of it once the project names it no more", TimeSpan.FromMinutes(1));
        window.Close();
    }

    private static void Listed(MainWindow window, string till, string shop, string ledger)
    {
        ProblemsModel problems = window.BottomPanel.Problems;
        string[] Lines(string project) => [.. (problems.AotProblems ?? []).Where(p => p.Path is { } path && PathNames.IsUnder(path, Path.GetDirectoryName(project)!)).Select(p => $"{Path.GetFileName(p.Path)}:{p.Position.Line} {p.Message}")];
        Ui.WaitFor(() => Lines(till).Length > 0 && Lines(shop).Length == 2 && Lines(ledger).Count(l => l.Contains(Kept, StringComparison.Ordinal)) == 3,
            () => $"each app's, not [{string.Join("\n", (problems.AotProblems ?? []).Select(p => $"{p.Project} {p.Path} {p.Position} {p.Message}"))}]", TimeSpan.FromMinutes(1));
        Assert.All(window.Session.AotProblems.Endpoints, e => Assert.Contains(e.Types, t => t.Contains("Order", StringComparison.Ordinal)));

        ProblemsInfo told = Assert.IsType<ProblemsInfo>(Ui.Await(new PassengerTools(window).Diagnostics(), "an agent's diagnostics", TimeSpan.FromMinutes(1)));
        Assert.Equal(problems.AotProblems!.Select(p => p.Message).Order(), told.NativeAot!.Select(f => f.Message).Order());

        PublishDialog dialog = window.ShowPublish(shop)!;
        Assert.Equal([PackagesWords.AotEndpointsBeforePublish(count: 2)], dialog.Beforehand);
        dialog.Close();
        AotProgram app = window.Session.AotReadiness.Now.Single(p => PathNames.Same(p.Project, till));
        dialog = window.ShowPublish(till)!;
        Assert.Equal([PackagesWords.AotBeforePublish(count: app.Findings.Count)], dialog.Beforehand);
        dialog.Close();
        Ui.Settle();
    }

    private static void Marked(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument books = window.EditorArea.Active!;
        CSharpDocument server = window.CSharpService!.For(books)!;
        (string Called, int Line, DiagnosticSeverity? Severity)[] Calls() => [.. server.Diagnostics.Where(d => d.Source == "Passenger.Aot").OrderBy(d => d.Range.Start.Line)
            .Select(d => (editor.Document.Snapshot.GetLineText(d.Range.Start.Line)[d.Range.Start.Character..d.Range.End.Character], d.Range.Start.Line, d.Severity))];
        int LineOf(string code) => Array.FindIndex(editor.Document.Snapshot.ToString().Split('\n'), l => l.Contains(code, StringComparison.Ordinal));
        void Shows(string what, params (string, int, DiagnosticSeverity?)[] calls) => Ui.WaitFor(() => Calls().SequenceEqual(calls),
            () => $"{what}, not [{string.Join("; ", server.Diagnostics.Select(d => $"{d.Source} {d.Code} {d.Severity} {d.Range} {d.Message}"))}]", TimeSpan.FromMinutes(1));

        Shows("both calls of Write marked", ("Write", LineOf("Ledger.Write(3)"), DiagnosticSeverity.Warning), ("Write", LineOf("Ledger.Write(4)"), DiagnosticSeverity.Warning));
        Diagnostic[] together = [.. server.Diagnostics.Where(d => d.Range.Start.Line == LineOf("Ledger.Count("))];
        Assert.True(together.Count(d => d.Worded is not null && d.Message.Contains(Kept, StringComparison.Ordinal)) == 1 && together.All(d => d.Code?.StartsWith("IL", StringComparison.Ordinal) == true),
            $"What Count brings is not in one warning of .NET's at its line: [{string.Join("; ", together.Select(d => $"{d.Code} {d.Message}"))}]");

        string text = editor.Document.Snapshot.ToString();
        int edited = text.IndexOf("Ledger.Write(4)", StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(0, 0, "// Books.\n"), new TextEdit(edited + "Ledger.Write(".Length, 1, "5")]);
        (string, int, DiagnosticSeverity?)[] now = [("Write", LineOf("Ledger.Write(3)"), DiagnosticSeverity.Warning), ("Console.WriteLine(Ledger.Write(5));", LineOf("Ledger.Write(5)"), DiagnosticSeverity.Information)];
        Shows("the call edited said to be, the other moved", now);
        editor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Shows("both as they were with the edit undone", ("Write", LineOf("Ledger.Write(3)"), DiagnosticSeverity.Warning), ("Write", LineOf("Ledger.Write(4)"), DiagnosticSeverity.Warning));
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
    }

    private string At(string name) => PathNames.Canonical(apps.PathOf(name));

    private static void Built(MainWindow window, BuildKind kind)
    {
        BuildOutcome? outcome = null;
        window.Build(kind, then: ended => outcome = ended);
        Ui.PumpUntil(() => outcome is not null, "the build", Restore.Limit);
        Assert.True(outcome!.Succeeded, $"The apps did not build: {string.Join('\n', outcome.Output)}");
    }

    /// <summary>A program changed, built and looked through.</summary>
    private void Changed(MainWindow window, string project, string file)
    {
        window.OpenFile(At(file));
        Ui.Settle();
        window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "// Again.\n")]);
        string hash = window.Session.AotReadiness.Now.Single(p => PathNames.Same(p.Project, project)).Hash;
        Built(window, BuildKind.Build);
        Settled(window.Session.AotReadiness);
        Assert.NotEqual(hash, window.Session.AotReadiness.Now.Single(p => PathNames.Same(p.Project, project)).Hash);
    }

    private static void Settled(AotReadiness readiness) => Ui.PumpUntil(() => readiness.IsSettled, "the apps to be looked through", TimeSpan.FromMinutes(3));

    /// <summary>Every file of the apps' output, with when it was written.</summary>
    private Dictionary<string, DateTime> Output() => new[] { "Till", "Shop", "Books" }.SelectMany(a => new[] { "bin", "obj" }.Select(o => apps.PathOf($"{a}/{o}")))
        .SelectMany(o => Directory.EnumerateFiles(o, "*", SearchOption.AllDirectories)).ToDictionary(f => f, File.GetLastWriteTimeUtc);

    /// <summary>The two apps, and one that has a package written of by nobody bring in what native AOT can't do.</summary>
    public class Apps : AotFixTests.Apps
    {
        public Apps()
        {
            TestFolders.Write(Folder, "Apps.slnx", "<Solution>\n  <Project Path=\"Books/Books.csproj\" />\n  <Project Path=\"Shop/Shop.csproj\" />\n  <Project Path=\"Till/Till.csproj\" />\n</Solution>\n");
            TestFolders.Write(Folder, "Books/Program.cs", Books);
            TestFolders.Write(Folder, "Books/Books.csproj", ProjectOf("Books", aot: true).Replace("</Project>", $"  <ItemGroup><PackageReference Include=\"{Kept}\" Version=\"1.0.0\" /></ItemGroup>\n</Project>", StringComparison.Ordinal));
            // The package goes to a folder of the apps' own, the compiler's coming from the one that has them.
            TestFolders.Write(Folder, "nuget.config", $"""
                <configuration>
                  <packageSources><clear /><add key="local" value="feed" /></packageSources>
                  <config><add key="globalPackagesFolder" value="packages" /></config>
                  <fallbackPackageFolders><add key="here" value="{TestRun.Packages}" /></fallbackPackageFolders>
                </configuration>
                """);
            string library = Path.Combine(Folder, "Kept.dll");
            TestProjects.CompileReferenced(library, Library, "the package's library");
            Directory.CreateDirectory(Path.Combine(Folder, "feed"));
            File.WriteAllBytes(Path.Combine(Folder, "feed", $"{Kept}.1.0.0.nupkg"), StandInFeed.Package(Kept, "1.0.0", library: library));
        }
    }
}
