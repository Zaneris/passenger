using System.Globalization;
using System.Security.Cryptography;
using Passenger.App.Debugging;
using Passenger.Core;

namespace Passenger.App.Run.Devices;

/// <summary>Where a launch plan runs its app other than on this machine: the target chosen and the framework built for
/// it, and once its build is installed there, the app's start (<see cref="App"/>).</summary>
public sealed record DeviceLaunch(KeptTarget Target, string Framework)
{
    public IDeviceApp? App { get; init; }
}

/// <summary>An app installed where it runs other than this machine (an Android device's or emulator's, an iOS simulator's),
/// as <see cref="DeviceStart"/> puts Passenger's relay and inspector in it and takes them out again.</summary>
public interface IDeviceApp
{
    /// <summary>The app's id there: an Android package, an Apple bundle identifier.</summary>
    string Package { get; }

    /// <summary>The app's process as its start said it began, from what the console shows of the start's first lines;
    /// null until it has.</summary>
    string? StartedIn(Passenger.Text.TextSnapshot shown);

    /// <summary>What a start puts in the app beside its build (<see cref="DeviceLaunches.PutInAsync"/> on Android): the relay
    /// where <paramref name="relayed"/>, the inspector and the update handlers' hook where given; what went in, the relay's
    /// session, else why not. Whatever fails partway, or is stopped, is taken out again.</summary>
    Task<(DevicePut? Put, RelaySession? Relay, Words? Problem)> PutInAsync(bool relayed, DeviceInspector? inspector, UpdateHandlerHook.DeviceReach? handlers,
        CancellationToken cancel);

    /// <summary>The app ended there (unless <paramref name="stop"/> is false) and what a start put in taken out. Never throws.</summary>
    Task EndAsync(DevicePut? put, bool stop);

    /// <summary>The build's environment back in the app once it has read the one a start put in. Never throws.</summary>
    Task PutBackEnvironmentAsync(DevicePut put);

    /// <summary>A one-line shell command ending what a start of the app leaves on its device where Passenger ends before the
    /// start is out (its app, once <paramref name="started"/>; what it marked there, as <paramref name="put"/> says), which
    /// the watchdog runs (<see cref="DeviceStart"/>); null where nothing is a command's to end.</summary>
    string? LeftEnd(DevicePut? put, bool started);
}

/// <summary>A Debug start's relay in an app on a device: the local address it is reached at (adb's forward to its socket, a
/// simulator's port on this machine), the token it takes a client by, the build's copies of what the app loads, and what to
/// put back once debugging ends; <see cref="Given"/> the variables the app's start gives it, where its device takes them
/// from the start rather than from a file in the app (a simulator's).</summary>
public sealed record RelaySession(string Address, int Port, string Token, string Modules, string Abi, string? Linked)
{
    public IReadOnlyDictionary<string, string> Given { get; init; } = new Dictionary<string, string>();
}

/// <summary>What a start put in an app on its device beside its build, which its end takes out: the device's ABI, where
/// the build's environment file pointed, whether the relay and the files carried in (the inspector's, the update handlers'
/// hook) went in, the local ports adb forwards to their sockets, and the abstract sockets it reverses to Passenger.</summary>
public sealed record DevicePut(string Abi, string? Linked, bool Relayed, bool Carried, IReadOnlyList<int> Ports)
{
    /// <summary>The abstract sockets on the device adb's reverse carries to this machine.</summary>
    public IReadOnlyList<string> Reversed { get; init; } = [];
}

/// <summary>Passenger's inspector as a start puts it in an Avalonia or MAUI app on a device: its files, the variables its
/// startup hook reads (<see cref="Variables"/>), the socket it listens on, and where Passenger reaches it once the start
/// has put it in (<see cref="Reach(int)"/>).</summary>
public sealed class DeviceInspector(string socket, string token, IReadOnlyList<string> files, IReadOnlyList<KeyValuePair<string, string>> more)
{
    private readonly TaskCompletionSource<System.Net.EndPoint> reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The socket the inspector listens on in the app: an abstract one's name on Android, a loopback port's number
    /// on an iOS simulator, a Unix socket's path in a Mac Catalyst app's container.</summary>
    public string Socket { get; } = socket;

    /// <summary>The line Passenger first writes, by which the inspector takes it.</summary>
    public string Token { get; } = token;

