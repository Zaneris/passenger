using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>One run of a container's health check: when it began, its exit code and what it printed.</summary>
public sealed record HealthProbe(DateTimeOffset? Started, int ExitCode, string Output);

/// <summary>A mount: its kind (bind, volume, tmpfs), what is mounted (a folder, a volume's name), where, and whether read-only.</summary>
public sealed record ContainerMount(string Type, string Source, string Destination, bool ReadOnly);

/// <summary>A network a container is on, with its address there and the names it answers to.</summary>
public sealed record ContainerNetwork(string Name, string? Address, IReadOnlyList<string> Aliases);

/// <summary>A Compose service a container's service waits for (its <c>depends_on</c>), the condition it waits on, and
/// whether a restart of that service restarts it.</summary>
public sealed record ServiceDependency(string Service, string Condition, bool Restart);

/// <summary>What <c>docker inspect</c> says of a container, as its Details tab shows it: its image and state, when it
/// started, its restarts and last exit, its health check with the outputs of its last runs (so "unhealthy" says why), its
/// environment with each secret's value masked (<see cref="ContainerSecrets"/>), its mounts, networks and ports, and the
/// services its own waits for (Compose's <c>com.docker.compose.depends_on</c> label).</summary>
public sealed record ContainerDetails
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string Image { get; init; } = string.Empty;

    /// <summary>As the engine names it (<see cref="ContainerStates"/>).</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>When its run now going began; null while it runs none (created, exited, dead).</summary>
    public DateTimeOffset? Started { get; init; }

    /// <summary>healthy, unhealthy or starting; null for a container with no health check.</summary>
    public string? Health { get; init; }

    /// <summary>How many of its health check's runs in a row have failed.</summary>
    public int FailingStreak { get; init; }

    /// <summary>The health check's command; null for none.</summary>
    public string? HealthCheck { get; init; }

    /// <summary>The health check's last runs, the latest first.</summary>
    public IReadOnlyList<HealthProbe> Probes { get; init; } = [];

    public int RestartCount { get; init; }

    /// <summary>When the engine restarts it (no, always, on-failure, unless-stopped); null for never.</summary>
    public string? RestartPolicy { get; init; }

    /// <summary>The exit code of its last run, and when it ended; null while it has never ended or runs again.</summary>
    public (int Code, DateTimeOffset At)? LastExit { get; init; }

    /// <summary>Why the engine could not run it, or that the kernel ended it for memory.</summary>
    public Words? Error { get; init; }

    /// <summary>Its environment, each secret's value masked, by name.</summary>
    public IReadOnlyList<(string Name, string Value)> Environment { get; init; } = [];

    public IReadOnlyList<ContainerMount> Mounts { get; init; } = [];

    public IReadOnlyList<ContainerNetwork> Networks { get; init; } = [];

    /// <summary>Its published ports, each on the host's port.</summary>
    public IReadOnlyList<ContainerPort> Ports { get; init; } = [];

    /// <summary>The ports it exposes that are not published, as "8080/tcp".</summary>
    public IReadOnlyList<string> Unpublished { get; init; } = [];

    public IReadOnlyList<ServiceDependency> DependsOn { get; init; } = [];

    internal static ContainerDetails Read(JsonElement said)
    {
        JsonElement? state = JsonMembers.Object(said, "State");
        JsonElement? config = JsonMembers.Object(said, "Config");
        JsonElement? health = JsonMembers.Object(state, "Health");
        JsonElement? settings = JsonMembers.Object(said, "NetworkSettings");
        List<ContainerPort> ports = [];
        List<string> unpublished = [];
        // WSL Containers' wslc gives a container's ports beside its network settings, Docker and Podman inside them.
        JsonElement? published = JsonMembers.Object(settings, "Ports") is not null ? settings : said;
        foreach (JsonProperty port in JsonMembers.Properties(published, "Ports").OrderBy(p => int.TryParse(p.Name.Split('/')[0], CultureInfo.InvariantCulture, out int n) ? n : 0))
        {
            string[] inside = port.Name.Split('/');
            string protocol = inside.Length > 1 ? inside[1] : "tcp";
            List<ContainerPort> bound = port.Value.ValueKind != JsonValueKind.Array ? []
                : [.. port.Value.EnumerateArray().Select(b => JsonMembers.Scalar(b, "HostPort")).OfType<string>().Where(h => h.Length > 0).Distinct(StringComparer.Ordinal)
                    .Select(host => new ContainerPort(host, inside[0], protocol))];
            if (bound.Count == 0)
            {
                unpublished.Add(port.Name);
            }
            ports.AddRange(bound);
        }
        Words? errors = JsonMembers.Scalar(state, "Error") is { Length: > 0 } error ? Words.Verbatim(error) : null;
        if (JsonMembers.Scalar(state, "OOMKilled") == "true")
        {
            errors = errors is null ? ContainerWords.EndedForMemory : Clauses.Then(errors, ContainerWords.EndedForMemoryAfter);
        }
        string status = JsonMembers.Scalar(state, "Status") ?? string.Empty;
        string[] test = [.. JsonMembers.Texts(JsonMembers.Object(config, "Healthcheck"), "Test")];
        string? policy = JsonMembers.Scalar(JsonMembers.Object(JsonMembers.Object(said, "HostConfig"), "RestartPolicy"), "Name");
        string id = JsonMembers.Scalar(said, "Id") ?? string.Empty;
        return new ContainerDetails
        {
            Id = id,
            Name = (JsonMembers.Scalar(said, "Name") ?? string.Empty).TrimStart('/'),
            Image = JsonMembers.Scalar(config, "Image") ?? string.Empty,
            State = status,
            Started = status is ContainerStates.Running or ContainerStates.Paused or ContainerStates.Restarting ? Time(JsonMembers.Scalar(state, "StartedAt")) : null,
            Health = JsonMembers.Scalar(health, "Status") is { Length: > 0 } now && now != "none" ? now : null,
            FailingStreak = int.TryParse(JsonMembers.Scalar(health, "FailingStreak"), CultureInfo.InvariantCulture, out int streak) ? streak : 0,
            // ["CMD", words…] runs the words, ["CMD-SHELL", line] the line in the image's shell, ["NONE"] none.
            HealthCheck = test is ["CMD-SHELL", var line] ? line : test is ["CMD", .. var words] ? string.Join(' ', words) : null,
            Probes = [.. JsonMembers.Items(health, "Log").Reverse().Select(p => new HealthProbe(Time(JsonMembers.Scalar(p, "Start")),
                int.TryParse(JsonMembers.Scalar(p, "ExitCode"), CultureInfo.InvariantCulture, out int code) ? code : 0,
                (JsonMembers.Scalar(p, "Output") ?? string.Empty).Trim()))],
            RestartCount = int.TryParse(JsonMembers.Scalar(said, "RestartCount"), CultureInfo.InvariantCulture, out int restarts) ? restarts : 0,
            RestartPolicy = policy is { Length: > 0 } and not "no" ? policy : null,
            LastExit = status is not (ContainerStates.Running or ContainerStates.Paused) && Time(JsonMembers.Scalar(state, "FinishedAt")) is { } finished
                && int.TryParse(JsonMembers.Scalar(state, "ExitCode"), CultureInfo.InvariantCulture, out int exit) ? (exit, finished) : null,
            Error = errors,
            Environment = [.. JsonMembers.Texts(config, "Env")
                .Select(e => e.Split('=', 2))
                .Select(e => (e[0], ContainerSecrets.Shown(e[0], e.Length > 1 ? e[1] : string.Empty)))
                .OrderBy(e => e.Item1, StringComparer.OrdinalIgnoreCase)],
            Mounts = [.. JsonMembers.Items(said, "Mounts").Select(m => new ContainerMount(JsonMembers.Scalar(m, "Type") ?? string.Empty,
                (JsonMembers.Scalar(m, "Type") == "volume" ? JsonMembers.Scalar(m, "Name") : null) ?? JsonMembers.Scalar(m, "Source") ?? string.Empty,
                JsonMembers.Scalar(m, "Destination") ?? string.Empty, JsonMembers.Scalar(m, "RW") == "false"))],
            Networks = [.. JsonMembers.Properties(settings, "Networks").Select(n => new ContainerNetwork(n.Name,
                JsonMembers.Scalar(n.Value, "IPAddress") is { Length: > 0 } address ? address : null,
                // The engine also answers to the start of its id, which says nothing the row does not.
                [.. JsonMembers.Texts(n.Value, "Aliases").Concat(JsonMembers.Texts(n.Value, "DNSNames")).Distinct(StringComparer.Ordinal)
                    .Where(a => id.Length == 0 || !id.StartsWith(a, StringComparison.Ordinal))]))],
            Ports = ports,
            Unpublished = unpublished,
            DependsOn = JsonMembers.Scalar(JsonMembers.Object(config, "Labels"), "com.docker.compose.depends_on") is { Length: > 0 } waits
                ? [.. waits.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(w => w.Split(':'))
                    .Select(w => new ServiceDependency(w[0], w.Length > 1 ? w[1] : "service_started", w.Length > 2 && w[2] == "true"))]
                : [],
        };
    }

    /// <summary>A time as the engine writes it (RFC 3339 to the nanosecond); null for none, or its zero time.</summary>
    private static DateTimeOffset? Time(string? said)
    {
        if (said is null)
        {
            return null;
        }
        // .NET reads seven digits of a second's fraction, the engine writes nine.
        int dot = said.IndexOf('.', StringComparison.Ordinal);
        int end = dot < 0 ? -1 : said.IndexOfAny(['Z', '+', '-'], dot);
        string read = dot >= 0 && end > dot + 8 ? said[..(dot + 8)] + said[end..] : said;
        return DateTimeOffset.TryParse(read, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset at) && at.Year > 1 ? at : null;
    }
}

