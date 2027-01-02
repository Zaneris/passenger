using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

[Collection(DebugSession.Collection)]
public class StepTests(ITestOutputHelper testOutputHelper)
{
    private const string Looping = "LoopingConsoleApp";
    private static readonly int LogWritten = Debuggees.Line("DebuggableConsoleApp", "MyClass.cs", "Console.WriteLine($\"Log_MyMethod\");");
    private static readonly int StaticCalled = Debuggees.Line("DebuggableConsoleApp", "MyClass.cs", "AnotherClass.MyStaticMethod();");
    private static readonly int AnotherVarSet = Debuggees.Line("DebuggableConsoleApp", "MyClass.cs", "string anotherVar = \"asdf\";");
    private static readonly int StaticOpened = Debuggees.Line("DebuggableConsoleApp", "Namespace1/AnotherClass.cs", "public static List<int> MyStaticMethod()") + 1;
    private static readonly int TestSet = Debuggees.Line("DebuggableConsoleApp", "Namespace1/AnotherClass.cs", "int test = 4;");
    private static readonly int ListMade = Debuggees.Line("DebuggableConsoleApp", "Namespace1/AnotherClass.cs", "List<int> myList = [1, 4, 8, 11];");
    private static readonly int ListCopied = Debuggees.Line("DebuggableConsoleApp", "Namespace1/AnotherClass.cs", "List<int> myResult2 = myList.ToList();");
    private static readonly int Returned = Debuggees.Line("DebuggableConsoleApp", "Namespace1/AnotherClass.cs", "return myResult;");
    private static readonly int MyMethodCalled = Debuggees.Line("DebuggableConsoleApp", "myClass.MyMethod(13, 6);");
    private static readonly int NoMembersCalled = Debuggees.Line("DebuggableConsoleApp", "myClassNoMembers.MyMethod(42);");
    private static readonly int HitConditionCalled = Debuggees.Line("DebuggableConsoleApp", "hitConditionClass.Test();");
    private static readonly int Operated = Debuggees.Line("DebuggableConsoleApp", "MultilineSwitchInMethodCall.cs", "Result result = DoOperation();");
    private static readonly int Switched = Debuggees.Line("DebuggableConsoleApp", "MultilineSwitchInMethodCall.cs", "HandleOperationResult(result switch");

    /// <summary>The gate's steps as one flow: Step Into, Over and Out stopping where the code goes next, a breakpoint's
    /// line, a switch expression and code without symbols, and a step going on past another thread's breakpoint,
    /// tracepoint or exception breakpoint, over a call and over an await, wherever its method goes on.</summary>
    [Gate]
    [Fact]
    public Task The_gates_steps_hold_as_one_flow() => Flow.ApartAllAsync(4, () => new StepTests(testOutputHelper),
        ("Step Into Over and Out each stop where the code goes next", t => t.Step_Into_Over_and_Out_each_stop_where_the_code_goes_next()),
        ("a step onto a breakpoints line stops once a switch expression is stopped in and a step into code without symbols shows it decompiled", t => t.A_step_onto_a_breakpoints_line_stops_once_a_switch_expression_is_stopped_in_and_a_step_into_code_without_symbols_shows_it_decompiled()),
        ("a step over goes on past another threads breakpoint whose condition is false", t => t.A_step_over_goes_on_past_another_threads_breakpoint_whose_condition_is_false()),
        ("a step over goes on past another threads tracepoint which logs meanwhile", t => t.A_step_over_goes_on_past_another_threads_tracepoint_which_logs_meanwhile()),
        ("a step over a call goes on past a breakpoint inside it whose condition is false", t => t.A_step_over_a_call_goes_on_past_a_breakpoint_inside_it_whose_condition_is_false()),
        ("a step over an await goes on past another threads breakpoint whose condition is false", t => t.A_step_over_an_await_goes_on_past_another_threads_breakpoint_whose_condition_is_false()),
        ("a step over an await stops at its next line though asking the builder which run resumed would wait on a paused thread", t => t.A_step_over_an_await_stops_at_its_next_line_though_asking_the_builder_which_run_resumed_would_wait_on_a_paused_thread()),
        ("a step over an await stops at its next line though asking the builder which run leaves would wait on a paused thread", t => t.A_step_over_an_await_stops_at_its_next_line_though_asking_the_builder_which_run_leaves_would_wait_on_a_paused_thread()),
        ("a step over an await whose method goes on on another thread shows what the statement called there returned", t => t.A_step_over_an_await_whose_method_goes_on_on_another_thread_shows_what_the_statement_called_there_returned()),
        ("a step on one thread and another threads breakpoint hit as it ends both stop", t => t.A_step_on_one_thread_and_another_threads_breakpoint_hit_as_it_ends_both_stop()),
        ("a step that ends while another threads exception breakpoint tries its condition stops once the condition is tried", t => t.A_step_that_ends_while_another_threads_exception_breakpoint_tries_its_condition_stops_once_the_condition_is_tried()));

    /// <summary>The gate's steps in the same program built for .NET Framework.</summary>
    [Fact]
    public Task Steps_in_a_NET_Framework_program_stop_where_the_code_goes_next() => Flow.ApartAllAsync(2, () => new StepTests(testOutputHelper), Debuggees.OnNetFramework<StepTests>(
        ("Step Into Over and Out each stop where the code goes next", (t, build) => t.Step_Into_Over_and_Out_each_stop_where_the_code_goes_next(build)),
        ("a step onto a breakpoints line stops once a switch expression is stopped in and a step into code without symbols shows it decompiled", (t, build) => t.A_step_onto_a_breakpoints_line_stops_once_a_switch_expression_is_stopped_in_and_a_step_into_code_without_symbols_shows_it_decompiled(build))));

