using System.Diagnostics;
using System.Globalization;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>A frame of an assembly that ships no symbols (CoreLib's, System.Linq's) is shown with source once its
/// symbols are decompiled into the folder the adapter is given: written whole or not at all, so a decompile cut short
/// (the adapter killed) or a PDB that does not load costs the next session no more than a decompile; pruned as an
/// adapter starts.</summary>
[Collection(DebugSession.Collection)]
public sealed class DecompiledSymbolsTests(ITestOutputHelper testOutputHelper) : DecompiledSymbolsSessions(testOutputHelper)
{
    /// <summary>A frame whose decompile a killed adapter cut short is resolved by the next session; a cached PDB that
    /// does not load is decompiled again; an adapter starting deletes symbols unused for a month and those never
    /// finished; a disconnect or a request while a decompile runs, CoreLib's or one taking every processor, is
    /// answered and leaves no symbols half written.</summary>
    [Fact]
    public async Task Decompiled_symbols_are_written_whole_kept_while_used_and_never_hold_a_request_or_a_disconnect()
    {
        await Flow.StepApartAsync<DecompiledSymbolsTests>("a frame whose decompile the killed adapter cut short is resolved by the next session", () => new DecompiledSymbolsTests(Output), t => t.A_frame_whose_decompile_the_killed_adapter_cut_short_is_resolved_by_the_next_session());
        await Flow.StepApartAsync<DecompiledSymbolsTests>("a cached PDB that does not load is decompiled again and a step into its code stops on its line, its text given and the decompile told", () => new DecompiledSymbolsTests(Output), t => t.A_cached_PDB_that_does_not_load_is_decompiled_again_and_a_step_into_its_code_stops_on_its_line_its_text_given_and_the_decompile_told());
        await Flow.StepApartAsync<DecompiledSymbolsTests>("a library without its PDB has it fetched from an allowed symbol server and a step into it shows its source and the next session binds there from the cache", () => new DecompiledSymbolsTests(Output), t => t.A_library_without_its_PDB_has_it_fetched_from_an_allowed_symbol_server_and_a_step_into_it_shows_its_source_and_the_next_session_binds_there_from_the_cache());
        await Flow.StepApartAsync<DecompiledSymbolsTests>("a library decompiled with downloads off is asked of the symbol servers first once they are on, one lacking it asked again only once the list changes, and one having it gives its own source", () => new DecompiledSymbolsTests(Output), t => t.A_library_decompiled_with_downloads_off_is_asked_of_the_symbol_servers_first_once_they_are_on_one_lacking_it_asked_again_only_once_the_list_changes_and_one_having_it_gives_its_own_source());
        await Flow.StepApartAsync<DecompiledSymbolsTests>("a breakpoint in a decompiled copy whose decompiled symbols are gone binds beside the symbols a symbol server gives and stops where they place it", () => new DecompiledSymbolsTests(Output), t => t.A_breakpoint_in_a_decompiled_copy_whose_decompiled_symbols_are_gone_binds_beside_the_symbols_a_symbol_server_gives_and_stops_where_they_place_it());
        await Flow.StepApartAsync<DecompiledSymbolsTests>("an adapter starting deletes symbols unused for a month and writes never finished and keeps those in use", () => new DecompiledSymbolsTests(Output), t => t.An_adapter_starting_deletes_symbols_unused_for_a_month_and_writes_never_finished_and_keeps_those_in_use());
        await Flow.StepApartAsync<DecompiledSymbolsTests>("a disconnect while CoreLib is decompiled is answered before it ends and leaves no symbols half written", () => new DecompiledSymbolsTests(Output), t => t.A_disconnect_while_CoreLib_is_decompiled_is_answered_before_it_ends_and_leaves_no_symbols_half_written());
        await Flow.StepApartAsync<DecompiledSymbolsTests>("a request and a disconnect are answered while a decompile takes every processor and the thread pool cannot grow", () => new DecompiledSymbolsTests(Output), t => t.A_request_and_a_disconnect_are_answered_while_a_decompile_takes_every_processor_and_the_thread_pool_cannot_grow());
    }

