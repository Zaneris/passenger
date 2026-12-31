using System.Diagnostics;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

// Its stops read the exception's text by an evaluation the engine holds to 5 s, which a loaded machine can outrun; CI runs it alone.
[Collection(ProcessAlone.Name)]
public class ExceptionTests(ITestOutputHelper testOutputHelper)
{
    private static readonly int LoopHead = Debuggees.Line("DebuggableConsoleApp", "myLambdaClass.Test();");
    private static readonly int ExceptionsCalled = Debuggees.Line("DebuggableConsoleApp", "Exceptions.Test(exceptionToThrow);");
    private static readonly int AfterThrow = ExceptionsCalled + 1;
    private static readonly int Thrown = Debuggees.Line("DebuggableConsoleApp", "Exceptions.cs", "throw new InvalidOperationException(\"Test exception\");");
    private static readonly int AfterThrown = Debuggees.Line("DebuggableConsoleApp", "Exceptions.cs", "else if (exceptionToThrow is ExceptionToThrow.ExternalCode)");
    private static readonly int Parsed = Debuggees.Line("DebuggableConsoleApp", "Exceptions.cs", "int myInt = int.Parse(\"x\");");
    private static readonly int Caught = Debuggees.Line("DebuggableConsoleApp", "Exceptions.cs", "catch (Exception e)");
    private static readonly int Tested = Debuggees.Line("DebuggableConsoleApp", "Exceptions.cs", "if (exceptionToThrow is ExceptionToThrow.Normal)");

    /// <summary>At an exception's stop the exception is listed with the locals and evaluates and the next statement is
    /// refused saying why; one thrown in code not the program's stops with no source under Just My Code; each
    /// exception filter and condition stops at the exceptions it names alone; with Just My Code off all exceptions
    /// stop at one handled within external code.</summary>
    [Fact]
    public Task An_exception_stops_where_its_breakpoint_and_Just_My_Code_say_and_is_listed_at_its_stop() => Flow.ApartAllAsync(3, () => new ExceptionTests(testOutputHelper),
        ("at an exception's stop the exception is listed with the locals and evaluates and the next statement is refused saying why", t => t.At_an_exceptions_stop_the_exception_is_listed_with_the_locals_and_evaluates_and_the_next_statement_is_refused_saying_why(true)),
        ("an exception thrown in code not the program's own stops with no source under Just My Code", t => t.An_exception_thrown_in_code_not_the_programs_own_stops_with_no_source_under_Just_My_Code()),
        ("each exception filter and condition stops at the exceptions it names and at no other", t => t.Each_exception_filter_and_condition_stops_at_the_exceptions_it_names_and_at_no_other()),
        ("with just my code off all exceptions stop at one handled within external code", t => t.With_just_my_code_off_all_exceptions_stop_at_one_handled_within_external_code()));

    /// <summary>The same of the program built for .NET Framework, whose own code gives an exception's trace and text.</summary>
    [Fact]
    public Task An_exception_in_a_NET_Framework_program_stops_where_its_breakpoint_says_and_is_listed_at_its_stop() => Flow.ApartAllAsync(2, () => new ExceptionTests(testOutputHelper), Debuggees.OnNetFramework<ExceptionTests>(
        ("at an exception's stop the exception is listed with the locals and evaluates and the next statement is refused saying why", (t, build) => t.At_an_exceptions_stop_the_exception_is_listed_with_the_locals_and_evaluates_and_the_next_statement_is_refused_saying_why(false, build)),
        ("each exception filter and condition stops at the exceptions it names and at no other", (t, build) => t.Each_exception_filter_and_condition_stops_at_the_exceptions_it_names_and_at_no_other(build)),
        ("with just my code off all exceptions stop at one handled within external code", (t, build) => t.With_just_my_code_off_all_exceptions_stop_at_one_handled_within_external_code(build))));