    /// <summary>Just My Code on, stopped in MyClass.MyMethod: a step of a thread the program does not have is refused and
    /// the thread that stopped steps on; a frame or value from before a step is refused; Step Into, Out and Over land where
    /// they should on the thread that stopped, a breakpoint inside a call stepped over stopping there, and a Step Into
    /// landing in code without source going on to the next user code.</summary>
    private async Task Step_Into_Over_and_Out_each_stop_where_the_code_goes_next(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync()
            .WaitForInitializedEvent();
        await debugProtocolHost
            .BreakpointsAsync(StaticCalled)
            .ConfigurationDoneAsync();

        StoppedEvent first = await debugProtocolHost.WaitForStoppedEvent();
        DapException refused = await Assert.ThrowsAsync<DapException>(() => debugProtocolHost.StepOverAsync(999_999));
        Assert.Contains("no thread 999999", refused.Reason, StringComparison.Ordinal);
        DapException refusedOut = await Assert.ThrowsAsync<DapException>(() => debugProtocolHost.StepOutAsync(999_999));
        Assert.Contains("no thread 999999", refusedOut.Reason, StringComparison.Ordinal);
        StoppedEvent steppedOn = await debugProtocolHost.StepOverAsync(first.ThreadId!.Value).WaitForStoppedEvent();
        Assert.Equal((StopReasons.Step, AnotherVarSet), (steppedOn.Reason, steppedOn.Line));

        StoppedEvent stoppedEvent = await debugProtocolHost.ContinueAsync().WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo = stoppedEvent.ReadStopInfo();
        Assert.EndsWith("MyClass.cs", stopInfo.filePath);
        Assert.Equal(StaticCalled, stopInfo.line);
        int thread = stoppedEvent.ThreadId!.Value;
        DapStackFrame before = await debugProtocolHost.TopFrameAsync(thread);
        ScopesResponse scopes = await debugProtocolHost.ScopesAsync(before.Id);
        int locals = scopes.Scopes.Single().VariablesReference;
        List<DapVariable> variables = await debugProtocolHost.VariablesAsync(locals);
        int structVar = variables.Single(v => v.Name == "structVar").VariablesReference;
        Assert.True(structVar > 0, "structVar has no members to open");

        StoppedEvent stoppedEvent2 = await debugProtocolHost
            .StepInAsync(stoppedEvent.ThreadId!.Value)
            .WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo2 = stoppedEvent2.ReadStopInfo();
        Assert.EndsWith("AnotherClass.cs", stopInfo2.filePath);
        Assert.Equal(StaticOpened, stopInfo2.line);

        // The frame, scope and values from before the step are refused.
        DapStackFrame after = await debugProtocolHost.TopFrameAsync(thread);
        ScopesResponse afterScopes = await debugProtocolHost.ScopesAsync(after.Id);
        List<DapVariable> now = await debugProtocolHost.VariablesAsync(afterScopes.Scopes.Single().VariablesReference);
        Assert.Contains(now, v => v.Name == "myList");
        Assert.NotEqual(before.Id, after.Id);
        foreach (Func<Task> stale in new Func<Task>[]
        {
            () => debugProtocolHost.VariablesAsync(locals),
            () => debugProtocolHost.VariablesAsync(structVar),
            () => debugProtocolHost.ScopesAsync(before.Id),
            () => debugProtocolHost.EvaluateAsync(before.Id, "myInt"),
        })
        {
            DapException staleRefused = await Assert.ThrowsAsync<DapException>(stale);
            Assert.Contains("earlier stop", staleRefused.Reason, StringComparison.Ordinal);
        }

        StoppedEvent stoppedEvent3 = await debugProtocolHost
            .StepOutAsync(stoppedEvent.ThreadId!.Value)
            .WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo3 = stoppedEvent3.ReadStopInfo();
        Assert.EndsWith("MyClass.cs", stopInfo3.filePath);
        Assert.Equal(StaticCalled, stopInfo3.line);

        StoppedEvent stoppedEvent4 = await debugProtocolHost.ContinueAsync().WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo4 = stoppedEvent4.ReadStopInfo();
        Assert.EndsWith("MyClass.cs", stopInfo4.filePath);
        Assert.Equal(StaticCalled, stopInfo4.line);

        await debugProtocolHost.BreakpointsAsync(TestSet, Debuggees.Source("DebuggableConsoleApp", "Namespace1", "AnotherClass.cs"));

        StoppedEvent stoppedEvent5 = await debugProtocolHost.StepOverAsync(stoppedEvent.ThreadId!.Value).WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo5 = stoppedEvent5.ReadStopInfo();
        Assert.EndsWith("AnotherClass.cs", stopInfo5.filePath);
        Assert.Equal(TestSet, stopInfo5.line);

        StoppedEvent stoppedEvent6 = await debugProtocolHost.StepOverAsync(stoppedEvent.ThreadId!.Value).WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo6 = stoppedEvent6.ReadStopInfo();
        Assert.EndsWith("AnotherClass.cs", stopInfo6.filePath);
        Assert.Equal(ListMade, stopInfo6.line);

        StoppedEvent stoppedEvent7 = await debugProtocolHost.ContinueAsync().WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo7 = stoppedEvent7.ReadStopInfo();
        Assert.EndsWith("MyClass.cs", stopInfo7.filePath);
        Assert.Equal(StaticCalled, stopInfo7.line);

        // A line whose Step Into goes into code without source.
        await debugProtocolHost.BreakpointsAsync(ListCopied, Debuggees.Source("DebuggableConsoleApp", "Namespace1", "AnotherClass.cs"));
        StoppedEvent stoppedEvent8 = await debugProtocolHost.ContinueAsync().WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo8 = stoppedEvent8.ReadStopInfo();
        Assert.EndsWith("AnotherClass.cs", stopInfo8.filePath);
        Assert.Equal(ListCopied, stopInfo8.line);

        StoppedEvent stoppedEvent9 = await debugProtocolHost.StepInAsync(stoppedEvent.ThreadId!.Value).WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo9 = stoppedEvent9.ReadStopInfo();
        Assert.EndsWith("AnotherClass.cs", stopInfo9.filePath);
        Assert.Equal(Returned, stopInfo9.line);

        List<int> threadIds = [first.ThreadId!.Value, steppedOn.ThreadId!.Value, stoppedEvent.ThreadId!.Value, stoppedEvent2.ThreadId!.Value, stoppedEvent3.ThreadId!.Value, stoppedEvent4.ThreadId!.Value, stoppedEvent5.ThreadId!.Value, stoppedEvent6.ThreadId!.Value, stoppedEvent7.ThreadId!.Value, stoppedEvent8.ThreadId!.Value, stoppedEvent9.ThreadId!.Value];
        Assert.Single(threadIds.Distinct());
    }

