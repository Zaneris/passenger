using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>What the debugger reckons at Reckoning.Run's stop in PassengerCases, its rows and its evaluations, held to
/// what the program's runtime gives.</summary>
[Collection(DebugSession.Collection)]
public class ReckoningTests(ITestOutputHelper testOutputHelper)
{
    private const string Reckoning = "Console.WriteLine(\"reckoning\");";

    /// <summary>A long-based flags enum keeps its bits above 32 in a bitwise operation; a pointer type is its own
    /// type, two typeof's compared running nothing in the program, a typeof's System.Type made once a session and a
    /// variable a deconstruction declares made by its type's typeof; a property a class takes from a closed generic base
    /// is read; a proxy in another library shows its members and one in no library leaves the raw members.</summary>
    [Fact]
    public async Task A_value_is_reckoned_at_its_own_type_through_its_enum_pointer_base_and_proxy()
    {
        await Flow.StepApartAsync<ReckoningTests>("a long based flags enum keeps its bits above 32 in a bitwise operation", () => new ReckoningTests(testOutputHelper), t => t.A_long_based_flags_enum_keeps_its_bits_above_32_in_a_bitwise_operation());
        await Flow.StepApartAsync<ReckoningTests>("a pointer type is its own type never the type it points at", () => new ReckoningTests(testOutputHelper), t => t.A_pointer_type_is_its_own_type_never_the_type_it_points_at());
        await Flow.StepApartAsync<ReckoningTests>("a property a class takes from a closed generic base is read", () => new ReckoningTests(testOutputHelper), t => t.A_property_a_class_takes_from_a_closed_generic_base_is_read());
        await Flow.StepApartAsync<ReckoningTests>("a proxy in another library shows its members and one in no library leaves the raw members", () => new ReckoningTests(testOutputHelper), t => t.A_proxy_in_another_library_shows_its_members_and_one_in_no_library_leaves_the_raw_members());
    }

    private async Task A_long_based_flags_enum_keeps_its_bits_above_32_in_a_bitwise_operation()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        (_, int frame) = await StoppedAtReckoningAsync(host);

