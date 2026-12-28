using System.Buffers.Binary;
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

/// <summary>The proof #3794 waits on: the recorder moves the IL of the program's own methods as the runtime compiles them,
/// so that what their code reads is handed to it, which PASSENGER_READS_PROOF alone turns on. On each .NET installed: what
/// came is what the program read, the debugger stops, steps and shows what it does without it, Hot Reload included, and
/// what it costs is written to the test's output. The same where each loop that reads is laid twice, whichever copy runs.</summary>
[Collection(DebugSession.Collection)]
public sealed partial class ReadsProofTests(ITestOutputHelper output)
{
    /// <summary>The recorder's variable, which names the file it writes and how a read is made (reads.rs).</summary>
    [IdentifierHome]
    private const string Variable = "PASSENGER_READS_PROOF";

    [Fact]
    public async Task What_a_methods_code_reads_is_recorded_and_nothing_else_changes()
    {
        string folder = TestFolders.Create("reads-proof");
        string[] runtimes = [.. Directory.EnumerateDirectories(Path.Combine(MachineNeeds.Installation, "shared", "Microsoft.NETCore.App"))
            .Where(path => Version.TryParse(Path.GetFileName(path), out Version? version) && version.Major is >= 9 and <= 11)
            .GroupBy(path => Version.Parse(Path.GetFileName(path)).Major).Select(of => of.MaxBy(path => Version.Parse(Path.GetFileName(path)))!)];
        Assert.NotEmpty(runtimes);
        List<string> wrong = [];
        foreach (string runtime in runtimes)
        {
            string named = Path.GetFileName(runtime);
            Built app = Built.Of(Path.Combine(folder, named), runtime);
            foreach ((string what, Func<Built, Task> step) in new (string, Func<Built, Task>)[]
            {
                ("values", app => ValuesAsync(app, string.Empty)), ("values with loops laid twice", app => ValuesAsync(app, ";loops")), ("debugging", DebuggingAsync),
                ("breakpoints in either copy of a loop", EitherCopyAsync), ("Hot Reload", HotReloadAsync), ("costs", CostsAsync),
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

    /// <summary>Every read of the program's cases is the value the program says it read, in its order, on its threads as
    /// collections move what is read; and an exception's place in each open call is the line it was thrown from.</summary>
    private async Task ValuesAsync(Built app, string how)
    {
        (string said, Came came) = await RunAsync(app, "cases", how);
        string[] lines = said.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.True(lines.LastOrDefault() == "done", $"the program did not run to its end:\n{said}");
        int held = 0;
        List<string> wrong = [];
        foreach (string[] truth in lines.Where(line => line.StartsWith("truth\t", StringComparison.Ordinal)).Select(line => line.Split('\t')))
        {
            Read[] of = [.. came.Reads.Where(r => app.MethodOf(r.Token) == truth[1])];
            string[] read = [.. of.Select((each, i) => i + 2 < truth.Length && truth[i + 2] != "?" ? each.As(truth[i + 2]) : "?")];
            if (read.SequenceEqual(truth[2..]))
            {
                held += read.Length;
                continue;
            }
            wrong.Add($"{truth[1]} read {string.Join(" ", truth[2..])}, and {string.Join(" ", read.Zip(of, (value, at) => $"{value} (IL {at.Offset})"))} came");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        long[] sums = [.. came.Reads.Where(r => app.MethodOf(r.Token) == "Summed" && r.Kind == "Whole").GroupBy(r => r.Thread).Select(t => t.Sum(r => (long)r.Words[0]))];
        string expected = lines.Single(line => line.StartsWith("sum\t", StringComparison.Ordinal)).Split('\t')[1];
        Assert.True(sums.Length == 4 && sums.All(sum => sum.ToString(CultureInfo.InvariantCulture) == expected), $"four threads each read values summing to {expected}, and what came sums to {string.Join(", ", sums)}");
        Read[] named = [.. came.Reads.Where(r => app.MethodOf(r.Token) == "Named" && r.Kind == "Reference")];
        Assert.True(named.Length == 5_000 && named.Index().All(n => n.Item.As("s:") == $"s:name {n.Index % 1000}"),
            $"{named.Length} strings read as collections moved them came, the first wrong {named.Index().FirstOrDefault(n => n.Item.As("s:") != $"s:name {n.Index % 1000}").Item?.As("s:")}");
        foreach (string[] thrown in lines.Where(line => line.StartsWith("thrown\t", StringComparison.Ordinal)).Select(line => line.Split('\t')))
        {
            int line = int.Parse(thrown[2], CultureInfo.InvariantCulture);
            int[] places = [.. came.Thrown.Where(t => app.MethodOf(t.Token) == thrown[1]).Select(t => app.LineOf(t.Token, t.Offset))];
            Assert.True(places.Length > 0 && places.All(place => place == line), $"{thrown[1]}'s exception came from line {line}, and is said to be at {string.Join(", ", places)}");
        }
        output.WriteLine($"  {held + named.Length} values held, {came.Reads.Count} reads came of {came.Places}");
    }

    /// <summary>One script of breakpoints, steps, evaluations, a next statement set and exceptions, told alike with the
    /// methods' IL moved and without.</summary>
    private async Task DebuggingAsync(Built app)
    {
        string without = await ScriptAsync(app, null);
        string with = await ScriptAsync(app, string.Empty);
        if (app.Major >= 11)
        {
            // .NET 11 finds a call's returned value by its place in the moved IL: what it still finds may only be right.
            string[][] each = [.. new[] { without, with }.Select(told => told.Split('\n'))];
            Assert.True(each[0].Length == each[1].Length && each[1].Index().All(line => Returned(line.Item).Except(Returned(each[0][line.Index])).Any() == false),
                $"a value is said to be returned that was not:\n{with}\nand without:\n{without}");
            output.WriteLine($"  returned values shown at {each[1].Count(line => Returned(line).Length > 0)} stops, where they are at {each[0].Count(line => Returned(line).Length > 0)} with no IL moved");
            (without, with) = (Without(without), Without(with));
        }
        Assert.True(without == with, $"debugging reads otherwise with the methods' IL moved:\n{with}\nand without:\n{without}");
        output.WriteLine($"  {with.Count(c => c == '\n')} stops alike");
    }

    private static string[] Returned(string line) => [.. Shown().Matches(line).Select(m => m.Value)];

    private static string Without(string told) => Shown().Replace(told, string.Empty);

    [System.Text.RegularExpressions.GeneratedRegex(@"[\w()]+ returned = (""[^""]*""|[^,\n]*)(, )?")]
    private static partial System.Text.RegularExpressions.Regex Shown();

    /// <summary>The script told of the program as the recorder moves its IL <paramref name="how"/>, null for not at all.</summary>
    private async Task<string> ScriptAsync(Built app, string? how)
    {
        StringBuilder told = new();
        await using DebugSession session = await LaunchedAsync(app, "script", how is null ? null : Path.Combine(app.Folder, "script.txt") + how, hotReload: false);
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
        GotoTargetsResponse targets = await session.RequestAsync<GotoTargetsResponse>(DapCommands.GotoTargets, new GotoTargetsArguments(new DapSource { Path = app.Source }, app.Line("next"), null));
        await session.RequestAsync(DapCommands.Goto, new GotoArguments(thread, Assert.Single(targets.Targets).Id));
        await ToldAsync("next statement");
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

    /// <summary>Loops laid twice, their plain copies running (the recorder wants no reads): a breakpoint set while a call waits in one
    /// it made from such a loop stops that call as it comes back, in the same turn, then once each turn, by its condition, hit
    /// count or message too, and again once removed and set; and steps from there, an await and Smart Step Into among them, go to
    /// the same lines with the same locals as with no IL moved.</summary>
    private async Task EitherCopyAsync(Built app)
    {
        const string Plain = ";loops off";
        List<string> wrong = [];
        foreach (string loop in new[] { "Looped", "Generic", "Tried", "Awaiting" })
        {
            int[] turns = await TurnsAsync(app, loop, Plain, line => new DapSourceBreakpoint(line));
            if (!turns.SequenceEqual([0, 1, 2, 3]))
            {
                wrong.Add($"{loop}: a breakpoint stopped at turns {string.Join(", ", turns)}, where each of 0 to 3 comes to its line");
            }
        }
        int[] odd = await TurnsAsync(app, "Looped", Plain, line => new DapSourceBreakpoint(line, Condition: "i % 2 == 1"));
        int[] third = await TurnsAsync(app, "Looped", Plain, line => new DapSourceBreakpoint(line, HitCondition: "3"));
        int[] logged = await TurnsAsync(app, "Looped", Plain, line => new DapSourceBreakpoint(line, LogMessage: "turn {i}"));
        int[] again = await TurnsAsync(app, "Looped", Plain, line => new DapSourceBreakpoint(line), twice: true);
        if (!(odd is [1, 3] && third is [2] && logged is [0, 1, 2, 3] && again is [0, 1, 2, 3]))
        {
            wrong.Add($"stopped at turns {string.Join(", ", odd)} for odd turns, at {string.Join(", ", third)} for the third hit, logged {string.Join(", ", logged)}, and set again stopped at {string.Join(", ", again)}");
        }
        foreach (string loop in new[] { "Looped", "Awaiting" })
        {
            // The runtime finds a call to say what it returned by the IL it has now, so in moved code by chance alone.
            string[] with = [.. (await StepsAsync(app, loop, Plain, 13)).Select(Without)], without = [.. (await StepsAsync(app, loop, null, 13)).Select(Without)];
            if (!with.SequenceEqual(without))
            {
                wrong.Add($"steps from {loop}'s plain copy go otherwise:\n{string.Join("\n", with)}\nand with no IL moved:\n{string.Join("\n", without)}");
            }
            string[] first = [.. (await StepsAsync(app, loop, Plain, 0)).Select(Without)], firstWithout = [.. (await StepsAsync(app, loop, null, 0)).Select(Without)];
            if (!first.SequenceEqual(firstWithout))
            {
                wrong.Add($"Smart Step Into in {loop}'s plain copy goes otherwise:\n{string.Join("\n", first)}\nand with no IL moved:\n{string.Join("\n", firstWithout)}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The turns of a loop's four a breakpoint stops at or logs, set at its line past the call that waits meanwhile.</summary>
    private async Task<int[]> TurnsAsync(Built app, string loop, string how, Func<int, DapSourceBreakpoint> breakpoint, bool twice = false)
    {
        string gate = Path.Combine(app.Folder, "gate");
        File.Delete(gate);
        await using DebugSession session = await LaunchedAsync(app, "loop " + loop, Path.Combine(app.Folder, "loop.txt") + how, hotReload: false);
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
                return [.. turns];
            }
            turns.Add(int.Parse((await session.LocalsAsync(stop)).Single(l => l.Name == "i").Value, CultureInfo.InvariantCulture));
            await session.ContinueAsync();
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"turn (\d+)")]
    private static partial System.Text.RegularExpressions.Regex TurnLogged();

    /// <summary>Out of the call that waits to its loop, over <paramref name="lines"/> lines, then into the second call of the next
    /// line with calls of its own.</summary>
    private async Task<string[]> StepsAsync(Built app, string loop, string? how, int lines)
    {
        StringBuilder told = new();
        await File.WriteAllTextAsync(Path.Combine(app.Folder, "gate"), string.Empty, TestContext.Current.CancellationToken);
        await using DebugSession session = await LaunchedAsync(app, "loop " + loop, how is null ? null : Path.Combine(app.Folder, "loop.txt") + how, hotReload: false);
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

    /// <summary>A method changed while the program is stopped runs its new code, stopped in at its new lines, what the new
    /// code reads recorded as what the old did: the list's count, then the count, the sum it
    /// writes and the list's second element at each of two calls.
    /// .NET 11 gives no profiler a changed method's code, so there its calls are recorded alone from then on.</summary>
    private async Task HotReloadAsync(Built app)
    {
        string file = Path.Combine(app.Folder, "reload.txt");
        await using DebugSession session = await LaunchedAsync(app, "reload", file, hotReload: true);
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
        await session.BreakpointsAsync([], app.Source);
        await session.ContinueAsync();
        (string said, int? code) = await session.WaitForEnd();
        Assert.True(code == 0 && said.Contains("edited 103", StringComparison.Ordinal), $"the program ended with {code}, saying {said}");
        long[] came = [.. Came.From(file).Reads.Where(r => app.MethodOf(r.Token) == "Edited" && r.Kind == "Whole").Select(r => (long)r.Words[0])];
        long[] read = app.Major >= 11 ? [3] : [3, 3, 103, 20, 3, 103, 20];
        Assert.True(came.SequenceEqual(read), $"Edited read {string.Join(", ", read)}, and {string.Join(", ", came)} came");
    }

    /// <summary>What recording reads costs, each row the best of forty in one program: calls recorded alone as now, each read
    /// made behind a byte that says none is wanted, behind one that says it is, and always.</summary>
    private async Task CostsAsync(Built app)
    {
        Dictionary<string, List<string>> rows = [];
        foreach (string? how in new[] { null, ";off", ";guarded", string.Empty })
        {
            await using DebugSession session = await LaunchedAsync(app, "costs", how is null ? null : Path.Combine(app.Folder, "costs.txt") + how, hotReload: false);
            await session.ConfigurationDoneAsync();
            (string said, int? code) = await session.WaitForEnd();
            Assert.True(code == 0, $"the program ended with {code}, saying {said}");
            foreach (string[] row in said.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.StartsWith("cost\t", StringComparison.Ordinal)).Select(l => l.Split('\t')))
            {
                (rows.TryGetValue(row[1], out List<string>? times) ? times : rows[row[1]] = []).Add(row[2]);
            }
        }
        output.WriteLine("  ms: calls alone | reads off | reads guarded | reads");
        foreach ((string row, List<string> times) in rows)
        {
            output.WriteLine($"  {row}: {string.Join(" | ", times)}");
        }
    }

    private async Task<(string Said, Came Came)> RunAsync(Built app, string what, string how)
    {
        string file = Path.Combine(app.Folder, $"{what}.txt");
        await using DebugSession session = await LaunchedAsync(app, what, file + how, hotReload: false);
        await session.ConfigurationDoneAsync();
        (string said, int? code) = await session.WaitForEnd();
        Assert.True(code == 0, $"the program ended with {code}, saying {said}");
        return (said, Came.From(file));
    }

    /// <summary>The program debugged with its calls recorded, its reads too where <paramref name="reads"/> says to what file.</summary>
    private async Task<DebugSession> LaunchedAsync(Built app, string what, string? reads, bool hotReload)
    {
        DebugSession session = DebugSession.ForLaunch(output);
        await session.InitializeAsync();
        await session.RequestAsync(DapCommands.Launch, new LaunchArguments
        {
            Program = app.Program,
            Args = [what],
            Cwd = app.Folder,
            Env = reads is null ? null : new Dictionary<string, string> { [Variable] = reads },
            Console = ConsoleKinds.InternalConsole,
            JustMyCode = true,
            HotReload = hotReload,
        });
        await session.WaitForInitializedEvent();
        await session.RequestAsync(DapCommands.Record, new RecordArguments(true, Passenger.App.Settings.AppSettings.DefaultRecordedCallsASecond));
        return session;
    }

    /// <summary>A value the recorder kept: its thread, the method and IL offset that read it, how, and its words.</summary>
    private sealed record Read(int Thread, int Token, int Offset, string Kind, ulong[] Words)
    {
        /// <summary>The value written as <paramref name="like"/> is: a string, a fraction, a moment, a pair, else a whole number.</summary>
        public string As(string like)
        {
            if (Kind == "Reference" && Words.Length == 0)
            {
                return "null";
            }
            if (like.StartsWith("s:", StringComparison.Ordinal))
            {
                byte[] bytes = new byte[Words.Length * 8];
                foreach ((int at, ulong word) in Words.Index())
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(at * 8), word);
                }
                return "s:" + Encoding.Unicode.GetString(bytes.AsSpan(12, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8)) * 2));
            }
            return like.Split(':')[0] switch
            {
                "f" => "f:" + BitConverter.UInt64BitsToDouble(Words[0]).ToString("R", CultureInfo.InvariantCulture),
                "d" => "d:" + (Words[0] & 0x3FFF_FFFF_FFFF_FFFF).ToString(CultureInfo.InvariantCulture),
                "i" => "i:" + ((int)Words[0]).ToString(CultureInfo.InvariantCulture),
                "o" => "o:" + ((int)Words[3]).ToString(CultureInfo.InvariantCulture),
                _ => ((long)Words[0]).ToString(CultureInfo.InvariantCulture),
            };
        }
    }

    /// <summary>What the recorder wrote as a program ended.</summary>
    private sealed record Came(IReadOnlyList<Read> Reads, IReadOnlyList<(int Token, int Offset)> Thrown, string Places)
    {
        public static Came From(string file)
        {
            Assert.True(File.Exists(file), "the recorder wrote nothing: it is not this build's, or the program did not end by itself");
            List<Read> reads = [];
            List<(int, int)> thrown = [];
            string places = string.Empty;
            int thread = 0;
            foreach (string line in File.ReadLines(file))
            {
                string[] parts = line.Split(' ');
                switch (parts[0])
                {
                    case "thread": thread++; break;
                    case "places": places = line; break;
                    case "thrown": thrown.Add((Hex(parts[2]), int.Parse(parts[3], CultureInfo.InvariantCulture))); break;
                    case "read": reads.Add(new Read(thread, Hex(parts[1]), int.Parse(parts[2], CultureInfo.InvariantCulture), parts[3], [.. parts[4..].Select(w => ulong.Parse(w, NumberStyles.HexNumber, CultureInfo.InvariantCulture))])); break;
                    default: Assert.Fail($"the runtime refused some of it: {line}"); break;
                }
            }
            return new Came(reads, thrown, places);
        }

        private static int Hex(string text) => int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    /// <summary>The proof's program, compiled for one runtime against its own assemblies, as a Debug build is.</summary>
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
            string source = PathNames.Canonical(TestFolders.Write(folder, "Reads.cs", ReadsProofProgram.Text));
            CSharpCompilation compilation = CSharpCompilation.Create("Reads", [Parsed(ReadsProofProgram.Text, source)],
                Directory.EnumerateFiles(runtime, "*.dll").Where(IsManaged).Select(path => MetadataReference.CreateFromFile(path)),
                new CSharpCompilationOptions(OutputKind.ConsoleApplication, optimizationLevel: OptimizationLevel.Debug, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));
            using MemoryStream image = new(), symbols = new();
            EmitResult made = compilation.Emit(image, symbols, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb, pdbFilePath: Path.Combine(folder, "Reads.pdb")));
            Assert.True(made.Success, string.Join("\n", made.Diagnostics));
            Built built = new(compilation, image.ToArray(), symbols.ToArray()) { Folder = PathNames.Canonical(folder), Major = Version.Parse(Path.GetFileName(runtime)).Major };
            Version version = Version.Parse(Path.GetFileName(runtime));
            TestFolders.Write(folder, "Reads.runtimeconfig.json",
                $$"""{ "runtimeOptions": { "tfm": "net{{version.Major}}.0", "rollForward": "LatestPatch", "framework": { "name": "Microsoft.NETCore.App", "version": "{{version}}" } } }""");
            using (FileStream program = File.Create(built.Program), pdb = File.Create(Path.Combine(folder, "Reads.pdb")))
            {
                program.Write(built.image);
                pdb.Write(built.symbols);
            }
            return built;
        }

        private static SyntaxTree Parsed(string text, string path) =>
            CSharpSyntaxTree.ParseText(Microsoft.CodeAnalysis.Text.SourceText.From(text, Encoding.UTF8), new CSharpParseOptions(LanguageVersion.Preview), path);

        private static bool IsManaged(string path)
        {
            using FileStream file = File.OpenRead(path);
            using PEReader reader = new(file);
            return reader.HasMetadata;
        }

        /// <summary>The line, from one, a comment names.</summary>
        public int Line(string name) => LineIn(ReadsProofProgram.Text, name);

        private static int LineIn(string text, string name) => text.Split('\n').Index().Single(l => l.Item.TrimEnd().EndsWith($"// {name}", StringComparison.Ordinal)).Index + 1;

        /// <summary>A method's name, a state machine's its method's.</summary>
        public string MethodOf(int token)
        {
            MethodDefinition method = metadata.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(token & 0xFFFFFF));
            string type = metadata.GetString(metadata.GetTypeDefinition(method.GetDeclaringType()).Name);
            string name = metadata.GetString(method.Name);
            return name == "MoveNext" && type.StartsWith('<') ? type[1..type.IndexOf('>')] : name;
        }

        /// <summary>The line whose statement an IL offset lies in.</summary>
        public int LineOf(int token, int offset) =>
            lines.GetMethodDebugInformation(MetadataTokens.MethodDefinitionHandle(token & 0xFFFFFF)).GetSequencePoints().LastOrDefault(p => !p.IsHidden && p.Offset <= offset).StartLine;

        /// <summary>The update that changes Edited, and the line of its new code to stop at.</summary>
        public (DapModuleUpdate Update, int Line) Changed()
        {
            string text = ReadsProofProgram.Text.Replace(ReadsProofProgram.Was, ReadsProofProgram.Now, StringComparison.Ordinal);
            Assert.NotEqual(ReadsProofProgram.Text, text);
            CSharpCompilation after = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees[0], Parsed(text, Source));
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

/// <summary>The proof's program: each case says what its code reads, in order, a value as <c>truth</c> lines write it (a string s:,
/// an int an object holds first o:, a fraction f:, a moment d:, an int in a struct i:, ? where what is read has no plain value).</summary>
internal static class ReadsProofProgram
{
    public const string Was = "        return count;\n    }\n}\n";
    public const string Now = "        int more = 100 + count;\n        Console.WriteLine(\"edited \" + (100 + count)); // changed\n        return more + list[1];\n    }\n}\n";

    public const string Text = """
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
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
            case "costs":
                Costs.All();
                return 0;
            case "script":
                Cases.Stepped(list);
                await Cases.Awaited(list, 2);
                Cases.Catches(null, "x");
                return 0;
            case "reload":
                Edits.Edited(list);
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
            case "loop Awaiting":
                return await Loops.Awaiting(list);
        }
        Cases.Whole(list, new Holder { Number = 7 }, new[] { 1, 2, -3 });
        Cases.Texts(new Dictionary<string, string> { ["a"] = "first", ["b"] = "" }, new Holder { Text = "held" }, new[] { "x", null });
        Cases.Objects(new List<Holder?> { new() { Number = 41 }, null });
        Cases.Structs(new Dictionary<string, double> { ["pi"] = 3.25 }, new Holder { Part = -0.5 });
        Cases.Branches(list, true);
        Cases.Branches(list, false);
        Cases.Branched();
        Cases.Turns(list);
        Cases.Shared(new List<string> { "one" }, "two");
        Cases.Shared(new List<int> { 1 }, 2);
        await Cases.Awaited(list, 2);
        foreach (int each in Cases.Yielded(list)) { }
        Cases.Catches(null, "x");
        Cases.Collected();
        Console.WriteLine("done");
        return 0;
    }
}

public sealed class Holder
{
    public int Number;
    public string Text = "";
    public double Part;
    public static int Shared = 5;
}

public static class Cases
{
    private static string Said(object? value) => value switch
    {
        null => "null",
        string text => "s:" + text,
        double part => "f:" + part.ToString("R", CultureInfo.InvariantCulture),
        DateTime at => "d:" + at.Ticks.ToString(CultureInfo.InvariantCulture),
        char one => ((int)one).ToString(CultureInfo.InvariantCulture),
        bool yes => yes ? "1" : "0",
        Holder held => "o:" + held.Number.ToString(CultureInfo.InvariantCulture),
        Unsaid => "?",
        _ => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
    };

    private sealed class Unsaid;

    private static void Truth(string method, params object?[] read) => Console.WriteLine("truth\t" + method + string.Concat(read.Select(r => "\t" + Said(r))));

    private static int Own(int value)
    {
        int twice = value * 2;
        return twice;
    }

    public static void Whole(List<int> list, Holder holder, int[] numbers)
    {
        int count = list.Count;
        int got = list[1];
        int field = holder.Number;
        holder.Number = 8;
        int again = holder.Number;
        int shared = Holder.Shared;
        int element = numbers[2];
        long big = long.Parse("5000000000");
        bool has = list.Contains(20);
        int sum = list.IndexOf(30) * 10 + list.Count;
        Truth(nameof(Whole), count, got, field, again, shared, element, big, has, 2, 3);
    }

    public static void Texts(Dictionary<string, string> map, Holder holder, string?[] texts)
    {
        string first = map["a"];
        string none = map["b"];
        string held = holder.Text;
        string? element = texts[1];
        bool found = map.TryGetValue("a", out string? also);
        Truth(nameof(Texts), first, none, held, element, found, also);
    }

    public static void Objects(List<Holder?> list)
    {
        Holder? held = list[0];
        Holder? none = list[1];
        Truth(nameof(Objects), held, none);
    }

    public static void Structs(Dictionary<string, double> map, Holder holder)
    {
        double part = map["pi"];
        double field = holder.Part;
        DateTime at = DateTime.UnixEpoch.AddDays(2);
        DateTime later = at.AddTicks(7);
        Truth(nameof(Structs), part, field, at, later, at);
    }

    public static void Branches(List<int> list, bool first)
    {
        int got = first ? list[0] : list.Count;
        switch (got)
        {
            case 10:
                got += list[2];
                break;
            case 3:
                got -= list[1];
                break;
        }
    }

    public static void Branched() => Truth(nameof(Branches), 10, 30, 3, 20);

    public static void Turns(List<int> list)
    {
        int sum = 0;
        for (int i = 0; i < list.Count; i++)
        {
            sum += list[i];
        }
        foreach (int each in list)
        {
            sum -= each;
        }
        Unsaid at = new();
        Truth(nameof(Turns), 3, 10, 3, 20, 3, 30, 3, at, 1, at, 10, at, 1, at, 20, at, 1, at, 30, at, 0, at);
    }

    /// <summary>Code its types share, where nothing says what a read of the type parameter's gives.</summary>
    public static void Shared<T>(List<T> list, T other)
    {
        T got = list[0];
        list.Add(other);
        Truth(nameof(Shared) + typeof(T).Name);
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

    public static IEnumerable<int> Yielded(List<int> list)
    {
        int count = list.Count;
        yield return count;
        int got = list[1];
        yield return got;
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

    private static int Line([CallerLineNumber] int line = 0) => line;

    public static void Catches(Holder? none, string text)
    {
        try { NullRead(none); } catch (NullReferenceException) { }
        try { Parses(text); } catch (FormatException) { }
        try { Throws(3); } catch (InvalidOperationException) { }
        Console.WriteLine("thrown\tNullRead\t" + nullRead + "\nthrown\tParses\t" + parses + "\nthrown\tThrows\t" + throws);
    }

    private static int nullRead, parses, throws;

    private static int NullRead(Holder? holder)
    {
        nullRead = Line() + 2;
        int before = Holder.Shared;
        int number = holder!.Number;
        int after = Holder.Shared;
        return number + before + after;
    }

    private static int Parses(string text)
    {
        parses = Line() + 2;
        int before = Holder.Shared;
        int number = int.Parse(text, CultureInfo.InvariantCulture) + Holder.Shared;
        int after = Holder.Shared;
        return number + before + after;
    }

    private static int Throws(int value)
    {
        throws = Line() + 4;
        int before = Holder.Shared;
        if (before > value)
        {
            throw new InvalidOperationException(before.ToString(CultureInfo.InvariantCulture));
        }
        return before;
    }

    /// <summary>Threads reading while collections move what they read.</summary>
    public static void Collected()
    {
        int[] numbers = Enumerable.Range(0, 1000).ToArray();
        long[] sums = new long[4];
        Thread[] threads = Enumerable.Range(0, 4).Select(t => new Thread(() => sums[t] = Summed(numbers, 20))).ToArray();
        foreach (Thread thread in threads) { thread.Start(); }
        string[] names = new string[1000];
        for (int round = 0; round < 5; round++)
        {
            for (int i = 0; i < names.Length; i++) { names[i] = "name " + i.ToString(CultureInfo.InvariantCulture); }
            GC.Collect(round % 3, GCCollectionMode.Forced, blocking: true, compacting: true);
            Named(names);
        }
        foreach (Thread thread in threads) { thread.Join(); }
        Console.WriteLine("sum\t" + sums[0].ToString(CultureInfo.InvariantCulture));
    }

    private static long Summed(int[] numbers, int rounds)
    {
        long sum = 0;
        for (int round = 0; round < rounds; round++)
        {
            for (int i = 0; i < numbers.Length; i++)
            {
                sum += numbers[i];
            }
        }
        return sum;
    }

    private static int Named(string[] names)
    {
        int length = 0;
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            length ^= name.GetHashCode();
        }
        return length;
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

public static class Costs
{
    public static void All()
    {
        Row("loop", () => Loop(8_000_000));
        Row("own calls", () => Calls(300_000));
        Row("text", () => Text(400_000));
        Row("async", () => RunAsync(40_000).GetAwaiter().GetResult());
        Row("collections", () => Data(400_000));
    }

    private static void Row(string name, Action act)
    {
        double best = double.MaxValue;
        for (int i = 0; i < 40; i++)
        {
            Stopwatch watch = Stopwatch.StartNew();
            act();
            best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
        }
        Console.WriteLine("cost\t" + name + "\t" + best.ToString("F2", CultureInfo.InvariantCulture));
    }

    private static long Loop(int n)
    {
        long sum = 0;
        for (int i = 0; i < n; i++)
        {
            int half = i / 2;
            if (half % 3 == 0)
            {
                sum += half;
            }
        }
        return sum;
    }

    private static int Add(int a, int b)
    {
        int c = a + b;
        return c;
    }

    private static int Calls(int n)
    {
        int total = 0;
        for (int i = 0; i < n; i++)
        {
            total = Add(total, i) % 1000;
        }
        return total;
    }

    private static int Text(int n)
    {
        int found = 0;
        for (int i = 0; i < n; i++)
        {
            string word = i % 3 == 0 ? "three" : "other";
            string upper = word + "!";
            if (upper.Length > 5 && upper[0] == 't')
            {
                found++;
            }
        }
        return found;
    }

    private static async Task<int> StepAsync(int i)
    {
        int twice = i * 2;
        await Task.CompletedTask;
        int more = twice + 1;
        return more;
    }

    private static async Task<int> RunAsync(int n)
    {
        int total = 0;
        for (int i = 0; i < n; i++)
        {
            int got = await StepAsync(i);
            total = (total + got) % 10007;
            if (i % 1000 == 999) { await Task.Yield(); }
        }
        return total;
    }

    private static readonly Dictionary<int, string> names = Enumerable.Range(0, 1000).ToDictionary(i => i, i => "name " + i);
    private static int seen;

    private static long Data(int n)
    {
        int[] numbers = new int[1000];
        List<int> list = Enumerable.Range(0, 1000).ToList();
        long sum = 0;
        for (int i = 0; i < n; i++)
        {
            numbers[i % 1000] = i;
            sum += numbers[(i * 7) % 1000] + list[i % 1000];
            if (names.TryGetValue(i % 1500, out string? name))
            {
                sum += name.Length;
                seen++;
            }
        }
        return sum + seen;
    }
}

public static class Edits
{
    public static int Edited(List<int> list)
    {
        int count = list.Count;
        return count;
    }
}

""";
}
