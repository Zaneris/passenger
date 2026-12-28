using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Passenger says nothing of an app for native AOT that a real publish of it wouldn't say too, and leaves out nothing it
/// would: the apps of the SDK's own templates, and one with faults in its code and in a package, each published beside what was
/// said of it. Skipped where the compiler's packages, or the system's linker, aren't here.</summary>
public sealed partial class AotTemplatesTests(AotTemplatesTests.Apps apps) : IClassFixture<AotTemplatesTests.Apps>
{
    private static readonly string Runtime = RuntimeInformation.RuntimeIdentifier;

    /// <summary>The app with faults, without which a publish read wrongly would agree with a look that finds nothing.</summary>
    private const string Faulty = "Books";

    [AvaloniaFact]
    public void An_app_for_aot_is_told_what_its_publish_says_and_nothing_else()
    {
        Assert.SkipWhen(AotFixTests.Lacks is not null, $"No app is published with native AOT here: {AotFixTests.Lacks} is not in the package folder");
        using IDisposable hang = Limits.BeginHang();
        MainWindow window = apps.Open(null);
        AotReadiness readiness = window.Session.AotReadiness;
        AotProgram Of(string name) => Assert.Single(readiness.Now, p => PathNames.Same(p.Project, PathNames.Canonical(apps.ProjectAt(name))));
        Flow.Step("every app is looked through whole after a build", () =>
        {
            BuildOutcome? outcome = null;
            window.Build(BuildKind.Build, then: ended => outcome = ended);
            Ui.PumpUntil(() => outcome is not null, "the build", Restore.Limit);
            Assert.True(outcome!.Succeeded, $"The apps did not build: {string.Join('\n', outcome.Output)}");
            // One after another, each below all else the machine does.
            foreach (string name in (string[])[.. apps.Templates, Faulty])
            {
                Ui.PumpUntil(() => readiness.Now.Any(p => PathNames.Same(p.Project, PathNames.Canonical(apps.ProjectAt(name)))) || readiness.IsSettled, $"{name} to be looked through", TimeSpan.FromMinutes(5));
            }
            Ui.PumpUntil(() => readiness.IsSettled, "the looks to end", TimeSpan.FromMinutes(1));
            Assert.All([.. apps.Templates, Faulty], name => Assert.False(Of(name).Partial, $"{name} was looked through in part"));
        });
        string[] warned = [];
        foreach (string name in (string[])[Faulty, .. apps.Templates])
        {
            Flow.Step($"{name}: what was found is what its publish says", () =>
            {
                string[] said = Published(name), found = Lines(Of(name).Findings);
                Assert.True(said.SequenceEqual(found, StringComparer.Ordinal),
                    $"Told, and not by the publish:\n{string.Join('\n', found.Except(said))}\nSaid by the publish alone:\n{string.Join('\n', said.Except(found))}");
                warned = said.Length > 0 ? [.. warned, name] : warned;
            });
        }
        Flow.Step("Problems tells of the apps whose publish warns, and of no other", () =>
        {
            ProblemsModel problems = window.BottomPanel.Problems;
            Ui.WaitFor(() => problems.AotProblems is { Count: > 0 } && window.Session.UnstatedPackages.Now.All(p => p.Found is not null), "Problems to list what was found", TimeSpan.FromMinutes(1));
            Assert.Contains(Faulty, warned);
            Assert.Empty(window.Session.AotProblems.Endpoints);
            string At(string name) => Path.GetDirectoryName(PathNames.Canonical(apps.ProjectAt(name)))!;
            Assert.All(problems.AotProblems!, p => Assert.True(warned.Any(name => PathNames.IsUnder(p.Path!, At(name))), $"{p.Path}:{p.Position.Line} is told {p.Message}"));
            Assert.All(warned, name => Assert.True(problems.AotProblems!.Any(p => PathNames.IsUnder(p.Path!, At(name))), $"Nothing is told of {name}, whose publish warns"));
            Assert.All(window.Session.UnstatedPackages.Now, p => Assert.True(warned.Any(name => PathNames.IsUnder(p.Project, At(name))), $"{p.Id} is marked in {p.Project}: {p.Said.English}"));
        });
        window.Close();
    }

