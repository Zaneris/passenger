using System.Diagnostics;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

[Collection(DebugSession.Collection)]
public class StackTraceTests(ITestOutputHelper testOutputHelper)
{
    private static readonly int Selected = Debuggees.Line("DebuggableConsoleApp", "ClassWithBclCall.cs", "return x * 2;");
    private static readonly int Ranged = Debuggees.Line("DebuggableConsoleApp", "ClassWithBclCall.cs", "int[] array = Enumerable.Range(1, 5)");
    private static readonly int BclCalled = Debuggees.Line("DebuggableConsoleApp", "ClassWithBclCall.Test(4);");
    private static readonly int NestedGenericCalled = Debuggees.Line("DebuggableConsoleApp", "MyNestedGenericClass<double, bool>.Test();");
    private static readonly int NestedGenericBody = Debuggees.Line("DebuggableConsoleApp", "MyClassContainingAnotherClass.cs", "public static void Test()") + 2;
    private static readonly int AnotherMethodAwaits = Debuggees.Line("DebuggableConsoleApp", "Namespace1/AnotherClass.cs", "await Task.Delay(10);");
    private static readonly int InnerAwaited = Debuggees.Line("DebuggableConsoleApp", "AsyncStackTraceClass.cs", "await Task.Delay(10);") + 1;
    private static readonly int MiddleAwaits = Debuggees.Line("DebuggableConsoleApp", "AsyncStackTraceClass.cs", "await InnerAsync();");
    private static readonly int TestAwaits = Debuggees.Line("DebuggableConsoleApp", "AsyncStackTraceClass.cs", "await MiddleAsync();");

    /// <summary>The gate's stacks as one flow: a stop's frames down to Main with an async method by its own name, the
    /// async methods awaiting a stop with their locals, a library frame without source decompiled as it is resolved,
    /// and a stack down to Main through code a program emitted.</summary>
    [Gate]
    [Fact]
    public Task The_gates_stacks_hold_as_one_flow() => Flow.ApartAllAsync(4, () => new StackTraceTests(testOutputHelper),
        ("a stop lists its frames down to Main the librarys subtle and an async methods by its own name", t => t.A_stop_lists_its_frames_down_to_Main_the_librarys_subtle_and_an_async_methods_by_its_own_name()),
        ("a stop in an awaited method lists the async methods awaiting it with their locals", t => t.A_stop_in_an_awaited_method_lists_the_async_methods_awaiting_it_with_their_locals()),
        ("a library frame without source is decompiled when it is resolved", t => t.A_library_frame_without_source_is_decompiled_when_it_is_resolved()),
        ("a stop in a method emitted code calls has its stack down to Main through the emitted frame", t => t.A_stop_in_a_method_emitted_code_calls_has_its_stack_down_to_Main_through_the_emitted_frame()));

    /// <summary>The same stacks in the program built for .NET Framework, its own library's frames between.</summary>
    [Fact]
    public Task A_NET_Framework_programs_stacks_go_down_to_Main() => Flow.ApartAllAsync(2, () => new StackTraceTests(testOutputHelper), Debuggees.OnNetFramework<StackTraceTests>(
        ("a stop lists its frames down to Main the librarys subtle and an async methods by its own name", (t, build) => t.A_stop_lists_its_frames_down_to_Main_the_librarys_subtle_and_an_async_methods_by_its_own_name(build)),
        ("a stop in an awaited method lists the async methods awaiting it with their locals", (t, build) => t.A_stop_in_an_awaited_method_lists_the_async_methods_awaiting_it_with_their_locals(build))));

