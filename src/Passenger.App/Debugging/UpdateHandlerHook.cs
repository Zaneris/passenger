using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Dap;
using Wire = Passenger.UpdateHandlers.Wire;

namespace Passenger.App.Debugging;

/// <summary>Passenger's end of its hook in a program it debugs with Hot Reload (Passenger.UpdateHandlers): a socket of the
/// launch's own the hook connects to as the program starts, told after each update the debugger applied, so the program's
/// MetadataUpdateHandlers run as the runtime's own Hot Reload agent runs them and a Blazor component renders the edit at
/// once. A handler that failed is said where the program's output is. Never waited on: the program may be paused, its
/// hook's thread with it, and runs the handlers as it goes on. Ended with its session. For an app on a device it listens
/// on a port of this machine instead, which adb's reverse reaches from an abstract socket there (<see cref="OnDevice"/>),
/// taking only the hook that says the token it was given.</summary>
public sealed class UpdateHandlerHook : IDisposable
{
    private static int made;
    private readonly Socket listener;
    private readonly CancellationTokenSource closing = new();
    private readonly SemaphoreSlim writing = new(1, 1);
    private NetworkStream? stream;

    private UpdateHandlerHook(string? socket, Socket listener, DeviceReach? device = null)
    {
        this.listener = listener;
        SocketPath = socket;
        Device = device;
        // Not held: it waits as long as the program runs, which nothing drawn waits for.
        IdeErrors.Observe(BackgroundWork.Unheld(ServeAsync));
    }

    /// <summary>The hook beside the app, as its build carries it.</summary>
    public static string HookPath => Path.Combine(AppContext.BaseDirectory, "updatehandlers", "Passenger.UpdateHandlers.dll");

    /// <summary>Where it listens for the hook on this machine; null where it listens for an app on a device.</summary>
    public string? SocketPath { get; }

    /// <summary>How the hook in an app on a device reaches it: the abstract socket adb's reverse listens on there, the port
    /// here it carries connections to, and the token the hook says first; null for a program on this machine.</summary>
    public DeviceReach? Device { get; }

    /// <summary>How the hook in an app on a device reaches Passenger, and the variables the app's environment takes for the
    /// hook carried in <c>folder</c> (<see cref="Variables"/>).</summary>
    public sealed record DeviceReach(string Socket, int Port, string Token)
    {
        /// <summary>The hook first among the startup hooks <paramref name="built"/> names, its abstract socket and its token.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Variables(string folder, IReadOnlyList<KeyValuePair<string, string>> built)
        {
            string hook = $"{folder}/{Path.GetFileName(HookPath)}";
            string? others = built.LastOrDefault(v => v.Key == RuntimeVariables.StartupHooks).Value;
            return [new(RuntimeVariables.StartupHooks, others is { Length: > 0 } ? $"{hook}:{others}" : hook),
                new(Wire.SocketVariable, $"{Wire.Abstract}{Socket}"), new(Wire.TokenVariable, Token)];
        }
    }

    /// <summary>Says a line where the program's output is (a handler's failure); set by the session's tab.</summary>
    public Action<Words, bool>? Says { get; set; }

    /// <summary>Whether the hook connected: the program started with it and runs its handlers when told.</summary>
    public bool Connected => stream is not null;

    /// <summary>The hook for a plan's program and the plan that loads it, or null where it cannot be loaded: its program on
    /// a .NET older than the hook's (8) or built to call no startup hook, Passenger's build without the hook, or no socket of
    /// its own to be made.</summary>
    public static (UpdateHandlerHook Hook, Run.LaunchPlan Plan)? For(Run.LaunchPlan plan)
    {
        if (plan.RunsOn is not { } framework || !plan.TakesHooks() || Listen(framework, plan.Name, plan.Environment) is not ({ } hook, { } variables))
        {
            return null;
        }
        Dictionary<string, string> environment = new(plan.Environment);
        foreach ((string name, string value) in variables)
        {
            environment[name] = value;
        }
        return (hook, plan with { Environment = environment });
    }

