using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.App.Testing;

/// <summary>Tests found and run through Microsoft.Testing.Platform's own protocol, for a test project that is a Testing
/// Platform application (xUnit v3, MSTest's and NUnit's runners, TUnit): the built program started with <c>--server</c>
/// and the port it connects back to, then asked over JSON-RPC to find or to run tests, one request a process (one over
/// Coverlet's copy of its folder asked what it finds there first, <see cref="CopiedAsync"/>). Its test nodes stay in here,
/// each told as the IDE's own test and its results as outcomes. What a test host warns of or fails with is in the logs
/// folder's vstest.log, and with Trace protocol messages on every message it sends.</summary>
public sealed class TestingPlatformRunner : ITestRunner
{
    /// <summary>The assembly attribute the platform's build gives a Testing Platform application (IsTestingPlatformApplication).</summary>
    private const string ApplicationMetadata = "Microsoft.Testing.Platform.Application";

    /// <summary>How long a test host has to connect once started, before it is taken for one that never will.</summary>
    private static readonly TimeSpan ConnectLimit = TimeSpan.FromMinutes(1);

    /// <summary>How long a test host told to stop has to end what it runs, and then to exit, before it is ended.</summary>
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(3);

    /// <summary>How long a test host done with its request has to tell its last results and exit before it is ended.</summary>
    private static readonly TimeSpan ExitLimit = TimeSpan.FromSeconds(10);

    /// <summary>How long Coverlet's console has, once its test host is done, to write its report and put the assemblies it
    /// measured back as built, before it is ended.</summary>
    private static readonly TimeSpan ReportLimit = TimeSpan.FromMinutes(2);

    /// <summary>The test nodes discovered, by the id of the test each was told as.</summary>
    private readonly TestCatalog<Found> found = new();

    public bool IsUsable => true;

    /// <summary>Whether a test host's connection, once made, reaches the runner only after the runner has heard the host
    /// end, as a loaded machine may hand the two over (a test's); a host that does not end is then never connected.</summary>
    public bool HoldsConnectionsUntilEnded { get; init; }

    /// <summary>Where a device test project's app runs its test hosts (<see cref="Run.Devices.DeviceTargets.RunsElsewhere"/>);
    /// null, where .NET starts every test host here.</summary>
    public DeviceTestHosts? Devices { get; init; }

    /// <summary>Whether a built assembly is a Testing Platform application, whose own program finds and runs its tests: the
    /// platform's build says so in the assembly (since 1.8); one built by an older platform is a program that references it.</summary>
    public static bool IsApplication(string assembly)
    {
        if (AssemblyFacts.Read(assembly) is not { } facts)
        {
            return false;
        }
        foreach ((string key, string? value) in facts.Metadata)
        {
            if (key == ApplicationMetadata)
            {
                return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
            }
        }
        Version? platform = facts.References.Where(r => r.Name == "Microsoft.Testing.Platform").Select(r => r.Version).FirstOrDefault();
        return platform is { Major: 1, Minor: < 8 } && facts.HasEntryPoint;
    }

    /// <summary>The tests in built Testing Platform applications, each asked in its own process, all at once. One whose
    /// program fails to start or answer is said in the log and told unfound; canceled, every one is ended.</summary>
    public async Task<FoundTests> DiscoverAsync(IReadOnlyList<TestAssembly> assemblies, Action<Words>? log = null, CancellationToken cancel = default)
    {
        (TestAssembly Assembly, IReadOnlyList<PlatformNode> Nodes, TestHostFailed? Failed)[] asked =
            await Task.WhenAll(assemblies.Select(a => DiscoverIn(a, log, HoldsConnectionsUntilEnded, Devices, cancel)));
        cancel.ThrowIfCancellationRequested();
        IReadOnlyList<TestItem> tests = await BackgroundWork.Run(() => Tell([.. asked.Select(a => (a.Assembly, a.Nodes))]));
        return new FoundTests(tests, [.. asked.Where(a => a.Failed is not null).Select(a => UnfoundTests.Of(a.Assembly, a.Failed!.Alone, a.Failed.Said))]);
    }

    /// <summary>What a test host of an assembly starts with (<see cref="PlatformRunSettings.Given"/>), its project's run settings
    /// read from their file, one that cannot be read said and left out; a file of the person's a variable names is read as
    /// the host would, from its folder, where its path may be asked of the disk (<see cref="FoundPaths"/>). A worker's: it
    /// reads the files.</summary>
    private static IReadOnlyDictionary<string, string>? HostEnvironment(TestAssembly assembly, bool looking, IReadOnlyDictionary<string, string>? environment, Action<Words>? log) =>
        PlatformRunSettings.Given(assembly.RunSettings is { } file ? TestAssemblies.ReadRunSettings(file, log) : null, looking, environment, Environment.GetEnvironmentVariable,
            named => Path.Combine(Path.GetDirectoryName(assembly.Path)!, named) is var theirs && FoundPaths.Askable(theirs) ? TestAssemblies.ReadRunSettings(theirs, null) : null);