/// <summary>A container's Details tab: what <c>docker inspect</c> says of it, read as it is chosen and again each time the
/// window reads the engine (its events say what changed): the container, its health check's last outputs, its ports
/// (links to the browser), the services it waits for, its environment (secrets masked), mounts and networks. A service's
/// row shows its container's (its running one, of several).</summary>
public sealed class ContainerDetailsPane : DetailsTables
{
    private readonly Func<ContainerEngine> engine;
    private readonly Action<Uri> browse;
    private readonly Func<string?> endpoint;
    private ContainerInfo? container;
    private int reads;

    public ContainerDetailsPane(Func<ContainerEngine> engine, Action<Uri> browse, Func<string?> endpoint)
    {
        this.engine = engine;
        this.browse = browse;
        this.endpoint = endpoint;
    }

    /// <summary>What was read of the container shown; null while none is, or before its read lands.</summary>
    public ContainerDetails? Details { get; private set; }

    /// <summary>Reads a row's container (a service's, its running one first), or shows nothing; the same snapshot's container
    /// again keeps what was read, a later snapshot's is read again.</summary>
    public void Show(ContainerRow? row)
    {
        UiThread.Check();
        ContainerInfo? next = row is null ? null : row.Container ?? row.Containers.FirstOrDefault(c => c.IsRunning) ?? row.Containers.FirstOrDefault();
        if (ReferenceEquals(next, container))
        {
            return;
        }
        container = next;
        reads++;
        if (next is null)
        {
            Details = null;
            Say(null);
            return;
        }
        if (Details?.Id != next.Id)
        {
            Details = null;
            Say(ContainerWords.ReadingDetails(next.Name));
        }
        IdeErrors.Observe(ReadAsync(next, reads));
    }