    /// <summary>A recorded program's environment with the hook first among its startup hooks, given no socket, where nothing
    /// else gives it the hook: there it only makes the entry each thread starts through where a debugger can trace it, as
    /// recording moves where that entry falls. As given where the hook does not load in a program on <paramref name="framework"/>
    /// or the environment names it already.</summary>
    public static IReadOnlyDictionary<string, string> Placing(string? framework, IReadOnlyDictionary<string, string> environment)
    {
        if (framework is null || !Loads(framework)
            || environment.TryGetValue(RuntimeVariables.StartupHooks, out string? hooks) && hooks.Split(Path.PathSeparator).Contains(HookPath, StringComparer.Ordinal))
        {
            return environment;
        }
        return new Dictionary<string, string>(environment) { [RuntimeVariables.StartupHooks] = StartupHooks.First(environment, HookPath) };
    }

    /// <summary><see cref="Placing(string?, IReadOnlyDictionary{string, string})"/> for a plan's program started with
    /// <paramref name="environment"/>; as given for one built to call no startup hook, where <see cref="PlacingIn"/> does it.</summary>
    public static IReadOnlyDictionary<string, string> Placing(Run.LaunchPlan plan, IReadOnlyDictionary<string, string> environment) =>
        plan.TakesHooks() ? Placing(plan.RunsOn, environment) : environment;

    /// <summary><see cref="PlacingAt"/> the Main of a plan's program built to call no startup hook, so recorded it starts its
    /// threads as one that <see cref="Placing(string?, IReadOnlyDictionary{string, string})"/> does; null for any other.</summary>
    public static DapFirstCall? PlacingIn(Run.LaunchPlan plan) =>
        !plan.TakesHooks() && plan.Built is { } built && AssemblyFacts.EntryOf(built) is { } entry ? PlacingAt(Path.GetFileNameWithoutExtension(built), entry.Type, entry.Method) : null;

    /// <summary>What a debugger evaluates in a program that runs no startup hook, at the first call of <paramref name="type"/>'s
    /// <paramref name="method"/> in <paramref name="assembly"/>, before any code of the program's own: the hook loaded and its
    /// way of making the entry each thread starts through run there, as <see cref="Placing"/>'s hook runs it before Main, on
    /// the .NET it makes that entry on alone.</summary>
    public static DapFirstCall PlacingAt(string assembly, string type, string method) => new(assembly, type, method,
        $"System.Reflection.Assembly.LoadFrom({SymbolDisplay.FormatLiteral(HookPath, quote: true)}).GetType(\"{Wire.Placer}\").GetMethod(\"{Wire.Place}\").Invoke(null, null)",
        Wire.PlacedOn.ToArray());

    /// <summary><see cref="Placing"/> for the test host a test assembly runs in, on the .NET its runtimeconfig.json names.</summary>
    public static IReadOnlyDictionary<string, string> PlacingInTestHost(string assembly, IReadOnlyDictionary<string, string> environment) =>
        RuntimeConfig.Read(assembly) is { } config && config.Switch(RuntimeSwitches.StartupHooks) != false ? Placing(config.TargetFramework, environment) : environment;

    /// <summary>The hook for the test host a test assembly runs in, debugged with Hot Reload, and the variables its host is
    /// started with for both (its runtime's modifiable assemblies, the hook and its socket), over <paramref name="environment"/>;
    /// null where it cannot be loaded: the assembly on a .NET older than the hook's or built to call no startup hook, as its
    /// runtimeconfig.json says.</summary>
    public static (UpdateHandlerHook Hook, IReadOnlyDictionary<string, string> Variables)? ForTestHost(string assembly, IReadOnlyDictionary<string, string> environment)
    {
        if (RuntimeConfig.Read(assembly) is not { TargetFramework: { } framework } config || config.Switch(RuntimeSwitches.StartupHooks) == false || Listen(framework, Path.GetFileNameWithoutExtension(assembly), environment) is not ({ } hook, { } variables))
        {
            return null;
        }
        return (hook, new Dictionary<string, string>(variables) { [RuntimeVariables.ModifiableAssemblies] = RuntimeVariables.ModifiableAssembliesDebug });
    }

