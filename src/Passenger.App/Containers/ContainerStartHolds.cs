using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>A container run's services held at their start by Passenger's startup hook (<see cref="KeptHold"/>), which lets
/// them go by itself once the run is stopped, let go of by Detach, or its Passenger gone: its engine may start a container again
/// at any time, with the environment it was made with (#4348). The hook and a file per service, written anew while
/// the run is under way, lie in a folder of the run's the containers mount. A service the hook can't serve is held by .NET's
/// own hold, which waits for good: one of whose build it isn't known that it calls startup hooks, one run as its
/// image has it, and those of an engine whose containers may not see this machine's folders.</summary>
public sealed class ContainerStartHolds(string folder, ContainerMode mode, EngineState engine)
{
    /// <summary>Where the folder is in the containers.</summary>
    private const string Mounted = "/passenger/hold";

    private readonly Lock gate = new();

    /// <summary>The services held so as the override was last written.</summary>
    private readonly HashSet<string> services = new(StringComparer.Ordinal);

    private bool keeping;
    private long beats;

    /// <summary>Whether the hook holds a service, as the override was last written.</summary>
    public bool Holds(string service)
    {
        lock (gate)
        {
            return services.Contains(service);
        }
    }

    /// <summary>Has the hook hold a service as it starts, its variables and its folder's mount put in the override; false where
    /// .NET's own hold is to do it. The startup hooks its image or its files name (<paramref name="started"/>) run after it.</summary>
    public bool Hold(DotnetService service, Func<string, string?> started, JsonObject environment, JsonArray volumes)
    {
        if (!Serves(service))
        {
            LetGo(service.Service);
            return false;
        }
        Directory.CreateDirectory(folder);
        string hook = Path.GetFileName(UpdateHandlerHook.HookPath);
        AtomicFile.Write(Path.Combine(folder, hook), File.ReadAllBytes(UpdateHandlerHook.HookPath));
        lock (gate)
        {
            services.Add(service.Service);
            WriteBeat(service.Service);
        }
        volumes.Add(new JsonObject { ["type"] = "bind", ["source"] = folder, ["target"] = Mounted, ["read_only"] = true });
        string first = $"{Mounted}/{hook}";
        environment[RuntimeVariables.StartupHooks] = started(RuntimeVariables.StartupHooks) is { Length: > 0 } others ? $"{first}:{others}" : first;
        environment[KeptHold.Variable] = $"{Mounted}/{service.Service}";
        return true;
    }

    /// <summary>Whether the hook can hold a service: its build here says it calls startup hooks, on a .NET the hook loads in,
    /// and its engine is Docker's on this machine, whose containers see this folder.</summary>
    private bool Serves(DotnetService service) => mode == ContainerMode.Fast && !engine.IsPodman && !engine.IsWslc && ContainerPort.IsHere(engine.Endpoint)
        && RuntimeConfig.Read(Path.Combine(service.Output, $"{service.Assembly}.dll")) is { TargetFramework: { } framework } config
        && config.Switch(RuntimeSwitches.StartupHooks) != false && UpdateHandlerHook.Loads(framework);

    /// <summary>Says Passenger is coming, over and over until <paramref name="ending"/>, which takes the word back.</summary>
    public void Keep(CancellationToken ending)
    {
        lock (gate)
        {
            if (keeping || services.Count == 0)
            {
                return;
            }
            keeping = true;
        }
        // Not held: it goes on as long as the run does, which nothing drawn waits for.
        IdeErrors.Observe(BackgroundWork.Unheld(() => KeepAsync(ending)));
    }

    private async Task KeepAsync(CancellationToken ending)
    {
        try
        {
            while (true)
            {
                lock (gate)
                {
                    foreach (string service in services)
                    {
                        WriteBeat(service);
                    }
                }
                await Task.Delay(KeptHold.Beat, ending).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested)
        {
            // The run is over, or the person's.
        }
        finally
        {
            lock (gate)
            {
                keeping = false;
                foreach (string service in services)
                {
                    TakeBack(service);
                }
                services.Clear();
            }
        }
    }

    /// <summary>Takes the word back for one service: it goes on as it is, and starts unheld where its engine starts it again.</summary>
    public void LetGo(string service)
    {
        lock (gate)
        {
            if (services.Remove(service))
            {
                TakeBack(service);
            }
        }
    }

    private void WriteBeat(string service)
    {
        try
        {
            AtomicFile.Write(Path.Combine(folder, service), Encoding.ASCII.GetBytes((++beats).ToString(CultureInfo.InvariantCulture)));
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            IdeLog.Write(IdeLog.Ide, $"Containers: {service}'s hold could not be kept: {unwritten.Message}");
        }
    }

    private void TakeBack(string service)
    {
        try
        {
            File.Delete(Path.Combine(folder, service));
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            // Left as it was, the file goes stale, which lets the program go too.
            IdeLog.Write(IdeLog.Ide, $"Containers: {service}'s hold could not be taken back: {kept.Message}");
        }
    }
}
