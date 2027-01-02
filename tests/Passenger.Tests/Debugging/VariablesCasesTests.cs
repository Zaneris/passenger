using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;
using VariableNode = Passenger.App.Debugging.VariableNode;

namespace Passenger.Tests.Debugging;

/// <summary>What the Locals scope lists in the shapes Passenger's tests add (PassengerCases).</summary>
[Collection(DebugSession.Collection)]
public class VariablesCasesTests(ITestOutputHelper testOutputHelper)
{
    /// <summary>The gate's variables as one flow: a captured parameter listed once with its live value, an exception's
    /// inner one, a union's value, a pointer's address and target, a DebuggerDisplay rendered, and a value whose
    /// ToString throws opening to its members.</summary>
    [Gate]
    [Fact]
    public Task The_gates_variables_hold_as_one_flow() => Flow.ApartAllAsync(4, () => new VariablesCasesTests(testOutputHelper),
        ("a variable a lambda captures is listed once with its live value, one an async methods block captures too", t => t.A_variable_a_lambda_captures_is_listed_once_with_its_live_value_one_an_async_methods_block_captures_too()),
        ("an exception wrapping another reports the inner one", t => t.An_exception_wrapping_another_reports_the_inner_one()),
        ("a union shows the value it holds as that values type opening to its members", t => t.A_union_shows_the_value_it_holds_as_that_values_type_opening_to_its_members()),
        ("a pointer shows its address and type and opens to what it points at", t => t.A_pointer_shows_its_address_and_type_and_opens_to_what_it_points_at()),
        ("DebuggerDisplay renders as Visual Studio does", t => t.DebuggerDisplay_renders_as_Visual_Studio_does()),
        ("a value whose ToString throws shows its type and opens to its members", t => t.A_value_whose_ToString_throws_shows_its_type_and_opens_to_its_members()));

    /// <summary>In a component's markup, in the markup it gives another component and in a method of the person's that writes
    /// markup, the variables are those a person wrote: not Razor's builder nor its render mode, but one of the person's whose
    /// name begins with two underscores too, and the builder their own method takes.</summary>
    [Fact]
    public async Task A_components_frames_list_the_variables_a_person_wrote_and_none_Razor_made()
    {
        const string App = "MinimalApiApp";
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, App, Debuggees.Line(App, "string html = await"), []);
        await host.WaitForStoppedEvent();
        (string Code, string[] Listed)[] stops =
        [
            ("<i>@__size</i>", ["this", "__size", "apple"]),
            ("<u>@label</u>", ["__builder", "label"]),
            ("<b>@apple", ["apple"]),
        ];
        await host.BreakpointsAsync([.. stops.Select(s => Debuggees.Line(App, "Shelf.razor", s.Code))], Debuggees.Source(App, "Shelf.razor"));
        foreach ((string code, string[] listed) in stops)
        {
            StoppedEvent stop = await host.ContinueAsync().WaitForStoppedEvent();
            Assert.Equal(Debuggees.Line(App, "Shelf.razor", code), stop.ReadStopInfo().line);
            List<DapVariable> locals = await host.LocalsAsync(stop);
            Assert.True(listed.ToHashSet().SetEquals(locals.Select(v => v.Name)), $"At {code} the variables are {string.Join(", ", locals.Select(v => $"{v.Name} ({v.Type})"))}");
        }