    private async Task A_frame_whose_decompile_the_killed_adapter_cut_short_is_resolved_by_the_next_session()
    {
        string cache = TestFolders.Create("symbols");
        await using (DebugSession killed = await StoppedInLinqCallback(cache))
        {
            Task<ResolveStackFrameResponse> resolving = killed.Send<ResolveStackFrameResponse>(DapCommands.ResolveStackFrame, new ResolveStackFrameArguments((await LinqFrame(killed)).Id));
            await DecompileStarted(cache, resolving);
            killed.Kill();
        }
        Assert.True(Pdbs(cache).Count == 0, $"The adapter killed mid-decompile left symbols in the cache, which the next session would take for whole: {string.Join(", ", Pdbs(cache))}");

        await using DebugSession next = await StoppedInLinqCallback(cache);
        DapStackFrame frame = await LinqFrame(next);
        Assert.False(frame.IsResolved, "System.Linq's frame had source before it was resolved: the cut-short decompile left symbols behind");
        ResolveStackFrameResponse resolved = await next.RequestAsync<ResolveStackFrameResponse>(DapCommands.ResolveStackFrame, new ResolveStackFrameArguments(frame.Id), Decompile);
        Assert.True(resolved.StackFrame.IsResolved == true && resolved.StackFrame.Line > 0 && resolved.StackFrame.Source?.Path?.EndsWith(".cs", StringComparison.Ordinal) == true,
            $"The next session's System.Linq frame was not resolved ({resolved.StackFrame.Source?.Path}:{resolved.StackFrame.Line})");
        Assert.Equal("System.Linq.Enumerable+RangeSelectIterator`2", resolved.StackFrame.DecompiledSourceInfo?.TypeFullName);
        Assert.Single(Pdbs(cache));
    }

    /// <summary>Without Just My Code a step into an assembly that ships no symbols waits for its decompile, which the client
    /// is told of from its start to its end, and the stop's frame gives the decompiled document's text, on whose line it is.</summary>
    private async Task A_cached_PDB_that_does_not_load_is_decompiled_again_and_a_step_into_its_code_stops_on_its_line_its_text_given_and_the_decompile_told()
    {
        string cache = TestFolders.Create("symbols");
        (string Path, int Line) first;
        await using (DebugSession host = await StoppedBeforeConsoleWrite(cache))
        {
            (string firstPath, int firstLine, _) = (await host.StepInAsync(thread).WaitForStoppedEvent()).ReadStopInfo();
            first = (firstPath, firstLine);
            Assert.True(host.Progress is ["Decompiling System.Console", DebugSession.ProgressEnded],
                $"The step into Console.WriteLine waited for System.Console's decompile, of which the client heard: {string.Join(", ", host.Progress)}");
            DapStackFrame top = (await host.RequestAsync<StackTraceResponse>(DapCommands.StackTrace, new StackTraceArguments(thread))).StackFrames[0];
            Assert.True(top.Source is { SourceReference: > 0, Checksums.Count: > 0 }, $"The decompiled frame's source gave no reference to its text: {top.Source}");
            string text = (await host.RequestAsync<SourceResponse>(DapCommands.Source, new SourceArguments(top.Source!.SourceReference!.Value))).Content;
            string[] lines = text.Split('\n');
            Assert.True(top.Line <= lines.Length && text.Contains("class Console", StringComparison.Ordinal),
                $"The decompiled document's text, {lines.Length} lines, is not Console's or has no line {top.Line}");
        }
        Assert.EndsWith("Console.cs", first.Path, StringComparison.Ordinal);
        // Cut short, as a write that is not atomic leaves it when its adapter is killed.
        string pdb = Assert.Single(Pdbs(cache));
        byte[] whole = File.ReadAllBytes(pdb);
        File.WriteAllBytes(pdb, whole[..(whole.Length / 2)]);

        await using DebugSession next = await StoppedBeforeConsoleWrite(cache);
        (string path, int line, _) = (await next.StepInAsync(thread).WaitForStoppedEvent()).ReadStopInfo();
        Assert.True((path, line) == first,
            $"With its cached PDB cut in half, a step into Console.WriteLine stopped at {path}:{line}, not at {first.Path}:{first.Line} as when it was first decompiled");
        Assert.True(new FileInfo(Assert.Single(Pdbs(cache))).Length > whole.Length / 2,
            "The PDB that did not load is still the one in the cache, so every session after would refuse it again");
    }

