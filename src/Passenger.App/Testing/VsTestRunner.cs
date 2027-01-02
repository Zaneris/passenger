using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using Microsoft.TestPlatform.VsTestConsole.TranslationLayer;
using Microsoft.VisualStudio.TestPlatform.ObjectModel;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Client;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Client.Interfaces;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Logging;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;
using VsOutcome = Microsoft.VisualStudio.TestPlatform.ObjectModel.TestOutcome;
using VsResult = Microsoft.VisualStudio.TestPlatform.ObjectModel.TestResult;

namespace Passenger.App.Testing;

/// <summary>Tests found and run through VSTest: the vstest.console of the SDK the folder builds with (its global.json's),
/// driven through VSTest's own translation layer, so every framework with a VSTest adapter (xUnit, NUnit, MSTest) is
/// found and run with its source locations and results. VSTest's test cases stay in here, each told as the IDE's own
/// test and its results as outcomes. What VSTest warns of or fails with is in the logs folder's vstest.log, and with
/// Trace protocol messages on every message it sends.</summary>
public sealed class VsTestRunner : ITestRunner
{
    /// <summary>Names a file for VSTest's own diagnostic log, for a run that goes wrong inside it.</summary>
    [IdentifierHome]
    public const string LogVariable = "PASSENGER_VSTEST_LOG";

    /// <summary>The translation layer's constructor that names the dotnet running vstest.console.dll: the public ones run
    /// the .dll under this process's own executable, which is right inside dotnet and wrong under Passenger's apphost (it
    /// would start Passenger again). It is internal to the package version pinned, so a version without it fails every
    /// run with this message.</summary>
    private static readonly ConstructorInfo? NamesHost = typeof(VsTestConsoleWrapper).GetConstructor(
        BindingFlags.Instance | BindingFlags.NonPublic, [typeof(string), typeof(string), typeof(ConsoleParameters)]);

    /// <summary>How long a discovery told to stop has to say it has, before the runner is taken for stuck (an adapter that
    /// never returns) and ended, its test hosts with it.</summary>
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(10);

    /// <summary>How long a run told to stop has to end after the test under way, before it is aborted, its test hosts ended.</summary>
    private static readonly TimeSpan CancelLimit = TimeSpan.FromSeconds(2);

    /// <summary>How long a run aborted has to end, before vstest.console is taken for stuck and ended, its test hosts with it.</summary>
    private static readonly TimeSpan AbortLimit = TimeSpan.FromSeconds(3);

    /// <summary>The run settings' name for the dotnet that runs a test host.</summary>
    private const string DotnetHostPath = "DotNetHostPath";

    /// <summary>The run settings' name for the folders adapters are looked for in beside the tests' own.</summary>
    private const string AdaptersPaths = "TestAdaptersPaths";

    private readonly string consolePath;
    private readonly string host;
    private readonly string folder;

    /// <summary>The sessions of vstest.console the runner asks, one for each set of adapters' folders given (none for the empty),
    /// another taken once a stopped run left one stuck. A session keeps every adapter it was ever given and runs all tests with
    /// the highest version of a name, so an older one, as MSTest 1.4's beside 2.2's, needs one of its own.</summary>
    private readonly ConcurrentDictionary<string, VsTestConsoleWrapper> sessions = new(StringComparer.Ordinal);

    private volatile bool ended;

    /// <summary>The test cases discovered, by the id of the test each was told as.</summary>
    private readonly TestCatalog<TestCase> cases = new();

    /// <summary>The run settings file each assembly looked at runs with, by its path; null for none.</summary>
    private readonly Dictionary<string, string?> settingsOf = new(StringComparer.Ordinal);

    /// <summary>The .NET each assembly looked at runs on where the one running vstest.console lacks its runtime, or the person's
    /// own has it (<see cref="ProgramRuntimes"/>), by its path; null for none.</summary>
    private readonly Dictionary<string, DotnetFound?> runsOn = new(StringComparer.Ordinal);

    /// <summary>The folders of the adapters each assembly's packages.config brings, apart by semicolons, by its path.</summary>
    private readonly Dictionary<string, string> adaptersOf = new(StringComparer.Ordinal);

    /// <summary>The assemblies looked at that are a Godot game's, whose GdUnit4 tests run on Godot, by their paths.</summary>
    private readonly HashSet<string> games = new(StringComparer.Ordinal);

    private VsTestRunner(string consolePath, string host, string folder, VsTestConsoleWrapper console)
    {
        this.consolePath = consolePath;
        this.host = host;
        this.folder = folder;
        sessions[string.Empty] = console;
    }

    /// <summary>A runner for a folder: vstest.console from the SDK `dotnet --version` names there (<see cref="Dotnet.SdkAsync"/>),
    /// saying why when it names none.</summary>
    public static async Task<ITestRunner> StartAsync(string folder, CancellationToken cancellation = default)
    {
        string sdk;
        try
        {
            sdk = await Dotnet.SdkAsync(folder, cancellation);
        }
        catch (InvalidOperationException unnamed)
        {
            throw new RefusedException(TestingWords.VsTestNoSdk(SystemFailures.Of(unnamed)), unnamed);
        }
        string host = Dotnet.Host(folder);
        string console = System.IO.Path.Combine(Dotnet.Root(folder), "sdk", sdk, "vstest.console.dll");
        if (!File.Exists(console))
        {
            throw new HelperMissingException(TestingWords.VsTestMissing(Words.Verbatim(sdk)), console);
        }
        VsTestRunner runner = new(console, host, folder, await SessionAsync(console, host, folder));
        IdeLog.Write(IdeLog.Tests, $"vstest.console of the SDK {sdk} started for {folder}");
        if (cancellation.IsCancellationRequested)
        {
            // Stopped while it started: it ends now, rather than run idle until the IDE does.
            IdeErrors.Observe(BackgroundWork.Unheld(runner.Dispose));
            cancellation.ThrowIfCancellationRequested();
        }
        return runner;
    }

