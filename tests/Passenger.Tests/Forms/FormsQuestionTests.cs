using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Conversion;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.Tests.Forms;

/// <summary>The question whether a solution's Windows Forms apps are to run on macOS and Linux too: a bar asks it once for
/// each solution, each of its answers holds over a start, and an agent's input gives none.</summary>
public sealed class FormsQuestionTests : ProjectWindowsFolders
{
    [AvaloniaFact]
    public void A_solution_with_a_windows_forms_app_is_asked_about_once_and_each_answer_holds_over_a_start()
    {
        TestFolders.Write(alpha, "Shop.slnx", """<Solution><Project Path="Till/Till.csproj" /></Solution>""");
        string project = TestFolders.Write(alpha, "Till/Till.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>WinExe</OutputType>\n    <TargetFramework>{FormsPackage.Framework}</TargetFramework>\n    <UseWindowsForms>true</UseWindowsForms>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(alpha, "Till/Program.cs", "internal static class Program { private static void Main() { } }\n");
        string asked = StepWords.FormsBanner(count: 1, project: "Till").Shown, written = File.ReadAllText(project);

        Flow.Step("nothing is asked of a folder not trusted", () =>
        {
            using IDisposable untrusted = WorkspaceTrust.Ask(alpha);
            Opened((_, bar) => Assert.True(bar.Said is null, $"A folder not trusted is asked about: {bar.Said}"));
        });
        Flow.Step("a screen reader hears the question and then where to find it later, each ended once", () => Opened((window, _) =>
        {
            string Heard() => (Announcer.Of(window)!.Region as LiveText)?.Text ?? string.Empty;
            string later = StepWords.FormsBannerTip(ActionTitles.FormsAnywhere.TrimmedEnd('…')).Shown;
            Ui.WaitFor(() => Heard().Contains(later, StringComparison.Ordinal), () => $"the question told: {Heard()}");
            Assert.Contains(asked + " " + later, Heard(), StringComparison.Ordinal);
        }));
        Flow.Step("a project of an older .NET beside the app is offered too, but what the question says itself", () =>
        {
            string solution = Path.Combine(alpha, "Shop.slnx"), alone = File.ReadAllText(solution);
            File.WriteAllText(solution, alone.Replace("</Solution>", "<Project Path=\"Rules/Rules.csproj\" /></Solution>", StringComparison.Ordinal));
            TestFolders.Write(alpha, "Rules/Rules.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net8.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
            string older = StepWords.UnsupportedBanner(count: 1, project: "Rules", release: ModernProject.Left("net8.0")).Shown;
            Opened((window, bar) => Assert.Equal((asked, older), (bar.Said, window.FindControl<Banner>("ClassicBanner")!.Said)));
            File.WriteAllText(project, written.Replace(FormsPackage.Framework, "net8.0-windows", StringComparison.Ordinal));
            Opened((window, bar) => Assert.Equal((StepWords.FormsBannerOlder(count: 1, project: "Till").Shown, older), (bar.Said, window.FindControl<Banner>("ClassicBanner")!.Said)));
            File.WriteAllText(project, written);
            File.WriteAllText(solution, alone);
        });
        Flow.Step("the look writes nothing and leaves the question, which an agent's input doesn't answer", () => Opened((window, bar) =>
        {
            Ui.WaitFor(() => bar.Said == asked, () => $"the question over the app: {bar.Said}");
            foreach (Words answer in (Words[])[StepWords.FormsNo, StepWords.FormsLater, StepWords.FormsShowChanges])
            {
                Assert.Equal(Refusals.FormsAnswerIsThePersons.Shown, AgentAsks.Input(() => Ui.ClickButton(window, answer.Shown)));
                Assert.Equal(asked, bar.Said);
            }
            Ui.ClickButton(window, StepWords.FormsShowChanges.Shown);
            SolutionStepDialog look = Assert.Single(window.OwnedWindows.OfType<SolutionStepDialog>());
            Ui.WaitFor(() => look.Plans.Count > 0, "the look at the solution", TimeSpan.FromMinutes(3));
            look.Close();
            Ui.Settle();
            Assert.Equal((asked, written), (bar.Said, File.ReadAllText(project)));
        }));
        Flow.Step("Remind Me Later asks again once its week is over, as the solution is opened", () =>
        {
            Opened((window, bar) =>
            {
                Ui.WaitFor(() => bar.Said == asked, () => $"the question again after a start: {bar.Said}");
                Ui.ClickButton(window, StepWords.FormsLater.Shown);
                Assert.Null(bar.Said);
            });
            Opened((_, bar) => Assert.True(bar.Said is null, "Remind Me Later was forgotten over a start"));
            // The week gone by, as a start eight days on finds it.
            string kept = Path.Combine(settings, "banners.json");
            JsonObject state = Read(kept), putOff = (JsonObject)state["putOff"]!;
            (string key, JsonNode? moment) = Assert.Single(putOff);
            DateTimeOffset until = DateTimeOffset.Parse(moment!.GetValue<string>(), CultureInfo.InvariantCulture);
            Assert.InRange(until - DateTimeOffset.UtcNow, TimeSpan.FromDays(6.9), TimeSpan.FromDays(7));
            putOff[key] = until.AddDays(-8).ToString("O", CultureInfo.InvariantCulture);
            File.WriteAllText(kept, state.ToJsonString());
        });
        Flow.Step("No ends it, and leaves the command", () =>
        {
            Opened((window, bar) =>
            {
                Ui.WaitFor(() => bar.Said == asked, () => $"the question once the week is over: {bar.Said}");
                Ui.ClickButton(window, StepWords.FormsNo.Shown);
                Assert.Null(bar.Said);
            });
            Opened((window, bar) =>
            {
                Assert.True(bar.Said is null, "A No was forgotten over a start");
                Assert.Null(window.WhyNotFormsAnywhere(null)?.English);
            });
        });

        void Opened(Action<MainWindow, Banner> check)
        {
            MainWindow window = Started(LaunchOptions.Empty with { Folder = alpha }, languageServer: false);
            try
            {
                Ui.Await(window.Session.EvaluatedAsync(TestContext.Current.CancellationToken), "the solution's projects");
                Ui.Settle();
                check(window, window.FindControl<Banner>("FormsBanner")!);
            }
            finally
            {
                window.Close();
            }
        }
    }

    /// <summary>Who is asked is read from the projects as evaluated, and a COM component from their files.</summary>
    [Fact]
    public void Only_an_app_that_can_run_elsewhere_and_lacks_what_it_needs_is_asked_about()
    {
        const string Forms = FrameworkNames.WindowsForms, Wpf = FrameworkNames.Wpf;
        ProjectModel library = Made("Goods", "Library", FormsPackage.Framework, [Forms]), views = Made("Views", "Library", FormsPackage.Framework, [Wpf]), carried = Made("Carried", "Library", FormsPackage.Framework, [Forms], package: true);
        (string Name, ProjectModel Project, bool Asked)[] rows =
        [
            ("an app", Made("Till", "WinExe", FormsPackage.Framework, [Forms], uses: library), true),
            ("one of an older .NET", Made("Old", "WinExe", "net8.0-windows", [Forms]), true),
            ("one of .NET Framework", Made("Desk", "WinExe", "net48", [Forms]), true),
            ("a library", library, false),
            ("a console program that shows a dialog", Made("Tool", "Exe", FormsPackage.Framework, [Forms]), false),
            ("an app with no forms", Made("Plain", "WinExe", FormsPackage.Framework, []), false),
            ("one with the package", Made("Given", "WinExe", FormsPackage.Framework, [Forms], package: true), false),
            ("one whose library has the package", Made("Led", "WinExe", FormsPackage.Framework, [Forms], uses: carried), false),
            ("one that uses WPF", Made("Mixed", "WinExe", FormsPackage.Framework, [Forms, Wpf]), false),
            ("one whose library uses WPF", Made("Shown", "WinExe", FormsPackage.Framework, [Forms], uses: views), false),
            ("one for a .NET newer than the package's", Made("Next", "WinExe", $"net{Environment.Version.Major + 9}.0-windows", [Forms]), false),
        ];
        ProjectModel[] projects = [.. rows.Select(row => row.Project).Append(views).Append(carried)];
        Cases.Each(rows, row => Assert.Equal(row.Asked, FormsAnywhere.IsAsked(row.Project, projects)), row => row.Name);

        ProjectModel app = rows[0].Project;
        Assert.Equal([app], FormsAnywhere.WithoutComponents([app], projects, _ => "<Project />"));
        Assert.Empty(FormsAnywhere.WithoutComponents([app], projects, path => path == library.Path ? "<Project><ItemGroup><COMReference Include=\"Ledger\" /></ItemGroup></Project>" : "<Project />"));

        ProjectModel Made(string name, string output, string framework, string[] desktop, bool package = false, ProjectModel? uses = null)
        {
            string path = Path.Combine(PathNames.Canonical(alpha), name, name + ".csproj");
            return new(path, name, output, [framework], [], uses is null ? [] : [uses.Path], true)
            {
                Evaluated = new EvaluatedProject
                {
                    Path = path, OutputType = output, TargetFrameworks = [framework],
                    Dependencies = [new FrameworkDependencies(null, [], []) { FrameworkReferences = desktop, Packages = package ? [new PackageDependency(FormsPackage.Id, "1.0.0", false)] : [] }],
                },
            };
        }
    }
}