    /// <summary>Without Just My Code a step into a library whose PDB lies beside no copy of it has the PDB fetched from the
    /// symbol server the session allows, asked for by its key and its checksum as NuGet's server wants them, rather than
    /// decompiled, and stops in the library's own source, the fetch told from its start to its end; the next session takes
    /// the PDB from the cache as the library loads, asking no server, so a breakpoint in its source binds and stops.</summary>
    private async Task A_library_without_its_PDB_has_it_fetched_from_an_allowed_symbol_server_and_a_step_into_it_shows_its_source_and_the_next_session_binds_there_from_the_cache()
    {
        string cache = TestFolders.Create("symbols");
        await using ServedLibrary served = ServedLibrary.Make();
        string entry = Debuggees.Source("LinkedLibrary", "Entry.cs");
        int twice = Debuggees.Line("LinkedLibrary", "Entry.cs", "public static int Twice(int value)");

        await using (DebugSession first = DebugSession.ForLaunch(Output, cache))
        {
            await first.InitializeAsync()
                .LaunchAsync(served.Program, stopAtEntry: false, justMyCode: false, arguments: ["linked"], symbolServers: [served.Server.Root + "/"])
                .WaitForInitializedEvent();
            await first.BreakpointsAsync(Debuggees.Line("PassengerCases", "int library = LinkedLibrary.Entry.Twice(3);"), Debuggees.Source("PassengerCases", "Program.cs"))
                .ConfigurationDoneAsync();
            thread = (await first.WaitForStoppedEvent()).ThreadId!.Value;
            (string path, int line, _) = (await first.StepInAsync(thread).WaitForStoppedEvent()).ReadStopInfo();
            Assert.True(Path.GetFullPath(path) == Path.GetFullPath(entry) && line == twice,
                $"A step into LinkedLibrary.Entry.Twice, its PDB on the symbol server alone, stopped at {path}:{line}, not in its own source at {entry}:{twice}; the server was asked [{string.Join(", ", served.Asked)}]");
            Assert.True(first.Progress is ["Downloading the symbols of LinkedLibrary", DebugSession.ProgressEnded],
                $"The step waited for LinkedLibrary's symbols, of which the client heard: {string.Join(", ", first.Progress)}");
        }
        string[] heard = served.Asked;
        Assert.True(heard is [var request] && request.StartsWith(served.Key + " SHA256:", StringComparison.Ordinal),
            $"The symbol server was asked [{string.Join(", ", heard)}], not once for {served.Key} naming the PDB's checksum");
        Assert.True(Pdbs(cache) is [var kept] && Path.GetFileName(kept) == "LinkedLibrary.pdb", $"The cache keeps [{string.Join(", ", Pdbs(cache))}], not the PDB fetched");

        await using DebugSession next = DebugSession.ForLaunch(Output, cache);
        await next.InitializeAsync()
            .LaunchAsync(served.Program, stopAtEntry: false, justMyCode: true, arguments: ["linked"], symbolServers: [served.Server.Root + "/"])
            .WaitForInitializedEvent();
        await next.BreakpointsAsync(twice, entry).ConfigurationDoneAsync();
        (string stopped, int at, _) = (await next.WaitForStoppedEvent()).ReadStopInfo();
        Assert.True(Path.GetFullPath(stopped) == Path.GetFullPath(entry) && at == twice,
            $"The next session's breakpoint in LinkedLibrary's source stopped at {stopped}:{at}, not at {entry}:{twice}, where the PDB the cache keeps binds it");
        Assert.True(served.Asked.Length == 1, $"The next session asked the symbol server again, for the PDB the cache keeps: [{string.Join(", ", served.Asked)}]");
    }