    /// <summary>What the compiler says as the app is published, each of a package's findings by itself: what .NET otherwise adds up to
    /// one line a package.</summary>
    private string[] Published(string name)
    {
        string folder = Path.GetDirectoryName(apps.ProjectAt(name))!;
        ChildResult result = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["publish", folder, "-r", Runtime, "-o", TestFolders.Create("published-"), "-p:TrimmerSingleWarn=false", "-nologo"], folder),
            null, TimeSpan.FromMinutes(5).Scaled(), CancellationToken.None)), $"{name} to be published", TimeSpan.FromMinutes(5) + TestFolders.Spare);
        Assert.SkipWhen(result.Output.Contains("aka.ms/nativeaot-prerequisites", StringComparison.Ordinal), $"This system has no linker to publish with: {result.Output}");
        Assert.True(result.Succeeded, $"{name} was not published:\n{result.Output}{result.Error}");
        // The C# compiler's own analyzers warn in the same codes; those are .NET's to show as the code is written.
        return Lines(result.Output.Split('\n').Where(l => l.Contains(" analysis warning IL", StringComparison.Ordinal)).Select(l => AotFindings.Read(Named().Replace(l.Trim(), string.Empty))).OfType<AotFinding>());
    }

    private static string[] Lines(IEnumerable<AotFinding> findings) =>
        [.. findings.Select(f => $"{f.Code} {Path.GetFileName(f.File)}:{f.Line} {f.Member}").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>The project MSBuild names at the end of a warning's line.</summary>
    [GeneratedRegex(@" \[[^\[\]]+proj\]$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Named();

    /// <summary>The app with faults, and one of each of the SDK's templates that make an app for native AOT, in a solution. A template's
    /// packages are taken at the version the package folder holds.</summary>
    public sealed class Apps : AotReadinessTests.Apps
    {
        private static readonly (string Template, string Name)[] Made = [("console", "ConsoleApp"), ("worker", "WorkerApp"), ("grpc", "GrpcApp"), ("webapiaot", "WebApp"), ("mcpserver", "McpApp")];

        /// <summary>The templates' apps here.</summary>
        public IReadOnlyList<string> Templates { get; } = [.. Made.Select(m => m.Name)];

        public string ProjectAt(string name) => PathOf($"{name}/{name}.csproj");

        public override async ValueTask InitializeAsync()
        {
            if (AotFixTests.Lacks is null)
            {
                foreach ((string template, string name) in Made)
                {
                    string[] arguments = ["new", template, "--output", PathOf(name), "--name", name, "--no-restore", .. template == "webapiaot" ? Array.Empty<string>() : ["--aot"]];
                    ChildResult made = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(arguments, Folder), limit: TimeSpan.FromMinutes(3));
                    Assert.True(made.Succeeded, $"dotnet {string.Join(' ', arguments)} failed:\n{made.Output}{made.Error}");
                    TakeWhatIsHere(ProjectAt(name));
                }
                TestFolders.Write(Folder, "Apps.slnx", $"<Solution>\n{string.Concat(Templates.Append(Faulty).Select(n => $"  <Project Path=\"{n}/{n}.csproj\" />\n"))}</Solution>\n");
            }
            await base.InitializeAsync();
        }

        private static void TakeWhatIsHere(string project)
        {
            XDocument document = XDocument.Load(project);
            foreach (XElement systems in document.Descendants("RuntimeIdentifiers"))
            {
                // Each system named has its own compiler restored, and only this one's is here.
                systems.Value = Runtime;
            }
            foreach (XElement package in document.Descendants("PackageReference"))
            {
                string held = Path.Combine(TestRun.Packages, package.Attribute("Include")!.Value.ToLowerInvariant()), version = package.Attribute("Version")!.Value;
                if (!Directory.Exists(Path.Combine(held, version)) && Directory.Exists(held)
                    && Directory.EnumerateDirectories(held).Select(v => Path.GetFileName(v)).Where(v => Version.TryParse(v, out _)).MaxBy(Version.Parse) is { } here)
                {
                    package.SetAttributeValue("Version", here);
                }
            }
            document.Save(project);
        }
    }
}