    /// <summary>vstest.console started for a folder, run by the dotnet given, its session begun.</summary>
    [VerbatimWords("VSTest's own conversation answered wrongly, which only a change of VSTest's reaches and the log names")]
    private static async Task<VsTestConsoleWrapper> SessionAsync(string console, string host, string folder)
    {
        ConsoleParameters parameters = new()
        {
            InheritEnvironmentVariables = true,
            // Inherited by every test host it starts: no telemetry sent that the person has not asked for, and the folder's .NET found by what a test starts.
            EnvironmentVariables = ChildProcesses.NamingRuntime(ChildProcesses.SendingNoTelemetry(variables: null), folder).ToDictionary(v => v.Key, string? (v) => v.Value),
        };
        if (Environment.GetEnvironmentVariable(LogVariable) is { Length: > 0 } logFile)
        {
            parameters.LogFilePath = logFile;
            parameters.TraceLevel = TraceLevel.Verbose;
        }
        VsTestConsoleWrapper wrapper = NamesHost?.Invoke([console, host, parameters]) as VsTestConsoleWrapper
            ?? throw new InvalidOperationException(
                $"VSTest's translation layer {typeof(VsTestConsoleWrapper).Assembly.GetName().Version} cannot be told which dotnet runs vstest.console: VsTestRunner must follow its constructors");
        // Its async calls wait for the handshake before starting vstest.console, so for ever: the blocking one, on a worker.
        await Told(BackgroundWork.Run(wrapper.StartSession));
        return wrapper;
    }

    /// <summary>The session that knows no adapters' folders but these, started the first time they are asked for.</summary>
    private async Task<VsTestConsoleWrapper> SessionWithAsync(string adapters)
    {
        if (sessions.TryGetValue(adapters, out VsTestConsoleWrapper? known))
        {
            return known;
        }
        VsTestConsoleWrapper session = await SessionAsync(consolePath, host, folder);
        sessions[adapters] = session;
        if (ended)
        {
            // The runner ended while it started.
            await BackgroundWork.Unheld(() => End(session));
        }
        return session;
    }

    public bool IsUsable { get; private set; } = true;

    /// <summary>The tests in built test assemblies, as their adapters find them, each with its project's run settings, and
    /// those VSTest could not look through, with what it said. Canceled, VSTest stops finding them and ends its test hosts;
    /// one that does not within a few seconds leaves the runner unusable, to be ended.</summary>
    public async Task<FoundTests> DiscoverAsync(IReadOnlyList<TestAssembly> assemblies, Action<Words>? log = null, CancellationToken cancel = default)
    {
        List<TestCase> found = [];
        List<UnfoundTests> unfound = [];
        Dictionary<string, LookSaid> said = new(StringComparer.Ordinal);
        List<(TestAssembly Assembly, DotnetFound? Runs, Words? Without)> started = await BackgroundWork.Run(() => assemblies.Select(a => (a, RunsOn(a, out Words? without), without ?? TestAssemblies.WithoutRunner(a))).ToList(), cancel);
        unfound.AddRange(started.Where(s => s.Without is not null).Select(s => new UnfoundTests(s.Assembly, s.Without!)));
        foreach (IGrouping<(string? File, DotnetFound? Runs, string Adapters), TestAssembly> group in started.Where(s => s.Without is null)
            .GroupBy(s => (s.Assembly.RunSettings, s.Runs, string.Join(';', s.Assembly.Adapters)), s => s.Assembly))
        {
            foreach (TestAssembly assembly in group)
            {
                settingsOf[assembly.Path] = group.Key.File;
                runsOn[assembly.Path] = group.Key.Runs;
                adaptersOf[assembly.Path] = group.Key.Adapters;
                if (assembly.Project.GodotFolder is not null)
                {
                    games.Add(assembly.Path);
                }
                else
                {
                    games.Remove(assembly.Path);
                }
            }
            string settings = await BackgroundWork.Run(() => Settings(null, log, group.Key.File, [], false, runs: group.Key.Runs, adapters: group.Key.Adapters), cancel);
            (List<TestCase> cases, List<UnfoundTests> missed, IReadOnlyList<string> notable) = await DiscoverWith(await SessionWithAsync(group.Key.Adapters), [.. group.DistinctBy(a => a.Path, PathNames.Comparer)], settings, log, cancel);
            found.AddRange(cases);
            unfound.AddRange(missed);
            bool filtered = settings.Contains("<TestCaseFilter>", StringComparison.Ordinal);
            foreach (TestAssembly assembly in group)
            {
                string? complaint = notable.FirstOrDefault(line => line.Contains(assembly.Path, StringComparison.OrdinalIgnoreCase));
                if (filtered || complaint is not null)
                {
                    said[assembly.Path] = new LookSaid(filtered, complaint);
                }
            }
        }
        return new FoundTests(await BackgroundWork.Run(() => Tell(assemblies, found)), unfound) { Said = said };
    }