    /// <summary>Without Just My Code a step into a library whose PDB lies beside no copy of it, decompiled into the cache while
    /// no symbol server was allowed, asks the servers allowed later before it reads that decompile: one that says it lacks the
    /// PDB is remembered in the cache, so the next session over the same servers asks none and reads the decompile at once,
    /// until the list changes, when it is asked again, and the server that has the PDB gives the library's own source.</summary>
    private async Task A_library_decompiled_with_downloads_off_is_asked_of_the_symbol_servers_first_once_they_are_on_one_lacking_it_asked_again_only_once_the_list_changes_and_one_having_it_gives_its_own_source()
    {
        string cache = TestFolders.Create("symbols");
        await using ServedLibrary served = ServedLibrary.Make();
        List<string> lacked = [];
        await using StandInHttp lacking = new(async exchange =>
        {
            lock (lacked)
            {
                lacked.Add(exchange.Path);
            }
            await exchange.ReplyAsync(404, "text/plain", "no such PDB");
        });
        int Lacked()
        {
            lock (lacked)
            {
                return lacked.Count;
            }
        }
        string entry = Debuggees.Source("LinkedLibrary", "Entry.cs");
        int twice = Debuggees.Line("LinkedLibrary", "Entry.cs", "public static int Twice(int value)");

        async Task<(string Path, int Line, string Progress)> StepIntoTwice(params string[] servers)
        {
            await using DebugSession session = DebugSession.ForLaunch(Output, cache);
            await session.InitializeAsync()
                .LaunchAsync(served.Program, stopAtEntry: false, justMyCode: false, arguments: ["linked"], symbolServers: servers)
                .WaitForInitializedEvent();
            await session.BreakpointsAsync(Debuggees.Line("PassengerCases", "int library = LinkedLibrary.Entry.Twice(3);"), Debuggees.Source("PassengerCases", "Program.cs"))
                .ConfigurationDoneAsync();
            thread = (await session.WaitForStoppedEvent()).ThreadId!.Value;
            (string path, int line, _) = (await session.StepInAsync(thread).WaitForStoppedEvent()).ReadStopInfo();
            return (path, line, string.Join(", ", session.Progress));
        }

        (string Path, int Line, string Progress) off = await StepIntoTwice();
        Assert.True(DecompiledDocuments.Of(off.Path) is { Assembly: "LinkedLibrary" },
            $"A step into LinkedLibrary, no symbol server allowed, stopped at {off.Path}:{off.Line}, not in its decompiled code");

        (string Path, int Line, string Progress) missed = await StepIntoTwice(lacking.Root + "/");
        Assert.True((missed.Path, missed.Line) == (off.Path, off.Line) && Lacked() == 1 && missed.Progress == $"Downloading the symbols of LinkedLibrary, {DebugSession.ProgressEnded}",
            $"With a symbol server allowed that lacks LinkedLibrary's PDB, asked {Lacked()} times, a step into it waited for [{missed.Progress}] and stopped at {missed.Path}:{missed.Line}, "
            + $"not once for the download, then in the decompile the cache kept, at {off.Path}:{off.Line}");

        (string Path, int Line, string Progress) remembered = await StepIntoTwice(lacking.Root + "/");
        Assert.True((remembered.Path, remembered.Line) == (off.Path, off.Line) && Lacked() == 1 && remembered.Progress.Length == 0,
            $"The next session over the same symbol server, which said it lacks LinkedLibrary's PDB, asked it {Lacked() - 1} times more, waited for [{remembered.Progress}] "
            + $"and stopped at {remembered.Path}:{remembered.Line}, where it asks nothing and stops in the decompile at once, at {off.Path}:{off.Line}");

        (string Path, int Line, string Progress) own = await StepIntoTwice(lacking.Root + "/", served.Server.Root + "/");
        Assert.True(Lacked() == 2 && served.Asked.Length == 1,
            $"With the list of symbol servers changed, the one lacking LinkedLibrary's PDB was asked {Lacked() - 1} times more and the one having it {served.Asked.Length} times, not once each");
        Assert.True(Path.GetFullPath(own.Path) == Path.GetFullPath(entry) && own.Line == twice,
            $"With a symbol server allowed that has LinkedLibrary's PDB, a step into it, its decompile in the cache, stopped at {own.Path}:{own.Line}, not in its own source at {entry}:{twice}");
    }

