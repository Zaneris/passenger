using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>The lines a recorded call came to and its locals at each, worked out from what its code read, are what the program did:
/// programs made at random (<see cref="RandomPrograms"/>) are run once saying before each line what every local holds, and
/// once recorded, on each .NET installed, and no line or value told of the one may differ from what the other said. What can't
/// be known is said so, and little may be.</summary>
[Collection(DebugSession.Collection)]
public sealed partial class RecordedLinesTests(ITestOutputHelper output)
{
    /// <summary>The seeds each runtime runs, its own: the same however often it is run.</summary>
    private const int Seeds = 3;
    private const int Methods = 12;

    [Fact]
    public async Task No_line_or_value_told_of_a_recorded_call_differs_from_what_the_program_did()
    {
        Assert.NotEmpty(RuntimePrograms.Installed);
        List<string> wrong = [];
        foreach (string runtime in RuntimePrograms.Installed)
        {
            int major = Version.Parse(Path.GetFileName(runtime)).Major;
            for (int seed = major * 1_000; seed < major * 1_000 + Seeds; seed++)
            {
                // The last optimized, as a Release build is, which keeps few locals.
                bool optimized = seed % 1_000 == Seeds - 1;
                Tally tally = await HeldAsync(runtime, $"seed {seed}", new RandomPrograms(seed).Text(Methods) + RandomPrograms.Tail, wrong, optimized);
                output.WriteLine($".NET {major}, seed {seed}: {tally}");
                // Exceptions and what a lambda sets leave some unknown, and async calls all in an optimized build; more means something kept is no longer read.
                Assert.True(optimized ? tally.Lines >= 0.4 * tally.Truth : tally.Known >= 0.9 * tally.Values && tally.Lines >= 0.9 * tally.Truth, $"too little is known of seed {seed} on .NET {major}: {tally}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>Of a program of the shapes no random one has: some of its loops' turns are more than are kept, which is said, and with
    /// few calls a second recorded, calls of one instantiation of a method are recorded and of another not.</summary>
    [Fact]
    public async Task What_is_told_of_refs_pointers_grids_filters_and_loops_past_their_limit_is_what_the_program_did()
    {
        List<string> wrong = [];
        foreach (string runtime in RuntimePrograms.Installed)
        {
            int major = Version.Parse(Path.GetFileName(runtime)).Major;
            foreach ((string how, bool optimized, int limit) in new[] { ("whole", false, 0), ("optimized", true, 0), ("10 calls a second", false, 10) })
            {
                Tally tally = await HeldAsync(runtime, how, ShapesProgram.Text(), wrong, optimized, limit);
                output.WriteLine($".NET {major}, {how}: {tally}");
                Assert.True(tally.TooOften > 0 && (optimized || tally.Known >= 0.4 * tally.Values), $"no loop's turns are said to be left out, or too little is known, on .NET {major}, {how}: {tally}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>The most values of a stretch of lines held, half of them its first and half its last; its lines are all held.</summary>
    private const int MostHeld = 400;

    private sealed record Tally(int Calls, int Lines, int Truth, int Values, int Known, int TooOften);

    /// <summary>A line of the program as it said it: which, and each local's value in the order the source names them.</summary>
    private sealed record Said(int Line, string[] Values);

    /// <summary>One program held against itself, what differs added to <paramref name="wrong"/>.</summary>
    private async Task<Tally> HeldAsync(string runtime, string named, string program, List<string> wrong, bool optimized, int callsASecond = 0)
    {
        string folder = PathNames.Canonical(TestFolders.Create("recorded-lines"));
        string source = TestFolders.Write(folder, "Program.cs", program);
        OptimizationLevel level = optimized ? OptimizationLevel.Release : OptimizationLevel.Debug;
        RuntimePrograms.Make(runtime, "Logs", source, level, "LOG");
        byte[] symbols = RuntimePrograms.Make(runtime, "Runs", source, level).Symbols;
        string[] text = File.ReadAllLines(source);
        Dictionary<int, (int Column, string[] Names)> statements = Statements(text, symbols, optimized);
        ILookup<int, Said> truth = await TruthAsync(folder, statements);
        await using DebugSession session = DebugSession.ForLaunch(output);
        await session.InitializeAsync();
        await session.RequestAsync(DapCommands.Launch, new LaunchArguments
        {
            Program = Path.Combine(folder, "Runs.dll"),
            Cwd = folder,
            Env = Debuggees.Recorded(Path.Combine(folder, "Runs.dll")),
            Console = ConsoleKinds.InternalConsole,
            JustMyCode = true,
            Own = [folder],
        });
        await session.WaitForInitializedEvent();
        await session.RequestAsync(DapCommands.Record, new RecordArguments(true, callsASecond));
        await session.BreakpointsAsync([text.Index().Single(line => line.Item.EndsWith("// ended", StringComparison.Ordinal)).Index + 1], source).ConfigurationDoneAsync();
        await session.WaitForStoppedEvent();
        TimelineResponse timeline = await session.RequestAsync<TimelineResponse>(DapCommands.Timeline, new TimelineArguments());
        Assert.True(timeline.TellsLines, "the recording keeps nothing its lines are told from");
        // A call given its caller's id, as Fail is, comes after it and says no lines of its own.
        HashSet<int> seen = [];
        Tally tally = new(0, 0, 0, 0, 0, 0);
        foreach (DapMoment call in timeline.Moments.Where(moment => moment.Kind == DapMomentKinds.Call))
        {
            SnapshotEvent start = await session.RequestAsync<SnapshotEvent>(DapCommands.Moment, new MomentArguments(call.Index));
            if (Rows(start).GetValueOrDefault("id") is not { } its || !int.TryParse(its.Value, CultureInfo.InvariantCulture, out int id) || !truth.Contains(id) || !seen.Add(id))
            {
                continue;
            }
            Said[] ran = [.. truth[id]];
            LinesResponse lines = await session.RequestAsync<LinesResponse>(DapCommands.Lines, new LinesArguments(call.Index));
            tally = tally with { Calls = tally.Calls + 1, Truth = tally.Truth + ran.Length, TooOften = tally.TooOften + lines.Gaps.Count(gap => gap.Why == DapLineGaps.TooOften) };
            int at = 0;
            // Whether something differs, and whether lines not known may be the program's last.
            bool any = false, open = false;
            foreach (((int first, int end), bool after) in Stretches(lines))
            {
                List<(int Line, Dictionary<string, DapVariable>? Rows)> stretch = [];
                for (int line = first; line < end; line++)
                {
                    DapStackFrame place = lines.Places[lines.At[line]];
                    if (statements.TryGetValue(place.Line, out (int Column, string[] Names) statement) && statement.Column == place.Column)
                    {
                        stretch.Add((place.Line, line - first < MostHeld / 2 || end - line <= MostHeld / 2
                            ? Rows(await session.RequestAsync<SnapshotEvent>(DapCommands.Moment, new MomentArguments(call.Index, line))) : null));
                    }
                }
                open = after && stretch.Count == 0;
                if (stretch.Count == 0)
                {
                    continue;
                }
                // Lines after some that aren't known may be any that ran later; any others are the next.
                string? differs = null;
                int found = Enumerable.Range(at, after ? Math.Max(0, ran.Length - stretch.Count - at + 1) : 1).FirstOrDefault(from => (differs = Differs(ran, from, stretch, statements)) is null, -1);
                if (found < 0)
                {
                    wrong.Add($"{named} on {Path.GetFileName(runtime)}, {call.Said.Format}, its lines from {stretch[0].Line}{(after ? " after some not known" : string.Empty)}: {differs ?? "more lines are told than ran"}");
                    any = true;
                    break;
                }
                int known = stretch.Sum(told => told.Rows is null ? 0 : statements[told.Line].Names.Count(name => IsKnown(told.Rows.GetValueOrDefault(name))));
                tally = tally with { Lines = tally.Lines + stretch.Count, Values = tally.Values + stretch.Sum(told => told.Rows is null ? 0 : statements[told.Line].Names.Length), Known = tally.Known + known };
                at = found + stretch.Count;
            }
            if (!any && !open && lines.At.Count > 0 && !lines.Gaps.Any(gap => gap.Line == lines.At.Count) && at != ran.Length)
            {
                wrong.Add($"{named} on {Path.GetFileName(runtime)}, {call.Said.Format} is said to be known to its end, {at} lines of {ran.Length}");
            }
        }
        return tally;
    }

    /// <summary>A call's lines as they are known one after another, each stretch with whether it follows some that aren't.</summary>
    private static IEnumerable<((int First, int End) Lines, bool After)> Stretches(LinesResponse lines)
    {
        int[] gaps = [.. lines.Gaps.Select(gap => gap.Line).Where(line => line < lines.At.Count)];
        int first = 0;
        foreach (int gap in gaps.Append(lines.At.Count))
        {
            if (gap > first)
            {
                yield return ((first, gap), gaps.Contains(first));
            }
            first = gap;
        }
    }

    /// <summary>What a stretch of lines tells otherwise than the program did from <paramref name="from"/> on; null for nothing.</summary>
    private static string? Differs(Said[] ran, int from, List<(int Line, Dictionary<string, DapVariable>? Rows)> told, Dictionary<int, (int Column, string[] Names)> statements)
    {
        for (int i = 0; i < told.Count; i++)
        {
            if (from + i >= ran.Length)
            {
                return $"line {told[i].Line} is told where the call had ended";
            }
            Said said = ran[from + i];
            if (said.Line != told[i].Line)
            {
                return $"line {told[i].Line} is told where {said.Line} ran";
            }
            foreach ((string name, string value) in statements[said.Line].Names.Zip(said.Values))
            {
                if (told[i].Rows?.GetValueOrDefault(name) is { } row && IsKnown(row) && !IsSame(value, row.Value))
                {
                    return $"{name} is told to be {row.Value} at line {said.Line}, where it was {value}";
                }
            }
        }
        return null;
    }

    private static bool IsKnown(DapVariable? row) => row is not null && row.ValueWords is null;

    /// <summary>Whether a value as the program wrote it is the one a row shows, a string cut where a copy of one is.</summary>
    private static bool IsSame(string said, string shown)
    {
        if (said == "null" || shown == "null")
        {
            return said == shown;
        }
        if (said == "an object")
        {
            return true;
        }
        if (said.StartsWith('"'))
        {
            bool cut = shown.EndsWith('…');
            return SyntaxFactory.ParseExpression(cut ? shown[..^1] : shown) is Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax { Token.Value: string text }
                && (cut ? said.AsSpan(1).StartsWith(text, StringComparison.Ordinal) : said[1..] == text);
        }
        if (!said.StartsWith('='))
        {
            return said == shown.Split(' ')[0] || said == shown;
        }
        if (shown.StartsWith('\''))
        {
            return SyntaxFactory.ParseExpression(shown) is Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax { Token.Value: char letter } && said[1..] == ((int)letter).ToString(CultureInfo.InvariantCulture);
        }
        // A float is written as the double it is, and shown in as few digits as tell it.
        return double.TryParse(said.AsSpan(1), CultureInfo.InvariantCulture, out double was) && double.TryParse(shown.Split(' ')[0], CultureInfo.InvariantCulture, out double told)
            && (was.Equals(told) || ((float)was).Equals((float)told));
    }

    /// <summary>A moment's own frame's rows by name, a struct's members as "pair.A".</summary>
    private static Dictionary<string, DapVariable> Rows(SnapshotEvent moment)
    {
        Dictionary<string, DapVariable> rows = [];
        foreach (DapVariable row in moment.Frames[0].Locals is > 0 and int own ? moment.Values.GetValueOrDefault(own) ?? [] : [])
        {
            rows[row.Name] = row;
            foreach (DapVariable member in row.VariablesReference > 0 ? moment.Values.GetValueOrDefault(row.VariablesReference) ?? [] : [])
            {
                rows[$"{row.Name}.{member.Name}"] = member;
            }
        }
        return rows;
    }

    /// <summary>Each line that says what it is about to do: the column its own statement begins at, and the locals it names; none the compiler
    /// left out of the program that says nothing, as it does one an optimized build has no use for.</summary>
    private static Dictionary<int, (int Column, string[] Names)> Statements(string[] text, byte[] symbols, bool optimized)
    {
        using MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbImage([.. symbols]);
        MetadataReader reader = provider.GetMetadataReader();
        HashSet<(int Line, int Column)> compiled = [.. reader.MethodDebugInformation.SelectMany(method => reader.GetMethodDebugInformation(method).GetSequencePoints()).Where(point => !point.IsHidden).Select(point => (point.StartLine, point.StartColumn))];
        Dictionary<int, (int, string[])> statements = [];
        foreach ((int at, string line) in text.Index())
        {
            // A try is no statement a debugger stops at, a for stops at its first part, and optimized code goes past a break to where it leads.
            if (SaysLine().Match(line) is { Success: true } said && line[(said.Index + said.Length)..] is var statement && !statement.StartsWith("try", StringComparison.Ordinal) && !(optimized && statement.StartsWith("break;", StringComparison.Ordinal))
                && said.Index + said.Length + 1 + (statement.StartsWith("for (", StringComparison.Ordinal) ? 5 : 0) is var column && compiled.Contains((at + 1, column)))
            {
                statements[at + 1] = (column, [.. LocalSaid().Matches(said.Value).Select(local => local.Groups[1].Value)]);
            }
        }
        return statements;
    }

    [GeneratedRegex(@"Log\.At\(id, \d+(, .*?)?\); /\*\*/ ")]
    private static partial Regex SaysLine();

    [GeneratedRegex(@", ""([\w.]+)"", ")]
    private static partial Regex LocalSaid();

    /// <summary>What the program said of itself, by the call it said it in.</summary>
    private static async Task<ILookup<int, Said>> TruthAsync(string folder, Dictionary<int, (int Column, string[] Names)> statements)
    {
        string log = Path.Combine(folder, "log.txt");
        ProcessStartInfo start = new(Dotnet.Host()) { ArgumentList = { Path.Combine(folder, "Logs.dll") }, WorkingDirectory = folder, RedirectStandardOutput = true, Environment = { ["RANDOM_LOG"] = log } };
        using Process program = Process.Start(start)!;
        string said = await program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await program.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(program.ExitCode == 0, $"the program saying what it does ended with {program.ExitCode}: {said}");
        return File.ReadLines(log).Select(line => line.Split('\t')).Select(parts => (Id: int.Parse(parts[0], CultureInfo.InvariantCulture),
            Said: new Said(int.Parse(parts[1], CultureInfo.InvariantCulture), [.. parts.Skip(3).Where((_, at) => at % 2 == 0)])))
            .Where(each => statements.ContainsKey(each.Said.Line)).ToLookup(each => each.Id, each => each.Said);
    }
}
