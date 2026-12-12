using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ModelContextProtocol.Client;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A Passenger nobody sees (an agent's own, a screenshot's, a test's window) runs every Godot game it starts headless,
/// whatever its configuration and the Godot setting say, while a person's window runs its game as configured. Godot is a
/// stand-in that keeps the arguments it was started with and ends, so no window opens here whatever Passenger asks of it,
/// and no Godot is needed; the game is one of GDScript alone, which needs no build.</summary>
[AboutMacOS]
public sealed class GodotUnseenTests : McpRig
{
    private readonly string game = PathNames.Canonical(TestFolders.Create("godot-unseen-"));

    private readonly StandInGodot godot = StandInGodot.Make();

    public GodotUnseenTests()
    {
        File.WriteAllText(Path.Combine(game, "project.godot"), "; Engine configuration file.\nconfig_version=5\n\n[application]\n\nconfig/name=\"Lonely\"\n"
            + "run/main_scene=\"res://main.tscn\"\nconfig/features=PackedStringArray(\"4.7\")\n");
        File.WriteAllText(Path.Combine(game, "main.tscn"), "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://main.gd\" id=\"1\"]\n\n"
            + "[node name=\"Main\" type=\"Node\"]\nscript = ExtResource(\"1\")\n");
        File.WriteAllText(Path.Combine(game, "main.gd"), "extends Node\n");
        DeleteAtEnd(game);
        DeleteAtEnd(godot.Folder);
    }

    /// <summary>The generated configuration of the game.</summary>
    private const string Lonely = "Lonely";

    /// <summary>An agent's own Passenger and a screenshot's agent run a Godot game headless, with no window on the
    /// screen.</summary>
    [Fact]
    public async Task An_agents_godot_games_are_headless()
    {
        await Flow.StepApartAsync(nameof(An_agents_own_passenger_runs_a_godot_game_with_no_window_though_nothing_it_was_given_says_so), () => new GodotUnseenTests(),
            test => test.An_agents_own_passenger_runs_a_godot_game_with_no_window_though_nothing_it_was_given_says_so());
        await Flow.StepApartAsync(nameof(A_screenshots_agent_runs_a_godot_game_headless_with_no_window_on_the_screen), () => new GodotUnseenTests(),
            test => test.A_screenshots_agent_runs_a_godot_game_headless_with_no_window_on_the_screen());
    }

    /// <summary>A person's window runs the game with a window and its gamepads, one nobody sees runs it headless
    /// once; Godot's editor sends no telemetry unasked.</summary>
    [AvaloniaFact]
    public void A_persons_window_runs_a_godot_game_with_a_window()
    {
        Flow.StepApart<GodotUnseenTests>(nameof(A_persons_window_runs_the_game_with_a_window_and_one_nobody_sees_runs_it_headless_once),
            test => test.A_persons_window_runs_the_game_with_a_window_and_one_nobody_sees_runs_it_headless_once());
        OpenWindows.CloseAll();
        Flow.StepApart<GodotUnseenTests>(nameof(A_game_planned_headless_goes_without_SDLs_HID_gamepads_one_in_a_persons_window_keeps_them_and_the_editor_sends_no_telemetry),
            test => test.A_game_planned_headless_goes_without_SDLs_HID_gamepads_one_in_a_persons_window_keeps_them_and_the_editor_sends_no_telemetry());
        OpenWindows.CloseAll();
        Flow.StepApart<GodotUnseenTests>(nameof(Run_where_no_godot_is_there_offers_Install_Godot_which_installs_godots_latest_release_checked_and_runs_the_game_on_it),
            test => test.Run_where_no_godot_is_there_offers_Install_Godot_which_installs_godots_latest_release_checked_and_runs_the_game_on_it());
    }

    /// <summary>Run where Settings names a Godot that is not there offers Install Godot, whose question says first why Run was
    /// refused: Godot's latest release (a stand-in of its GitHub release) is downloaded, held to the SHA-512 its list gives,
    /// placed in the install folder and made Settings' Godot, and Run runs the game on it.</summary>
    private void Run_where_no_godot_is_there_offers_Install_Godot_which_installs_godots_latest_release_checked_and_runs_the_game_on_it()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Skip("The stand-in Godot is a shell script laid out as Godot's Linux archive is: macOS's holds an app bundle, Windows' an .exe");
            return;
        }
        string installs = PathNames.Canonical(TestFolders.Create("godot-installs-"));
        string kept = Path.Combine(godot.Folder, "installed-arguments.txt");
        DeleteAtEnd(installs);
        (OSPlatform system, Architecture processor) = GodotInstall.ThisSystem();
        string name = $"Godot_v4.8-stable{GodotInstall.ArchiveEndings(system, processor)[0]}";
        string top = name[..^".zip".Length];
        string staged = TestFolders.Create("godot-archive-");
        DeleteAtEnd(staged);
        Directory.CreateDirectory(Path.Combine(staged, top, "GodotSharp", "Api"));
        File.WriteAllText(Path.Combine(staged, top, "GodotSharp", "Api", "GodotSharp.dll"), string.Empty);
        string program = Path.Combine(staged, top, "Godot_v4.8-stable_mono_linux.x86_64");
        File.WriteAllText(program, "#!/bin/sh\ncase \" $* \" in *\" --version \"*) echo 4.8.stable.mono.official.standin; exit 0;; esac\n"
            + $"printf '%s\\n' \"$@\" > '{kept}.part'\nmv '{kept}.part' '{kept}'\n");
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string archive = Path.Combine(TestFolders.Create("godot-zip-"), name);
        DeleteAtEnd(Path.GetDirectoryName(archive)!);
        System.IO.Compression.ZipFile.CreateFromDirectory(staged, archive);
        string sha512 = Convert.ToHexStringLower(System.Security.Cryptography.SHA512.HashData(File.ReadAllBytes(archive)));
        using StandInHttp feed = new(async exchange =>
        {
            if (exchange.Path == "/latest/download/SHA512-SUMS.txt")
            {
                await exchange.ReplyAsync(200, "text/plain", $"{new string('0', 128)}  Godot_v4.8-stable_mono_export_templates.tpz\n{sha512}  {name}\n");
            }
            else if (exchange.Path == $"/download/4.8-stable/{name}")
            {
                await using FileStream body = File.OpenRead(archive);
                await exchange.HeadAsync(200, "application/zip", body.Length);
                await body.CopyToAsync(exchange.Stream, exchange.Ending);
            }
            else
            {
                await exchange.ReplyAsync(404, "text/plain", "not here");
            }
        });
        Environment.SetEnvironmentVariable(GodotInstall.Variable, feed.Root + "/");
        GodotInstall.FolderStandIn = installs;
        MainWindow window = Open(unseen: false);
        try
        {
            string missing = Path.Combine(installs, "no-godot", "Godot");
            window.ApplySettings(window.Settings with { GodotExecutable = missing });
            List<string> tellings = [];
            window.Actions.Work.Told += (_, end) => tellings.Add(end.Said.Shown);
            string? Told() => tellings.LastOrDefault(t => t.Contains("Godot", StringComparison.Ordinal) && (t.StartsWith("Godot 4.8", StringComparison.Ordinal) || t.StartsWith("No Godot", StringComparison.Ordinal)));
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d != window.Questions.Showing(Declared.RunWithHotReload)) || Told() is not null,
                () => $"Run, finding no Godot, to offer Install Godot ({window.Actions.Work.Of(AppActions.InstallGodot)?.Stage.Shown}; {window.Status})", TimeSpan.FromMinutes(1));
            // Run asks too whether to run with Hot Reload, which stays open beside it.
            ConfirmDialog dialog = DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().SingleOrDefault(d => d != window.Questions.Showing(Declared.RunWithHotReload))
                ?? throw new InvalidOperationException($"Install Godot asked nothing: {string.Join(" | ", tellings)}"));
            Assert.Equal("Install Godot 4.8?", dialog.Title);
            string[] said = [.. dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty)];
            Assert.True(said.Any(t => t.Contains(missing, StringComparison.Ordinal) && t.Contains(". Once it is installed, Run runs again.", StringComparison.Ordinal)),
                $"The question does not begin with why Run was refused, naming {missing}: {string.Join(" | ", said)}");
            Ui.ClickButton(dialog, "Install");
            Ui.WaitFor(() => Told() is not null, () => $"Install Godot to end ({window.Actions.Work.Of(AppActions.InstallGodot)?.Stage.Shown}; {window.Status})", TimeSpan.FromMinutes(2));
            string installed = Path.Combine(installs, top, "Godot_v4.8-stable_mono_linux.x86_64");
            Assert.True(Told() == $"Godot 4.8 is installed at {installed} and is Settings' Godot executable", $"Install Godot came to: {string.Join(" | ", tellings)}");
            Assert.Equal(installed, window.Settings.GodotExecutable);
            Assert.DoesNotContain(Directory.EnumerateDirectories(installs), d => Path.GetFileName(d).StartsWith(".passenger-install-", StringComparison.Ordinal));
            Ui.WaitFor(() => File.Exists(kept), () => $"Run, refused for want of Godot, to run the game again on the Godot installed ({window.Status})", TimeSpan.FromMinutes(1));
            Assert.Contains("--path", File.ReadAllLines(kept));
        }
        finally
        {
            window.Close();
            GodotInstall.FolderStandIn = null;
            Environment.SetEnvironmentVariable(GodotInstall.Variable, "http://127.0.0.1:9/");
        }
    }

    /// <summary>An agent's own Passenger, started outside a test run (no PASSENGER_START), runs the game with no window though
    /// neither its configuration nor the Godot setting asks it to: headless, or drawn where no screen shows it, on macOS
    /// through Godot's embedded display, on Windows in a window of a desktop of its own, on Linux in Xvfb's.</summary>
    private async Task An_agents_own_passenger_runs_a_godot_game_with_no_window_though_nothing_it_was_given_says_so()
    {
        KeepSettings(new System.Text.Json.Nodes.JsonObject { ["godotExecutable"] = godot.Executable });
        await using McpClient client = await Start(["--mcp", game], environment: new() { [McpProxy.StartVariable] = null, [GodotExecutables.Variable] = godot.Executable }, languageServer: false);
        JsonElement ran = await Call(client, McpTools.Run, new() { ["configuration"] = Lonely, ["waitSeconds"] = 60 });
        IReadOnlyList<string> started = await godot.StartedAsync($"the game's start ({ran})");
        string unseen = !GodotExecutables.DrawsWithoutWindow("4.7.2") ? GodotExecutables.Headless : OperatingSystem.IsMacOS() ? GodotExecutables.Embedded : "--resolution";
        Assert.True(started.Contains(unseen), $"The agent's own Passenger started Godot with a window, as {string.Join(' ', started)}");
    }

    /// <summary>A screenshot, started outside a test run, whose agent runs the game: Godot is started headless, so no game
    /// window comes up on the screen of whoever took the picture.</summary>
    private async Task A_screenshots_agent_runs_a_godot_game_headless_with_no_window_on_the_screen()
    {
        string agent = TestFolders.Create("unseen-agent-");
        DeleteAtEnd(agent);
        KeepSettings(new System.Text.Json.Nodes.JsonObject { ["godotExecutable"] = godot.Executable });
        string[] calls =
        [
            JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 2, method = "tools/call", @params = new { name = McpTools.Run, arguments = new { configuration = Lonely, waitSeconds = 60 } } }),
        ];
        (string command, string answers) = await ScreenshotAgent.WriteAsync(agent, calls);
        string picture = Path.Combine(OwnState, "unseen.png");
        Process passenger = StartPassenger([game, "--agent", command, "--size", "960x500", "--scale", "1", "--screenshot", picture],
            environment: new() { [McpProxy.StartVariable] = null, [GodotExecutables.Variable] = godot.Executable }, languageServer: false);
        Assert.True(await Waiting.Within(passenger.WaitForExitAsync(Cancel), TimeSpan.FromMinutes(5), Cancel), $"The screenshot whose agent runs the game never ended.{Said()}");
        string answered = File.Exists(answers) ? await File.ReadAllTextAsync(answers, Cancel) : "(no answers)";
        Assert.True(passenger.ExitCode == 0, $"The screenshot ended with exit code {passenger.ExitCode}; its agent was answered:\n{answered}{Said()}");
        IReadOnlyList<string> started = await godot.StartedAsync($"the game's start (the agent was answered:\n{answered})");
        Assert.True(started.Contains(GodotExecutables.Headless), $"The screenshot started Godot with a window, as {string.Join(' ', started)}");
    }

    /// <summary>A person's window runs the game as its configuration says, with a window; a window nobody sees runs it headless,
    /// once where its configuration says --headless itself.</summary>
    private void A_persons_window_runs_the_game_with_a_window_and_one_nobody_sees_runs_it_headless_once()
    {
        MainWindow persons = Open(unseen: false);
        try
        {
            Ui.Launched(persons, persons.RunAsync(), "the game's start from a person's window");
            Ui.WaitFor(() => godot.Started is not null, "the stand-in Godot's start from a person's window");
            IReadOnlyList<string> started = godot.Started!;
            Assert.False(started.Contains(GodotExecutables.Headless), $"A person's window started its game headless, as {string.Join(' ', started)}");
        }
        finally
        {
            persons.Close();
        }
        Ui.Settle();

        MainWindow unseen = Open(unseen: true);
        try
        {
            RunConfiguration generated = unseen.Configurations.Single(c => c.Generated && c.Name == Lonely);
            foreach (RunConfiguration chosen in (RunConfiguration[])[generated, generated with { Name = "Lonely headless", Generated = false, Arguments = GodotExecutables.Headless }])
            {
                godot.Forget();
                if (!chosen.Generated)
                {
                    unseen.SetConfigurations([chosen], chosen.Name);
                }
                Ui.Launched(unseen, unseen.RunAsync(), $"{chosen.Name}'s start from a window nobody sees");
                Ui.WaitFor(() => godot.Started is not null, $"the stand-in Godot's start for {chosen.Name} from a window nobody sees");
                IReadOnlyList<string> started = godot.Started!;
                Assert.True(started.Count(a => a == GodotExecutables.Headless) == 1,
                    $"A window nobody sees did not start {chosen.Name} headless once, with \"{chosen.Arguments}\" its own arguments: it started Godot with {string.Join(' ', started)}");
                // The stand-in has written what it was started with a moment before it ends, which the next start waits out.
                Ui.WaitFor(() => !unseen.IsRunning, () => $"{chosen.Name}'s stand-in Godot to end ({unseen.Status})");
            }
        }
        finally
        {
            unseen.Close();
        }
    }

    /// <summary>A plan's environment reaches a game the debugger or the terminal starts: a window nobody sees plans its headless
    /// game without SDL's HID gamepads, and a person's window leaves its game's alone. Godot's editor, whose builds of a C#
    /// game inherit its environment, is planned with each telemetry switch on or as the person's environment sets it, the
    /// game with none it lacked.</summary>
    private void A_game_planned_headless_goes_without_SDLs_HID_gamepads_one_in_a_persons_window_keeps_them_and_the_editor_sends_no_telemetry()
    {
        foreach ((bool unseen, string? gamepads) in ((bool, string?)[])[(false, null), (true, GodotExecutables.HidGamepadsOff)])
        {
            MainWindow window = Open(unseen);
            try
            {
                RunConfiguration generated = window.Configurations.Single(c => c.Generated && c.Name == Lonely);
                (LaunchPlan? plan, Words? problem) = Ui.Await(window.Builds.ResolvePlanAsync(generated, null), "the game's plan", TimeSpan.FromMinutes(1));
                Assert.True(plan is not null, $"The game has no plan: {problem}");
                Assert.True(plan.Environment.GetValueOrDefault(GodotExecutables.HidGamepads) == gamepads,
                    $"A window {(unseen ? "nobody sees" : "of a person's")} planned Godot with {string.Join(' ', plan.Arguments)} and the environment {string.Join(", ", plan.Environment)}");
                Assert.True(!plan.Environment.Keys.Intersect(TelemetryOptOuts.All, StringComparer.OrdinalIgnoreCase).Any(),
                    $"The game, the person's own program, was planned with a telemetry switch the person's environment does not set: {string.Join(", ", plan.Environment)}");
                RunConfiguration editor = window.Configurations.Single(c => c.Generated && c.GodotEditor);
                (LaunchPlan? editing, Words? unplanned) = Ui.Await(window.Builds.ResolvePlanAsync(editor, null), "the editor's plan", TimeSpan.FromMinutes(1));
                Assert.True(editing is not null, $"Godot's editor has no plan: {unplanned}");
                foreach (string variable in TelemetryOptOuts.All)
                {
                    string expected = Environment.GetEnvironmentVariable(variable) ?? TelemetryOptOuts.On;
                    string? given = editing.Environment.GetValueOrDefault(variable) ?? Environment.GetEnvironmentVariable(variable);
                    Assert.True(given == expected, $"Godot's editor was planned with {variable} {given ?? "unset"}, so a build of the game it runs "
                        + $"{(expected == TelemetryOptOuts.On ? "sends what the person never asked to send" : "loses the person's own value")}: {string.Join(", ", editing.Environment)}");
                }
            }
            finally
            {
                window.Close();
            }
            Ui.Settle();
        }
    }

    /// <summary>A window on the game, Godot the stand-in, the game's configuration chosen.</summary>
    private MainWindow Open(bool unseen)
    {
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, StartsLanguageServer = false, Unseen = unseen };
        window.Show();
        window.ApplySettings(window.Settings with { GodotExecutable = godot.Executable });
        Ui.Await(window.OpenFolder(game), "the game's folder to open");
        Ui.Settle();
        Ui.WaitFor(() => window.Configurations.Any(c => c.Generated && c.Name == Lonely),
            () => $"the game's configuration ({string.Join(", ", window.Configurations.Select(c => c.Name))})");
        Assert.True(window.SelectConfiguration(Lonely));
        return window;
    }
}

