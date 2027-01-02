using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>How the engine stands, as the status bar and the Containers window say it.</summary>
public enum EngineStatus
{
    /// <summary>A Linux engine answers, with Compose v2 beside its CLI.</summary>
    Ready,

    /// <summary>No <c>docker</c> on the PATH nor in Docker Desktop's, OrbStack's or Rancher Desktop's folders.</summary>
    NoCli,

    /// <summary>The CLI is there but its context's engine does not answer.</summary>
    NotRunning,

    /// <summary>Docker Desktop on Windows runs Windows containers, whose images a .NET service's Linux ones are not.</summary>
    WindowsContainers,

    /// <summary>The engine answers, but the CLI has no <c>docker compose</c> (Compose v2).</summary>
    NoCompose,
}

/// <summary>The engine as its CLI last answered: its status and what to do about it, the server's version and system, the
/// context and its endpoint (<c>DOCKER_HOST</c> for a program that asks the engine itself), and Compose's and Buildx's
/// versions.</summary>
public sealed record EngineState(EngineStatus Status, string? Cli, Words? Problem, string? ServerVersion, string? ServerOs, string? Context,
    string? Endpoint, string? ComposeVersion, string? BuildxVersion)
{
    public bool IsReady => Status == EngineStatus.Ready;

    /// <summary>Whether the engine is Podman: Docker's CLI on Podman's socket (its server names Podman Engine), or a
    /// <c>docker</c> that is Podman's own command (<see cref="PodmanCli"/>).</summary>
    public bool IsPodman { get; init; }

    /// <summary>Whether the <c>docker</c> command is Podman's own (podman-docker, or a link to podman), whose commands take
    /// Podman's flags and answer in Podman's JSON.</summary>
    public bool PodmanCli { get; init; }

    /// <summary>Whether the engine runs rootless, Docker or Podman: a container's root is the person on the host, its other
    /// users the person's subordinate ids, which can read none of what the person keeps for themselves.</summary>
    public bool Rootless { get; init; }

    /// <summary>The engine's processor, docker's name for it (amd64, arm64).</summary>
    public string? ServerArch { get; init; }

    /// <summary>How it runs an image built for x86-64 alone (<see cref="EngineEmulation"/>).</summary>
    public Amd64Runs Amd64 { get; init; }

    /// <summary>Whether it is Docker Desktop's own engine on this machine, whose settings are the person's here.</summary>
    public bool DockerDesktop { get; init; }

    /// <summary>Whether the engine is WSL Containers, reached through its own <c>wslc</c> (<see cref="ContainerEngine.IsWslc"/>).</summary>
    public bool IsWslc { get; init; }

    /// <summary>The engine's name as messages give it.</summary>
    public string EngineName => IsWslc ? ContainerEngine.WslContainers : IsPodman ? "Podman" : "Docker";

    /// <summary>The SDK's name for loading an image through this CLI (<see cref="MSBuildNames.LocalRegistry"/>): Podman's own
    /// command's, else Docker's, which reaches Podman's socket as it reaches Docker's.</summary>
    public string LocalRegistry => PodmanCli ? "Podman" : "Docker";

    /// <summary>What the engine cannot do that Passenger would otherwise, said where its problems are: Podman has no
    /// BuildKit, whose checks a Dockerfile's are (buildx would start a BuildKit container on it, which Passenger never does),
    /// and WSL Containers' wslc no Buildx.</summary>
    public Words? Limit => IsWslc ? Refusals.WslcNoBuildKit : IsPodman ? ContainerWords.PodmanNoBuildKit : null;

    /// <summary>Whether Docker Desktop is installed where a click can start it (macOS's app, Windows' executable).</summary>
    public static string? DesktopApp => OperatingSystem.IsMacOS() && Directory.Exists("/Applications/Docker.app") ? "/Applications/Docker.app"
        : OperatingSystem.IsWindows() && File.Exists(WindowsDesktop) ? WindowsDesktop : null;

    private static string WindowsDesktop => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker", "Docker", "Docker Desktop.exe");
}

/// <summary>Which CLI reaches the person's container engine, as Settings chooses it.</summary>
public enum EngineCli
{
    /// <summary>Docker's <c>docker</c> where one is found (Docker Desktop, Podman's, a context's engine), else on Windows WSL
    /// Containers' <c>wslc</c>.</summary>
    Automatic,

    /// <summary>Docker's <c>docker</c> alone.</summary>
    Docker,

    /// <summary>WSL Containers' <c>wslc</c> alone.</summary>
    Wslc,
}

/// <summary>A line of <c>docker events --format json</c>: what kind of object (container, network, volume, image), what
/// happened to it, its id and its attributes (a container's name and labels among them).</summary>
public sealed record ContainerEvent(string Type, string Action, string Id, IReadOnlyDictionary<string, string> Attributes);

