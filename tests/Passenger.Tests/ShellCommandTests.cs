using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Run configurations of a shell command (#3776): a script file goes by its first line whether or not it may be run
/// itself, or by the shell its kind names; commands typed in place in Edit Configurations run in the system's shell or the
/// one named, each with its arguments, folder and variables, in a folder whose path has a space and an umlaut. Its exit code
/// is told, Stop asks it to end, and nothing of it runs in a folder not trusted.</summary>
[AboutMacOS("starts scripts by their first lines, one without the right to run among them, and keeps typed commands in the person's temporary folder")]
public sealed class ShellCommandTests : IDisposable
{
    private readonly string settings = TestFolders.Create("settings-");
    private readonly string folder;

    public ShellCommandTests()
    {
        folder = Path.Combine(PathNames.Canonical(TestFolders.Create("shell-")), "Kör här");
        Directory.CreateDirectory(Path.Combine(folder, "in here"));
    }

    public void Dispose()
    {
        TestFolders.Delete(settings);
        TestFolders.Delete(Path.GetDirectoryName(folder)!);
    }

    [AvaloniaFact]
    public void A_shell_command_runs_as_its_script_or_what_is_typed_says()
    {
        Flow.StepApart<ShellCommandTests>("each kind of script runs with its arguments folder and variables and tells its exit code", t => t.Each_kind_of_script_runs_with_its_arguments_folder_and_variables_and_tells_its_exit_code());
        Flow.StepApart<ShellCommandTests>("commands typed in Edit Configurations run and are there as the folder opens again", t => t.Commands_typed_in_Edit_Configurations_run_and_are_there_as_the_folder_opens_again());
        Flow.StepApart<ShellCommandTests>("Stop asks a shell command to end and Debug takes none", t => t.Stop_asks_a_shell_command_to_end_and_Debug_takes_none());
        Flow.StepApart<ShellCommandTests>("one runs beside what has the Run window each with its own Stop and Rerun", t => t.One_runs_beside_what_has_the_Run_window_each_with_its_own_Stop_and_Rerun());
        Flow.StepApart<ShellCommandTests>("a shell command of a folder not trusted says so and runs nothing", t => t.A_shell_command_of_a_folder_not_trusted_says_so_and_runs_nothing());
    }

    private void Each_kind_of_script_runs_with_its_arguments_folder_and_variables_and_tells_its_exit_code()
    {
        const string Sh = "echo \"$GREETING [$1|$2] in ${PWD##*/}\"\nexit 3\n";
        const string Batch = "@echo off\r\nsetlocal EnableDelayedExpansion\r\nset \"second=%~2\"\r\nfor %%F in (\"%CD%\") do echo !GREETING! [%~1^|!second!] in %%~nxF\r\nexit /b 3\r\n";
        const string PowerShell = "Write-Output \"$env:GREETING [$($args[0])|$($args[1])] in $(Split-Path -Leaf $PWD)\"\nexit 3\n";
        (string File, string? Text, RunConfiguration Runs)[] scripts = OperatingSystem.IsWindows()
            ?
            [
                ("batch ü.cmd", Batch, new()),
                ("power.ps1", PowerShell, new()),
                ("typed", null, new() { Commands = PowerShell }),
                ("typed in cmd", null, new() { Commands = Batch, Shell = "cmd" }),
            ]
            :
            [
                ("no right.sh", "#!/bin/sh\n" + Sh, new()),
                ("first line", "#!/usr/bin/env bash\n[ -n \"$BASH_VERSION\" ] || exit 9\n" + Sh, new()),
                ("nothing said ü", Sh, new()),
                ("typed", null, new() { Commands = Sh }),
                ("typed in bash", null, new() { Commands = "[ -n \"$BASH_VERSION\" ] || exit 9\n" + Sh, Shell = "bash" }),
            ];
        MainWindow window = Keeping();
        try
        {
            foreach ((string file, string? text, RunConfiguration runs) in scripts)
            {
                string script = Path.Combine(folder, file);
                if (text is not null)
                {
                    File.WriteAllText(script, text);
                }
                window.SetConfigurations([runs with
                {
                    Name = file, Kind = RunKind.Shell, ScriptFile = text is null ? string.Empty : script, TypedInPlace = text is null, Arguments = "one \"two & three\"",
                    WorkingDirectory = "in here", Environment = new() { ["GREETING"] = "Grüß dich" },
                }], file);
                Assert.True(Ui.Await(window.RunAsync(), $"{file} to start") is null, $"{file} did not run: {window.Status}");
                Ui.WaitFor(() => Script(window).Ended.IsCompleted, $"{file} to end");
                string output = Script(window).Console.Document.Snapshot.ToString();
                Assert.True(output.Contains("Grüß dich [one|two & three] in in here", StringComparison.Ordinal), $"{file} did not get its variable, arguments or folder:\n{output}");
                Assert.True(Ui.Await(window.RunEnd, "its exit code") == 3, $"{file}'s exit code is not told:\n{output}");
            }
        }
        finally
        {
            window.Close();
        }
    }

    private void Commands_typed_in_Edit_Configurations_run_and_are_there_as_the_folder_opens_again()
    {
        MainWindow window = Keeping();
        try
        {
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Ui.Settle();
            Ui.Click(dialog.AddButton);
            Ui.Click(Assert.IsType<ContextMenu>(dialog.AddMenu).Items.OfType<MenuItem>().Single(i => Equals(i.Header, LaunchWords.ShellKind.Shown)));
            Ui.Settle();
            dialog.NameBox.Text = "Two";
            Ui.Settle();
            dialog.Ok();
            Ui.Settle();
            Assert.True(dialog.IsVisible && dialog.Problem == LaunchWords.NoShellCommandToRun("Two").Shown, $"A shell command that names nothing to run is kept: {dialog.Problem}");
            Assert.True(dialog.ScriptFileBox.IsEffectivelyVisible && !dialog.CommandsBox.IsEffectivelyVisible, "A script file's page shows no box for its path, or one for commands too");
            dialog.ShellRunsBox.SelectedIndex = 1;
            Ui.Settle();
            Assert.True(dialog.CommandsBox.IsEffectivelyVisible && !dialog.ScriptFileBox.IsEffectivelyVisible, "Commands typed in place have no box to be typed in");
            dialog.CommandsBox.Text = "echo first\necho second";
            Ui.Settle();
            Ui.WaitFor(() => dialog.ShellBox.ItemCount > 0, "the machine's shells to be offered");
            dialog.Ok();
            Ui.WaitFor(() => window.RunConfigurationsDialog is null, () => $"the dialog to close: {dialog.Problem}");
            window.Close();

            window = Keeping();
            Assert.True(window.Configuration is { Name: "Two", Kind: RunKind.Shell, TypedInPlace: true, Commands: "echo first\necho second" }, $"The commands are not kept with the folder: {window.Configuration}");
            Assert.True(Ui.Await(window.RunAsync(), "the commands to start") is null, $"The commands did not run: {window.Status}");
            Ui.WaitFor(() => Script(window).Ended.IsCompleted, "the commands to end");
            string output = Script(window).Console.Document.Snapshot.ToString();
            Assert.True(output.IndexOf("first", StringComparison.Ordinal) is >= 0 and var first && output.IndexOf("second", first, StringComparison.Ordinal) > first, $"Not each command ran:\n{output}");
            string left = Path.Combine(UserTemporary.Of(settings, UserTemporary.ShellCommands), Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Ui.WaitFor(() => !Directory.Exists(left) || !Directory.EnumerateFiles(left).Any(), "the file the commands were written to to go with their run");
        }
        finally
        {
            window.Close();
        }
    }

    private void Stop_asks_a_shell_command_to_end_and_Debug_takes_none()
    {
        MainWindow window = Keeping();
        try
        {
            window.SetConfigurations([new()
            {
                Name = "Waits", Kind = RunKind.Shell, TypedInPlace = true,
                Commands = OperatingSystem.IsWindows() ? "'waiting'; Start-Sleep 600" : "echo waiting; sleep 600",
            }], "Waits");
            Assert.True(window.Actions.WhyNot(AppActions.Debug, window.Actions.Context())?.English == Refusals.ShellOnlyRuns("Waits").English, "Debug is offered for a shell command");
            Assert.True(Ui.Await(window.RunAsync(), "the command to start") is null, $"The command did not run: {window.Status}");
            Ui.WaitFor(() => Script(window).Console.Document.Snapshot.ToString().Split('\n').Any(l => l.Trim() == "waiting"), "the command to say it waits");
            Assert.Equal("running", window.Listed(window.Configuration!).State);
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "the command to stop");
            Assert.True(Script(window).WasStopped, "The command ended by itself, not by Stop");
        }
        finally
        {
            window.Close();
        }
    }

    private void One_runs_beside_what_has_the_Run_window_each_with_its_own_Stop_and_Rerun()
    {
        StepRecord record = new(Path.Combine(settings, "ran.txt"));
        RunConfiguration Runs(string name, string then, ConsoleKind console = ConsoleKind.Internal) =>
            new() { Name = name, Kind = RunKind.Shell, TypedInPlace = true, Commands = $"{record.Writes(name)}\n{then}", Console = console };
        string waits = OperatingSystem.IsWindows() ? "Start-Sleep 600" : "sleep 600";
        MainWindow window = Keeping();
        try
        {
            window.SetConfigurations([Runs("Serves", waits), Runs("After", "exit 0"), Runs("Quick", "exit 3") with { After = ["After"] }, Runs("Stays", waits), Runs("In a tab", waits, ConsoleKind.Terminal)], "Serves");
            Assert.True(Ui.Await(window.RunAsync(), "Serves to start") is null, $"Serves did not run: {window.Status}");
            Ui.WaitFor(() => record.Lines().Length == 1, "Serves to run");
            int? serves = Tab("Serves").ProcessId;

            Start("Quick");
            Ui.WaitFor(() => record.Lines() is ["Serves", "Quick", "After"], () => $"Quick and what runs after it: {string.Join(", ", record.Lines())}");
            Ui.WaitFor(() => Tab("After").State == PartState.Ended, "After to end");
            Assert.Equal(["Serves", "Quick", "After"], window.BottomPanel.RunWindow.Parts.Select(p => p.Name));
            Assert.Equal((3, PartState.Running), (Tab("Quick").ExitCode, Tab("Serves").State));

            Start("Stays");
            Ui.WaitFor(() => record.Lines().Length == 4, "Stays to run");
            Assert.True(window.BottomPanel.RunWindow.ShownPart?.Name == "Stays" && window.Listed(window.Configuration!).Runs.Running == 1, "The Run window does not show what was just started");
            // On the toolbar Run starts again whichever of those running is chosen, and starts one that isn't.
            foreach ((string chosen, bool runs) in (ReadOnlySpan<(string, bool)>)[("Serves", true), ("Quick", false), ("Stays", true)])
            {
                Assert.True(window.SelectConfiguration(chosen), $"No run configuration {chosen}");
                Ui.Settle();
                DebugSessionsTests.Shows(window, "RunButton", runs ? LaunchWords.RerunNamed(chosen) : ActionTitles.RunProgram, runs ? IconKeys.Rerun : IconKeys.Run);
            }
            // Its buttons name the program they are for, a screen reader's name and the tip before its keys alike.
            foreach ((string action, Words says) in (ReadOnlySpan<(string, Words)>)[(AppActions.RunWindowRerun, LaunchWords.RerunNamed("Stays")), (AppActions.RunWindowStop, LaunchWords.StopNamed("Stays"))])
            {
                Button button = window.BottomPanel.RunWindow.ShownPart!.Console.GetVisualDescendants().OfType<Button>().Single(b => b.Name == action);
                Assert.Equal((says.Shown, ActionTips.Named(says, ActionTips.Keys(action)).Shown), (AutomationProperties.GetName(button), ActionTips.Of(button)));
            }
            int? stays = Tab("Stays").ProcessId;
            window.Perform(AppActions.RunWindowRerun);
            Ui.WaitFor(() => record.Lines().Length == 5 && Tab("Stays") is { State: PartState.Running, ProcessId: { } now } && now != stays, "Stays to run again in its tab");
            Assert.True(Tab("Serves") is { IsRunning: true } serving && serving.ProcessId == serves, "Rerun in one's tab ended or restarted the program beside it");

            // Another is chosen, yet the tab shown says whose Rerun it is.
            stays = Tab("Stays").ProcessId;
            window.BottomPanel.RunWindow.ShowPart(Tab("Serves"));
            window.Perform(AppActions.RunWindowRerun);
            Ui.WaitFor(() => record.Lines().Length == 6 && Tab("Serves") is { State: PartState.Running, ProcessId: { } again } && again != serves, () => $"Serves to run again: {string.Join(", ", record.Lines())}");
            Assert.Equal("Serves", record.Lines()[^1]);
            Assert.True(Tab("Stays") is { IsRunning: true } still && still.ProcessId == stays, "Rerun of another ended what runs beside it");

            Start("In a tab");
            Ui.PumpUntil(() => record.Lines().Length == 7, "one that uses the terminal to run beside them");
            window.BottomPanel.RunWindow.ShowPart(Tab("Stays"));
            window.Perform(AppActions.RunWindowStop);
            Ui.WaitFor(() => Tab("Stays").State == PartState.Ended, "its tab's Stop to end Stays");
            Assert.True(Tab("Serves").IsRunning && window.Listed(window.Configuration!).Runs.Running == 1, "Stop in one's tab ended another");
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "Stop to end everything that runs");
        }
        finally
        {
            window.Close();
        }

        void Start(string name)
        {
            Assert.True(window.SelectConfiguration(name));
            Assert.True(Ui.Await(window.RunAsync(), $"{name} to start") is null, $"{name} did not run beside Serves: {window.Status}");
        }

        PartRun Tab(string name) => window.BottomPanel.RunWindow.Parts.Single(p => p.Name == name);
    }

    private void A_shell_command_of_a_folder_not_trusted_says_so_and_runs_nothing()
    {
        string ran = Path.Combine(folder, "ran");
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
            Ui.ClickButton(window.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            window.SetConfigurations([new() { Name = "Marks", Kind = RunKind.Shell, TypedInPlace = true, Commands = "echo ran > ran" }], "Marks");
            Assert.Equal(Refusals.Untrusted.English, window.Listed(window.Configuration!).WhyNot?.English);
            Assert.Equal(Refusals.Untrusted.English, Ui.Await(window.RunAsync(), "Run to be refused")?.English);
            Assert.False(File.Exists(ran), "A shell command ran in a folder not trusted");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What Run last started, a shell command, in its console.</summary>
    private static PartRun Script(MainWindow window) => Assert.IsType<PartRun>(window.Builds.LastBeside);

    private MainWindow Keeping()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }
}