    private async Task ReadAsync(ContainerInfo shown, int read)
    {
        ContainerEngine asked = engine();
        (ContainerDetails? details, Words? problem) = await BackgroundWork.Run(async () =>
        {
            try
            {
                JsonElement inspected = await asked.JsonAsync(["inspect", "--type", "container", shown.Id]);
                JsonElement one = inspected.ValueKind == JsonValueKind.Array ? inspected.EnumerateArray().FirstOrDefault() : inspected;
                return one.ValueKind == JsonValueKind.Object ? (ContainerDetails.Read(one), (Words?)null) : (null, ContainerWords.EngineSaysNothing(shown.Name));
            }
            catch (Exception failed) when (failed is ContainerCommandException or TimeoutException or JsonException or FileNotFoundException
                or System.ComponentModel.Win32Exception)
            {
                return ((ContainerDetails?)null, RefusedException.Of(failed));
            }
        });
        if (read != reads)
        {
            return;
        }
        Details = details;
        if (details is null)
        {
            Say(problem);
        }
        else
        {
            // Read again as the engine's events come: tables that show what they showed stay, a press on a port's link kept.
            Show(() => Fill(details));
        }
    }

    private void Fill(ContainerDetails details)
    {
        List<(Words, Control)> about =
        [
            (ContainerWords.DetailsImage, Words(details.Image)),
            (ToolWindowWords.DetailsState, State(ContainerStates.Said(details.State), details.Health)),
        ];
        if (details.Started is { } started)
        {
            about.Add((ContainerWords.DetailsStarted, Words(When(started))));
        }
        about.Add((ContainerWords.DetailsRestarts, Words(details.RestartPolicy is { } policy ? ContainerWords.RestartsWith(details.RestartCount, Policy(policy)) : Numbers.Words(details.RestartCount))));
        if (details.LastExit is { } exit)
        {
            about.Add((ContainerWords.DetailsLastExit, Words(ContainerWords.LastExit(exit.Code.ToString(CultureInfo.InvariantCulture), When(exit.At)))));
        }
        if (details.Error is { } error)
        {
            about.Add((ContainerWords.DetailsError, Words(error, brush: TokenKeys.Error)));
        }
        Section(ContainerWords.DetailsContainer, about);
        if (details.HealthCheck is not null || details.Health is not null)
        {
            List<(Words, Control)> health = [];
            if (details.HealthCheck is { } check)
            {
                health.Add((ContainerWords.DetailsCheck, Words(check, code: true)));
            }
            if (details.Health is { } now)
            {
                health.Add((ContainerWords.DetailsStatus, Words(now == "unhealthy" && details.FailingStreak > 0 ? ContainerWords.UnhealthyStreak(details.FailingStreak) : now,
                    brush: now == "unhealthy" ? TokenKeys.Error : null)));
            }
            foreach (HealthProbe probe in details.Probes)
            {
                string code = probe.ExitCode.ToString(CultureInfo.InvariantCulture);
                health.Add((probe.Started is { } at ? ContainerWords.ProbeAt(When(at), code) : ContainerWords.ProbeUntimed(code),
                    Words(probe.Output.Length > 0 ? probe.Output : ContainerWords.PrintedNothing, code: probe.Output.Length > 0)));
            }
            Section(ToolWindowWords.DetailsHealth, health);
        }
        if (details.Ports.Count > 0 || details.Unpublished.Count > 0)
        {
            Section(ContainerWords.DetailsPorts, [.. details.Ports.Select(p => (Core.Words.Verbatim($"{p.Inside}/{p.Protocol}"), Port(p, details.State == ContainerStates.Running))),
                .. details.Unpublished.Select(p => (Core.Words.Verbatim(p), (Control)Words(ContainerWords.NotPublished, brush: TokenKeys.TextMuted)))]);
        }
        if (details.DependsOn.Count > 0)
        {
            Section(ContainerWords.DetailsDependsOn, [.. details.DependsOn.Select(d => (Core.Words.Verbatim(d.Service),
                (Control)Words(d.Restart ? ContainerWords.RestartedWithIt(Condition(d.Condition)) : Condition(d.Condition))))]);
        }
        if (details.Environment.Count > 0)
        {
            Section(ToolWindowWords.DetailsEnvironment, [.. details.Environment.Select(e => (Core.Words.Verbatim(e.Name), (Control)Words(e.Value, code: true)))]);
        }
        if (details.Mounts.Count > 0)
        {
            Section(ContainerWords.DetailsMounts, [.. details.Mounts.Select(m => (Core.Words.Verbatim(m.Destination), (Control)Words(Mount($"{m.Type} {m.Source}", m.ReadOnly))))]);
        }
        if (details.Networks.Count > 0)
        {
            Section(ContainerWords.DetailsNetworks, [.. details.Networks.Select(n => (Core.Words.Verbatim(n.Name), (Control)Words(string.Join("  ·  ",
                ((string?[])[n.Address, n.Aliases.Count > 0 ? string.Join(", ", n.Aliases) : null]).OfType<string>()))))]);
        }
    }

