using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Aspire;

/// <summary>Bounded snapshots from the documented CLI JSON of a supported Aspire (<see cref="AspireVersions"/>). Credentials stay internal; public resource snapshots mask values.
/// The CLI is the one on the PATH, or the program a window names (<see cref="MainWindow.AspireCliFrom"/>).</summary>
public sealed class AspireClient(string? program = null)
{
    public const int ResourceLimit = 256;
    public const int LogLimit = 1000;
    public const int TraceLimit = 50;
    public const int SpanLimit = 4000;

    /// <summary>The spans kept of one trace, half of all: more than a person reads through, with as much room left for every other
    /// request, which a large one would otherwise push out, or be pushed out by whole.</summary>
    public const int TraceSpanLimit = SpanLimit / 2;
    public const int ResponseByteLimit = 8 * 1024 * 1024;
    public const int LineByteLimit = 1024 * 1024;
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(20);
    private static readonly HashSet<string> VisibleProperties =
        ["project.path", "executable.path", "executable.pid", "resource.uid", "container.id", "container.image", "container.ports", "container.lifetime"];

    public async Task<AspireAvailability> ProbeAsync(CancellationToken cancel = default)
    {
        if (Executable() is null)
        {
            return new(false, Refusals.OrInShell(AspireWords.CliNotFound(AspireVersions.Supported)));
        }
        try
        {
            string version = (await RunAsync(["--version"], null, cancel, TimeSpan.FromSeconds(5))).Trim();
            string[] tokens = version.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            Version[] versions = tokens.Where(token => Regex.IsMatch(token, @"^\d+\.\d+\.\d+(?:\+[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant))
                .Select(token => Version.TryParse(token.Split('+')[0], out Version? parsed) ? parsed : null)
                .OfType<Version>().ToArray();
            if (versions.Length != 1)
            {
                return new(false, AspireWords.CliVersionUnread(AspireVersions.Supported));
            }
            Version actual = versions[0];
            bool supported = AspireVersions.Supports(actual);
            Words shown = Words.Verbatim(actual.ToString());
            return new(supported, supported ? AspireWords.CliVersion(shown) : AspireVersions.ShortOf(actual) is { } least
                ? AspireWords.CliTooOld(shown, Words.Verbatim(least.ToString()))
                : AspireWords.CliUnverifiedMajor(shown, AspireVersions.Supported));
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            return new(false, AspireWords.CliVersionFailed(SanitizeDiagnostic(error.Message)));
        }
    }

    public async Task<IReadOnlyList<AspireApp>> DiscoverRunningAppHostsAsync(CancellationToken cancel = default)
    {
        JsonElement json = await SnapshotAsync(["ps", "--format", "json"], null, cancel);
        IReadOnlyList<JsonElement> rows = AspireJson.Array(json);
        CheckCount(rows.Count, ResourceLimit, AspireWords.TooManyAppHosts);
        return rows.Select(row =>
        {
            string path = CanonicalAppHost(AspireJson.RequiredString(row, "appHostPath"));
            double pid = AspireJson.Number(row, "appHostPid");
            if (pid < 1 || pid > int.MaxValue || pid != Math.Truncate(pid))
            {
                throw new AspireDataException(AspireWords.AppHostProcessIdInvalid);
            }
            return new AspireApp(path, (int)pid, AspireJson.RequiredString(row, "status"));
        }).ToArray();
    }

    public async Task<IReadOnlyList<AspireResource>> GetResourcesAsync(string appHost, CancellationToken cancel = default)
    {
        JsonElement json = await SnapshotAsync(["describe", "--format", "json", "--include-disabled-commands"], appHost, cancel);
        IReadOnlyList<JsonElement> rows = AspireJson.Array(json, "resources", required: true);
        CheckCount(rows.Count, ResourceLimit, AspireWords.TooManyResources);
        AspireResource[] resources = rows.Select(row => new AspireResource(MaskResourceValues(AspireJson.Object(row)))).ToArray();
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (AspireResource resource in resources)
        {
            if (!names.Add(resource.Name))
            {
                throw new AspireDataException(AspireWords.ResourceIdentitiesRepeated);
            }
            _ = resource.DisplayName;
            _ = resource.Generation;
            _ = resource.State;
            _ = resource.HealthStatus;
            _ = resource.Source;
            foreach (AspireResourceCommand command in resource.Commands)
            {
                _ = command.DisplayName;
                _ = command.Description;
                _ = command.Enabled;
                _ = command.HasArguments;
                if (JsonMembers.Value(command.Data, "sortOrder") is { ValueKind: not JsonValueKind.Null } order
                    && (order.ValueKind != JsonValueKind.Number || !order.TryGetInt32(out _)))
                {
                    throw new AspireDataException(AspireWords.SortOrderNotWhole);
                }
            }
            foreach (string field in new[] { "environment", "properties", "healthReports" })
            {
                _ = AspireJson.Properties(resource.Data, field).ToArray();
            }
            foreach (string field in new[] { "urls", "relationships", "volumes", "waitingFor" })
            {
                _ = AspireJson.Array(resource.Data, field);
            }
        }
        return resources;
    }

    internal async Task<(Uri Endpoint, string ApiKey)> ReadResourceConnectionAsync(string appHost, CancellationToken cancel = default)
    {
        try
        {
            JsonElement json = await SnapshotAsync(["describe", "--format", "json", "--include-hidden", "--include-disabled-commands"], appHost, cancel);
            IReadOnlyList<JsonElement> resources = AspireJson.Array(json, "resources", required: true);
            CheckCount(resources.Count, ResourceLimit, AspireWords.TooManyResources);
            JsonElement[] dashboards = resources.Where(resource => AspireJson.String(resource, "displayName") == DashboardAddress.Resource).Take(2).ToArray();
            if (dashboards.Length != 1)
            {
                throw new AspireConnectionException(AspireWords.DashboardNotOne(AspireVersions.Supported));
            }
            if (JsonMembers.Object(dashboards[0], "environment") is not { } environment)
            {
                throw new AspireConnectionException(AspireWords.DashboardConnectionHidden(AspireVersions.Supported));
            }
            string? address = AspireJson.String(environment, AspireVariables.ResourceServiceEndpoint);
            string? apiKey = AspireJson.String(environment, "DASHBOARD__RESOURCESERVICECLIENT__APIKEY");
            string? authMode = AspireJson.String(environment, "DASHBOARD__RESOURCESERVICECLIENT__AUTHMODE");
            if (string.IsNullOrWhiteSpace(apiKey) || !string.Equals(authMode, "ApiKey", StringComparison.OrdinalIgnoreCase))
            {
                throw new AspireConnectionException(AspireWords.ResourceServiceNotApiKey(AspireVersions.Supported));
            }
            if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? endpoint) || !WebAddress.Local(endpoint))
            {
                throw new AspireConnectionException(AspireWords.ResourceServiceNotLoopback(AspireVersions.Supported));
            }
            return (endpoint, apiKey);
        }
        catch (Exception unread) when (unread is InvalidDataException or AspireDataException)
        {
            throw new AspireConnectionException(AspireWords.ResourceServiceConnectionInvalid(AspireVersions.Supported));
        }
    }