    /// <summary>The hook for an app on a device built for <paramref name="framework"/>, listening on a port of this machine of
    /// its own for the start to reach from the device (<see cref="Device"/>); null where it cannot be loaded there or no
    /// port can be had.</summary>
    public static UpdateHandlerHook? OnDevice(string framework, string name)
    {
        if (!Loads(framework))
        {
            return null;
        }
        Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            listener.Listen(4);
        }
        catch (SocketException error)
        {
            listener.Dispose();
            IdeErrors.Write($"Hot Reload could not listen for {name}'s update handlers on its device, so they are not called: {error.Message}");
            return null;
        }
        string socket = Run.Devices.DeviceSockets.Named("handlers");
        DeviceReach reach = new(socket, ((IPEndPoint)listener.LocalEndPoint!).Port, Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
        return new UpdateHandlerHook(null, listener, reach);
    }

    /// <summary>The hook for a plan's app on an iOS simulator, a program of this Mac that connects to its socket here as any
    /// other does, its variables given by its start (<see cref="Over"/>); null where it cannot be loaded.</summary>
    public static UpdateHandlerHook? OnSimulator(Run.LaunchPlan plan) =>
        plan.RunsOn is { } framework && Listen(framework, plan.Name, plan.Environment) is ({ } hook, _) ? hook : null;

    /// <summary>The hook for a plan's Mac Catalyst app, listening at <paramref name="socket"/> in the folder its start carries
    /// into, the one place its sandbox lets it connect to a socket, its variables given by its start (<see cref="Over"/>);
    /// null where it cannot be loaded or listened for.</summary>
    public static UpdateHandlerHook? At(Run.LaunchPlan plan, string socket) =>
        plan.RunsOn is { } framework && Listen(framework, plan.Name, plan.Environment, socket) is ({ } hook, _) ? hook : null;

    /// <summary>The variables that load the hook of this machine's socket in a program of <paramref name="environment"/>: its
    /// socket, and the hook, as <paramref name="hook"/> names its copy, first among the startup hooks the environment names.</summary>
    public IReadOnlyDictionary<string, string> Over(IReadOnlyDictionary<string, string> environment, string hook) => new Dictionary<string, string>
    {
        [Wire.SocketVariable] = SocketPath ?? string.Empty,
        [RuntimeVariables.StartupHooks] = StartupHooks.First(environment, hook),
    };

    /// <summary>Whether the hook loads in a program on <paramref name="framework"/>: one on .NET 8 or later, the hook carried.</summary>
    private static bool Loads(string framework) => FrameworkNames.Major(framework) is >= 8 && File.Exists(HookPath);