    /// <summary>Just My Code off: a step over onto a line with a breakpoint stops there once, and the next goes on to the
    /// line after; a breakpoint on a multi-line switch expression is stopped at; and Step Into a module without symbols
    /// stops in its decompiled source.</summary>
    private async Task A_step_onto_a_breakpoints_line_stops_once_a_switch_expression_is_stopped_in_and_a_step_into_code_without_symbols_shows_it_decompiled(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        string cache = TestFolders.Create("symbols");

        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build, cache);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync(false)
            .WaitForInitializedEvent();
        string program = Debuggees.Source("DebuggableConsoleApp", "Program.cs");
        await debugProtocolHost
            .BreakpointsAsync([MyMethodCalled, NoMembersCalled], program)
            .ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo = stoppedEvent.ReadStopInfo();
        Assert.EndsWith("Program.cs", stopInfo.filePath);
        Assert.Equal(MyMethodCalled, stopInfo.line);

        StoppedEvent stoppedEvent2 = await debugProtocolHost.StepOverAsync(stoppedEvent.ThreadId!.Value).WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo2 = stoppedEvent2.ReadStopInfo();
        Assert.EndsWith("Program.cs", stopInfo2.filePath);
        Assert.Equal(NoMembersCalled, stopInfo2.line);

        StoppedEvent stoppedEvent3 = await debugProtocolHost.StepOverAsync(stoppedEvent.ThreadId!.Value).WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo3 = stoppedEvent3.ReadStopInfo();
        Assert.EndsWith("Program.cs", stopInfo3.filePath);
        Assert.Equal(HitConditionCalled, stopInfo3.line);

        await debugProtocolHost
            .ClearBreakpointsAsync(program)
            .BreakpointsAsync([Operated, Switched], Debuggees.Source("DebuggableConsoleApp", "MultilineSwitchInMethodCall.cs"));
        StoppedEvent switched = await debugProtocolHost.ContinueAsync().WaitForStoppedEvent();
        Assert.EndsWith("MultilineSwitchInMethodCall.cs", switched.ReadStopInfo().filePath);
        Assert.Equal(Operated, switched.ReadStopInfo().line);
        switched = await debugProtocolHost.ContinueAsync().WaitForStoppedEvent();
        Assert.EndsWith("MultilineSwitchInMethodCall.cs", switched.ReadStopInfo().filePath);
        Assert.Equal(Switched, switched.ReadStopInfo().line);

