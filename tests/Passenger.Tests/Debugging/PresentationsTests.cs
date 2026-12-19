using System.Globalization;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>Type presentations a client gives the debugger at launch, for a library's types that carry no debugger
/// attributes of their own (PassengerCasesProxies' Presentable.cs, in PassengerCases' presented case), a debugger view
/// a type names closed, displays and views an assembly declares for a type (Targeted.cs), a dictionary's rows, and a
/// view made through its constructor that takes the value (Heaps.cs).</summary>
[Collection(DebugSession.Collection)]
public class PresentationsTests(ITestOutputHelper testOutputHelper)
{
    private static readonly IReadOnlyList<DapTypePresentation> Given =
    [
        new() { Type = "Library.Point2", Assembly = "PassengerCasesProxies", Value = "({X}, {Y})" },
        new() { Type = "Library.Node", Assembly = "PassengerCasesProxies", Value = "{Name,nq}", Rows = [new DapPresentedRow("Children", "GetChildren()")], First = "Library.TunedAttribute" },
        new() { Type = "Library.Point2", Assembly = "SomeOtherAssembly", Value = "never shown" },
    ];

    /// <summary>A presented value reads from its fields and opens to its own type's members, its rows, then Raw View;
    /// an assembly's display and view for a type show its values as its own attributes would, constructions of a
    /// generic type reaching only their own; a display reads a member typed by a type parameter at the value's exact
    /// type; a view is made through its constructor that takes the value.</summary>
    [Fact]
    public async Task A_value_is_presented_as_its_own_types_and_its_libraries_attributes_say()
    {
        await Flow.StepApartAsync<PresentationsTests>("a presented value reads from its fields and opens to its own type's members then its rows then Raw View", () => new PresentationsTests(testOutputHelper), t => t.A_presented_value_reads_from_its_fields_and_opens_to_its_own_types_members_then_its_rows_then_Raw_View());
        await Flow.StepApartAsync<PresentationsTests>("an assembly's display and view for a type show its values as its own attributes would", () => new PresentationsTests(testOutputHelper), t => t.An_assemblys_display_and_view_for_a_type_show_its_values_as_its_own_attributes_would());
        await Flow.StepApartAsync<PresentationsTests>("an assembly's displays and views for constructions of a generic type reach only their own", () => new PresentationsTests(testOutputHelper), t => t.An_assemblys_displays_and_views_for_constructions_of_a_generic_type_reach_only_their_own());
        await Flow.StepApartAsync<PresentationsTests>("a display reads a member typed by a type parameter at the value's exact type", () => new PresentationsTests(testOutputHelper), t => t.A_display_reads_a_member_typed_by_a_type_parameter_at_the_values_exact_type());
        await Flow.StepApartAsync<PresentationsTests>("a view with a constructor for each type it shows opens each through its own", () => new PresentationsTests(testOutputHelper), t => t.A_view_with_a_constructor_for_each_type_it_shows_opens_each_through_its_own());
    }

    /// <summary>A value of a presented type reads as its presentation's format from its fields, its ToString never called; one
    /// of the program's type deriving from a presented type with rows opens to what its own type declares, the marked member
    /// first, then the rows, then Raw View, where the library's types' members are; one with a [DebuggerDisplay] of its own
    /// keeps it and its members.</summary>
    private async Task A_presented_value_reads_from_its_fields_and_opens_to_its_own_types_members_then_its_rows_then_Raw_View()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await Launch(host, Given);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        List<DapVariable> locals = await host.LocalsAsync(stop);

        DapVariable point = Assert.Single(locals, v => v.Name == "point");
        Assert.Equal("(1.5, -2)", point.Value);
        int frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Id;
        Assert.True((await host.EvaluateAsync(frame, "Library.Point2.Calls")).Result == "0", "The point's ToString ran in the program to show a value its fields give");

        DapVariable root = Assert.Single(locals, v => v.Name == "root");
        Assert.Equal("root", root.Value);
        List<DapVariable> opened = await host.VariablesAsync(root.VariablesReference);
        Assert.True(opened.Select(r => r.Name).SequenceEqual(["Speed", "Own", "Children", "Raw View"]),
            $"The script's value opens to {Listed(opened)}, where Speed (marked), Own, then Children and Raw View were to be");
        DapVariable children = opened.Single(r => r.Name == "Children");
        Assert.Equal("root.GetChildren()", children.EvaluateName);
        DapVariable kid = Assert.Single(await host.VariablesAsync(children.VariablesReference));
        Assert.Equal("kid", kid.Value);
        List<DapVariable> raw = await host.VariablesAsync(opened.Single(r => r.Name == "Raw View").VariablesReference);
        Assert.True(raw.Any(r => r.Name == "Depth") && raw.Any(r => r.Name == "Name") && raw.Any(r => r.Name == "Rotation") && raw.Any(r => r.Name == "Own"),
            $"Raw View lists {Listed(raw)}, without the library's members beside the script's");

