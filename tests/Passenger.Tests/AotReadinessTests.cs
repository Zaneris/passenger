using Avalonia.Headless.XUnit;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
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
                Console.WriteLine(Ledger.Count("System.String"));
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
        MainWindow window = apps.Open("Till/Program.cs", languageServer: false);
        AotReadiness readiness = window.Session.AotReadiness;
        string till = apps.PathOf("Till/Till.csproj"), shop = apps.PathOf("Shop/Shop.csproj"), ledger = apps.PathOf("Books/Books.csproj");
        AotProgram Of(string project) => readiness.Now.Single(p => PathNames.Same(p.Project, project));
        string kept = StateStore.CacheIn(StateStore.DefaultRoot, "aot", FileNames.Hash(PathNames.Canonical(till), 16) + ".json");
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
            Assert.Equal(output, Output());
        });
        Flow.Step("what it finds in a package stands at each call that brings it in, on the call's own line, and at no other", () =>
        {
            AotProgram found = Of(ledger);
            Assert.Equal([("Count", Line("Ledger.Count(")), ("Write", Line("Ledger.Write(3)")), ("Write", Line("Ledger.Write(4)"))], found.Calls.Where(c => c.From == Kept).Select(c => (c.Site.Called, c.Site.Line)).Order());
            AotCall[] writes = [.. found.Calls.Where(c => c.Site.Called == "Write")];
            Assert.True(writes[0].Findings.Count > 0 && writes[0].Findings.SequenceEqual(writes[1].Findings), "two calls of one method don't each have all that it brings");
            Assert.Empty(found.Unplaced);

            static int Line(string code) => Array.FindIndex(Books.Split('\n'), l => l.Contains(code, StringComparison.Ordinal)) + 1;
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

    private static void Built(MainWindow window, BuildKind kind)
    {
        BuildOutcome? outcome = null;
        window.Build(kind, then: ended => outcome = ended);
        Ui.PumpUntil(() => outcome is not null, "the build", Restore.Limit);
        Assert.True(outcome!.Succeeded, $"The apps did not build: {string.Join('\n', outcome.Output)}");
    }

    private static void Settled(AotReadiness readiness) => Ui.PumpUntil(() => readiness.IsSettled, "the apps to be looked through", TimeSpan.FromMinutes(3));

    /// <summary>Every file of the apps' output, with when it was written.</summary>
    private Dictionary<string, DateTime> Output() => new[] { "Till", "Shop", "Books" }.SelectMany(a => new[] { "bin", "obj" }.Select(o => apps.PathOf($"{a}/{o}")))
        .SelectMany(o => Directory.EnumerateFiles(o, "*", SearchOption.AllDirectories)).ToDictionary(f => f, File.GetLastWriteTimeUtc);

    /// <summary>The two apps, and one that has a package written of by nobody bring in what native AOT can't do.</summary>
    public sealed class Apps : AotFixTests.Apps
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
            EmitResult made = CSharpCompilation.Create("Kept", [CSharpSyntaxTree.ParseText(Library)], [.. References()], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)).Emit(library);
            Assert.True(made.Success, string.Join('\n', made.Diagnostics));
            Directory.CreateDirectory(Path.Combine(Folder, "feed"));
            File.WriteAllBytes(Path.Combine(Folder, "feed", $"{Kept}.1.0.0.nupkg"), StandInFeed.Package(Kept, "1.0.0", library: library));
        }

        private static IEnumerable<MetadataReference> References() =>
            ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal)).Select(p => MetadataReference.CreateFromFile(p));
    }
}