/// <summary>The person's container engine, through their <c>docker</c> CLI and its current context, so Docker Desktop,
/// Colima, OrbStack, Podman's Docker-compatible CLI and a remote context work alike; never the Engine API. Every command
/// goes through <see cref="ChildProcesses"/>: a question's JSON answer (<see cref="JsonAsync"/>, <see cref="JsonLinesAsync"/>),
/// a command to stream from (<see cref="Command"/>, for a console or the terminal), and the engine's events while anything
/// follows them (<see cref="Follow"/>). Once per process (<see cref="Shared"/>), but a window may be given another (a
/// test's stand-in CLI). Thread-safe; nothing here touches the UI.</summary>
public sealed class ContainerEngine
{
    /// <summary>How long a question to the engine may take before it is taken as not answering.</summary>
    public static readonly TimeSpan AskLimit = TimeSpan.FromSeconds(20);

    /// <summary>How long a state stays fresh, so the status bar, a test run and the window ask once between them.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(5);

    private readonly object gate = new();
    private readonly string? given;
    private readonly bool search;
    private EngineCli chosen;
    private string? found;
    private bool looked;
    private (EngineState State, long At)? last;
    private Task<EngineState>? asking;
    private readonly List<Action<ContainerEvent>> followers = [];
    private Process? events;

    /// <param name="cli">The <c>docker</c> to run; found as a terminal finds it when null and <paramref name="search"/>.</param>
    /// <param name="search">Whether to look for one: false with no <paramref name="cli"/> is an engine with no CLI at all.</param>
    public ContainerEngine(string? cli = null, bool search = true)
    {
        given = cli;
        this.search = search;
    }

    /// <summary>The process's engine: the person's <c>docker</c>.</summary>
    public static ContainerEngine Shared { get; } = new();

    /// <summary>WSL Containers' name, as messages give it.</summary>
    [VerbatimWords("a program's name")]
    public const string WslContainers = "WSL Containers";

    /// <summary>WSL Containers' own command, which is also the runtime's name Aspire's orchestrator is told.</summary>
    public const string Wslc = "wslc";

    /// <summary>Whether a CLI is WSL Containers' own <c>wslc</c>, by its program's name: its commands are close to docker's,
    /// but its <c>--format</c> takes only table or json, and it has no contexts, Compose, Buildx or scout.</summary>
    public static bool IsWslc(string? cli) =>
        cli is not null && string.Equals(Path.GetFileNameWithoutExtension(cli), Wslc, StringComparison.OrdinalIgnoreCase);

    /// <summary>The CLI last found (<see cref="Look"/>), looked for at the first ask; null with none. It may wait for the
    /// login shell's environment, so never first on the UI thread.</summary>
    public string? Cli
    {
        get
        {
            lock (gate)
            {
                if (looked)
                {
                    return found;
                }
            }
            return Look();
        }
    }

    /// <summary>The CLI as it stands now, found as a terminal opened now finds it: the PATH as the login shell has it, then
    /// Docker Desktop's, OrbStack's and Rancher Desktop's own folders; null with none. One removed since, or installed since
    /// where there was none or before the one taken, is taken from here on, its state asked anew and the events followed
    /// started again through it. Every ask of the engine's state looks; never on the UI thread.</summary>
    public string? Look()
    {
        if (given is not null || !search)
        {
            return given;
        }
        EngineCli looking;
        lock (gate)
        {
            looking = chosen;
        }
        string? now = Find(looking);
        Process? ending = null;
        lock (gate)
        {
            if (chosen != looking)
            {
                // Another was chosen meanwhile: the next ask looks for that one.
                return now;
            }
            if (looked && found != now)
            {
                (ending, events, last) = (events, null, null);
            }
            (looked, found) = (true, now);
        }
        if (ending is not null)
        {
            ChildProcesses.Kill(ending);
        }
        return now;
    }

    /// <summary>An engine held to the CLI this one has found, which a later choice of another (<see cref="Choose"/>) leaves as
    /// it is: what a run brought up is reached and taken down through the CLI that brought it up. Itself where it was given
    /// its CLI, or has yet to find one.</summary>
    public ContainerEngine Pinned()
    {
        lock (gate)
        {
            return given is null && search && looked && found is not null ? new ContainerEngine(found) : this;
        }
    }

    /// <summary>Which CLI it looks for from now on (<see cref="EngineCli"/>), its CLI and state found again at the next ask
    /// and its events started again through it; nothing for an engine given its CLI. Any thread.</summary>
    public void Choose(EngineCli cli)
    {
        Process? ending;
        lock (gate)
        {
            if (given is not null || !search || chosen == cli)
            {
                return;
            }
            (chosen, looked, found, last, asking) = (cli, false, null, null, null);
            (ending, events) = (events, null);
        }
        if (ending is not null)
        {
            ChildProcesses.Kill(ending);
        }
    }

    private static string? Find(EngineCli chosen) => chosen switch
    {
        EngineCli.Wslc => WslcCommand(),
        EngineCli.Docker => DockerCommand(),
        _ => DockerCommand() ?? (OperatingSystem.IsWindows() ? WslcCommand() : null),
    };

