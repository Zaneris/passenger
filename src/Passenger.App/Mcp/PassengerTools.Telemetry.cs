using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using Passenger.App.Aspire;
using Passenger.App.Containers;
using Passenger.App.Debugging;
using Passenger.App.Godot;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.App.Mcp;

public sealed partial class PassengerTools
{
    [McpServerTool(Name = McpTools.RunTelemetry, Title = "Logs, traces and metrics", ReadOnly = true), Description(
        "A run's structured logs or traces (kind) from its dashboard: an Aspire AppHost's, or a container or project run's when its "
        + "configuration collects them; a resource's, Compose service's or project's (resource) or one trace's (traceId) alone. "
        + "kind metrics: a resource's .NET program's instruments read from its runtime a few seconds, each one's latest value and rate; "
        + "or a running Godot game's monitors (its own custom ones too) or a Unity Editor Play mode's counters (resource the game's name, the chosen game when none is given).")]
    public Task<TelemetryInfo> GetTelemetry(string kind = "logs", string? appHost = null,
        string? resource = null, string? traceId = null, int limit = 200,
        CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        if (kind is not ("logs" or "traces" or "metrics"))
        {
            throw new ArgumentException("kind must be logs, traces or metrics");
        }
        ProjectSession current = Session;
        if (kind == "metrics")
        {
            return await MetricsOfAsync(current, appHost, resource, limit, cancel);
        }
        (ITelemetryRun run, TelemetrySource? source, string? filter) = await TelemetryOfAsync(current, appHost, resource, cancel);
        if (source is null)
        {
            throw new InvalidOperationException(TelemetrySource.NoDashboard(run.Name).English);
        }
        IReadOnlyList<AspireStructuredLog> logs;
        IReadOnlyList<AspireTrace> traces;
        try
        {
            logs = kind == "logs" ? await AspireTelemetry.ReadLogsAsync(source.Endpoint, source.ApiKey, filter, traceId, limit, cancel) : [];
            traces = kind == "traces" ? await AspireTelemetry.ReadTracesAsync(source.Endpoint, source.ApiKey, filter, traceId, limit, cancel) : [];
        }
        catch (Exception unread) when (TelemetrySource.Said(unread) && !cancel.IsCancellationRequested)
        {
            // What the dashboard answered or failed to, said as the Telemetry view says it, never reported as Passenger's fault.
            throw new InvalidOperationException($"{run.Name}: {source.Unread(unread).English}", unread);
        }
        if (Session != current || current.IsEnded || run.IsStopped)
        {
            throw new InvalidOperationException("The workspace or its run changed");
        }
        // A program's words as any other's: a log's text may say what the folder's .env holds.
        Func<string, string> masking = ContainerSecrets.Masking(current.Folder);
        return await BackgroundWork.Run(() => kind == "logs" ? LogsWithin([.. logs.Select(log => ContainerSecrets.InRecord(log.Data, masking))]) : TracesWithin(traces, masking));
    });

    /// <summary>Logs held within <see cref="AgentAnswers.MostCharacters"/>, in the order they came, the newest of them (#4355).</summary>
    private static TelemetryInfo LogsWithin(IReadOnlyList<JsonElement> logs)
    {
        int kept = AgentAnswers.Fitting([.. logs.Reverse()], Size, AgentAnswers.MostCharacters - WordsRoom);
        return new TelemetryInfo([.. logs.Skip(logs.Count - kept)], [])
        {
            More = kept == logs.Count ? null : AgentAnswers.More(logs.Count - kept, "log", "the newest are listed; resource or traceId narrows them"),
        };
    }

    /// <summary>Traces held within <see cref="AgentAnswers.MostCharacters"/>: each one's summary first, as many as fit, then their
    /// spans, what room is left shared among the traces (<see cref="AgentAnswers.Shares"/>). One whose spans don't fit gives its
    /// root, those that failed, then the longest, in the order they began (#4355).</summary>
    private static TelemetryInfo TracesWithin(IReadOnlyList<AspireTrace> traces, Func<string, string> masking)
    {
        int room = AgentAnswers.MostCharacters - WordsRoom;
        TraceInfo[] summaries = [.. traces.Select(trace => new TraceInfo(trace.TraceId, ContainerSecrets.InRecord(trace.Data, masking), []) { LeftOut = SpansLeftOut(trace.Spans.Count, chosen: true) })];
        (IReadOnlyList<TraceInfo> kept, string? more) = AgentAnswers.Within(summaries, Size, room, "trace", "traceId lists one alone");
        (JsonElement Data, int Size)[][] spans = [.. traces.Take(kept.Count).Select(trace => trace.Spans.Select(span => ContainerSecrets.InRecord(span.Data, masking)).Select(data => (data, Size(data) + 1)).ToArray())];
        int[] shares = AgentAnswers.Shares([.. spans.Select(of => of.Sum(span => span.Size))], room - kept.Sum(trace => Size(trace) + 1));
        return new TelemetryInfo([], [.. kept.Select((trace, at) =>
        {
            bool[] listed = Chosen(traces[at], [.. spans[at].Select(span => span.Size)], shares[at]);
            int left = listed.Count(chosen => !chosen);
            return trace with { Spans = [.. spans[at].Where((_, i) => listed[i]).Select(span => span.Data)], LeftOut = SpansLeftOut(left + traces[at].LeftOut, chosen: left > 0) };
        })]) { More = more };
    }

    private static string? SpansLeftOut(int count, bool chosen) => count == 0 ? null
        : AgentAnswers.More(count, "span", chosen ? "the trace's root, those that failed and the longest are listed; traceId lists one trace alone" : "the trace's root and the first to begin are listed");

    /// <summary>Which of a trace's spans are listed in <paramref name="room"/> characters, given each one's.</summary>
    private static bool[] Chosen(AspireTrace trace, IReadOnlyList<int> sizes, int room)
    {
        bool[] listed = new bool[sizes.Count];
        foreach (int at in Enumerable.Range(0, sizes.Count).OrderBy(i => trace.Spans[i].ParentSpanId is null ? 0 : AspireJson.String(trace.Spans[i].Data, "status") == "Error" ? 1 : 2)
            .ThenByDescending(i => AspireJson.DurationMs(trace.Spans[i].Data) ?? 0))
        {
            if (sizes[at] <= room)
            {
                listed[at] = true;
                room -= sizes[at];
            }
        }
        return listed;
    }

    /// <summary>The run an agent's <c>telemetry</c> reads, with the resource it reads alone: a project run's that collects
    /// telemetry, named by its configuration or its records' name, or a Compose service of the container run that does, else an
    /// owned AppHost's resource or the AppHost <paramref name="appHost"/> names; with neither named, the one run there is that
    /// has telemetry.</summary>
    private async Task<(ITelemetryRun Run, TelemetrySource? Source, string? Filter)> TelemetryOfAsync(ProjectSession current, string? appHost, string? resource,
        CancellationToken cancel)
    {
        IReadOnlyList<ServiceRun> runs = current.ServiceRuns;
        Containers.ContainerRun? running = runs.OfType<Containers.ContainerRun>().FirstOrDefault();
        bool hosts = runs.OfType<AspireAppRun>().Any();
        Containers.ContainerRun? containers = running is { Plan.Telemetry: not null } ? running : null;
        IReadOnlyList<RunDashboard> projects = [.. current.Dashboards.Where(d => !d.IsStopped)];
        if (appHost is null && (resource is null ? projects.Count == 1 && running is null && !hosts ? projects[0] : null
            : projects.FirstOrDefault(d => d.Name == resource || d.Records == resource)) is { } project)
        {
            return (project, project.Telemetry, resource is null ? null : project.Records);
        }
        if (appHost is null && resource is null && projects.Count > 1 && running is null && !hosts)
        {
            throw new InvalidOperationException($"Name the run: resource, one of {Plural.Listed([.. projects.Select(d => d.Records)])}");
        }
        // A project run that collects nothing, the only run there is: what to turn on, not Aspire's refusal.
        if (appHost is null && resource is null && projects.Count == 0 && running is null && !hosts
            && current.Running.FirstOrDefault(p => p.Kind is RunningKind.Run or RunningKind.Debug or RunningKind.Profile) is { } program
            && current.Configurations.All.FirstOrDefault(c => c.Name == program.Name) is { Kind: RunKind.Project, Aspire: false, Telemetry: false } uncollecting)
        {
            throw new InvalidOperationException(Uncollected(uncollecting.Name));
        }
        // A container run that collects nothing, named or the only run there is: what to turn on, not Aspire's refusal.
        if (appHost is null && running is { Plan.Telemetry: null } uncollected
            && (resource is null && !hosts || resource is not null && OfRun(uncollected, resource) is not null))
        {
            throw new InvalidOperationException(Uncollected(uncollected.Name));
        }
        if (appHost is null && containers is not null
            && (resource is null && !hosts
                || resource is not null && !resource.Contains("::", StringComparison.Ordinal)
                    && (containers.Plan.Dotnet.Any(d => d.Service == resource) || containers.Plan.Backing.Contains(resource))))
        {
            return (containers, containers.Telemetry, resource);
        }
        string? qualified = resource is null ? null : appHost is not null && !resource.Contains("::", StringComparison.Ordinal)
            ? $"{Resolve(appHost)}::{resource}" : resource;
        AspireSelection? selected = qualified is null ? null : await window.ResolveOwnedAspireResourceAsync(qualified, null, cancel);
        string? path = appHost is null ? selected?.AppHostPath : Resolve(appHost);
        if (selected is not null && path is not null && !Passenger.Core.PathNames.Same(path, selected.AppHostPath))
        {
            throw new ArgumentException("appHost and resource name different AppHosts");
        }
        AspireAppRun[] apps = [.. current.ServiceRuns.OfType<AspireAppRun>().Where(app => path is null || Passenger.Core.PathNames.Same(path, app.Configuration.Project))];
        AspireAppRun app = apps.Length == 1 ? apps[0]
            : throw new InvalidOperationException(containers is not null && path is null
                ? $"Name the run: appHost, or resource (a service of {containers.Name} or an AppHost's); ide_workspace lists them"
                : apps.Length == 0 && path is null && containers is null && current.Running.Count == 0
                ? $"Nothing runs whose logs and traces a dashboard collects: {McpTools.RunStart} with telemetry true runs a project so, and an AppHost's runs always are"
                : "Name one owned AppHost by appHost or a unique resource; ide_workspace lists targets");
        if (Session != current || current.IsEnded)
        {
            throw new InvalidOperationException("The workspace or its run changed");
        }
        if (app.Telemetry is null)
        {
            throw new InvalidOperationException(TelemetrySource.NoDashboard(app.Name).English);
        }
        return (app, app.Telemetry, selected?.Resource.Name);
    }

    /// <summary>A running Godot game's monitors for an agent, as the Live Visual Tree charts them: the next it sends (once a
    /// second), else the last, the engine's and its own custom ones, at most <paramref name="limit"/>.</summary>
    private static async Task<TelemetryInfo> GameMetricsAsync(GodotGame game, int limit, CancellationToken cancel)
    {
        if (game.State != LiveAppState.Connected)
        {
            throw new InvalidOperationException(game.State == LiveAppState.Waiting ? $"{game.Name} has not connected to Passenger yet" : $"{game.Name} has ended: run or debug_start starts it again");
        }
        GodotMonitors? before = game.Monitors;
        await When(() => game.Monitors is not null && !ReferenceEquals(game.Monitors, before), Waits.Of(TimeSpan.FromSeconds(3)), cancel,
            On(h => game.MonitorsChanged += h, h => game.MonitorsChanged -= h));
        GodotMonitors monitors = game.Monitors ?? throw new InvalidOperationException($"{game.Name} sent no monitors in 3 s: it sends them once a second as it runs");
        return Readings(monitors.Readings(), limit, "monitor");
    }

    /// <summary>A game's readings as an agent's metrics, each its latest value, at most <paramref name="limit"/>.</summary>
    private static TelemetryInfo Readings(IReadOnlyList<MetricReading> readings, int limit, string each)
    {
        MetricInfo[] heard = [.. MetricsPane.Combined(readings).Select(v => new MetricInfo(v.Meter, v.Instrument, v.Unit, v.Said.English))];
        (IReadOnlyList<MetricInfo> kept, string? more) = AgentAnswers.Listed(heard, Math.Max(1, limit), each, "a larger limit gives them");
        return new TelemetryInfo([], []) { Metrics = kept, More = more };
    }

    /// <summary>A Unity Editor's Play mode's counters for an agent, as the Live Visual Tree charts them: read each second while
    /// it waits, the first read that holds a frame's, at most <paramref name="limit"/>.</summary>
    private static async Task<TelemetryInfo> PlayMetricsAsync(Unity.UnityPlayMode play, int limit, CancellationToken cancel)
    {
        if (play.State != LiveAppState.Connected)
        {
            throw new InvalidOperationException($"{play.Name} has stopped playing: ide_action {AppActions.UnityPlay} plays it again");
        }
        using IDisposable looking = play.LookAtMonitors();
        Unity.UnityMonitors? before = play.Monitors;
        await When(() => play.Monitors is { MainThread: not null } now && !ReferenceEquals(now, before), Waits.Of(TimeSpan.FromSeconds(5)), cancel,
            On(h => play.MonitorsChanged += h, h => play.MonitorsChanged -= h));
        Unity.UnityMonitors monitors = play.Monitors is { MainThread: not null } read ? read
            : throw new InvalidOperationException($"{play.Name}'s counters held no frame in 5 s: Unity's profiler counts the frames the editor draws, which one started with -nographics never does");
        return Readings(monitors.Readings(), limit, "counter");
    }

    /// <summary>A resource's .NET program's metrics for an agent, as the Aspire window's Stats tab reads them: its runtime's
    /// instruments heard for a few collections (its own meters, where its runtime reads only those named, in a second session),
    /// each one's latest value and rate, at most <paramref name="limit"/>, saying how many more there were. A program the debugger holds
    /// paused, whose runtime answers no session's start, is refused at once.</summary>
    private async Task<TelemetryInfo> MetricsOfAsync(ProjectSession current, string? appHost, string? resource, int limit, CancellationToken cancel)
    {
        if (appHost is null && (resource is null ? current.Game : current.Games.FirstOrDefault(g => g.Name.Equals(resource, StringComparison.OrdinalIgnoreCase))) is { } game)
        {
            return await GameMetricsAsync(game, limit, cancel);
        }
        if (appHost is null && current.UnityPlay is { } play && (resource is null ? current.Game is null : play.Name.Equals(resource, StringComparison.OrdinalIgnoreCase)))
        {
            return await PlayMetricsAsync(play, limit, cancel);
        }
        if (resource is null)
        {
            throw new ArgumentException("kind metrics reads one resource's program: give resource, as ide_workspace lists them");
        }
        string qualified = appHost is not null && !resource.Contains("::", StringComparison.Ordinal) ? $"{Resolve(appHost)}::{resource}" : resource;
        AspireSelection selected = await window.ResolveOwnedAspireResourceAsync(qualified, null, cancel)
            ?? throw new InvalidOperationException($"No owned AppHost has a resource {resource}; ide_workspace lists them");
        int program = AspireController.ProgramOf(selected.Resource) ?? current.Aspire.FindService(selected)?.ProcessId
            ?? throw new InvalidOperationException($"{selected.Resource.DisplayName} runs no .NET program on this machine to read metrics from");
        Dictionary<(string, string), MetricValue> latest = [];
        HashSet<string> published = new(StringComparer.Ordinal);
        string? waited = null;
        await HearAsync([.. LiveMetrics.Shipped, LiveMetrics.Every]);
        if (published.Count > 0)
        {
            await HearAsync([.. LiveMetrics.Shipped, .. published]);
        }
        if (Session != current || current.IsEnded)
        {
            throw new InvalidOperationException("The workspace or its run changed");
        }
        MetricInfo[] heard = [.. latest.Values.OrderBy(v => LiveMetrics.Shipped.Contains(v.Meter) ? 0 : 1).ThenBy(v => v.Meter, StringComparer.Ordinal)
            .ThenBy(v => v.Instrument, StringComparer.Ordinal).Select(v => new MetricInfo(v.Meter, v.Instrument, v.Unit, v.Said.English))];
        (IReadOnlyList<MetricInfo> kept, string? more) = AgentAnswers.Listed(heard, Math.Max(1, limit), "instrument", "a larger limit gives them");
        return new TelemetryInfo([], []) { Metrics = kept, More = more, Waited = waited };

        // Its readings of three collections at most, or of a few seconds; an idle histogram keeps the value it last had.
        async Task HearAsync(IReadOnlyCollection<string> meters)
        {
            object gate = new();
            int collections = 0;
            TaskCompletionSource enough = new(TaskCreationOptions.RunContinuationsAsynchronously);
            MetricsHeard listened = new(readings =>
            {
                lock (gate)
                {
                    foreach (MetricValue value in MetricsPane.Combined(readings))
                    {
                        if (!value.Idle || !latest.ContainsKey((value.Meter, value.Instrument)))
                        {
                            latest[(value.Meter, value.Instrument)] = value;
                        }
                    }
                    if (++collections >= 3)
                    {
                        enough.TrySetResult();
                    }
                }
            }, meter =>
            {
                lock (gate)
                {
                    published.Add(meter);
                }
            }, why => enough.TrySetException(new InvalidOperationException($"{selected.Resource.DisplayName}: {why}")));
            if (current.Debug.Debugging(program) is { State: DebugState.Paused })
            {
                throw new RefusedException(Refusals.PausedInDebugger(selected.Resource.DisplayName, "metrics"));
            }
            LiveMetrics live;
            try
            {
                live = await LiveMetrics.AttachAsync(program, meters, listened, wait =>
                {
                    AgentCall.Say(wait.Saying(selected.Resource.DisplayName, ProfilerWords.ReadingMetrics).English);
                    string said = wait.Said(selected.Resource.DisplayName, ProfilerWords.ReadingMetrics).English;
                    waited = waited is null ? said : $"{waited}; {said}";
                }, cancel);
                AgentCall.Say(null);
            }
            catch (ProfilingException failed)
            {
                throw new InvalidOperationException($"{selected.Resource.DisplayName}: {failed.Message}", failed);
            }
            await using (live)
            {
                await Task.WhenAny(enough.Task, Task.Delay(TimeSpan.FromSeconds(6), cancel), live.Ended);
                if (enough.Task.IsFaulted)
                {
                    await enough.Task;
                }
            }
        }
    }

    /// <summary>What a run that collects no logs or traces says to an agent: what to turn on.</summary>
    private static string Uncollected(string name) =>
        $"{name} collects no logs or traces: run it again with run_start's telemetry true (Edit Configurations' {RunConfigurationsDialog.TelemetryWords.English})";
}

public sealed record TraceInfo(string TraceId, JsonElement Summary, IReadOnlyList<JsonElement> Spans)
{
    /// <summary>What a trace larger than is kept of one, or than the answer holds, goes without; null for a whole one.</summary>
    public string? LeftOut { get; init; }
}
public sealed record TelemetryInfo(IReadOnlyList<JsonElement> Logs, IReadOnlyList<TraceInfo> Traces)
{
    /// <summary>kind metrics': each instrument's latest value as the Stats tab says it.</summary>
    public IReadOnlyList<MetricInfo>? Metrics { get; init; }

    /// <summary>What it left out of a long answer, and how to read it.</summary>
    public string? More { get; init; }

    /// <summary>kind metrics': what it waited for before reading the program (its start, its runtime asked again), and why, where it did.</summary>
    public string? Waited { get; init; }
}

/// <summary>An instrument of a program's, its meter, unit and latest value with its rate ("12/s, median 0.14 ms, 95% under 0.22 ms").</summary>
public sealed record MetricInfo(string Meter, string Instrument, string Unit, string Value);