        string both = await Evaluate(host, frame, "wide & big");
        Assert.True(both == "Big", $"wide & big, where both hold Big = 1L << 41, is {both}: the enums were cut to 32 bits");
        Assert.Equal("2199023255552", await Evaluate(host, frame, "(long)(wide & big)"));
        Assert.Equal("Low", await Evaluate(host, frame, "~big & wide"));
    }

    private async Task A_pointer_type_is_its_own_type_never_the_type_it_points_at()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        (_, int frame) = await StoppedAtReckoningAsync(host);

        const string Compared = "typeof(int*) == typeof(int)";
        string same = await Evaluate(host, frame, Compared);
        Assert.True(same == "false", $"typeof(int*) == typeof(int) is {same}, where the program finds them different");
        int compared = CallsIn(host.EngineLog(), Compared);
        Assert.True(compared == 0, $"{Compared} ran {compared} evaluations in the program, where two typeof's are told apart by their types alone, "
            + "so a loaded program runs the expression past its time");
        const string Pointer = "typeof(int*).IsPointer";
        Assert.Equal("true", await Evaluate(host, frame, Pointer));
        Assert.Equal("true", await Evaluate(host, frame, Pointer));
        int again = CallsIn(host.EngineLog(), Pointer);
        Assert.True(again == 1, $"{Pointer} asked again ran {again} evaluations in the program, where the session keeps int*'s System.Type "
            + "made the first time and only IsPointer is called");

        // A deconstruction stays as written, its variables the debugger's own, each declared by its type's typeof.
        const string Declared = "var (t, same) = (typeof(int*), typeof(int*) == typeof(int))";
        await Evaluate(host, frame, Declared);
        string declaring = LoggedOf(host.EngineLog(), Declared);
        Assert.True(declaring.Contains("Declared t, a System.Type, ", StringComparison.Ordinal) && declaring.Contains("Declared same, a System.Boolean, ", StringComparison.Ordinal)
            && !declaring.Contains("Evaluation error", StringComparison.Ordinal),
            $"{Declared} did not declare t as a System.Type and same as a bool, so a variable declared by a typeof's type is not made:\n{declaring}");
    }

    /// <summary>How many evaluations the last evaluation of <paramref name="expression"/> ran in the program: the ends the
    /// engine's log heard in its part (<see cref="LoggedOf"/>).</summary>
    private static int CallsIn(string log, string expression) =>
        LoggedOf(log, expression).Split('\n').Count(line => line.Contains("Event: Eval", StringComparison.Ordinal));

    /// <summary>What the engine's log says of the last evaluation of <paramref name="expression"/>: from it to the next.</summary>
    private static string LoggedOf(string log, string expression)
    {
        int begun = log.LastIndexOf($"Evaluate: {expression}", StringComparison.Ordinal);
        Assert.True(begun >= 0, $"The engine's log says nothing of {expression}:\n{log}");
        int next = log.IndexOf("Evaluate: ", begun + 1, StringComparison.Ordinal);
        return log[begun..(next < 0 ? log.Length : next)];
    }

    private async Task A_property_a_class_takes_from_a_closed_generic_base_is_read()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        (StoppedEvent stop, _) = await StoppedAtReckoningAsync(host);

        DapVariable names = Assert.Single(await host.LocalsAsync(stop), v => v.Name == "names");
        List<DapVariable> members = await host.VariablesAsync(names.VariablesReference);
        DapVariable first = Assert.Single(members, v => v.Name == "First");
        Assert.True(first.Value == "\"Ada\"", $"Names : Listed<string> shows its First as {first.Value}, not the base's getter's \"Ada\"");
        Assert.Equal("1", Assert.Single(members, v => v.Name == "Count").Value);
    }

    private async Task A_proxy_in_another_library_shows_its_members_and_one_in_no_library_leaves_the_raw_members()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        (StoppedEvent stop, _) = await StoppedAtReckoningAsync(host);
        List<DapVariable> locals = await host.LocalsAsync(stop);

        List<DapVariable> proxied = await host.VariablesAsync(Assert.Single(locals, v => v.Name == "counted").VariablesReference);
        Assert.True(proxied.Any(v => v.Name == "Doubled" && v.Value == "42"),
            $"counted opens to {string.Join(", ", proxied.Select(v => $"{v.Name} {v.Value}"))}, not its proxy's Doubled 42 from PassengerCasesProxies");
        Assert.Contains(proxied, v => v.Name == "Raw View");
        List<DapVariable> raw = await host.VariablesAsync(Assert.Single(locals, v => v.Name == "unproxied").VariablesReference);
        Assert.True(raw.Any(v => v.Name == "Raw" && v.Value == "4"),
            $"unproxied, whose proxy is in no assembly, opens to {string.Join(", ", raw.Select(v => $"{v.Name} {v.Value}"))}, not its own Raw 4");
    }

    /// <summary>The program launched to Reckoning.Run's stop, and its top frame.</summary>
    private static async Task<(StoppedEvent Stop, int Frame)> StoppedAtReckoningAsync(DebugSession host)
    {
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["reckoning"])
            .WaitForInitializedEvent();
        await host.BreakpointsAsync([Debuggees.Line("PassengerCases", Reckoning)], Debuggees.Source("PassengerCases", "Program.cs")).ConfigurationDoneAsync();
        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.True(stop.ReadStopInfo().line == Debuggees.Line("PassengerCases", Reckoning), $"The program was to stop at {Reckoning}, but stopped at the {stop.Reason} at line {stop.Line}");
        return (stop, (await host.TopFrameAsync(stop.ThreadId!.Value)).Id);
    }

    private static async Task<string> Evaluate(DebugSession host, int frame, string expression) => (await host.EvaluateAsync(frame, expression)).Result;
}