    private static JsonElement MaskResourceValues(JsonElement data)
    {
        JsonObject masked = JsonNode.Parse(data.GetRawText())!.AsObject();
        foreach (string field in new[] { "environment", "properties" })
        {
            if (masked[field] is not JsonObject values)
            {
                continue;
            }
            foreach (string name in values.Select(value => value.Key).ToArray())
            {
                // Environment values masked as a container's; a property shown only when known to name no secret.
                if (field == "environment" && values[name] is JsonValue value && value.TryGetValue(out string? text))
                {
                    values[name] = ContainerSecrets.Shown(name, text);
                }
                else if (field == "environment" || !VisibleProperties.Contains(name))
                {
                    values[name] = null;
                }
            }
        }
        if (masked["urls"] is JsonArray urls)
        {
            for (int i = 0; i < urls.Count; i++)
            {
                JsonObject url = urls[i]?.AsObject() ?? throw new AspireDataException(AspireWords.ResourceUrlInvalid);
                urls[i] = new JsonObject
                {
                    ["name"] = url["name"]?.DeepClone(),
                    ["displayName"] = url["displayName"]?.DeepClone(),
                    ["url"] = ContainerSecrets.PublicHttpUrl(url["url"]?.GetValue<string>() ?? string.Empty),
                    ["isInternal"] = url["isInternal"]?.DeepClone(),
                    ["isInactive"] = url["isInactive"]?.DeepClone(),
                };
            }
        }
        return JsonSerializer.SerializeToElement(masked);
    }