/// <summary>A stand-in Godot: it answers <c>--version</c> as Godot 4.7.2 does, and otherwise keeps the arguments it was
/// started with, one a line, and ends.</summary>
public sealed class StandInGodot
{
    private StandInGodot(string folder, string executable)
    {
        Folder = folder;
        Executable = executable;
    }

    public string Folder { get; }

    public string Executable { get; }

    private string Kept => Path.Combine(Folder, "arguments.txt");

    public static StandInGodot Make()
    {
        string folder = PathNames.Canonical(TestFolders.Create("standin-godot-"));
        string kept = Path.Combine(folder, "arguments.txt");
        const string Answer = "4.7.2.stable.official.standin";
        if (OperatingSystem.IsWindows())
        {
            string batch = Path.Combine(folder, "godot.cmd");
            // One write of the whole start, beside and moved into place, so none left unfinished is ever added to.
            File.WriteAllText(batch, $"@echo off\r\nif \"%~2\"==\"--version\" (\r\n  echo {Answer}\r\n  exit /b 0\r\n)\r\n"
                + $"(for %%a in (%*) do echo %%~a) >\"{kept}.part\"\r\nmove /y \"{kept}.part\" \"{kept}\" >nul\r\n");
            return new StandInGodot(folder, batch);
        }
        string script = Path.Combine(folder, "godot");
        File.WriteAllText(script, $"#!/bin/sh\ncase \" $* \" in *\" --version \"*) echo {Answer}; exit 0;; esac\n"
            + $"printf '%s\\n' \"$@\" > '{kept}.part'\nmv '{kept}.part' '{kept}'\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return new StandInGodot(folder, script);
    }

    /// <summary>The arguments of its last start but <c>--version</c>, or null before it is started.</summary>
    public IReadOnlyList<string>? Started => File.Exists(Kept) ? [.. File.ReadAllLines(Kept).Select(l => l.Trim()).Where(l => l.Length > 0)] : null;

    /// <summary>The arguments of its last start but <c>--version</c>, once it has been started, off the UI thread.</summary>
    public async Task<IReadOnlyList<string>> StartedAsync(string what)
    {
        Assert.True(await Waiting.UntilAsync(() => File.Exists(Kept), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken),
            $"The stand-in Godot was never started for {what}");
        return Started!;
    }

    /// <summary>Forgets its last start, so the next one is waited for.</summary>
    public void Forget()
    {
        if (File.Exists(Kept))
        {
            File.Delete(Kept);
        }
    }
}

/// <summary>An agent for a screenshot's <c>--agent</c> step: a shell script (PowerShell's on Windows) that joins the capture's
/// window through <c>passenger --mcp-attach</c>, as an agent's MCP client does, initializes, and makes the calls given one at
/// a time, each answered before the next, every answer kept. Its relay starts headless where it finds no window.</summary>
public static class ScreenshotAgent
{
    private const string Initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";