    /// <summary>The test cases in assemblies, found with these settings in one discovery, and the assemblies whose tests could
    /// not be found. A discovery aborted (a test host that cannot start) ends VSTest's look at every assembly it has yet to
    /// look through, so each it did not look through whole is looked through again alone: one aborted alone is one whose
    /// tests cannot be found, said with VSTest's words; what the first look said is not said again. With every warning and error said.</summary>
    private async Task<(List<TestCase> Found, List<UnfoundTests> Unfound, IReadOnlyList<string> Notable)> DiscoverWith(VsTestConsoleWrapper session, IReadOnlyList<TestAssembly> assemblies,
        string settings, Action<Words>? log, CancellationToken cancel)
    {
        Looked all = await LookAsync(session, [.. assemblies.Select(a => a.Path)], settings, log, cancel);
        if (!all.Aborted)
        {
            return ([.. all.Found], [], all.Notable);
        }
        if (assemblies is [{ } only])
        {
            return ([.. all.Found], [UnfoundTests.Of(only, all.Said)], all.Notable);
        }
        HashSet<string> whole = new(all.Whole, PathNames.Comparer);
        HashSet<string> saidOnce = new(all.Notable, StringComparer.Ordinal);
        Action<Words>? saidAgain = log is null ? null : line =>
        {
            if (!saidOnce.Contains(line.English))
            {
                log(line);
            }
        };
        List<TestCase> found = [.. all.Found.Where(test => whole.Contains(test.Source))];
        List<UnfoundTests> unfound = [];
        List<string> notable = [.. all.Notable];
        List<TestAssembly> again = [.. assemblies.Where(a => !whole.Contains(a.Path))];
        IdeLog.Write(IdeLog.Tests, $"Discovery aborted: {Plural.Of(again.Count, "assembly", "assemblies")} looked through again, each alone");
        foreach (TestAssembly assembly in again)
        {
            Looked alone = await LookAsync(session, [assembly.Path], settings, saidAgain, cancel);
            found.AddRange(alone.Found);
            notable.AddRange(alone.Notable);
            if (alone.Aborted)
            {
                unfound.Add(UnfoundTests.Of(assembly, alone.Said));
            }
        }
        return (found, unfound, notable);
    }

    /// <summary>One discovery of assemblies with these settings: what VSTest found and said.</summary>
    private async Task<Looked> LookAsync(VsTestConsoleWrapper session, List<string> assemblies, string settings, Action<Words>? log, CancellationToken cancel)
    {
        Discovery handler = new(log);
        // The blocking call returns once VSTest has told the handler discovery is complete, stopped or not.
        Task discovering = BackgroundWork.Run(() => session.DiscoverTests(assemblies, settings, new TestPlatformOptions(), handler));
        // Not held, off the canceller's thread: the stop is said by discovery's own end.
        using (cancel.Register(() => IdeErrors.Observe(BackgroundWork.Unheld(session.CancelDiscovery))))
        {
            try
            {
                await Told(discovering.WaitAsync(cancel));
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                try
                {
                    await discovering.WaitAsync(StopLimit);
                }
                catch (TimeoutException)
                {
                    IsUsable = false;
                    IdeErrors.Observe(LetGoAsync(discovering));
                }
                catch (Exception error) when (error is IOException or InvalidOperationException or TestPlatformException)
                {
                }
                throw;
            }
        }
        return await handler.Done.Task;
    }

    /// <summary>Runs tests, their outcomes told a batch at a time as VSTest sends them; done when the run ends, with its
    /// time and whether it was stopped, which cancellation does, keeping the outcomes of what has run. The tests of each
    /// project's run settings run with them, the environment given set in the test hosts VSTest starts as the settings'
    /// EnvironmentVariables are.</summary>
    public async Task<RunSummary> RunAsync(IReadOnlyList<TestItem> tests, Action<IReadOnlyList<TestOutcome>> outcomes, Action<Words>? log = null,
        ITestDebugLauncher? debugger = null, IReadOnlyDictionary<string, string>? environment = null, GodotStart? godot = null, CoverageRun? coverage = null, CancellationToken cancel = default)
    {
        // xUnit gives a test the same id in each target framework's assembly: its assembly tells them apart.
        Dictionary<(Guid, string), TestItem> running = [];
        List<TestCase> chosen = [];
        foreach (TestItem test in tests)
        {
            if (cases.Of(test) is { } found && running.TryAdd((found.Id, found.Source), test))
            {
                chosen.Add(found);
            }
        }
        RunSummary? summary = null;
        // A Godot game's tests run apart, its GdUnit4's Godot given Settings' arguments, and headless where nobody sees Passenger.
        foreach (IGrouping<(string? File, bool Game, DotnetFound? Runs, string Adapters), TestCase> group in chosen.GroupBy(c => (settingsOf.GetValueOrDefault(cases.Canonical(c.Source)),
            games.Contains(cases.Canonical(c.Source)), runsOn.GetValueOrDefault(cases.Canonical(c.Source)), adaptersOf.GetValueOrDefault(cases.Canonical(c.Source)) ?? string.Empty)))
        {
            bool headless = group.Key.Game && PassengerApp.ShowsNoWindow;
            IReadOnlyList<string> arguments = group.Key.Game ? godot?.Arguments ?? [] : [];
            // A Godot game's tests run in Godot, and a debugged host's code stays as built for the debugger and Hot Reload.
            CoverageRun? measured = coverage is not null && (group.Key.Game || debugger is not null) ? null : coverage;
            if (coverage is not null && measured is null)
            {
                coverage.Missed(group.Key.Game ? Refusals.CoverageInGodot : Refusals.CoverageDebugged);
            }
            // Debugged, each test assembly's host is started for it, with its own hook for Hot Reload, one at a time.
            List<(List<TestCase> Cases, TestHostReload? Reload)> parts = debugger is not null && !group.Key.Game
                ? [.. group.GroupBy(c => c.Source, StringComparer.Ordinal)
                    .Select(each => (Cases: each.ToList(), Reload: debugger.Reload(each.Key, environment ?? new Dictionary<string, string>())))]
                : [(group.ToList(), null)];
            bool stopped = false;
            foreach ((List<TestCase> cases, TestHostReload? reload) in parts)
            {
                // Its host recorded from its start where recording is on, its recorder's region made as it is about to start.
                (RecorderRegion Region, IReadOnlyDictionary<string, string> Variables)? recorded = debugger is not null && !group.Key.Game
                    ? debugger.Recorder(environment ?? new Dictionary<string, string>()) : null;
                Dictionary<string, string>? given = reload is null && recorded is null ? environment?.ToDictionary() : new(environment ?? new Dictionary<string, string>());
                foreach ((string name, string value) in (reload?.Variables ?? new Dictionary<string, string>()).Concat(recorded?.Variables ?? new Dictionary<string, string>()))
                {
                    given![name] = value;
                }
                // Recorded without Hot Reload's hook, the hook only places the entry each thread starts through, which recording moves.
                if (reload is null && recorded is not null && cases.Count > 0)
                {
                    given = new(Debugging.UpdateHandlerHook.PlacingInTestHost(cases[0].Source, given!));
                }
                string settings = await BackgroundWork.Run(() => Settings(given, log, group.Key.File, arguments, headless, measured, group.Key.Runs, group.Key.Adapters), cancel);
                RunSummary part = await RunWith(group.Key.Adapters, cases, settings, running, outcomes, log, debugger, environment, measured, cancel, reload, recorded?.Region);
                summary = summary is null ? part : summary.And(part);
                if (stopped = part.Canceled)
                {
                    break;
                }
            }
            if (stopped)
            {
                break;
            }
        }
        return summary ?? new RunSummary(TimeSpan.Zero, cancel.IsCancellationRequested, false, null);
    }