    private async Task A_stop_lists_its_frames_down_to_Main_the_librarys_subtle_and_an_async_methods_by_its_own_name(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        string module = Debuggees.Module(build);
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);


        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync(justMyCode: true)
            .WaitForInitializedEvent();
        await debugProtocolHost.RequestAsync(DapCommands.SetExceptionBreakpoints, new SetExceptionBreakpointsArguments([], [new(DapExceptionFilters.All), new(DapExceptionFilters.UserUnhandled)]));
        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "ClassWithBclCall.cs");
        await debugProtocolHost
            .BreakpointsAsync([Selected], breakpointedFilePath)
            .ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo = stoppedEvent.ReadStopInfo();
        Assert.EndsWith("ClassWithBclCall.cs", stopInfo.filePath);
        Assert.Equal(Selected, stopInfo.line);

        // TODO: Handle formatting generic methods (and fully qualifying them), e.g. System.Linq.dll!System.Linq.Enumerable.RangeSelectIterator<int, int>.Fill() instead of System.Linq.dll!RangeSelectIterator`2.Fill()
        List<DapStackFrame> expectedStackFrames =
        [
            new() { Id = 1, Column = 3, EndColumn =   16, Line = Selected, EndLine = Selected, Name = $"{module}!DebuggableConsoleApp.ClassWithBclCall.Selector(int x)",   Source = new DapSource { Name = "ClassWithBclCall.cs", SourceReference = 0, Path = breakpointedFilePath, Assembly = "DebuggableConsoleApp" } },
            new() { Id = 2, Column = 0, EndColumn = null, Line =  0, EndLine = null, Name = "System.Linq.dll!System.Linq.Enumerable.RangeSelectIterator<int, int>.Fill(Span<int> results, int start, Func<int, int> func)",    Source = null, PresentationHint = FrameHints.Subtle },
            new() { Id = 3, Column = 0, EndColumn = null, Line =  0, EndLine = null, Name = "System.Linq.dll!System.Linq.Enumerable.RangeSelectIterator<int, int>.ToArray()",   Source = null, PresentationHint = FrameHints.Subtle },
            new() { Id = 4, Column = 3, EndColumn =   67, Line = Ranged, EndLine = Ranged, Name = $"{module}!DebuggableConsoleApp.ClassWithBclCall.Test(int myParam)", Source = new DapSource { Name = "ClassWithBclCall.cs", SourceReference = 0, Path = breakpointedFilePath, Assembly = "DebuggableConsoleApp" } },
            new() { Id = 5, Column = 4, EndColumn =   29, Line = BclCalled, EndLine = BclCalled, Name = $"{module}!DebuggableConsoleApp.Program.Main(string[] args)",        Source = new DapSource { Name = "Program.cs",          SourceReference = 0, Path = Debuggees.Source("DebuggableConsoleApp", "Program.cs"), Assembly = "DebuggableConsoleApp" } },
			// TODO: Return internal frames (thread.ActiveInternalFrames), such as a subtle "[Native to Managed Transition]".
		];

        StackTraceResponse? stackTraceResponse = await debugProtocolHost.StackTraceAsync(stoppedEvent.ThreadId!.Value, null);
        if (build == DebuggeeBuild.Dotnet)
        {
            Assert.Equal(expectedStackFrames.Count, stackTraceResponse.StackFrames.Count);
            Assert.Equal(expectedStackFrames, stackTraceResponse.StackFrames.WithoutResolution());
            Assert.Equal([true, false, false, true, true], stackTraceResponse.StackFrames.Select(f => f.IsResolved));
        }
        else
        {
            // .NET Framework's LINQ calls the lambda through methods of its own.
            Assert.Equal(WithoutIds(AsBuilt(expectedStackFrames.Where(f => f.Source is not null), build)), WithoutIds(stackTraceResponse.StackFrames.WithoutResolution().Where(f => f.Source is not null)));
            Assert.All(stackTraceResponse.StackFrames.Where(f => f.Source is null), frame => Assert.Equal(FrameHints.Subtle, frame.PresentationHint));
            Assert.Contains(stackTraceResponse.StackFrames, frame => frame.Name.StartsWith("System.Core.dll!System.Linq.Enumerable.", StringComparison.Ordinal));
        }
        // Just My Code is on, and a frame is decompiled only when it is resolved.
        Assert.All(stackTraceResponse.StackFrames, frame => Assert.Null(frame.DecompiledSourceInfo));

        string breakpointedFilePath2 = Debuggees.Source("DebuggableConsoleApp", "MyClassContainingAnotherClass.cs");
        StoppedEvent stoppedEvent2 = await debugProtocolHost
            .BreakpointsAsync([], breakpointedFilePath)
            .BreakpointsAsync([NestedGenericBody], breakpointedFilePath2)
            .ContinueAsync()
            .WaitForStoppedEvent();

        (string filePath, int line, int column) stopInfo2 = stoppedEvent2.ReadStopInfo();
        Assert.EndsWith("MyClassContainingAnotherClass.cs", stopInfo2.filePath);
        Assert.Equal(NestedGenericBody, stopInfo2.line);

        // Numbered on from the first stop's five frames, so an id from that stop never names one of these.
        List<DapStackFrame> expectedStackFrames2 =
        [
            new() { Id = 6, Column = 4, EndColumn =   5, Line = NestedGenericBody, EndLine = NestedGenericBody, Name = $"{module}!DebuggableConsoleApp.MyGenericClassContainingAnotherGenericClass<int, string>.MyNestedGenericClass<double, bool>.Test()", Source = new DapSource { Name = "MyClassContainingAnotherClass.cs", SourceReference = 0, Path = breakpointedFilePath2, Assembly = "DebuggableConsoleApp" } },
            new() { Id = 7, Column = 4, EndColumn = 103, Line = NestedGenericCalled, EndLine = NestedGenericCalled, Name = $"{module}!DebuggableConsoleApp.Program.Main(string[] args)", Source = new DapSource { Name = "Program.cs", SourceReference = 0, Path = Debuggees.Source("DebuggableConsoleApp", "Program.cs"), Assembly = "DebuggableConsoleApp" } },
        ];

        StackTraceResponse? stackTraceResponse2 = await debugProtocolHost.StackTraceAsync(stoppedEvent2.ThreadId!.Value, null);
        Assert.Equal(expectedStackFrames2.Count, stackTraceResponse2.StackFrames.Count);
        if (build == DebuggeeBuild.Dotnet)
        {
            Assert.Equal(expectedStackFrames2, stackTraceResponse2.StackFrames.WithoutResolution());
        }
        else
        {
            Assert.Equal(WithoutIds(AsBuilt(expectedStackFrames2, build)), WithoutIds(stackTraceResponse2.StackFrames.WithoutResolution()));
        }

        string breakpointedFilePath3 = Debuggees.Source("DebuggableConsoleApp", "Namespace1", "AnotherClass.cs");
        StoppedEvent stoppedEvent3 = await debugProtocolHost
            .BreakpointsAsync([], breakpointedFilePath2)
            .BreakpointsAsync([AnotherMethodAwaits], breakpointedFilePath3)
            .ContinueAsync()
            .WaitForStoppedEvent();

        (string filePath, int line, int column) stopInfo3 = stoppedEvent3.ReadStopInfo();
        Assert.EndsWith("AnotherClass.cs", stopInfo3.filePath);
        Assert.Equal(AnotherMethodAwaits, stopInfo3.line);

        StackTraceResponse? stackTraceResponse3 = await debugProtocolHost.StackTraceAsync(stoppedEvent3.ThreadId!.Value, null);
        List<string> userFrameNames = stackTraceResponse3.StackFrames
            .Select(frame => frame.Name)
            .Where(name => name.StartsWith($"{module}!", StringComparison.Ordinal))
            .ToList();
        Assert.Contains($"{module}!DebuggableConsoleApp.Namespace1.AnotherClass.AnotherMethodAsync()", userFrameNames);
        Assert.Contains($"{module}!DebuggableConsoleApp.MyAsyncClass.MyMethodAsync(int myParam)", userFrameNames);
        Assert.DoesNotContain(userFrameNames, name => name.Contains("MoveNext"));

        // A Windows PDB carries no Source Link, by which a source says its assembly.
        static IEnumerable<DapStackFrame> AsBuilt(IEnumerable<DapStackFrame> frames, DebuggeeBuild build) => build == DebuggeeBuild.NetFrameworkX86
            ? frames.Select(frame => frame with { Source = frame.Source is { } source ? source with { Assembly = null } : null }) : frames;

        static IEnumerable<DapStackFrame> WithoutIds(IEnumerable<DapStackFrame> frames) => frames.Select(frame => frame with { Id = 0 });
    }

    /// <summary>A stack asked for with levels 0 is every frame, as the protocol means it: a client following it gets the
    /// stack down to Main, not an empty one.</summary>
    [Fact]
    public async Task A_stack_asked_for_with_levels_0_lists_every_frame()
    {
        int added = Debuggees.Line("SteppingConsoleApp", "return a + b;");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "SteppingConsoleApp", added, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        int thread = stop.ThreadId!.Value;

        List<string> all = [.. (await host.StackTraceAsync(thread, levels: null)).StackFrames.Select(frame => frame.Name)];
        List<string> zero = [.. (await host.StackTraceAsync(thread, levels: 0)).StackFrames.Select(frame => frame.Name)];
        Assert.True(all.Count >= 3 && all[^1].Contains("Program (top-level statements)", StringComparison.Ordinal), $"The stack at Add was not down to Main: {string.Join(" < ", all)}");
        Assert.True(zero.SequenceEqual(all), $"A stack asked for with levels 0 listed [{string.Join(" < ", zero)}], where every frame is [{string.Join(" < ", all)}]");
        Assert.Single((await host.StackTraceAsync(thread, levels: 1)).StackFrames);
    }

    private async Task A_stop_in_an_awaited_method_lists_the_async_methods_awaiting_it_with_their_locals(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync(justMyCode: true)
            .WaitForInitializedEvent();
        string filePath = Debuggees.Source("DebuggableConsoleApp", "AsyncStackTraceClass.cs");
        await debugProtocolHost
            .BreakpointsAsync([InnerAwaited], filePath)
            .ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        StackTraceResponse? stackTraceResponse = await debugProtocolHost.StackTraceAsync(stoppedEvent.ThreadId!.Value, null);

        Assert.Equal(
            [$"{Debuggees.Module(build)}!DebuggableConsoleApp.AsyncStackTraceClass.MiddleAsync()",
            $"{Debuggees.Module(build)}!DebuggableConsoleApp.AsyncStackTraceClass.TestAsync()"],
            stackTraceResponse.StackFrames.TakeLast(2).Select(frame => frame.Name));
        Assert.Equal([MiddleAwaits, TestAwaits], stackTraceResponse.StackFrames.TakeLast(2).Select(frame => frame.Line));

        DapStackFrame syntheticMiddleFrame = stackTraceResponse.StackFrames[^2];
        ScopesResponse? scopesResponse = await debugProtocolHost.ScopesAsync(syntheticMiddleFrame.Id);
        List<DapVariable>? variables = await debugProtocolHost.VariablesAsync(scopesResponse.Scopes.Single().VariablesReference);
        Assert.Contains(variables, variable => variable.Name == "middleValue" && variable.Value == "17");
    }

    private async Task A_library_frame_without_source_is_decompiled_when_it_is_resolved()
    {
        bool startSuspended = true;
        await using DebugSession debugProtocolHost = DebugSession.ForAttach(testOutputHelper, startSuspended, out Process process);

        await debugProtocolHost
            .InitializeAsync()
            .AttachAsync(process.Id, justMyCode: false)
            .WaitForInitializedEvent();
        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "ClassWithBclCall.cs");
        await debugProtocolHost
            .BreakpointsAsync([Selected], breakpointedFilePath)
            .ConfigurationDoneAsync()
            .ResumeRuntimeAsync(process.Id, startSuspended);

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        StackTraceResponse? stackTraceResponse = await debugProtocolHost.StackTraceAsync(stoppedEvent.ThreadId!.Value, null);
        DapStackFrame unresolvedFrame = stackTraceResponse.StackFrames.First(frame => frame.Name.StartsWith("System.Linq.dll!"));
        Assert.False(unresolvedFrame.IsResolved);
        Assert.Null(unresolvedFrame.DecompiledSourceInfo);

        ResolveStackFrameResponse response = await debugProtocolHost.RequestAsync<ResolveStackFrameResponse>(DapCommands.ResolveStackFrame, new ResolveStackFrameArguments(unresolvedFrame.Id));

        Assert.Equal(unresolvedFrame.Id, response.StackFrame.Id);
        Assert.True(response.StackFrame.IsResolved);
        Assert.Equal(FrameHints.Subtle, response.StackFrame.PresentationHint);
        Assert.EndsWith(".cs", response.StackFrame.Source?.Path);
        Assert.True(response.StackFrame.Line > 0);
        DapDecompiledSource? decompiledSourceInfo = response.StackFrame.DecompiledSourceInfo;
        Assert.NotNull(decompiledSourceInfo);
        Assert.Equal("System.Linq.Enumerable+RangeSelectIterator`2", decompiledSourceInfo.TypeFullName);
        Assert.EndsWith("System.Linq.dll", decompiledSourceInfo.Assembly.AssemblyPath);
        Assert.EndsWith("DebuggableConsoleApp.dll", decompiledSourceInfo.CallingUserCodeAssemblyPath);
    }

    private async Task A_stop_in_a_method_emitted_code_calls_has_its_stack_down_to_Main_through_the_emitted_frame()
    {
        // System.Reflection.Emit's module has no file and no image in memory.
        int calledBack = Debuggees.Line("PassengerCases", "Console.WriteLine($\"called back with {value}\");");
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["emitted"])
            .WaitForInitializedEvent();
        await host.BreakpointsAsync(calledBack, Debuggees.Source("PassengerCases", "Program.cs")).ConfigurationDoneAsync();

        StoppedEvent stop = await host.WaitForStoppedEvent();
        int thread = stop.ThreadId!.Value;
        StackTraceResponse stack = await host.StackTraceAsync(thread, levels: null);
        List<string> names = [.. stack.StackFrames.Select(frame => frame.Name)];
        Assert.True(names.Contains("PassengerCases.dll!Program (top-level statements)"), $"The stack ended before Main: {string.Join(" < ", names)}");
        Assert.Equal("PassengerCases.dll!Emitted.CalledBack(int value)", names[0]);
        Assert.EndsWith("!EmittedCaller.CallBack(int)", names[1], StringComparison.Ordinal);
        Assert.Equal("PassengerCases.dll!Emitted.Run()", names[2]);

        // The emitted frame's argument, emitted without a name, is there by its place.
        ScopesResponse scopes = await host.ScopesAsync(stack.StackFrames[1].Id);
        List<DapVariable> arguments = await host.VariablesAsync(Assert.Single(scopes.Scopes).VariablesReference);
        Assert.Equal(("arg_0", "7"), (Assert.Single(arguments).Name, arguments[0].Value));
        StoppedEvent stepped = await host.StepOutAsync(thread).WaitForStoppedEvent();
        Assert.Equal((StopReasons.Step, Debuggees.Line("PassengerCases", "callBack(7);")), (stepped.Reason, stepped.ReadStopInfo().line));
    }

    /// <summary>A minimal API's handlers, lambdas the compiler names for itself, are named by the method they are written in,
    /// the program's top-level code, then "lambda" and their parameters: an async handler's frame, its state machine's, too.</summary>
    [Fact]
    public async Task A_minimal_API_handlers_frame_is_named_by_the_method_it_is_written_in()
    {
        const string MinimalApi = "MinimalApiApp";
        int added = Debuggees.Line(MinimalApi, "int sum = a + b;");
        int doubled = Debuggees.Line(MinimalApi, "int twice = n * 2;");
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program(MinimalApi), stopAtEntry: false, justMyCode: true).WaitForInitializedEvent();
        await host.BreakpointsAsync([added, doubled], Debuggees.Source(MinimalApi, "Program.cs")).ConfigurationDoneAsync();

        foreach ((int line, string handler) in new[] { (added, "lambda(int a, int b)"), (doubled, "lambda(int n)") })
        {
            StoppedEvent stop = await host.WaitForStoppedEvent();
            Assert.Equal(line, stop.ReadStopInfo().line);
            List<string> names = [.. (await host.StackTraceAsync(stop.ThreadId!.Value, levels: null)).StackFrames.Select(frame => frame.Name)];
            Assert.True(names[0] == $"{MinimalApi}.dll!{handler} in top-level statements",
                $"The handler at line {line} is shown as {names[0]}, not by the code it is written in: {string.Join(" < ", names)}");
            await host.ContinueAsync();
        }
    }
}