    /// <summary>A program recorded that throws and catches a thousand times, ten thousand calls between (PassengerCases' Throws): none of
    /// its exceptions has the recording read, however many calls it made, which held it for seconds at each. The stop after them
    /// reads it once, no more of it made moments than are kept, each exception's among the calls where it came: the last round's
    /// call, its throw in that call and its catch in Run, after the round's calls.</summary>
    [Fact]
    public async Task A_recorded_program_that_throws_often_is_held_for_no_reading_of_its_calls_until_it_stops()
    {
        const string Read = "Recording read: ";
        int written = Debuggees.Line("PassengerCases", "Throws.cs", "Console.WriteLine($\"threw {sum}\");");
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["throws"], environment: Debuggees.Recorded(Debuggees.Program("PassengerCases"))).WaitForInitializedEvent();
        await host.RequestAsync(DapCommands.Record, new RecordArguments(true, 0));
        await host.BreakpointsAsync(written, Debuggees.Source("PassengerCases", "Throws.cs")).ConfigurationDoneAsync();
        StoppedEvent stop = await host.WaitForStoppedEvent();
        TimelineResponse timeline = await host.RequestAsync<TimelineResponse>(DapCommands.Timeline, new TimelineArguments(stop.ThreadId));

        // Each reading's records, those of them made moments and the events among them.
        int[][] reads = [.. host.EngineLog().Split('\n').Where(line => line.Contains(Read, StringComparison.Ordinal))
            .Select(line => System.Text.RegularExpressions.Regex.Matches(line[line.IndexOf(Read, StringComparison.Ordinal)..], "[0-9]+").Select(number => int.Parse(number.Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray())];
        int kept = timeline.Moments.Count;
        Assert.True(reads.Sum(read => read[1]) <= 10_000 && reads.Sum(read => read[2]) == 2_000 && reads.Count(read => read[0] > 0) <= 2,
            $"The recording was read {reads.Length} times, {string.Join("; ", reads.Take(20).Select(read => $"{read[0]} records, {read[1]} made moments, {read[2]} events"))}, where a thousand throws and catches wait for the stop's one");
        DapMoment[] last = [.. timeline.Moments.TakeLast(3)];
        Assert.True(kept <= 10_000 && last.Select(moment => moment.Kind).SequenceEqual([DapMomentKinds.Call, DapMomentKinds.Thrown, DapMomentKinds.Caught])
            && last[0].Said.Format == "Fail(999)" && (last[1].Depth, last[2].Depth) == (last[0].Depth + 1, last[0].Depth),
            $"The last of {kept} moments are {string.Join(", ", last.Select(moment => $"{moment.Kind} {moment.Said.Format} at depth {moment.Depth}"))}, where Fail was called with 999, threw and was caught");
        // Numbered in turn, those let go between left out, from the first call kept: the ring let go of every call before it.
        DapMoment[] told = [.. timeline.Moments.SkipWhile(moment => moment.Kind != DapMomentKinds.Call)];
        (DapMoment Before, DapMoment At)[] pairs = [.. told.Zip(told.Skip(1))];
        Assert.True(pairs.Length > 0 && pairs.All(pair => pair.Before.Index < pair.At.Index)
            && pairs.All(pair => pair.At.Kind != DapMomentKinds.Thrown || pair.Before.Index < pair.At.Index - 1 || pair.Before.Said.Format.StartsWith("Fail(", StringComparison.Ordinal)),
            "a throw stands elsewhere in the recording than right after the call that threw");
    }

    /// <summary>On the .NET the program targets and on the newest, whose runtime leaves its exception dispatch among the
    /// stop's frames: the stop is in the frame that threw, with its locals.</summary>
    private async Task At_an_exceptions_stop_the_exception_is_listed_with_the_locals_and_evaluates_and_the_next_statement_is_refused_saying_why(bool newestRuntime, DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build, programEnvironment: newestRuntime ? Debuggees.NewestRuntime : null);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync()
            .WaitForInitializedEvent();
        await debugProtocolHost.RequestAsync(DapCommands.SetExceptionBreakpoints, new SetExceptionBreakpointsArguments([], [new(DapExceptionFilters.All), new(DapExceptionFilters.UserUnhandled)]));
        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "Exceptions.cs");
        await debugProtocolHost
            .BreakpointsAsync([LoopHead], Debuggees.Source("DebuggableConsoleApp", "Program.cs"))
            .ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo = stoppedEvent.ReadStopInfo();
        Assert.EndsWith("Program.cs", stopInfo.filePath);
        Assert.Equal(LoopHead, stopInfo.line);