    /// <summary>Runs test cases with these settings (<see cref="RunAsync"/>).</summary>
    private async Task<RunSummary> RunWith(string adapters, List<TestCase> chosen, string settings, Dictionary<(Guid, string), TestItem> running, Action<IReadOnlyList<TestOutcome>> outcomes,
        Action<Words>? log, ITestDebugLauncher? debugger, IReadOnlyDictionary<string, string>? environment, CoverageRun? coverage, CancellationToken cancel, TestHostReload? reload = null,
        RecorderRegion? recorder = null)
    {
        DebugLauncher? launcher = debugger is null ? null : new DebugLauncher(debugger, environment, reload, recorder);
        try
        {
            return await RunWith(adapters, chosen, settings, running, outcomes, log, launcher, coverage, cancel);
        }
        finally
        {
            // A hook or a recorder's region no attach took (its host never started, or started no debugger) is let go here.
            if (launcher is not { Attached: true })
            {
                reload?.Hook.Dispose();
                recorder?.Dispose();
            }
        }
    }

    private async Task<RunSummary> RunWith(string adapters, List<TestCase> chosen, string settings, Dictionary<(Guid, string), TestItem> running, Action<IReadOnlyList<TestOutcome>> outcomes,
        Action<Words>? log, DebugLauncher? debugger, CoverageRun? coverage, CancellationToken cancel)
    {
        Run handler = new(running, outcomes, log, coverage);
        VsTestConsoleWrapper session = await SessionWithAsync(adapters);
        long began = Stopwatch.GetTimestamp();
        // Not held: a debugged run waits here while stopped at a breakpoint.
        Task run = BackgroundWork.Unheld(() =>
        {
            if (debugger is null)
            {
                session.RunTests(chosen, settings, new TestPlatformOptions(), handler);
            }
            else
            {
                session.RunTestsWithCustomTestHost(chosen, settings, new TestPlatformOptions(), handler, debugger);
            }
        });
        // Not held, off the canceller's thread: the stop is said by the run's own end.
        using (cancel.Register(() => IdeErrors.Observe(BackgroundWork.Unheld(session.CancelTestRun))))
        {
            try
            {
                await Told(run.WaitAsync(cancel));
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return await StoppedAsync(adapters, session, run, handler, began);
            }
            return await handler.Done.Task;
        }
    }

    /// <summary>A run told to stop, ended: as canceled once the test under way ends, else aborted, its test hosts ended, else
    /// with vstest.console ended, its test hosts with it, and another session taken; what had run kept either way.</summary>
    private async Task<RunSummary> StoppedAsync(string adapters, VsTestConsoleWrapper session, Task run, Run handler, long began)
    {
        if (!await EndsWithin(run, CancelLimit))
        {
            IdeLog.Write(IdeLog.Tests, $"A run told to stop ran on {Durations.Said(Waits.Of(CancelLimit))}: aborted");
            IdeErrors.Observe(BackgroundWork.Unheld(session.AbortTestRun));
            if (!await EndsWithin(run, AbortLimit))
            {
                IdeLog.Write(IdeLog.Tests, $"A run aborted ran on {Durations.Said(Waits.Of(AbortLimit))}: vstest.console is ended, its test hosts with it");
                IdeErrors.Observe(LetGoAsync(run));
                await BackgroundWork.Unheld(() => End(session));
                try
                {
                    sessions.TryRemove(adapters, out _);
                    await SessionWithAsync(adapters);
                }
                catch (Exception failed) when (failed is InvalidOperationException or IOException)
                {
                    IdeLog.Write(IdeLog.Tests, $"vstest.console could not start again: {failed.Message}");
                    IsUsable = false;
                }
            }
        }
        // Whatever the run's own end says, it was stopped: what it tells after this is no longer its.
        RunSummary told = handler.Close(Stopwatch.GetElapsedTime(began));
        return told with { Canceled = true, Aborted = false, Error = null };
    }