    public async Task ExecuteCommandAsync(string appHost, AspireResource resource, string command, CancellationToken cancel = default)
    {
        ValidateName(resource.Name);
        ValidateName(command);
        AspireResource? current = (await GetResourcesAsync(appHost, cancel)).FirstOrDefault(r => r.Name == resource.Name);
        if (current is null || current.Generation != resource.Generation)
        {
            throw new AspireCommandException(AspireWords.ResourceChangedSinceRead);
        }
        AspireResourceCommand advertised = current.Commands.FirstOrDefault(c => c.Name == command)
            ?? throw new AspireCommandException(AspireWords.CommandNoLongerAdvertised);
        if (!advertised.Enabled)
        {
            throw new AspireCommandException(AspireWords.CommandDisabled);
        }
        if (advertised.HasArguments)
        {
            throw new AspireUnsupportedException(AspireWords.CommandNeedsArgumentForm);
        }
        _ = await RunAsync(["resource", resource.Name, advertised.Name], CanonicalAppHost(appHost), cancel);
    }

    public static string CanonicalAppHost(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("An absolute AppHost path is required.", nameof(path));
        }
        return PathNames.Canonical(path);
    }

    private string? Executable() => program ?? Programs.Command("aspire");

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.StartsWith('-') || name.Any(char.IsControl))
        {
            throw new ArgumentException("An Aspire resource or command name cannot be empty, a flag, or contain control characters.");
        }
    }

    private static void CheckCount(int count, int limit, Func<double, Words> tooMany)
    {
        if (count > limit)
        {
            throw new AspireDataException(tooMany(limit));
        }
    }

    private async Task<JsonElement> SnapshotAsync(IEnumerable<string> arguments, string? appHost, CancellationToken cancel)
    {
        string output = await RunAsync(arguments, appHost is null ? null : CanonicalAppHost(appHost), cancel);
        try
        {
            using JsonDocument document = JsonDocument.Parse(output, new JsonDocumentOptions { MaxDepth = 64 });
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new AspireDataException(AspireWords.SnapshotMalformed(AspireVersions.Supported));
        }
    }

    /// <summary>A CLI command's output, found and started off the caller's thread (finding the CLI may wait out the login
    /// shell, and an agent's tools ask from the UI thread).</summary>
    private Task<string> RunAsync(IEnumerable<string> arguments, string? appHost, CancellationToken cancel, TimeSpan? timeout = null) =>
        BackgroundWork.Run(() => RunHereAsync(arguments, appHost, cancel, timeout));

    private async Task<string> RunHereAsync(IEnumerable<string> arguments, string? appHost, CancellationToken cancel, TimeSpan? timeout)
    {
        cancel.ThrowIfCancellationRequested();
        string executable = Executable() ?? throw new AspireConnectionException(AspireWords.CliNotOnPath);
        List<string> command = [.. arguments, "--non-interactive", "--nologo"];
        if (appHost is not null)
        {
            command.AddRange(["--apphost", appHost]);
        }
        // Neither the CLI nor what it builds and runs of the AppHost sends telemetry the person has not asked for.
        ProcessStartInfo start = ChildProcesses.SendingNoTelemetry(ChildProcesses.Command(executable, command, appHost is null ? null : Path.GetDirectoryName(appHost)));
        start.StandardOutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        start.StandardErrorEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        ChildResult ran;
        try
        {
            // A character is a byte at least: the bound in bytes is held below.
            ran = await ChildProcesses.RunAsync(start, limit: timeout ?? CommandTimeout, cancel: cancel, mostOutput: ResponseByteLimit);
        }
        catch (TimeoutException)
        {
            throw new AspireTimeoutException(AspireWords.CommandTimedOut);
        }
        catch (ChildOutputException)
        {
            throw new AspireDataException(AspireWords.ResponseTooLarge(Sizes.Words(ResponseByteLimit)));
        }
        catch (DecoderFallbackException)
        {
            throw new AspireDataException(AspireWords.OutputNotUtf8);
        }
        Bounded(ran.Output);
        Bounded(ran.Error);
        if (!ran.Succeeded)
        {
            string reason = string.IsNullOrWhiteSpace(ran.Error) ? ran.Output : ran.Error;
            throw new AspireCommandException(AspireWords.CommandFailed(ExitCodes.Words(ran.ExitCode), SanitizeDiagnostic(reason)));
        }
        return ran.Output;
    }

    /// <summary>A response held to the CLI's bounds in UTF-8's bytes: <see cref="ResponseByteLimit"/> in all, and
    /// <see cref="LineByteLimit"/> a line.</summary>
    private static void Bounded(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > ResponseByteLimit)
        {
            throw new AspireDataException(AspireWords.ResponseTooLarge(Sizes.Words(ResponseByteLimit)));
        }
        for (int from = 0; from <= text.Length;)
        {
            int end = text.IndexOf('\n', from) is >= 0 and int found ? found : text.Length;
            if (Encoding.UTF8.GetByteCount(text.AsSpan(from, end - from)) > LineByteLimit)
            {
                throw new AspireDataException(AspireWords.ResponseLineTooLong(Sizes.Words(LineByteLimit)));
            }
            from = end + 1;
        }
    }

    /// <summary>What the aspire CLI or a resource service said of a failure, in the same words wherever it is said: its
    /// secrets masked (<see cref="ContainerSecrets.InSaid"/>, the <paramref name="secrets"/> the caller holds among them), on
    /// one line, 2,048 characters at most, as written; where it said nothing, that it said nothing.</summary>
    internal static Words SanitizeDiagnostic(string value, params string[] secrets)
    {
        // Bounded before it is read through: nothing past what is shown is said.
        value = ContainerSecrets.InSaid(TextCuts.To(value, 16384, string.Empty), known: secrets);
        value = new string(value.Select(character => char.IsControl(character) ? ' ' : character).ToArray()).Trim();
        return value.Length == 0 ? AspireWords.NoDiagnostic : Words.Verbatim(TextCuts.To(value, 2048));
    }
}

/// <summary>Aspire's CLI answered with what Passenger cannot read as it documents it (InvalidDataException's kind of
/// failure, which lets no type derive from it).</summary>
public sealed class AspireDataException(Words why, Exception? inner = null) : IOException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>Aspire's CLI could not be reached, or gave no connection to the resource service Passenger can use.</summary>
public sealed class AspireConnectionException(Words why) : IOException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A command of Aspire's CLI failed, or a resource's command was refused as the resource stands.</summary>
public sealed class AspireCommandException(Words why) : InvalidOperationException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A command of Aspire's CLI ran past its time.</summary>
public sealed class AspireTimeoutException(Words why) : TimeoutException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A resource's command Passenger does not run: one that asks for input in a form.</summary>
public sealed class AspireUnsupportedException(Words why) : NotSupportedException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}