    private static async Task<(TestAssembly, IReadOnlyList<PlatformNode>, TestHostFailed?)> DiscoverIn(TestAssembly assembly, Action<Words>? log, bool held, DeviceTestHosts? devices,
        CancellationToken cancel)
    {
        List<PlatformNode> nodes = [];
        try
        {
            IReadOnlyDictionary<string, string>? given = await BackgroundWork.Run(() => HostEnvironment(assembly, looking: true, null, log), cancel);
            await using Host host = await Host.StartAsync(assembly, given, null, null, log, held, devices, cancel);
            bool asked = await host.RequestAsync("testing/discoverTests", null, changed =>
            {
                lock (nodes)
                {
                    nodes.AddRange(changed);
                }
            }, cancel);
            if (!asked)
            {
                cancel.ThrowIfCancellationRequested();
            }
        }
        catch (TestHostFailed failed) when (!cancel.IsCancellationRequested)
        {
            IdeLog.Write(IdeLog.Tests, $"Discovery failed: {failed.Message}");
            log?.Invoke(RefusedException.Of(failed));
            return (assembly, [], failed);
        }
        lock (nodes)
        {
            int count = nodes.Count(n => n.IsTest);
            IdeLog.Write(IdeLog.Tests, $"Discovery complete in {Path.GetFileName(assembly.Path)} ({assembly.Framework}): {Plural.Of(count, "test")} found");
            return (assembly, [.. nodes], null);
        }
    }

    /// <summary>Runs tests it discovered, an assembly at a time, each in a test host of its own (under the debugger when a
    /// launcher is given) with the environment given; their outcomes told a notification at a time as they come. Canceled,
    /// the test host is asked to stop and given a moment, then ended, keeping the outcomes of what had run.</summary>
    public async Task<RunSummary> RunAsync(IReadOnlyList<TestItem> tests, Action<IReadOnlyList<TestOutcome>> outcomes, Action<Words>? log = null,
        ITestDebugLauncher? debugger = null, IReadOnlyDictionary<string, string>? environment = null, GodotStart? godot = null, CoverageRun? coverage = null, CancellationToken cancel = default)
    {
        RunSummary summary = new(TimeSpan.Zero, false, false, null);
        foreach (TestAssembly assembly in AssembliesOf(tests))
        {
            if (cancel.IsCancellationRequested)
            {
                summary = summary with { Canceled = true };
                break;
            }
            (Dictionary<string, TestItem> byUid, List<Found> chosen) = Asked(tests, assembly.Path);
            RunSummary part = await RunIn(assembly, byUid, chosen, outcomes, log, debugger, environment, HoldsConnectionsUntilEnded, Devices, coverage, cancel);
            summary = summary.And(part);
            if (part.Canceled)
            {
                break;
            }
        }
        IdeLog.Write(IdeLog.Tests, $"Run {(summary.Canceled ? "stopped" : summary.Aborted ? "aborted" : "complete")}: {Plural.Of(summary.Outcomes.Count, "result")} in {Durations.Said(summary.Elapsed)}"
            + (summary.Error is { } failed ? $": {failed.English}" : string.Empty));
        return summary;
    }

    /// <summary>Runs tests it discovered one at a time, each alone in a request of its own to one test host per assembly
    /// started with the environment given, <paramref name="started"/> awaited once each host answers and before its first
    /// test, and <paramref name="ran"/> told each test once its request has ended (its outcomes told before) and awaited
    /// before the next is asked: what a hook in the host counted between two is the one test's. Canceled, the test under way
    /// is asked to stop and the host ended, keeping the outcomes of what had run.</summary>
    public async Task<RunSummary> RunEachAsync(IReadOnlyList<TestItem> tests, Action<IReadOnlyList<TestOutcome>> outcomes, Func<Task> started, Func<TestItem, Task> ran,
        IReadOnlyDictionary<string, string>? environment, Action<Words>? log, CancellationToken cancel)
    {
        RunSummary summary = new(TimeSpan.Zero, false, false, null);
        foreach (TestAssembly assembly in AssembliesOf(tests))
        {
            (Dictionary<string, TestItem> byUid, List<Found> chosen) = Asked(tests, assembly.Path);
            List<TestOutcome> all = new(chosen.Count);
            long began = Stopwatch.GetTimestamp();
            RunSummary part;
            try
            {
                IReadOnlyDictionary<string, string>? given = await BackgroundWork.Run(() => HostEnvironment(assembly, looking: false, environment, log), cancel);
                await using Host host = await Host.StartAsync(assembly, given, null, byUid, log, HoldsConnectionsUntilEnded, Devices, cancel);
                await started();
                bool stopped = false;
                foreach (Found test in chosen)
                {
                    if (!await host.RequestAsync("testing/runTests", [test], changed => Told(changed, byUid, all, outcomes), cancel))
                    {
                        stopped = true;
                        break;
                    }
                    await ran(byUid[test.Uid]);
                }
                part = Ended(stopped, null);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                part = Ended(true, null);
            }
            catch (TestHostFailed failed)
            {
                log?.Invoke(RefusedException.Of(failed));
                part = Ended(cancel.IsCancellationRequested, failed.Why);
            }
            summary = summary.And(part);
            if (part.Canceled || part.Aborted)
            {
                break;
            }

            RunSummary Ended(bool canceled, Words? error)
            {
                lock (all)
                {
                    return new RunSummary(Stopwatch.GetElapsedTime(began), canceled, error is not null, error) { Outcomes = [.. all] };
                }
            }
        }
        return summary;
    }

