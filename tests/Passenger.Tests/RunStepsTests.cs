using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Run configurations run before and after another (#3776): in their order, each in a tab of the Run window beside
/// the program's. One before that fails or is stopped keeps the rest from starting, and its tab says which and why; those
/// after run once the program has ended, by itself or by a first Stop, and a second Stop or a start again leaves them out. A
/// configuration that comes to run itself is refused, by whatever round.</summary>
public sealed class RunStepsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("steps-"));
    private readonly string settings = TestFolders.Create("settings-");

    private readonly StepRecord record;

    public RunStepsTests() => record = new StepRecord(Path.Combine(folder, "ran.txt"));

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    [AvaloniaFact]
    public void Configurations_run_before_and_after_another()
    {
        Flow.StepApart<RunStepsTests>("each before then the program then each after run in their order", t => t.Each_before_then_the_program_then_each_after_run_in_their_order());
        Flow.StepApart<RunStepsTests>("one before that fails keeps the rest from starting and says so", t => t.One_before_that_fails_keeps_the_rest_from_starting_and_says_so());
        Flow.StepApart<RunStepsTests>("a first Stop runs those after and a second leaves them out", t => t.A_first_Stop_runs_those_after_and_a_second_leaves_them_out());
        Flow.StepApart<RunStepsTests>("one before stopped keeps the rest from starting", t => t.One_before_stopped_keeps_the_rest_from_starting());
        Flow.StepApart<RunStepsTests>("a start again runs those before again and none after", t => t.A_start_again_runs_those_before_again_and_none_after());
        Flow.StepApart<RunStepsTests>("one that uses the terminal runs there and Stop ends it", t => t.One_that_uses_the_terminal_runs_there_and_Stop_ends_it());
        Flow.StepApart<RunStepsTests>("a round is refused and Edit Configurations offers none and follows a new name", t => t.A_round_is_refused_and_Edit_Configurations_offers_none_and_follows_a_new_name());
    }

    private void Each_before_then_the_program_then_each_after_run_in_their_order()
    {
        MainWindow window = Opened(Writes("One"), Writes("Two") with { Before = ["One"] }, Writes("Fails after", code: 4), Writes("Last"),
            Writes("Main") with { Before = ["Two"], After = ["Fails after", "Last"] });
        try
        {
            Assert.True(Ui.Await(window.RunAsync(), "Main to start") is null, $"Main did not start: {window.Status}");
            Ui.WaitFor(() => Ran().Length == 5, () => $"every step to run: {string.Join(", ", Ran())}");
            Assert.Equal(["One", "Two", "Main", "Fails after", "Last"], Ran());
            Ui.WaitFor(() => !window.IsRunning, "the last to end");
            PartRun[] tabs = [.. window.RunParts];
            Assert.Equal(["One", "Two", "Main", "Fails after", "Last"], tabs.Select(t => t.Name));
            Ui.WaitFor(() => tabs.All(t => t.State == PartState.Ended), "each tab to say that it ended");
            Assert.Equal([0, 0, 0, 4, 0], tabs.Select(t => t.ExitCode));
        }
        finally
        {
            window.Close();
        }
    }

    private void One_before_that_fails_keeps_the_rest_from_starting_and_says_so()
    {
        MainWindow window = Opened(Writes("Migrate", code: 3), Writes("Never"), Writes("Main") with { Before = ["Migrate", "Never"], After = ["Never"] });
        try
        {
            string why = LaunchWords.NotStartedForStep("Main", LaunchWords.StepExited(when: "before", of: "Main", step: "Migrate", code: "3")).Shown;
            Assert.Equal(why, Ui.Await(window.RunAsync(), "Main to be kept from starting")?.Shown);
            Assert.Equal(["Migrate"], Ran());
            PartRun failed = Assert.IsType<PartRun>(window.BottomPanel.RunWindow.ShownPart);
            Assert.True(failed.Name == "Migrate" && failed.Console.Document.Snapshot.ToString().Contains(why, StringComparison.Ordinal),
                $"The Run window shows {failed.Name}, which does not say what kept Main from starting:\n{failed.Console.Document.Snapshot}");
            Assert.True(window.RunParts.All(t => t.State == PartState.Ended) && !window.IsRunning, "What was not to run still waits to");
            Assert.Equal([("Migrate", true), ("Never", false), ("Main", false), ("Never", false)], window.RunParts.Select(t => (t.Name.Split(' ')[0], t.HasRun)));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_first_Stop_runs_those_after_and_a_second_leaves_them_out()
    {
        MainWindow window = Opened(Writes("Cleans up"), Writes("Lingers", waits: true), Writes("Never"), Writes("Serves", waits: true) with { After = ["Cleans up", "Lingers", "Never"] });
        try
        {
            Assert.True(Ui.Await(window.RunAsync(), "Serves to start") is null, $"Serves did not start: {window.Status}");
            Ui.WaitFor(() => Ran().Length == 1, "Serves to run");
            window.Perform(AppActions.Stop);
            Ui.PumpUntil(() => Ran() is [_, "Cleans up", "Lingers"] && window.RunParts.Single(t => t.Name == "Lingers").State == PartState.Running, "those after to run as Stop ended the program");
            Assert.True(window.Listed(window.Configuration!).Runs.Running == 1, "The configuration does not say that it runs while one of those after does");
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning && window.RunParts.All(t => t.State == PartState.Ended), "a second Stop to end them");
            Assert.Equal(["Serves", "Cleans up", "Lingers"], Ran());
        }
        finally
        {
            window.Close();
        }
    }

    private void One_before_stopped_keeps_the_rest_from_starting()
    {
        MainWindow window = Opened(Writes("Waits", waits: true), Writes("Main") with { Before = ["Waits"] });
        try
        {
            Task<Words?> starting = window.RunAsync();
            // Its line may come before the window knows that it started, and a Stop then ends it at once.
            Ui.PumpUntil(() => Ran().Length == 1 && window.RunParts.Single(t => t.Name == "Waits").State == PartState.Running, "Waits to run");
            Assert.True(window.RunParts.Single(t => t.Name == "Main").State == PartState.Waiting, "Main's tab does not say that it waits");
            window.Perform(AppActions.Stop);
            Assert.NotNull(Ui.Await(starting, "Main's start to be given up"));
            // PowerShell on Windows can't be asked to end.
            Assert.Equal(OperatingSystem.IsWindows() ? StopWay.Ended : StopWay.Asked, window.RunParts.Single(t => t.Name == "Waits").Stopped);
            Assert.Equal(["Waits"], Ran());
        }
        finally
        {
            window.Close();
        }
    }

    private void A_start_again_runs_those_before_again_and_none_after()
    {
        MainWindow window = Opened(Writes("Before"), Writes("After"), Writes("Serves", waits: true) with { Before = ["Before"], After = ["After"] });
        try
        {
            Assert.True(Ui.Await(window.RunAsync(), "Serves to start") is null, $"Serves did not start: {window.Status}");
            Ui.WaitFor(() => Ran().Length == 2, "Serves to run");
            Assert.True(Ui.Await(window.RunAsync(), "Serves to start again") is null, $"Serves did not start again: {window.Status}");
            Ui.WaitFor(() => Ran().Length >= 4, "Serves to run again");
            Assert.Equal(["Before", "Serves", "Before", "Serves"], Ran());
        }
        finally
        {
            window.Close();
        }
        Assert.Equal(4, Ran().Length);
    }

    private void One_that_uses_the_terminal_runs_there_and_Stop_ends_it()
    {
        MainWindow window = Opened(Writes("In a tab") with { Console = ConsoleKind.Terminal }, Writes("Lingers", waits: true) with { Console = ConsoleKind.Terminal },
            Writes("Main") with { Before = ["In a tab"], After = ["Lingers"] });
        try
        {
            Assert.True(Ui.Await(window.RunAsync(), "Main to start") is null, $"Main did not start: {window.Status}");
            Ui.PumpUntil(() => Ran().Length == 3, "Lingers to run once Main has ended");
            Assert.Equal(["In a tab", "Main", "Lingers"], Ran());
            Assert.Equal(["Main"], window.RunParts.Select(t => t.Name));
            Assert.True(window.IsRunning, "One that runs in the terminal is not told as running, so Stop is greyed");
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "Stop to end it");
        }
        finally
        {
            window.Close();
        }
    }

    private void A_round_is_refused_and_Edit_Configurations_offers_none_and_follows_a_new_name()
    {
        MainWindow window = Opened(Writes("One") with { After = ["Two"] }, Writes("Two"), Writes("Three") with { Before = ["One"] });
        try
        {
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Two"));
            Ui.Settle();
            Assert.All([dialog.AddVariableButton, dialog.AddPartButton, dialog.BeforeSteps.AddButton, dialog.AfterSteps.AddButton],
                add => Assert.True(add.GetLogicalDescendants().OfType<PathIcon>().Any() && add.GetLogicalDescendants().OfType<TextBlock>().Any(), "An Add button under a table has no plus sign, where another in the same dialog has"));
            Ui.Click(dialog.BeforeSteps.AddButton);
            ContextMenu offered = Assert.IsType<ContextMenu>(dialog.BeforeSteps.AddMenu);
            Assert.Equal([("One", false), ("Three", false)], offered.Items.OfType<MenuItem>().Select(i => ((string)i.Header!, i.IsEnabled)));
            offered.Close();
            Assert.True(dialog.Choose("One"));
            dialog.NameBox.Text = "First";
            Ui.Settle();
            Assert.Equal(["First"], dialog.Rows.Single(r => r.Name == "Three").Before);
            Assert.True(dialog.Choose("Three"));
            Ui.Settle();
            Assert.Equal(["First"], dialog.BeforeSteps.Names);
            dialog.Ok();
            Ui.WaitFor(() => window.RunConfigurationsDialog is null, () => $"the dialog to close: {dialog.Problem}");
            Assert.True(window.Configurations.Single(c => c.Name == "Three").Before is ["First"], "The name given to one is not the name another runs it by");

            window.SetConfigurations([Writes("A") with { Before = ["B"] }, Writes("B") with { After = ["A"] }], "A");
            Words round = LaunchWords.StepsGoRound("A → B → A");
            Assert.Equal(round.English, window.Listed(window.Configuration!).WhyNot?.English);
            Assert.Contains(round.English, Ui.Await(window.RunAsync(), "A to be refused")!.English, StringComparison.Ordinal);
            Assert.Empty(Ran());
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A shell command that writes its name to the record, then waits until it is stopped, or ends with a code.</summary>
    private RunConfiguration Writes(string name, bool waits = false, int code = 0) => new()
    {
        Name = name,
        Kind = RunKind.Shell,
        TypedInPlace = true,
        Commands = $"{record.Writes(name)}\n{(!waits ? $"exit {code}" : OperatingSystem.IsWindows() ? "Start-Sleep 600" : "sleep 600")}",
    };

    private string[] Ran() => record.Lines();

    /// <summary>A window on the folder with these configurations, the last chosen.</summary>
    private MainWindow Opened(params RunConfiguration[] configurations)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        window.SetConfigurations(configurations, configurations[^1].Name);
        return window;
    }
}

/// <summary>A file that shell commands write their names to as they run, a line each, read while one may be writing it.</summary>
internal sealed class StepRecord(string file)
{
    private string[] read = [];

    /// <summary>The command, in the system's own shell, that writes a name to it.</summary>
    public string Writes(string name) => OperatingSystem.IsWindows() ? $"Add-Content -Path '{file}' -Value '{name}'" : $"echo '{name}' >> '{file}'";

    /// <summary>The names written so far; those last read while Windows lets none read a file being written.</summary>
    public string[] Lines()
    {
        try
        {
            if (File.Exists(file))
            {
                using StreamReader reader = new(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                read = reader.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            }
        }
        catch (IOException)
        {
            // Read again as the test looks again.
        }
        return read;
    }
}
