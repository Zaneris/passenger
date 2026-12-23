using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A new person's first session in a repository, through the window they see: a save, a run, a save while it runs,
/// a run of the tests and a commit, counting what Passenger asks of its own accord at each.</summary>
public sealed class FirstSessionTests : IDisposable
{
    private const string Program = """
        namespace Shop;

        public static class Program
        {
            public static void Main()
            {
                while (true)
                {
                    System.Console.WriteLine("one basket");
                    System.Threading.Thread.Sleep(500);
                }
            }
        }

        """;

    private readonly string folder = PathNames.Canonical(TestFolders.Create("first-session-"));
    private readonly string state = TestFolders.Create("first-session-state-");

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(state);
    }

    [AvaloniaFact]
    public void A_first_session_is_asked_two_questions_each_over_what_it_is_about_and_never_two_at_once()
    {
        TestingPlatformCoverageTests.WriteSuite(folder);
        TestFolders.Write(folder, "Shop/Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Shop/Program.cs", Program);
        TestFolders.Write(folder, "Suite.slnx", "<Solution>\n  <Project Path=\"Shop/Shop.csproj\" />\n  <Project Path=\"Shapes/Shapes.csproj\" />\n  <Project Path=\"Vs.Tests/Vs.Tests.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, ".gitignore", "bin/\nobj/\n.passenger/\n");
        TestGit.Init(folder);
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            await Restore.RunAsync(Path.Combine(folder, "Suite.slnx"));
            return true;
        }, TestContext.Current.CancellationToken), "the solution to restore", Restore.Limit + TestFolders.Spare);

        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, Unseen = false, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.ApplySettings(window.Settings with { OfferAgents = false });
        window.OpenFolder(folder);
        Ui.Settle();
        List<string> asked = [];
        try
        {
            window.OpenFile(Path.Combine(folder, "Shop", "Program.cs"));
            Ui.Settle();
            Save("// the shop\n");
            Count("a save");
            Assert.True(window.Perform(AppActions.RunProgram), window.Status);
            Ui.PumpUntil(() => window.Runner.IsRunning, "the program to run", TimeSpan.FromMinutes(3));
            Count("a run");
            Save("// two baskets\n");
            Ui.PumpUntil(() => window.Questions.Showing(Declared.RunWithHotReload) is not null, "the question over the console of the program that runs");
            Assert.Same(window.BottomPanel.Run.Question, window.Questions.Showing(Declared.RunWithHotReload));
            Count("a save while it runs");
            // Left unanswered, it goes with the program it asked about, so the next question can come.
            window.Perform(AppActions.Stop);
            Ui.PumpUntil(() => !window.Runner.IsRunning, "the program to stop", TimeSpan.FromMinutes(1));
            Ui.Settle();
            Assert.Null(window.Questions.Showing(Declared.RunWithHotReload));

            Assert.True(window.Perform(AppActions.RunAllTests), window.Status);
            Ui.WaitFor(() => window.Questions.Showing(Declared.ContinuousTesting) is not null, () => $"the question over the first run's results: {window.BottomPanel.Tests.Status}", TimeSpan.FromMinutes(5));
            Assert.Same(window.BottomPanel.Tests.Question, window.Questions.Showing(Declared.ContinuousTesting));
            Count("a run of the tests");
            // Left standing until it counts as asked, it gives way once nobody sees it.
            Ui.WaitFor(() => window.Questions.WasAsked(Declared.ContinuousTesting), "the question left standing to count as asked");
            Assert.False(window.Questions.WouldAsk(Declared.SaveFormatting), "A second question would come beside the one in sight");
            window.DockHost.Hide(ToolWindowIds.Tests);
            Ui.Settle();
            Assert.True(window.Questions.WouldAsk(Declared.SaveFormatting), "A question asked already and out of sight keeps every other from coming");

            window.Perform(AppActions.ShowCommit);
            CommitView commit = window.CommitView;
            window.Perform(AppActions.CommitRefresh);
            Ui.Landed(() => commit.Chosen.Count > 0, "Program.cs listed as changed");
            commit.Message = "Two baskets";
            Ui.ClickButton(commit, "Commit");
            Ui.Landed(() => TestGit.Run(folder, "log", "-1", "--format=%s").Trim() == "Two baskets", $"the commit, where the status bar says \"{window.Status}\"");
            Count("a commit");
            window.ShowToolWindow(ToolWindowIds.Tests);
            Ui.Click(window.Questions.Showing(Declared.ContinuousTesting)!.No);
            Assert.Null(UnpromptedQuestion.Showing);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the program to end");
            window.Close();
        }
        Assert.Equal(["a save: none", "a run: none", $"a save while it runs: {Declared.RunWithHotReload.Id}", $"a run of the tests: {Declared.ContinuousTesting.Id}", "a commit: none"], asked);

        void Save(string line)
        {
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, line)]);
            Ui.Run(window, AppActions.Save, settle: false);
            Ui.PumpUntil(() => !window.EditorArea.Active!.IsModified, "Program.cs saved");
        }

        // What stands now, in the window or in one of its own.
        void Count(string step)
        {
            string[] standing = [.. Declared.Questions.Where(q => window.Questions.Showing(q) is { IsInSight: true }).Select(q => q.Id)];
            Assert.True(window.OwnedWindows.Count == 0, $"After {step} a window stands over the code: {string.Join(", ", window.OwnedWindows.Select(w => w.Title))}");
            asked.Add($"{step}: {(standing.Length == 0 ? "none" : string.Join(", ", standing))}");
        }
    }
}
