using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

[Collection(DebugSession.Collection)]
public class BreakpointTests(ITestOutputHelper testOutputHelper)
{
    private static readonly int MyIntSet = Debuggees.Line("DebuggableConsoleApp", "MyClass.cs", "int myInt = 4;");

    /// <summary>The gate's breakpoints as one flow: one set before its module loads told pending then bound, one
    /// answered with where it bound once its symbols are in, one stopping at the statement of its column, at a line's
    /// first statement and at a statement's start, and one in a file of the program's name in another folder binding to
    /// none of it.</summary>
    [Gate]
    [Fact]
    public Task The_gates_breakpoints_hold_as_one_flow() => Flow.ApartAllAsync(4, () => new BreakpointTests(testOutputHelper),
        ("a breakpoint set before its module loads is told pending then bound at its statement", t => t.A_breakpoint_set_before_its_module_loads_is_told_pending_then_bound_at_its_statement()),
        ("a breakpoint given a column stops at the statement at that column", t => t.A_breakpoint_given_a_column_stops_at_the_statement_at_that_column()),
        ("a breakpoint on a line of several statements stops at the first", t => t.A_breakpoint_on_a_line_of_several_statements_stops_at_the_first()),
        ("a breakpoint inside a statement of several lines stops at its start", t => t.A_breakpoint_inside_a_statement_of_several_lines_stops_at_its_start()),
        ("a breakpoint set once its symbols have loaded is answered with where it bound", t => t.A_breakpoint_set_once_its_symbols_have_loaded_is_answered_with_where_it_bound()),
        ("a breakpoint in a file named as the programs in another folder binds to none of it", t => t.A_breakpoint_in_a_file_named_as_the_programs_in_another_folder_binds_to_none_of_it()));

    /// <summary>The gate's breakpoints that a runtime's own debugging decides, in the same program built for .NET Framework.</summary>
    [Fact]
    public Task A_breakpoint_in_a_NET_Framework_program_binds_and_stops_as_in_dotnets() => Flow.ApartAllAsync(2, () => new BreakpointTests(testOutputHelper), Debuggees.OnNetFramework<BreakpointTests>(
        ("a breakpoint set before its module loads is told pending then bound at its statement", (t, build) => t.A_breakpoint_set_before_its_module_loads_is_told_pending_then_bound_at_its_statement(build)),
        ("a breakpoint given a column stops at the statement at that column", (t, build) => t.A_breakpoint_given_a_column_stops_at_the_statement_at_that_column(build)),
        ("a breakpoint on a line of several statements stops at the first", (t, build) => t.A_breakpoint_on_a_line_of_several_statements_stops_at_the_first(build)),
        ("a breakpoint inside a statement of several lines stops at its start", (t, build) => t.A_breakpoint_inside_a_statement_of_several_lines_stops_at_its_start(build)),
        ("a breakpoint in a file named as the programs in another folder binds to none of it", (t, build) => t.A_breakpoint_in_a_file_named_as_the_programs_in_another_folder_binds_to_none_of_it(build)),
        ("a breakpoint in a program whose PDB is damaged says so", (t, build) => t.A_breakpoint_in_a_program_whose_symbols_cannot_be_read_says_why(build, damaged: true)),
        ("a breakpoint in a program whose PDB is another build's says so", (t, build) => t.A_breakpoint_in_a_program_whose_symbols_cannot_be_read_says_why(build, damaged: false)),
        ("a breakpoint set once its symbols have loaded is answered with where it bound", (t, build) => t.A_breakpoint_set_once_its_symbols_have_loaded_is_answered_with_where_it_bound(build))));

    private async Task A_breakpoint_set_before_its_module_loads_is_told_pending_then_bound_at_its_statement(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync()
            .WaitForInitializedEvent();
        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "MyClass.cs");
        await debugProtocolHost
            .BreakpointsAsync([MyIntSet], breakpointedFilePath)
            .ConfigurationDoneAsync();

        BreakpointEvent expectedBreakpointEvent1 = new BreakpointEvent
        {
            Reason = EventReasons.Changed,
            Breakpoint = new DapBreakpoint
            {
                Id = 1,
                MessageWords = DebuggerWords.NotProcessed,
                Verified = false,
                Reason = BreakpointReasons.Pending,
                Line = MyIntSet
            }
        };
        BreakpointEvent breakpointEvent = await debugProtocolHost.WaitForEvent<BreakpointEvent>();
        Assert.Equivalent(expectedBreakpointEvent1, breakpointEvent, strict: true);