    /// <summary>WSL Containers' <c>wslc</c>: the PATH's, else WSL's own folder, which its installer puts on the system PATH.</summary>
    private static string? WslcCommand() => Programs.Command(Wslc)
        ?? (OperatingSystem.IsWindows() ? Programs.CommandIn([Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WSL")], Wslc) : null);

    private static string? DockerCommand()
    {
        if (Programs.Command("docker") is { } onPath)
        {
            return onPath;
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        IEnumerable<string> folders = OperatingSystem.IsWindows()
            ? [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker", "Docker", "resources", "bin"), Path.Combine(home, ".rd", "bin")]
            : ["/usr/local/bin", "/opt/homebrew/bin", Path.Combine(home, ".docker", "bin"), Path.Combine(home, ".orbstack", "bin"), Path.Combine(home, ".rd", "bin"),
                "/Applications/Docker.app/Contents/Resources/bin"];
        return Programs.CommandIn(folders, "docker");
    }

    /// <summary>What every <c>docker</c> command Passenger starts is told, since what the CLI says the IDE reads: no colours,
    /// nor a prompt to sign in, and no word from Podman's own docker, before each compose command, of the provider it runs.</summary>
    public static readonly IReadOnlyDictionary<string, string> Variables = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["NO_COLOR"] = "1",
        ["DOCKER_CLI_HINTS"] = "false",
        ["COMPOSE_ANSI"] = "never",
        ["COMPOSE_STATUS_STDOUT"] = "1",
        ["PODMAN_COMPOSE_WARNING_LOGS"] = "false",
    };

    /// <summary>A <c>docker</c> command to start (a stream into a console, a shell in the terminal), in a folder when one is
    /// given, told <see cref="Variables"/>; a <see cref="ContainerCliMissingException"/> with no CLI.</summary>
    public ProcessStartInfo Command(IEnumerable<string> arguments, string? folder = null) =>
        ChildProcesses.Command(Cli ?? throw new ContainerCliMissingException(ContainerWords.NoDockerCommand), arguments, folder, Variables);

    /// <summary>Runs a command to its end, its output and errors read whole; an exit code among <paramref name="answers"/>
    /// is its answer (a check that found something), not a failure to log.</summary>
    public Task<ChildResult> RunAsync(IEnumerable<string> arguments, TimeSpan? limit = null, CancellationToken cancel = default, string? folder = null, string? input = null,
        IReadOnlyCollection<int>? answers = null, int? mostOutput = null) =>
        ChildProcesses.RunAsync(Command(arguments, folder), input, limit ?? AskLimit, cancel, answers, mostOutput);

    /// <summary>A command's output once it ends, or once <paramref name="time"/> has passed, when it is ended and what it
    /// wrote so far is its answer, with exit code 0 (a log followed for a while).</summary>
    public async Task<ChildResult> RunForAsync(IEnumerable<string> arguments, TimeSpan time, CancellationToken cancel = default)
    {
        ProcessStartInfo start = Command(arguments);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using Process process = await ChildProcesses.StartAsync(start);
        Task<string> output = ChildProcesses.Output(process).ReadToEndAsync(CancellationToken.None);
        Task<string> errors = ChildProcesses.Errors(process).ReadToEndAsync(CancellationToken.None);
        bool ended = true;
        try
        {
            await process.WaitForExitAsync(cancel).WaitAsync(time, cancel);
        }
        catch (TimeoutException)
        {
            ended = false;
        }
        catch (OperationCanceledException)
        {
            ChildProcesses.Kill(process);
            throw;
        }
        if (!ended)
        {
            ChildProcesses.Kill(process);
        }
        try
        {
            await Task.WhenAll(output, errors).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        }
        catch (TimeoutException)
        {
            // What it left holding the pipes is the group's, ended with it.
        }
        return new ChildResult(ended ? process.ExitCode : 0, output.IsCompletedSuccessfully ? output.Result : string.Empty,
            errors.IsCompletedSuccessfully ? errors.Result : string.Empty);
    }

    /// <summary>A command's one JSON document (<c>docker inspect</c>, <c>docker version --format json</c>); a
    /// <see cref="ContainerCommandException"/> when it failed.</summary>
    public async Task<JsonElement> JsonAsync(IEnumerable<string> arguments, CancellationToken cancel = default, TimeSpan? limit = null)
    {
        ChildResult result = await RunAsync(arguments, limit, cancel);
        if (!result.Succeeded)
        {
            throw new ContainerCommandException(Said(result));
        }
        using JsonDocument document = JsonDocument.Parse(result.Output);
        return document.RootElement.Clone();
    }

    /// <summary>A command's JSON objects, one a line, as <c>docker ps --format json</c> writes them (or an array, as
    /// <c>docker compose ls --format json</c> does); a <see cref="ContainerCommandException"/> when it failed.</summary>
    public async Task<IReadOnlyList<JsonElement>> JsonLinesAsync(IEnumerable<string> arguments, CancellationToken cancel = default, TimeSpan? limit = null)
    {
        ChildResult result = await RunAsync(arguments, limit, cancel);
        if (!result.Succeeded)
        {
            throw new ContainerCommandException(Said(result));
        }
        return JsonLines(result.Output);
    }

    /// <summary>The port a compose service's port is published on on the engine's machine, as Compose answers it in the
    /// folder its files run in (<c>compose port</c>, which knows an ephemeral one too): the port, else null and what Compose
    /// said instead.</summary>
    public async Task<(int? Port, string Said)> PublishedPortAsync(IReadOnlyList<string> compose, string service, int target, string folder, CancellationToken cancel)
    {
        ChildResult said = await RunAsync([.. compose, "port", "--", service, target.ToString(CultureInfo.InvariantCulture)], AskLimit, cancel, folder);
        string answer = said.FirstLine;
        int colon = answer.LastIndexOf(':');
        return said.Succeeded && colon >= 0 && int.TryParse(answer[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port > 0
            ? (port, answer)
            : (null, said.Succeeded ? answer : Said(said, folder));
    }

    /// <summary>The JSON objects in a command's output: an array's items, or one object a line, other lines passed over.</summary>
    public static IReadOnlyList<JsonElement> JsonLines(string output)
    {
        List<JsonElement> found = [];
        string trimmed = output.Trim();
        if (trimmed.StartsWith('['))
        {
            using JsonDocument array = JsonDocument.Parse(trimmed);
            found.AddRange(array.RootElement.EnumerateArray().Select(e => e.Clone()));
            return found;
        }
        foreach (string line in output.Split('\n'))
        {
            // docker stats puts a terminal's codes around each line's object, even into a pipe.
            int at = line.IndexOf('{', StringComparison.Ordinal);
            int end = line.LastIndexOf('}');
            if (at < 0 || end < at)
            {
                continue;
            }
            try
            {
                using JsonDocument one = JsonDocument.Parse(line.AsMemory(at, end - at + 1));
                found.Add(one.RootElement.Clone());
            }
            catch (JsonException)
            {
                // A line of the CLI's own words, between its objects.
            }
        }
        return found;
    }

    /// <summary>Whether a line is Podman's own compose saying its provider failed ("Error: executing …/docker-compose …:
    /// exit status 1"), which it writes after the provider's own words, the ones that say why.</summary>
    public static bool ProviderFailed(string line) =>
        line.StartsWith("Error: executing ", StringComparison.Ordinal) && line.Contains(": exit status ", StringComparison.Ordinal);

    /// <summary>Whether what a failed <c>exec</c> said (<see cref="Said"/>) is the engine refusing it for a container that is not
    /// running ("container … is not running"), which Docker and Podman both say.</summary>
    public static bool SaysNotRunning(string said) => said.Contains("is not running", StringComparison.Ordinal);

    /// <summary>What a failed command said (<see cref="ChildResult.Said"/>), its secrets masked
    /// (<see cref="ContainerSecrets.InSaid"/>: Compose's errors echo what it interpolated, from the .env in the
    /// <paramref name="folder"/> it ran in among the rest) before its lines are joined, a secret of several lines among them.</summary>
    public static string Said(ChildResult result, string? folder = null) => Worded(result, folder).English;

    /// <summary>What a failed command said in each reader's language (<see cref="ChildResult.Worded"/>), its secrets masked
    /// as <see cref="Said"/> masks them.</summary>
    public static Words Worded(ChildResult result, string? folder = null)
    {
        Func<string, string> masking = ContainerSecrets.Masking(folder);
        // A secret of several lines is found by its value's own line ends, whatever line ends the CLI wrote.
        return (result with { Output = masking(result.Output.Replace("\r", string.Empty, StringComparison.Ordinal)),
            Error = masking(WithoutWslPlea(result.Error.Replace("\r", string.Empty, StringComparison.Ordinal))) }).Worded;
    }

    /// <summary>The line wslc ends each of its errors with after their code, asking that WSL's issues be searched.</summary>
    private const string WslPlea = "If this error was unexpected, please consider searching for existing issues";

    /// <summary>An error as wslc writes one (its message, its code on a line of its own, then <see cref="WslPlea"/>) said as
    /// its message with its code after it, as a person reads it beside the engine's name; any other as written.</summary>
    internal static string WithoutWslPlea(string error)
    {
        string[] lines = error.Split('\n');
        int code = Array.FindIndex(lines, line => line.StartsWith("Error code: ", StringComparison.Ordinal));
        if (code < 0 || !lines.Skip(code + 1).Any(line => line.StartsWith(WslPlea, StringComparison.Ordinal)))
        {
            return error;
        }
        string said = string.Join('\n', lines.Take(code).Where(line => line.Trim().Length > 0));
        return $"{said} ({lines[code]["Error code: ".Length..].Trim()})";
    }

    /// <summary>The engine's state, asked again once the last answer is <see cref="Fresh"/> no more (or at once when
    /// <paramref name="again"/>); one question at a time, whoever asks.</summary>
    public Task<EngineState> StateAsync(bool again = false, CancellationToken cancel = default)
    {
        lock (gate)
        {
            if (!again && last is { } known && Stopwatch.GetElapsedTime(known.At) < Fresh)
            {
                return Task.FromResult(known.State);
            }
            if (asking is { IsCompleted: false } under)
            {
                return under.WaitAsync(cancel);
            }
            // Not held: what draws the answer holds its own wait for it (a BackgroundWork.Run round StateAsync).
            asking = BackgroundWork.Unheld(AskStateAsync, CancellationToken.None);
            return asking.WaitAsync(cancel);
        }
    }

    /// <summary>A container's name as the Containers window shows it, from its id or name; the id itself where the engine
    /// does not say.</summary>
    public async Task<string> NameOfAsync(string container, CancellationToken cancel = default)
    {
        try
        {
            return JsonMembers.Scalar(await InspectedAsync(container, cancel), "Name")?.TrimStart('/') is { Length: > 0 } name ? name : container;
        }
        catch (Exception failed) when (ChildFailures.Of(failed) || failed is ContainerCommandException or JsonException)
        {
            return container;
        }
    }

    /// <summary>What the engine says of a container (<c>inspect</c>'s JSON, which every engine's CLI writes, where a template
    /// is docker's and Podman's alone); null where it says nothing of it.</summary>
    public async Task<JsonElement?> InspectedAsync(string container, CancellationToken cancel = default)
    {
        JsonElement said = await JsonAsync(["inspect", "--type", "container", container], cancel, AskLimit);
        JsonElement one = said.ValueKind == JsonValueKind.Array ? said.EnumerateArray().FirstOrDefault() : said;
        return one.ValueKind == JsonValueKind.Object ? one : null;
    }

    /// <summary>The last state known, without asking.</summary>
    public EngineState? Known
    {
        get
        {
            lock (gate)
            {
                return last?.State;
            }
        }
    }

    /// <summary>Raised on any thread when an answer changes the engine's status.</summary>
    public event EventHandler<EngineState>? StateChanged;

    private async Task<EngineState> AskStateAsync()
    {
        EngineCli asked;
        lock (gate)
        {
            asked = chosen;
        }
        EngineState state = await ReadStateAsync();
        EngineState? before;
        lock (gate)
        {
            before = last?.State;
            // An answer of the CLI chosen before is never kept as the one chosen now's.
            if (asked == chosen)
            {
                last = (state, Stopwatch.GetTimestamp());
            }
        }
        if (before?.Status != state.Status)
        {
            StateChanged?.Invoke(this, state);
        }
        return state;
    }

    private async Task<EngineState> ReadStateAsync()
    {
        if (Look() is not { } cli)
        {
            return new EngineState(EngineStatus.NoCli, null, chosen switch
            {
                EngineCli.Wslc => ContainerWords.NoWslcCommand(WslContainers),
                EngineCli.Automatic when search && OperatingSystem.IsWindows() => ContainerWords.NoDockerCommandOrWslc(WslContainers),
                _ => Refusals.OrInShell(ContainerWords.NoDockerCommand),
            }, null, null, null, null, null, null) { IsWslc = chosen == EngineCli.Wslc };
        }
        if (IsWslc(cli))
        {
            return await ReadWslcStateAsync(cli);
        }
        ChildResult version;
        try
        {
            version = await RunAsync(["version", "--format", "json"], AskLimit);
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            return new EngineState(EngineStatus.NotRunning, cli, ContainerWords.EngineDidNotAnswer(RefusedException.Of(failed)), null, null, null, null, null, null);
        }
        (string? serverVersion, string? serverOs, string? serverArch, string? context, bool podmanCli, bool podman, string? platform) = (null, null, null, null, false, false, null);
        foreach (JsonElement read in JsonLines(version.Output))
        {
            JsonElement? client = JsonMembers.Object(read, "Client");
            JsonElement? server = JsonMembers.Object(read, "Server");
            context = JsonMembers.Scalar(client, "Context");
            serverVersion = JsonMembers.Scalar(server, "Version");
            serverOs = JsonMembers.Scalar(server, "Os");
            serverArch = JsonMembers.Scalar(server, "Arch") ?? ArchOf(JsonMembers.Scalar(server, "OsArch"));
            platform = JsonMembers.Scalar(JsonMembers.Object(server, "Platform"), "Name");
            // Podman's own command words its system as OsArch; on Linux it is the engine itself, with no server apart.
            podmanCli = JsonMembers.Scalar(client, "OsArch") is not null;
            podman = podmanCli || JsonMembers.Items(server, "Components").Any(p => JsonMembers.Scalar(p, "Name") == "Podman Engine");
            if (podmanCli && version.Succeeded && serverVersion is null)
            {
                (serverVersion, serverOs, serverArch) = (JsonMembers.Scalar(client, "Version"), JsonMembers.Scalar(client, "Os"), ArchOf(JsonMembers.Scalar(client, "OsArch")));
            }
        }
        // The engine's info asked beside the rest, once it answers: Docker's and Podman's alike say whether it runs rootless.
        Task<(bool Rootless, string? Socket, bool SocketThere, bool? Emulates)> infoAsked = version.Succeeded && serverVersion is not null ? InfoAsync()
            : Task.FromResult<(bool, string?, bool, bool?)>((false, null, true, null));
        Task<string?> endpointAsked = EndpointAsync();
        Task<string?> composeAsked = ComposeAsync();
        Task<string?> buildxAsked = BuildxAsync();
        await Task.WhenAll(infoAsked, endpointAsked, composeAsked, buildxAsked);
        (string? endpoint, string? compose, string? buildx) = (await endpointAsked, await composeAsked, await buildxAsked);
        (bool rootless, string? remoteSocket, bool socket, bool? emulates) = await infoAsked;
        // A Podman that does not answer says so, through Docker's CLI too, as does the socket a context names.
        podman |= Said(version).Contains("Podman", StringComparison.Ordinal) || endpoint?.Contains("podman", StringComparison.OrdinalIgnoreCase) == true;
        string name = podman ? "Podman" : "Docker";
        if (!version.Succeeded || serverVersion is null)
        {
            Words start = podman ? OperatingSystem.IsLinux() ? ContainerWords.EngineStartPodmanSocket : ContainerWords.EngineStartPodmanMachine
                : EngineState.DesktopApp is not null ? ContainerWords.StartDockerDesktop : OperatingSystem.IsLinux() ? ContainerWords.EngineStartLinux : ContainerWords.EngineStartElsewhere;
            return new EngineState(EngineStatus.NotRunning, cli, context is null ? ContainerWords.EngineNotRunning(name, start) : ContainerWords.EngineNotRunningIn(name, context, start),
                null, null, context, endpoint, compose, buildx) { IsPodman = podman, PodmanCli = podmanCli };
        }
        endpoint ??= remoteSocket;
        // Docker Desktop's settings are this machine's only for its engine here, on its own socket.
        bool desktop = OperatingSystem.IsMacOS() && platform?.StartsWith("Docker Desktop", StringComparison.Ordinal) == true
            && endpoint?.StartsWith("unix://", StringComparison.Ordinal) == true;
        Amd64Runs amd64 = EngineEmulation.Of(serverArch, serverArch is "arm64" or "aarch64" ? await RosettaAsync() : null, emulates);
        EngineState Made(EngineStatus status, Words? problem) =>
            new(status, cli, problem, serverVersion, serverOs, context, endpoint, compose, buildx)
            {
                IsPodman = podman, PodmanCli = podmanCli, Rootless = rootless, ServerArch = serverArch, Amd64 = amd64, DockerDesktop = desktop,
            };
        if (string.Equals(serverOs, "windows", StringComparison.OrdinalIgnoreCase))
        {
            return Made(EngineStatus.WindowsContainers, ContainerWords.WindowsContainersOnly);
        }
        if (!socket)
        {
            return Made(EngineStatus.NoCompose, ContainerWords.PodmanSocketDown);
        }
        if (compose is null)
        {
            return Made(EngineStatus.NoCompose, podmanCli ? ContainerWords.PodmanNoComposeV2 : ContainerWords.NoComposeV2);
        }
        return Made(EngineStatus.Ready, null);

        // Whether the engine runs rootless, Docker's and Podman's info alike, where Podman's own command's API socket is, and
        // whether Podman's own has an emulator for x86-64.
        async Task<(bool Rootless, string? Socket, bool SocketThere, bool? Emulates)> InfoAsync()
        {
            try
            {
                ChildResult said = await RunAsync(["info", "--format", "json"], AskLimit);
                if (!said.Succeeded)
                {
                    return (false, null, true, null);
                }
                // Podman's own writes it over many lines.
                using JsonDocument read = JsonDocument.Parse(said.Output);
                JsonElement info = read.RootElement;
                if (info.ValueKind != JsonValueKind.Object)
                {
                    return (false, null, true, null);
                }
                if (JsonMembers.Value(info, "SecurityOptions") is { ValueKind: JsonValueKind.Array } options)
                {
                    return (options.EnumerateArray().Any(o => o.ValueKind == JsonValueKind.String && o.GetString() == "name=rootless"), null, true, null);
                }
                JsonElement? host = JsonMembers.Object(info, "host");
                bool isRootless = JsonMembers.Scalar(JsonMembers.Object(host, "security"), "rootless") == "true";
                bool? emulating = EngineEmulation.Emulates(info);
                if (!podmanCli || !OperatingSystem.IsLinux())
                {
                    return (isRootless, null, true, emulating);
                }
                JsonElement? socket = JsonMembers.Object(host, "remoteSocket");
                bool there = JsonMembers.Scalar(socket, "exists") != "false";
                return (isRootless, there && JsonMembers.Scalar(socket, "path") is { Length: > 0 } path ? (path.Contains("://", StringComparison.Ordinal) ? path : $"unix://{path}") : null,
                    there, emulating);
            }
            catch (Exception failed) when (failed is TimeoutException or JsonException)
            {
                return (false, null, true, null);
            }
        }

        // Whether an Arm engine uses Rosetta, where it says: Podman's own command of its machine, Docker Desktop in its settings.
        async Task<bool?> RosettaAsync()
        {
            if (podmanCli && !OperatingSystem.IsLinux())
            {
                try
                {
                    ChildResult said = await RunAsync(["machine", "inspect"], AskLimit);
                    return said.Succeeded ? EngineEmulation.MachineRosetta(said.Output) : null;
                }
                catch (TimeoutException)
                {
                    return null;
                }
            }
            if (!desktop)
            {
                return null;
            }
            foreach (string file in EngineEmulation.DockerDesktopSettings(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
            {
                try
                {
                    return EngineEmulation.DockerDesktopRosetta(File.ReadAllText(file));
                }
                catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
            }
            return null;
        }

        async Task<string?> EndpointAsync()
        {
            try
            {
                ChildResult inspected = await RunAsync(["context", "inspect", "--format", "json"], AskLimit);
                return JsonLines(inspected.Output).Select(c => JsonMembers.Scalar(JsonMembers.Object(JsonMembers.Object(c, "Endpoints"), "docker"), "Host")).FirstOrDefault(h => h is not null);
            }
            catch (Exception failed) when (failed is TimeoutException or JsonException)
            {
                return null;
            }
        }

        async Task<string?> ComposeAsync()
        {
            try
            {
                ChildResult said = await RunAsync(["compose", "version", "--format", "json"], AskLimit);
                return said.Succeeded ? JsonLines(said.Output).Select(v => JsonMembers.Scalar(v, "version")).FirstOrDefault() : null;
            }
            catch (Exception failed) when (failed is TimeoutException or JsonException)
            {
                return null;
            }
        }

        async Task<string?> BuildxAsync()
        {
            try
            {
                ChildResult said = await RunAsync(["buildx", "version"], AskLimit);
                // Podman's own buildx is Buildah's build ("buildah 1.42.1"), which has no BuildKit and none of buildx's flags.
                string[] words = said.Output.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return said.Succeeded && words.FirstOrDefault() != "buildah" ? words.ElementAtOrDefault(1) : null;
            }
            catch (TimeoutException)
            {
                return null;
            }
        }
    }

    /// <summary>The processor of Podman's "linux/arm64".</summary>
    private static string? ArchOf(string? osArch) => osArch?.Split('/') is [_, var arch, ..] ? arch : null;

    /// <summary>WSL Containers' state, from <c>wslc info --format json</c>: WSL's version and its session manager's, which
    /// answers without starting a session (its <c>version</c> gives the client's alone). Its sessions run Linux on this
    /// machine's processor; it has no Compose, so it serves what needs none.</summary>
    private async Task<EngineState> ReadWslcStateAsync(string cli)
    {
        ChildResult info;
        try
        {
            info = await RunAsync(["info", "--format", "json"], AskLimit);
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            return new EngineState(EngineStatus.NotRunning, cli, ContainerWords.WslcDidNotAnswer(WslContainers, RefusedException.Of(failed)), null, null, null, null, null, null) { IsWslc = true };
        }
        (string? version, string? manager) = (null, null);
        if (info.Succeeded)
        {
            foreach (JsonElement read in JsonLines(info.Output))
            {
                version = JsonMembers.Scalar(JsonMembers.Object(read, "Client"), "Version");
                manager = JsonMembers.Scalar(JsonMembers.Object(read, "Server"), "SessionManagerVersion");
            }
        }
        if (manager is null)
        {
            return new EngineState(EngineStatus.NotRunning, cli, ContainerWords.WslcNotAnswering(WslContainers, Said(info)), null, null, null, null, null, null) { IsWslc = true };
        }
        string? arch = RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => "amd64",
            Architecture.Arm64 => "arm64",
            _ => null,
        };
        return new EngineState(EngineStatus.NoCompose, cli, Refusals.WslcNoCompose, version ?? manager, "linux", null, null, null, null)
        {
            IsWslc = true, ServerArch = arch, Amd64 = EngineEmulation.Of(arch, null, null),
        };
    }


    /// <summary>What a follower is told when the engine's events stop (it stopped, Docker Desktop quit) and when they come
    /// again once it is ready: an event of the engine's own, <c>stopped</c> or <c>started</c>.</summary>
    public const string EngineEvent = "engine";

    /// <summary>How long the engine is let be before it is asked again whether it is ready, after its events stopped: the
    /// first wait, doubled while the events go on ending at once, to <see cref="LongestRetry"/>.</summary>
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan LongestRetry = TimeSpan.FromSeconds(10);

    /// <summary>Whether the worker that keeps the events going runs (<see cref="FollowAsync"/>).</summary>
    private bool keeping;

    /// <summary>Follows the engine's events for as long as the answer is kept: <c>docker events --format json</c> runs while
    /// anyone follows, each line given to every follower on a worker thread; it ends with the last follower. Ended by the
    /// engine (stopped, or Docker Desktop restarted), it starts again once the engine is ready, the followers told of both
    /// (<see cref="EngineEvent"/>). Nothing is started on the caller's thread, which finding the CLI could hold up.</summary>
    public IDisposable Follow(Action<ContainerEvent> follower)
    {
        lock (gate)
        {
            followers.Add(follower);
            if (!keeping)
            {
                keeping = true;
                // Not held: it runs for as long as anyone follows, and what it tells the window holds its own work.
                IdeErrors.Observe(BackgroundWork.Unheld(FollowAsync));
            }
        }
        return new Following(this, follower);
    }

    /// <summary>Keeps <c>docker events</c> going while anyone follows: started, read to its end, and once it ends by itself,
    /// started again when the engine says it is ready, each follower told it stopped and started.</summary>
    private async Task FollowAsync()
    {
        try
        {
            await KeepFollowingAsync();
        }
        catch (Exception failed)
        {
            // A fault of the IDE's: said as one, and the next follower starts the events again.
            lock (gate)
            {
                keeping = false;
            }
            IdeErrors.Report(failed);
        }
    }

    private async Task KeepFollowingAsync()
    {
        TimeSpan wait = Retry;
        while (true)
        {
            if (!StillFollowed())
            {
                return;
            }
            long began = Stopwatch.GetTimestamp();
            bool read = await ReadEventsAsync();
            if (!StillFollowed())
            {
                return;
            }
            Tell(new ContainerEvent(EngineEvent, "stopped", string.Empty, new Dictionary<string, string>()));
            // Events that end at once (an engine not running) are asked for again less and less often.
            wait = read && Stopwatch.GetElapsedTime(began) > LongestRetry ? Retry : wait;
            while (true)
            {
                await Task.Delay(wait);
                if (!StillFollowed())
                {
                    return;
                }
                EngineState state = await StateAsync(again: true);
                wait = TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, LongestRetry.Ticks));
                if (state.Status is EngineStatus.Ready or EngineStatus.NoCompose)
                {
                    break;
                }
            }
            Tell(new ContainerEvent(EngineEvent, "started", string.Empty, new Dictionary<string, string>()));
        }
    }

    /// <summary>Whether anyone still follows; once no one does, the worker is done, and the next follower starts another.</summary>
    private bool StillFollowed()
    {
        lock (gate)
        {
            if (followers.Count > 0)
            {
                return true;
            }
            keeping = false;
            return false;
        }
    }

    private void Tell(ContainerEvent told)
    {
        Action<ContainerEvent>[] now;
        lock (gate)
        {
            now = [.. followers];
        }
        foreach (Action<ContainerEvent> follower in now)
        {
            follower(told);
        }
    }

    private sealed class Following(ContainerEngine engine, Action<ContainerEvent> follower) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                engine.Unfollow(follower);
            }
        }
    }

    private void Unfollow(Action<ContainerEvent> follower)
    {
        Process? ending = null;
        lock (gate)
        {
            followers.Remove(follower);
            if (followers.Count == 0)
            {
                ending = events;
                events = null;
            }
        }
        if (ending is not null)
        {
            ChildProcesses.Kill(ending);
        }
    }

    /// <summary><c>docker events</c> read to its end, each line told to the followers; false when it would not start.</summary>
    private async Task<bool> ReadEventsAsync()
    {
        Process process;
        try
        {
            ProcessStartInfo start = Command(["events", "--format", "json"]);
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            process = await ChildProcesses.StartAsync(start);
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            return false;
        }
        lock (gate)
        {
            if (followers.Count == 0)
            {
                // The last follower went as it started.
                ChildProcesses.Kill(process);
                process.Dispose();
                return true;
            }
            events = process;
        }
        // Its errors are heard through, so a CLI that says much never stops on a full pipe.
        await ChildProcesses.Hear(process, line =>
        {
            if (Event(line) is { } told)
            {
                Tell(told);
            }
        }, errors: _ => { });
        lock (gate)
        {
            if (events == process)
            {
                events = null;
            }
        }
        process.Dispose();
        return true;
    }

    private static ContainerEvent? Event(string line)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(line);
            JsonElement root = read.RootElement;
            Dictionary<string, string> attributes = [];
            // Docker's attributes are its actor's; Podman's own command puts them, its status and id at the top.
            JsonElement? actor = JsonMembers.Object(root, "Actor");
            JsonElement? given = JsonMembers.Object(actor, "Attributes") ?? JsonMembers.Object(root, "Attributes");
            if (given is { } named)
            {
                foreach (JsonProperty property in named.EnumerateObject())
                {
                    attributes[property.Name] = property.Value.ToString();
                }
            }
            return new ContainerEvent(JsonMembers.Scalar(root, "Type") ?? string.Empty,
                JsonMembers.Scalar(root, "Action") ?? JsonMembers.Scalar(root, "status") ?? JsonMembers.Scalar(root, "Status") ?? string.Empty,
                JsonMembers.Scalar(actor, "ID") ?? JsonMembers.Scalar(root, "id") ?? JsonMembers.Scalar(root, "ID") ?? string.Empty, attributes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A command's words as the log and an error give them.</summary>
    public static string Words(IEnumerable<string> arguments)
    {
        StringBuilder words = new("docker");
        foreach (string word in arguments)
        {
            words.Append(' ').Append(word.Contains(' ', StringComparison.Ordinal) ? $"\"{word}\"" : word);
        }
        return words.ToString();
    }
}

/// <summary>A <c>docker</c> command that failed, with what it said.</summary>
public sealed class ContainerCommandException(Words why) : Exception(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>No <c>docker</c> or <c>podman</c> command here to start, said in each reader's language.</summary>
public sealed class ContainerCliMissingException(Words why) : FileNotFoundException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}