    /// <summary>A host's update of the tests asked for told as their outcomes, those of no test asked passed over.</summary>
    private static void Told(IReadOnlyList<PlatformNode> changed, Dictionary<string, TestItem> byUid, List<TestOutcome> all, Action<IReadOnlyList<TestOutcome>> outcomes)
    {
        List<TestOutcome> batch = new(changed.Count);
        foreach (PlatformNode node in changed)
        {
            if (byUid.TryGetValue(node.Uid, out TestItem? test) && Outcome(test, node) is { } outcome)
            {
                batch.Add(outcome);
            }
        }
        if (batch.Count == 0)
        {
            return;
        }
        lock (all)
        {
            all.AddRange(batch);
        }
        outcomes(batch);
    }

    /// <summary>The assemblies the tests were found in, each once, in the order their tests come.</summary>
    private List<TestAssembly> AssembliesOf(IReadOnlyList<TestItem> tests)
    {
        List<TestAssembly> assemblies = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (TestItem test in tests)
        {
            if (found.Of(test) is { } node && seen.Add(node.Assembly.Path))
            {
                assemblies.Add(node.Assembly);
            }
        }
        return assemblies;
    }

    /// <summary>The tests of an assembly by the uid each was found as, the first of a uid named twice, and the nodes they
    /// are run by; each made at its size.</summary>
    private (Dictionary<string, TestItem> ByUid, List<Found> Chosen) Asked(IReadOnlyList<TestItem> tests, string assembly)
    {
        int count = 0;
        foreach (TestItem test in tests)
        {
            if (found.Of(test) is { } node && string.Equals(node.Assembly.Path, assembly, StringComparison.Ordinal))
            {
                count++;
            }
        }
        Dictionary<string, TestItem> byUid = new(count, StringComparer.Ordinal);
        List<Found> chosen = new(count);
        foreach (TestItem test in tests)
        {
            if (found.Of(test) is { } node && string.Equals(node.Assembly.Path, assembly, StringComparison.Ordinal) && byUid.TryAdd(node.Uid, test))
            {
                chosen.Add(node);
            }
        }
        return (byUid, chosen);
    }

    /// <summary>Runs an assembly's tests, the host's updates read by the tests asked for (<see cref="TestUpdate.ReaderOf"/>); a
    /// host over Coverlet's copy of their folder asks them by the copy's own ids (<see cref="CopiedAsync"/>).</summary>
    private static async Task<RunSummary> RunIn(TestAssembly assembly, Dictionary<string, TestItem> byUid, List<Found> chosen, Action<IReadOnlyList<TestOutcome>> outcomes,
        Action<Words>? log, ITestDebugLauncher? debugger, IReadOnlyDictionary<string, string>? environment, bool held, DeviceTestHosts? devices, CoverageRun? coverage,
        CancellationToken cancel)
    {
        List<TestOutcome> all = new(chosen.Count);
        long began = Stopwatch.GetTimestamp();
        try
        {
            IReadOnlyDictionary<string, string>? given = await BackgroundWork.Run(() => HostEnvironment(assembly, looking: false, environment, log), cancel);
            await using Host host = await Host.StartAsync(assembly, given, debugger, byUid, log, held, devices, cancel, coverage);
            List<Found>? asked = host.MeasuresCopy ? await CopiedAsync(host, assembly, byUid, chosen, cancel) : chosen;
            if (asked is null)
            {
                return Summary(true, null);
            }
            // Asked for no test, a host may run every one.
            bool ran = asked.Count == 0 || await host.RequestAsync("testing/runTests", asked, changed => Told(changed, byUid, all, outcomes), cancel);
            return Summary(!ran, null);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return Summary(true, null);
        }
        catch (TestHostFailed failed)
        {
            log?.Invoke(RefusedException.Of(failed));
            return Summary(cancel.IsCancellationRequested, failed.Why);
        }

        RunSummary Summary(bool canceled, Words? error)
        {
            lock (all)
            {
                return new RunSummary(Stopwatch.GetElapsedTime(began), canceled, error is not null, error) { Outcomes = [.. all] };
            }
        }
    }