    /// <summary>A breakpoint set in a library's decompiled document, in a later session whose cache no longer has the
    /// decompiled symbols and whose symbol server gives the library's own, binds by the decompiled symbols, made again and
    /// read beside the library's own, at the method and IL offset they place it, and the program stops there, shown in the
    /// library's own source where its symbols place that code.</summary>
    private async Task A_breakpoint_in_a_decompiled_copy_whose_decompiled_symbols_are_gone_binds_beside_the_symbols_a_symbol_server_gives_and_stops_where_they_place_it()
    {
        await using ServedLibrary served = ServedLibrary.Make();
        string entry = Debuggees.Source("LinkedLibrary", "Entry.cs");
        int twice = Debuggees.Line("LinkedLibrary", "Entry.cs", "public static int Twice(int value)");
        int call = Debuggees.Line("PassengerCases", "int library = LinkedLibrary.Entry.Twice(3);");
        string program = Debuggees.Source("PassengerCases", "Program.cs");
        (string Path, int Line) decompiled;
        await using (DebugSession first = DebugSession.ForLaunch(Output, TestFolders.Create("symbols")))
        {
            await first.InitializeAsync()
                .LaunchAsync(served.Program, stopAtEntry: false, justMyCode: false, arguments: ["linked"])
                .WaitForInitializedEvent();
            await first.BreakpointsAsync(call, program).ConfigurationDoneAsync();
            thread = (await first.WaitForStoppedEvent()).ThreadId!.Value;
            (string path, int line, _) = (await first.StepInAsync(thread).WaitForStoppedEvent()).ReadStopInfo();
            decompiled = (path, line);
        }
        Assert.True(DecompiledDocuments.Of(decompiled.Path) is { Assembly: "LinkedLibrary" },
            $"A step into LinkedLibrary, no symbol server allowed, stopped at {decompiled.Path}:{decompiled.Line}, not in its decompiled code");

        await using DebugSession next = DebugSession.ForLaunch(Output, TestFolders.Create("symbols"));
        await next.InitializeAsync()
            .LaunchAsync(served.Program, stopAtEntry: false, justMyCode: false, arguments: ["linked"], symbolServers: [served.Server.Root + "/"])
            .WaitForInitializedEvent();
        Task<SetBreakpointsResponse> InDecompiled() => next.RequestAsync<SetBreakpointsResponse>(DapCommands.SetBreakpoints,
            new SetBreakpointsArguments(new DapSource { Path = decompiled.Path }, [new DapSourceBreakpoint(decompiled.Line)]));
        int id = Assert.Single((await InDecompiled()).Breakpoints).Id!.Value;
        await next.BreakpointsAsync(call, program).ConfigurationDoneAsync();
        thread = (await next.WaitForStoppedEvent()).ThreadId!.Value;
        // Asked again as it is: its answer says whether it bound already, its change heard otherwise.
        if (Assert.Single((await InDecompiled()).Breakpoints) is not { Verified: true })
        {
            await next.WaitForEvent<BreakpointEvent>(e => e.Breakpoint.Id == id && e.Breakpoint.Verified);
        }
        StoppedEvent stop = await next.ContinueAsync().WaitForStoppedEvent();
        (string stopped, int at, _) = stop.ReadStopInfo();
        Assert.True(stop.HitBreakpointIds?.Contains(id) == true && Path.GetFullPath(stopped) == Path.GetFullPath(entry) && at == twice,
            $"The breakpoint at {decompiled.Path}:{decompiled.Line}, its decompiled symbols gone and LinkedLibrary's own given by the symbol server, "
            + $"stopped at {stopped}:{at} (breakpoints [{string.Join(", ", stop.HitBreakpointIds ?? [])}]), not as breakpoint {id} at {entry}:{twice}; the server was asked [{string.Join(", ", served.Asked)}]");
    }