    /// <summary>A hook listening on a socket of its own (in Passenger's socket folder, else at <paramref name="at"/>) for a
    /// program on <paramref name="framework"/>, and the variables that load it there; null on a .NET older than the hook's
    /// (8), with the hook missing, or no socket to be made.</summary>
    private static (UpdateHandlerHook Hook, IReadOnlyDictionary<string, string> Variables)? Listen(string framework, string name, IReadOnlyDictionary<string, string> environment,
        string? at = null)
    {
        if (!Loads(framework))
        {
            return null;
        }
        string socket = at ?? string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{Interlocked.Increment(ref made)}.handlers");
        Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket = at ?? Path.Combine(SocketFolders.Own(StateStore.DefaultRoot), socket);
            // Only a dead Passenger that had this process's number, or a dead start of the app, leaves one by this name.
            File.Delete(socket);
            listener.Bind(new UnixDomainSocketEndPoint(socket));
            listener.Listen(1);
        }
        // ArgumentException: a path past what a Unix socket's address holds (104 bytes on macOS).
        catch (Exception error) when (error is SocketException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            listener.Dispose();
            IdeErrors.Write($"Hot Reload could not listen for {name}'s update handlers at {socket}, so they are not called: {error.Message}");
            return null;
        }
        Dictionary<string, string> variables = new()
        {
            [Wire.SocketVariable] = socket,
            [RuntimeVariables.StartupHooks] = StartupHooks.First(environment, HookPath),
        };
        return (new UpdateHandlerHook(socket, listener), variables);
    }

    /// <summary>Tells the hook the debugger applied an update, so the program runs its handlers as it next runs; nothing when
    /// the hook never connected (the program is on an older .NET than it said, or started without it).</summary>
    public void Updated(IReadOnlyDictionary<Guid, IReadOnlyList<int>> types)
    {
        UiThread.Check();
        if (stream is { } open)
        {
            IdeErrors.Observe(WriteAsync(open, types));
        }
    }

    private async Task WriteAsync(NetworkStream open, IReadOnlyDictionary<Guid, IReadOnlyList<int>> types)
    {
        await writing.WaitAsync(closing.Token);
        try
        {
            StringBuilder message = new();
            foreach ((Guid module, IReadOnlyList<int> tokens) in types)
            {
                foreach (int token in tokens)
                {
                    message.Append(Wire.TypeLine(module, token)).Append('\n');
                }
            }
            message.Append(Wire.Updated).Append('\n');
            await open.WriteAsync(Encoding.UTF8.GetBytes(message.ToString()), closing.Token);
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException or SocketException)
        {
            // The program ended as it was told: nothing is left to update.
        }
        finally
        {
            writing.Release();
        }
    }

    /// <summary>Takes the hook's one connection (on a device, the first to say its token), then says each handler's failure
    /// it answers until the program goes.</summary>
    private async Task ServeAsync()
    {
        NetworkStream network;
        try
        {
            while (true)
            {
                NetworkStream client = new(await listener.AcceptAsync(closing.Token), ownsSocket: true);
                if (Device is not { } device || await SaysAsync(client, device.Token))
                {
                    network = client;
                    break;
                }
                await client.DisposeAsync();
            }
        }
        catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            return;
        }
        finally
        {
            // The one program it was made for has come (or will not): nothing else may connect.
            listener.Dispose();
            Forget(SocketPath);
        }
        stream = network;
        try
        {
            using StreamReader reader = new(network, new UTF8Encoding(false));
            while (await reader.ReadLineAsync(closing.Token) is { } line)
            {
                if (line.StartsWith(Wire.Failed, StringComparison.Ordinal))
                {
                    Words said = DebuggingWords.UpdateHandlerFailed(line[Wire.Failed.Length..]);
                    UiThread.Post(() => Says?.Invoke(said, true));
                }
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException or SocketException)
        {
            // The program ended, or the session did.
        }
    }

    /// <summary>How long a connection to a device's hook has to say its token before the next is taken.</summary>
    private static readonly TimeSpan TokenLimit = TimeSpan.FromSeconds(10);

    /// <summary>Whether a connection's first line is <paramref name="token"/>; false for any other, one that ends first, or
    /// one that says nothing in time.</summary>
    private async Task<bool> SaysAsync(NetworkStream client, string token)
    {
        byte[] expected = Encoding.ASCII.GetBytes(token + "\n");
        byte[] said = new byte[expected.Length];
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        limit.CancelAfter(TokenLimit);
        try
        {
            await client.ReadExactlyAsync(said, limit.Token);
            return said.AsSpan().SequenceEqual(expected);
        }
        catch (Exception error) when (error is IOException or SocketException || error is OperationCanceledException && !closing.IsCancellationRequested)
        {
            return false;
        }
    }

    public void Dispose()
    {
        closing.Cancel();
        listener.Dispose();
        stream?.Dispose();
        Forget(SocketPath);
    }

    private static void Forget(string? socket)
    {
        if (socket is null)
        {
            return;
        }
        try
        {
            File.Delete(socket);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
