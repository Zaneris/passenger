using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>When Did This Change? as the debugger answers it (#3795), of PassengerCases' Changes, a till whose calls change it: the
/// recorded moment it goes to and what kind of answer it gives, by its words' key.</summary>
[Collection(DebugSession.Collection)]
public sealed class WhenChangedTests(ITestOutputHelper output)
{
    private const string Program = "PassengerCases", File = "Changes.cs";

    [Fact]
    public Task A_values_last_change_is_told_as_the_program_made_it() => Flow.ApartAllAsync(3, () => new WhenChangedTests(output),
        ("each kind of value, asked again and again, across a collection", t => t.Each_kind_of_value_goes_to_the_moment_it_last_changed_at()),
        ("three objects called at random, against what each says of itself", t => t.Random_calls_are_told_as_each_object_says_of_itself()));

    private async Task Each_kind_of_value_goes_to_the_moment_it_last_changed_at()
    {
        await using DebugSession host = await StartedAsync(["changes"], "return quantity; // shown", "return now; // collected");
        await host.WaitForStoppedEvent();
        StoppedEvent stop = await host.ContinueAsync().WaitForStoppedEvent();
        int frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Id;

        const string None = "", Add = "Add(12, \"cake\")", First = "Add(3, \"tea\")";
        (string Asked, string Place, string Said)[] shown =
        [
            ("total", Add, nameof(DebuggerWords.ChangedBetween)),
            ("this.total", Add, nameof(DebuggerWords.ChangedBetween)),
            ("this.last", Add, nameof(DebuggerWords.ChangedBetween)),
            ("this.Total", Add, nameof(DebuggerWords.ChangedBetween)),
            ("this.tally.Sold", Add, nameof(DebuggerWords.ChangedBetween)),
            ("this.tally", Add, nameof(DebuggerWords.ChangedBetween)),
            ("this.tally.Returned", "TakeBack()", nameof(DebuggerWords.ChangedBetween)),
            ("this.wide.Last", None, nameof(DebuggerWords.ChangeTooDeep)),
            ("this.best", Add, nameof(DebuggerWords.ChangedBetween)),
            ("item.Name", "new Item()", nameof(DebuggerWords.ChangedBetween)),
            ("item", None, nameof(DebuggerWords.NoOtherValue)),
            // Written over since the call was given it.
            ("quantity", "Shown({Item}, 4)", nameof(DebuggerWords.ChangedBeforeStop)),
            ("local", None, nameof(DebuggerWords.ChangeOfNoKind)),
            ("this.past.Length", None, nameof(DebuggerWords.ChangeOfNoKind)),
            ("total + 1", None, nameof(DebuggerWords.ChangeOfNoKind)),
            ("Look(1)", None, nameof(DebuggerWords.ChangeOfNoKind)),
        ];
        foreach ((string asked, string place, string said) in shown)
        {
            WhenChangedResponse found = await AskAsync(host, new(asked, frame));
            Assert.True((found.Moment?.Said.Format ?? None, found.Said.Key) == (place, said), $"{asked} last changed at {found.Moment?.Said.Format ?? "nowhere"} ({found.Said.Key}: {found.Said.Format}), where it did at {(place == None ? "nowhere told" : place)} ({said})");
        }

        // Two items read alike, so the one before is said to be another.
        string best = (await AskAsync(host, new("this.best", frame))).Said.Format, another = DebuggerWords.AnotherValue(Words.Verbatim("{Item}")).English;
        Assert.True(best.Contains(another, StringComparison.Ordinal), $"this.best changed from one Item to another, which is told as {best}, not naming {another}");

        // Asked again at each place it goes to, back to the first.
        Assert.Equal([Add, First, None], await BackAsync(host, "this.total", frame));
        Assert.Equal(["Shown({Item}, 4)", "Shown({Item}, 2)", None], await BackAsync(host, "quantity", frame));

        // The same object, though a collection came since the calls that changed it: its own frame, open, tells it.
        stop = await host.ContinueAsync().WaitForStoppedEvent();
        frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Id;
        Assert.Equal([Add, First, None], await BackAsync(host, "this.total", frame));

        // What a call returned: 30 from Look(2), 15 the time before, and 3 before that.
        await host.StepOutAsync(stop.ThreadId!.Value).WaitForStoppedEvent();
        TimelineResponse timeline = await host.RequestAsync<TimelineResponse>(DapCommands.Timeline, new TimelineArguments(stop.ThreadId));
        DapMoment looked = timeline.Moments.Last(moment => moment.Said.Format == "Look() returned 30");
        WhenChangedResponse became = await AskAsync(host, new("$ReturnValue", Moment: looked.Index));
        Assert.True(became is { Moment.Said.Format: "Look() returned 30", Said.Key: nameof(DebuggerWords.ReturnedAnother) } && became.Moment.Index < looked.Index,
            $"The second return of 30 goes to {became.Moment?.Said.Format} {became.Moment?.Index} ({became.Said.Key}), where 30 was first returned before it, at {looked.Index}");
        WhenChangedResponse before = await AskAsync(host, new("$ReturnValue", Moment: became.Moment!.Index));
        Assert.True(before is { Moment.Said.Format: "Look() returned 15", Said.Key: nameof(DebuggerWords.ReturnedBefore) }, $"The first return of 30 goes to {before.Moment?.Said.Format} ({before.Said.Key}), where 15 was returned before");

        // What an iterator yielded, 4, 9 and 9 (#4033): the last goes to where 9 was first yielded, that one to the 4 before it, past which there is none.
        List<DapMoment> yields = [.. timeline.Moments.Where(moment => moment.Said.Key == nameof(DebuggerWords.MomentYieldedValue))];
        Assert.Equal(3, yields.Count);
        WhenChangedResponse[] told = [await AskAsync(host, new("$ReturnValue", Moment: yields[2].Index)), await AskAsync(host, new("$ReturnValue", Moment: yields[1].Index)),
            await AskAsync(host, new("$ReturnValue", Moment: yields[0].Index))];
        Assert.Equal([(yields[1].Index, nameof(DebuggerWords.YieldedAnother)), (yields[0].Index, nameof(DebuggerWords.YieldedBefore)), (null, nameof(DebuggerWords.NoOtherValue))],
            told.Select(answer => (answer.Moment?.Index, answer.Said.Key)));
    }

    /// <summary>Each till says what its total was as each call of it since the last collection began; before one, which call was
    /// given it is not known, as no open frame's this is the till.</summary>
    private async Task Random_calls_are_told_as_each_object_says_of_itself()
    {
        int told = 0;
        for (int seed = 0; seed < 12; seed++)
        {
            await using DebugSession host = await StartedAsync(["changes", seed.ToString(System.Globalization.CultureInfo.InvariantCulture)], "Console.WriteLine(\"asked\");");
            (StoppedEvent? stop, string wrote) = await host.WaitForStopOrEnd();
            int frame = (await host.TopFrameAsync(stop!.ThreadId!.Value)).Id;
            Dictionary<string, IReadOnlyList<string>> asked = [];
            foreach (string till in (string[])["a", "b", "c"])
            {
                asked[till] = await BackAsync(host, $"{till}.total", frame, moment => "this.total");
            }
            // What it wrote before the stop may be heard after it.
            wrote += (await host.ContinueAsync().WaitForEnd()).Output;
            string[] lines = wrote.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            Assert.True(lines is [_, _, _, "asked"], $"Seed {seed}: the program wrote {wrote}");
            foreach ((string till, string line) in asked.Keys.Zip(lines))
            {
                string[] parts = line.Split('|', StringSplitOptions.RemoveEmptyEntries);
                List<string> expected = [];
                string now = parts[0];
                foreach (string call in parts.Skip(1).Reverse())
                {
                    int cut = call.LastIndexOf(' ');
                    if (call[(cut + 1)..] != now)
                    {
                        expected.Add(call[..cut]);
                        now = call[(cut + 1)..];
                    }
                }
                List<string> found = [.. asked[till]];
                Assert.True(found[^1].Length == 0 && found[..^1].SequenceEqual(expected), $"Seed {seed}: {till}'s total changed at {string.Join(", ", found)}, where the till says {string.Join(", ", expected)} of {line}");
                told += expected.Count;
            }
        }
        Assert.True(told > 30, $"The random programs changed their tills {told} times in all, too few to hold anything");
    }

    /// <summary>The program stopped at each of the lines in turn, its calls recorded, and none of its lines: a line's change of a local
    /// is held by DebuggerRecordedLinesTests.</summary>
    private async Task<DebugSession> StartedAsync(string[] arguments, params string[] lines)
    {
        DebugSession host = DebugSession.ForLaunch(output);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program(Program), stopAtEntry: false, justMyCode: true, arguments: arguments,
            environment: Debuggees.Recorded(Debuggees.Program(Program), new Dictionary<string, string> { [RecorderLayout.ReadsVariable] = RecorderLayout.ReadsNone })).WaitForInitializedEvent();
        await host.RequestAsync(DapCommands.Record, new RecordArguments(true, Passenger.App.Settings.AppSettings.DefaultRecordedCallsASecond));
        await host.BreakpointsAsync([.. lines.Select(line => Debuggees.Line(Program, File, line))], Debuggees.Source(Program, File)).ConfigurationDoneAsync();
        return host;
    }

    private static Task<WhenChangedResponse> AskAsync(DebugSession host, WhenChangedArguments asked) => host.RequestAsync<WhenChangedResponse>(DapCommands.WhenChanged, asked);

    /// <summary>Asked at the live stop, then at each moment it goes to (there of what <paramref name="within"/> names, where that
    /// is another), until it goes nowhere, which is the last, empty.</summary>
    private static async Task<IReadOnlyList<string>> BackAsync(DebugSession host, string expression, int frame, Func<DapMoment, string>? within = null)
    {
        List<string> places = [];
        WhenChangedResponse found = await AskAsync(host, new(expression, frame));
        while (found.Moment is { } moment && places.Count < 100)
        {
            places.Add(moment.Said.Format);
            found = await AskAsync(host, new(within?.Invoke(moment) ?? expression, Moment: moment.Index));
        }
        return [.. places, string.Empty];
    }
}
