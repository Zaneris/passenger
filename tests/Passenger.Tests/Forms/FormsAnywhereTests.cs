using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Conversion;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.Tests.Forms;

/// <summary>Run Windows Forms Apps on macOS and Linux over a solution as its author on Windows has it: an app and its library, a second app that uses WPF, a third for an older .NET with
/// its tests, and code that works on Windows alone. The look writes nothing and says each such place; what is agreed to is what is written, one step Undo takes back byte for byte; what then builds for Windows is what was.</summary>
public sealed class FormsAnywhereTests
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("forms-anywhere-"));

    private string Repository => Path.Combine(folder, "repository");

    [AvaloniaFact]
    public void A_solution_is_looked_at_and_changed_in_one_step_that_leaves_windows_build_as_it_was_and_undo_takes_back()
    {
        string version = Ui.Await(FormsPackage.PackAsync(folder, everySystem: true), "the package", TimeSpan.FromMinutes(4));
        Assert.Equal(Workspace.WinForms.FormsPackage.Version, version);
        MakeSolution();
        string app = Path.Combine(Repository, "Till");
        string[] forWindows = ["build", "-r", "win-x64", "-p:EnableWindowsTargeting=true"];
        IReadOnlyList<string> built = Ui.Await(FormsPackage.WindowsFilesAsync(app, forWindows), "the app's build for Windows as it was", TimeSpan.FromMinutes(4));
        MainWindow window = Ui.OpenFolder(Repository);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Dictionary<string, string?> planned;
        try
        {
            Dictionary<string, byte[]> before = UpgradeFrameworkTests.Files(Repository);
            Ui.WaitFor(() => window.WhyNotFormsAnywhere(null) is null, () => $"the solution's apps to be evaluated: {window.WhyNotFormsAnywhere(null)?.English}", TimeSpan.FromMinutes(1));
            SolutionStepDialog dialog = window.ShowFormsAnywhere(null) ?? throw new InvalidOperationException($"it didn't open: {window.Status}");
            Ui.WaitFor(() => dialog.Plans.Count > 0, "the look at the solution", TimeSpan.FromMinutes(3));
            DialogButtonsTests.Check(dialog);
            ProjectPlan Plan(string name) => dialog.Plans.Single(p => p.Name == name);
            Assert.Equal(["Goods", "Scales", "Scales.Tests", "Signs", "Till"], dialog.Plans.Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal(StepWords.FormsWithWpf("Signs"), Plan("Signs").Left);
            Assert.Equal([FormsAnywhere.PackageChange, FormsAnywhere.TargetingChange], Plan("Till").Changes.Select(c => c.Id));
            // One line for the three projects that are Windows' by their framework, in the solution's own file.
            Assert.Empty(Plan("Goods").Changes);
            Assert.Equal(["Directory.Build.props", "Till.csproj"], Plan("Till").Writes.Select(w => Path.GetFileName(w.Path)).Order(StringComparer.Ordinal));

            // One for an older .NET moves to one the package serves, and what uses it with it; it stays where the person says so.
            Assert.Equal([FrameworkUpgrade.ModernChange, CodeFixes.DesignerSaves, FormsAnywhere.PackageChange], Plan("Scales").Changes.Select(c => c.Id));
            Assert.Equal(("net10.0-windows", "net10.0-windows"), (Plan("Scales").Target, Plan("Scales.Tests").Target));
            UpgradeFrameworkTests.Tick(dialog, "Scales", FrameworkUpgrade.ModernChange, false);
            Ui.WaitFor(() => Plan("Scales").Target is null, "Scales to stay on its own .NET");
            Assert.Contains(StepWords.FormsServes(oldest: Workspace.WinForms.FormsPackage.Oldest, newest: Workspace.WinForms.FormsPackage.Newest, framework: "net8.0-windows"), Plan("Scales").Notes.Select(n => n.What));
            Assert.DoesNotContain(dialog.Plans.Where(p => p.Name.StartsWith("Scales", StringComparison.Ordinal)), p => p.Writes.Count > 0);
            UpgradeFrameworkTests.Tick(dialog, "Scales", FrameworkUpgrade.ModernChange, true);
            // The references of the .NET the tests run on are here, 10's only in a feed.
            Ui.WaitFor(() => Plan("Scales").Target is not null, "Scales to move again");
            dialog.Release.SelectedIndex = dialog.Looked.Offered.ToList().IndexOf(11);
            Ui.WaitFor(() => Plan("Scales").Target == "net11.0-windows" && Plan("Scales.Tests").Target == "net11.0-windows", () => $"the look at .NET 11: {Plan("Scales").Target}");

            // Each place where it is, in the library too; one that asks for Windows first is none.
            Assert.Equal([("Stock.cs", 6), ("Program.cs", 9)], dialog.Plans.Where(p => p.Name is "Goods" or "Till").SelectMany(p => p.Notes).Select(n => (Path.GetFileName(n.Path), n.Line)));
            UpgradeFrameworkTests.Same(before, Repository, "The look alone changed");

            UpgradeFrameworkTests.Tick(dialog, "Till", null, false);
            Ui.WaitFor(() => !dialog.Agreed.Any(p => p.Name == "Till"), "the app to be left out");
            UpgradeFrameworkTests.Tick(dialog, "Till", null, true);
            Ui.WaitFor(() => dialog.Agreed.Count == 3, "the app to be changed again");
            planned = dialog.Agreed.SelectMany(p => p.Writes).ToDictionary(w => w.Path, w => w.After);

            Ui.Click(dialog.Make);
            Ui.WaitFor(() => window.StepResult is not null, "the change to begin");
            Words? said = Ui.Await(window.StepResult!, "the change and its build", TimeSpan.FromMinutes(6));
            Assert.True(said == StepWords.FormsBuilt(planned.Count), $"{said?.English}\n{window.BottomPanel.Build.Document.Snapshot}");
            Dictionary<string, byte[]> after = UpgradeFrameworkTests.Files(Repository);
            string output = window.BottomPanel.Build.Document.Snapshot.ToString();
            Assert.All((string[])["Windows", "macOS", "Linux"], system => Assert.All((string[])["Till", "Scales"], name => Assert.Contains(StepWords.FormsBuildsFor(project: name, system: system).Shown, output, StringComparison.Ordinal)));
            Assert.Contains(CodeFixes.DesignerSavesMark, File.ReadAllText(Path.Combine(Repository, "Scales", "Gauge.cs")), StringComparison.Ordinal);
            Assert.Equal(planned.Keys.Order(StringComparer.Ordinal), after.Where(f => !before.TryGetValue(f.Key, out byte[]? was) || !was.AsSpan().SequenceEqual(f.Value)).Select(f => f.Key).Order(StringComparer.Ordinal));
            Assert.All(planned, write => Assert.Equal(write.Value, File.ReadAllText(write.Key)));
            // The builds for the three are apart from the person's own, which the C# server restores for no system meanwhile: another system's, as an own build may be in its system's folder.
            string another = OperatingSystem.IsLinux() ? "osx-arm64" : "linux-x64";
            Assert.DoesNotContain($"{another}\": {{", File.ReadAllText(Path.Combine(app, "obj", "project.assets.json")), StringComparison.Ordinal);
            Assert.Empty(Directory.GetDirectories(Path.Combine(app, "bin"), another, SearchOption.AllDirectories));
            Assert.Empty(Directory.GetFiles(Path.Combine(app, "bin"), OperatingSystem.IsLinux() ? "libpassenger_win32.dylib" : "libpassenger_win32.so", SearchOption.AllDirectories));
            Assert.Equal(["Gauge.cs", "Program.cs", "Stock.cs"], window.BottomPanel.Problems.UpgradeProblems.Select(p => Path.GetFileName(p.Path!)).Where(name => name.EndsWith(".cs", StringComparison.Ordinal)).Order(StringComparer.Ordinal));

            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => !File.ReadAllText(Path.Combine(app, "Till.csproj")).Contains(FormsPackage.Id, StringComparison.Ordinal), () => $"Undo to take it back: {window.Status}");
            Ui.Await(window.EditorArea.Commands.WrittenAsync(), "Undo's writes");
            UpgradeFrameworkTests.Same(before, Repository, "Undo did not put back");

            // An agent is told the same places, with nothing written.
            RefactorAnswer looked = Ui.Await(new PassengerTools(window).Refactor("forms_anywhere", describe: true), "the look for an agent", TimeSpan.FromMinutes(3));
            Assert.Equal(["Directory.Build.props", "Scales.Tests/Scales.Tests.csproj", "Scales/Gauge.cs", "Scales/Scales.csproj", "Till/Till.csproj"], looked.Files.Select(f => f.Path.Replace('\\', '/')).Order(StringComparer.Ordinal));
            Assert.Contains(looked.NotApplied, n => n.Contains("Program.cs:9", StringComparison.Ordinal));
            UpgradeFrameworkTests.Same(before, Repository, "An agent's look changed");
        }
        finally
        {
            window.Close();
        }
        // Built in the folder its symbols name, and with no window on it, whose own restore would take this one's place.
        Assert.All(planned, write => TestFolders.Write(Repository, PathNames.Relative(write.Key, Repository)!, write.Value!));
        Assert.Equal(built, Ui.Await(FormsPackage.WindowsFilesAsync(app, forWindows), "the app's build for Windows as it is now", TimeSpan.FromMinutes(4)));
    }

    /// <summary>An app for .NET Framework goes from the bar's one link through both looks, the second opening by itself once the first has built: each is a step of Undo of its own, and the bar
    /// stands as long as there is something to agree to.</summary>
    [AvaloniaFact]
    public void An_app_for_dotnet_framework_is_led_through_both_steps_from_one_link_each_its_own_undo()
    {
        Ui.Await(FormsPackage.PackAsync(folder, everySystem: true), "the package", TimeSpan.FromMinutes(4));
        string project = Path.Combine(Repository, "Till", "Till.csproj");
        Write("Shop.sln", UpgradeFrameworkTests.SolutionFile("Till"));
        Write("Till/Till.csproj", UpgradeFrameworkTests.Project("WinExe", "Till", "v4.8", 1, string.Concat(((string[])["System", "System.Drawing", "System.Windows.Forms"]).Select(name => UpgradeFrameworkTests.Item("Reference", name))) + UpgradeFrameworkTests.Item("Compile", "Program.cs")));
        Write("Till/Program.cs", "internal static class Program\n{\n    [System.STAThread]\n    private static void Main()\n    {\n        System.Diagnostics.Process.Start(\"regedit.exe\", \"help.txt\");\n        System.Windows.Forms.Application.Run(new System.Windows.Forms.Form());\n    }\n}\n");
        MainWindow window = Ui.OpenFolder(Repository);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Dictionary<string, byte[]> before = UpgradeFrameworkTests.Files(Repository);
            Banner bar = window.FindControl<Banner>("FormsBanner")!;
            Ui.WaitFor(() => bar.Said == StepWords.FormsBannerOlder(count: 1, project: "Till").Shown, () => $"the question over an app for .NET Framework: {bar.Said}", TimeSpan.FromMinutes(1));
            Ui.ClickButton(window, StepWords.FormsShowChanges.Shown);
            SolutionStepDialog upgrade = Looked(window, ActionTitles.UpgradeFramework.TrimmedEnd('…'));
            upgrade.Release.SelectedIndex = upgrade.Looked.Offered.ToList().IndexOf(11);
            Ui.WaitFor(() => upgrade.Plans.Single().Target == "net11.0-windows", () => $"the look at .NET 11: {upgrade.Plans.Single().Target}");
            Ui.Click(upgrade.Make);
            SolutionStepDialog forms = Looked(window, ActionTitles.FormsAnywhere.TrimmedEnd('…'));
            // Looked at as the upgrade left it, never as the C# server had it before.
            int line = File.ReadAllLines(Path.Combine(Repository, "Till", "Program.cs")).ToList().FindIndex(text => text.Contains("regedit", StringComparison.Ordinal)) + 1;
            Assert.Equal([("Program.cs", line)], forms.Plans.Single().Notes.Select(n => (Path.GetFileName(n.Path), n.Line)));
            string upgraded = File.ReadAllText(project);
            Assert.Contains("net11.0-windows", upgraded, StringComparison.Ordinal);
            Assert.DoesNotContain(FormsPackage.Id, upgraded, StringComparison.Ordinal);
            Assert.Equal(StepWords.FormsBanner(count: 1, project: "Till").Shown, bar.Said);

            Task<Words?>? first = window.StepResult;
            Ui.Click(forms.Make);
            Ui.WaitFor(() => window.StepResult != first, "the second change to begin");
            Words? said = Ui.Await(window.StepResult!, "the second change and its builds", TimeSpan.FromMinutes(6));
            Assert.True(File.ReadAllText(project).Contains(FormsPackage.Id, StringComparison.Ordinal), $"{said?.English}\n{window.BottomPanel.Build.Document.Snapshot}");
            Ui.WaitFor(() => bar.Said is null, () => $"the bar to go with the package there: {bar.Said}");

            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(project) == upgraded, () => $"one Undo to take the second step alone back: {window.Status}");
            Ui.Await(window.EditorArea.Commands.WrittenAsync(), "Undo's writes");
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllBytes(project).AsSpan().SequenceEqual(before[project]), () => $"another to take the first back: {window.Status}");
            Ui.Await(window.EditorArea.Commands.WrittenAsync(), "Undo's writes");
            UpgradeFrameworkTests.Same(before, Repository, "The two Undos did not put back");
        }
        finally
        {
            window.Close();
        }

        static SolutionStepDialog Looked(MainWindow window, Words title)
        {
            Ui.WaitFor(() => window.OwnedWindows.OfType<SolutionStepDialog>().Any(d => d.Title == title.Shown && d.Agreed.Count > 0), () => $"{title.English}: {window.Status}", TimeSpan.FromMinutes(6));
            return window.OwnedWindows.OfType<SolutionStepDialog>().Single();
        }
    }

    /// <summary>With no one file for all, each project says for itself that it is built elsewhere: an app whose library is left out of that stays, as does one of another .NET.</summary>
    [Fact]
    public async Task An_app_stays_where_what_it_needs_does_and_says_why()
    {
        const string Forms = FrameworkNames.WindowsForms;
        ProjectModel goods = Project("Goods", "Library", FormsPackage.Framework), till = Project("Till", "WinExe", FormsPackage.Framework, goods), old = Project("Old", "WinExe", "net9.0-windows"), desk = Project("Desk", "WinExe", "net48"),
            tests = Project("Tests", "Exe", FormsPackage.Framework, till);
        ProjectModel[] all = [till, goods, old, desk, tests];
        FormsAnywhere step = new((_, _) => Task.FromResult(WindowsPlaces.None), () => Task.FromResult<string?>(null), solution: null, isWhole: true);
        SolutionLook look = new([till, old, desk], all, _ => new Dictionary<string, string>(), (_, _) => throw new InvalidOperationException("nothing is evaluated"),
            path => all.Any(each => PathNames.Same(each.Path, path)) ? "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup />\n</Project>\n" : null, null!, null!);

        SolutionPlan proposed = await step.LookAsync(look, PlanChoices.Proposed, TestContext.Current.CancellationToken);
        Assert.Equal([FormsAnywhere.TargetingChange], Of(proposed, "Goods").Changes.Select(c => c.Id));
        Assert.Equal([FormsAnywhere.PackageChange, FormsAnywhere.TargetingChange], Of(proposed, "Till").Changes.Select(c => c.Id));
        Assert.Equal([FormsAnywhere.TargetingChange], Of(proposed, "Tests").Changes.Select(c => c.Id));
        // Neither says its framework itself, so nothing moves the first, and another step does the second.
        Assert.Contains(Of(proposed, "Old").Notes, n => n.What == ConversionWords.LeftFrameworkElsewhere);
        Assert.Contains(FormsAnywhere.UpgradeFirst, Of(proposed, "Desk").Notes.Select(n => n.What).Append(Of(proposed, "Desk").Left));

        // One with a component of COM's builds with Visual Studio alone, whatever its .NET.
        SolutionLook components = look with { Read = path => look.Read(path)?.Replace("</Project>", PathNames.Same(path, till.Path) ? "  <ItemGroup>\n    <COMReference Include=\"Ledger.Interop\" />\n  </ItemGroup>\n</Project>" : "</Project>", StringComparison.Ordinal) };
        SolutionPlan kept = await step.LookAsync(components, PlanChoices.Proposed, TestContext.Current.CancellationToken);
        Assert.Equal(ConversionWords.LeftCom("Ledger.Interop"), Of(kept, "Till").Left);
        Assert.Empty(kept.Projects.SelectMany(p => p.Writes));

        // One of them says no itself, and the others have a file of settings that all of them take.
        string props = Path.Combine(folder, "Directory.Build.props"), had = "<Project>\n\t<PropertyGroup>\n\t\t<Company>Us</Company>\n\t</PropertyGroup>\n</Project>\n";
        SolutionLook shared = look with { Read = path => PathNames.Same(path, props) ? had : look.Read(path) is { } text && PathNames.Same(path, goods.Path) ? text.Replace("<PropertyGroup />", "<PropertyGroup>\n    <EnableWindowsTargeting>false</EnableWindowsTargeting>\n  </PropertyGroup>", StringComparison.Ordinal) : look.Read(path) };
        SolutionPlan once = await step.LookAsync(shared, PlanChoices.Proposed, TestContext.Current.CancellationToken);
        Assert.Equal(StepWords.FormsTargetingOwn("Goods"), Assert.Single(Of(once, "Goods").Changes).Why);
        Assert.Contains("<EnableWindowsTargeting>true</EnableWindowsTargeting>", Assert.Single(Of(once, "Goods").Writes).After, StringComparison.Ordinal);
        PlannedWrite one = Assert.Single(Of(once, "Till").Writes, w => PathNames.Same(w.Path, props));
        Assert.Equal((had, had.Replace("</Company>\n", "</Company>\n\t\t<EnableWindowsTargeting>true</EnableWindowsTargeting>\n", StringComparison.Ordinal)), (one.Before, one.After));
        Assert.DoesNotContain(once.Projects, p => p.Name == "Tests");

        // Half typed, that file is left as it is, never written as gone, which a step deletes (#4239).
        SolutionPlan typed = await step.LookAsync(shared with { Read = path => PathNames.Same(path, props) ? "<Project>\n\t<Prop" : shared.Read(path) }, PlanChoices.Proposed, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(typed.Projects.SelectMany(p => p.Writes), w => w.After is null || PathNames.Same(w.Path, props));
        Assert.Contains(Of(typed, "Till").Notes, n => n.Breaks && PathNames.Same(n.Path, props));
        Assert.Equal([FormsAnywhere.PackageChange], Of(typed, "Till").Changes.Select(c => c.Id));

        SolutionPlan without = await step.LookAsync(look, new PlanChoices(new HashSet<string>(PathNames.Comparer) { goods.Path }, new Dictionary<(string, string), bool>()), TestContext.Current.CancellationToken);
        Assert.Equal(StepWords.FormsHeldBy("Goods"), Of(without, "Till").Left);
        Assert.Empty(without.Projects.SelectMany(p => p.Writes));

        // A library that references the app that uses it, as a merge can leave it, is looked at as any (#4142).
        SolutionPlan round = await step.LookAsync(look with { All = [till, goods with { ProjectReferences = [till.Path] }, old, desk, tests] }, PlanChoices.Proposed, TestContext.Current.CancellationToken);
        Assert.Equal([FormsAnywhere.PackageChange, FormsAnywhere.TargetingChange], Of(round, "Till").Changes.Select(c => c.Id));
        Assert.Single(round.Projects, p => p.Name == "Goods");

        static ProjectPlan Of(SolutionPlan plan, string name) => plan.Projects.Single(p => p.Name == name);

        ProjectModel Project(string name, string output, string framework, params ProjectModel[] references)
        {
            string path = Path.Combine(folder, name, name + ".csproj");
            return new(path, name, output, [framework], [], [.. references.Select(each => each.Path)], true)
            {
                Evaluated = new EvaluatedProject
                {
                    Path = path, TargetFrameworks = [framework], IsTestProject = name == "Tests",
                    // As a restore from before an Undo leaves it in obj: an app that has the package, by its evaluation and not by its file.
                    Properties = new Dictionary<string, EvaluatedProperty> { [CarriedProperties.PassengerFormsOwnProgram] = new("true", Own: false) },
                    Dependencies = [new FrameworkDependencies(null, [], []) { FrameworkReferences = [Forms], WindowsTargeting = true }],
                },
            };
        }
    }

    private void MakeSolution()
    {
        Write("Shop.slnx", """<Solution><Project Path="Goods/Goods.csproj" /><Project Path="Signs/Signs.csproj" /><Project Path="Till/Till.csproj" /><Project Path="Scales/Scales.csproj" /><Project Path="Scales.Tests/Scales.Tests.csproj" /></Solution>""");
        Write("Goods/Goods.csproj", Project("Library", "<UseWindowsForms>true</UseWindowsForms>", string.Empty));
        Write("Goods/Stock.cs", """
            namespace Goods;

            public static class Stock
            {
                public static string Path(string file) => file;
                public static string Name(string file) { string full = System.IO.Path.GetFullPath(file); return full.Substring(full.LastIndexOf('\\') + 1); }
            }
            """);
        // Every build of the app goes to one folder, as in a project that came from .NET Framework.
        Write("Till/Till.csproj", Project("WinExe", "<UseWindowsForms>true</UseWindowsForms><OutputPath>bin/Debug/</OutputPath><AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath><AppendRuntimeIdentifierToOutputPath>false</AppendRuntimeIdentifierToOutputPath>", """<ProjectReference Include="../Goods/Goods.csproj" />"""));
        Write("Till/Program.cs", """
            using System.Diagnostics;

            internal static class Program
            {
                [STAThread]
                private static void Main()
                {
                    Button help = new() { Text = Goods.Stock.Name("help.txt") };
                    help.Click += (_, _) => Process.Start("regedit.exe", "help.txt");
                    if (OperatingSystem.IsWindows())
                    {
                        Process.Start("notepad.exe");
                    }
                    Application.Run(new Form { Controls = { help } });
                }
            }
            """);
        Write("Signs/Signs.csproj", Project("WinExe", "<UseWindowsForms>true</UseWindowsForms><UseWPF>true</UseWPF>", string.Empty));
        Write("Signs/Program.cs", "internal static class Program { [STAThread] private static void Main() => System.Windows.Forms.Application.Run(new System.Windows.Forms.Form()); }");

        Write("Scales/Scales.csproj", Project("WinExe", "<UseWindowsForms>true</UseWindowsForms>", string.Empty, "net8.0-windows"));
        Write("Scales/Gauge.cs", """
            namespace Scales;

            public sealed class Gauge : UserControl
            {
                public int Weight { get; set; }
            }
            """);
        Write("Scales/Program.cs", "internal static class Program { [STAThread] private static void Main() => Application.Run(new Form { Controls = { new Scales.Gauge { Weight = 1 } } }); }");
        Write("Scales.Tests/Scales.Tests.csproj", Project("Library", "<UseWindowsForms>true</UseWindowsForms>", """<ProjectReference Include="../Scales/Scales.csproj" />""", "net8.0-windows"));
        Write("Scales.Tests/GaugeTests.cs", "namespace Scales.Tests;\n\npublic static class GaugeTests\n{\n    public static bool Weighs() => new Gauge { Weight = 2 }.Weight == 2;\n}\n");

        static string Project(string output, string uses, string items, string? framework = null) => $"""
            <Project Sdk="Microsoft.NET.Sdk">

              <PropertyGroup>
                <OutputType>{output}</OutputType>
                <TargetFramework>{framework ?? FormsPackage.Framework}</TargetFramework>
                {uses}
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>

              <ItemGroup>
                {items}
              </ItemGroup>

            </Project>
            """;
    }

    private void Write(string name, string text)
    {
        string file = Path.Combine(Repository, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