        // Console.WriteLine ships no symbols.
        await debugProtocolHost
            .ClearBreakpointsAsync(Debuggees.Source("DebuggableConsoleApp", "MultilineSwitchInMethodCall.cs"))
            .BreakpointsAsync(LogWritten);
        StoppedEvent logged = await debugProtocolHost.ContinueAsync().WaitForStoppedEvent();
        Assert.EndsWith("MyClass.cs", logged.ReadStopInfo().filePath);
        Assert.Equal(LogWritten, logged.ReadStopInfo().line);
        StoppedEvent decompiled = await debugProtocolHost.StepInAsync(logged.ThreadId!.Value).WaitForStoppedEvent();
        Assert.EndsWith("Console.cs", decompiled.ReadStopInfo().filePath);
        DapStackFrame library = await debugProtocolHost.TopFrameAsync(decompiled.ThreadId!.Value);
        if (build != DebuggeeBuild.Dotnet)
        {
            // A step into .NET Framework's stops first at the getter it calls, Console.Out's, not at its own first line.
            IReadOnlyList<DapStackFrame> stack = (await debugProtocolHost.StackTraceAsync(decompiled.ThreadId!.Value, null)).StackFrames;
            Assert.True(stack.Take(2).Any(frame => frame.Name.StartsWith("mscorlib.dll!System.Console.WriteLine(", StringComparison.Ordinal)),
                $"The step into Console.WriteLine stopped outside it: {string.Join(" < ", stack.Select(frame => frame.Name))}");
            return;
        }
        string console = library.DecompiledSourceInfo?.Assembly.AssemblyPath
            ?? throw new InvalidOperationException("The decompiled stop's frame names no assembly");
        int first = FirstLineOfWriteLine(cache, console);
        Assert.True(decompiled.ReadStopInfo().line == first, $"The step into Console.WriteLine stopped at line {decompiled.ReadStopInfo().line} in {library.Name}, not at its first, {first}");
    }

    /// <summary>The first line of Console.WriteLine(string) in the symbols decompiled into the cache for the assembly
    /// at that path that holds it: where a step into it stops, wherever its runtime's code and the decompiler put it.</summary>
    private static int FirstLineOfWriteLine(string cache, string console)
    {
        int token;
        using (PEReader image = new(File.OpenRead(console)))
        {
            MetadataReader reader = image.GetMetadataReader();
            // A static method taking one string and returning nothing.
            byte[] signature = [0x00, 0x01, 0x01, 0x0E];
            token = MetadataTokens.GetToken(Assert.Single(reader.MethodDefinitions, handle => reader.GetMethodDefinition(handle) is var method
                && reader.GetString(method.Name) == "WriteLine" && reader.GetString(reader.GetTypeDefinition(method.GetDeclaringType()).Name) == "Console"
                && reader.GetBlobBytes(method.Signature).AsSpan().SequenceEqual(signature)));
        }
        string pdb = Assert.Single(Directory.EnumerateFiles(Path.Combine(cache, Path.GetFileNameWithoutExtension(console)), "*.pdb", SearchOption.AllDirectories));
        using MetadataReaderProvider symbols = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(pdb));
        MethodDebugInformation written = symbols.GetMetadataReader().GetMethodDebugInformation(MetadataTokens.MethodDefinitionHandle(token).ToDebugInformationHandle());
        return written.GetSequencePoints().First(point => !point.IsHidden).StartLine;
    }

    private async Task A_step_over_goes_on_past_another_threads_breakpoint_whose_condition_is_false()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await StepOverWhileAnotherThreadPasses(host, "step", "step over the call while another thread passes", "a step lost runs on to here",
            new DapSourceBreakpoint(Debuggees.Line(Looping, "passed by another thread"), Condition: "pass < 0"));
        AssertStepEnded(host, await host.WaitForStoppedEvent(), "the call's step ends here");
    }

    private async Task A_step_over_goes_on_past_another_threads_tracepoint_which_logs_meanwhile()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await StepOverWhileAnotherThreadPasses(host, "step", "step over the call while another thread passes", "a step lost runs on to here",
            new DapSourceBreakpoint(Debuggees.Line(Looping, "passed by another thread"), LogMessage: "pass {pass}"));
        await host.WaitForEvent<OutputEvent>(output => output.Output.StartsWith("pass ", StringComparison.Ordinal));
        AssertStepEnded(host, await host.WaitForStoppedEvent(), "the call's step ends here");
    }

    private async Task A_step_over_a_call_goes_on_past_a_breakpoint_inside_it_whose_condition_is_false()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await StepOverWhileAnotherThreadPasses(host, "step", "step over the call while another thread passes", "a step lost runs on to here",
            new DapSourceBreakpoint(Debuggees.Line(Looping, "wait for the other thread"), Condition: "times == 0"));
        AssertStepEnded(host, await host.WaitForStoppedEvent(), "the call's step ends here");
    }

    private async Task A_step_over_an_await_goes_on_past_another_threads_breakpoint_whose_condition_is_false()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await StepOverWhileAnotherThreadPasses(host, "await", "step over the await while another thread passes", "a step over the await lost runs on to here",
            new DapSourceBreakpoint(Debuggees.Line(Looping, "passed by another thread"), Condition: "pass < 0"));
        AssertStepEnded(host, await host.WaitForStoppedEvent(), "the await's step ends here");
    }

    private async Task A_step_over_an_await_stops_at_its_next_line_though_asking_the_builder_which_run_resumed_would_wait_on_a_paused_thread()
    {
        // The debuggee's builder answers which run resumed only once the passing thread has passed again.
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await StepOverWhileAnotherThreadPasses(host, "waiting", "step over the await whose builder waits", "a step over the waiting builder's await lost runs on to here",
            new DapSourceBreakpoint(Debuggees.Line(Looping, "passed by another thread"), Condition: "pass < 0"));
        AssertStepEnded(host, await host.WaitForStoppedEvent(), "the waiting builder's step ends here");
    }

    private async Task A_step_over_an_await_stops_at_its_next_line_though_asking_the_builder_which_run_leaves_would_wait_on_a_paused_thread()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await StepOverWhileAnotherThreadPasses(host, "waiting first", "step over the await whose builder waits", "a step over the waiting builder's await lost runs on to here",
            new DapSourceBreakpoint(Debuggees.Line(Looping, "passed by another thread"), Condition: "pass < 0"));
        AssertStepEnded(host, await host.WaitForStoppedEvent(), "the waiting builder's step ends here");
    }

    /// <summary>A step over an await stops at its next line though its thread's leaving is told only with the step's
    /// end; a step out of a web app's handler, sync or async, or off a handler a managed loop calls, lets the program
    /// run on so later requests never stop where no breakpoint is; a step off a lambda a library calls lands in its
    /// next call or the pipeline's next lambda, and off a getter it calls from the user's code back in that code.</summary>
    [Fact]
    public Task A_step_off_a_handler_or_lambda_a_framework_calls_lets_the_program_run_on_and_an_await_stops_at_its_next_line() => Flow.ApartAllAsync(4, () => new StepTests(testOutputHelper),
        ("a step over an await stops at its next line though the stepping thread leaving at it is told only with its step's end", t => t.A_step_over_an_await_stops_at_its_next_line_though_the_stepping_thread_leaving_at_it_is_told_only_with_its_steps_end()),
        ("a step out of a web app's handler lets the program run on so later requests never stop where its deleted breakpoint was", t => t.A_step_out_of_a_web_apps_handler_lets_the_program_run_on_so_later_requests_never_stop_where_its_deleted_breakpoint_was()),
        ("a step out of a web app's async handler lets the program run on where the framework awaits it", t => t.A_step_out_of_a_web_apps_async_handler_lets_the_program_run_on_where_the_framework_awaits_it()),
        ("a step out of an async handler whose end calls the next on its thread lets the program run on", t => t.A_step_out_of_an_async_handler_whose_end_calls_the_next_on_its_thread_lets_the_program_run_on()),
        ("a step off a handler a managed loop calls lets the program run on so its call for the next input never stops", t => t.A_step_off_a_handler_a_managed_loop_calls_lets_the_program_run_on_so_its_call_for_the_next_input_never_stops()),
        ("a step off a lambda a library calls lands in its next call or the pipeline's next lambda", t => t.A_step_off_a_lambda_a_library_calls_lands_in_its_next_call_or_the_pipelines_next_lambda()),
        ("a step off a getter a library calls from the user's code comes back there as the library returns", t => t.A_step_off_a_getter_a_library_calls_from_the_users_code_comes_back_there_as_the_library_returns()));

    /// <summary>The engine holds the yield back as the runtime once did under load: the thread runs on past it, its step
    /// ending later. This await always suspends, so the yield always comes.</summary>
    private async Task A_step_over_an_await_stops_at_its_next_line_though_the_stepping_thread_leaving_at_it_is_told_only_with_its_steps_end()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper,
            environment: new Dictionary<string, string> { [AdapterEnvironment.LateYieldVariable] = "1" });
        await StepOverWhileAnotherThreadPasses(host, "elsewhere", "step over the await that goes on elsewhere",
            "a step over the await that goes on elsewhere lost runs on to here",
            new DapSourceBreakpoint(Debuggees.Line(Looping, "passed by another thread"), Condition: "pass < 0"));
        AssertStepEnded(host, await host.WaitForStoppedEvent(), "the step over the await that goes on elsewhere ends here");
        Assert.True(host.EngineLog().Contains("Held back: the yield", StringComparison.Ordinal),
            "The engine never held the stepping thread's yield back, so the step was never told of it late");
    }

    private async Task A_step_over_an_await_whose_method_goes_on_on_another_thread_shows_what_the_statement_called_there_returned()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await StepOverWhileAnotherThreadPasses(host, "elsewhere", "step over the await that goes on elsewhere",
            "a step over the await that goes on elsewhere lost runs on to here",
            new DapSourceBreakpoint(Debuggees.Line(Looping, "passed by another thread"), Condition: "pass < 0"));
        StoppedEvent stepped = await host.WaitForStoppedEvent();
        AssertStepEnded(host, stepped, "the step over the await that goes on elsewhere ends here");
        Assert.True((await host.LocalsAsync(stepped)).Any(v => (v.Name, v.Value) == ("Say() returned", "\"said elsewhere\"")),
            "Variables leaves out what the statement's call after the await returned, on the thread the method went on on");
    }

    private async Task A_step_on_one_thread_and_another_threads_breakpoint_hit_as_it_ends_both_stop()
    {
        // Each turn the step's end and the racing thread's hit come together, either first.
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        (int letGo, int stepped, int passed) = RaceLines;
        StoppedEvent stop = await LaunchRace(host, [new DapSourceBreakpoint(letGo), new DapSourceBreakpoint(passed)]);
        int stepping = stop.ThreadId!.Value;
        int both = 0;
        for (int turn = 1; turn <= RaceTurns; turn++)
        {
            Assert.Equal((StopReasons.Breakpoint, letGo, stepping), (stop.Reason, stop.Line, stop.ThreadId));
            List<StoppedEvent> stops = [await host.StepOverAsync(stepping).WaitForStoppedEvent()];
            while ((stop = await host.ContinueAsync().WaitForStoppedEvent()).Line != letGo)
            {
                stops.Add(stop);
            }
            string seen = string.Join(", ", stops.Select(s => $"{s.Reason} at line {s.Line} on thread {s.ThreadId}"));
            Assert.True(stops.Count(s => (s.Reason, s.Line) == (StopReasons.Breakpoint, passed)) == 1,
                $"Turn {turn}: the racing thread's breakpoint was passed over as the step ended on the other thread; the stops were {seen}");
            bool stepStopped = stops.Any(s => (s.Reason, s.Line, s.ThreadId) == (StopReasons.Step, stepped, stepping));
            Assert.True(stops[0].Line == passed || stepStopped,
                $"Turn {turn}: the step was lost to the racing thread's breakpoint that stopped after it ended; the stops were {seen}");
            Assert.True(!stepStopped || stops[0].Reason == StopReasons.Step,
                $"Turn {turn}: the racing thread's breakpoint stopped before the step that had already ended; the stops were {seen}");
            both += stepStopped ? 1 : 0;
        }
        testOutputHelper.WriteLine($"Both stops were seen in {both} of {RaceTurns} turns");
    }

    private async Task A_step_that_ends_while_another_threads_exception_breakpoint_tries_its_condition_stops_once_the_condition_is_tried()
    {
        Assert.SkipWhen(UnderRosetta, "Rosetta loses the runtime's signal to a thread that takes a trap as it comes, so the stepping thread, once a "
            + "step's trap met one, can never be stopped while it waits in managed code for the racing thread, whose exception never comes");
        // Each turn the racing thread's exception finds its handler before, as or after the step ends.
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        (int letGo, int stepped, _) = RaceLines;
        DapExceptionOptions raced = new([new DapExceptionPathSegment(["CLR"]), new DapExceptionPathSegment(["RaceException"])], DapBreakModes.Always)
        {
            Condition = "$exception.Message.Length < 0",
        };
        StoppedEvent stop = await LaunchRace(host, [new DapSourceBreakpoint(letGo)], raced);
        int stepping = stop.ThreadId!.Value;
        for (int turn = 1; turn <= ThrowingTurns; turn++)
        {
            Assert.Equal((StopReasons.Breakpoint, letGo, stepping), (stop.Reason, stop.Line, stop.ThreadId));
            StoppedEvent step = await host.StepOverAsync(stepping).WaitForStoppedEvent();
            Assert.True((step.Reason, step.Line, step.ThreadId) == (StopReasons.Step, stepped, stepping),
                $"Turn {turn}: the step over the call stopped for {step.Reason} at line {step.Line} on thread {step.ThreadId}, not at line {stepped}");
            stop = await host.ContinueAsync().WaitForStoppedEvent();
            Assert.True(stop.Line == letGo,
                $"Turn {turn}: the racing thread's exception stopped the program ({stop.Reason} at line {stop.Line} on thread {stop.ThreadId}), its "
                + "condition never holding: it could not be tried, the step's end having stopped the program while its getter ran");
        }
    }

    /// <summary>A web app stopped at its handler's breakpoint, stepped over and the breakpoint deleted: the steps through the
    /// rest of the handler end as it returns to the framework that called it, with none of the user's code below it to go
    /// back to, and the program runs on, the same handler asked again and again never stopping where the deleted breakpoint
    /// was, nor anywhere else, until the program ends (#1891).</summary>
    private Task A_step_out_of_a_web_apps_handler_lets_the_program_run_on_so_later_requests_never_stop_where_its_deleted_breakpoint_was() =>
        StepOutOfHandler(MinimalApi, [], "int handled = n + 1;", "return Results.Ok(handled);", "handled 20 requests");

    /// <summary>The same of an async handler stopped after its await: its step out goes to where the framework awaits it,
    /// none of it the user's, and the program runs on (#1891).</summary>
    private Task A_step_out_of_a_web_apps_async_handler_lets_the_program_run_on_where_the_framework_awaits_it() =>
        StepOutOfHandler(MinimalApi, [], "int twice = n * 2;", "return Results.Ok(twice);", "handled 20 requests");

    /// <summary>The same where the code awaiting the async handler, not the user's, goes on as the handler ends, on its
    /// thread above its frame, and calls the next handler there at once, as a web app's next request is taken in when it
    /// came before the last was answered: the step ends as that code takes over, never in the next handler, the ended
    /// one's frame below holding none of the user's code still to run (#1990).</summary>
    private Task A_step_out_of_an_async_handler_whose_end_calls_the_next_on_its_thread_lets_the_program_run_on() =>
        StepOutOfHandler(Looping, ["dispatch"], "the dispatched handler goes on after its await", "the dispatched handler returns", "dispatched 20 handlers");

    /// <summary>A program whose loop, code that is not the user's, waits for each line of input and hands it through frames
    /// of its own to the user's handler, as a window's loop in managed code hands it a click, stopped in the handler, its
    /// breakpoint deleted and stepped off its end: the step ends there and the program runs on, the handler's calls for the
    /// lines after never stopping, though the user's code that started the loop is below it (#1899).</summary>
    private async Task A_step_off_a_handler_a_managed_loop_calls_lets_the_program_run_on_so_its_call_for_the_next_input_never_stops()
    {
        string source = Debuggees.Source(Cases, "Program.cs");
        int counted = Debuggees.Line(Cases, "handled++;");
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program(Cases), stopAtEntry: false, justMyCode: true, arguments: ["dispatches"]).WaitForInitializedEvent();
        await host.BreakpointsAsync([counted], source).ConfigurationDoneAsync();
        await host.RequestAsync(DapCommands.Input, new InputArguments("one\n"));
        StoppedEvent hit = await host.WaitForStoppedEvent();
        Assert.Equal((StopReasons.Breakpoint, counted), (hit.Reason, hit.ReadStopInfo().line));
        int thread = hit.ThreadId!.Value;
        await host.ClearBreakpointsAsync(source);
        StoppedEvent closing = await host.StepOverAsync(thread).WaitForStoppedEvent();
        closing = closing.ReadStopInfo().line == counted + 1 ? await host.StepOverAsync(thread).WaitForStoppedEvent() : closing;
        Assert.Equal((StopReasons.Step, counted + 2), (closing.Reason, closing.ReadStopInfo().line));

        await host.RequestAsync(DapCommands.Input, new InputArguments("two\nthree\n", Close: true));
        (StoppedEvent? after, string written) = await host.StepOverAsync(thread).WaitForStopOrEnd();
        Assert.True(after is null, $"Stepped off the handler with its breakpoint deleted, the program stopped again for {after?.Reason} at line "
            + $"{after?.ReadStopInfo().line}, the handler's call for the next line, where it should have run on to its end. The engine's account:\n{StepAccount(host.EngineLog())}");
        Assert.Contains("handled 3 lines", written, StringComparison.Ordinal);
        Assert.True(host.EngineLog().Contains("a later turn of what called its frame", StringComparison.Ordinal),
            $"The program ended, but not because the step told the handler's next call from its own:\n{StepAccount(host.EngineLog())}");
    }

    /// <summary>Lambdas a library calls one after another: a step off ForEach's lambda lands in its next call, and a step off
    /// a LINQ pipeline's lambda in the next lambda the pipeline calls, whether the iterator that called the one stepped off
    /// calls it, an iterator below, or one the pipeline calls anew for the next element; and off the pipeline's last
    /// lambda, back in the foreach that reads it (#1899).</summary>
    private async Task A_step_off_a_lambda_a_library_calls_lands_in_its_next_call_or_the_pipelines_next_lambda()
    {
        string source = Debuggees.Source(Cases, "Program.cs");
        int each = Debuggees.Line(Cases, "Console.WriteLine($\"each {value}\");");
        int selected = Debuggees.Line(Cases, "return selected * 10;");
        int filtered = Debuggees.Line(Cases, "return filtered > 10;");
        int tested = Debuggees.Line(Cases, "return tested != 2;");
        int mapped = Debuggees.Line(Cases, "return mapped + 1;");
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program(Cases), stopAtEntry: false, justMyCode: true, arguments: ["turns"]).WaitForInitializedEvent();
        await host.BreakpointsAsync([each], source).ConfigurationDoneAsync();
        int thread = (await host.WaitForStoppedEvent()).ThreadId!.Value;
        await host.ClearBreakpointsAsync(source);

        await StepOff(each, each, "value", "2", "ForEach's next call");
        await host.BreakpointsAsync([selected], source);
        await host.ContinueAsync().WaitForStoppedEvent();
        await host.ClearBreakpointsAsync(source);
        await StepOff(selected, filtered, "filtered", "10", "the Where lambda the iterator below calls");
        await StepOff(filtered, selected, "selected", "2", "the Select lambda the Where iterator calls anew for the next element");
        await host.BreakpointsAsync([tested], source);
        await host.ContinueAsync().WaitForStoppedEvent();
        await host.ClearBreakpointsAsync(source);
        await StepOff(tested, mapped, "mapped", "1", "the Select lambda the same iterator calls");
        await StepOff(mapped, 0, null, null, "the foreach reading the pipeline");
        (StoppedEvent? after, string written) = await host.ContinueAsync().WaitForStopOrEnd();
        Assert.True(after is null && written.Contains("kept 2", StringComparison.Ordinal), $"The program did not run on to its end: {written}");

        // From the lambda's brace or line to its closing brace, then off it: into a lambda, a value read, or Turns.Run.
        async Task StepOff(int line, int landing, string? name, string? value, string where)
        {
            StoppedEvent closing = await host.StepOverAsync(thread).WaitForStoppedEvent();
            closing = closing.ReadStopInfo().line == line ? await host.StepOverAsync(thread).WaitForStoppedEvent() : closing;
            Assert.Equal((StopReasons.Step, line + 1), (closing.Reason, closing.ReadStopInfo().line));
            StoppedEvent landed = await host.StepOverAsync(thread).WaitForStoppedEvent();
            int stop = landed.ReadStopInfo().line;
            DapStackFrame top = await host.TopFrameAsync(thread);
            string read = name is null ? top.Name : (await host.EvaluateAsync(top.Id, name)).Result;
            Assert.True(landed.Reason == StopReasons.Step && (landing == 0 ? read.Contains("Turns.Run", StringComparison.Ordinal) : (stop == landing || stop == landing - 1) && read == value),
                $"A step off the lambda at line {line} should have landed in {where}{(landing == 0 ? "" : $" at line {landing}, {name} reading {value}")}; "
                + $"it stopped for {landed.Reason} at line {stop} in {top.Name}{(name is null ? "" : $", {name} reading {read}")}. The engine's account:\n{StepAccount(host.EngineLog())}");
        }
    }

    /// <summary>A record's getter a library's walk calls from the user's code, stepped into from there and stepped off by
    /// Step Into, then by Step Over: each comes back to that code as the walk returns, as a step out does, listing what the
    /// walk returned, never lost to the walk's call of the next getter, which runs on as a later turn of what called the
    /// first would from a getter stopped at by a breakpoint (#2681).</summary>
    private async Task A_step_off_a_getter_a_library_calls_from_the_users_code_comes_back_there_as_the_library_returns()
    {
        string source = Debuggees.Source(Cases, "Program.cs");
        int written = Debuggees.Line(Cases, "string written = Walker.Write(order);");
        int getter = Debuggees.Line(Cases, "public sealed record Order(string Id, int Count)");
        foreach ((string off, Func<DebugSession, int, Task<DebugSession>> step) in new (string, Func<DebugSession, int, Task<DebugSession>>)[]
        {
            ("Step Into", (host, thread) => host.StepInAsync(thread)),
            ("Step Over", (host, thread) => host.StepOverAsync(thread)),
        })
        {
            await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
            await host.InitializeAsync().LaunchAsync(Debuggees.Program(Cases), stopAtEntry: false, justMyCode: true, arguments: ["walks"]).WaitForInitializedEvent();
            await host.BreakpointsAsync([written], source).ConfigurationDoneAsync();
            int thread = (await host.WaitForStoppedEvent()).ThreadId!.Value;
            await host.ClearBreakpointsAsync(source);
            StoppedEvent into = await host.StepInAsync(thread).WaitForStoppedEvent();
            Assert.Equal((StopReasons.Step, getter), (into.Reason, into.ReadStopInfo().line));

            (StoppedEvent? back, string output) = await step(host, thread).WaitForStopOrEnd();
            Assert.True(back is { Reason: StopReasons.Step } && back.ReadStopInfo().line == written,
                $"{off} off the getter stepped into from Walks.Run {(back is null ? $"ran the program to its end:\n{output}" : $"stopped for {back.Reason} at line {back.ReadStopInfo().line}")}, "
                + $"where it should have come back to Run at line {written} as the walk returned. The engine's account:\n{StepAccount(host.EngineLog())}");
            DapVariable returned = (await host.LocalsAsync(back!))[0];
            Assert.Equal(("Write() returned", "\"A-1,6\""), (returned.Name, returned.Value));
            (StoppedEvent? after, string rest) = await host.ContinueAsync().WaitForStopOrEnd();
            Assert.True(after is null && rest.Contains("walked A-1,6", StringComparison.Ordinal), $"Let go after {off}, the program did not run on to its end: {rest}");
        }
    }

    private const string Cases = "PassengerCases";

    private const string MinimalApi = "MinimalApiApp";

    /// <summary>A program run with its arguments stopped at a handler's line by a breakpoint, stepped over to its return and
    /// the breakpoint deleted, then stepped on until the handler is left: no stop comes after, and the program goes on to
    /// write <paramref name="ended"/>.</summary>
    private async Task StepOutOfHandler(string debuggee, string[] args, string from, string returns, string ended)
    {
        string source = Debuggees.Source(debuggee, "Program.cs");
        int stopped = Debuggees.Line(debuggee, from);
        int returned = Debuggees.Line(debuggee, returns);
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program(debuggee), stopAtEntry: false, justMyCode: true, arguments: args).WaitForInitializedEvent();
        await host.BreakpointsAsync([stopped], source).ConfigurationDoneAsync();
        StoppedEvent hit = await host.WaitForStoppedEvent();
        Assert.Equal((StopReasons.Breakpoint, stopped), (hit.Reason, hit.ReadStopInfo().line));
        int thread = hit.ThreadId!.Value;
        StoppedEvent stepped = await host.StepOverAsync(thread).WaitForStoppedEvent();
        Assert.Equal((StopReasons.Step, returned), (stepped.Reason, stepped.ReadStopInfo().line));
        await host.ClearBreakpointsAsync(source);

        (StoppedEvent? after, string written) = await host.StepOverAsync(thread).WaitForStopOrEnd();
        if (after is { } closing && closing.ReadStopInfo().line == returned + 1)
        {
            // The handler's closing brace, its last stop.
            (after, written) = await host.StepOverAsync(closing.ThreadId!.Value).WaitForStopOrEnd();
        }
        Assert.True(after is null, $"Stepped out of the handler with its breakpoint deleted, the program stopped again for {after?.Reason} at line "
            + $"{after?.ReadStopInfo().line} on thread {after?.ThreadId}, where it should have run on to its end. The engine's account:\n{StepAccount(host.EngineLog())}");
        Assert.Contains(ended, written, StringComparison.Ordinal);
        Assert.True(host.EngineLog().Contains("ends as its frame returns to code that is not the user's", StringComparison.Ordinal),
            $"The program ended, but not because the step ended as the handler returned:\n{StepAccount(host.EngineLog())}");
    }

    /// <summary>x64 .NET under Rosetta on an Arm Mac, where a thread that takes a trap (a breakpoint, a single step) as the
    /// runtime's activation signal reaches it never receives that signal, nor any after it; the runtime sends a thread no
    /// other while one is unanswered, so it can no longer stop that thread in managed code.</summary>
    private static bool UnderRosetta => OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.X64
        && RuntimeInformation.OSArchitecture == Architecture.Arm64;

    /// <summary>How many times a race between a step's end and another thread's breakpoint is run: each turn goes either way.</summary>
    private const int RaceTurns = 30;

    /// <summary>The throwing race's turns: its forty lengths of wait twice over, so the exception's handler is found before,
    /// as and after the step ends.</summary>
    private const int ThrowingTurns = 80;

    /// <summary>LoopingConsoleApp's lines in its race: where the stepping thread lets the racing one go, where the step over
    /// that ends, and the line the racing thread passes once let go.</summary>
    private static (int LetGo, int Stepped, int Passed) RaceLines => (Debuggees.Line(Looping, "step over the call that lets the racing thread go"),
        Debuggees.Line(Looping, "the step over the call that lets it go ends here"), Debuggees.Line(Looping, "passed by the racing thread"));

    /// <summary>LoopingConsoleApp launched racing with the breakpoints given, and throwing with the exception breakpoint when
    /// one is given; its first stop, the stepping thread at the line where it lets the racing thread go.</summary>
    private static async Task<StoppedEvent> LaunchRace(DebugSession host, List<DapSourceBreakpoint> breakpoints, DapExceptionOptions? exceptions = null)
    {
        string program = Debuggees.Program(Looping);
        await host.InitializeAsync().RequestAsync(DapCommands.Launch, new LaunchArguments
        {
            Program = program,
            Args = exceptions is null ? ["race"] : ["race", "throws"],
            Cwd = Path.GetDirectoryName(program),
            Console = ConsoleKinds.InternalConsole,
            JustMyCode = true,
            StopAtEntry = false,
        });
        await host.WaitForInitializedEvent();
        if (exceptions is not null)
        {
            await host.RequestAsync(DapCommands.SetExceptionBreakpoints, new SetExceptionBreakpointsArguments([], ExceptionOptions: [exceptions]));
        }
        await host.BreakpointsAsync(Debuggees.Source(Looping, "Program.cs"), breakpoints).ConfigurationDoneAsync();
        return await host.WaitForStoppedEvent();
    }

    /// <summary>LoopingConsoleApp launched in a mode (its arguments, by spaces) where its first thread waits for a second to
    /// pass a line, stopped on the line that waits and stepping over it, with the other breakpoint given and one where a
    /// step lost runs on to.</summary>
    private static async Task StepOverWhileAnotherThreadPasses(DebugSession host, string mode, string from, string runsOnTo, DapSourceBreakpoint other)
    {
        string program = Debuggees.Program(Looping);
        await host.InitializeAsync().RequestAsync(DapCommands.Launch, new LaunchArguments
        {
            Program = program,
            Args = [.. mode.Split(' ')],
            Cwd = Path.GetDirectoryName(program),
            Console = ConsoleKinds.InternalConsole,
            JustMyCode = true,
            StopAtEntry = false,
        });
        await host.WaitForInitializedEvent();
        await host.BreakpointsAsync(Debuggees.Source(Looping, "Program.cs"),
            [new DapSourceBreakpoint(Debuggees.Line(Looping, from)), other, new DapSourceBreakpoint(Debuggees.Line(Looping, runsOnTo))])
            .ConfigurationDoneAsync();
        StoppedEvent stopped = await host.WaitForStoppedEvent();
        Assert.Equal(Debuggees.Line(Looping, from), stopped.Line);
        await host.StepOverAsync(stopped.ThreadId!.Value);
    }

    private static void AssertStepEnded(DebugSession host, StoppedEvent stepped, string at)
    {
        int line = Debuggees.Line(Looping, at);
        if (stepped.Reason == StopReasons.Step && stepped.Line == line)
        {
            return;
        }
        Assert.Fail($"The step was lost to a breakpoint that did not stop, and the program ran on: it stopped for {stepped.Reason} at line {stepped.Line}, where the step would have stopped at line {line}. "
            + $"The engine's account of the step, the other thread's false conditions left out:\n{StepAccount(host.EngineLog())}");
    }

    /// <summary>The engine's log from the step's request on, without the breakpoint hits whose condition was false (each an
    /// event and its verdict), which come by the hundred: what the step's threads, steppers and breakpoints did.</summary>
    private static string StepAccount(string log)
    {
        string[] lines = log.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        int from = Array.FindLastIndex(lines, l => l.Contains("StepOver on thread", StringComparison.Ordinal));
        List<string> kept = [];
        foreach (string line in lines[Math.Max(from, 0)..])
        {
            if (line.Contains("condition not met", StringComparison.Ordinal))
            {
                if (kept.Count > 0 && kept[^1].Contains("Event: Breakpoint", StringComparison.Ordinal))
                {
                    kept.RemoveAt(kept.Count - 1);
                }
                continue;
            }
            kept.Add(line.TrimEnd());
        }
        return string.Join("\n", kept.TakeLast(80));
    }
}
