using System.Text.RegularExpressions;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Conversion;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Upgrade Projects to a Newer .NET over a solution Visual Studio made: a Windows Forms app with a picture, an icon, a
/// manifest and a build event, a library of its own with a NuGet package and a text resource, a second app on 4.5 that has to
/// move for its picture, a WPF app with a library of WPF controls, a web project and one that uses it, which both stay, as does one
/// on an assembly nothing says the file of, and a WPF app too old for anything but modern .NET.
/// The look writes nothing; the upgrade is one command Undo takes back byte for byte; what builds then is the program there
/// was. The move to modern .NET, a choice of its own, is left out there and made over a solution without Windows Forms, whose
/// references no test has.</summary>
[AboutMacOS("builds .NET Framework projects off Windows, as on macOS")]
public sealed class UpgradeFrameworkTests
{
    [AvaloniaFact]
    public void A_visual_studio_solution_converts_in_one_step_builds_the_same_programs_and_undo_puts_it_back()
    {
        string folder = Solution();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Dictionary<string, byte[]> before = Files(folder);
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsClassic) == 9, () => $"the solution's classic projects to be evaluated: {string.Join(", ", window.Session.Projects.Select(p => $"{p.Name} {p.IsClassic} {p.Problem}"))}");
            // Two are Windows Forms apps with no WPF beside them, whose question speaks for the older format too; a No to it is one to both.
            Banner banner = window.FindControl<Banner>("ClassicBanner")!, forms = window.FindControl<Banner>("FormsBanner")!;
            Ui.WaitFor(() => forms.Said is not null, "the question over the classic solution");
            Assert.Equal(StepWords.FormsBannerOlder(count: 2, project: window.Session.Projects.First(p => p.Name is "Shop" or "Till").Name).Shown, forms.Said);
            Assert.True(banner.Said is null, $"Two banners stand at once: {banner.Said}");
            Ui.ClickButton(window, StepWords.FormsNo.Shown);
            Assert.Equal((null, null), (forms.Said, banner.Said));

            SolutionStepDialog dialog = Opened(window, null);
            StayOnFramework(dialog);
            ProjectPlan Plan(string name) => dialog.Plans.Single(p => p.Name == name);
            Assert.Equal((ConversionWords.LeftWeb, ConversionWords.LeftReferences("Portal")), (Plan("Portal").Left, Plan("Links").Left));
            // Its own .NET Framework is older than any WPF is converted for, so it waits for the person's word, or for modern .NET.
            Words release = ModernProject.Release(dialog.Looked.Major!.Value);
            Assert.Equal((ConversionWords.LeftEither(version: "4.6.2", framework: release), (int?)null), (Plan("Album").Left, Plan("Album").LeftLine));
            Assert.Equal(Clauses.Then(ConversionWords.FrameworkForWpf("4.5"), ConversionWords.NeededToRun("4.6.2")), Assert.Single(Plan("Album").Changes, c => c.Id == ClassicProjects.FrameworkChange).Why);
            // Moving on from 2.0 would not be enough for it, so it isn't asked.
            Assert.Equal(ConversionWords.LeftAssembly("Vendor.Grid"), Plan("Grids").Left);
            Assert.Empty(Plan("Grids").Changes);
            Assert.All((string[])["Core", "Shop", "Till", "Signs", "Kiosk"], name => Assert.True(Plan(name).Left is null, $"{name} stays as it is: {Plan(name).Left?.English}"));
            PlannedChange raised = Assert.Single(Plan("Till").Changes, c => c.Id == ClassicProjects.FrameworkChange);
            Assert.Equal((ConversionWords.FrameworkRaised(to: "4.6.2", from: "4.5"), true, true), (raised.What, raised.Optional, raised.Chosen));
            Assert.Equal(Clauses.Then(ConversionWords.FrameworkForPictures, ConversionWords.NeededToRun("4.6.2")), raised.Why);
            Assert.Contains(Plan("Core").Changes, c => c.What == ConversionWords.PackagesMoved(1));
            Assert.Contains(Plan("Shop").Changes, c => c.What == ConversionWords.FilesLeftOut(1));

            // Core left out takes the app that references it along, and the change Till needs leaves it whole.
            Tick(dialog, "Core", null, false);
            Ui.WaitFor(() => Plan("Shop").Left == ConversionWords.LeftReferences("Core"), () => $"Shop to stay with Core: {Plan("Shop").Left?.English}");
            Tick(dialog, "Till", ClassicProjects.FrameworkChange, false);
            Ui.WaitFor(() => Plan("Till").Left == ConversionWords.LeftEither(version: "4.6.2", framework: release), () => $"Till to stay on 4.5: {Plan("Till").Left?.English}");
            Tick(dialog, "Signs", null, false);
            Ui.WaitFor(() => Plan("Kiosk").Left == ConversionWords.LeftReferences("Signs"), () => $"Kiosk to stay with Signs: {Plan("Kiosk").Left?.English}");
            Assert.False(dialog.Make.IsEnabled, "Upgrade stays lit with every project left out");
            Tick(dialog, "Till", ClassicProjects.FrameworkChange, true);
            Tick(dialog, "Core", null, true);
            Tick(dialog, "Signs", null, true);
            Ui.WaitFor(() => dialog.Agreed.Count == 5, () => $"the five projects to be converted again: {string.Join("; ", dialog.Plans.Select(p => $"{p.Name}: {p.Left?.English}"))}");
            Same(before, folder, "The look alone changed");

            Ui.Click(dialog.Make);
            Ui.WaitFor(() => window.StepResult is not null, "the conversion to begin");
            Words? said = Ui.Await(window.StepResult!, "the conversion and its build", TimeSpan.FromMinutes(6));
            Assert.True(said == StepWords.ConvertedBuilt(5), $"{said?.English}\n{window.BottomPanel.Build.Document.Snapshot}\n{File.ReadAllText(Path.Combine(folder, "Shop", "Shop.csproj"))}");
            Assert.False(File.Exists(Path.Combine(folder, "Core", "packages.config")), "packages.config stayed beside the package references made of it");
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsClassic) == 4, "the converted projects to be read again");

            Assert.All(before.Where(f => dialog.Plans.Any(p => p.Left is not null && PathNames.IsUnder(f.Key, Path.GetDirectoryName(p.Project)!))),
                file => Assert.True(file.Value.AsSpan().SequenceEqual(File.ReadAllBytes(file.Key)), $"{file.Key} was written though its project stays as it is"));

            Built shop = Built.Of(Path.Combine(folder, "Shop", "bin", "Debug", "Shop.exe"));
            Assert.Equal(("Shop", new Version(2, 3, 0, 0)), (shop.Name, shop.Version));
            Assert.Equal(["Shop.Front.MainForm.resources", "Shop.Properties.Resources.resources"], shop.Resources);
            Assert.True(shop.Types.Contains("MainForm") && !shop.Types.Contains("Unused"), $"Shop.exe holds other code than its project listed: {string.Join(", ", shop.Types)}");
            Assert.True(shop.Icon, "Shop.exe lost its icon and manifest");
            Assert.True(File.Exists(Path.Combine(folder, "Shop", "bin", "Debug", "built.txt")), "The build event did not run in the output folder");
            Built core = Built.Of(Path.Combine(folder, "Core", "bin", "Debug", "Core.dll"));
            Assert.Equal(["Core.Words.resources"], core.Resources);
            Assert.Contains("Newtonsoft.Json", core.References);
            Built kiosk = Built.Of(Path.Combine(folder, "Kiosk", "bin", "Debug", "Kiosk.exe"));
            Assert.Equal(["app.baml", "images/logo.png", "splash.png", "views/look.baml", "views/main.baml"], kiosk.Packed);
            Assert.Equal(["notes/about.txt"], kiosk.Loose);
            Assert.True(kiosk.Types.Contains("Main") && !kiosk.Types.Contains("Stale"), $"Kiosk.exe holds other XAML than its project listed: {string.Join(", ", kiosk.Types)}");
            Assert.Equal(["themes/generic.baml"], Built.Of(Path.Combine(folder, "Signs", "bin", "Debug", "Signs.dll")).Packed);

            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.Exists(Path.Combine(folder, "Core", "packages.config")), () => $"Undo to bring packages.config back: {window.Status}");
            Ui.Await(window.EditorArea.Commands.WrittenAsync(), "Undo's writes");
            Same(before, folder, "Undo did not put back");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>On Windows, the programs .NET Framework's own MSBuild makes of the solution as it was, Windows Forms' and WPF's, and those
    /// built of it once converted hold the same types, resources, XAML, version and references, and the converted ones show their
    /// pictures, WPF's its library's control by its theme too.</summary>
    [AvaloniaFact]
    public void On_windows_the_converted_program_is_the_one_net_frameworks_own_msbuild_made_and_it_runs()
    {
        string msbuild = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Microsoft.NET", "Framework64", "v4.0.30319", "MSBuild.exe");
        Assert.SkipUnless(OperatingSystem.IsWindows() && File.Exists(msbuild), ".NET Framework's own MSBuild builds only on Windows");
        string folder = Solution();
        (string Name, string File)[] programs = [("Till", "Till.exe"), ("Kiosk", "Signs.dll"), ("Kiosk", "Kiosk.exe")];
        foreach (string name in programs.Select(p => p.Name).Distinct())
        {
            using Process classic = Process.Start(new ProcessStartInfo(msbuild, ["/nologo", "/v:m", Path.Combine(folder, name, $"{name}.csproj")]) { RedirectStandardOutput = true })!;
            string output = classic.StandardOutput.ReadToEnd();
            classic.WaitForExit();
            Assert.True(classic.ExitCode == 0, $".NET Framework's own MSBuild did not build {name}'s classic project:\n{output}");
        }
        string Program((string Name, string File) of) => Path.Combine(folder, of.Name, "bin", "Debug", of.File);
        Dictionary<string, Built> made = programs.ToDictionary(p => p.File, p => Built.Of(Program(p)));
        Assert.All(programs, p => File.Delete(Program(p)));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsClassic) == 9, "the solution's classic projects to be evaluated");
            foreach ((string name, string[] together) in new[] { ("Till", (string[])["Till"]), ("Kiosk", ["Signs", "Kiosk"]) })
            {
                Task<Words?>? last = window.StepResult;
                SolutionStepDialog dialog = Opened(window, Path.Combine(folder, name, $"{name}.csproj"));
                StayOnFramework(dialog);
                Assert.Equal(together, dialog.Plans.Select(p => p.Name));
                Ui.Click(dialog.Make);
                Ui.WaitFor(() => window.StepResult is { } step && step != last, $"{name}'s conversion to begin");
                Words? said = Ui.Await(window.StepResult!, $"{name}'s conversion and its build", TimeSpan.FromMinutes(6));
                Assert.True(said == StepWords.ConvertedBuilt(together.Length), $"{said?.English}\n{window.BottomPanel.Build.Document.Snapshot}");
            }
        }
        finally
        {
            window.Close();
        }
        foreach ((string Name, string File) program in programs)
        {
            (Built before, Built after) = (made[program.File], Built.Of(Program(program)));
            Assert.Equal((before.Name, before.Version, before.Icon), (after.Name, after.Version, after.Icon));
            Assert.Equal(before.Resources, after.Resources);
            Assert.Equal(before.Packed, after.Packed);
            Assert.Equal(before.Loose, after.Loose);
            Assert.Equal(before.Types, after.Types);
            Assert.Equal(before.References, after.References);
        }
        foreach ((string program, string shows) in new[] { (Program(programs[0]), "8x8"), (Program(programs[2]), "8x8 Navy signed") })
        {
            using Process run = Process.Start(new ProcessStartInfo(program) { RedirectStandardOutput = true, UseShellExecute = false })!;
            Assert.Equal(shows, run.StandardOutput.ReadToEnd().Trim());
        }
    }

    /// <summary>An agent's describe answers what would change, what stays and why, with nothing written; the change itself makes
    /// the same files.</summary>
    [AvaloniaFact]
    public void An_agent_reads_the_look_and_makes_the_conversion_it_was_shown()
    {
        string folder = Solution();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsClassic) == 9, "the solution's classic projects to be evaluated");
            Dictionary<string, byte[]> before = Files(folder);
            PassengerTools tools = new(window);
            RefactorAnswer looked = Ui.Await(tools.Refactor("upgrade_dotnet", describe: true, options: Options("Shop:modern", "Till:modern", "Kiosk:modern", "Album:modern")), "the look for an agent", TimeSpan.FromMinutes(3));
            Assert.Equal(["Core/Core.csproj", "Core/packages.config", "Kiosk/Kiosk.csproj", "Shop/Shop.csproj", "Signs/Signs.csproj", "Till/App.config", "Till/Till.csproj"], looked.Files.Select(f => f.Path.Replace('\\', '/')).Order(StringComparer.Ordinal));
            Assert.Contains(looked.NotApplied, n => n.Contains("Portal.csproj", StringComparison.Ordinal) && n.Contains(ConversionWords.LeftWeb.English, StringComparison.Ordinal));
            Same(before, folder, "An agent's look changed");
            RefactorAnswer made = Ui.Await(tools.Refactor("upgrade_dotnet", options: Options("Till", "Core:modern", "Signs", "Album")), "an agent's conversion", TimeSpan.FromMinutes(6));
            Assert.Equal(StepWords.ConvertedBuilt(2).English, made.Said);
            Assert.DoesNotContain(made.Files, f => f.Path.Contains("Till", StringComparison.Ordinal));

            // A WPF app of 4.0 goes from its old format to modern .NET in one step, its settings' classes among what WPF brings there.
            RefactorAnswer album = Ui.Await(tools.Refactor("upgrade_dotnet", describe: true, path: "Album/Album.csproj"), "the look at an old WPF app", TimeSpan.FromMinutes(3));
            Assert.Equal(["Album/Album.csproj"], album.Files.Select(f => f.Path.Replace('\\', '/')));
            Assert.Empty(album.NotApplied);

            // Whether it builds isn't asked: Windows Forms' references are in no test's reach.
            string form = Path.Combine(folder, "Till", "MainForm.cs");
            Ui.Await(tools.Refactor("upgrade_dotnet", path: "Till/Till.csproj", options: System.Text.Json.JsonSerializer.SerializeToElement(new { release = 11 })), "an agent's move to .NET 11", TimeSpan.FromMinutes(6));
            Assert.Contains(CodeFixes.DesignerSavesMark, File.ReadAllText(form), StringComparison.Ordinal);
            Words done = ConversionWords.DesignerSavesDone(count: 1, from: ModernProject.Left("net48"), framework: ModernProject.Release(11));
            Ui.WaitFor(() => window.BottomPanel.Problems.UpgradeProblems.Any(p => p.Path == form && p.Worded?.English == done.English), "the Upgrade tab to say what was marked in the form");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A folder renamed leaves the solution naming a path where nothing is: the project is upgraded all the same, by its name or its path, what the solution holds
    /// that is there as well, and what isn't there is said with its path.</summary>
    [AvaloniaFact]
    public void A_project_is_judged_by_its_own_file_whatever_the_solution_beside_it_knows_of_it()
    {
        string folder = Solution(), core = Path.Combine(folder, "Core", "Core.csproj"), gone = Path.Combine(folder, "Before", "Core.csproj");
        File.WriteAllText(Path.Combine(folder, "Shop.sln"), SolutionFile("Core", "Portal").Replace(@"Core\Core.csproj", @"Before\Core.csproj", StringComparison.Ordinal));
        TaskCompletionSource evaluated = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(folder);
        Task held = window.Session.Models.HoldEvaluation(Path.Combine(folder, "Portal", "Portal.csproj"), evaluated.Task);
        try
        {
            // Right after opening MSBuild hasn't said a word of any project: their files are asked.
            Ui.PumpUntil(() => held.IsCompleted, "the first round to hold Portal's evaluation", TimeSpan.FromMinutes(1));
            Assert.DoesNotContain(window.Session.Projects, p => p.IsEvaluated);
            SolutionStepDialog early = window.ShowUpgrade(null) ?? throw new InvalidOperationException($"it didn't open: {window.Status}");
            Ui.PumpUntil(() => early.Plans.Count > 0, "the look at projects not evaluated yet", TimeSpan.FromMinutes(3));
            Assert.Contains(early.Plans, p => p.Name == "Portal" && p.Left == ConversionWords.LeftWeb);
            early.Close();
            evaluated.SetResult();
            Ui.WaitFor(() => window.Session.Projects.Any(p => p.IsClassic), "the project the solution holds to be evaluated");
            Assert.DoesNotContain(window.Session.Projects, p => PathNames.Same(p.Path, core));
            SolutionStepDialog dialog = Opened(window, core);
            Assert.Equal(core, Assert.Single(dialog.Plans).Project);
            dialog.Close();

            PassengerTools tools = new(window);
            Exception refused = Assert.ThrowsAny<Exception>(() => Ui.Await(tools.Refactor("upgrade_dotnet", describe: true, path: "Before/Core.csproj"), "a project that isn't there to be refused"));
            Assert.Contains(ConversionWords.LeftGone(PathNames.Shown(gone, null)).English, refused.ToString(), StringComparison.Ordinal);
            RefactorAnswer all = Ui.Await(tools.Refactor("upgrade_dotnet", describe: true), "the look at all the solution holds", TimeSpan.FromMinutes(3));
            Assert.Contains(all.NotApplied, n => n.Contains(ConversionWords.LeftGone(PathNames.Shown(gone, null)).English, StringComparison.Ordinal));
            Assert.Contains(all.NotApplied, n => n.Contains("Portal.csproj", StringComparison.Ordinal) && n.Contains(ConversionWords.LeftWeb.English, StringComparison.Ordinal));
            // Named as the solution names it, and by its path with what it references, of which the solution knows nothing either.
            foreach ((string asked, string[] files) in new[] { ("Core", (string[])["Core/Core.csproj", "Core/packages.config"]), ("Shop/Shop.csproj", ["Core/Core.csproj", "Core/packages.config", "Shop/Shop.csproj"]) })
            {
                RefactorAnswer looked = Ui.Await(tools.Refactor("upgrade_dotnet", describe: true, path: asked), $"the look at {asked}", TimeSpan.FromMinutes(3));
                Assert.Empty(files.Except(looked.Files.Select(f => f.Path.Replace('\\', '/'))));
            }
            RefactorAnswer made = Ui.Await(tools.Refactor("upgrade_dotnet", path: "Core", options: Options("Core:modern")), "the conversion of a project the solution doesn't hold", TimeSpan.FromMinutes(6));
            Assert.Equal(StepWords.ConvertedBuilt(1).English, made.Said);
        }
        finally
        {
            evaluated.TrySetResult();
            window.Close();
        }
    }

    /// <summary>A Visual Basic library, which the upgrade leaves as it is, is listed saying so, and the C# program that uses it says that it stays for it.</summary>
    [AvaloniaFact]
    public void A_project_in_visual_basic_is_said_to_stay_as_it_is()
    {
        string folder = PathNames.Canonical(TestFolders.Create("upgrade-basic-"));
        TestFolders.Write(folder, "Core/Core.vbproj", Project("Library", "Core", "v4.8", 1, Item("Reference", "System") + Item("Compile", "Said.vb")).Replace("CSharp.targets", "VisualBasic.targets", StringComparison.Ordinal));
        TestFolders.Write(folder, "Core/Said.vb", "Public Module Said\n    Public Const Words As String = \"said\"\nEnd Module\n");
        string app = TestFolders.Write(folder, "App/App.csproj", Project("Exe", "App", "v4.8", 2, Item("Reference", "System") + Item("Compile", "Program.cs") + Item("ProjectReference", @"..\Core\Core.vbproj", ("Project", Guid(1)), ("Name", "Core"))));
        TestFolders.Write(folder, "App/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n        System.Console.Write(Core.Said.Words);\n    }\n}\n");
        TestFolders.Write(folder, "Both.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Core/Core.vbproj\" />\n</Solution>\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Session.Projects is { Count: 2 } read && read.All(p => p.IsEvaluated), "the two projects to be evaluated");
            SolutionStepDialog dialog = Opened(window, null);
            Assert.Equal(ConversionWords.LeftLanguage, dialog.Plans.Single(p => p.Name == "Core").Left);
            ProjectPlan plan = dialog.Plans.Single(p => PathNames.Same(p.Project, app));
            Assert.Contains(ConversionWords.ModernStays(from: ModernProject.Left("net48"), why: ConversionWords.ModernUses("Core")), plan.Notes.Select(n => n.What));
            dialog.Close();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A program that uses a COM component converts with it, and moves on to .NET for Windows, built by Passenger and saying the same on
    /// Windows each time; elsewhere its files are written alike and its build says what it needs.</summary>
    [AvaloniaFact]
    public void A_program_that_uses_a_com_component_converts_and_moves_to_dotnet_with_it()
    {
        string folder = PathNames.Canonical(TestFolders.Create("upgrade-com-")), file = Path.Combine(folder, "Updates", "Updates.csproj");
        TestFolders.Write(folder, "Updates/Updates.csproj", Project("Exe", "Updates", "4.7.2", 1, Item("Compile", "Program.cs") + Item("COMReference", "WUApiLib", ("Guid", "{B596CC9F-56E5-419E-A622-E01BB457431E}"),
            ("VersionMajor", "2"), ("VersionMinor", "0"), ("Lcid", "0"), ("WrapperTool", "tlbimp"), ("EmbedInteropTypes", "True"))));
        TestFolders.Write(folder, "Updates/Program.cs", "namespace Updates\n{\n    internal static class Program\n    {\n        private static void Main()\n        {\n"
            + "            System.Console.Write(new WUApiLib.UpdateSession().CreateUpdateSearcher().GetTotalHistoryCount() >= 0);\n        }\n    }\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsClassic) == 1, "the project to be evaluated");
            Flow.Step("it converts, the component as it was", () => Upgraded(stays: true, "<TargetFramework>net472</TargetFramework>"));
            Flow.Step("it moves to .NET for Windows", () => Upgraded(stays: false, "-windows</TargetFramework>"));
        }
        finally
        {
            window.Close();
        }

        void Upgraded(bool stays, string framework)
        {
            SolutionStepDialog dialog = Opened(window, null);
            if (stays)
            {
                StayOnFramework(dialog);
            }
            ProjectPlan plan = Assert.Single(dialog.Plans);
            Assert.True(plan.Left is null, $"It stays as it is: {plan.Left?.English}");
            Assert.Contains(ConversionWords.ComCarried("WUApiLib"), plan.Notes.Select(n => n.What));
            Task<Words?>? before = window.StepResult;
            Ui.Click(dialog.Make);
            Ui.WaitFor(() => window.StepResult != before, "the change to begin");
            Words? said = Ui.Await(window.StepResult!, "the change and its build", TimeSpan.FromMinutes(6));
            string written = File.ReadAllText(file);
            Assert.True(written.Contains(framework, StringComparison.Ordinal) && written.Contains("<COMReference Include=\"WUApiLib\">", StringComparison.Ordinal), written);
            string log = window.BottomPanel.Build.Document.Snapshot.ToString();
            if (!OperatingSystem.IsWindows())
            {
                Assert.Contains("PNF0006", log, StringComparison.Ordinal);
                return;
            }
            Assert.DoesNotContain(window.Session.Problems, p => p.Severity == ProblemSeverity.Error);
            string program = Directory.EnumerateFiles(Path.Combine(folder, "Updates", "bin"), "Updates.exe", SearchOption.AllDirectories).MaxBy(File.GetLastWriteTimeUtc) ?? throw new Xunit.Sdk.XunitException($"{said?.English}\n{log}");
            ChildResult ran = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.Command(program, []), limit: Restore.Limit), "the program to run");
            Assert.Equal((0, "True"), (ran.ExitCode, ran.Output.Trim()));
        }
    }

    /// <summary>What an agent leaves out, one project of several that move together naming the choice of them all.</summary>
    private static System.Text.Json.JsonElement Options(params string[] leaveOut) => System.Text.Json.JsonSerializer.SerializeToElement(new { leaveOut });

    private static SolutionStepDialog Opened(MainWindow window, string? project)
    {
        Assert.True(window.ShowUpgrade(project) is not null, $"Upgrade Projects to a Newer .NET did not open: {window.Status}");
        SolutionStepDialog dialog = Assert.Single(window.OwnedWindows.OfType<SolutionStepDialog>());
        Ui.WaitFor(() => dialog.Plans.Count > 0, "the look at the projects", TimeSpan.FromMinutes(3));
        return DialogButtonsTests.Check(dialog);
    }

    /// <summary>Every project left on .NET Framework, its format alone taken on.</summary>
    private static void StayOnFramework(SolutionStepDialog dialog)
    {
        while (dialog.Plans.FirstOrDefault(p => p.Changes.Any(c => c is { Id: FrameworkUpgrade.ModernChange, Chosen: true })) is { } moving)
        {
            Tick(dialog, moving.Name, FrameworkUpgrade.ModernChange, false);
            Ui.WaitFor(() => dialog.Plans.Single(p => p.Project == moving.Project).Target is null, $"{moving.Name} to stay on .NET Framework");
        }
    }

    /// <summary>What modern .NET hasn't is found with nothing written: the project using it is left out of the move by itself and its
    /// note stays in Problems until seen to; the others move together, their code's sure changes made, and build.</summary>
    [AvaloniaFact]
    public void What_modern_net_has_moves_to_it_and_what_it_has_not_is_listed_until_seen_to()
    {
        string folder = Tools();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Dictionary<string, byte[]> before = Files(folder);
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsClassic) == 3, "the solution's classic projects to be evaluated");
            SolutionStepDialog dialog = Opened(window, null);
            ProjectPlan Plan(string name) => dialog.Plans.Single(p => p.Name == name);
            PlannedChange Modern(string name) => Plan(name).Changes.Single(c => c.Id == FrameworkUpgrade.ModernChange);
            Assert.True(dialog.Release.SelectedIndex == 0 && dialog.Looked.Offered[0] == ModernProject.Offered(11, DateTime.Today)[0], $"another .NET than the one supported long is proposed: {string.Join(", ", dialog.Looked.Offered)}");
            Assert.Equal((false, true, true), (Modern("Remote").Chosen, Modern("Stats").Chosen, Modern("Report").Chosen));
            PlannedNote gone = Assert.Single(Plan("Remote").Notes, n => n.Breaks);
            Assert.Equal((Path.Combine(folder, "Remote", "Server.cs"), 5), (gone.Path, gone.Line));

            // No feed answers here: a package its code takes comes at a version there is, said not to be looked up before anything is written.
            Tick(dialog, "Remote", FrameworkUpgrade.ModernChange, true);
            Ui.WaitFor(() => Plan("Remote").Target is not null, "Remote to move all the same");
            string carried = ModernTypes.For(dialog.Looked.Offered[0]).Packages["System.Data.SqlClient"];
            Assert.Single(Plan("Remote").Notes, n => n.What.English == ConversionWords.PackageNotLookedUp(package: "System.Data.SqlClient", version: carried).English);
            Assert.Contains($"<PackageReference Include=\"System.Data.SqlClient\" Version=\"{carried}\"", Plan("Remote").Writes[0].After, StringComparison.Ordinal);
            Tick(dialog, "Remote", FrameworkUpgrade.ModernChange, false);
            Ui.WaitFor(() => Plan("Remote").Target is null && !Plan("Remote").Notes.Any(n => n.Named == "System.Data.SqlClient"), "Remote to stay, with nothing said of a package it isn't given");

            // Its references come with the SDK the tests run on, 10's only from a feed.
            dialog.Release.SelectedIndex = dialog.Looked.Offered.ToList().IndexOf(11);
            Ui.WaitFor(() => Plan("Report").Target == "net11.0", () => $"the look at .NET 11: {Plan("Report").Target}");
            Tick(dialog, "Stats", FrameworkUpgrade.ModernChange, false);
            Ui.WaitFor(() => Plan("Report").Target is null, "Report to stay with the library it uses");
            Tick(dialog, "Stats", FrameworkUpgrade.ModernChange, true);
            Ui.WaitFor(() => Plan("Report").Target == "net11.0", "Report to move with the library it uses");
            Same(before, folder, "The look alone changed");

            // Code another program writes under the open dialog is read anew, its changes made where they belong in it now (#4239).
            string code = Path.Combine(folder, "Report", "Program.cs"), written = "// Written beside Passenger, which moves every line.\r\n" + File.ReadAllText(code);
            File.WriteAllText(code, written, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            before = Files(folder);
            Tick(dialog, "Stats", FrameworkUpgrade.ModernChange, false);
            Ui.WaitFor(() => Plan("Report").Target is null, "Report to stay again");
            Tick(dialog, "Stats", FrameworkUpgrade.ModernChange, true);
            Ui.WaitFor(() => Plan("Report").Target == "net11.0", "Report to move again");
            PlannedWrite anew = Plan("Report").Writes.Single(w => PathNames.Same(w.Path, code));
            Assert.Equal(written, anew.Before);
            Assert.Contains("new ProcessStartInfo(page) { UseShellExecute = true }", anew.After, StringComparison.Ordinal);
            Assert.Equal(written.Split('\n').Where(line => !line.Contains("Process.Start", StringComparison.Ordinal)), anew.After!.Split('\n').Where(line => written.Contains(line, StringComparison.Ordinal) && !line.Contains("Process.Start", StringComparison.Ordinal)));
            // Each says its lines as they are written, whatever the move changed after the conversion.
            Assert.All(dialog.Agreed.Select(p => (p.Changes[0], File: p.Writes[0])), each => Assert.Equal(
                ConversionWords.ProjectRewritten(file: Path.GetFileName(each.File.Path), before: Lines(each.File.Before), after: Lines(each.File.After)), each.Item1.What));

            Ui.Click(dialog.Make);
            Ui.WaitFor(() => window.StepResult is not null, "the upgrade to begin");
            Words? said = Ui.Await(window.StepResult!, "the upgrade and its build", TimeSpan.FromMinutes(6));
            Assert.True(said == StepWords.ConvertedBuilt(3), $"{said?.English}\n{window.BottomPanel.Build.Document.Snapshot}\n{File.ReadAllText(Path.Combine(folder, "Report", "Report.csproj"))}");
            string program = File.ReadAllText(Path.Combine(folder, "Report", "Program.cs"));
            Assert.Contains("CodePagesEncodingProvider.Instance", program, StringComparison.Ordinal);
            Assert.Contains("new ProcessStartInfo(page) { UseShellExecute = true }", program, StringComparison.Ordinal);

            Problem kept = Assert.Single(window.BottomPanel.Problems.UpgradeProblems, p => p.Path == gone.Path);
            Assert.Equal(gone.What.English, kept.Worded?.English);
            Assert.True(kept.Severity == ProblemSeverity.Warning, "What only modern .NET hasn't is an error of a project that stays on .NET Framework, where it builds");
            window.ShowToolWindow(ToolWindowIds.Problems);
            window.BottomPanel.Problems.Shown = ProblemsTab.Upgrade;
            ListBox rows = window.ProblemsWindow.GetVisualDescendants().OfType<ListBox>().First();
            ProblemRow row = window.BottomPanel.Problems.Rows.Single(r => r.Problem == kept);
            Ui.RightClick(Ui.Row(rows, row));
            Ui.Choose(rows.ContextMenu, ToolWindowWords.MarkAsDone.Shown);
            Assert.DoesNotContain(window.BottomPanel.Problems.UpgradeProblems, p => p.Path == gone.Path);

            Ui.Run(window, AppActions.FocusExplorer);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => !File.ReadAllText(Path.Combine(folder, "Report", "Program.cs")).Contains("UseShellExecute", StringComparison.Ordinal), () => $"Undo to bring the program back: {window.Status}");
            Ui.Await(window.EditorArea.Commands.WrittenAsync(), "Undo's writes");
            Same(before, folder, "Undo did not put back");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A file two projects compile, each by symbols of its own, is written once with what each of them changes in it and
    /// what both do, as the look showed it for either (#3973).</summary>
    [AvaloniaFact]
    public void A_file_two_projects_compile_is_written_with_the_changes_of_both()
    {
        string folder = PathNames.Canonical(TestFolders.Create("shared-"));
        TestFolders.Write(folder, "Shared.sln", SolutionFile("One", "Two"));
        string pages = TestFolders.Write(folder, "Common/Pages.cs", "using System.Diagnostics;\n\nnamespace Common\n{\n    internal static class Pages\n    {\n        public static void Open(string page)\n        {\n"
            + "#if ONE\n            Process.Start(\"one\" + page);\n#endif\n#if TWO\n            Process.Start(\"two\" + page);\n#endif\n            Process.Start(page);\n        }\n    }\n}\n");
        foreach ((string name, int id) in ((string, int)[])[("One", 1), ("Two", 2)])
        {
            TestFolders.Write(folder, $"{name}/{name}.csproj", Project("Exe", name, "v4.8", id, Item("Reference", "System") + Item("Compile", "Program.cs") + Item("Compile", @"..\Common\Pages.cs", ("Link", "Pages.cs")))
                .Replace("DEBUG;TRACE", $"DEBUG;TRACE;{name.ToUpperInvariant()}", StringComparison.Ordinal));
            TestFolders.Write(folder, $"{name}/Program.cs", $"namespace {name}\n{{\n    internal static class Program\n    {{\n        private static void Main(string[] args)\n        {{\n            if (args.Length > 9)\n            {{\n                Common.Pages.Open(args[0]);\n            }}\n        }}\n    }}\n}}\n");
        }
        TestFolders.Write(folder, "Directory.Build.targets", "<Project />");
        File.WriteAllText(Path.Combine(folder, "nuget.config"), TestRun.Feedless);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsEvaluated) == 2, "both projects to be evaluated");
            SolutionStepDialog dialog = Opened(window, null);
            Ui.WaitFor(() => dialog.Plans.Count(p => p.Target is not null) == 2, () => $"both projects to move: {string.Join("; ", dialog.Plans.Select(p => $"{p.Name} {p.Target} {p.Left?.English}"))}");
            string?[] shown = [.. dialog.Plans.SelectMany(p => p.Writes).Where(w => PathNames.Same(w.Path, pages)).Select(w => w.After)];
            Assert.Equal(2, shown.Length);
            Assert.Equal(shown[0], shown[1]);
            Assert.Equal(3, Regex.Count(shown[0]!, "UseShellExecute"));

            Ui.Click(dialog.Make);
            Ui.WaitFor(() => window.StepResult is not null, "the upgrade to begin");
            Words? said = Ui.Await(window.StepResult!, "the upgrade and its build", TimeSpan.FromMinutes(6));
            Assert.True(said == StepWords.ConvertedBuilt(2), $"{said?.English}\n{window.BottomPanel.Build.Document.Snapshot}");
            Assert.Equal(shown[0], File.ReadAllText(pages));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A look closed while the feeds were asked, or made while none answered, leaves nothing for the next to go by; and what no
    /// feed could say of a package is never said to be missing.</summary>
    [Fact]
    public async Task What_the_feeds_could_not_say_is_asked_again_by_the_next_look()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string folder = Path.Combine(TestFolders.Create("feed-"), "packages");
        PackageLook look = new(() => Task.FromResult<IPackageFeed>(new FeedSet(FeedSet.All, [new FolderFeed(folder)], (_, _) => true)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => look.VersionsAsync("Till.Parts", new CancellationToken(true)));
        Assert.Null(await look.VersionsAsync("Till.Parts", cancel));
        ModernPackages.Outcome unsaid = await ModernPackages.OfAsync("Till.Parts", "1.0.0", 10, new Dictionary<string, string>(), look, cancel);
        Assert.Equal((null, ConversionWords.PackageUnread("Till.Parts").English), (unsaid.Move, unsaid.Note?.English));

        Directory.CreateDirectory(folder);
        foreach ((string version, string framework) in new[] { ("1.0.0", "net45"), ("2.0.0", "net8.0") })
        {
            using ZipArchive package = await ZipFile.OpenAsync(Path.Combine(folder, $"Till.Parts.{version}.nupkg"), ZipArchiveMode.Create, cancel);
            await using StreamWriter spec = new(await package.CreateEntry("Till.Parts.nuspec").OpenAsync(cancel));
            await spec.WriteAsync($"<package><metadata><id>Till.Parts</id><version>{version}</version><dependencies><group targetFramework=\"{framework}\" /></dependencies></metadata></package>");
        }
        ModernPackages.Outcome said = await ModernPackages.OfAsync("Till.Parts", "1.0.0", 10, new Dictionary<string, string>(), look, cancel);
        Assert.Equal(new MovedPackage("Till.Parts", "1.0.0", "2.0.0"), said.Move);
    }

    /// <summary>A program, the library it uses, and a library of .NET Remoting's, as Visual Studio writes them.</summary>
    private static string Tools()
    {
        string folder = PathNames.Canonical(TestFolders.Create("tools-"));
        void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, path))!);
            File.WriteAllText(Path.Combine(folder, path), text.ReplaceLineEndings("\r\n"), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        Write("Tools.sln", SolutionFile("Stats", "Report", "Remote"));
        Write("Stats/Stats.csproj", Project("Library", "Stats", "v4.8", 1, Item("Reference", "System") + Item("Compile", "Counts.cs")));
        Write("Stats/Counts.cs", "using System.Text;\n\nnamespace Stats\n{\n    public class Counts\n    {\n        public int Bytes(string text) { return Encoding.GetEncoding(1252).GetByteCount(text); }\n    }\n}\n");
        Write("Report/Report.csproj", Project("Exe", "Report", "v4.8", 2, Item("Reference", "System") + Item("Compile", "Program.cs") + Item("ProjectReference", @"..\Stats\Stats.csproj", ("Project", Guid(1)), ("Name", "Stats"))));
        Write("Report/Program.cs", "using System.Diagnostics;\n\nnamespace Report\n{\n    internal static class Program\n    {\n        private static void Main(string[] args)\n        {\n            string page = \"report.html\";\n"
            + "            if (new Stats.Counts().Bytes(page) > 100)\n            {\n                Process.Start(page);\n            }\n        }\n    }\n}\n");
        Write("Remote/Remote.csproj", Project("Library", "Remote", "v4.8", 3, Item("Reference", "System") + Item("Reference", "System.Data") + Item("Reference", "System.Runtime.Remoting") + Item("Compile", "Server.cs")));
        Write("Remote/Server.cs", "namespace Remote\n{\n    public class Server\n    {\n        private System.Runtime.Remoting.Channels.Tcp.TcpChannel channel;\n\n        public bool Runs { get { return channel != null; } set { channel = null; } }\n\n        public System.Data.SqlClient.SqlConnection Stock { get; set; }\n    }\n}\n");
        Write("Directory.Build.targets", "<Project />");
        File.WriteAllText(Path.Combine(folder, "nuget.config"), TestRun.Feedless);
        return folder;
    }

    private static int Lines(string? text) => text!.TrimEnd().Split('\n').Length;

    /// <summary>Projects of older .NETs move as .NET Framework's do, by a banner that says once that nobody supports them any more; one that says its framework in a file for
    /// all, or whose host sets it, says that instead.</summary>
    [AvaloniaFact]
    public void An_older_dotnet_nobody_supports_any_more_is_said_once_and_moves_on_the_same_way()
    {
        string folder = Older();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Banner banner = window.FindControl<Banner>("ClassicBanner")!;
            Ui.WaitFor(() => window.Session.Projects.Count(p => p.IsEvaluated) == 5, "the solution's projects to be evaluated");
            Ui.WaitFor(() => banner.Said == StepWords.UnsupportedBanner(count: 3, project: "Rules", release: ModernProject.Left("net9.0")).Shown, () => $"the banner over .NETs out of support: {banner.Said}");
            Ui.ClickButton(window, WindowWords.HideBanner.Shown);
            Assert.True(banner.Said is null, "The banner stays once hidden");
            string At(string name) => window.Session.Projects.Single(p => p.Name == name).Path;
            Assert.Equal((StepWords.UpgradeHost(window.Session.ProjectShown(At("Jobs"))), StepWords.UpgradeTakes(ModernProject.Release(ModernProject.First))), (window.WhyNotUpgrade(At("Jobs")), window.WhyNotUpgrade(At("Now"))));

            SolutionStepDialog dialog = Opened(window, null);
            ProjectPlan Plan(string name) => dialog.Plans.Single(p => p.Name == name);
            Assert.Equal(["Rules", "Shop", "Tool"], dialog.Plans.Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal(ConversionWords.LeftFrameworkElsewhere, Plan("Tool").Left);
            Assert.Single(Plan("Shop").Notes, n => n.Path == Path.Combine(folder, "Shop", "Dockerfile"));
            dialog.Release.SelectedIndex = dialog.Looked.Offered.ToList().IndexOf(11);
            Ui.WaitFor(() => Plan("Shop").Target == "net11.0" && Plan("Rules").Target == "net11.0", "both to move together");

            Ui.Click(dialog.Make);
            Ui.WaitFor(() => window.StepResult is not null, "the upgrade to begin");
            Words? said = Ui.Await(window.StepResult!, "the upgrade and its build", TimeSpan.FromMinutes(6));
            Assert.True(said == StepWords.ConvertedBuilt(2), $"{said?.English}\n{window.BottomPanel.Build.Document.Snapshot}");
            Assert.Contains("<TargetFramework>net11.0</TargetFramework>", File.ReadAllText(At("Rules")), StringComparison.Ordinal);

            // One such project added later brings the banner back: it was hidden of the others alone.
            Assert.True(banner.Said is null, $"The banner hidden of three projects came back with none added: {banner.Said}");
            TestFolders.Write(folder, "Late/Late.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net8.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
            File.WriteAllText(Path.Combine(folder, "Older.sln"), SolutionFile("Rules", "Shop", "Tool", "Jobs", "Now", "Late"));
            Ui.WaitFor(() => banner.Said is not null, "the banner to come back for a project added since it was hidden");
        }
        finally
        {
            window.Close();
        }
    }

    private static string Older()
    {
        string folder = PathNames.Canonical(TestFolders.Create("older-"));
        void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, path))!);
            File.WriteAllText(Path.Combine(folder, path), text);
        }
        static string Sdk(string output, string framework, string items = "") => $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>{output}</OutputType>\n{framework}  </PropertyGroup>\n{items}</Project>\n";
        static string For(string framework) => $"    <TargetFramework>{framework}</TargetFramework>\n";
        Write("Older.sln", SolutionFile("Rules", "Shop", "Tool", "Jobs", "Now"));
        Write("Rules/Rules.csproj", Sdk("Library", For("net9.0")));
        Write("Rules/Rule.cs", "namespace Rules;\n\npublic static class Rule\n{\n    public static int Most => 3;\n}\n");
        Write("Shop/Shop.csproj", Sdk("Exe", For("net8.0"), "  <ItemGroup>\n    <ProjectReference Include=\"../Rules/Rules.csproj\" />\n  </ItemGroup>\n"));
        Write("Shop/Program.cs", "System.Console.WriteLine(Rules.Rule.Most);\n");
        Write("Shop/Dockerfile", "FROM mcr.microsoft.com/dotnet/runtime:8.0\n");
        Write("Tool/Tool.csproj", Sdk("Library", string.Empty));
        Write("Tool/Directory.Build.props", $"<Project>\n  <PropertyGroup>\n{For("net8.0")}  </PropertyGroup>\n</Project>\n");
        Write("Jobs/Jobs.csproj", Sdk("Library", For("net8.0"), "  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Sdk.Functions\" Version=\"4.4.0\" />\n  </ItemGroup>\n"));
        Write("Now/Now.csproj", Sdk("Library", For("net11.0")));
        File.WriteAllText(Path.Combine(folder, "nuget.config"), TestRun.Feedless);
        return folder;
    }

    internal static string SolutionFile(params string[] projects) => "Microsoft Visual Studio Solution File, Format Version 12.00\n# Visual Studio 14\n"
        + string.Concat(projects.Select((p, i) => $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"{p}\", \"{p}\\{p}.csproj\", \"{Guid(i + 1)}\"\nEndProject\n")) + "Global\nEndGlobal\n";

    internal static void Tick(SolutionStepDialog dialog, string project, string? change, bool ticked)
    {
        CheckBox box = dialog.BoxOf(dialog.Plans.Single(p => p.Name == project).Project, change) ?? throw new InvalidOperationException($"{project} has no box for {change ?? "itself"}");
        Assert.NotEqual(ticked, box.IsChecked);
        Ui.Click(box);
    }

    internal static Dictionary<string, byte[]> Files(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Where(f => !Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")).ToDictionary(f => f, File.ReadAllBytes, StringComparer.Ordinal);

    internal static void Same(Dictionary<string, byte[]> before, string folder, string consequence)
    {
        Dictionary<string, byte[]> now = Files(folder);
        Assert.True(before.Keys.Order(StringComparer.Ordinal).SequenceEqual(now.Keys.Order(StringComparer.Ordinal)), $"{consequence} which files there are: {string.Join(", ", before.Keys.Except(now.Keys).Concat(now.Keys.Except(before.Keys)))}");
        Assert.All(before, file => Assert.True(file.Value.AsSpan().SequenceEqual(now[file.Key]), $"{consequence} {file.Key}:\n{File.ReadAllText(file.Key)}"));
    }

    /// <summary>What a built assembly holds, as its metadata says it.</summary>
    private sealed record Built(string Name, Version Version, IReadOnlyList<string> Resources, IReadOnlyList<string> Types, IReadOnlyList<string> References, bool Icon)
    {
        /// <summary>What WPF's build packed: the compiled XAML, pictures and the splash screen, by their names in the program.</summary>
        public IReadOnlyList<string> Packed { get; private init; } = [];

        /// <summary>The files beside the program that WPF is told of, for a pack:// address to find.</summary>
        public IReadOnlyList<string> Loose { get; private init; } = [];

        public static Built Of(string path)
        {
            byte[] whole = File.ReadAllBytes(path);
            using PEReader image = new(new MemoryStream(whole));
            MetadataReader reader = image.GetMetadataReader();
            AssemblyDefinition assembly = reader.GetAssemblyDefinition();
            return new Built(reader.GetString(assembly.Name), assembly.Version,
                [.. reader.ManifestResources.Select(r => reader.GetString(reader.GetManifestResource(r).Name)).Order(StringComparer.Ordinal)],
                [.. reader.TypeDefinitions.Select(t => reader.GetString(reader.GetTypeDefinition(t).Name)).Order(StringComparer.Ordinal)],
                [.. reader.AssemblyReferences.Select(r => reader.GetString(reader.GetAssemblyReference(r).Name)).Order(StringComparer.Ordinal)],
                whole.AsSpan().IndexOf(IconFile().AsSpan(^1088..^64)) >= 0 && whole.AsSpan().IndexOf("MyApplication.app"u8) >= 0)
            {
                Packed = [.. reader.ManifestResources.Select(reader.GetManifestResource).Where(r => reader.GetString(r.Name).EndsWith(".g.resources", StringComparison.Ordinal)).SelectMany(r => NamesIn(image, r)).Order(StringComparer.Ordinal)],
                Loose = [.. assembly.GetCustomAttributes().Select(reader.GetCustomAttribute).Where(a => a.Constructor.Kind == HandleKind.MemberReference && reader.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent is { Kind: HandleKind.TypeReference } of
                    && reader.GetString(reader.GetTypeReference((TypeReferenceHandle)of).Name) == "AssemblyAssociatedContentFileAttribute").Select(a => FirstOf(reader.GetBlobReader(a.Value))).Order(StringComparer.Ordinal)],
            };
        }

        /// <summary>An attribute's one text, after the two bytes each value begins with.</summary>
        private static string FirstOf(BlobReader value)
        {
            value.ReadUInt16();
            return value.ReadSerializedString()!;
        }

        private static List<string> NamesIn(PEReader image, ManifestResource resource)
        {
            BlobReader at = image.GetSectionData(image.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress).GetReader();
            at.Offset = (int)resource.Offset;
            using System.Resources.ResourceReader packed = new(new MemoryStream(at.ReadBytes(at.ReadInt32())));
            List<string> names = [];
            for (System.Collections.IDictionaryEnumerator each = packed.GetEnumerator(); each.MoveNext();)
            {
                names.Add((string)each.Key);
            }
            return names;
        }
    }

    /// <summary>An icon of one 16 by 16 picture of 32 bits a pixel, all of one colour, its mask after it.</summary>
    private static byte[] IconFile()
    {
        using MemoryStream made = new();
        using BinaryWriter writer = new(made);
        writer.Write([0, 0, 1, 0, 1, 0, 16, 16, 0, 0, 1, 0, 32, 0]);
        writer.Write(40 + 1024 + 64);
        writer.Write(22);
        foreach (int header in (int[])[40, 16, 32, 1 | (32 << 16), 0, 1024, 0, 0, 0, 0])
        {
            writer.Write(header);
        }
        writer.Write([.. Enumerable.Repeat((byte[])[0xC0, 0x40, 0x20, 0xFF], 256).SelectMany(p => p)]);
        writer.Write(new byte[64]);
        return made.ToArray();
    }

    /// <summary>An 8 by 8 picture, as a .resx holds one.</summary>
    private const string Picture = "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAIAAABLbSncAAAAEklEQVR4nGP4z8CAFWEXHbQSACj/P8Fu7N9hAAAAAElFTkSuQmCC";

    /// <summary>The solution as Visual Studio writes one, with Windows' line breaks and byte order marks.</summary>
    private static string Solution()
    {
        string folder = PathNames.Canonical(TestFolders.Create("classic-"));
        void Write(string path, string text) => File.WriteAllText(Made(path), text.ReplaceLineEndings("\r\n"), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        string Made(string path)
        {
            string whole = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(whole)!);
            return whole;
        }
        Write("Shop.sln", SolutionFile("Core", "Shop", "Till", "Kiosk", "Signs", "Grids", "Portal", "Links", "Album"));
        Write("Core/Core.csproj", Project("Library", "Core", "v4.8", 1,
            Item("Reference", "Newtonsoft.Json, Version=13.0.0.0, Culture=neutral, PublicKeyToken=30ad4fe6b2a6aeed", ("HintPath", @"..\packages\Newtonsoft.Json.13.0.4\lib\net45\Newtonsoft.Json.dll"))
            + Item("Reference", "System") + Item("Compile", "Stock.cs") + Item("Compile", @"Properties\AssemblyInfo.cs") + Item("EmbeddedResource", "Words.resx") + Item("None", "packages.config")));
        Write("Core/packages.config", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n  <package id=\"Newtonsoft.Json\" version=\"13.0.4\" targetFramework=\"net48\" />\n</packages>");
        Write("Core/Stock.cs", "namespace Core\n{\n    public class Stock\n    {\n        public string Said() { return Newtonsoft.Json.JsonConvert.SerializeObject(new[] { 1, 2 }); }\n    }\n}\n");
        Write("Core/Words.resx", Resources("  <data name=\"Hello\" xml:space=\"preserve\">\n    <value>Hello</value>\n  </data>\n"));
        Write("Core/Properties/AssemblyInfo.cs", Attributes("Core"));
        App("Shop", "v4.8", 2, "Shop.Front", Item("ProjectReference", @"..\Core\Core.csproj", ("Project", Guid(1)), ("Name", "Core"))
            + Item("EmbeddedResource", @"Properties\Resources.resx", ("Generator", "ResXFileCodeGenerator"), ("LastGenOutput", "Resources.Designer.cs"), ("SubType", "Designer")),
            "  <PropertyGroup>\n    <PostBuildEvent>echo built&gt;\"$(TargetDir)built.txt\"</PostBuildEvent>\n  </PropertyGroup>\n");
        Write("Shop/Properties/Resources.resx", Resources("  <data name=\"Title\" xml:space=\"preserve\">\n    <value>Shop</value>\n  </data>\n"));
        Write("Shop/Old/Unused.cs", "namespace Shop { public class Unused { this does not compile } }\n");
        App("Till", "v4.5", 3, "Till", string.Empty, string.Empty);
        Kiosk();
        Write("Portal/Portal.csproj", Project("Library", "Portal", "v4.8", 7, Item("Content", "Default.aspx"), "    <ProjectTypeGuids>{349c5851-65df-11da-9384-00065b846f21};{fae04ec0-301f-11d3-bf4b-00c04f79efbc}</ProjectTypeGuids>\n"));
        Write("Links/Links.csproj", Project("Library", "Links", "v4.8", 8, Item("ProjectReference", @"..\Portal\Portal.csproj", ("Project", Guid(7)), ("Name", "Portal"))));
        Write("Album/Album.csproj", Project("WinExe", "Album", "v4.0", 9, WpfReferences + Compiled("ApplicationDefinition", "App.xaml") + Compiled("Page", "Main.xaml") + Beside("App.xaml") + Beside("Main.xaml") + Item("Compile", "Settings.cs"), WpfKind));
        Write("Album/Settings.cs", "namespace Album { internal sealed class Settings : System.Configuration.ApplicationSettingsBase { } }\n");
        Write("Album/App.xaml", $"<Application x:Class=\"Album.App\" {Xaml} StartupUri=\"Main.xaml\" />");
        Write("Album/App.xaml.cs", "namespace Album { public partial class App : System.Windows.Application { } }\n");
        Write("Album/Main.xaml", $"<Window x:Class=\"Album.Main\" {Xaml} />");
        Write("Album/Main.xaml.cs", "namespace Album { public partial class Main : System.Windows.Window { public Main() { InitializeComponent(); } } }\n");
        Write("Grids/Grids.csproj", Project("Library", "Grids", "v2.0", 6, Item("Reference", "Vendor.Grid, Version=1.0.0.0") + Item("Compile", "Grid.cs") + Item("EmbeddedResource", "Titles.resx")));
        Write("Grids/Grid.cs", "namespace Grids { public class Grid { } }\n");
        Write("Grids/Titles.resx", Resources("  <data name=\"Name\" xml:space=\"preserve\">\n    <value>Name</value>\n  </data>\n"));
        Write("Directory.Build.targets", "<Project />");
        File.WriteAllText(Made("nuget.config"), TestRun.Feedless);
        return folder;

        // A WPF app with a root namespace of its own, a dictionary by its pack address, pictures, Windows Forms beside WPF and a library's control; a page on disk none of its own.
        void Kiosk()
        {
            Write("Signs/Signs.csproj", Project("Library", "Signs", "v4.8", 5, WpfReferences + Compiled("Page", @"Themes\Generic.xaml") + Item("Compile", "Sign.cs") + Item("Compile", @"Properties\AssemblyInfo.cs"), WpfKind));
            Write("Signs/Sign.cs", "using System.Windows;\nusing System.Windows.Controls;\n\nnamespace Signs\n{\n    public class Sign : Control\n    {\n        static Sign() { DefaultStyleKeyProperty.OverrideMetadata(typeof(Sign), new FrameworkPropertyMetadata(typeof(Sign))); }\n    }\n}\n");
            Write("Signs/Themes/Generic.xaml", $"<ResourceDictionary {Xaml} xmlns:s=\"clr-namespace:Signs\">\n  <Style TargetType=\"{{x:Type s:Sign}}\">\n    <Setter Property=\"Tag\" Value=\"signed\" />\n  </Style>\n</ResourceDictionary>");
            Write("Signs/Properties/AssemblyInfo.cs", Attributes("Signs") + "[assembly: System.Windows.ThemeInfo(System.Windows.ResourceDictionaryLocation.None, System.Windows.ResourceDictionaryLocation.SourceAssembly)]\n");
            Write("Kiosk/Kiosk.csproj", Project("WinExe", "Kiosk", "v4.8", 4, WpfReferences + Item("Reference", "System.Windows.Forms") + Item("Reference", "WindowsFormsIntegration")
                + Compiled("ApplicationDefinition", "App.xaml") + Compiled("Page", @"Views\Main.xaml") + Compiled("Page", @"Views\Look.xaml") + Beside("App.xaml") + Beside(@"Views\Main.xaml")
                + Item("Compile", @"Properties\AssemblyInfo.cs") + Item("Compile", @"Properties\Settings.Designer.cs", ("AutoGen", "True"), ("DependentUpon", "Settings.settings"), ("DesignTimeSharedInput", "True"))
                + Item("None", @"Properties\Settings.settings", ("Generator", "SettingsSingleFileGenerator"), ("LastGenOutput", "Settings.Designer.cs")) + Item("Resource", @"Images\logo.png") + Item("SplashScreen", "splash.png") + Item("Content", @"Notes\about.txt")
                + Item("ProjectReference", @"..\Signs\Signs.csproj", ("Project", Guid(5)), ("Name", "Signs")), WpfKind).Replace("<RootNamespace>Kiosk<", "<RootNamespace>Shop.Stand<", StringComparison.Ordinal));
            Write("Kiosk/App.xaml", $"<Application x:Class=\"Shop.Stand.App\" {Xaml}>\n  <Application.Resources>\n    <ResourceDictionary Source=\"pack://application:,,,/Kiosk;component/Views/Look.xaml\" />\n  </Application.Resources>\n</Application>");
            Write("Kiosk/App.xaml.cs", "using System;\nusing System.Windows;\n\nnamespace Shop.Stand\n{\n    public partial class App : Application\n    {\n        protected override void OnStartup(StartupEventArgs e)\n        {\n            Views.Main main = new Views.Main();\n"
                + "            Console.WriteLine(main.Logo.Source.Width + \"x\" + main.Logo.Source.Height + \" \" + FindResource(\"Ink\") + \" \" + main.Sign.Tag);\n            Shutdown();\n        }\n    }\n}\n");
            Write("Kiosk/Views/Look.xaml", $"<ResourceDictionary {Xaml} xmlns:sys=\"clr-namespace:System;assembly=mscorlib\">\n  <sys:String x:Key=\"Ink\">Navy</sys:String>\n</ResourceDictionary>");
            Write("Kiosk/Views/Main.xaml", $"<Window x:Class=\"Shop.Stand.Views.Main\" {Xaml} xmlns:s=\"clr-namespace:Signs;assembly=Signs\" xmlns:v=\"clr-namespace:Shop.Stand.Views\" xmlns:f=\"clr-namespace:System.Windows.Forms;assembly=System.Windows.Forms\">\n  <StackPanel>\n"
                + "    <Image x:Name=\"Logo\" Source=\"/Images/logo.png\" />\n    <s:Sign x:Name=\"Sign\" />\n    <v:Own />\n    <WindowsFormsHost>\n      <f:Label Text=\"Old\" />\n    </WindowsFormsHost>\n  </StackPanel>\n</Window>");
            Write("Kiosk/Views/Main.xaml.cs", "namespace Shop.Stand.Views\n{\n    public partial class Main : System.Windows.Window\n    {\n        public Main() { InitializeComponent(); }\n    }\n\n    public class Own : System.Windows.Controls.TextBlock { }\n}\n");
            Write("Kiosk/Notes/about.txt", "A stand.\n");
            Write("Kiosk/Views/Stale.xaml", $"<Window x:Class=\"Shop.Stand.Views.Stale\" {Xaml}><Gone /></Window>");
            Write("Kiosk/Properties/AssemblyInfo.cs", Attributes("Kiosk"));
            Write("Kiosk/Properties/Settings.settings", "<?xml version='1.0' encoding='utf-8'?>\n<SettingsFile xmlns=\"uri:settings\" CurrentProfile=\"(Default)\">\n  <Settings />\n</SettingsFile>");
            Write("Kiosk/Properties/Settings.Designer.cs", "namespace Shop.Stand.Properties\n{\n    internal sealed partial class Settings : System.Configuration.ApplicationSettingsBase { }\n}\n");
            foreach (string picture in (string[])["Kiosk/Images/logo.png", "Kiosk/splash.png"])
            {
                File.WriteAllBytes(Made(picture), Convert.FromBase64String(Picture));
            }
        }

        void App(string name, string framework, int id, string space, string items, string after)
        {
            Write($"{name}/{name}.csproj", Project("WinExe", name, framework, id, Item("Reference", "System") + Item("Reference", "System.Drawing") + Item("Reference", "System.Windows.Forms")
                + Item("Compile", "MainForm.cs", ("SubType", "Form")) + Item("Compile", "MainForm.Designer.cs", ("DependentUpon", "MainForm.cs")) + Item("Compile", @"Properties\AssemblyInfo.cs")
                + Item("EmbeddedResource", "MainForm.resx", ("DependentUpon", "MainForm.cs")) + Item("None", "App.config") + Item("None", "app.manifest") + Item("Content", "app.ico") + items,
                "    <ApplicationIcon>app.ico</ApplicationIcon>\n    <ApplicationManifest>app.manifest</ApplicationManifest>\n", after));
            Write($"{name}/MainForm.cs", $"namespace {space}\n{{\n    public partial class MainForm : System.Windows.Forms.Form\n    {{\n        public MainForm() {{ InitializeComponent(); }}\n\n        public string Page {{ get; set; }}\n\n        [System.STAThread]\n        private static void Main()\n"
                + "        {\n            using (MainForm form = new MainForm())\n            {\n                System.Console.WriteLine(form.logo.Image.Width + \"x\" + form.logo.Image.Height);\n            }\n        }\n    }\n}\n");
            Write($"{name}/MainForm.Designer.cs", $"namespace {space}\n{{\n    partial class MainForm\n    {{\n        private System.Windows.Forms.PictureBox logo;\n\n        private void InitializeComponent()\n        {{\n"
                + "            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));\n            this.logo = new System.Windows.Forms.PictureBox();\n"
                + "            this.logo.Image = ((System.Drawing.Image)(resources.GetObject(\"logo.Image\")));\n            this.Controls.Add(this.logo);\n        }\n    }\n}\n");
            Write($"{name}/MainForm.resx", Resources("  <assembly alias=\"System.Drawing\" name=\"System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a\" />\n"
                + $"  <data name=\"logo.Image\" type=\"System.Drawing.Bitmap, System.Drawing\" mimetype=\"application/x-microsoft.net.object.bytearray.base64\">\n    <value>{Picture}</value>\n  </data>\n"));
            Write($"{name}/App.config", $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n  <startup>\n    <supportedRuntime version=\"v4.0\" sku=\".NETFramework,Version={framework}\" />\n  </startup>\n</configuration>");
            Write($"{name}/app.manifest", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<assembly manifestVersion=\"1.0\" xmlns=\"urn:schemas-microsoft-com:asm.v1\">\n  <assemblyIdentity version=\"1.0.0.0\" name=\"MyApplication.app\" />\n</assembly>");
            Write($"{name}/Properties/AssemblyInfo.cs", Attributes(name));
            File.WriteAllBytes(Made($"{name}/app.ico"), IconFile());
        }
    }

    private const string Xaml = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    private const string WpfKind = "    <ProjectTypeGuids>{60dc8134-eba5-43b8-bcc9-bb4bc16c2548};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>\n";

    private static string WpfReferences => string.Concat(((string[])["System", "System.Configuration", "WindowsBase", "PresentationCore", "PresentationFramework"]).Select(r => Item("Reference", r)))
        + Item("Reference", "System.Xaml", ("RequiredTargetFramework", "4.0"));

    private static string Compiled(string type, string file) => Item(type, file, ("SubType", "Designer"), ("Generator", "MSBuild:Compile"));

    private static string Beside(string file) => Item("Compile", file + ".cs", ("DependentUpon", file.Split('\\')[^1]), ("SubType", "Code"));

    private static string Guid(int id) => $"{{5F0A3C1E-7D42-4B8B-9E11-0000000000{id:00}}}";

    private static string Attributes(string name) => $"using System.Reflection;\n\n[assembly: AssemblyTitle(\"{name}\")]\n[assembly: AssemblyProduct(\"{name}\")]\n[assembly: AssemblyVersion(\"2.3.0.0\")]\n[assembly: AssemblyFileVersion(\"2.3.1.0\")]\n";

    private static string Resources(string data) => "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n  <resheader name=\"resmimetype\">\n    <value>text/microsoft-resx</value>\n  </resheader>\n  <resheader name=\"version\">\n    <value>2.0</value>\n  </resheader>\n"
        + "  <resheader name=\"reader\">\n    <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>\n  </resheader>\n"
        + "  <resheader name=\"writer\">\n    <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>\n  </resheader>\n" + data + "</root>";

    internal static string Item(string type, string include, params (string Name, string Value)[] metadata) => metadata.Length == 0 ? $"    <{type} Include=\"{include}\" />\n"
        : $"    <{type} Include=\"{include}\">\n{string.Concat(metadata.Select(m => $"      <{m.Name}>{m.Value}</{m.Name}>\n"))}    </{type}>\n";

    internal static string Project(string output, string name, string framework, int id, string items, string properties = "", string after = "") =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project ToolsVersion=\"4.0\" DefaultTargets=\"Build\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n"
        + "  <Import Project=\"$(MSBuildExtensionsPath)\\$(MSBuildToolsVersion)\\Microsoft.Common.props\" Condition=\"Exists('$(MSBuildExtensionsPath)\\$(MSBuildToolsVersion)\\Microsoft.Common.props')\" />\n"
        + "  <PropertyGroup>\n    <Configuration Condition=\" '$(Configuration)' == '' \">Debug</Configuration>\n    <Platform Condition=\" '$(Platform)' == '' \">AnyCPU</Platform>\n"
        + $"    <ProjectGuid>{Guid(id)}</ProjectGuid>\n    <OutputType>{output}</OutputType>\n    <AppDesignerFolder>Properties</AppDesignerFolder>\n    <RootNamespace>{name}</RootNamespace>\n    <AssemblyName>{name}</AssemblyName>\n"
        + $"    <TargetFrameworkVersion>{framework}</TargetFrameworkVersion>\n    <FileAlignment>512</FileAlignment>\n{properties}  </PropertyGroup>\n"
        + "  <PropertyGroup Condition=\" '$(Configuration)|$(Platform)' == 'Debug|AnyCPU' \">\n    <PlatformTarget>AnyCPU</PlatformTarget>\n    <DebugSymbols>true</DebugSymbols>\n    <DebugType>full</DebugType>\n    <Optimize>false</Optimize>\n"
        + "    <OutputPath>bin\\Debug\\</OutputPath>\n    <DefineConstants>DEBUG;TRACE</DefineConstants>\n    <ErrorReport>prompt</ErrorReport>\n    <WarningLevel>4</WarningLevel>\n  </PropertyGroup>\n"
        + "  <PropertyGroup Condition=\" '$(Configuration)|$(Platform)' == 'Release|AnyCPU' \">\n    <PlatformTarget>AnyCPU</PlatformTarget>\n    <DebugType>pdbonly</DebugType>\n    <Optimize>true</Optimize>\n"
        + "    <OutputPath>bin\\Release\\</OutputPath>\n    <DefineConstants>TRACE</DefineConstants>\n    <ErrorReport>prompt</ErrorReport>\n    <WarningLevel>4</WarningLevel>\n  </PropertyGroup>\n"
        + $"  <ItemGroup>\n{items}  </ItemGroup>\n  <Import Project=\"$(MSBuildToolsPath)\\Microsoft.CSharp.targets\" />\n{after}</Project>";
}
