using System.Diagnostics;
using Passenger.Core;

namespace Passenger.App.Run.Devices;

/// <summary>An iOS simulator start's simulator found, and where its build makes the app, before the build
/// (<see cref="DeviceLaunches.AheadAsync"/>), with its boot begun where it was shut down, so the simulator starts while the
/// build runs and the install waits for both. The boot is the start's until the start reaches its install
/// (<see cref="BootedAsync"/>), the folder's from then on; a start that ends first, stopped or its build failed, shuts down
/// the simulator it booted as this is disposed.</summary>
public sealed class SimulatorAhead : IAsyncDisposable
{
    private readonly Task<Words?>? boot;
    private readonly CancellationTokenSource? stopping;
    private readonly Func<string, string, Task>? shutDown;
    private bool handedOver;

    internal SimulatorAhead(DeviceTarget target, AppleTools tools, IReadOnlyList<DeviceTarget> targets, AppleBundle bundle)
    {
        Target = target;
        Tools = tools;
        Targets = targets;
        Bundle = bundle;
    }

    /// <summary>The boot <paramref name="booting"/> begins under <paramref name="cancel"/>, held as this start's until it
    /// reaches its install; <paramref name="shutDown"/> shuts down what it booted where the start ends first.</summary>
    internal SimulatorAhead(DeviceTarget target, AppleTools tools, IReadOnlyList<DeviceTarget> targets, AppleBundle bundle,
        Func<CancellationToken, Task<Words?>> booting, Func<string, string, Task>? shutDown, CancellationToken cancel) : this(target, tools, targets, bundle)
    {
        stopping = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        this.shutDown = shutDown;
        boot = LoggedAsync(booting, stopping.Token);
    }

    /// <summary>The simulator as its platform's tools listed it, running, as it is once booted.</summary>
    public DeviceTarget Target { get; }

    public AppleTools Tools { get; }

    /// <summary>The targets listed, the simulator among them running, as it is once booted.</summary>
    public IReadOnlyList<DeviceTarget> Targets { get; }

    /// <summary>Where the build makes the app, as MSBuild named it before the build.</summary>
    public AppleBundle Bundle { get; }

    /// <summary>Whether this start boots the simulator.</summary>
    public bool Boots => boot is not null;

    /// <summary>Null once the simulator has started, at once where it was running, else why not, said where the build ended
    /// first; from then on the simulator is the folder's, shut down at its end. A stop of the start ends the wait.</summary>
    internal async Task<Words?> BootedAsync(Action<Words> say)
    {
        if (boot is null)
        {
            handedOver = true;
            return null;
        }
        if (!boot.IsCompleted)
        {
            say(DeviceWords.StartingSimulator(Target.Name));
            IdeLog.Write(IdeLog.Ide, $"The start waits for the simulator {Target.Id} to finish starting, its build done");
        }
        Words? unbooted = await boot;
        handedOver = unbooted is null;
        return unbooted;
    }

    /// <summary>The boot ended and the simulator shut down again where the start ended before its install; nothing once
    /// handed over.</summary>
    public async ValueTask DisposeAsync()
    {
        if (boot is not null && !handedOver)
        {
            await stopping!.CancelAsync();
            await boot.Ended();
            if (shutDown is not null)
            {
                await shutDown(Tools.Simctl, Target.Id);
            }
        }
        stopping?.Dispose();
    }

    private async Task<Words?> LoggedAsync(Func<CancellationToken, Task<Words?>> booting, CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        IdeLog.Write(IdeLog.Ide, $"The simulator {Target.Id} boots beside the start's build");
        Words? unbooted = await booting(cancel);
        IdeLog.Write(IdeLog.Ide, unbooted is null ? $"The simulator {Target.Id} has started, {Durations.Said(Stopwatch.GetElapsedTime(began))} after its boot began"
            : $"The simulator {Target.Id} did not start: {unbooted.English}");
        return unbooted;
    }
}