    /// <summary>The inspector's files on this machine, put in the app's <see cref="AndroidApp.Carried"/> folder.</summary>
    public IReadOnlyList<string> Files { get; } = files;

    /// <summary>Where Passenger reaches the inspector once the start has put it in: the local port adb forwards to its
    /// socket, the simulator's port, or the socket's path; faulted where it could not.</summary>
    public Task<System.Net.EndPoint> Reached => reached.Task;

    /// <summary>The inspector reached at a port of this machine's loopback.</summary>
    public void Reach(int port) => reached.TrySetResult(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port));

    /// <summary>The inspector reached at the Unix socket of a path.</summary>
    public void Reach(string path) => reached.TrySetResult(new System.Net.Sockets.UnixDomainSocketEndPoint(path));

    public void Unreached(Words why) => reached.TrySetException(new InspectorUnreachedException(why));

    /// <summary>The variables the app's environment takes for the inspector in <paramref name="folder"/>: its startup hook
    /// first among those the build's environment names (<paramref name="built"/>), its socket and token, and the rest the
    /// launch gives it.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Variables(string folder, IReadOnlyList<KeyValuePair<string, string>> built)
    {
        string hook = $"{folder}/{Path.GetFileName(Files[0])}";
        string? others = built.LastOrDefault(v => v.Key == RuntimeVariables.StartupHooks).Value;
        return [new(RuntimeVariables.StartupHooks, others is { Length: > 0 } ? $"{hook}:{others}" : hook),
            new(Passenger.Inspector.Wire.SocketVariable, $"{Passenger.Inspector.Wire.Listens}{Socket}"), new(Passenger.Inspector.Wire.TokenVariable, Token), .. more];
    }
}

/// <summary>Why Passenger's inspector in an app on a device was not reached (<see cref="DeviceInspector.Reached"/>), in each
/// reader's language.</summary>
public sealed class InspectorUnreachedException(Words why) : IOException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>An Android launch's steps around its build: the target found again (an emulator started where its AVD is
/// not running), the app installed and its start read (<see cref="ReadyAsync"/>); for Debug, Passenger's relay put in
/// the app with the runtime's profiler variables in the build's own environment file (<see cref="PutInAsync"/>), and
/// all of it taken out again as the session ends (<see cref="EndAsync"/>), each start's held by its <see cref="DeviceStart"/>.
/// Nothing goes into the project or its build.</summary>
public static class DeviceLaunches
{
    /// <summary>A launch's device among those its platform's tools list for its project (<paramref name="name"/>), said as it
    /// is looked for: the tools, and every target listed; why not, where the tools list none or the device is not among them.</summary>
    private static async Task<(DeviceTarget? Target, TTools? Tools, IReadOnlyList<DeviceTarget> Targets, Words? Problem)> FoundAsync<TTools>(DeviceLaunch device,
        string project, string name, IReadOnlyDictionary<string, string> globals, Action<Words> say,
        Func<string, string, IReadOnlyDictionary<string, string>, CancellationToken, Task<(IReadOnlyList<DeviceTarget> Targets, TTools? Tools, Words? Why)>> list,
        CancellationToken cancel) where TTools : class
    {
        say(DeviceWords.LookingFor(device.Target.Said));
        (IReadOnlyList<DeviceTarget> targets, TTools? tools, Words? unlisted) = await list(project, device.Framework, globals, cancel);
        return tools is null ? (null, null, targets, unlisted)
            : DeviceTargets.Find(device.Target, targets) is { } target ? (target, tools, targets, null)
            : (null, tools, targets, DeviceTargets.Gone(device.Target, targets, name));
    }

