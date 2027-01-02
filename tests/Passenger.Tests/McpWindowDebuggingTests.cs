using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Mobile;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>McpWindowTests' agents on the person's window where one debugs through the window (a program in the terminal,
/// stopped, evaluated and typed into), so the class runs alone; with a project file's diagnostics during a build, and the
/// window's keys while ten thousand usages land.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpWindowDebuggingTests : McpRig, IClassFixture<RestoredFolders>
{
    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly RestoredFolders restored;

    public McpWindowDebuggingTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    /// <summary>An attached agent's debugging as one flow, each step one test's check in an instance of its own: a
    /// project file's diagnostics from its own checks while a build runs (whose console's end the agent reads in English),
    /// the person asked once before the agent first runs, sets a breakpoint, evaluates or types into a program in the
    /// terminal, and the window taking keys while the agent finds ten thousand usages.</summary>
    [AvaloniaFact]
    public void An_attached_agents_debugging_asks_the_person_once_and_its_work_leaves_the_window_its_keys()
    {
        restored.Expect(2);
        Flow.StepApart("an attached agent runs debugs in the terminal and reads project file diagnostics while a build runs", () => new McpWindowDebuggingTests(restored),
            t => t.An_attached_agent_runs_debugs_in_the_terminal_and_reads_project_file_diagnostics_while_a_build_runs());
        Flow.StepApart("the window takes keys while an attached agent finds ten thousand usages each with its line", () => new McpWindowDebuggingTests(restored),
            t => t.The_window_takes_keys_while_an_attached_agent_finds_ten_thousand_usages_each_with_its_line());
    }

    /// <summary>Shares one language-server-free window and attached agent across the terminal debugging prompts and the
    /// project-file diagnostics while a build runs.</summary>
    private void An_attached_agent_runs_debugs_in_the_terminal_and_reads_project_file_diagnostics_while_a_build_runs()
    {
        // A class at the end, whose comment's line has no code to stop at.
        Write("Program.cs", File.ReadAllText(Debugging.Helpers.Debuggees.Source("TerminalConsoleApp", "Program.cs")) + "\nstatic class Notes\n{\n    // Nothing runs here.\n}\n");
        MainWindow window = AgentsWindow(Folder, languageServer: false);
        window.SetConfigurations([new global::Passenger.App.Run.RunConfiguration
        {
            Name = "In the terminal",
            Project = Path.Combine(window.Folder!, "Sum.csproj"),
            Console = global::Passenger.App.Run.ConsoleKind.Terminal,
        }], "In the terminal");
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Flow.Step("an agent is asked once before it first runs sets a breakpoint evaluates or types into a program in the terminal",
                () => An_agent_is_asked_once_before_it_first_runs_sets_a_breakpoint_evaluates_or_types_into_a_program_in_the_terminal(window, client));
            Flow.Step("an agents diagnostics for a project file come from its own checks while a build runs",
                () => An_agents_diagnostics_for_a_project_file_come_from_its_own_checks_while_a_build_runs(window, client));
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>An agent's diagnostics for a project file wait for that file's own checks alone, never for a build running
    /// meanwhile.</summary>
    private void An_agents_diagnostics_for_a_project_file_come_from_its_own_checks_while_a_build_runs(MainWindow window, McpClient client)
    {
        File.WriteAllText(Path.Combine(Folder, "Directory.Build.targets"), """
            <Project>
              <Target Name="Slow" BeforeTargets="Build" Condition="'$(DesignTimeBuild)' != 'true' And Exists('slow')">
                <Exec Condition="'$(OS)' != 'Windows_NT'" Command="echo $$ &gt; slow.pid; exec sleep 120" />
                <Exec Condition="'$(OS)' == 'Windows_NT'" Command="powershell -NoProfile -Command &quot;Set-Content -Path slow.pid -Value $PID; Start-Sleep -Seconds 120&quot;" />
              </Target>
            </Project>
            """);
        File.WriteAllText(Path.Combine(Folder, "slow"), string.Empty);
        OwnProcess step = default;
        try
        {
            Assert.True(window.Perform(AppActions.Build));
            step = OwnProcess.Of(Processes.WrittenId(Path.Combine(Folder, "slow.pid"), "the build's slow step to start"));

            window.OpenFile(Path.Combine(Folder, "Sum.csproj"));
            window.EditorArea.CodeEditor.GoTo(new Passenger.Text.TextPosition(6, 0));
            window.KeyTextInput("<Import Project=\"Missing.props\" />");
            Task<JsonElement> diagnostics = Waiting.Apart(() => Call(client, McpTools.CodeProblems, new() { ["path"] = "Sum.csproj" }));
            JsonElement answer = Ui.AwaitPumped(diagnostics, "the project file's diagnostics", AgentLimit);
            JsonElement missing = Assert.Single(answer.EnumerateArray());
            Assert.Contains("Missing.props", missing.GetProperty("message").GetString(), StringComparison.Ordinal);
            // The build's step sleeps two minutes, so an answer that waited for the build comes after it.
            Assert.True(window.IsBuilding, "The build ended before the agent's diagnostics were answered: they waited for it");
            ConsoleEndInEachReadersLanguage(window, client, step);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            step.Kill();
            Ui.PumpUntil(() => !window.IsBuilding, "the build to stop", TimeSpan.FromMinutes(1));
        }
    }

    /// <summary>In the pseudo-locale the Build console says the stopped build's end in the person's language, while the
    /// agent's output of the build reads that line in English.</summary>
    private void ConsoleEndInEachReadersLanguage(MainWindow window, McpClient client, OwnProcess step)
    {
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            window.Perform(AppActions.Stop);
            step.Kill();
            Ui.PumpUntil(() => !window.IsBuilding, "the build to stop", TimeSpan.FromMinutes(1));
            string ended = LaunchWords.ProcessFinished(Words.Verbatim("\0")).Shown;
            string shown = ended[..ended.IndexOf('\0', StringComparison.Ordinal)];
            Assert.True(window.BottomPanel.Build.Document.Snapshot.ToString().Contains(shown, StringComparison.Ordinal),
                $"The Build console did not say the build's end in the person's language ({shown}): {window.BottomPanel.Build.Document.Snapshot}");
            string read = Unasked(window, client, McpTools.RunOutput, new() { ["of"] = "build" }).GetString()!;
            Assert.True(read.Contains("Process finished with ", StringComparison.Ordinal) && !read.Contains(shown, StringComparison.Ordinal),
                $"The agent read the Build console's own line otherwise than in English: {read}");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
    }

    /// <summary>On the person's window an agent is asked once, the first time, before it runs a configuration, sets a
    /// breakpoint, debugs, evaluates code in the paused program (setting a value there unasked after) or types into its
    /// input; saving and stopping are never asked about. In the terminal, run answers with what the program's tab shows,
    /// debug_start stops on Main's first line, run_input types into its tab, and output reads the tab, its end in English
    /// where the tab says it in the person's language, and what the program told its debugger.</summary>
    private void An_agent_is_asked_once_before_it_first_runs_sets_a_breakpoint_evaluates_or_types_into_a_program_in_the_terminal(MainWindow window, McpClient client)
    {
        Assert.Equal("Nothing to save", Unasked(window, client, McpTools.CodeSaveAll).GetString());
        JsonElement ran = Asked(window, client, McpTools.RunStart, new() { ["waitSeconds"] = 5 });
        string output = ran.GetProperty("output").GetString()!;
        Assert.True(ran.GetProperty("stillRunning").GetBoolean() && output.Contains("red at the third row's fifth column", StringComparison.Ordinal),
            $"The run in the terminal was answered without the program waiting for its key in its tab: {ran}");
        string stopped = Unasked(window, client, McpTools.RunStop).GetString()!;
        Assert.True(stopped.StartsWith("Stopped", StringComparison.Ordinal) && window.RunInTerminal is { Stopped: global::Passenger.App.Run.StopWay.Asked }
            && stopped.Contains(ExitCodes.Said(OperatingSystem.IsWindows() ? unchecked((int)0xC000013A) : 128 + 2), StringComparison.Ordinal),
            $"An agent's stop did not ask the program to end, or did not say how it ended: {stopped}");
        WaitFor(() => window.RunInTerminal is { IsRunning: false }, "the program in the terminal to end");

        Asked(window, client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 1 });
        Unasked(window, client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 24 });
        JsonElement stop = Asked(window, client, McpTools.DebugStart);
        Assert.True(stop.GetProperty("state").GetString() == "paused" && stop.GetProperty("location").GetString()!.StartsWith("Program.cs:1:", StringComparison.Ordinal),
            $"Debugged in the terminal, the program did not stop on Main's first line: {stop}");
        Assert.Equal("42", Asked(window, client, McpTools.DebugEvaluate, new() { ["expression"] = "6 * 7" }).GetProperty("value").GetString());
        Assert.Equal("0", Unasked(window, client, McpTools.DebugEvaluate, new() { ["expression"] = "args.Length" }).GetProperty("value").GetString());
        string set = Unasked(window, client, McpTools.DebugEvaluate, new() { ["expression"] = "line", ["value"] = "\"forty\"" }).GetProperty("value").GetString()!;
        Assert.Contains("forty", set, StringComparison.Ordinal);
        set = Unasked(window, client, McpTools.DebugEvaluate, new() { ["expression"] = "line", ["value"] = "\"again\"" }).GetProperty("value").GetString()!;
        Assert.Contains("again", set, StringComparison.Ordinal);
        DebuggersWordsInEachReadersLanguage(window, client);

        Await(Waiting.Apart(() => Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 1, ["remove"] = true })), "the breakpoint's removal");
        Await(Waiting.Apart(() => Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 24, ["remove"] = true })), "the other breakpoint's removal");
        Await(Waiting.Apart(() => Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 1 })), "the program let go");
        WaitFor(() => window.Debugger.Session?.Terminal?.Session.Screen.Lines.Any(l => l.Text() == "key?") == true, "the program to ask for a key in its tab");
        Asked(window, client, McpTools.RunInput, new() { ["text"] = "q", ["newline"] = false });
        // The program ends in the pseudo-locale: its tab says so in the person's language, an agent's output in English.
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            Unasked(window, client, McpTools.RunInput, new() { ["text"] = "hello" });
            WaitFor(() => !window.Debugger.IsDebugging && window.Debugger.Session?.Terminal?.Ended.IsCompleted == true, "the program's end");
            string shown = Await(Waiting.Apart(() => Call(client, McpTools.RunOutput, new() { ["of"] = "debug" })), "the program's output").GetString()!;
            // A key typed before ReadKey takes the terminal is echoed by the terminal's own line discipline, as anywhere.
            Assert.True((shown.Contains("key? key q", StringComparison.Ordinal) || shown.Contains("key? qkey q", StringComparison.Ordinal)) && shown.Contains("line hello", StringComparison.Ordinal)
                && shown.Contains("Process finished with exit code 3.", StringComparison.Ordinal) && shown.Contains("Debug: read hello", StringComparison.Ordinal),
                $"output read, of the program's tab and what it told its debugger:\n{shown}");
            global::Passenger.Terminal.TerminalScreen screen = window.Debugger.Session!.Terminal!.Session.Screen;
            string finished = LaunchWords.ProcessFinished(ExitCodes.Words(3)).Shown;
            Assert.True(screen.Scrollback.Concat(screen.Lines).Any(l => l.Text() == finished),
                $"The program's tab did not say its end in the person's language ({finished}):\n{string.Join('\n', screen.Lines.Select(l => l.Text()))}");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
    }

    /// <summary>In the pseudo-locale the window says the debugger's words of a breakpoint it would not bind and of an evaluation
    /// it refused in the person's language, while the agent reads both in English.</summary>
    private void DebuggersWordsInEachReadersLanguage(MainWindow window, McpClient client)
    {
        string program = Path.Combine(window.Folder!, "Program.cs");
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            Unasked(window, client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 29 });
            WaitFor(() => window.Debugger.Breakpoints.In(program).Any(b => b.Line == 28 && b.Status == BreakpointStatus.Invalid), "the breakpoint on the comment refused");
            JsonElement listed = Unasked(window, client, McpTools.DebugState, new() { ["of"] = "breakpoints" });
            string? message = listed.EnumerateArray().FirstOrDefault(b => b.TryGetProperty("line", out JsonElement at) && at.ValueKind == JsonValueKind.Number && at.GetInt32() == 29)
                is { ValueKind: JsonValueKind.Object } refused && refused.TryGetProperty("message", out JsonElement said) ? said.GetString() : null;
            Assert.True(message?.StartsWith("Its line has no code to stop at", StringComparison.Ordinal) == true,
                $"The agent read the debugger's words of a breakpoint it would not bind otherwise than in English: {listed}");
            string hover = string.Join("\n", window.Debugger.GutterWords(program, 28) ?? []);
            Assert.True(hover.Contains("Îţš ļîñé ĥåš ñö çöđé ţö šţöþ åţ", StringComparison.Ordinal),
                $"The window did not say the debugger's words of the breakpoint in the person's language: {hover}");

            string deep = string.Concat(Enumerable.Repeat("$\"{", 5_000)) + "0" + string.Concat(Enumerable.Repeat("}\"", 5_000));
            string evaluated = Unasked(window, client, McpTools.DebugEvaluate, new() { ["expression"] = deep }).GetProperty("value").GetString()!;
            Assert.True(evaluated == "error: The expression nests deeper than the debugger reads",
                $"The agent read the debugger's refusal of an evaluation otherwise than in English: {evaluated}");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
        Await(Waiting.Apart(() => Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 29, ["remove"] = true })), "the refused breakpoint's removal");
    }

    /// <summary>While an attached agent's ten thousand usages are found, each with its line read from its closed file, the
    /// window takes every key typed; the files the answer only counted are read through within, and from where one file's
    /// places run past the limit, to every place. Its ten thousand callers, past the limit too, are listed by file then line,
    /// from the first file's first call, or within a file from that file's.</summary>
    private void The_window_takes_keys_while_an_attached_agent_finds_ten_thousand_usages_each_with_its_line()
    {
        // Every call under a long comment, so a usage's line read from its file's start reads each file 2,500 times over.
        for (int file = 0; file < 4; file++)
        {
            System.Text.StringBuilder text = new($"static class Uses{file}\n{{\n    public static int All()\n    {{\n        int total = 0;\n");
            for (int call = 0; call < 2500; call++)
            {
                text.Append("        // ").Append('=', 100).Append('\n');
                text.Append("        total += Helper.Twice(").Append(call).Append(");\n");
            }
            Write($"Uses{file}.cs", text.Append("        return total;\n    }\n}\n").ToString());
        }
        Write("Notes.txt", string.Empty);
        MainWindow window = AgentsWindow(Folder);
        window.OpenFile(Path.Combine(window.Folder!, "Helper.cs"));
        window.OpenFile(Path.Combine(window.Folder!, "Notes.txt"));
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            // The language server has the folder loaded before the window is timed, which is the server's work, not the agent's.
            Await(Waiting.Apart(() => Call(client, McpTools.CodeProblems, new() { ["path"] = "Helper.cs" })), "the language server");

            Task<JsonElement> usages = Waiting.Apart(() => Call(client, McpTools.CodeUsages, new() { ["path"] = "Helper.cs", ["line"] = 3, ["column"] = 23 }));
            int typed = 0;
            // The call's own limit ends this if Passenger never answers.
            while (!usages.IsCompleted)
            {
                window.KeyTextInput("x");
                typed++;
                Ui.Hold(TimeSpan.FromMilliseconds(50), "a pause between keys, as a person types");
            }
            JsonElement answered = Ui.AwaitPumped(usages, "the usages");
            Ui.Settle();
            Assert.Equal(new string('x', typed), window.EditorArea.Active!.Text.Snapshot.ToString());

            List<(string Path, int Line, int Column, string Text)> found = [.. Used(answered)];
            foreach (string counted in answered.GetProperty("files").EnumerateArray().Where(f => f.TryGetProperty("count", out _)).Select(f => f.GetProperty("path").GetString()!))
            {
                for (int? from = null; ;)
                {
                    Dictionary<string, object?> asked = new() { ["path"] = "Helper.cs", ["line"] = 3, ["column"] = 23, ["within"] = counted };
                    if (from is int line)
                    {
                        asked["from"] = line;
                    }
                    JsonElement part = Await(Waiting.Apart(() => Call(client, McpTools.CodeUsages, asked)), $"the usages within {counted} from {from}");
                    found.AddRange(Used(part));
                    if (!part.TryGetProperty("more", out JsonElement more))
                    {
                        break;
                    }
                    int next = int.Parse(Regex.Match(more.GetString()!, @"from (\d+) with within").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                    Assert.True(next > (from ?? 0), $"usages within {counted} from {from} said to read on from {next}: {more}");
                    from = next;
                }
            }

            Assert.Equal(10_002, found.Distinct().Count());
            Assert.Equal(10_002, found.Count);
            Assert.All(found, place => Assert.Contains("Twice(", place.Text, StringComparison.Ordinal));
            Assert.Contains(found, place => place.Path == "Uses3.cs" && place.Line == 5005 && place.Text == "total += Helper.Twice(2499);");

            // Ten thousand calls run past the answer's limit: the callers listed are the first by file then line, however the server found them.
            string[] Calls(string file, int count) => [.. Enumerable.Range(0, count).Select(call => $"{file}:{7 + (2 * call)} total += Helper.Twice({call});")];
            foreach ((string? within, string[] first) in new (string?, string[])[] { (null, ["Program.cs:4 total += Helper.Twice(i);", .. Calls("Uses0.cs", 2)]), ("Uses3.cs", Calls("Uses3.cs", 3)) })
            {
                Dictionary<string, object?> asked = new() { ["direction"] = "callers", ["path"] = "Helper.cs", ["line"] = 3, ["column"] = 23 };
                if (within is not null)
                {
                    asked["within"] = within;
                }
                CallToolResult callers = Await(Waiting.Apart(() => Result(client, McpTools.CodeUsages, asked)), $"the callers within {within ?? "the folder"}");
                using JsonDocument json = JsonDocument.Parse(callers.Content.OfType<TextContentBlock>().First().Text);
                string[] listed = [.. json.RootElement.EnumerateArray().Select(c => $"{c.GetProperty("path").GetString()}:{c.GetProperty("line").GetInt32()} {c.GetProperty("text").GetString()}")];
                string more = string.Join(' ', callers.Content.OfType<TextContentBlock>().Skip(1).Select(t => t.Text));
                Assert.True(listed.Length > first.Length && listed[..first.Length].SequenceEqual(first) && more.Contains(" more callers left out: within", StringComparison.Ordinal),
                    $"hierarchy's callers within {within ?? "the folder"} listed [{string.Join(", ", listed.Take(5))}, …] of {listed.Length}, then said \"{more}\": "
                    + $"not [{string.Join(", ", first)}] first, the rest said left out, so an agent cannot tell where the list it was given stops");
            }
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }
}