    /// <summary>A discovery or run let go once stopped, ending as it ends: a failure of its session (vstest.console ended or
    /// gone, which its log said) is how such work ends, any other the IDE's.</summary>
    private static async Task LetGoAsync(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or TestPlatformException)
        {
        }
    }

    /// <summary>Whether a run ends within its limit (scaled as the IDE's waits are), however it ends.</summary>
    private static async Task<bool> EndsWithin(Task run, TimeSpan limit)
    {
        try
        {
            await run.WaitAsync(Waits.Of(limit));
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or TestPlatformException)
        {
            // Ended by a failure, which the run's log said.
        }
        return true;
    }

    /// <summary>The .NET an assembly's test host starts on, where it is another than runs vstest.console; null where that one
    /// does, or for a Godot game's, which Godot runs; <paramref name="without"/> why none has its runtime.</summary>
    private DotnetFound? RunsOn(TestAssembly assembly, out Words? without)
    {
        without = null;
        if (assembly.Project.GodotFolder is not null)
        {
            return null;
        }
        (DotnetFound? found, without) = ProgramRuntimes.Of(folder, RuntimeConfig.Read(assembly.Path), new Dictionary<string, string>());
        return found is null || PathNames.Same(found.Host, host) ? null : found;
    }

    /// <summary>A run's settings: the project's run settings file's, if it names one, with VSTest's design mode, as an IDE
    /// runs it, and each framework's part (<see cref="TestFrameworks.Give"/>), and the environment, each variable an element as VSTest reads
    /// them, over the file's of the same name; a name XML cannot hold is left out and said, as is a file that cannot be read;
    /// GdUnit4's Godot given <paramref name="godot"/> ahead of the settings' own parameters, and run headless where
    /// <paramref name="headless"/> says; with Coverlet's collector where a run's coverage is measured; the test host on <paramref name="runs"/> where given and the file names no dotnet; the adapters in <paramref name="adapters"/>, folders apart by semicolons, found beside the tests' own. A worker's: it reads the file.</summary>
    private static string Settings(IReadOnlyDictionary<string, string>? environment, Action<Words>? log, string? file, IReadOnlyList<string> godot, bool headless,
        CoverageRun? coverage = null, DotnetFound? runs = null, string adapters = "")
    {
        XElement root = new("RunSettings");
        if (file is not null)
        {
            root = TestAssemblies.ReadRunSettings(file, log) ?? root;
        }
        XElement configuration = Child(root, "RunConfiguration");
        configuration.SetElementValue("DesignMode", "true");
        TestFrameworks.Give(root);
        if (adapters.Length > 0)
        {
            // After the person's own, which VSTest reads from the settings file's folder as they are written.
            configuration.SetElementValue(AdaptersPaths, configuration.Element(AdaptersPaths) is { Value.Length: > 0 } own ? $"{own.Value};{adapters}" : adapters);
        }
        if (environment is { Count: > 0 })
        {
            XElement variables = Child(configuration, "EnvironmentVariables");
            foreach ((string name, string value) in environment)
            {
                // The run settings' own Godot stands for GdUnit4's adapter: the IDE's fills in where they name none.
                if (name == GodotTestRuns.BinaryVariable && variables.Element(name) is not null)
                {
                    continue;
                }
                try
                {
                    variables.SetElementValue(XmlConvert.VerifyName(name), value);
                }
                catch (XmlException)
                {
                    log?.Invoke(TestingWords.VariableUnnamable(Words.Verbatim(name)));
                }
            }
        }
        if (runs is not null && configuration.Element(DotnetHostPath) is null)
        {
            configuration.SetElementValue(DotnetHostPath, runs.Host);
            XElement variables = Child(configuration, "EnvironmentVariables");
            if (variables.Element(ChildProcesses.OwnRootVariable) is null && variables.Element(RuntimeVariables.Root) is null)
            {
                variables.SetElementValue(ChildProcesses.OwnRootVariable, runs.Root);
            }
        }
        if (headless || godot.Count > 0)
        {
            GdUnit4Settings.Given(root, godot, headless);
        }
        coverage?.Into(root);
        return root.ToString(SaveOptions.DisableFormatting);

        static XElement Child(XElement parent, string name)
        {
            if (parent.Element(name) is not { } child)
            {
                parent.Add(child = new XElement(name));
            }
            return child;
        }
    }

    /// <summary>VSTest's failure told as the IDE's: the controller knows no VSTest type.</summary>
    private static async Task Told(Task work)
    {
        try
        {
            await work;
        }
        catch (TestPlatformException failed)
        {
            throw new InvalidOperationException(failed.Message, failed);
        }
    }

    public void Dispose()
    {
        ended = true;
        foreach (VsTestConsoleWrapper session in sessions.Values)
        {
            End(session);
        }
    }

    /// <summary>Ends a session: vstest.console told to end, and ended a moment later if it has not, its test hosts with it.</summary>
    private static void End(VsTestConsoleWrapper session)
    {
        try
        {
            session.EndSession();
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    /// <summary>VSTest's test cases told as the IDE's tests, each with the project and framework of the assembly it is
    /// in, and kept to be run by the id of the test told. VSTest names an assembly and a source file as it was given or
    /// as the PDB says: the tree's are canonical.</summary>
    private IReadOnlyList<TestItem> Tell(IReadOnlyList<TestAssembly> assemblies, IReadOnlyList<TestCase> found)
    {
        Dictionary<string, TestAssembly> bySource = assemblies.GroupBy(a => a.Path, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
        IEnumerable<(TestAssembly, TestCase)> inAssemblies = found
            .Select(test => (Assembly: bySource.GetValueOrDefault(cases.Canonical(test.Source)), Test: test))
            .Where(pair => pair.Assembly is not null)
            .Select(pair => (pair.Assembly!, pair.Test));
        return cases.Tell(assemblies, inAssemblies, test => test.Id.ToString(), Told, (_, test) => test);
    }

    /// <summary>A test case as the IDE's test: by its method as its adapter names it apart from its display, else by its full
    /// name, which a data row's arguments may follow, a case named in place of its method being a row of that method.</summary>
    private TestItem Told(TestAssembly assembly, TestCase test)
    {
        string? path = string.IsNullOrEmpty(test.CodeFilePath) ? null : cases.Canonical(test.CodeFilePath);
        string? managed = ManagedName(test);
        (string Name, string Row)? named = managed is null && CaseMethod(assembly, test, path) is { } method
            ? TestItem.NamedCase(test.FullyQualifiedName, test.DisplayName, method) : null;
        string name = named?.Name ?? managed ?? test.FullyQualifiedName;
        return new(assembly.Project.Path, name, test.DisplayName)
        {
            Framework = assembly.Framework,
            Row = named?.Row ?? TestItem.RowOf(name, test.DisplayName),
            Path = path,
            Line = test.LineNumber,
            Compiled = true,
            Traits = [.. test.Traits.Select(t => new KeyValuePair<string, string>(t.Name, t.Value))],
        };
    }

    /// <summary>The name of the method a test case runs, where its full name may say another: as its adapter tells it, else
    /// as the code declares it at the case's line; null where neither says. Its adapter's class beside it is left: that is
    /// the method's declaring type, where the case's may be another's that inherits it, or an instance of it.</summary>
    private static string? CaseMethod(TestAssembly assembly, TestCase test, string? path)
    {
        foreach (TestProperty property in test.Properties)
        {
            if (TestFrameworks.CaseMethodProperties.Contains(property.Id))
            {
                return test.GetPropertyValue(property) as string;
            }
        }
        return path is null ? null : assembly.Declared?.MethodAt(path, test.LineNumber, test.FullyQualifiedName);
    }

    /// <summary>A test case's method as its adapter names it apart from its display (MSTest's and xUnit's adapters do), its
    /// type's full name and the method's without its parameters: a case its framework names otherwise is its method's
    /// all the same. Null where the adapter names none.</summary>
    private static string? ManagedName(TestCase test)
    {
        string? type = null;
        string? method = null;
        foreach (TestProperty property in test.Properties)
        {
            if (property.Id == ManagedType)
            {
                type = test.GetPropertyValue(property) as string;
            }
            else if (property.Id == ManagedMethod)
            {
                method = test.GetPropertyValue(property) as string;
            }
        }
        if (type is not { Length: > 0 } || method is not { Length: > 0 })
        {
            return null;
        }
        int end = method.AsSpan().IndexOfAny('(', '`');
        return $"{type}.{(end < 0 ? method : method[..end])}";
    }

    /// <summary>The test case properties VSTest's adapters name a test's type and method by.</summary>
    private const string ManagedType = "TestCase.ManagedType";

    private const string ManagedMethod = "TestCase.ManagedMethod";

    private static TestOutcome Outcome(TestItem test, VsResult result) => new(test, StateOf(result.Outcome), result.Duration)
    {
        DisplayName = result.DisplayName ?? result.TestCase.DisplayName,
        Message = result.ErrorMessage,
        StackTrace = FailureStacks.Once(result.ErrorStackTrace, result.ErrorMessage),
        Output = string.Concat(result.Messages.Select(m => m.Text)) is { Length: > 0 } output ? output : null,
        // An adapter writes each attachment to a file and names it by a URI, the test's name for it as its description.
        Attachments = [.. result.Attachments.SelectMany(set => set.Attachments).Select(a =>
            TestAttachment.Of(a.Description ?? string.Empty, a.Uri.IsAbsoluteUri && a.Uri.IsFile ? a.Uri.LocalPath : a.Uri.OriginalString))],
    };

    private static TestState StateOf(VsOutcome outcome) => outcome switch
    {
        VsOutcome.Passed => TestState.Passed,
        VsOutcome.Failed => TestState.Failed,
        VsOutcome.Skipped => TestState.Skipped,
        _ => TestState.NotRun,
    };

    /// <summary>What one discovery came to: the test cases found; whether VSTest aborted it, as a test host that cannot start
    /// does; the assemblies it says it looked through whole (none where it names none); the warnings and errors it said, and
    /// its errors as one text.</summary>
    private sealed record Looked(IReadOnlyList<TestCase> Found, bool Aborted, IReadOnlyList<string> Whole, IReadOnlyList<string> Notable, string Said);

    private sealed class Discovery(Action<Words>? log) : ITestDiscoveryEventsHandler2
    {
        private readonly List<TestCase> found = [];
        private readonly List<string> notable = [];
        private readonly List<string> errors = [];

        public TaskCompletionSource<Looked> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void HandleDiscoveredTests(IEnumerable<TestCase>? discoveredTestCases)
        {
            lock (found)
            {
                found.AddRange(discoveredTestCases ?? []);
            }
        }

        public void HandleDiscoveryComplete(DiscoveryCompleteEventArgs discoveryCompleteEventArgs, IEnumerable<TestCase>? lastChunk)
        {
            HandleDiscoveredTests(lastChunk);
            lock (found)
            {
                IdeLog.Write(IdeLog.Tests, $"Discovery {(discoveryCompleteEventArgs.IsAborted ? "aborted" : "complete")}: {Plural.Of(found.Count, "test")} found");
                Done.TrySetResult(new Looked([.. found], discoveryCompleteEventArgs.IsAborted, [.. discoveryCompleteEventArgs.FullyDiscoveredSources ?? []],
                    [.. notable], string.Join("\n", errors)));
            }
        }

        public void HandleLogMessage(TestMessageLevel level, string? message)
        {
            if (message is not null && level != TestMessageLevel.Informational)
            {
                lock (found)
                {
                    notable.Add(message);
                    if (level == TestMessageLevel.Error)
                    {
                        errors.Add(message);
                    }
                }
            }
            Said(level, message, log);
        }

        public void HandleRawMessage(string rawMessage) => Raw(rawMessage);
    }

    private sealed class Run(IReadOnlyDictionary<(Guid, string), TestItem> running, Action<IReadOnlyList<TestOutcome>> outcomes, Action<Words>? log, CoverageRun? coverage)
        : ITestRunEventsHandler
    {
        private readonly List<TestOutcome> all = [];

        /// <summary>Whether the run was let go of once stopped (<see cref="Close"/>): what VSTest tells after is no run's.</summary>
        private bool closed;

        private RunSummary? ended;

        /// <summary>The tests VSTest last said were running, and the last error it said: what a run broken off is said by.</summary>
        private IReadOnlyList<TestCase> active = [];

        private string? lastError;

        /// <summary>What GdUnit4's adapter said, read for why its tests that need Godot's engine never ran.</summary>
        private readonly GdUnit4Log gdUnit = new();

        public TaskCompletionSource<RunSummary> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The run let go of: how it ended if it has, else what it told before, in the time given.</summary>
        public RunSummary Close(TimeSpan elapsed)
        {
            lock (all)
            {
                closed = true;
                return ended ?? new RunSummary(elapsed, true, false, null) { Outcomes = [.. all] };
            }
        }

        public void HandleTestRunStatsChange(TestRunChangedEventArgs? testRunChangedArgs)
        {
            if (testRunChangedArgs?.ActiveTests is { } now)
            {
                lock (all)
                {
                    active = [.. now];
                }
            }
            List<TestOutcome> batch = [.. (testRunChangedArgs?.NewTestResults ?? [])
                .Select(r => running.TryGetValue((r.TestCase.Id, r.TestCase.Source), out TestItem? test) ? Told(Outcome(test, r), r) : null)
                .OfType<TestOutcome>()];
            if (batch.Count == 0)
            {
                return;
            }
            lock (all)
            {
                if (closed)
                {
                    return;
                }
                all.AddRange(batch);
            }
            outcomes(batch);
        }

        public void HandleTestRunComplete(TestRunCompleteEventArgs testRunCompleteArgs, TestRunChangedEventArgs? lastChunkArgs, ICollection<AttachmentSet>? runContextAttachments, ICollection<string>? executorUris)
        {
            HandleTestRunStatsChange(lastChunkArgs);
            // Coverlet's collector names a report of each test host's run among the run's attachments, by its own name.
            foreach (UriDataAttachment attachment in coverage is null ? [] : runContextAttachments?.SelectMany(set => set.Attachments) ?? [])
            {
                if (attachment.Uri.IsAbsoluteUri && attachment.Uri.IsFile && Path.GetFileName(attachment.Uri.LocalPath).Equals("coverage.json", StringComparison.OrdinalIgnoreCase))
                {
                    coverage!.Wrote(attachment.Uri.LocalPath);
                }
            }
            if (BrokenRuns.Told(testRunCompleteArgs.Error) is { } error)
            {
                log?.Invoke(error);
            }
            RunSummary summary;
            lock (all)
            {
                Words? why = testRunCompleteArgs.IsAborted && !testRunCompleteArgs.IsCanceled ? BrokenOff(testRunCompleteArgs.Error) : testRunCompleteArgs.Error is { } failure ? RefusedException.Of(failure) : null;
                summary = new RunSummary(testRunCompleteArgs.ElapsedTimeInRunningTests, testRunCompleteArgs.IsCanceled, testRunCompleteArgs.IsAborted, why)
                {
                    Outcomes = [.. all],
                };
                ended ??= closed ? null : summary;
            }
            string how = testRunCompleteArgs.IsCanceled ? "stopped" : testRunCompleteArgs.IsAborted ? "aborted" : "complete";
            IdeLog.Write(IdeLog.Tests, $"Run {how}: {Plural.Of(summary.Outcomes.Count, "result")} in {Durations.Said(testRunCompleteArgs.ElapsedTimeInRunningTests)}"
                + (summary.Error is { } failed ? $": {failed.English}" : string.Empty));
            Done.TrySetResult(summary);
        }

        public int LaunchProcessWithDebuggerAttached(TestProcessStartInfo testProcessStartInfo) => -1;

        public void HandleLogMessage(TestMessageLevel level, string? message)
        {
            Words? cause = null;
            if (message is not null)
            {
                lock (all)
                {
                    lastError = level == TestMessageLevel.Error ? message : lastError;
                    cause = gdUnit.Heard(message);
                }
            }
            Said(level, message, log);
            if (cause is not null)
            {
                log?.Invoke(cause);
            }
        }

        /// <summary>A test's outcome with why it never ran where GdUnit4 said its runner's build failed: a failure with no
        /// time or frames of its own in that test assembly.</summary>
        private TestOutcome Told(TestOutcome outcome, VsResult result)
        {
            if (result.Outcome != VsOutcome.Failed || result.Duration != TimeSpan.Zero || !string.IsNullOrEmpty(result.ErrorStackTrace))
            {
                return outcome;
            }
            Words? why;
            lock (all)
            {
                why = gdUnit.Why(Path.GetFileNameWithoutExtension(result.TestCase.Source));
            }
            return why is null ? outcome
                : outcome with { Message = null, Said = outcome.Message is { Length: > 0 } message ? Clauses.Below(outcome.Said ?? Words.Verbatim(message), why) : why };
        }

        public void HandleRawMessage(string rawMessage) => Raw(rawMessage);

        /// <summary>Why a run broke off (<see cref="BrokenRuns.Said"/>): the error VSTest gave its end, else the last it said,
        /// and the test running then, as VSTest last named it, else the one test asked that told nothing; under the lock.</summary>
        private Words? BrokenOff(Exception? error)
        {
            HashSet<TestItem> told = new(all.Select(outcome => outcome.Test), ReferenceEqualityComparer.Instance);
            List<TestItem> then = [.. active.Select(test => running.GetValueOrDefault((test.Id, test.Source))).OfType<TestItem>().Where(test => !told.Contains(test))];
            if (then.Count == 0 && running.Values.Where(test => !told.Contains(test)).ToList() is [{ } only])
            {
                then = [only];
            }
            return BrokenRuns.Said(error, lastError, [.. then.Select(test => test.FullyQualifiedName)]);
        }
    }

    /// <summary>VSTest's way to debug: it hands over the test host it would start, and the IDE starts it under its
    /// debugger instead, or attaches to the one it started, with Hot Reload and its hook where the host was started for
    /// them (<paramref name="reload"/>, taken by the first attach, as the region its recorder took is, <paramref name="recorder"/>).
    /// VSTest waits on its own thread for each answer.</summary>
    [VerbatimWords("VSTest's own conversation answered wrongly, which only a change of VSTest's reaches and the log names")]
    private sealed class DebugLauncher(ITestDebugLauncher debugger, IReadOnlyDictionary<string, string>? environment, TestHostReload? reload,
        RecorderRegion? recorder) : ITestHostLauncher3
    {
        private int attached;

        /// <summary>Whether an attach took the reload's hook.</summary>
        public bool Attached => Volatile.Read(ref attached) == 1;

        public bool IsDebug => true;

        public int LaunchTestHost(TestProcessStartInfo defaultTestHostStartInfo) => LaunchTestHost(defaultTestHostStartInfo, CancellationToken.None);

        // VSTest's interface answers with the process id, on VSTest's own thread.
        public int LaunchTestHost(TestProcessStartInfo defaultTestHostStartInfo, CancellationToken cancellationToken) =>
            Synchronously.Run(() => debugger.LaunchAsync(new TestHostStart(
                defaultTestHostStartInfo.FileName ?? throw new InvalidOperationException("VSTest gave no test host"),
                Passenger.App.Run.CommandLine.Split(defaultTestHostStartInfo.Arguments),
                defaultTestHostStartInfo.WorkingDirectory,
                EnvironmentOf(defaultTestHostStartInfo))));

        private Dictionary<string, string> EnvironmentOf(TestProcessStartInfo start)
        {
            Dictionary<string, string> merged = start.EnvironmentVariables?.Where(variable => variable.Value is not null)
                .ToDictionary(variable => variable.Key, variable => variable.Value!) ?? [];
            foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
            {
                merged[name] = value;
            }
            return merged;
        }

        public bool AttachDebuggerToProcess(int pid) => AttachDebuggerToProcess(pid, CancellationToken.None);

        // VSTest starts a .NET test host itself and waits on this, on its own thread, before it runs a test in it.
        public bool AttachDebuggerToProcess(int pid, CancellationToken cancellationToken) =>
            Synchronously.Run(() => Interlocked.Exchange(ref attached, 1) == 0 ? debugger.AttachAsync(pid, reload, recorder) : debugger.AttachAsync(pid));

        public bool AttachDebuggerToProcess(AttachDebuggerInfo attachDebuggerInfo, CancellationToken cancellationToken) =>
            AttachDebuggerToProcess(attachDebuggerInfo.ProcessId, cancellationToken);
    }

    /// <summary>What VSTest or a test adapter said: a warning or an error is notable.</summary>
    private static void Said(TestMessageLevel level, string? message, Action<Words>? log)
    {
        if (message is not null)
        {
            TestRunners.Said(level != TestMessageLevel.Informational, level.ToString(), message, log);
        }
    }

    /// <summary>A message from vstest.console as it came, for the trace.</summary>
    private static void Raw(string message)
    {
        if (IdeLog.Traces)
        {
            IdeLog.Write(IdeLog.Tests, $"<-- {message}");
        }
    }
}