    /// <summary>A plan's device found and its app installed, what a start whose end never reached the device left in the app
    /// taken out (<see cref="AndroidApp.TakeOutLeft"/>), the plan's program then the device's shell running the app and
    /// writing its log (<see cref="AndroidApp.Run"/>), or on an iOS simulator simctl's launch (<see cref="SimulatorReadyAsync"/>,
    /// from <paramref name="ahead"/> where given); why not, in words for the person. <paramref name="listed"/> is told the targets
    /// found, one started among them as running, and <paramref name="startedSimulator"/> each simulator it booted (simctl, UDID).</summary>
    public static async Task<(LaunchPlan? Plan, Words? Problem)> ReadyAsync(LaunchPlan plan, IReadOnlyDictionary<string, string> globals, bool unseen, Action<Words> say,
        Action<IReadOnlyList<DeviceTarget>> listed, CancellationToken cancel, Action<string, string>? startedSimulator = null, SimulatorAhead? ahead = null)
    {
        if (plan.Device is not { } device || plan.Project is not { } project)
        {
            return (plan, null);
        }
        string name = Path.GetFileNameWithoutExtension(project);
        if (IsSimulator(device))
        {
            return await SimulatorReadyAsync(plan, device, project, name, globals, unseen, say, listed, startedSimulator, ahead, cancel);
        }
        if (device.Target.Platform != TargetPlatform.Android)
        {
            return (null, Refusals.NotYetOn(device.Target.Said));
        }
        (DeviceTarget? target, AndroidTools? tools, IReadOnlyList<DeviceTarget> targets, Words? unfound) =
            await FoundAsync(device, project, name, globals, say, AndroidDevices.ListAsync, cancel);
        if (target is null || tools is null)
        {
            return (null, unfound);
        }
        string serial = target.Id;
        if (!target.Running)
        {
            (string? booted, Words? unbooted) = await AndroidDevices.BootAsync(tools, target.Avd ?? target.Id, unseen, say, cancel);
            if (booted is null)
            {
                return (null, unbooted);
            }
            serial = booted;
            targets = [.. targets.Select(t => t == target ? t with { Id = booted, Running = true } : t)];
        }
        listed(targets);
        say(DeviceWords.Installing(name, target.Said));
        (AndroidApp? app, Words? uninstalled) = await AndroidDevices.DeployAsync(project, device.Framework, serial, tools.Adb, globals, cancel);
        if (app is null)
        {
            return (null, DeviceWords.NotInstalled(name, target.Said, uninstalled!));
        }
        // Run to its end however the start is stopped, so the app is never left between the build's environment and none.
        if (await AndroidDevices.AdbAsync(tools.Adb, app.TakeOutLeft(), CancellationToken.None) is { Succeeded: false } unleft)
        {
            IdeLog.Write(IdeLog.Ide, $"What an earlier start left in {app.Package} on {target.Name} may not all be out: {unleft.Said}");
        }
        await TakeOutLeftRulesAsync(app);
        return (plan with
        {
            Program = app.Adb,
            Arguments = app.Run(),
            Leading = app.Run().Count,
            WorkingDirectory = Path.GetDirectoryName(project)!,
            Device = device with { App = app },
        }, null);
    }

    /// <summary>Whether a launch runs on an iOS simulator.</summary>
    public static bool IsSimulator(DeviceLaunch device) => device.Target is { Platform: TargetPlatform.Ios, Kind: TargetKind.Simulator };

    /// <summary>An iOS simulator start's work before its build: the simulator found among those its workload lists, where the
    /// build makes the app asked of MSBuild, and where the simulator is shut down its boot begun, told to <paramref name="booted"/>
    /// first, so it starts while the build runs; <paramref name="shutDown"/> shuts it down again where the start ends before
    /// its install (<see cref="SimulatorAhead"/>). Why not, in words for the person, where the simulator or the app is not found.</summary>
    public static async Task<(SimulatorAhead? Ahead, Words? Problem)> AheadAsync(LaunchPlan plan, IReadOnlyDictionary<string, string> globals, Action<Words> say,
        Action<string, string>? booted, Func<string, string, Task>? shutDown, CancellationToken cancel)
    {
        DeviceLaunch device = plan.Device!;
        string project = plan.Project!;
        string name = Path.GetFileNameWithoutExtension(project);
        (DeviceTarget? target, AppleTools? tools, IReadOnlyList<DeviceTarget> targets, Words? unfound) =
            await FoundAsync(device, project, name, globals, say, AppleSimulators.ListAsync, cancel);
        if (target is null || tools is null)
        {
            return (null, unfound);
        }
        // Before any boot: MSBuild asked as the simulator's system starts takes many times as long, minutes on a loaded machine.
        (AppleBundle? bundle, Words? unsaid) = await AppleBuilds.AskAsync(project, device.Framework, TargetPlatform.Ios, globals, say, cancel);
        if (bundle is null)
        {
            return (null, unsaid);
        }
        if (target.Running)
        {
            return (new SimulatorAhead(target, tools, targets, bundle), null);
        }
        // Told before its boot, so one stopped partway is shut down with the folder too.
        booted?.Invoke(tools.Simctl, target.Id);
        DeviceTarget up = target with { Running = true };
        return (new SimulatorAhead(up, tools, [.. targets.Select(t => t == target ? up : t)], bundle, stop => AppleSimulators.BootAsync(tools, target, say, stop),
            shutDown, cancel), null);
    }