    private async Task An_adapter_starting_deletes_symbols_unused_for_a_month_and_writes_never_finished_and_keeps_those_in_use()
    {
        string cache = TestFolders.Create("symbols");
        string stale = Plant(cache, "Old.Library.pdb", TimeSpan.FromDays(40));
        string recent = Plant(cache, "Recent.Library.pdb", TimeSpan.FromDays(3));
        string abandoned = Plant(cache, "Killed.Library.pdb.0a1b.tmp", TimeSpan.FromHours(2));
        string writing = Plant(cache, "Writing.Library.pdb.2c3d.tmp", TimeSpan.FromMinutes(1));

        await using DebugSession host = await DebugSession.ForLaunch(Output, cache).InitializeAsync();
        // Read once the adapter says it pruned, never as the files go, before the folders they leave empty.
        string Pruned() => host.EngineLog().Split('\n').FirstOrDefault(line => line.Contains("Symbol cache: ", StringComparison.Ordinal)
            && line.Contains(" pruned", StringComparison.Ordinal) && line.Contains(cache, StringComparison.Ordinal))?.Trim() ?? "";
        Assert.True(await Waiting.UntilAsync(() => Pruned().Length > 0, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(50)),
            $"The adapter had not said it pruned in {TimeSpan.FromSeconds(30).Scaled().TotalSeconds} s{(File.Exists(stale) ? ", symbols unused for 40 days still there" : "")}");
        Assert.False(File.Exists(stale), $"Symbols unused for 40 days were kept: {Pruned()}");
        Assert.False(File.Exists(abandoned), $"A temporary file 2 hours old, a write that never finished, was kept: {Pruned()}");
        Assert.True(File.Exists(recent), "Symbols used 3 days ago were pruned");
        Assert.True(File.Exists(writing), "A temporary file a minute old, which another adapter may still be writing, was pruned");
        Assert.False(Directory.Exists(Path.GetDirectoryName(Path.GetDirectoryName(stale))), "The pruned entry's folders were left behind, empty");
        Assert.False(Directory.Exists(Path.GetDirectoryName(Path.GetDirectoryName(abandoned))), "The folders of the write that never finished were left behind, empty");
    }

    /// <summary>A decompile runs off the engine's lock: a request and a disconnect made while CoreLib is decompiled, which
    /// takes a minute or more, are answered before it ends, and leave no symbols half written.</summary>
    private async Task A_disconnect_while_CoreLib_is_decompiled_is_answered_before_it_ends_and_leaves_no_symbols_half_written()
    {
        string cache = TestFolders.Create("symbols");
        await using DebugSession host = await StoppedInCoreLibCallback(cache);
        DapStackFrame coreLib = await Frame(host, "System.Private.CoreLib.dll!System.Collections.Generic.List<int>.ForEach");
        Task<ResolveStackFrameResponse> resolving = host.Send<ResolveStackFrameResponse>(DapCommands.ResolveStackFrame, new ResolveStackFrameArguments(coreLib.Id));
        await DecompileStarted(cache, resolving);

        Assert.NotEmpty((await host.RequestAsync<ThreadsResponse>(DapCommands.Threads, limit: Decompile)).Threads);
        Assert.False(resolving.IsCompleted, "CoreLib's frame was resolved before a request made meanwhile was answered: the request waited for the decompile");
        Assert.True(await host.DisconnectAsync(Decompile), "The disconnect went unanswered while CoreLib was decompiled, so an IDE would kill the adapter");
        Assert.False(resolving.IsCompletedSuccessfully, "CoreLib's frame was resolved before the disconnect was answered: the disconnect waited for the decompile");
        Assert.True(Pdbs(cache).Count == 0, $"The session ended mid-decompile left symbols in the cache, which the next would take for whole: {string.Join(", ", Pdbs(cache))}");
    }