    private const string Initialized = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";

    /// <summary>Writes the agent into its folder: the command that runs it, and the file its answers are kept in. Each call
    /// is a JSON-RPC line whose id counts from 2.</summary>
    public static async Task<(string Command, string Answers)> WriteAsync(string folder, IReadOnlyList<string> calls)
    {
        string answers = Path.Combine(folder, "answers.txt");
        if (OperatingSystem.IsWindows())
        {
            string script = Path.Combine(folder, "agent.ps1");
            await File.WriteAllTextAsync(script, $$"""
                $env:{{Passenger.App.Mcp.McpProxy.StartVariable}} = 'headless'
                $start = New-Object System.Diagnostics.ProcessStartInfo $env:PASSENGER, "--mcp-attach $env:PASSENGER_PID"
                $start.UseShellExecute = $false
                $start.RedirectStandardInput = $true
                $start.RedirectStandardOutput = $true
                $server = [System.Diagnostics.Process]::Start($start)
                function Ask($line, $id) {
                    $server.StandardInput.WriteLine($line)
                    do { $answer = $server.StandardOutput.ReadLine() } until ($answer -match ('"id":' + $id))
                    $answer
                }
                $answers = @(Ask '{{Initialize}}' 1)
                $server.StandardInput.WriteLine('{{Initialized}}')
                {{string.Join("\n", calls.Select((call, i) => $"$answers += Ask '{call}' {i + 2}"))}}
                $server.StandardInput.Close()
                $server.WaitForExit()
                Set-Content -Path '{{answers}}' -Value $answers
                """, TestContext.Current.CancellationToken);
            return ($"powershell -NoProfile -ExecutionPolicy Bypass -File \"{script}\"", answers);
        }
        string shell = Path.Combine(folder, "agent.sh");
        await File.WriteAllTextAsync(shell, $$"""
            cd '{{folder}}'
            mkfifo calls
            {{Passenger.App.Mcp.McpProxy.StartVariable}}=headless "$PASSENGER" --mcp-attach "$PASSENGER_PID" < calls > answers.txt &
            exec 3> calls
            answered() { until grep -q "\"id\":$1" answers.txt; do sleep 0.1; done; }
            printf '%s\n' '{{Initialize}}' >&3
            answered 1
            printf '%s\n' '{{Initialized}}' >&3
            {{string.Join("\n", calls.Select((call, i) => $"printf '%s\\n' '{call}' >&3\nanswered {i + 2}"))}}
            exec 3>&-
            wait
            """, TestContext.Current.CancellationToken);
        return ($"sh \"{shell}\"", answers);
    }
}