    /// <summary>A plan's iOS simulator found and booted (<see cref="AheadAsync"/>, here where no <paramref name="ahead"/> did
    /// it before the build), the built app read (<see cref="AppleBuilds.ReadAsync(AppleBundle, CancellationToken)"/>) and
    /// installed there, the simulator's window opened in the background for a Passenger someone sees (<see cref="AppleSimulators.ShowAsync"/>,
    /// the Run window's notes saying why not), the plan then simctl launching the app afresh (<see cref="SimulatorApp.Launch"/>);
    /// why not, in words for the person. A simulator booted here is told to <paramref name="booted"/>, whose folder shuts it down.</summary>
    private static async Task<(LaunchPlan? Plan, Words? Problem)> SimulatorReadyAsync(LaunchPlan plan, DeviceLaunch device, string project, string name,
        IReadOnlyDictionary<string, string> globals, bool unseen, Action<Words> say, Action<IReadOnlyList<DeviceTarget>> listed, Action<string, string>? booted,
        SimulatorAhead? ahead, CancellationToken cancel)
    {
        SimulatorAhead? own = null;
        if (ahead is null)
        {
            (own, Words? unready) = await AheadAsync(plan, globals, say, booted, null, cancel);
            if (own is null)
            {
                return (null, unready);
            }
        }
        await using SimulatorAhead? owned = own;
        SimulatorAhead found = ahead ?? own!;
        if (await found.BootedAsync(say) is { } unbooted)
        {
            return (null, unbooted);
        }
        DeviceTarget target = found.Target;
        AppleTools tools = found.Tools;
        listed(found.Targets);
        (AppleBuild? built, Words? unread) = await AppleBuilds.ReadAsync(found.Bundle, cancel);
        if (built is null)
        {
            return (null, unread);
        }
        // simctl starts the app by its bundle identifier.
        if (built.Package.Length == 0)
        {
            return (null, DeviceWords.NoBundleIdentifier(name, DeviceTargets.Named(TargetPlatform.Ios), Path.GetFileName(built.Bundle)));
        }
        say(DeviceWords.Installing(name, target.Said));
        (SimulatorApp? app, Words? uninstalled) = await AppleSimulators.InstallAsync(built, target.Id, tools, cancel);
        if (app is null)
        {
            return (null, DeviceWords.NotInstalled(name, target.Said, uninstalled!));
        }
        Words? unshown = await AppleSimulators.ShowAsync(tools, target, unseen, cancel);
        IReadOnlyList<string> launch = app.Launch(plan.OwnArguments);
        return (plan with
        {
            Program = tools.Simctl,
            Arguments = launch,
            Leading = launch.Count - plan.OwnArguments.Count(),
            WorkingDirectory = Path.GetDirectoryName(project)!,
            Device = device with { App = app },
            Notes = unshown is null ? plan.Notes : [.. plan.Notes, unshown],
        }, null);
    }

    /// <summary>Waited for once a start has put Passenger's relay in an app and forwarded a port to it, before the start goes
    /// on: a test's way to stop a start there. Null waits for nothing.</summary>
    public static Func<Task>? HeldPuts { get; set; }

    /// <summary>Waited for once a start has put in the app all it puts there, before the start goes on to start the app: a
    /// test's way to stop a start between its put and the app's start. Null waits for nothing.</summary>
    public static Func<Task>? HeldStarts { get; set; }

    /// <summary>Waited for as an app's end on its device begins, before anything there is ended or taken out: a test's way to
    /// hold a clean-up. Null waits for nothing.</summary>
    public static Func<Task>? HeldEnds { get; set; }

