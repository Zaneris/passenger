using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>The recorder moves the IL of the program's own methods as the runtime compiles them, so that what their code reads is
/// handed to it (#3794), and lays each loop that reads twice: on each .NET installed the debugger stops, steps, shows and changes
/// code all the same, whichever copy of a loop runs. What came of the reads is held by <see cref="RecordedLinesTests"/>.</summary>
[Collection(DebugSession.Collection)]
public sealed partial class MovedCodeTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Debugging_goes_as_it_does_with_no_methods_code_moved()
    {
        string folder = TestFolders.Create("moved-code");
        string[] runtimes = RuntimePrograms.Installed;
        Assert.NotEmpty(runtimes);
        List<string> wrong = [];
        foreach (string runtime in runtimes)
        {
            string named = Path.GetFileName(runtime);
            Built app = Built.Of(Path.Combine(folder, named), runtime);
            foreach ((string what, Func<Built, Task> step) in new (string, Func<Built, Task>)[]
            {
                ("debugging", DebuggingAsync), ("breakpoints in either copy of a loop", EitherCopyAsync), ("Hot Reload", HotReloadAsync), ("what the person changes", ChangedByHandAsync),
                ("what an expression changes", ChangedByExpressionsAsync),
            })
            {
                try
                {
                    await step(app);
                    output.WriteLine($".NET {named}, {what}: held");
                }
                catch (Exception error) when (error is Xunit.Sdk.XunitException or DapException or TimeoutException)
                {
                    output.WriteLine($".NET {named}, {what}: {error.Message}");
                    wrong.Add($".NET {named}, {what}: {error.Message}");
                }
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n\n", wrong));
    }

    /// <summary>One script of breakpoints, steps, evaluations, a next statement set and exceptions, told alike with the
    /// methods' IL moved and without.</summary>
    private async Task DebuggingAsync(Built app)
    {
        string without = await ScriptAsync(app, RecorderLayout.ReadsNone);
        string with = await ScriptAsync(app, null);
        Assert.True(without == with, $"debugging reads otherwise with the methods' IL moved:\n{with}\nand without:\n{without}");
        output.WriteLine($"  {with.Count(c => c == '\n')} stops alike");
    }

    private static string Without(string told) => Shown().Replace(told, string.Empty);

    [System.Text.RegularExpressions.GeneratedRegex(@"[\w()]+ returned = (""[^""]*""|[^,\n]*)(, )?")]
    private static partial System.Text.RegularExpressions.Regex Shown();

    /// <summary>The script told of the program, what its code reads recorded as <paramref name="reads"/> says, null as the debugger does.</summary>
    private async Task<string> ScriptAsync(Built app, string? reads)
    {
        StringBuilder told = new();
        await using DebugSession session = await LaunchedAsync(app, "script", reads, hotReload: false);
        await session.RequestAsync(DapCommands.SetExceptionBreakpoints, new SetExceptionBreakpointsArguments([DapExceptionFilters.All]));
        await session.BreakpointsAsync([app.Line("stepped"), app.Line("awaited")], app.Source).ConfigurationDoneAsync();
        StoppedEvent stop = await ToldAsync("breakpoint");
        int thread = stop.ThreadId!.Value;
        foreach (string step in new[] { "over", "over", "in", "over", "out", "over", "over" })
        {
            await (step == "in" ? session.StepInAsync(thread) : step == "out" ? session.StepOutAsync(thread) : session.StepOverAsync(thread));
            await ToldAsync(step);
        }
        DapStackFrame top = await session.TopFrameAsync(thread);
        told.Append(CultureInfo.InvariantCulture, $"evaluated {(await session.EvaluateAsync(top.Id, "list.Count + got")).Result}\n");
        await GoesOnAtAsync(session, thread, app.Source, app.Line("next"));
        told.Append(CultureInfo.InvariantCulture, $"goes on at {(await session.TopFrameAsync(thread)).Line}\n");
        await session.StepOverAsync(thread);
        await ToldAsync("over");
        for (int stops = 0; stops < 12; stops++)
        {
            await session.ContinueAsync();
            (StoppedEvent? next, _) = await session.WaitForStopOrEnd();
            if (next is null)
            {
                return told.Append("ended").ToString();
            }
            await SayAsync("continued", next);
            if (next.Reason == StopReasons.Breakpoint)
            {
                await session.StepOverAsync(next.ThreadId!.Value);
                await ToldAsync("over");
                await session.StepOverAsync(next.ThreadId!.Value);
                await ToldAsync("over");
            }
        }
        return told.ToString();

        async Task<StoppedEvent> ToldAsync(string how)
        {
            StoppedEvent stopped = await session.WaitForStoppedEvent();
            await SayAsync(how, stopped);
            return stopped;
        }

        async Task SayAsync(string how, StoppedEvent stopped)
        {
            DapStackFrame at = await session.TopFrameAsync(stopped.ThreadId!.Value);
            List<DapVariable> locals = at.Source is null ? [] : await session.LocalsAsync(stopped);
            told.Append(CultureInfo.InvariantCulture, $"{how}: {stopped.Reason} {at.Name} {at.Line}:{at.Column} {string.Join(", ", locals.Select(l => $"{l.Name} = {l.Value}"))}\n");
        }
    }

    /// <summary>Loops laid twice, their plain copies running, round a handler and within one too: a breakpoint set while a call waits in
    /// one it made from such a loop stops that call as it comes back, once in the same turn, then once each turn, by its condition, hit
    /// count or message too, and again once removed and set; and steps from there, an await and Smart Step Into among them, go to
    /// the same lines with the same locals as with no IL moved.</summary>
    private async Task EitherCopyAsync(Built app)
    {
        List<string> wrong = [];
        foreach (string loop in new[] { "Looped", "Generic", "Tried", "Closing", "Within", "Awaiting" })
        {
            int[] turns = await TurnsAsync(app, loop, RecorderLayout.ReadsPlain, line => new DapSourceBreakpoint(line));
            if (!turns.SequenceEqual([0, 1, 2, 3]))
            {
                wrong.Add($"{loop}: a breakpoint stopped at turns {string.Join(", ", turns)}, where each of 0 to 3 comes to its line");
            }
        }
        int[] odd = await TurnsAsync(app, "Looped", RecorderLayout.ReadsPlain, line => new DapSourceBreakpoint(line, Condition: "i % 2 == 1"));
        int[] third = await TurnsAsync(app, "Looped", RecorderLayout.ReadsPlain, line => new DapSourceBreakpoint(line, HitCondition: "3"));
        int[] logged = await TurnsAsync(app, "Looped", RecorderLayout.ReadsPlain, line => new DapSourceBreakpoint(line, LogMessage: "turn {i}"));
        int[] again = await TurnsAsync(app, "Looped", RecorderLayout.ReadsPlain, line => new DapSourceBreakpoint(line), twice: true);
        int[] back = await TurnsAsync(app, "Looped", RecorderLayout.ReadsPlain, line => new DapSourceBreakpoint(line), backFirst: true);
        if (back is not [0, 0, 1, 2, 3])
        {
            wrong.Add($"moved back a line at its first stop, a loop's plain copy stopped at turns {string.Join(", ", back)}, where it comes to the breakpoint's line again in the turn it was in");
        }
        if (!(odd is [1, 3] && third is [2] && logged is [0, 1, 2, 3] && again is [0, 1, 2, 3]))
        {
            wrong.Add($"stopped at turns {string.Join(", ", odd)} for odd turns, at {string.Join(", ", third)} for the third hit, logged {string.Join(", ", logged)}, and set again stopped at {string.Join(", ", again)}");
        }
        foreach (string loop in new[] { "Looped", "Awaiting" })
        {
            // The runtime finds a call to say what it returned by the IL it has now, so in moved code by chance alone.
            string[] with = [.. (await StepsAsync(app, loop, RecorderLayout.ReadsPlain, 13)).Select(Without)], without = [.. (await StepsAsync(app, loop, RecorderLayout.ReadsNone, 13)).Select(Without)];
            if (!with.SequenceEqual(without))
            {
                wrong.Add($"steps from {loop}'s plain copy go otherwise:\n{string.Join("\n", with)}\nand with no IL moved:\n{string.Join("\n", without)}");
            }
            string[] first = [.. (await StepsAsync(app, loop, RecorderLayout.ReadsPlain, 0)).Select(Without)], firstWithout = [.. (await StepsAsync(app, loop, RecorderLayout.ReadsNone, 0)).Select(Without)];
            if (!first.SequenceEqual(firstWithout))
            {
                wrong.Add($"Smart Step Into in {loop}'s plain copy goes otherwise:\n{string.Join("\n", first)}\nand with no IL moved:\n{string.Join("\n", firstWithout)}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The turns of a loop's four a breakpoint stops at or logs, set at its line past the call that waits meanwhile.</summary>
    private async Task<int[]> TurnsAsync(Built app, string loop, string reads, Func<int, DapSourceBreakpoint> breakpoint, bool twice = false, bool backFirst = false)
    {
        string gate = Path.Combine(app.Folder, "gate");
        File.Delete(gate);
        await using DebugSession session = await LaunchedAsync(app, "loop " + loop, reads, hotReload: false);
        await session.ConfigurationDoneAsync();
        await session.WaitForEvent<OutputEvent>(e => e.Output.Contains("waits", StringComparison.Ordinal));
        List<DapSourceBreakpoint> set = [breakpoint(app.Line("of " + loop))];
        await session.BreakpointsAsync(app.Source, set);
        if (twice)
        {
            await session.BreakpointsAsync(app.Source, []);
            await session.BreakpointsAsync(app.Source, set);
        }
        await File.WriteAllTextAsync(gate, string.Empty, TestContext.Current.CancellationToken);
        List<int> turns = [];
        while (set[0].LogMessage is not null && turns.Count < 4)
        {
            OutputEvent logged = await session.WaitForEvent<OutputEvent>(e => TurnLogged().IsMatch(e.Output));
            turns.Add(int.Parse(TurnLogged().Match(logged.Output).Groups[1].Value, CultureInfo.InvariantCulture));
        }
        while (true)
        {
            (StoppedEvent? stop, _) = await session.WaitForStopOrEnd();
            if (stop is null)
            {
                Assert.True(session.ExitCode == 0, $"{loop}'s program did not run to its end but ended with exit code {session.ExitCode}, a breakpoint having stopped at turns {string.Join(", ", turns)}");
                return [.. turns];
            }
            turns.Add(int.Parse((await session.LocalsAsync(stop)).Single(l => l.Name == "i").Value, CultureInfo.InvariantCulture));
            if (backFirst && turns.Count == 1)
            {
                await GoesOnAtAsync(session, stop.ThreadId!.Value, app.Source, stop.Line!.Value - 1);
            }
            await session.ContinueAsync();
        }
    }

    /// <summary>Set Next Statement, to the start of a line.</summary>
    private static async Task GoesOnAtAsync(DebugSession session, int thread, string source, int line)
    {
        GotoTargetsResponse targets = await session.RequestAsync<GotoTargetsResponse>(DapCommands.GotoTargets, new GotoTargetsArguments(new DapSource { Path = source }, line, null));
        await session.RequestAsync(DapCommands.Goto, new GotoArguments(thread, Assert.Single(targets.Targets).Id));
        await session.WaitForStoppedEvent();
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"turn (\d+)")]
    private static partial System.Text.RegularExpressions.Regex TurnLogged();

    /// <summary>Out of the call that waits to its loop, over <paramref name="lines"/> lines, then into the second call of the next
    /// line with calls of its own.</summary>
    private async Task<string[]> StepsAsync(Built app, string loop, string reads, int lines)
    {
        StringBuilder told = new();
        await File.WriteAllTextAsync(Path.Combine(app.Folder, "gate"), string.Empty, TestContext.Current.CancellationToken);
        await using DebugSession session = await LaunchedAsync(app, "loop " + loop, reads, hotReload: false);
        await session.BreakpointsAsync([app.Line("goes on")], app.Source).ConfigurationDoneAsync();
        StoppedEvent stop = await session.WaitForStoppedEvent();
        await session.BreakpointsAsync([], app.Source);
        await session.StepOutAsync(stop.ThreadId!.Value);
        for (int step = 0; step < lines; step++)
        {
            stop = await SayAsync();
            await session.StepOverAsync(stop.ThreadId!.Value);
        }
        stop = await SayAsync();
        while (stop.Line != app.Line("of " + loop))
        {
            await session.StepOverAsync(stop.ThreadId!.Value);
            stop = await SayAsync();
        }
        StepInTargetsResponse targets = await session.RequestAsync<StepInTargetsResponse>(DapCommands.StepInTargets, new StepInTargetsArguments((await session.TopFrameAsync(stop.ThreadId!.Value)).Id));
        await session.RequestAsync(DapCommands.StepIn, new StepInArguments(stop.ThreadId!.Value, TargetId: targets.Targets[^1].Id));
        await SayAsync();
        return told.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);

        async Task<StoppedEvent> SayAsync()
        {
            StoppedEvent stopped = await session.WaitForStoppedEvent();
            DapStackFrame at = await session.TopFrameAsync(stopped.ThreadId!.Value);
            told.Append(CultureInfo.InvariantCulture, $"{at.Name} {at.Line}: {string.Join(", ", (await session.LocalsAsync(stopped)).Select(l => $"{l.Name} = {l.Value}"))}\n");
            return stopped;
        }
    }

    /// <summary>A method changed while the program is stopped runs its new code, stopped in at its new lines, and a call of it says its
    /// lines aren't known, where one of a method left as it was says them.</summary>
    private async Task HotReloadAsync(Built app)
    {
        await using DebugSession session = await LaunchedAsync(app, "reload", null, hotReload: true);
        await session.BreakpointsAsync([app.Line("between")], app.Source).ConfigurationDoneAsync();
        StoppedEvent stop = await session.WaitForStoppedEvent();
        (DapModuleUpdate update, int line) = app.Changed();
        ApplyChangesResponse applied = await session.RequestAsync<ApplyChangesResponse>(DapCommands.ApplyChanges, new ApplyChangesArguments([update]));
        Assert.True(applied.Modules is [{ Applied: true }], $"the update was refused: {string.Join(", ", applied.Modules.Select(m => m.Message?.Format))}");
        await session.BreakpointsAsync([line], app.Source);
        await session.ContinueAsync();
        stop = await session.WaitForStoppedEvent();
        List<DapVariable> locals = await session.LocalsAsync(stop);
        Assert.True(stop.Line == line && locals.Any(l => l is { Name: "count", Value: "3" }) && locals.Any(l => l is { Name: "more", Value: "103" }),
            $"stopped at line {stop.Line} in the new code with {string.Join(", ", locals.Select(l => $"{l.Name} = {l.Value}"))}, where line {line} has count 3 and more 103");
        await session.StepOverAsync(stop.ThreadId!.Value).WaitForStoppedEvent();
        TimelineResponse timeline = await session.RequestAsync<TimelineResponse>(DapCommands.Timeline, new TimelineArguments());
        foreach ((string method, bool told) in new[] { ("Kept", true), ("Edited", false) })
        {
            DapMoment call = timeline.Moments.Last(moment => moment.Kind == DapMomentKinds.Call && moment.Said.Format.StartsWith(method, StringComparison.Ordinal));
            LinesResponse lines = await session.RequestAsync<LinesResponse>(DapCommands.Lines, new LinesArguments(call.Index));
            Assert.True(told == lines.At.Count > 0, $"{call.Said.Format} says {lines.At.Count} lines, where a method left as it was says its own and a changed one none");
        }
        await session.BreakpointsAsync([], app.Source);
        await session.ContinueAsync();
        (string said, int? code) = await session.WaitForEnd();
        Assert.True(code == 0 && said.Contains("edited 103", StringComparison.Ordinal), $"the program ended with {code}, saying {said}");
    }

    /// <summary>A local set by the person, then the next statement moved past a line: each line told of the call shows the local as it was
    /// there or says it isn't known, never the value the change left behind, and no line the move passed by is told.</summary>
    private async Task ChangedByHandAsync(Built app)
    {
        await using DebugSession session = await LaunchedAsync(app, "script", null, hotReload: false);
        int first = app.Line("stepped");
        await session.BreakpointsAsync([first], app.Source).ConfigurationDoneAsync();
        int thread = (await session.WaitForStoppedEvent()).ThreadId!.Value;
        await session.StepOverAsync(thread).WaitForStoppedEvent();
        await session.StepOverAsync(thread).WaitForStoppedEvent();
        Assert.Equal("100", (await session.EvaluateAsync((await session.TopFrameAsync(thread)).Id, "got = 100")).Result);
        await session.StepOverAsync(thread).WaitForStoppedEvent();
        await GoesOnAtAsync(session, thread, app.Source, first + 5);
        await session.StepOverAsync(thread).WaitForStoppedEvent();
        TimelineResponse timeline = await session.RequestAsync<TimelineResponse>(DapCommands.Timeline, new TimelineArguments(thread));
        DapMoment call = timeline.Moments.Single(moment => moment.Kind == DapMomentKinds.Call && moment.Said.Format.StartsWith("Stepped", StringComparison.Ordinal));
        LinesResponse lines = await session.RequestAsync<LinesResponse>(DapCommands.Lines, new LinesArguments(call.Index));
        // Line by line from the first: got before each, a call given 100 past the change, and nothing of the line moved past.
        Dictionary<int, string> was = new() { [first] = "0", [first + 1] = "0", [first + 2] = "20", [first + 5] = "100", [first + 6] = "100" };
        List<int> ran = [];
        foreach ((int line, int place) in lines.At.Index())
        {
            int at = lines.Places[place].Line;
            SnapshotEvent shown = await session.RequestAsync<SnapshotEvent>(DapCommands.Moment, new MomentArguments(call.Index, line));
            DapVariable? got = shown.Values.SelectMany(each => each.Value).FirstOrDefault(row => row.Name == "got");
            ran.Add(at);
            Assert.True(at != first + 4 && (got is null or { ValueWords: not null } || was.GetValueOrDefault(at) is not { } before || got.Value == before),
                $"line {at} is told with got {got?.Value}, where the person set it to 100 before line {first + 2} and went from line {first + 3} on to line {first + 5}");
        }
        Assert.True(ran.Contains(first) && ran.Contains(first + 1) && ran.Contains(first + 2), $"lines {string.Join(", ", ran)} are told, where those before the change were recorded");
    }

    /// <summary>A local changed as the program stands in a call by what is evaluated there: by a breakpoint's own condition, after the person
    /// set one or not, by a struct's own method and by one given a ref with no word for it. Each line is told with the locals as they were
    /// there, or says that they aren't known, and those before the change are told.</summary>
    private async Task ChangedByExpressionsAsync(Built app)
    {
        if (app.Major < RuntimePrograms.Installed.Max(runtime => Version.Parse(Path.GetFileName(runtime)).Major))
        {
            // The debugger's own part, the same on each.
            return;
        }
        List<string> wrong = [];
        foreach ((string how, string? stopped, string? passing, string n, string own) in new[]
        {
            ("nothing", null, null, "2", "2"),
            ("a condition's assignment after the person's", "n = 40", "(n = 500) < 0", "500", "2"),
            ("a condition's struct's method", null, "pair.Grow(100) < 0", "2", "102"),
            ("a condition's struct's method after the person's", "n = 40", "pair.Grow(100) < 0", "41", "102"),
            ("a watch's struct's method", "pair.Grow(100)", null, "2", "102"),
            ("a condition's extension given a ref", null, "n.Bump() < 0", "102", "2"),
        })
        {
            await using DebugSession session = await LaunchedAsync(app, "written", null, hotReload: false);
            int began = app.Line("written"), passed = app.Line("passed");
            await session.BreakpointsAsync(app.Source, [new DapSourceBreakpoint(began), new DapSourceBreakpoint(app.Line("read")), .. passing is null ? Array.Empty<DapSourceBreakpoint>() : [new DapSourceBreakpoint(passed, Condition: passing)]]);
            await session.ConfigurationDoneAsync();
            int thread = (await session.WaitForStoppedEvent()).ThreadId!.Value;
            await session.StepOverAsync(thread).WaitForStoppedEvent();
            await session.StepOverAsync(thread).WaitForStoppedEvent();
            if (stopped is not null)
            {
                await session.EvaluateAsync((await session.TopFrameAsync(thread)).Id, stopped);
            }
            await session.ContinueAsync();
            StoppedEvent read = await session.WaitForStoppedEvent();
            Assert.True(read.Line == app.Line("read"), $"{how}: stopped at line {read.Line} for {read.Reason} ({read.Text ?? read.Description}), not once Written had returned");
            // The call has returned, so nothing of its frame's tells against what is told of it.
            Assert.Equal((int.Parse(n, CultureInfo.InvariantCulture) + int.Parse(own, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture),
                (await session.LocalsAsync(read)).Single(local => local.Name == "got").Value);
            TimelineResponse timeline = await session.RequestAsync<TimelineResponse>(DapCommands.Timeline, new TimelineArguments(thread));
            DapMoment call = timeline.Moments.Single(moment => moment.Kind == DapMomentKinds.Call && moment.Said.Format.StartsWith("Written", StringComparison.Ordinal));
            LinesResponse lines = await session.RequestAsync<LinesResponse>(DapCommands.Lines, new LinesArguments(call.Index));
            List<string> told = [];
            foreach ((int line, int place) in lines.At.Index())
            {
                int at = lines.Places[place].Line;
                SnapshotEvent shown = await session.RequestAsync<SnapshotEvent>(DapCommands.Moment, new MomentArguments(call.Index, line));
                List<DapVariable> rows = [.. shown.Values.SelectMany(each => each.Value)];
                string? Known(string name) => rows.FirstOrDefault(row => row.Name == name) is { ValueWords: null } row ? row.Value : null;
                told.Add($"{at - began}: n {Known("n")}, own {Known("Own")}");
                if (at > passed && (Known("n") is { } is_ && is_ != n || Known("Own") is { } its && its != own))
                {
                    wrong.Add($"{how}: line {at - began} is told with n {Known("n")} and pair's {Known("Own")}, where they were {n} and {own}");
                }
            }
            output.WriteLine($"  {how}: {string.Join("; ", told)}");
            if (!lines.At.Any(place => lines.Places[place].Line == began + 1) || how == "nothing" && !told.Exists(line => line.EndsWith($"n {n}, own {own}", StringComparison.Ordinal)))
            {
                wrong.Add($"{how}: too little is told: {string.Join("; ", told)}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The program debugged with its calls recorded, and what its code reads as <paramref name="reads"/> says.</summary>
    private async Task<DebugSession> LaunchedAsync(Built app, string what, string? reads, bool hotReload)
    {
        // What is compared is what the debugger shows, however long a loaded machine takes to evaluate it.
        DebugSession session = DebugSession.ForLaunch(output, environment: new Dictionary<string, string>
        {
            [AdapterEnvironment.EvaluationTimeoutVariable] = TimeSpan.FromMinutes(10).TotalMilliseconds.ToString(CultureInfo.InvariantCulture),
        });
        await session.InitializeAsync();
        await session.RequestAsync(DapCommands.Launch, new LaunchArguments
        {
            Program = app.Program,
            Args = [what],
            Cwd = app.Folder,
            Env = Debuggees.Recorded(app.Program, reads is null ? null : new Dictionary<string, string> { [RecorderLayout.ReadsVariable] = reads }),
            Console = ConsoleKinds.InternalConsole,
            JustMyCode = true,
            HotReload = hotReload,
        });
        await session.WaitForInitializedEvent();
        await session.RequestAsync(DapCommands.Record, new RecordArguments(true, Passenger.App.Settings.AppSettings.DefaultRecordedCallsASecond));
        return session;
    }

    /// <summary>The program, compiled for one runtime against its own assemblies, as a Debug build is.</summary>
    private sealed class Built
    {
        private readonly CSharpCompilation compilation;
        private readonly byte[] image, symbols;
        private readonly MetadataReader metadata, lines;

        public required string Folder { get; init; }
        public required int Major { get; init; }
        public string Program => Path.Combine(Folder, "Reads.dll");
        public string Source => Path.Combine(Folder, "Reads.cs");

        private Built(CSharpCompilation compilation, byte[] image, byte[] symbols)
        {
            (this.compilation, this.image, this.symbols) = (compilation, image, symbols);
            metadata = new PEReader([.. image]).GetMetadataReader();
            lines = MetadataReaderProvider.FromPortablePdbImage([.. symbols]).GetMetadataReader();
        }

        public static Built Of(string folder, string runtime)
        {
            Directory.CreateDirectory(folder);
            string source = PathNames.Canonical(TestFolders.Write(folder, "Reads.cs", MovedCodeProgram.Text));
            (CSharpCompilation compilation, byte[] image, byte[] symbols) = RuntimePrograms.Make(runtime, "Reads", source);
            return new Built(compilation, image, symbols) { Folder = PathNames.Canonical(folder), Major = Version.Parse(Path.GetFileName(runtime)).Major };
        }

        /// <summary>The line, from one, a comment names.</summary>
        public int Line(string name) => LineIn(MovedCodeProgram.Text, name);

        private static int LineIn(string text, string name) => text.Split('\n').Index().Single(l => l.Item.TrimEnd().EndsWith($"// {name}", StringComparison.Ordinal)).Index + 1;

        /// <summary>The update that changes Edited, and the line of its new code to stop at.</summary>
        public (DapModuleUpdate Update, int Line) Changed()
        {
            string text = MovedCodeProgram.Text.Replace(MovedCodeProgram.Was, MovedCodeProgram.Now, StringComparison.Ordinal);
            Assert.NotEqual(MovedCodeProgram.Text, text);
            CSharpCompilation after = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees[0], RuntimePrograms.Parsed(text, Source));
            EmitBaseline baseline = EmitBaseline.CreateInitialBaseline(compilation, ModuleMetadata.CreateFromImage(image), Slots,
                method => metadata.GetMethodDefinition(method) is { RelativeVirtualAddress: > 0 and int at } ? new PEReader([.. image]).GetMethodBody(at).LocalSignature : default, hasPortableDebugInformation: true);
            using MemoryStream changed = new(), il = new(), pdb = new();
            EmitDifferenceResult made = after.EmitDifference(baseline, [new SemanticEdit(SemanticEditKind.Update, Edited(compilation), Edited(after))], _ => false, changed, il, pdb);
            Assert.True(made.Success, string.Join("\n", made.Diagnostics));
            int line = LineIn(text, "changed");
            return (new DapModuleUpdate(metadata.GetGuid(metadata.GetModuleDefinition().Mvid), "Reads.dll", changed.ToArray(), il.ToArray(), pdb.ToArray(),
                [.. made.UpdatedMethods.Select(m => MetadataTokens.GetToken(m))], [.. made.ChangedTypes.Select(t => MetadataTokens.GetToken(t))], [], [], []), line);
        }

        private static IMethodSymbol Edited(CSharpCompilation of)
        {
            MethodDeclarationSyntax declared = of.SyntaxTrees[0].GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.Text == "Edited");
            return of.GetSemanticModel(of.SyntaxTrees[0]).GetDeclaredSymbol(declared)!;
        }

        private EditAndContinueMethodDebugInformation Slots(MethodDefinitionHandle method)
        {
            Guid slots = new("755F52A8-91C5-45BE-B4B8-209571E552BD"), lambdas = new("A643004C-0240-496F-A783-30D64F4979DE"), states = new("8B78CD68-2EDE-420B-980B-E15884B8AAA3");
            return EditAndContinueMethodDebugInformation.Create(Blob(slots), Blob(lambdas), Blob(states));

            System.Collections.Immutable.ImmutableArray<byte> Blob(Guid kind) => lines.GetCustomDebugInformation(method).Select(lines.GetCustomDebugInformation)
                .Where(i => lines.GetGuid(i.Kind) == kind).Select(i => lines.GetBlobContent(i.Value)).FirstOrDefault([]);
        }
    }
}

/// <summary>The program: a script to step through, loops that wait with a call open, and a method an update changes.</summary>
internal static class MovedCodeProgram
{
    public const string Was = "        return count;\n    }\n}\n";
    public const string Now = "        int more = 100 + count;\n        Console.WriteLine(\"edited \" + (100 + count)); // changed\n        return more + list[1];\n    }\n}\n";

    public const string Text = """
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Reads;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        List<int> list = new() { 10, 20, 30 };
        switch (args[0])
        {
            case "script":
                Cases.Stepped(list);
                await Cases.Awaited(list, 2);
                Cases.Catches(null, "x");
                return 0;
            case "written":
                int got = Writes.Written(1);
                Console.WriteLine(got); // read
                return 0;
            case "reload":
                Edits.Edited(list);
                Edits.Kept(list);
                Console.WriteLine("first"); // between
                Edits.Edited(list);
                Edits.Edited(list);
                return 0;
            case "loop Looped":
                return Loops.Looped(list);
            case "loop Generic":
                return Loops.Generic(new List<string> { "one", "two" }, list);
            case "loop Tried":
                return Loops.Tried(list);
            case "loop Closing":
                return Loops.Closing();
            case "loop Within":
                return Loops.Within();
            case "loop Awaiting":
                return await Loops.Awaiting(list);
        }
        return 1;
    }
}

public sealed class Holder
{
    public int Number;
    public static int Shared = 5;
}

public static class Cases
{
    private static int Own(int value)
    {
        int twice = value * 2;
        return twice;
    }

    public static async Task<int> Awaited(List<int> list, int n)
    {
        int count = list.Count; // awaited
        await Task.Yield();
        int got = list[n];
        await Task.Delay(1);
        int sum = got + list.Count;
        return sum;
    }

    public static void Stepped(List<int> list)
    {
        int count = list.Count; // stepped
        int got = list[1];
        int own = Own(got) + list.Count;
        string text = own.ToString(CultureInfo.InvariantCulture) + list.Count.ToString(CultureInfo.InvariantCulture);
        got = 7; // next
        int last = got + list[0];
        Console.WriteLine(text + last);
    }

    public static void Catches(Holder? none, string text)
    {
        try { NullRead(none); } catch (NullReferenceException) { }
        try { Parses(text); } catch (FormatException) { }
        try { Throws(3); } catch (InvalidOperationException) { }
    }

    private static int NullRead(Holder? holder)
    {
        int before = Holder.Shared;
        int number = holder!.Number;
        int after = Holder.Shared;
        return number + before + after;
    }

    private static int Parses(string text)
    {
        int before = Holder.Shared;
        int number = int.Parse(text, CultureInfo.InvariantCulture) + Holder.Shared;
        int after = Holder.Shared;
        return number + before + after;
    }

    private static int Throws(int value)
    {
        int before = Holder.Shared;
        if (before > value)
        {
            throw new InvalidOperationException(before.ToString(CultureInfo.InvariantCulture));
        }
        return before;
    }
}

public struct Pair
{
    public int Own;
    public Pair(int own) { Own = own; }
    public int Grow(int by) { Own += by; return Own; }
}

public static class Writes
{
    public static int Bump(this ref int number)
    {
        number += 100;
        return number;
    }

    private static int Next(int value)
    {
        return value + 1;
    }

    public static int Written(int given)
    {
        int n = given; // written
        Pair pair = new Pair(2);
        n = Next(n);
        int once = n + pair.Own;
        int last = once + 1; // passed
        int then = last + once;
        int more = then + last;
        Console.WriteLine(more);
        return n + pair.Own;
    }
}

public static class Loops
{
    public static int Looped(List<int> list)
    {
        int sum = 0;
        for (int i = 0; i < 4; i++)
        {
            sum += list[i % 3];
            Wait();
            sum += Half(list[0]) + Twice(list[1]); // of Looped
        }
        return sum & 0;
    }

    public static int Generic<T>(List<T> items, List<int> list)
    {
        int sum = 0;
        for (int i = 0; i < 4; i++)
        {
            T one = items[i % 2];
            Wait();
            sum += one!.ToString()!.Length + list[1]; // of Generic
        }
        return sum & 0;
    }

    public static int Tried(List<int> list)
    {
        int sum = 0;
        for (int i = 0; i < 4; i++)
        {
            try
            {
                Wait();
                if (list[i % 3] == 20) { throw new InvalidOperationException(); }
            }
            catch (InvalidOperationException) { sum++; }
            finally
            {
                sum += list[1]; // of Tried
            }
        }
        return sum & 0;
    }

    // With no local whose value is evaluated: running the program for it would swallow a second hit at the same place.
    public static int Closing()
    {
        int sum = 0;
        for (int i = 0; i < 4; i++)
        {
            try { Wait(); sum += Holder.Shared; }
            finally
            {
                sum += Holder.Shared; // of Closing
            }
        }
        return sum & 0;
    }

    public static int Within()
    {
        int sum = 0;
        try { sum += Holder.Shared; }
        finally
        {
            for (int i = 0; i < 4; i++)
            {
                Wait();
                sum += Holder.Shared; // of Within
            }
        }
        return sum & 0;
    }

    public static async Task<int> Awaiting(List<int> list)
    {
        int sum = 0;
        for (int i = 0; i < 4; i++)
        {
            sum += list[i % 3];
            Wait();
            sum += Half(list[0]) + Twice(list[1]); // of Awaiting
            await Task.Yield();
        }
        return sum & 0;
    }

    private static int Half(int value)
    {
        return value / 2;
    }

    private static int Twice(int value)
    {
        return value * 2;
    }

    private static bool said;

    private static void Wait()
    {
        if (!said)
        {
            said = true;
            Console.WriteLine("waits");
        }
        while (!System.IO.File.Exists("gate")) { Thread.Sleep(10); }
        Thread.Sleep(0); // goes on
    }
}

public static class Edits
{
    public static int Kept(List<int> list)
    {
        int count = list.Count;
        return count;
    }

    public static int Edited(List<int> list)
    {
        int count = list.Count;
        return count;
    }
}

""";
}