    /// <summary>The tests asked for as a host over Coverlet's copy of their folder finds them, <paramref name="byUid"/> keyed
    /// anew by the ids it gives them there: a framework may id a test by where its assembly lies (xUnit v3 does), so each test
    /// the copy finds is told as the IDE's (<see cref="Tell"/>) and asked for in place of the test of that id. Null where the
    /// look was stopped.</summary>
    private static async Task<List<Found>?> CopiedAsync(Host host, TestAssembly assembly, Dictionary<string, TestItem> byUid, List<Found> chosen, CancellationToken cancel)
    {
        List<PlatformNode> nodes = [];
        if (!await host.RequestAsync("testing/discoverTests", null, changed =>
        {
            lock (nodes)
            {
                nodes.AddRange(changed);
            }
        }, cancel))
        {
            return null;
        }
        TestCatalog<Found> copy = new();
        lock (nodes)
        {
            Tell(copy, [(assembly, nodes)]);
        }
        List<TestItem> asked = [.. chosen.Select(f => byUid[f.Uid])];
        byUid.Clear();
        List<Found> copied = new(asked.Count);
        foreach (TestItem test in asked)
        {
            if (copy.Of(test) is { } node && byUid.TryAdd(node.Uid, test))
            {
                copied.Add(node);
            }
        }
        return copied;
    }

    public void Dispose()
    {
    }

    /// <summary>The test nodes found told as the IDE's tests in the runner's own catalog.</summary>
    private IReadOnlyList<TestItem> Tell((TestAssembly Assembly, IReadOnlyList<PlatformNode> Nodes)[] asked) => Tell(found, asked);

    /// <summary>The test nodes found told as the IDE's tests in a catalog, each with the project and framework of its assembly
    /// and the fixtures its assembly's tests say (<see cref="TestItem.Fixtures"/>), and kept to be run by the id of the test
    /// told. The platform names a source file as the compiler was given it: the tree's are canonical.</summary>
    private static IReadOnlyList<TestItem> Tell(TestCatalog<Found> catalog, (TestAssembly Assembly, IReadOnlyList<PlatformNode> Nodes)[] asked)
    {
        IReadOnlySet<string>[] fixtures = [.. asked.Select(a => TestItem.Fixtures(a.Nodes.Where(n => n.IsTest).Select(n => (n.Uid, n.FullyQualifiedName, n.DisplayName))))];
        return catalog.Tell(asked.Select(a => a.Assembly), asked.SelectMany((a, at) => a.Nodes.Where(n => n.IsTest).Select(n => (a.Assembly, (Node: n, In: fixtures[at])))),
            test => test.Node.Uid, (assembly, test) => Told(catalog, assembly, test.Node, test.In),
            (assembly, test) => new Found(assembly, test.Node.Uid, test.Node.DisplayName));
    }

    /// <summary>A test node as the IDE's test, by the method its location says (in the fixture running it, an instance or a
    /// class inheriting it, that fixture's, <see cref="TestItem.Instanced"/>), a case NUnit's runner names otherwise (its uid
    /// being its full name) a row of that method, however it is named.</summary>
    private static TestItem Told(TestCatalog<Found> catalog, TestAssembly assembly, PlatformNode node, IReadOnlySet<string> fixtures)
    {
        (string full, string shown) = TestItem.Instanced(node.Uid, node.FullyQualifiedName, node.DisplayName, fixtures);
        string method = TestItem.MethodOf(full);
        (string Name, string Row)? named = TestItem.NamedCase(node.Uid, shown, method[(method.LastIndexOf('.') + 1)..]);
        string name = named?.Name ?? full;
        return new TestItem(assembly.Project.Path, name, shown)
        {
            Framework = assembly.Framework,
            Row = named?.Row ?? TestItem.RowOf(name, shown),
            Path = node.File is { Length: > 0 } file ? catalog.Canonical(file) : null,
            Line = node.Line,
            Compiled = true,
            Traits = node.Traits,
        };
    }

    /// <summary>A node's result as the IDE's outcome; null for an update that is not one (discovered, in progress, an attempt
    /// a retry replaces, or one the stop canceled, which stays not run).</summary>
    private static TestOutcome? Outcome(TestItem test, PlatformNode node)
    {
        TestState? state = node.State switch
        {
            "passed" => TestState.Passed,
            "failed" or "error" or "timed-out" => TestState.Failed,
            "skipped" => TestState.Skipped,
            _ => null,
        };
        return state is { } outcome && node.IsTest && !node.Superseded
            ? new TestOutcome(test, outcome, node.Duration)
            {
                DisplayName = TestItem.Instanced(node.Uid, node.FullyQualifiedName, node.DisplayName).DisplayName,
                Message = node.Message,
                StackTrace = FailureStacks.Once(node.StackTrace, node.Message),
                Output = node.Output,
                Attachments = node.Attachments,
            }
            : null;
    }