        BreakpointEvent expectedBreakpointEvent2 = new BreakpointEvent
        {
            Reason = EventReasons.Changed,
            Breakpoint = new DapBreakpoint
            {
                Id = 1,
                Verified = true,
                Line = MyIntSet,
                Column = 3,
                EndLine = MyIntSet,
                EndColumn = 17,
                Offset = 0,
                Source = new DapSource { Path = breakpointedFilePath, Name = "MyClass.cs", SourceReference = 0 }
            }
        };

        BreakpointEvent breakpointEvent2 = await debugProtocolHost.WaitForEvent<BreakpointEvent>();
        Assert.Equivalent(expectedBreakpointEvent2, breakpointEvent2, strict: true);

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        (string filePath, int line, int column) stopInfo = stoppedEvent.ReadStopInfo();
        Assert.EndsWith("MyClass.cs", stopInfo.filePath);
        Assert.Equal(MyIntSet, stopInfo.line);
    }

    private async Task A_breakpoint_given_a_column_stops_at_the_statement_at_that_column(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync()
            .WaitForInitializedEvent();

        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "ColumnBreakpointClass.cs");
        int line = Debuggees.Line("DebuggableConsoleApp", "ColumnBreakpointClass.cs", "column-breakpoint-line");
        int column = GetColumnNumber(breakpointedFilePath, line, "int third");
        int endColumn = column + "int third = second + 1;".Length;

        await debugProtocolHost
            .BreakpointsAsync(breakpointedFilePath, [new DapSourceBreakpoint(line, Column: column)])
            .ConfigurationDoneAsync();

        BreakpointEvent breakpointEvent = await debugProtocolHost.WaitForEvent<BreakpointEvent>(s => s.Breakpoint.Verified);
        Assert.Equal(line, breakpointEvent.Breakpoint.Line);
        Assert.Equal(column, breakpointEvent.Breakpoint.Column);
        Assert.Equal(endColumn, breakpointEvent.Breakpoint.EndColumn);

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        StackTraceResponse? stackTraceResponse = await debugProtocolHost.StackTraceAsync(stoppedEvent.ThreadId!.Value);
        DapStackFrame topFrame = stackTraceResponse.StackFrames.Single();

        Assert.EndsWith("ColumnBreakpointClass.cs", topFrame.Source?.Path);
        Assert.Equal(line, topFrame.Line);
        Assert.Equal(column, topFrame.Column);
        Assert.Equal(endColumn, topFrame.EndColumn);
    }

    private async Task A_breakpoint_on_a_line_of_several_statements_stops_at_the_first(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync()
            .WaitForInitializedEvent();

        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "ColumnBreakpointClass.cs");
        int line = Debuggees.Line("DebuggableConsoleApp", "ColumnBreakpointClass.cs", "column-breakpoint-line");
        int expectedColumn = GetColumnNumber(breakpointedFilePath, line, "int first");

        await debugProtocolHost
            .BreakpointsAsync(breakpointedFilePath, [new DapSourceBreakpoint(line)])
            .ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        StackTraceResponse? stackTraceResponse = await debugProtocolHost.StackTraceAsync(stoppedEvent.ThreadId!.Value);
        DapStackFrame topFrame = stackTraceResponse.StackFrames.Single();

        Assert.EndsWith("ColumnBreakpointClass.cs", topFrame.Source?.Path);
        Assert.Equal(line, topFrame.Line);
        Assert.Equal(expectedColumn, topFrame.Column);
    }

    private async Task A_breakpoint_inside_a_statement_of_several_lines_stops_at_its_start(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync()
            .WaitForInitializedEvent();

        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "ColumnBreakpointClass.cs");
        int statementStartLine = Debuggees.Line("DebuggableConsoleApp", "ColumnBreakpointClass.cs", "int multi =");
        int requestedLine = statementStartLine + 1;
        int requestedColumn = GetColumnNumber(breakpointedFilePath, requestedLine, "1 + 25");
        int expectedColumn = GetColumnNumber(breakpointedFilePath, statementStartLine, "int multi");

        await debugProtocolHost
            .BreakpointsAsync(breakpointedFilePath, [new DapSourceBreakpoint(requestedLine, Column: requestedColumn)])
            .ConfigurationDoneAsync();

        BreakpointEvent breakpointEvent = await debugProtocolHost.WaitForEvent<BreakpointEvent>(s => s.Breakpoint.Verified);
        Assert.Equal(statementStartLine, breakpointEvent.Breakpoint.Line);
        Assert.Equal(expectedColumn, breakpointEvent.Breakpoint.Column);

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        StackTraceResponse? stackTraceResponse = await debugProtocolHost.StackTraceAsync(stoppedEvent.ThreadId!.Value);
        DapStackFrame topFrame = stackTraceResponse.StackFrames.Single();

        Assert.EndsWith("ColumnBreakpointClass.cs", topFrame.Source?.Path);
        Assert.Equal(statementStartLine, topFrame.Line);
        Assert.Equal(expectedColumn, topFrame.Column);
    }

    private async Task A_breakpoint_set_once_its_symbols_have_loaded_is_answered_with_where_it_bound(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync()
            .WaitForInitializedEvent();

        string breakpointedFilePath = Debuggees.Source("DebuggableConsoleApp", "ColumnBreakpointClass.cs");
        int line = Debuggees.Line("DebuggableConsoleApp", "ColumnBreakpointClass.cs", "column-breakpoint-line");

        await debugProtocolHost
            .BreakpointsAsync(breakpointedFilePath, [new DapSourceBreakpoint(line)])
            .ConfigurationDoneAsync();

        await debugProtocolHost.WaitForStoppedEvent();

        int column = GetColumnNumber(breakpointedFilePath, line, "int second");
        int endColumn = column + "int second = first + 1;".Length;

        SetBreakpointsResponse? response = await debugProtocolHost.SetBreakpointsAsync(breakpointedFilePath, [new DapSourceBreakpoint(line, Column: column)]);

        DapBreakpoint breakpoint = response.Breakpoints.Single();

        Assert.True(breakpoint.Verified);
        Assert.Equal(line, breakpoint.Line);
        Assert.Equal(column, breakpoint.Column);
        Assert.Equal(line, breakpoint.EndLine);
        Assert.Equal(endColumn, breakpoint.EndColumn);
    }

    private async Task A_breakpoint_in_a_file_named_as_the_programs_in_another_folder_binds_to_none_of_it(DebuggeeBuild build = DebuggeeBuild.Dotnet)
    {
        await using DebugSession debugProtocolHost = DebugSession.ForHeld(testOutputHelper, build);

        await debugProtocolHost
            .InitializeAsync()
            .HeldAsync()
            .WaitForInitializedEvent();
        // MyClass.cs is in the project's root; SomeFolder holds other files, none of them this one.
        string wrongFolder = Debuggees.Source("DebuggableConsoleApp", "SomeFolder", "MyClass.cs");
        SetBreakpointsResponse wrong = await debugProtocolHost.RequestAsync<SetBreakpointsResponse>(DapCommands.SetBreakpoints,
            new SetBreakpointsArguments(new DapSource { Path = wrongFolder }, [new DapSourceBreakpoint(Debuggees.MyMethodEnd)]));
        string dotted = Debuggees.Source("DebuggableConsoleApp", "Namespace1", "..", "MyClass.cs");
        SetBreakpointsResponse right = await debugProtocolHost.SetBreakpointsAsync(dotted, [new DapSourceBreakpoint(Debuggees.MyMethodEnd)]);
        await debugProtocolHost
            .ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
        Assert.Equal(Debuggees.Source("DebuggableConsoleApp", "MyClass.cs"), Path.GetFullPath(stoppedEvent.ReadStopInfo().filePath));
        Assert.Equal(Debuggees.MyMethodEnd, stoppedEvent.ReadStopInfo().line);
        Assert.Equal([right.Breakpoints.Single().Id!.Value], stoppedEvent.HitBreakpointIds);
        Assert.False(wrong.Breakpoints.Single().Verified);

        // With the program's symbols loaded, the other folder's name still binds to nothing.
        SetBreakpointsResponse again = await debugProtocolHost.RequestAsync<SetBreakpointsResponse>(DapCommands.SetBreakpoints,
            new SetBreakpointsArguments(new DapSource { Path = wrongFolder }, [new DapSourceBreakpoint(Debuggees.MyMethodEnd)]));
        Assert.False(again.Breakpoints.Single().Verified);
    }

    /// <summary>A breakpoint given a lambda's column stops inside the lambda each time it runs, one in a file compiled into
    /// two assemblies stops in each, and one in a library loaded from memory stops there by its symbols named relative; one
    /// in a program whose PDB cannot be read, or is another build's, says so.</summary>
    [Fact]
    public Task A_breakpoint_stops_in_a_lambdas_column_in_each_assembly_of_its_file_and_in_a_library_loaded_from_memory() => Flow.ApartAllAsync(4, () => new BreakpointTests(testOutputHelper),
        ("a breakpoint given a lambda's column stops inside the lambda each time it runs", t => t.A_breakpoint_given_a_lambdas_column_stops_inside_the_lambda_each_time_it_runs()),
        ("a breakpoint in a file compiled into two assemblies stops in each", t => t.A_breakpoint_in_a_file_compiled_into_two_assemblies_stops_in_each()),
        ("a breakpoint in a program whose PDB is damaged says so", t => t.A_breakpoint_in_a_program_whose_symbols_cannot_be_read_says_why(DebuggeeBuild.Dotnet, damaged: true)),
        ("a breakpoint in a program whose PDB is another build's says so", t => t.A_breakpoint_in_a_program_whose_symbols_cannot_be_read_says_why(DebuggeeBuild.Dotnet, damaged: false)),
        ("a breakpoint in a library loaded from memory stops by its symbols named from the programs folder", t => t.A_breakpoint_in_a_library_loaded_from_memory_stops_by_its_symbols_named_from_the_programs_folder()));

    /// <summary>A copy of the program with a PDB of a few bytes, or of the right kind but another program's, runs on past the
    /// breakpoint, which is told its module's symbols are why it does not bind.</summary>
    private async Task A_breakpoint_in_a_program_whose_symbols_cannot_be_read_says_why(DebuggeeBuild build, bool damaged)
    {
        string built = build == DebuggeeBuild.Dotnet ? Debuggees.Program("DebuggableConsoleApp") : Debuggees.Program(build);
        string folder = TestFolders.Create("unread-symbols-");
        foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(built)!))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        }
        string program = Path.Combine(folder, Path.GetFileName(built));
        byte[] pdb = damaged ? [1, 2, 3] : File.ReadAllBytes(Path.ChangeExtension(built, ".pdb"));
        if (!damaged)
        {
            byte[] id = IdNamedBy(built).ToByteArray();
            int at = pdb.AsSpan().IndexOf(id);
            Assert.True(at >= 0, $"The PDB of {built} does not hold the id its program names");
            pdb[at] ^= 0xFF;
        }
        File.WriteAllBytes(Path.ChangeExtension(program, ".pdb"), pdb);

        await using DebugSession host = DebugSession.ForHeld(testOutputHelper, build, copy: program);
        await host.InitializeAsync().HeldAsync().WaitForInitializedEvent();
        await host.BreakpointsAsync([MyIntSet], Debuggees.Source("DebuggableConsoleApp", "MyClass.cs")).ConfigurationDoneAsync();

        string said = damaged ? nameof(DebuggerWords.SymbolsDamaged) : nameof(DebuggerWords.SymbolsOfAnotherBuild);
        BreakpointEvent told = await host.WaitForEvent<BreakpointEvent>(changed => changed.Breakpoint.MessageWords?.Key == said);
        Assert.False(told.Breakpoint.Verified, "A breakpoint bound by symbols that could not be read");
    }

    /// <summary>The id of the PDB a built program names in its debug directory.</summary>
    private static Guid IdNamedBy(string program)
    {
        using System.Reflection.PortableExecutable.PEReader image = new(File.OpenRead(program));
        return image.ReadCodeViewDebugDirectoryData(image.ReadDebugDirectory().First(entry => entry.Type == System.Reflection.PortableExecutable.DebugDirectoryEntryType.CodeView)).Guid;
    }

    private async Task A_breakpoint_given_a_lambdas_column_stops_inside_the_lambda_each_time_it_runs()
    {
        string source = Debuggees.Source(Stepping, "Program.cs");
        int line = Debuggees.Line(Stepping, Counted);
        int column = GetColumnNumber(source, line, "n > 2");
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program(Stepping), stopAtEntry: false, justMyCode: true).WaitForInitializedEvent();
        await host.BreakpointsAsync(source, [new DapSourceBreakpoint(line, column)]).ConfigurationDoneAsync();

        foreach (string n in new[] { "1", "2" })
        {
            StoppedEvent stop = await host.WaitForStoppedEvent();
            Assert.Equal((line, column), (stop.ReadStopInfo().line, stop.ReadStopInfo().column));
            Assert.EndsWith("!Queries.Run.lambda(int n)", (await host.TopFrameAsync(stop.ThreadId!.Value)).Name, StringComparison.Ordinal);
            Assert.Equal(n, Assert.Single(await host.LocalsAsync(stop), v => v.Name == "n").Value);
            await host.ContinueAsync();
        }
    }

    /// <summary>One file compiled into two assemblies, the program and a library it calls, is code in each: a breakpoint in
    /// it stops in the program's copy, then in the library's, which loads after the breakpoint was bound in the program.</summary>
    private async Task A_breakpoint_in_a_file_compiled_into_two_assemblies_stops_in_each()
    {
        string source = Debuggees.Source("LinkedLibrary", "Linked.cs");
        int line = Debuggees.Line("LinkedLibrary", "Linked.cs", "return value * 2;");
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["linked"]).WaitForInitializedEvent();
        await host.BreakpointsAsync(line, source).ConfigurationDoneAsync();

        StoppedEvent stop = await host.WaitForStoppedEvent();
        foreach ((string assembly, string value) in new[] { ("PassengerCases", "2"), ("LinkedLibrary", "3") })
        {
            if (assembly is "LinkedLibrary")
            {
                stop = await host.ContinueAsync().WaitForStoppedEvent();
            }
            string frame = (await host.TopFrameAsync(stop.ThreadId!.Value)).Name;
            Assert.True(stop.ReadStopInfo().line == line && frame.StartsWith($"{assembly}.dll!", StringComparison.Ordinal),
                $"The breakpoint in Linked.cs was to stop in {assembly}'s copy, but stopped at line {stop.ReadStopInfo().line} in {frame}");
            Assert.Equal(value, Assert.Single(await host.LocalsAsync(stop), v => v.Name == "value").Value);
        }
        Assert.Contains("linked 4 6", (await host.ContinueAsync().WaitForEnd()).Output, StringComparison.Ordinal);
    }

    /// <summary>A library loaded from its bytes, as an engine's editor loads a package's scripts, so its module has no file,
    /// built with its paths mapped to the folder the program's paths are named from, its symbols' file and documents named
    /// ./Library/PackageCache/…: given that folder, a breakpoint in its source binds and stops, its frame in that file.</summary>
    private async Task A_breakpoint_in_a_library_loaded_from_memory_stops_by_its_symbols_named_from_the_programs_folder()
    {
        string project = Passenger.Core.PathNames.Canonical(TestFolders.Create("from-memory-"));
        try
        {
            string kit = Path.Combine(project, "Library", "PackageCache", "com.example.kit@1.2.0");
            string source = TestFolders.Write(kit, "Kit.cs", "namespace Example.Kit;\n\npublic static class Wheel\n{\n    public static int Turn(int value)\n    {\n        int turned = value + 1;\n        return turned;\n    }\n}\n");
            TestFolders.Write(kit, "Kit.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>{TestProjects.Framework}</TargetFramework>
                    <PathMap>$([System.IO.Path]::GetFullPath('$(MSBuildProjectDirectory)/../../..'))=.</PathMap>
                  </PropertyGroup>
                </Project>
                """);
            Passenger.Core.ChildResult built = await Passenger.Core.ChildProcesses.RunAsync(
                Passenger.Core.ChildProcesses.DotnetCommand(["build", Path.Combine(kit, "Kit.csproj"), "-nologo", "-v:q"], kit), limit: Restore.Limit.Scaled());
            Assert.True(built.Succeeded, $"The library could not be built with its paths mapped:\n{built.Output}{built.Error}");
            string library = Path.Combine(kit, "bin", "Debug", TestProjects.Framework, "Kit.dll");

            await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
            await host.InitializeAsync().LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true,
                arguments: ["from memory", library, "Example.Kit.Wheel", "Turn"], pathsFrom: project).WaitForInitializedEvent();
            await host.BreakpointsAsync(7, source).ConfigurationDoneAsync();

            StoppedEvent stop = await host.WaitForStoppedEvent();
            DapStackFrame top = await host.TopFrameAsync(stop.ThreadId!.Value);
            Assert.True(stop.ReadStopInfo().line == 7 && top.Source?.Path == source,
                $"The breakpoint in the library loaded from memory was to stop at Kit.cs:7 in {source}, but stopped at line {stop.ReadStopInfo().line} in {top.Name}, {top.Source?.Path}");
            Assert.Equal("1", Assert.Single(await host.LocalsAsync(stop), v => v.Name == "value").Value);
            Assert.Contains("from memory 2", (await host.ContinueAsync().WaitForEnd()).Output, StringComparison.Ordinal);
        }
        finally
        {
            TestFolders.Delete(project);
        }
    }

    private const string Stepping = "SteppingConsoleApp";

    private const string Counted = "int counted = numbers.Count(n => n > 2);";

    private const string Unread = "IEnumerable<int> unread = numbers.Where(n => n > 3);";

    private static int GetColumnNumber(string filePath, int lineNumber, string marker)
    {
        string line = File.ReadLines(filePath).ElementAt(lineNumber - 1);
        int index = line.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            throw new InvalidOperationException($"Marker '{marker}' not found on line {lineNumber} in {filePath}");
        }

        return index + 1;
    }
}