        // A page's class holds what its tag helpers run with, which its own field beside it is told from.
        string page = Path.Combine("Pages", "Label.cshtml");
        await host.BreakpointsAsync([Debuggees.Line(App, page, "labels</p>")], Debuggees.Source(App, "Pages", "Label.cshtml"));
        DapVariable self = Assert.Single(await host.LocalsAsync(await host.ContinueAsync().WaitForStoppedEvent()), v => v.Name == "this");
        string[] held = [.. (await host.VariablesAsync(self.VariablesReference)).Select(v => v.Name)];
        Assert.True(held.Contains("__copies") && held.Contains("Html") && held.All(n => n == "__copies" || !n.StartsWith("__", StringComparison.Ordinal)), $"The page's own members are {string.Join(", ", held)}");
    }

    private async Task A_variable_a_lambda_captures_is_listed_once_with_its_live_value_one_an_async_methods_block_captures_too()
    {
        int line = Debuggees.Line("PassengerCases", "Console.WriteLine(f());");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", line, []);

        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.Equal(line, stop.ReadStopInfo().line);
        List<DapVariable> locals = await host.LocalsAsync(stop);
        Assert.Equal("41", Assert.Single(locals, v => v.Name == "captured").Value);
        Assert.Single(locals, v => v.Name == "f");

        // An async method's: one its block captures as well as one its body does.
        int inBlock = Debuggees.Line("PassengerCases", "Console.WriteLine(twice());");
        stop = await (await host.BreakpointsAsync(inBlock, Debuggees.Source("PassengerCases", "Program.cs"))).ContinueAsync().WaitForStoppedEvent();
        Assert.Equal(inBlock, stop.ReadStopInfo().line);
        locals = await host.LocalsAsync(stop);
        Assert.True(locals.SingleOrDefault(v => v.Name == "inBlock")?.Value == "4" && locals.SingleOrDefault(v => v.Name == "given")?.Value == "2",
            $"An async method's block capturing inBlock, and given from its body, listed {string.Join(", ", locals.Select(v => $"{v.Name} = {v.Value}"))}");
    }

    private async Task An_exception_wrapping_another_reports_the_inner_one()
    {
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", Debuggees.Line("PassengerCases", "Console.WriteLine(f());"), [DapExceptionFilters.All]);

        // Every exception stops, the earlier cases' too.
        int wrapping = Debuggees.Line("PassengerCases", "throw new InvalidOperationException(\"Message2\", e1)");
        StoppedEvent stop = await host.WaitForStoppedEvent();
        for (int stops = 0; stop.ReadStopInfo().line != wrapping && stops < 10; stops++)
        {
            stop = await host.ContinueAsync().WaitForStoppedEvent();
        }
        Assert.Equal((StopReasons.Exception, wrapping), (stop.Reason, stop.ReadStopInfo().line));

        ExceptionInfoResponse info = await host.RequestAsync<ExceptionInfoResponse>(DapCommands.ExceptionInfo, new ThreadArguments(stop.ThreadId!.Value));
        Assert.Equal("System.InvalidOperationException", info.Details?.FullTypeName);
        DapExceptionDetails inner = Assert.Single(info.Details!.InnerException!);
        Assert.Equal(("System.Exception", "Message1", "$exception.InnerException"), (inner.FullTypeName, inner.Message, inner.EvaluateName));
        Assert.Empty(inner.InnerException!);
        Assert.Contains("Innermost exception: System.Exception", info.Description, StringComparison.Ordinal);
    }

    /// <summary>A C# 15 union shows the value it holds as that value's type, by its row and by evaluation, and opens to that
    /// value's members, one holding none showing null.</summary>
    private async Task A_union_shows_the_value_it_holds_as_that_values_type_opening_to_its_members()
    {
        int line = Debuggees.Line("PassengerCases", "Console.WriteLine($\"unions");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.Equal(line, stop.ReadStopInfo().line);
        List<DapVariable> locals = await host.LocalsAsync(stop);
        DapVariable Local(string name) => Assert.Single(locals, v => v.Name == name);
        int frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Id;
        foreach ((string name, string type, string held) in new[] { ("cat", "Cat", "Tom"), ("dog", "Dog", "Rex"), ("bird", "Bird", "Tweety") })
        {
            DapVariable pet = Local(name);
            string shown = $"{type} {{ Name = {held} }}";
            Assert.True((pet.Type, pet.Value) == (type, shown), $"The Pet holding a {type} shows as {pet.Value} ({pet.Type}), not the {type} it holds");
            List<DapVariable> members = await host.VariablesAsync(pet.VariablesReference);
            Assert.Equal($"\"{held}\"", Assert.Single(members, m => m.Name == "Name").Value);
            EvaluateResponse evaluated = await host.EvaluateAsync(frame, name);
            Assert.Equal((shown, type), (evaluated.Result, evaluated.Type));
        }
        DapVariable none = Local("none");
        Assert.Equal(("null", "Pet", 0), (none.Value, none.Type, none.VariablesReference));
    }

    /// <summary>A pointer shows its address as its type (int*), by its row and by evaluation, opens to the value it points
    /// at, and *pointer evaluates to that value.</summary>
    private async Task A_pointer_shows_its_address_and_type_and_opens_to_what_it_points_at()
    {
        int line = Debuggees.Line("PassengerCases", "Console.WriteLine($\"pointers");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.Equal(line, stop.ReadStopInfo().line);
        DapVariable pointer = Assert.Single(await host.LocalsAsync(stop), v => v.Name == "pointer");
        Assert.True(pointer.Type == "int*" && System.Text.RegularExpressions.Regex.IsMatch(pointer.Value, "^0x[0-9a-f]{16}$"),
            $"The pointer shows as {pointer.Value} ({pointer.Type}), not an address of type int*");
        DapVariable pointedAt = Assert.Single(await host.VariablesAsync(pointer.VariablesReference));
        Assert.Equal(("*pointer", "42", "int"), (pointedAt.Name, pointedAt.Value, pointedAt.Type));
        int frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Id;
        EvaluateResponse address = await host.EvaluateAsync(frame, "pointer");
        Assert.Equal((pointer.Value, "int*"), (address.Result, address.Type));
        EvaluateResponse read = await host.EvaluateAsync(frame, "*pointer");
        Assert.Equal(("42", "int"), (read.Result, read.Type));
    }

    /// <summary>A pointer's row and its evaluation name its address for Memory, which reads the value it points at there,
    /// and an address expression (the pointer, past it, cast, a local's address) resolves in the stopped frame; one that
    /// writes is refused.</summary>
    private async Task A_pointers_memory_reads_at_its_address_and_its_address_expressions_resolve_in_the_stopped_frame()
    {
        int line = Debuggees.Line("PassengerCases", "Console.WriteLine($\"pointers");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.Equal(line, stop.ReadStopInfo().line);
        DapVariable pointer = Assert.Single(await host.LocalsAsync(stop), v => v.Name == "pointer");
        int frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Id;
        EvaluateResponse address = await host.EvaluateAsync(frame, "pointer");
        Assert.Equal(pointer.Value, pointer.MemoryReference);
        Assert.Equal(pointer.MemoryReference, address.MemoryReference);
        ReadMemoryResponse memory = await host.RequestAsync<ReadMemoryResponse>(DapCommands.ReadMemory,
            new ReadMemoryArguments(pointer.MemoryReference!, sizeof(int)));
        Assert.Equal(BitConverter.GetBytes(42), memory.Data);
        Assert.Null(memory.UnreadableBytes);
        Assert.True(MemoryAddresses.TryParse(memory.Address, out ulong start));
        Assert.Equal(MemoryAddresses.Show(start), (await host.RequestAsync<ResolveMemoryResponse>(DapCommands.ResolveMemory, new ResolveMemoryArguments("pointer", frame))).Address);
        Assert.Equal(MemoryAddresses.Show(start + sizeof(int)), (await host.RequestAsync<ResolveMemoryResponse>(DapCommands.ResolveMemory, new ResolveMemoryArguments("pointer + 1", frame))).Address);
        Assert.Equal(MemoryAddresses.Show(start), (await host.RequestAsync<ResolveMemoryResponse>(DapCommands.ResolveMemory, new ResolveMemoryArguments("(nuint)pointer", frame))).Address);
        Assert.Equal(MemoryAddresses.Show(start), (await host.RequestAsync<ResolveMemoryResponse>(DapCommands.ResolveMemory, new ResolveMemoryArguments("&number", frame))).Address);
        await Assert.ThrowsAsync<DapException>(() => host.RequestAsync<ResolveMemoryResponse>(DapCommands.ResolveMemory, new ResolveMemoryArguments("pointer++", frame)));
    }

    /// <summary>A managed reference's row names its object's address, which Memory reads (an object's field, an array's
    /// elements, a string's UTF-16), an address expression following the reference as it is reassigned and saying so once
    /// it is null.</summary>
    private async Task A_managed_reference_leads_to_the_bytes_of_its_current_object()
    {
        int line = Debuggees.Line("PassengerCases", "Console.WriteLine($\"managed memory");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.Equal(line, stop.ReadStopInfo().line);
        int thread = stop.ThreadId!.Value;
        int frame = (await host.TopFrameAsync(thread)).Id;
        List<DapVariable> locals = await host.LocalsAsync(stop);
        string? ReferenceOf(string name) => Assert.Single(locals, row => row.Name == name).MemoryReference;
        async Task<string> AddressOf(string expression) =>
            (await host.RequestAsync<ResolveMemoryResponse>(DapCommands.ResolveMemory, new ResolveMemoryArguments(expression, frame))).Address;
        Task<ReadMemoryResponse> Read(string address, int count = 40) =>
            host.RequestAsync<ReadMemoryResponse>(DapCommands.ReadMemory, new ReadMemoryArguments(address, count));

        string first = await AddressOf("item");
        Assert.Equal(ReferenceOf("item"), first, ignoreCase: true);
        Assert.True((await Read(first)).Data.AsSpan().IndexOf(BitConverter.GetBytes(0x12345678)) >= 0);

        string buffer = await AddressOf("buffer");
        Assert.Equal(ReferenceOf("buffer"), buffer, ignoreCase: true);
        byte[] known = [0xd1, 0xe2, 0xf3, 0xa4];
        Assert.True((await Read(buffer)).Data.AsSpan().IndexOf(known) >= 0);
        Assert.Equal(known, (await Read(await AddressOf("data"), known.Length)).Data);

        string label = await AddressOf("label");
        Assert.Equal(ReferenceOf("label"), label, ignoreCase: true);
        ReadMemoryResponse text = await Read(label, 64);
        System.Text.Encoding encoding = text.LittleEndian ? System.Text.Encoding.Unicode : System.Text.Encoding.BigEndianUnicode;
        Assert.True(text.Data.AsSpan().IndexOf(encoding.GetBytes("managed memory")) >= 0);

        stop = await host.StepOverAsync(thread).WaitForStoppedEvent();
        Assert.Equal(Debuggees.Line("PassengerCases", "item = replacement;"), stop.ReadStopInfo().line);
        stop = await host.StepOverAsync(thread).WaitForStoppedEvent();
        Assert.Equal(Debuggees.Line("PassengerCases", "item = null;"), stop.ReadStopInfo().line);
        frame = (await host.TopFrameAsync(thread)).Id;
        string second = await AddressOf("item");
        Assert.NotEqual(first, second);
        Assert.Equal(await AddressOf("replacement"), second);
        Assert.True((await Read(second)).Data.AsSpan().IndexOf(BitConverter.GetBytes(0x23456789)) >= 0);

        stop = await host.StepOverAsync(thread).WaitForStoppedEvent();
        frame = (await host.TopFrameAsync(thread)).Id;
        locals = await host.LocalsAsync(stop);
        Assert.Null(ReferenceOf("item"));
        DapException nullAddress = await Assert.ThrowsAsync<DapException>(() => AddressOf("item"));
        Assert.Contains("resolved to null", nullAddress.Reason, StringComparison.Ordinal);
    }

    private async Task DebuggerDisplay_renders_as_Visual_Studio_does()
    {
        int line = Debuggees.Line("PassengerCases", "Console.WriteLine(\"displays\");");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.Equal(line, stop.ReadStopInfo().line);
        List<DapVariable> locals = await host.LocalsAsync(stop);
        DapVariable Local(string name) => Assert.Single(locals, v => v.Name == name);

        // A string fragment is quoted unless ",nq" says not; \{ and \} are braces.
        Assert.Equal("12.5 USD", Local("money").Value);
        Assert.Equal("12.5 \"USD\"", Local("quoted").Value);
        Assert.Equal("{3}", Local("braced").Value);
        // A brace written twice says how a brace is written, in the person's language, the value still open to its members (#2744).
        DapVariable doubled = Local("doubled");
        Assert.True(doubled.ValueWords is { Key: nameof(DebuggerWords.DisplayBraceMisread) } said && said.Said.English == DebuggerWords.DisplayBraceMisread("{{").English
            && doubled.Value == said.Said.English && doubled.VariablesReference > 0,
            $"A [DebuggerDisplay] writing {{{{ shows '{doubled.Value}' ({(doubled.ValueWords is null ? "no words of the debugger's" : "the debugger's words")}), "
            + "where it says in the person's language that \\{ writes a brace, and still opens to its members");
        // A fragment that fails says so in its own place; the rest still shows.
        Assert.StartsWith("Value=2 Bad=<error: The name 'NoSuchMember' does not exist", Local("missing").Value, StringComparison.Ordinal);
        Assert.Equal("head -> tail", Local("head").Value);
        Assert.StartsWith("tail -> <error:", Local("tail").Value, StringComparison.Ordinal);
        // Type= is the type column; Name= names a member's row, not a local's.
        Assert.Equal(("11", "RetypedThing"), (Local("labelled").Value, Local("labelled").Type));
        List<DapVariable> holder = await host.VariablesAsync(Local("holder").VariablesReference);
        DapVariable item = Assert.Single(holder);
        Assert.Equal(("renamed", "11", "RetypedThing"), (item.Name, item.Value, item.Type));
        // The attribute is inherited; a value inside a display is shown by its own.
        Assert.Equal("base b", Local("derived").Value);
        Assert.Equal("box of 1 EUR", Local("box").Value);
        List<DapVariable> entries = await host.VariablesAsync(Local("byName").VariablesReference);
        DapVariable entry = Assert.Single(entries, e => e.Name != "Raw View");
        Assert.Equal(("[\"origin\"]", "(0, 0)"), (entry.Name, entry.Value));

        // RootHidden lifts an object's members as it does an array's elements.
        List<DapVariable> lifted = await host.VariablesAsync(Local("lifted").VariablesReference);
        Assert.Equal(["A", "B"], lifted.Select(v => v.Name).Order());
        // A proxy whose constructor throws leaves the value's own members, not the exception's.
        List<DapVariable> angry = await host.VariablesAsync(Local("angry").VariablesReference);
        Assert.Equal("1", Assert.Single(angry, v => v.Name == "Real").Value);
        Assert.DoesNotContain(angry, v => v.Name is "_message" or "StackTrace");
    }

    /// <summary>A value whose ToString throws shows its type and still opens to its members.</summary>
    private async Task A_value_whose_ToString_throws_shows_its_type_and_opens_to_its_members()
    {
        int line = Debuggees.Line("PassengerCases", "Console.WriteLine(\"displays\");");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.Equal(line, stop.ReadStopInfo().line);
        DapVariable unprintable = Assert.Single(await host.LocalsAsync(stop), v => v.Name == "unprintable");
        Assert.True(unprintable.Value == "{Unprintable}" && unprintable.VariablesReference > 0,
            $"The value whose ToString throws shows \"{unprintable.Value}\" with {(unprintable.VariablesReference > 0 ? "" : "no ")}members to open");
        List<DapVariable> members = await host.VariablesAsync(unprintable.VariablesReference);
        Assert.Equal("5", Assert.Single(members, v => v.Name == "Kept").Value);

        // Evaluated, it is the same value, not a failure.
        EvaluateResponse evaluated = await host.EvaluateAsync((await host.TopFrameAsync(stop.ThreadId!.Value)).Id, "unprintable");
        Assert.Equal("{Unprintable}", evaluated.Result);
    }

    /// <summary>A multi-dimensional array's long outer dimension opens in ranges nested by powers of a hundred, and an
    /// element under its ranges takes a value set through the array; memory reads at what a pointer or a managed reference
    /// holds, and an address expression resolves in the stopped frame, as one flow.</summary>
    [Fact]
    public Task Arrays_open_in_ranges_and_take_values_set_through_them_and_memory_reads_where_a_variable_points() => Flow.ApartAllAsync(4, () => new VariablesCasesTests(testOutputHelper),
        ("a multi dimensional array's long outer dimension opens in ranges nested by powers of a hundred", t => t.A_multi_dimensional_arrays_long_outer_dimension_opens_in_ranges_nested_by_powers_of_a_hundred()),
        ("an element under a multi dimensional array's ranges takes a value set through the array", t => t.An_element_under_a_multi_dimensional_arrays_ranges_takes_a_value_set_through_the_array()),
        ("a pointer's memory reads at its address and its address expressions resolve in the stopped frame", t => t.A_pointers_memory_reads_at_its_address_and_its_address_expressions_resolve_in_the_stopped_frame()),
        ("memory can follow a managed reference and read objects, arrays and strings", t => t.A_managed_reference_leads_to_the_bytes_of_its_current_object()));

    /// <summary>A multi-dimensional array's outer dimension over 100 long opens in ranges nested by powers of a hundred, as a
    /// long array does, no level over a hundred rows, the last ranges to its rows and each row to its elements: a 200,000 by
    /// 1 array is 20 ranges of 10,000 at its top, each a hundred ranges of a hundred rows.</summary>
    private async Task A_multi_dimensional_arrays_long_outer_dimension_opens_in_ranges_nested_by_powers_of_a_hundred()
    {
        int line = Debuggees.Line("PassengerCases", "Console.WriteLine(\"displays\");");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        EvaluateResponse tall = await host.EvaluateAsync((await host.TopFrameAsync(stop.ThreadId!.Value)).Id, "new int[200000, 1]");
        Assert.True(tall.VariablesReference > 0, $"new int[200000, 1] evaluated to \"{tall.Result}\" with nothing to open");

        List<DapVariable> top = await host.VariablesAsync(tall.VariablesReference);
        Assert.Equal([.. Enumerable.Range(0, 20).Select(range => $"[{range * 10000}..{range * 10000 + 9999}, ...]")], top.Select(row => row.Name));

        List<DapVariable> hundreds = await host.VariablesAsync(top[10].VariablesReference);
        Assert.Equal([.. Enumerable.Range(0, 100).Select(range => $"[{100000 + range * 100}..{100000 + range * 100 + 99}, ...]")], hundreds.Select(row => row.Name));
        List<DapVariable> rows = await host.VariablesAsync(hundreds[0].VariablesReference);
        Assert.Equal([.. Enumerable.Range(100000, 100).Select(row => $"[{row}, ...]")], rows.Select(row => row.Name));
        DapVariable element = Assert.Single(await host.VariablesAsync(rows[7].VariablesReference));
        Assert.Equal(("[100007, 0]", "0"), (element.Name, element.Value));
    }

    /// <summary>An element under a long multi-dimensional array's ranges and row is reached by an expression naming the array
    /// itself, which Set Value writes through into the program; the ranges and the row, rows the debugger adds to show the
    /// array, have none.</summary>
    private async Task An_element_under_a_multi_dimensional_arrays_ranges_takes_a_value_set_through_the_array()
    {
        string setting = "Console.WriteLine(\"setting\");";
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["setting"])
            .WaitForInitializedEvent();
        await host.BreakpointsAsync([Debuggees.Line("PassengerCases", setting)], Debuggees.Source("PassengerCases", "Program.cs")).ConfigurationDoneAsync();
        StoppedEvent stop = await host.WaitForStoppedEvent();
        DapVariable grid = Assert.Single(await host.LocalsAsync(stop), v => v.Name == "grid");
        DapVariable outer = (await host.VariablesAsync(grid.VariablesReference))[10];
        DapVariable range = (await host.VariablesAsync(outer.VariablesReference))[0];
        DapVariable row = (await host.VariablesAsync(range.VariablesReference))[7];
        DapVariable element = Assert.Single(await host.VariablesAsync(row.VariablesReference));
        Assert.Equal(("[100000..109999, ...]", "[100000..100099, ...]", "[100007, ...]", "[100007, 0]"), (outer.Name, range.Name, row.Name, element.Name));

        VariableNode outerNode = VariableNode.From(outer, 1, VariableNode.From(grid, 0));
        VariableNode rangeNode = VariableNode.From(range, 2, outerNode);
        VariableNode rowNode = VariableNode.From(row, 3, rangeNode);
        VariableNode elementNode = VariableNode.From(element, 4, rowNode);
        Assert.True((outerNode.Expression, rangeNode.Expression, rowNode.Expression) == (null, null, null),
            $"The ranges and the row the debugger adds are reached as {outerNode.Expression}, {rangeNode.Expression} and {rowNode.Expression}, which C# cannot evaluate");
        Assert.True(elementNode.Expression == "grid[100007, 0]",
            $"[100007, 0] under its ranges and row is reached as {elementNode.Expression}, where Set Value, Add to Watches and Copy Expression take grid[100007, 0]");
        int frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Id;
        SetExpressionResponse set = await host.RequestAsync<SetExpressionResponse>(DapCommands.SetExpression, new SetExpressionArguments(elementNode.Expression!, "5", frame));
        Assert.Equal("5", set.Value);

        await host.ContinueAsync();
        (string output, _) = await host.WaitForEnd();
        Assert.True(output.Contains("grid 5", StringComparison.Ordinal), $"The program wrote {output}, where [100007, 0] set to 5 writes grid 5");
    }
}