    /// <summary>What the platform said of a test host: a warning, an error or worse is notable.</summary>
    private static void Said(string level, string message, Action<Words>? log) =>
        TestRunners.Said(level is "Warning" or "Error" or "Critical", level, message, log);

    /// <summary>A test the platform discovered: the node it is run by, in the assembly it is in.</summary>
    private sealed record Found(TestAssembly Assembly, string Uid, string DisplayName);

    /// <summary>A discovery's or a run's parameters: the tests a run runs, by the nodes they were found as, then the
    /// request's id; written straight from the tests found.</summary>
    [JsonConverter(typeof(Writer))]
    [VerbatimWords("a converter's direction the test platform's conversation never takes, which only a bug reaches")]
    private sealed record TestRequest(IReadOnlyList<Found>? Tests, Guid Run)
    {
        private sealed class Writer : JsonConverter<TestRequest>
        {
            public override TestRequest Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
                throw new NotSupportedException("A test request is only written");

            public override void Write(Utf8JsonWriter writer, TestRequest value, JsonSerializerOptions options)
            {
                writer.WriteStartObject();
                if (value.Tests is { } tests)
                {
                    writer.WriteStartArray("tests"u8);
                    foreach (Found test in tests)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("uid"u8, test.Uid);
                        writer.WriteString("display-name"u8, test.DisplayName);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                }
                writer.WriteString("runId"u8, value.Run.ToString());
                writer.WriteEndObject();
            }
        }
    }

    /// <summary>A test host that could not be started or asked: why, in each reader's language, and what its program wrote
    /// (nothing where it wrote nothing).</summary>
    private sealed class TestHostFailed(Words why, string said = "") : Exception(Written(why, said).English), IWordedFailure
    {
        public Words Why { get; } = Written(why, said);

        /// <summary>Why it failed, before what its program wrote.</summary>
        public Words Alone { get; } = why;

        public string Said { get; } = said;

        /// <summary>Why a host failed with what its program wrote after it, where it wrote anything.</summary>
        private static Words Written(Words why, string said) => said.Length == 0 ? why : TestingWords.HostFailedSaying(why, said);
    }

    /// <summary>One test host: its program started by the runner (or by the debugger), connected back, initialized, asked
    /// one thing, then told to exit; ended if it does not. What it writes is kept, the last of it, to say why it failed.</summary>
    private sealed class Host : IAsyncDisposable
    {
        /// <summary>The most a test host's own output kept, for what it said before it failed.</summary>
        private const int Kept = 8 * 1024;

        private readonly string name;
        private readonly Process? process;
        private readonly int processId;
        private readonly TcpClient client;
        private readonly JsonRpcPeer peer;
        private readonly Notifications target;
        private readonly StringBuilder said;
        /// <summary>Done once the runner's own test host's output and errors are read to their end.</summary>
        private readonly Task heard;
        /// <summary>A device test project's app debugged where it runs: its session's end, which stands for its process.</summary>
        private readonly Task? apart;
        private bool stopped;

        /// <summary>The run whose coverage the host's program is measured for, and the report it writes, where it is.</summary>
        private (CoverageRun Run, string Report)? measured;

        /// <summary>Whether its program runs over Coverlet's copy of the assembly's folder, where its coverage is measured.</summary>
        public bool MeasuresCopy => measured is not null;

        private Host(string name, Process? process, int processId, Task? apart, TcpClient client, JsonRpcPeer peer, Notifications target, StringBuilder said, Task heard)
        {
            this.name = name;
            this.process = process;
            this.processId = processId;
            this.apart = apart;
            this.client = client;
            this.peer = peer;
            this.target = target;
            this.said = said;
            this.heard = heard;
        }