    /// <summary>A decompile taking every processor of an adapter whose thread pool cannot grow past them, as CoreLib's does on
    /// a busy machine, and a request and a disconnect made while it runs: each thread of the decompile is held after its
    /// first file until the session ends.</summary>
    private async Task A_request_and_a_disconnect_are_answered_while_a_decompile_takes_every_processor_and_the_thread_pool_cannot_grow()
    {
        const int processors = 8;
        string count = processors.ToString(CultureInfo.InvariantCulture);
        string cache = TestFolders.Create("symbols");
        await using DebugSession host = await StoppedInCoreLibCallback(cache, new Dictionary<string, string>
        {
            [AdapterEnvironment.HoldDecompileVariable] = "1",
            ["DOTNET_PROCESSOR_COUNT"] = count,
            // Read in hex, which a number below ten is written alike in.
            ["DOTNET_ThreadPool_ForceMaxWorkerThreads"] = count,
        });
        DapStackFrame coreLib = await Frame(host, "System.Private.CoreLib.dll!System.Collections.Generic.List<int>.ForEach");
        Task<ResolveStackFrameResponse> resolving = host.Send<ResolveStackFrameResponse>(DapCommands.ResolveStackFrame, new ResolveStackFrameArguments(coreLib.Id));
        // Lines of this session's own, whatever else a kept log holds.
        string held = $"a thread decompiling for {Path.Combine(cache, "System.Private.CoreLib")}";
        int Held() => host.EngineLog().Split('\n').Count(line => line.Contains(held, StringComparison.Ordinal));
        await Waiting.UntilAsync(() => Held() >= processors || resolving.IsCompleted, TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(20));
        Assert.True(Held() == processors,
            $"{Held()} of the decompile's {processors} threads came to its files: it waits for threads of the pool that answers the adapter's requests, so a request made while it runs waits for it to end");

        Assert.NotEmpty((await host.RequestAsync<ThreadsResponse>(DapCommands.Threads)).Threads);
        Assert.True(await host.DisconnectAsync(DebugSession.RequestLimit), "The disconnect went unanswered while CoreLib was decompiled, so an IDE would kill the adapter");
        Assert.False(resolving.IsCompletedSuccessfully, "CoreLib's frame was resolved though its decompile was held until the session ended");
        Assert.True(Pdbs(cache).Count == 0, $"The session ended mid-decompile left symbols in the cache, which the next would take for whole: {string.Join(", ", Pdbs(cache))}");
    }
}

/// <summary>The programs the decompiled symbols' tests stop, each adapter given a cache folder of the test's own, and what
/// they read of its stack and its cache.</summary>
public abstract class DecompiledSymbolsSessions(ITestOutputHelper testOutputHelper)
{
    /// <summary>The test's output, which its debug sessions write to.</summary>
    protected ITestOutputHelper Output => testOutputHelper;

    /// <summary>The longest a decompile may take on a slow runner.</summary>
    protected static readonly TimeSpan Decompile = TimeSpan.FromMinutes(3);

    protected int thread;