    /// <summary>The variable holding each app's end on a device that many milliseconds as it begins, where
    /// <see cref="HeldEnds"/> holds nothing: a test's hold of a clean-up in a Passenger of its own (<c>--mcp</c>).</summary>
    [IdentifierHome]
    public const string EndHoldVariable = "PASSENGER_DEVICE_END_HOLD_MS";

    /// <summary>How long each app's end on a device is held as it begins: none, or what <see cref="EndHoldVariable"/> gives;
    /// a value there that is no whole number of milliseconds above 0 is fatal.</summary>
    public static TimeSpan EndHold => EnvironmentValues.Milliseconds(EndHoldVariable, TimeSpan.Zero);

    /// <summary>How long Passenger's end and a folder's wait for its apps' ends on devices, apart from what else they wait for:
    /// force-stop's own wait for the process to go, then each thing taken out, one adb call at a time, on a loaded machine.</summary>
    public static TimeSpan EndLimit => Waits.Of(TimeSpan.FromSeconds(30));

    /// <summary>What a start puts in an app beside its build (<see cref="DeviceStart"/>): the relay (<paramref name="relayed"/>)
    /// and its token, the inspector's files and the update handlers' hook (<paramref name="handlers"/>), copied in by the
    /// app's own shell; the build's environment with their variables; a port forwarded to the relay's and the inspector's
    /// socket, the hook's reversed to Passenger; and, for the relay, the app marked as debugged. Whatever fails partway, or
    /// is stopped once the files are in, is taken out again.</summary>
    internal static async Task<(DevicePut? Put, RelaySession? Relay, Words? Problem)> PutInAsync(AndroidApp app, bool relayed, DeviceInspector? inspector,
        UpdateHandlerHook.DeviceReach? handlers, CancellationToken cancel)
    {
        ChildResult abiRead = await AndroidDevices.AdbAsync(app.Adb, app.On("shell", "getprop", "ro.product.cpu.abi"), cancel);
        string abi = abiRead.Output.Trim();
        string? relay = null;
        if (relayed)
        {
            if (AndroidApp.RelayRuntime(abi) is not { } runtime)
            {
                return (null, null, abi.Length > 0 ? DeviceWords.AbiUnreached(abi) : DeviceWords.UnknownAbiUnreached);
            }
            relay = CarriedFiles.Relay(runtime, AndroidApp.RelayFile);
            if (!File.Exists(relay))
            {
                return (null, null, DeviceWords.NoRelayCarried(runtime, relay));
            }
        }
        string built = app.BuiltEnvironment(abi);
        if (!File.Exists(built))
        {
            return (null, null, DeviceWords.NotDebugBuild(Putting(relayed), app.Package, abi, built));
        }
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        string socket = DeviceSockets.Named("debug");
        IReadOnlyList<KeyValuePair<string, string>> variables = AndroidEnvironment.Read(await File.ReadAllBytesAsync(built, cancel));
        if (relayed)
        {
            variables = AndroidEnvironment.With(variables, app.RelayVariables(abi, socket, token));
        }
        if (inspector is not null)
        {
            variables = AndroidEnvironment.With(variables, inspector.Variables(app.Carried, variables));
        }
        if (handlers is not null)
        {
            variables = AndroidEnvironment.With(variables, handlers.Variables(app.Carried, variables));
        }
        byte[] environment = AndroidEnvironment.Write(variables);
        List<(string Local, string Remote)> pushed = [];
        if (relay is not null)
        {
            pushed.Add((relay, app.Staged("relay")));
        }
        IReadOnlyList<string> files = [.. inspector?.Files ?? [], .. handlers is null ? [] : (string[])[UpdateHandlerHook.HookPath]];
        foreach (string file in files)
        {
            pushed.Add((file, app.Staged(Path.GetFileName(file))));
        }
        string staged = Path.Combine(Path.GetTempPath(), $"passenger-{Guid.NewGuid():N}-environment");
        try
        {
            // Only the person reads it: it holds the tokens.
            AtomicFile.Write(staged, environment, OperatingSystem.IsWindows() ? null : UnixFileMode.UserRead | UnixFileMode.UserWrite);
            foreach ((string local, string remote) in pushed.Append((staged, app.Staged("environment"))))
            {
                if (await AndroidDevices.AdbAsync(app.Adb, app.On("push", local, remote), cancel) is { Succeeded: false } unpushed)
                {
                    return (null, null, DeviceWords.NotCopied(Putting(relayed), ChildResult.FirstLineOf(unpushed.Error + unpushed.Output)));
                }
            }
        }
        finally
        {
            File.Delete(staged);
        }
        string[] carried = [.. files.Select(f => Path.GetFileName(f))];
        // Run to its end however the start is stopped, so what it put in is known to take out again.
        ChildResult put = await AndroidDevices.AdbAsync(app.Adb, app.PutIn(abi, relayed, carried), CancellationToken.None);
        string? linked = put.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault(l => l.StartsWith('/'));
        DevicePut placed = new(abi, linked, relayed, carried.Length > 0, []);
        if (Unput(put) is { } why)
        {
            // What went in before the step that failed comes out again, the build's environment put back.
            await EndAsync(app, placed, stop: false);
            return (null, null, DeviceWords.NotPutIn(Putting(relayed), app.Package, why));
        }
        RelaySession? session = null;
        try
        {
            cancel.ThrowIfCancellationRequested();
            if (relayed)
            {
                if (await ForwardAsync(app, socket) is not { } port)
                {
                    await EndAsync(app, placed, stop: false);
                    return (null, null, DeviceWords.NoRelayForward);
                }
                placed = placed with { Ports = [.. placed.Ports, port] };
                session = new RelaySession(string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{port}"), port, token, app.Deployed(abi), abi, linked);
                if (HeldPuts is { } held)
                {
                    await held();
                }
                await AndroidDevices.AdbAsync(app.Adb, app.SetDebugApp(), cancel);
            }
            if (inspector is not null)
            {
                cancel.ThrowIfCancellationRequested();
                if (await ForwardAsync(app, inspector.Socket) is { } port)
                {
                    placed = placed with { Ports = [.. placed.Ports, port] };
                    inspector.Reach(port);
                }
                else
                {
                    inspector.Unreached(DeviceWords.NoInspectorForward);
                }
            }
            if (handlers is not null)
            {
                // Named before adb is asked, so a stop as it makes the reverse takes it out too, as does the watchdog.
                placed = placed with { Reversed = [handlers.Socket] };
                Making(app, Reverse, $"{DeviceSockets.Address}{handlers.Socket}", made: true);
                ChildResult reversed = await AndroidDevices.AdbAsync(app.Adb, app.On(Reverse, $"{DeviceSockets.Address}{handlers.Socket}", string.Create(CultureInfo.InvariantCulture, $"tcp:{handlers.Port}")), cancel);
                if (!reversed.Succeeded)
                {
                    // Where the reverse fails, the hook reaches nothing and the app runs on, its update handlers uncalled.
                    placed = placed with { Reversed = [] };
                    Making(app, Reverse, $"{DeviceSockets.Address}{handlers.Socket}", made: false);
                    IdeLog.Write(IdeLog.Ide, $"adb could not reverse {handlers.Socket} on {app.Serial} to the update handlers' hook: {reversed.Said}");
                }
            }
            return (placed, session, null);
        }
        catch (OperationCanceledException)
        {
            // Stopped partway: what the device holds of the start comes out again, as where a step fails.
            inspector?.Unreached(DeviceWords.StoppedBeforeInspector);
            await EndAsync(app, placed, stop: false);
            throw;
        }
    }

    /// <summary>Why the app's shell could not put in what a start staged (<see cref="AndroidApp.PutIn"/>), in the words of the
    /// step that failed; null where it put it all in. Its exit status and its errors say so, or, where the device's adb
    /// has no shell protocol and so mixes the errors into the output and always exits 0, the output names a step's failure.</summary>
    private static Words? Unput(ChildResult put)
    {
        // adb's own notices of starting its server come on its errors too.
        string? said = Lines(put.Error).FirstOrDefault(l => !l.StartsWith("* daemon", StringComparison.Ordinal));
        string? failed = Lines(put.Output).FirstOrDefault(l => l.Contains("run-as:", StringComparison.Ordinal) || l.StartsWith("cp:", StringComparison.Ordinal)
            || l.StartsWith("mkdir:", StringComparison.Ordinal) || l.StartsWith("rm:", StringComparison.Ordinal) || l.Contains(": cd:", StringComparison.Ordinal));
        return said ?? failed ?? (put.Succeeded ? null : ExitCodes.Words(put.ExitCode));

        static string[] Lines(string words) => words.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>What a put is of, as <see cref="DeviceWords"/>' selects name it: the relay, else the inspector.</summary>
    private static string Putting(bool relayed) => relayed ? "relay" : "inspector";

    /// <summary>A local port adb forwards to an abstract socket in the app, which the log names beside the socket, so a
    /// forward left behind is known by its start; null where it could not, adb's words in the log. Run to its end however
    /// the start is stopped, so the port is known to take out again.</summary>
    private static async Task<int?> ForwardAsync(AndroidApp app, string socket)
    {
        ChildResult forward = await AndroidDevices.AdbAsync(app.Adb, app.On(Forward, "tcp:0", $"{DeviceSockets.Address}{socket}"), CancellationToken.None);
        int? port = int.TryParse(forward.Output.Trim(), System.Globalization.CultureInfo.InvariantCulture, out int made) ? made : null;
        IdeLog.Write(IdeLog.Ide, port is null ? $"adb could not forward a port to {DeviceSockets.Address}{socket} on {app.Serial}: {forward.Said}"
            : string.Create(CultureInfo.InvariantCulture, $"adb forwarded tcp:{port} to {DeviceSockets.Address}{socket} on {app.Serial}"));
        if (port is not null)
        {
            Making(app, Forward, string.Create(CultureInfo.InvariantCulture, $"tcp:{port}"), made: true);
        }
        return port;
    }

    /// <summary>The app ended on its device (unless <paramref name="stop"/> is false), and what a start put in taken out: the
    /// relay and the inspector's files, the build's environment put back, the ports' forwards removed and, where it was
    /// debugged, the app no longer marked so; at once where adb says the device has gone. Never throws.</summary>
    internal static async Task EndAsync(AndroidApp app, DevicePut? put, bool stop = true)
    {
        try
        {
            if (HeldEnds is { } held)
            {
                await held();
            }
            else if (EndHold > TimeSpan.Zero)
            {
                await Task.Delay(EndHold);
            }
            if (stop && Gone(app, await AndroidDevices.AdbAsync(app.Adb, app.ForceStop(), CancellationToken.None)))
            {
                return;
            }
            if (put is null || Gone(app, await AndroidDevices.AdbAsync(app.Adb, app.TakeOut(put.Abi, put.Linked, put.Relayed, put.Carried), CancellationToken.None)))
            {
                return;
            }
            foreach (int port in put.Ports)
            {
                if (Gone(app, await RemoveAsync(app, Forward, string.Create(CultureInfo.InvariantCulture, $"tcp:{port}"))))
                {
                    return;
                }
            }
            foreach (string socket in put.Reversed)
            {
                if (Gone(app, await RemoveAsync(app, Reverse, $"{DeviceSockets.Address}{socket}")))
                {
                    return;
                }
            }
            if (put.Relayed)
            {
                await AndroidDevices.AdbAsync(app.Adb, app.ClearDebugApp(), CancellationToken.None);
            }
        }
        catch (Exception gone) when (gone is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            IdeLog.Write(IdeLog.Ide, $"{app.Package} on {app.Serial} was not ended cleanly: {gone.Message}");
        }
    }

    /// <summary>The build's environment put back in the app once the app has read the one a start put in (<paramref name="put"/>),
    /// so the app's next start, from wherever, reads the build's; adb's answer in the log where it could not. Never throws.</summary>
    internal static async Task PutBackEnvironmentAsync(AndroidApp app, DevicePut put)
    {
        try
        {
            ChildResult back = await AndroidDevices.AdbAsync(app.Adb, app.TakeOut(put.Abi, put.Linked, relay: false, carried: false), CancellationToken.None);
            if (!back.Succeeded)
            {
                IdeLog.Write(IdeLog.Ide, $"The build's environment was not put back in {app.Package} on {app.Serial} as it started: {back.Said}");
            }
        }
        catch (Exception unreached) when (unreached is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            IdeLog.Write(IdeLog.Ide, $"The build's environment was not put back in {app.Package} on {app.Serial} as it started: {unreached.Message}");
        }
    }

    /// <summary>Whether adb answered that the app's device is no longer there (unplugged, its emulator ended, offline), so
    /// nothing more of an end can reach it, which the log says.</summary>
    private static bool Gone(AndroidApp app, ChildResult answer)
    {
        if (!Unreached(app, answer))
        {
            return false;
        }
        IdeLog.Write(IdeLog.Ide, $"{app.Serial} was gone before {app.Package}'s end there was done, so nothing more of it was taken out: {answer.Said}");
        return true;
    }

    /// <summary>Whether adb answered that the app's device is no longer there.</summary>
    private static bool Unreached(AndroidApp app, ChildResult answer)
    {
        string words = answer.Error + answer.Output;
        return !answer.Succeeded && (words.Contains($"device '{app.Serial}' not found", StringComparison.Ordinal) || words.Contains("device offline", StringComparison.Ordinal));
    }

    /// <summary>A forward or a reverse a start made taken out, adb's answer in the log whatever it was, so one left behind
    /// says why.</summary>
    private static async Task<ChildResult> RemoveAsync(AndroidApp app, string kind, string what)
    {
        ChildResult removed = await AndroidDevices.AdbAsync(app.Adb, app.On(kind, "--remove", what), CancellationToken.None);
        IdeLog.Write(IdeLog.Ide, removed.Succeeded ? $"adb took out the {kind} of {what} on {app.Serial}"
            : $"adb did not take out the {kind} of {what} on {app.Serial}: {removed.Said}");
        if (removed.Succeeded || Unreached(app, removed))
        {
            Making(app, kind, what, made: false);
        }
        return removed;
    }

    private const string Forward = "forward";
    private const string Reverse = "reverse";

    /// <summary>The forwards (by their port here) and reverses (by their socket there) this process's starts have made and not
    /// yet taken out, by adb and device: the watchdog takes them out however Passenger ends (<see cref="ChildProcesses.AtIdeEnd"/>).</summary>
    private static readonly HashSet<(string Adb, string Serial, string Kind, string What)> Made = [];

    /// <summary>A forward or reverse made, or taken out, told to the watchdog where that changes what it takes out. Any thread.</summary>
    private static void Making(AndroidApp app, string kind, string what, bool made)
    {
        lock (Made)
        {
            if (made ? Made.Add((app.Adb, app.Serial, kind, what)) : Made.Remove((app.Adb, app.Serial, kind, what)))
            {
                ChildProcesses.AtIdeEnd(nameof(DeviceLaunches), Made.Count == 0 ? null : string.Join("; ", Made.Select(m =>
                    string.Join(' ', ((string[])[m.Adb, "-s", m.Serial, m.Kind, "--remove", m.What]).Select(word => global::Passenger.Terminal.ShellWords.Quoted(word, ShellKind.Posix))))));
            }
        }
    }

    /// <summary>The forwards and reverses on the app's device to a socket a Passenger no longer running named
    /// (<see cref="DeviceSockets.LeftBehind"/>) taken out, as one killed, or one on a system with no watchdog, leaves them:
    /// never another program's, nor a running Passenger's. What adb could not list or take out is said in the log.</summary>
    private static async Task TakeOutLeftRulesAsync(AndroidApp app)
    {
        // adb lists every device's forwards, each line the device's serial, the port here and the socket there.
        foreach (string[] rule in Rules(await AndroidDevices.AdbAsync(app.Adb, app.On(Forward, "--list"), CancellationToken.None)))
        {
            if (rule is [var serial, var local, var remote] && serial == app.Serial && DeviceSockets.LeftBehind(remote))
            {
                await RemoveAsync(app, Forward, local);
            }
        }
        // The device's own reverses, each line its transport, the socket there and the port here.
        foreach (string[] rule in Rules(await AndroidDevices.AdbAsync(app.Adb, app.On(Reverse, "--list"), CancellationToken.None)))
        {
            if (rule is [_, var remote, _] && DeviceSockets.LeftBehind(remote))
            {
                await RemoveAsync(app, Reverse, remote);
            }
        }

        IEnumerable<string[]> Rules(ChildResult listed)
        {
            if (!listed.Succeeded)
            {
                IdeLog.Write(IdeLog.Ide, $"adb's rules on {app.Serial} could not be listed, so none an earlier Passenger left was taken out: {listed.Said}");
                return [];
            }
            return listed.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