    /// <summary>A published port: a link to it on the engine's machine while the container runs, else its port in words.</summary>
    private Control Port(ContainerPort port, bool running) => running && port.LinkOn(endpoint()) is { } link
        ? Link($"{link.Host}:{port.HostPort}", link.ToString(), () => browse(link), "detailsPort")
        : Words(ContainerWords.HostPort(port.HostPort));

    /// <summary>A health check's state as a tag in its colour.</summary>
    internal static Border HealthTag(string health) =>
        Tags.Of(health, health == "healthy" ? TokenKeys.Test_Passed : health == "unhealthy" ? TokenKeys.Error : TokenKeys.Warning);

    private static Words Condition(string condition) => condition switch
    {
        "service_healthy" => ContainerWords.OnceHealthy,
        "service_completed_successfully" => ContainerWords.OnceSucceeded,
        _ => ContainerWords.OnceStarted,
    };

    private static Words Policy(string policy) => policy switch
    {
        "always" => ContainerWords.PolicyAlways,
        "unless-stopped" => ContainerWords.PolicyUnlessStopped,
        "on-failure" => ContainerWords.PolicyOnFailure,
        _ => policy,
    };

    /// <summary>A mount's kind and source as the Details tabs say them, read-only where it is.</summary>
    internal static Words Mount(string mount, bool readOnly) => readOnly ? ContainerWords.MountReadOnly(mount) : mount;

    /// <summary>A time a container's details show: its time of day to the second today, else its date too.</summary>
    internal static Words When(DateTimeOffset at) => Moments.Words(at, MomentParts.Lately);
}