    /// <summary>A file in an entry's folder of a cache (NAME/MVID/FILE), last written as long ago as given.</summary>
    protected static string Plant(string cache, string file, TimeSpan ago)
    {
        string name = file[..file.IndexOf(".pdb", StringComparison.Ordinal)];
        string path = Path.Combine(cache, name, Guid.NewGuid().ToString("N"), file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[1024]);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow - ago);
        return path;
    }

    /// <summary>PassengerCases launched to its callback from List.ForEach, the frame below CoreLib's, the adapter given
    /// <paramref name="environment"/> over the run's.</summary>
    protected async Task<DebugSession> StoppedInCoreLibCallback(string cache, IReadOnlyDictionary<string, string>? environment = null)
    {
        DebugSession host = DebugSession.ForLaunch(testOutputHelper, cache, environment);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["corelib"])
            .WaitForInitializedEvent();
        int called = Debuggees.Line("PassengerCases", "Console.WriteLine($\"called by CoreLib with {value}\");");
        await host.BreakpointsAsync(called, Debuggees.Source("PassengerCases", "Program.cs")).ConfigurationDoneAsync();
        thread = (await host.WaitForStoppedEvent()).ThreadId!.Value;
        return host;
    }

    /// <summary>DebuggableConsoleApp attached to at its selector, which System.Linq's iterator calls.</summary>
    protected Task<DebugSession> StoppedInLinqCallback(string cache) =>
        StoppedAt(cache, Debuggees.Source("DebuggableConsoleApp", "ClassWithBclCall.cs"), 12);

    /// <summary>DebuggableConsoleApp attached to without Just My Code, at its call of Console.WriteLine.</summary>
    protected Task<DebugSession> StoppedBeforeConsoleWrite(string cache) =>
        StoppedAt(cache, Debuggees.Source("DebuggableConsoleApp", "MyClass.cs"), 15);

    protected async Task<DebugSession> StoppedAt(string cache, string source, int line)
    {
        DebugSession host = DebugSession.ForAttach(testOutputHelper, startSuspended: true, out Process program, cache);
        await host
            .InitializeAsync()
            .AttachAsync(program.Id, justMyCode: false)
            .WaitForInitializedEvent();
        await host.BreakpointsAsync([line], source)
            .ConfigurationDoneAsync()
            .ResumeRuntimeAsync(program.Id, startSuspended: true);
        thread = (await host.WaitForStoppedEvent()).ThreadId!.Value;
        return host;
    }

    protected Task<DapStackFrame> LinqFrame(DebugSession host) => Frame(host, "System.Linq.dll!");

    protected async Task<DapStackFrame> Frame(DebugSession host, string named)
    {
        StackTraceResponse stack = await host.StackTraceAsync(thread, levels: null);
        return stack.StackFrames.FirstOrDefault(frame => frame.Name.StartsWith(named, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"No frame of {named} on the stack: {string.Join(" < ", stack.StackFrames.Select(frame => frame.Name))}");
    }

    /// <summary>Waits for the decompile's temporary file in the cache, the sign that it is under way.</summary>
    protected static async Task DecompileStarted(string cache, Task resolving)
    {
        bool Started() => Directory.EnumerateFiles(cache, "*.tmp", SearchOption.AllDirectories).Any();
        await Waiting.UntilAsync(() => Started() || resolving.IsCompleted, TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(20));
        if (Started())
        {
            return;
        }
        if (resolving.IsCompleted)
        {
            await resolving;
            throw new InvalidOperationException("The frame was resolved before its decompile was seen to start");
        }
        throw new TimeoutException($"No decompile started in {TimeSpan.FromSeconds(60).Scaled().TotalSeconds} s of resolveStackFrame");
    }

    protected static List<string> Pdbs(string cache) => [.. Directory.EnumerateFiles(cache, "*.pdb", SearchOption.AllDirectories)];

    /// <summary>PassengerCases copied without LinkedLibrary's PDB, which a stand-in symbol server holds, giving it only to a
    /// request by its key that names its checksum, as NuGet's server does; each request it heard kept.</summary>
    protected sealed class ServedLibrary : IAsyncDisposable
    {
        private readonly List<string> asked = [];

        private ServedLibrary(string program, string key, byte[] pdb)
        {
            Program = program;
            Key = key;
            Server = new StandInHttp(async exchange =>
            {
                lock (asked)
                {
                    asked.Add($"{exchange.Path} {exchange.Header("SymbolChecksum")}");
                }
                await (exchange.Path == key && exchange.Header("SymbolChecksum") is { Length: > 0 }
                    ? exchange.ReplyAsync(200, "application/octet-stream", pdb) : exchange.ReplyAsync(404, "text/plain", "no such PDB"));
            });
        }

        /// <summary>The copy's PassengerCases.dll.</summary>
        public string Program { get; }

        /// <summary>The PDB's path on the symbol server, by its key.</summary>
        public string Key { get; }

        public StandInHttp Server { get; }

        /// <summary>Each request the server heard: its path and the checksum it named.</summary>
        public string[] Asked
        {
            get
            {
                lock (asked)
                {
                    return [.. asked];
                }
            }
        }

        public static ServedLibrary Make()
        {
            string program = TestFolders.Create("served");
            string built = Path.GetDirectoryName(Debuggees.Program("PassengerCases"))!;
            foreach (string file in Directory.EnumerateFiles(built, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(program, Path.GetRelativePath(built, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            string library = Path.Combine(program, "LinkedLibrary.pdb");
            byte[] pdb = File.ReadAllBytes(library);
            File.Delete(library);
            Guid id;
            using (System.Reflection.PortableExecutable.PEReader pe = new(File.OpenRead(Path.Combine(program, "LinkedLibrary.dll"))))
            {
                id = pe.ReadCodeViewDebugDirectoryData(pe.ReadDebugDirectory().First(e => e.Type == System.Reflection.PortableExecutable.DebugDirectoryEntryType.CodeView)).Guid;
            }
            return new ServedLibrary(Path.Combine(program, "PassengerCases.dll"), $"/LinkedLibrary.pdb/{id:N}FFFFFFFF/LinkedLibrary.pdb", pdb);
        }

        public ValueTask DisposeAsync() => Server.DisposeAsync();
    }
}