        /// <summary>Starts an assembly's program as a server that connects to a port of the IDE's own, and initializes it, its
        /// updates read by the tests asked for, its connection held until it ends where <paramref name="held"/>: a device test
        /// project's app where its project runs (<paramref name="devices"/>), ended there as its start ends, debugged through
        /// Passenger's relay in it as Debug starts an app; any other under Coverlet's console where a run's coverage is
        /// measured, which a debugged host's never is.</summary>
        public static async Task<Host> StartAsync(TestAssembly assembly, IReadOnlyDictionary<string, string>? environment, ITestDebugLauncher? debugger,
            Dictionary<string, TestItem>? asked, Action<Words>? log, bool held, DeviceTestHosts? devices, CancellationToken cancel, CoverageRun? coverage = null)
        {
            string name = $"{Path.GetFileNameWithoutExtension(assembly.Path)} ({assembly.Framework})";
            DeviceTestApp? onDevice = null;
            if (devices is not null && Run.Devices.DeviceTargets.RunsElsewhere(assembly.Framework))
            {
                (onDevice, Words? unready) = await devices.ReadyAsync(assembly, cancel);
                cancel.ThrowIfCancellationRequested();
                if (onDevice is null)
                {
                    throw new TestHostFailed(TestingWords.HostCouldNotStart(name, unready ?? Words.Verbatim(string.Empty)));
                }
            }
            using TcpListener listener = new(IPAddress.Loopback, 0);
            listener.Start();
            string[] server =
                ["--server", "--client-host", IPAddress.Loopback.ToString(), "--client-port", ((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture)];
            List<string> arguments = ["exec", assembly.Path, .. server];
            string folder = Path.GetDirectoryName(assembly.Path)!;
            // A test program, debugged or not, sends no telemetry the person has not asked for, and what it starts finds the .NET it runs on.
            environment = ChildProcesses.SendingNoTelemetry(environment);
            string runner = string.Empty;
            if (onDevice is null)
            {
                IReadOnlyDictionary<string, string> given = environment;
                (DotnetFound? runs, Words? without) = await BackgroundWork.Run(() => ProgramRuntimes.Of(folder, RuntimeConfig.Read(assembly.Path), given), cancel);
                if (without is not null)
                {
                    throw new TestHostFailed(TestingWords.HostCouldNotStart(name, without));
                }
                runner = runs?.Host ?? Dotnet.Host(folder);
                environment = ChildProcesses.NamingRuntime(new Dictionary<string, string>(environment), folder, runs: runs);
            }
            StringBuilder said = new();
            Process? process = null;
            Task heard = Task.CompletedTask;
            Task? apart = null;
            int id = 0;
            (CoverageRun, string)? measured = null;
            if (coverage is not null && debugger is not null)
            {
                coverage.Missed(Refusals.CoverageDebugged);
            }
            else if (coverage is not null && onDevice is not null)
            {
                coverage.Missed(Refusals.CoverageOnDevice);
            }
            if (debugger is null)
            {
                Func<Task, Task>? follow = null;
                ProcessStartInfo start;
                try
                {
                    if (onDevice is null && coverage is not null)
                    {
                        start = coverage.Wrapped(assembly.Path, assembly.Framework ?? "default", runner, arguments, folder, environment, out string report);
                        measured = (coverage, report);
                    }
                    else if (onDevice is null)
                    {
                        start = ChildProcesses.Command(runner, arguments, folder, environment);
                    }
                    else
                    {
                        (start, follow) = onDevice.Start(server, environment);
                    }
                    start.RedirectStandardOutput = true;
                    start.RedirectStandardError = true;
                    process = await ChildProcesses.StartAsync(start);
                }
                catch (Exception failed) when (failed is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
                {
                    throw new TestHostFailed(TestingWords.HostCouldNotStart(name, RefusedException.Of(failed)));
                }
                heard = ChildProcesses.Hear(process, line => Keep(said, line), line => Keep(said, line));
                IdeErrors.Observe(heard);
                if (follow is not null)
                {
                    // Its output ends as it does, killed or not, however long the Process object lasts.
                    IdeErrors.Observe(follow(heard));
                }
                id = process.Id;
            }
            else if (onDevice is not null)
            {
                try
                {
                    apart = await debugger.DebugOnDeviceAsync(onDevice.Plan(server, environment));
                }
                catch (InvalidOperationException undebugged)
                {
                    throw new TestHostFailed(TestingWords.HostNotDebugged(name, RefusedException.Of(undebugged)));
                }
            }
            else
            {
                id = await debugger.LaunchAsync(new TestHostStart(runner, arguments, folder, environment, assembly.Framework));
            }
            TcpClient client;
            try
            {
                client = await AcceptAsync(listener, process, heard, id, apart, name, said, held, cancel);
            }
            catch
            {
                End(process, id, apart);
                process?.Dispose();
                throw;
            }
            Notifications target = new(name, log);
            // What the test host sends is handled in the order it came, so its run's end is told after its last result.
            JsonRpcPeer peer = new(client.GetStream(), asked is null ? null : new JsonSerializerOptions { Converters = { TestUpdate.ReaderOf(asked) } });
            peer.On<TestUpdate>("testing/testUpdates/tests", target.Tests);
            peer.On<PlatformLog>("client/log", target.Log);
            peer.On<PlatformLog>("client/showMessage", target.Log);
            peer.On<TracedJson>("telemetry/update", update => Trace("<--", "telemetry/update", update?.Json));
            peer.On<TracedJson>("testing/testUpdates/attachments", update => Trace("<--", "testing/testUpdates/attachments", update?.Json));
            peer.Start();
            Host host = new(name, process, id, apart, client, peer, target, said, heard) { measured = measured };
            try
            {
                JsonObject initialize = new()
                {
                    ["processId"] = Environment.ProcessId,
                    ["clientInfo"] = new JsonObject { ["name"] = "Passenger", ["version"] = Product.Version },
                    // Stateful, as an IDE's test window is, which the frameworks run in their design mode for.
                    ["capabilities"] = new JsonObject { ["testing"] = new JsonObject { ["debuggerProvider"] = false, ["isStateful"] = true } },
                };
                Trace("-->", "initialize", initialize);
                await host.AskAsync("initialize", initialize, tellCanceled: false, cancel);
            }
            catch
            {
                host.stopped = true;
                await host.DisposeAsync();
                throw;
            }
            return host;
        }

        /// <summary>Asks for a discovery or a run, each test node it changes handed over a notification at a time, until the
        /// platform says the request has told all it will. False when it was canceled first: the test host is then given a
        /// moment to stop, what it reports meanwhile still handed over.</summary>
        public async Task<bool> RequestAsync(string method, IReadOnlyList<Found>? tests, Action<IReadOnlyList<PlatformNode>> changed, CancellationToken cancel)
        {
            Guid run = Guid.NewGuid();
            TestRequest parameters = new(tests, run);
            Task told = target.Expect(run, changed);
            Trace("-->", method, parameters);
            try
            {
                // Canceled, the platform is sent $/cancelRequest.
                await AskAsync(method, parameters, tellCanceled: true, cancel);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                stopped = true;
                await Task.WhenAny(told, Task.Delay(StopLimit, CancellationToken.None));
                return false;
            }
            // The answer can overtake the notifications before it: the run's end is told after the last of them.
            if (await Task.WhenAny(told, Task.Delay(ExitLimit, CancellationToken.None)) != told)
            {
                IdeLog.Write(IdeLog.Tests, $"{name} answered {method} without saying its updates had ended");
            }
            return true;
        }

        /// <summary>Tells the test host to exit and waits a while for it; one that does not is ended, unless the debugger
        /// has it and it was not stopped (the person may be stopped in it).</summary>
        public async ValueTask DisposeAsync()
        {
            try
            {
                await peer.TellAsync("exit", new JsonObject());
            }
            catch (JsonRpcFailed)
            {
                // Gone already.
            }
            TimeSpan limit = stopped ? StopLimit : measured is null ? ExitLimit : ReportLimit;
            if (!await Exited(limit) && (process is not null || stopped))
            {
                IdeLog.Write(IdeLog.Tests, string.Create(CultureInfo.InvariantCulture, $"{name} (process {processId}) had not exited {Durations.Said(limit)} after it was told to, and is ended"));
                End(process, processId, apart);
            }
            else if (measured is ({ } run, { } report))
            {
                run.Wrote(report);
            }
            peer.Dispose();
            client.Dispose();
            process?.Dispose();
        }

        /// <summary>Asks the test host, its answer in the trace; one it refuses or never gives fails the host.</summary>
        private async Task AskAsync(string method, object parameters, bool tellCanceled, CancellationToken cancel)
        {
            try
            {
                TracedJson? answer = await peer.AskAsync<TracedJson>(method, parameters, tellCanceled, cancel);
                Trace("<--", method, answer?.Json);
            }
            catch (JsonRpcFailed failed)
            {
                throw await FailedAsync(failed.Refused ? TestingWords.HostRefused(name, method, RefusedException.Of(failed)) : TestingWords.HostEndedUnanswered(name, method));
            }
        }

        private async Task<bool> Exited(TimeSpan limit)
        {
            long began = Stopwatch.GetTimestamp();
            while (Alive(process, processId, apart))
            {
                if (Stopwatch.GetElapsedTime(began) >= limit)
                {
                    return false;
                }
                await Task.Delay(50, CancellationToken.None);
            }
            return true;
        }

        /// <summary>Why the host failed, with what its program wrote last, once it has had a moment to end and what it wrote
        /// has been read to its end.</summary>
        private async Task<TestHostFailed> FailedAsync(Words why)
        {
            if (process is not null && await Exited(TimeSpan.FromSeconds(1)))
            {
                await heard.WaitAsync(TimeSpan.FromSeconds(1), CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
                why = TestingWords.HostFailedWithCode(why, ExitCodes.Words(process.ExitCode));
            }
            return new TestHostFailed(why, Written(said));
        }

        /// <summary>The test host's connection, once its program makes it; failed if the program ends without having made it
        /// or, run by the runner, takes longer than <see cref="ConnectLimit"/> to (under the debugger the person may be
        /// stopped in it).</summary>
        private static async Task<TcpClient> AcceptAsync(TcpListener listener, Process? process, Task heard, int id, Task? apart, string name, StringBuilder said, bool held,
            CancellationToken cancel)
        {
            using CancellationTokenSource giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<TcpClient> accepting = listener.AcceptTcpClientAsync(giveUp.Token).AsTask();
            if (held)
            {
                accepting = HeldAsync(accepting, ended.Task);
            }
            UnawaitedWork.Dismiss(accepting);
            long began = Stopwatch.GetTimestamp();
            try
            {
                while (!accepting.IsCompleted)
                {
                    await Task.WhenAny(accepting, Task.Delay(100, CancellationToken.None));
                    cancel.ThrowIfCancellationRequested();
                    if (!accepting.IsCompleted && !Alive(process, id, apart))
                    {
                        ended.SetResult();
                        if (await MadeAsync(listener, accepting, giveUp, cancel) is { } made)
                        {
                            return made;
                        }
                        Words gone = TestingWords.HostEndedUnconnected(name);
                        if (process is not null)
                        {
                            // What it wrote last is read to its end before it is quoted.
                            await Task.WhenAll(process.WaitForExitAsync(CancellationToken.None), heard).WaitAsync(TimeSpan.FromSeconds(1), CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
                            gone = TestingWords.HostEndedWithCodeUnconnected(name, ExitCodes.Words(process.ExitCode));
                        }
                        throw new TestHostFailed(gone, Written(said));
                    }
                    if (!accepting.IsCompleted && process is not null && Stopwatch.GetElapsedTime(began) > ConnectLimit)
                    {
                        throw new TestHostFailed(TestingWords.HostUnconnected(name, Durations.Words(ConnectLimit)), Written(said));
                    }
                }
                return await accepting;
            }
            finally
            {
                giveUp.Cancel();
            }

            static async Task<TcpClient> HeldAsync(Task<TcpClient> accepting, Task until)
            {
                TcpClient client = await accepting;
                await until;
                return client;
            }
        }

        /// <summary>The connection a test host that has ended made before it ended, whichever the runner heard first: what
        /// the accept under way took, stopped now, else what waits in the listener's queue; null where it made none.</summary>
        private static async Task<TcpClient?> MadeAsync(TcpListener listener, Task<TcpClient> accepting, CancellationTokenSource giveUp, CancellationToken cancel)
        {
            giveUp.Cancel();
            try
            {
                return await accepting;
            }
            catch (OperationCanceledException)
            {
                // It had taken none.
            }
            return listener.Pending() ? await listener.AcceptTcpClientAsync(cancel) : null;
        }

        /// <summary>Whether a test host runs: the runner's own process, a device's app debugged there while its session lasts
        /// (<paramref name="apart"/>), else the process the debugger started.</summary>
        private static bool Alive(Process? process, int id, Task? apart) =>
            apart is not null ? !apart.IsCompleted : process is not null ? DotnetProcesses.Runs(process) : DotnetProcesses.Runs(id);

        /// <summary>Ends a test host: the runner's own with all it started, the debugger's alone; a device's app debugged there
        /// ends with its session, which the run's end stops.</summary>
        private static void End(Process? process, int id, Task? apart)
        {
            if (process is not null)
            {
                ChildProcesses.Kill(process);
                return;
            }
            if (apart is not null)
            {
                return;
            }
            try
            {
                using Process running = Process.GetProcessById(id);
                running.Kill();
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // It had ended.
            }
        }

        private static void Keep(StringBuilder said, string line)
        {
            lock (said)
            {
                said.Append(line).Append('\n');
                if (said.Length > Kept)
                {
                    said.Remove(0, said.Length - Kept);
                }
            }
        }

        /// <summary>What the host's program wrote, as far as it was read.</summary>
        private static string Written(StringBuilder said)
        {
            lock (said)
            {
                return said.ToString().Trim();
            }
        }
    }

    /// <summary>A message to or from a test host, in vstest.log while protocols are traced.</summary>
    private static void Trace(string direction, string method, string? json)
    {
        if (IdeLog.Traces)
        {
            IdeLog.Write(IdeLog.Tests, $"{direction} {method} {json ?? "null"}");
        }
    }

    private static void Trace(string direction, string method, object parameters)
    {
        if (IdeLog.Traces)
        {
            Trace(direction, method, JsonSerializer.Serialize(parameters));
        }
    }

    /// <summary>What a test host sends: the test nodes a request changes, which the request under way takes, until the
    /// platform's update with no changes ends them; what its output device says.</summary>
    private sealed class Notifications(string name, Action<Words>? log)
    {
        private readonly Lock gate = new();
        private (Guid Run, Action<IReadOnlyList<PlatformNode>> Changed, TaskCompletionSource Ended)? expected;

        public Task Expect(Guid run, Action<IReadOnlyList<PlatformNode>> changed)
        {
            TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (gate)
            {
                expected = (run, changed, ended);
            }
            return ended.Task;
        }

        public void Tests(TestUpdate? update)
        {
            Trace("<--", "testing/testUpdates/tests", update?.Json);
            (Guid Run, Action<IReadOnlyList<PlatformNode>> Changed, TaskCompletionSource Ended)? request;
            lock (gate)
            {
                request = expected;
            }
            if (request is not { } asked || update?.Run != asked.Run)
            {
                return;
            }
            if (update.Changes is not { } changes)
            {
                asked.Ended.TrySetResult();
                return;
            }
            if (changes.Count > 0)
            {
                asked.Changed(changes);
            }
        }

        public void Log(PlatformLog? message)
        {
            if (message?.Message is { Length: > 0 } text)
            {
                Said(message.Level ?? "Information", $"{name}: {text}", log);
            }
        }
    }
}