        // set 'ExceptionToThrow' to .Normal - we do not want other tests to stop at the 'exception' stop event, only this one
        StackTraceResponse? stackTraceResponse = await debugProtocolHost.StackTraceAsync(stoppedEvent.ThreadId!.Value);
        EvaluateResponse? evaluateResponse = await debugProtocolHost.EvaluateAsync(stackTraceResponse.StackFrames.First().Id, "exceptionToThrow = ExceptionToThrow.Normal");
        Assert.Equal("Normal", evaluateResponse.Result);

        await debugProtocolHost.ContinueAsync();

        StoppedEvent stoppedEvent2 = await debugProtocolHost.WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo2 = stoppedEvent2.ReadStopInfo();
        Assert.EndsWith("Exceptions.cs", stopInfo2.filePath);
        Assert.Equal(Thrown, stopInfo2.line); // Where the exception is thrown

        StackTraceResponse? stackTraceResponse2 = await debugProtocolHost.StackTraceAsync(stoppedEvent2.ThreadId!.Value);
        ScopesResponse? scopesResponse2 = await debugProtocolHost.ScopesAsync(stackTraceResponse2.StackFrames!.First().Id);

        Assert.Single(scopesResponse2.Scopes);
        DapScope scope = scopesResponse2.Scopes.Single();