        DapVariable labelled = Assert.Single(locals, v => v.Name == "labelled");
        Assert.Equal("Labelled \"own\"", labelled.Value);
        List<DapVariable> own = await host.VariablesAsync(labelled.VariablesReference);
        Assert.True(own.Any(r => r.Name == "Label") && own.Any(r => r.Name == "Depth") && !own.Any(r => r.Name == "Children"),
            $"A type with a [DebuggerDisplay] of its own opens to {Listed(own)}, not to its members as before");
    }

    /// <summary>A [DebuggerDisplay] and a [DebuggerTypeProxy] the program's assembly declares for a type it names (Target,
    /// TargetTypeName) show its values as the type's own would: the runtime's Version and a library's Gauge read as their
    /// displays say, and a library's Bookcase opens to the program's view of it, then Raw View.</summary>
    private async Task An_assemblys_display_and_view_for_a_type_show_its_values_as_its_own_attributes_would()
    {
        await using DebugSession host = await LaunchTargeted();
        List<DapVariable> locals = await host.LocalsAsync(await host.WaitForStoppedEvent());
        Assert.True(locals.Single(v => v.Name == "version") is { Value: "v1.2", Type: "System.Version" }, $"The version reads {Typed(locals.Where(v => v.Name == "version"))}, not as the assembly's display says");
        Assert.Equal("2.5 bar", locals.Single(v => v.Name == "gauge").Value);
        List<DapVariable> bookcase = await host.VariablesAsync(locals.Single(v => v.Name == "bookcase").VariablesReference);
        Assert.True(bookcase.Select(r => (r.Name, r.Value)).SequenceEqual([("Count", "2"), ("First", "\"Dune\""), ("Raw View", "")]),
            $"The bookcase opens to {Typed(bookcase)}, not to the view the program's assembly declares for it");
    }

    /// <summary>An assembly's displays and views for constructions of one generic type each reach their own: a box of numbers
    /// and a box of words read differently, through an array and a nested box too, a box of anything else by the display for
    /// the definition, and only the box of numbers opens to the view declared for it, which is generic in nothing.</summary>
    private async Task An_assemblys_displays_and_views_for_constructions_of_a_generic_type_reach_only_their_own()
    {
        await using DebugSession host = await LaunchTargeted();
        List<DapVariable> locals = await host.LocalsAsync(await host.WaitForStoppedEvent());
        List<DapVariable> boxes = [.. locals.Where(v => v.Name is "numberBox" or "textBox" or "otherBox" or "boxes")];
        Assert.True(boxes.Select(v => (v.Name, v.Value)).SequenceEqual([("numberBox", "number box 5"), ("textBox", "text box words"), ("otherBox", "any box"), ("boxes", "a box of 2 boxes")]),
            $"The boxes read {Typed(boxes)}, one construction's display shown on another");
        List<DapVariable> numbers = await host.VariablesAsync(boxes[0].VariablesReference);
        Assert.True(numbers.Select(r => (r.Name, r.Value)).SequenceEqual([("Doubled", "10"), ("Raw View", "")]), $"The box of numbers opens to {Typed(numbers)}, not to the view declared for it");
        List<DapVariable> words = await host.VariablesAsync(boxes[1].VariablesReference);
        Assert.True(words.Select(r => (r.Name, r.Value)).SequenceEqual([("Held", "\"words\"")]), $"The box of words opens to {Typed(words)}, where only its own member was to show");
    }

    /// <summary>A display's fragment reads a member typed by a type parameter at the value's exact type, a struct's and one
    /// nested in a generic type too: what a construction's own member offers works, and what it lacks is said of that construction.</summary>
    private async Task A_display_reads_a_member_typed_by_a_type_parameter_at_the_values_exact_type()
    {
        await using DebugSession host = await LaunchTargeted();
        List<DapVariable> locals = await host.LocalsAsync(await host.WaitForStoppedEvent());
        string Shown(string name) => locals.Single(v => v.Name == name).Value;
        Assert.True(Shown("numbers").StartsWith("3 long, 7 and <error: 'int[]' does not contain a definition for 'Lacking'", StringComparison.Ordinal), $"The pair of numbers reads {Shown("numbers")}");
        Assert.True(Shown("words").StartsWith("4 long, 9 and <error: 'string' does not contain a definition for 'Lacking'", StringComparison.Ordinal), $"The pair of words reads {Shown("words")}");
        Assert.True(Shown("row") == "3 and 6", $"The row nested in a generic type reads {Shown("row")}");
    }

    /// <summary>A view with constructors for several types is made through the one that takes the value: a priority queue made
    /// with a comparer of its own (Heaps.cs, #3331) opens in Variables and in the hover card to its items in the comparer's
    /// order, its UnorderedItems to them in the heap's, and the program runs on to its own end.</summary>
    private async Task A_view_with_a_constructor_for_each_type_it_shows_opens_each_through_its_own()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        string heaps = Debuggees.Source("PassengerCases", "Heaps.cs");
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["heaps"])
            .WaitForInitializedEvent();
        await host.BreakpointsAsync([Debuggees.Line("PassengerCases", "Heaps.cs", "while (maxHeap.Count > 1)")], heaps)
            .ConfigurationDoneAsync();
        StoppedEvent stop = await host.WaitForStoppedEvent();
        int frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Id;
        DapVariable queue = Assert.Single(await host.LocalsAsync(stop), v => v.Name == "maxHeap");
        EvaluateResponse hovered = await host.RequestAsync<EvaluateResponse>(DapCommands.Evaluate, new EvaluateArguments("maxHeap", frame, EvaluateContexts.Hover));
        string[] heaviestFirst = ["(8, 8)", "(7, 7)", "(4, 4)", "(2, 2)", "(1, 1)", "(1, 1)"];
        foreach ((string where, int opened) in (List<(string, int)>)[("Variables", queue.VariablesReference), ("the hover card", hovered.VariablesReference)])
        {
            List<DapVariable> items = await host.VariablesAsync(opened);
            Assert.True(items.Where(r => r.Name != DapRows.RawView).Select(r => r.Value).SequenceEqual(heaviestFirst),
                $"The queue opens in {where} to {Typed(items)}, not to its stones heaviest first");
        }
        List<DapVariable> raw = await host.VariablesAsync(Assert.Single(await host.VariablesAsync(queue.VariablesReference), r => r.Name == DapRows.RawView).VariablesReference);
        List<DapVariable> unordered = await host.VariablesAsync(Assert.Single(raw, r => r.Name == "UnorderedItems").VariablesReference);
        Assert.True(unordered.Where(r => r.Name != DapRows.RawView).Select(r => r.Value).SequenceEqual(["(8, 8)", "(2, 2)", "(4, 4)", "(1, 1)", "(7, 7)", "(1, 1)"]),
            $"The queue's UnorderedItems open to {Typed(unordered)}, not to its stones in the heap's order");
        await host.ClearBreakpointsAsync(heaps).ContinueAsync();
        (string output, int? exitCode) = await host.WaitForEnd();
        Assert.True(exitCode == 0 && output.Contains("heaps 1", StringComparison.Ordinal),
            $"The program ended with {exitCode?.ToString(CultureInfo.InvariantCulture) ?? "no exit code"}, writing {output}, where it was to run on to the last stone's weight once its queue was opened");
    }

    private static string Listed(List<DapVariable> rows) => string.Join(", ", rows.Select(r => $"{r.Name} = {r.Value}"));

    private static string Typed(IEnumerable<DapVariable> rows) => string.Join(", ", rows.Select(r => $"{r.Name} = {r.Value} ({r.Type})"));

    private async Task<DebugSession> LaunchTargeted()
    {
        DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["targeted"])
            .WaitForInitializedEvent();
        await host.BreakpointsAsync([Debuggees.Line("PassengerCases", "Targeted.cs", "Console.WriteLine($\"targeted")], Debuggees.Source("PassengerCases", "Targeted.cs"))
            .ConfigurationDoneAsync();
        return host;
    }

    private static async Task Launch(DebugSession host, IReadOnlyList<DapTypePresentation>? presentations)
    {
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["presented"], presentations: presentations)
            .WaitForInitializedEvent();
        await host.BreakpointsAsync([Debuggees.Line("PassengerCases", "Presented.cs", "Console.WriteLine($\"presented")], Debuggees.Source("PassengerCases", "Presented.cs"))
            .ConfigurationDoneAsync();
    }
}