        List<DapVariable>? variables = await debugProtocolHost.VariablesAsync(scope.VariablesReference);
        // .NET Framework's own trace names the statement after the throw on x64, with no debugger too.
        int traced = build == DebuggeeBuild.Dotnet ? Thrown
            : int.Parse(variables[0].Value[(variables[0].Value.LastIndexOf(' ') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(traced, Thrown, AfterThrown);
        List<DapVariable> expectedVariables =
        [
            new() { Name = "$exception",  EvaluateName = "$exception",  Value = $"System.InvalidOperationException: Test exception{Environment.NewLine}   at DebuggableConsoleApp.Exceptions.Test(ExceptionToThrow exceptionToThrow) in {breakpointedFilePath}:line {traced}", Type = "System.InvalidOperationException", VariablesReference = 2 },
            new() { Name = "exceptionToThrow", EvaluateName = "exceptionToThrow", Value = "Normal",  Type = "DebuggableConsoleApp.ExceptionToThrow", VariablesReference = 0 },
        ];

        Assert.Equal(expectedVariables.Count, variables.Count);
        variables.ShouldBeEquivalentToDebuggerVariables(expectedVariables);

        EvaluateResponse? evaluateResponse2 = await debugProtocolHost.EvaluateAsync(stackTraceResponse2.StackFrames.First().Id, "$exception");
        Assert.Equal(expectedVariables[0].Value, evaluateResponse2.Result);
        if (newestRuntime)
        {
            Assert.Equal("true", (await debugProtocolHost.EvaluateAsync(stackTraceResponse2.StackFrames.First().Id, Debuggees.RunsOnNewestRuntime)).Result);
        }

        ExceptionInfoResponse expectedExceptionInfoResponse = new ExceptionInfoResponse
        {
            ExceptionId = "CLR/System.InvalidOperationException",
            Description = $"Exception thrown: 'System.InvalidOperationException' in {Debuggees.Module(build)}: 'Test exception'",
            BreakMode = DapBreakModes.Always,
            Code = 0,
            Details = new DapExceptionDetails
            {
                Message = "Test exception",
                TypeName = "InvalidOperationException",
                FullTypeName = "System.InvalidOperationException",
                EvaluateName = "$exception",
                StackTrace = $"   at DebuggableConsoleApp.Exceptions.Test(ExceptionToThrow exceptionToThrow) in {breakpointedFilePath}:line {traced}",
                InnerException = [],
                FormattedDescription = "**System.InvalidOperationException:** 'Test exception'",
                HResult = -2146233079,
                Source = "DebuggableConsoleApp"
            }
        };

        ExceptionInfoResponse exceptionInfoResponse = await debugProtocolHost.RequestAsync<ExceptionInfoResponse>(DapCommands.ExceptionInfo, new ThreadArguments(stoppedEvent2.ThreadId.Value));
        Assert.True(exceptionInfoResponse.DescriptionWords?.Key == nameof(DebuggerWords.ExceptionThrownIn),
            $"The exception's description came as {exceptionInfoResponse.DescriptionWords?.Key ?? "no words"}, not as words the window says in the person's language");
        Assert.Equivalent(expectedExceptionInfoResponse, exceptionInfoResponse with { DescriptionWords = null }, strict: true);

        // The thread cannot go on from another statement while its exception is thrown, said alike whatever runs above its frame.
        GotoTargetsResponse targets = await debugProtocolHost.RequestAsync<GotoTargetsResponse>(DapCommands.GotoTargets,
            new GotoTargetsArguments(new DapSource { Path = breakpointedFilePath }, Tested, null));
        DapException refused = await Assert.ThrowsAsync<DapException>(() =>
            debugProtocolHost.RequestAsync(DapCommands.Goto, new GotoArguments(stoppedEvent2.ThreadId.Value, Assert.Single(targets.Targets).Id)));
        Assert.Contains("the thread is stopped at an exception being thrown", refused.Message, StringComparison.Ordinal);
    }

    private async Task An_exception_thrown_in_code_not_the_programs_own_stops_with_no_source_under_Just_My_Code()
    {
        bool startSuspended = true;
        await using DebugSession debugProtocolHost = DebugSession.ForAttach(testOutputHelper, startSuspended, out Process p2);

        await debugProtocolHost
            .InitializeAsync()
            .AttachAsync(p2.Id, true)
            .WaitForInitializedEvent();
        await debugProtocolHost.RequestAsync(DapCommands.SetExceptionBreakpoints, new SetExceptionBreakpointsArguments([], [new(DapExceptionFilters.All), new(DapExceptionFilters.UserUnhandled)]));
        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "Exceptions.cs");
        await debugProtocolHost
            .BreakpointsAsync([LoopHead], Debuggees.Source("DebuggableConsoleApp", "Program.cs"))
            .ConfigurationDoneAsync()
            .ResumeRuntimeAsync(p2.Id, startSuspended);

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo = stoppedEvent.ReadStopInfo();
        Assert.EndsWith("Program.cs", stopInfo.filePath);
        Assert.Equal(LoopHead, stopInfo.line);

        // set 'ExceptionToThrow' to .ExternalCode - we do not want other tests to stop at the 'exception' stop event, only this one
        StackTraceResponse? stackTraceResponse = await debugProtocolHost.StackTraceAsync(stoppedEvent.ThreadId!.Value);
        EvaluateResponse? evaluateResponse = await debugProtocolHost.EvaluateAsync(stackTraceResponse.StackFrames.First().Id, "exceptionToThrow = ExceptionToThrow.ExternalCode");
        Assert.Equal("ExternalCode", evaluateResponse.Result);

        await debugProtocolHost.ContinueAsync();

        StoppedEvent stoppedEvent2 = await debugProtocolHost.WaitForStoppedEvent();
        Assert.Null(stoppedEvent2.Source);

        StackTraceResponse? stackTraceResponse2 = await debugProtocolHost.StackTraceAsync(stoppedEvent2.ThreadId!.Value, null);
        ScopesResponse? scopesResponse2 = await debugProtocolHost.ScopesAsync(stackTraceResponse2.StackFrames!.First().Id);

        // Numbered on from the frame the first stop gave.
        List<DapStackFrame> expectedStackFrames =
        [
            new() { Id = 2, Column = 0, EndColumn =  null, Line =  0, EndLine =  null, Name = "System.Private.CoreLib.dll!System.Number.ThrowFormatException<char>(ReadOnlySpan<char> value)", Source = null, PresentationHint = FrameHints.Subtle },
            new() { Id = 3, Column = 0, EndColumn =  null, Line =  0, EndLine =  null, Name = "System.Private.CoreLib.dll!System.Int32.Parse(string s)",                 Source = null, PresentationHint = FrameHints.Subtle },
            new() { Id = 4, Column = 5, EndColumn = 32,    Line = Parsed, EndLine = Parsed, Name = "DebuggableConsoleApp.dll!DebuggableConsoleApp.Exceptions.Test(ExceptionToThrow exceptionToThrow)", Source = new DapSource { Name = "Exceptions.cs", SourceReference = 0, Path = breakpointedFilePath, Assembly = "DebuggableConsoleApp" } },
            new() { Id = 5, Column = 4, EndColumn = 38,    Line = ExceptionsCalled, EndLine = ExceptionsCalled, Name = "DebuggableConsoleApp.dll!DebuggableConsoleApp.Program.Main(string[] args)",    Source = new DapSource { Name = "Program.cs",    SourceReference = 0, Path = Debuggees.Source("DebuggableConsoleApp", "Program.cs"), Assembly = "DebuggableConsoleApp" } },
        ];

        Assert.Equal(expectedStackFrames, stackTraceResponse2.StackFrames.WithoutResolution());
        Assert.Single(scopesResponse2.Scopes);
        DapScope scope = scopesResponse2.Scopes.Single();

        string expectedStackTrace = $"   at System.Number.ThrowFormatException[TChar](ReadOnlySpan`1 value){Environment.NewLine}   at System.Int32.Parse(String s){Environment.NewLine}   at DebuggableConsoleApp.Exceptions.Test(ExceptionToThrow exceptionToThrow) in {breakpointedFilePath}:line {Parsed}";
        List<DapVariable> expectedVariables =
        [
            new() { Name = "$exception",  EvaluateName = "$exception",  Value = $"System.FormatException: The input string 'x' was not in a correct format.{Environment.NewLine}{expectedStackTrace}", Type = "System.FormatException", VariablesReference = 2 }
        ];
        List<DapVariable>? variables = await debugProtocolHost.VariablesAsync(scope.VariablesReference);

        Assert.Equal(expectedVariables.Count, variables.Count);
        variables.ShouldBeEquivalentToDebuggerVariables(expectedVariables);

        EvaluateResponse? evaluateResponse2 = await debugProtocolHost.EvaluateAsync(stackTraceResponse2.StackFrames.First().Id, "$exception");
        Assert.Equal(expectedVariables[0].Value, evaluateResponse2.Result);

        ExceptionInfoResponse expectedExceptionInfoResponse = new ExceptionInfoResponse
        {
            ExceptionId = "CLR/System.FormatException",
            Description = "Exception thrown: 'System.FormatException' in System.Private.CoreLib.dll: 'The input string 'x' was not in a correct format.'",
            BreakMode = DapBreakModes.Always,
            Code = 0,
            Details = new DapExceptionDetails
            {
                Message = "The input string 'x' was not in a correct format.",
                TypeName = "FormatException",
                FullTypeName = "System.FormatException",
                EvaluateName = "$exception",
                StackTrace = expectedStackTrace,
                InnerException = [],
                FormattedDescription = "**System.FormatException:** 'The input string 'x' was not in a correct format.'",
                HResult = -2146233033,
                Source = "System.Private.CoreLib"
            }
        };

        ExceptionInfoResponse exceptionInfoResponse = await debugProtocolHost.RequestAsync<ExceptionInfoResponse>(DapCommands.ExceptionInfo, new ThreadArguments(stoppedEvent2.ThreadId.Value));
        Assert.True(exceptionInfoResponse.DescriptionWords?.Key == nameof(DebuggerWords.ExceptionThrownIn),
            $"The exception's description came as {exceptionInfoResponse.DescriptionWords?.Key ?? "no words"}, not as words the window says in the person's language");
        Assert.Equivalent(expectedExceptionInfoResponse, exceptionInfoResponse with { DescriptionWords = null }, strict: true);

        // Now we should land on the catch block
        StoppedEvent stoppedEvent3 = await debugProtocolHost.StepOverAsync(stoppedEvent2.ThreadId!.Value).WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo3 = stoppedEvent3.ReadStopInfo();
        Assert.Equal((breakpointedFilePath, Caught, 3), stopInfo3);
    }

    /// <summary>Each exception filter and condition in turn, then exception breakpoints by where their exceptions are thrown,
    /// in one program with Just My Code on: from the loop's head (no filter set while the loop came round) the filter and the
    /// exception to throw are set, and the program stops at the exception with its type and break mode, or goes on to the
    /// line after the throw without.</summary>
    private async Task Each_exception_filter_and_condition_stops_at_the_exceptions_it_names_and_at_no_other(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession host = await AttachedAfterTheThrow(justMyCode: true, build);
        SetExceptionBreakpointsArguments all = new([DapExceptionFilters.All], []);
        SetExceptionBreakpointsArguments userUnhandled = new([DapExceptionFilters.UserUnhandled], []);
        (string Type, string BreakMode) thrown = ("System.InvalidOperationException", "always");
        (string Type, string BreakMode) unhandled = ("System.InvalidOperationException", "userUnhandled");
        await Round(host, "all exceptions", all, "Normal", thrown);
        await Round(host, "all exceptions, one handled within external code", all, "HandledWithinExternalCode", null);
        await Round(host, "all exceptions, one thrown in external code into the user's", all, "ExternalCode", ("System.FormatException", "always"));
        await Round(host, "user-unhandled exceptions", userUnhandled, "UserUnhandled", unhandled);
        await Round(host, "user-unhandled exceptions, one the user's code handles", userUnhandled, "Normal", null);
        await Round(host, "user-unhandled of its type", Unhandled("System.InvalidOperationException"), "UserUnhandled", unhandled);
        await Round(host, "user-unhandled of another type", Unhandled("System.FormatException"), "UserUnhandled", null);
        await Round(host, "no filter", new SetExceptionBreakpointsArguments([], []), "Normal", null);
        await Round(host, "all of its type", All("System.InvalidOperationException"), "Normal", thrown);
        await Round(host, "all of another type", All("System.FormatException"), "Normal", null);
        await Round(host, "all but another type", All("!System.FormatException"), "Normal", thrown);
        await Round(host, "all but its type", All("!System.InvalidOperationException"), "Normal", null);
        await Round(host, "all of two types, its among them", All("System.FormatException,System.InvalidOperationException"), "Normal", thrown);
        await Round(host, "all but one type and of another", All("!System.FormatException,System.ArgumentException"), "Normal", thrown);
        await Round(host, "all of two types, spaced", All("System.FormatException, System.InvalidOperationException"), "Normal", thrown);
        // An exception breakpoint's scenarios: where its exception was thrown, and where it is handled.
        ExceptionScenarios userHandled = ExceptionScenarios.HandledInUserCode;
        await Round(host, "thrown in user code and handled there", Scenarios(ExceptionScenarios.ThrownInUserCode | userHandled), "Normal", thrown);
        await Round(host, "thrown in user code, one thrown in external code", Scenarios(ExceptionScenarios.ThrownInUserCode | userHandled), "ExternalCode", null);
        await Round(host, "thrown in external code, one thrown in user code", Scenarios(ExceptionScenarios.ThrownInExternalCode | userHandled), "Normal", null);
        await Round(host, "thrown in external code, one thrown there into the user's", Scenarios(ExceptionScenarios.ThrownInExternalCode | userHandled), "ExternalCode",
            ("System.FormatException", "always"));

        static SetExceptionBreakpointsArguments Unhandled(string condition) => new([], [new DapExceptionFilterOptions(DapExceptionFilters.UserUnhandled, condition)]);
        static SetExceptionBreakpointsArguments All(string condition) => new([], [new DapExceptionFilterOptions(DapExceptionFilters.All, condition)]);
        static SetExceptionBreakpointsArguments Scenarios(ExceptionScenarios scenarios) =>
            new([], ExceptionOptions: [new([new DapExceptionPathSegment(["CLR"])], DapBreakModes.Always) { Scenarios = ExceptionScenarioNames.Of(scenarios) }]);
    }

    /// <summary>With Just My Code off, the filter for all exceptions stops at one thrown and handled within external code.</summary>
    private async Task With_just_my_code_off_all_exceptions_stop_at_one_handled_within_external_code(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession host = await AttachedAfterTheThrow(justMyCode: false, build);
        await Round(host, "all exceptions without Just My Code", new SetExceptionBreakpointsArguments([DapExceptionFilters.All], []), "HandledWithinExternalCode",
            ("System.ArgumentException", "always"));
    }

    private static string ProgramPath => Debuggees.Source("DebuggableConsoleApp", "Program.cs");

    /// <summary>DebuggableConsoleApp attached to as it starts, stopped at the line after its loop's throw with no
    /// exception filter set.</summary>
    private async Task<DebugSession> AttachedAfterTheThrow(bool justMyCode, DebuggeeBuild build)
    {
        DebugSession host = DebugSession.ForHeld(testOutputHelper, build);
        try
        {
            await host
                .InitializeAsync()
                .HeldAsync(justMyCode)
                .WaitForInitializedEvent();
            await host.BreakpointsAsync([AfterThrow], ProgramPath)
                .ConfigurationDoneAsync();
            StoppedEvent first = await host.WaitForStoppedEvent();
            Assert.Equal((StopReasons.Breakpoint, AfterThrow), (first.Reason, first.ReadStopInfo().line));
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    /// <summary>One turn of DebuggableConsoleApp's loop from a stop after the throw: no filter while the loop
    /// comes round to its head, there the filters given and the exception chosen, then the stop at the exception with its type
    /// and break mode (or none) and the stop after the throw again. A failure names the round.</summary>
    private static async Task Round(DebugSession host, string round, SetExceptionBreakpointsArguments filters, string exceptionToThrow,
        (string Type, string BreakMode)? expected)
    {
        await host.RequestAsync(DapCommands.SetExceptionBreakpoints, new SetExceptionBreakpointsArguments([], []));
        await host.BreakpointsAsync([LoopHead], ProgramPath).ContinueAsync();
        StoppedEvent head = await host.WaitForStoppedEvent();
        Assert.True(head.Reason == StopReasons.Breakpoint && head.ReadStopInfo().line == LoopHead,
            $"{round}: the loop did not come round to its head with no filter set, but stopped at the {head.Reason} at line {head.Line}");

        await host.RequestAsync(DapCommands.SetExceptionBreakpoints, filters);
        EvaluateResponse chosen = await host.EvaluateAsync((await host.TopFrameAsync(head.ThreadId!.Value)).Id, $"exceptionToThrow = ExceptionToThrow.{exceptionToThrow}");
        Assert.Equal(exceptionToThrow, chosen.Result);
        await host.BreakpointsAsync([AfterThrow], ProgramPath).ContinueAsync();

        StoppedEvent stop = await host.WaitForStoppedEvent();
        if (expected is { } exception)
        {
            Assert.True(stop.Reason == StopReasons.Exception,
                $"{round}: the {exception.Type} thrown did not stop the program, which went on to the {stop.Reason} at line {stop.Line}");
            ExceptionInfoResponse info = await host.RequestAsync<ExceptionInfoResponse>(DapCommands.ExceptionInfo, new ThreadArguments(stop.ThreadId!.Value));
            Assert.True((info.Details?.FullTypeName, info.BreakMode) == exception,
                $"{round}: the program stopped at a {info.Details?.FullTypeName} ({info.BreakMode}), where a {exception.Type} ({exception.BreakMode}) was thrown");
            stop = await host.ContinueAsync().WaitForStoppedEvent();
        }
        Assert.True(stop.Reason == StopReasons.Breakpoint && stop.ReadStopInfo().line == AfterThrow,
            $"{round}: the program stopped at the {stop.Reason} at line {stop.Line}, where it was to go on to the line after the throw ({AfterThrow})");
    }
}
