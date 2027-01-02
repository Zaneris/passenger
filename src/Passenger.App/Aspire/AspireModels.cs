using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.App.Aspire;

public sealed record AspireAvailability(bool Available, Words Message);

public sealed record AspireSelection(string AppHostPath, AspireResource Resource);

public sealed record AspireApp(string AppHostPath, int AppHostPid, string Status)
{
    /// <summary>The AppHost as its chooser names it: its project's name, its process's id and its state in Passenger's words.</summary>
    [VerbatimWords("an AppHost's project name and process id, which are no words")]
    public Words Said => AspireWords.AppHostChoice(Words.Verbatim(Path.GetFileNameWithoutExtension(AppHostPath)),
        Words.Verbatim(AppHostPid.ToString(CultureInfo.InvariantCulture)), AspireStates.Said(Status));

    public override string ToString() => Said.English;
}

public sealed class AspireResource(JsonElement data)
{
    public JsonElement Data { get; } = data.Clone();
    public string Name => AspireJson.RequiredString(Data, "name");
    public string DisplayName => AspireJson.String(Data, "displayName") ?? Name;
    public string? Uid => AspireJson.String(Data, "uid") ?? AspireJson.Properties(Data, "properties")
        .Where(property => property.Name == "resource.uid" && property.Value.ValueKind == JsonValueKind.String)
        .Select(property => property.Value.GetString()).FirstOrDefault();
    public string Generation => $"{Uid}\n{AspireJson.String(Data, "creationTimestamp")}\n{AspireJson.String(Data, "startTimestamp")}";
    [IdentifierOf(typeof(AspireStates))]
    public string? State => AspireJson.String(Data, "state");
    public string? HealthStatus => AspireJson.String(Data, "healthStatus");
    public string? Source => AspireJson.String(Data, "source");

    /// <summary>Its type in the AppHost's own words for people (a Node.js app's "Node.js"), else its type's name.</summary>
    public string? TypeShown => AspireJson.String(Data, "resourceTypeDisplayName") ?? AspireJson.String(Data, "resourceType") ?? AspireJson.String(Data, "type");

    /// <summary>Whether it is the resource a name means: its own name, its display name, or the name with DCP's suffix after
    /// a dash, never a sibling whose name begins with the name and a dash (api and api-worker).</summary>
    public bool IsNamed(string? name) => name is not null && (Name == name || DisplayName == name || IsNameWithSuffix(Name, name));

    /// <summary>Whether a resource's name is a name with DCP's suffix, one token with no dash of its own, after a dash.</summary>
    public static bool IsNameWithSuffix(string resourceName, string name) =>
        resourceName.Length > name.Length + 1 && resourceName.StartsWith(name + "-", StringComparison.Ordinal)
        && resourceName.IndexOf('-', name.Length + 1) < 0;

    /// <summary>Whether it is a .NET project its AppHost runs (a service of its run, which the service actions reach), not a
    /// container, an executable, a parameter or an external resource.</summary>
    public bool IsProject => AspireJson.String(Data, "resourceType") == "Project" && Source is { } source && Path.IsPathFullyQualified(source);

    /// <summary>Whether it is a Go program its AppHost runs: Aspire's Go app, run by go or by Delve.</summary>
    public bool IsGoProgram => AspireJson.String(Data, "resourceType") is "GoApp" || AspireJson.String(Data, "resourceTypeDisplayName") is "Go"
        || AspireJson.Properties(Data, "properties").Any(property => property.Name == "executable.path" && property.Value.ValueKind == JsonValueKind.String
            && Path.GetFileNameWithoutExtension(property.Value.GetString()) is "go" or "dlv");

    /// <summary>Whether it is a parameter that runs with no value, as one made optional and left unset does: what uses it
    /// gets none. A value its AppHost masks, or one the CLI's snapshot leaves out, is still a value.</summary>
    public bool IsUnsetParameter => AspireJson.String(Data, "resourceType") == "Parameter" && State == AspireStates.Running
        && AspireJson.Properties(Data, "properties").All(property => property.Name != "Value");

    /// <summary>Whether the AppHost hides the resource: false when it says nothing of it, as the CLI's snapshot of one it
    /// shows need not.</summary>
    public bool IsHidden => JsonMembers.Bool(Data, "isHidden") == true;

    public IReadOnlyList<AspireResourceCommand> Commands => AspireJson.Properties(Data, "commands")
        .Select(p => new AspireResourceCommand(p.Name, p.Value)).ToArray();

    /// <summary>Its name, its state and its health in Passenger's words, as its row's tip says them.</summary>
    public Words Said => AspireWords.ResourceTip(Words.Verbatim(DisplayName), AspireStates.Said(State),
        HealthStatus is { } health ? ToolWindows.HealthStates.Said(health) : AspireWords.NoHealthReport);

    public override string ToString() => Said.Shown;
}

public sealed class AspireResourceCommand(string name, JsonElement data)
{
    public string Name { get; } = name;
    public JsonElement Data { get; } = data;
    public string DisplayName => AspireJson.String(Data, "displayName") ?? Name;
    public string? Description => AspireJson.String(Data, "description");
    public bool Hidden => AspireJson.String(Data, "state") is "Hidden" || AspireJson.String(Data, "visibility") is "Hidden";
    public bool Enabled => AspireJson.String(Data, "state") is null or "Enabled"
        && AspireJson.String(Data, "visibility") is not "Hidden";
    public bool HasArguments => AspireJson.Array(Data, "argumentInputs").Count > 0;
    public override string ToString() => DisplayName;
}

public sealed record AspireConsoleLog(string ResourceName, string Content, bool IsError, string? Timestamp, int? LineNumber = null);

/// <summary>A log as its reader wrote it, its credentials masked (<see cref="AspireRecords"/>): its bytes, read as JSON when
/// first asked for (most logs a view follows are never shown), and the names it was written with.</summary>
public sealed class AspireStructuredLog(ReadOnlyMemory<byte> json, string? resourceName, string? serviceName)
{
    private StrongBox<JsonElement>? data;

    /// <summary>The log's JSON as written.</summary>
    public ReadOnlyMemory<byte> Json { get; } = json;

    public JsonElement Data => (data ??= new StrongBox<JsonElement>(Parsed(Json))).Value;

    /// <summary>Its place in the order its reader heard the logs (from 1), given once off the UI thread, which the Telemetry
    /// view keys its row by; 0 for a log read otherwise (the CLI's).</summary>
    public long Sequence { get; init; }

    /// <summary>The resource that logged it.</summary>
    public string? ResourceName { get; } = resourceName;

    /// <summary>The service that logged it, by its name alone (no instance), as <see cref="ResourceName"/> begins.</summary>
    public string? ServiceName { get; } = serviceName;
    public string Message => AspireJson.String(Data, "message") ?? string.Empty;
    public string? TraceId => AspireJson.String(Data, "traceId");
    public string? SpanId => AspireJson.String(Data, "spanId");
    public override string ToString() => $"{AspireJson.String(Data, "severity")} · {ResourceName} · {Message}";

    /// <summary>A record's JSON as an element of its own.</summary>
    internal static JsonElement Parsed(ReadOnlyMemory<byte> json)
    {
        Utf8JsonReader reader = new(json.Span);
        return JsonElement.ParseValue(ref reader);
    }
}

/// <summary>What one envelope of a followed log stream changed of the logs its reader keeps: those it added and those the
/// bounds evicted, each oldest first (an evicted log may be one it added).</summary>
public sealed record AspireLogBatch(IReadOnlyList<AspireStructuredLog> Added, IReadOnlyList<AspireStructuredLog> Evicted);

/// <summary>A span as its reader wrote it, its credentials masked (<see cref="AspireRecords"/>): its bytes, read as JSON when
/// first asked for, and the ids, source and service it was written with, which a trace's tree reads for every span, with a
/// root's name.</summary>
public sealed class AspireSpan(ReadOnlyMemory<byte> json, string spanId, string? parentSpanId, string? name, string? source, string? service)
{
    private StrongBox<JsonElement>? data;

    /// <summary>The span's JSON as written.</summary>
    public ReadOnlyMemory<byte> Json { get; } = json;

    public JsonElement Data => (data ??= new StrongBox<JsonElement>(AspireStructuredLog.Parsed(Json))).Value;
    public string SpanId { get; } = spanId;
    public string? ParentSpanId { get; } = parentSpanId;

    /// <summary>What the span is of, as its trace is titled after its root's: a root's given, any other's read when asked.</summary>
    public string? Name => ParentSpanId is null ? name : AspireJson.String(Data, "name");
    public string? Source { get; } = source;

    /// <summary>The activity source it was started from, by its name; null where the dashboard says none.</summary>
    internal string? ActivitySource { get; init; }

    /// <summary>The service whose span it is, by its name alone (no instance), as <see cref="Source"/> begins.</summary>
    public string? Service { get; } = service;
    public override string ToString() => $"{Source} · {Name} · {AspireJson.Duration(Data)} · {AspireJson.String(Data, "status")}";
}

public sealed class AspireTrace(JsonElement data, IReadOnlyList<AspireSpan> spans)
{
    private string? traceId;

    public JsonElement Data { get; } = data;
    public IReadOnlyList<AspireSpan> Spans { get; } = spans;

    /// <summary>How many of its later spans were let go, the trace being larger than is kept of one.</summary>
    public int LeftOut { get; init; }

    public string TraceId => traceId ??= AspireJson.RequiredString(Data, "traceId");
    public override string ToString() => $"{AspireJson.String(Data, "title") ?? TraceId} · {AspireJson.Duration(Data)}{(AspireJson.Boolean(Data, "hasError") ? " · Error" : string.Empty)}";
}

internal static class AspireJson
{
    public static JsonElement Object(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new AspireDataException(AspireWords.JsonNotObject);
        }
        return value;
    }

    public static string RequiredString(JsonElement value, string name) => String(value, name) is { Length: > 0 } text
        ? text : throw new AspireDataException(AspireWords.JsonFieldMissing(name));

    public static string? String(JsonElement value, string name)
    {
        if (JsonMembers.Value(Object(value), name) is not { ValueKind: not JsonValueKind.Null } field)
        {
            return null;
        }
        return field.ValueKind == JsonValueKind.String ? field.GetString()
            : throw new AspireDataException(AspireWords.JsonFieldKind(name, "string"));
    }

    public static bool Boolean(JsonElement value, string name)
    {
        if (JsonMembers.Value(Object(value), name) is not { } field)
        {
            throw new AspireDataException(AspireWords.JsonFieldMissing(name));
        }
        return field.ValueKind is JsonValueKind.True or JsonValueKind.False ? field.GetBoolean()
            : throw new AspireDataException(AspireWords.JsonFieldKind(name, "boolean"));
    }

    public static double Number(JsonElement value, string name) => JsonMembers.Value(Object(value), name) is { } field
        && field.ValueKind == JsonValueKind.Number && field.TryGetDouble(out double number) && double.IsFinite(number)
        ? number : throw new AspireDataException(AspireWords.JsonFieldKind(name, "number"));

    public static string Duration(JsonElement value) => DurationMs(value) is { } milliseconds ? $"{Numbers.Said(milliseconds, 3)} ms" : "Duration unavailable";

    /// <summary>How long a trace or span took, in milliseconds, as its record's durationMs says; null where it says none.</summary>
    public static double? DurationMs(JsonElement value) => JsonMembers.Value(Object(value), "durationMs") is not { } duration
        || duration.ValueKind == JsonValueKind.Null ? null : Number(value, "durationMs");

    public static IReadOnlyList<JsonElement> Array(JsonElement value, string? name = null, bool required = false)
    {
        if (name is not null)
        {
            if (JsonMembers.Value(Object(value), name) is not { ValueKind: not JsonValueKind.Null } field)
            {
                return required ? throw new AspireDataException(AspireWords.JsonFieldMissing(name)) : [];
            }
            value = field;
        }
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new AspireDataException(name is null ? AspireWords.JsonRootNotArray : AspireWords.JsonFieldKind(name, "array"));
        }
        return value.EnumerateArray().ToArray();
    }

    public static IEnumerable<JsonProperty> Properties(JsonElement value, string name)
    {
        if (JsonMembers.Value(Object(value), name) is not { ValueKind: not JsonValueKind.Null } field)
        {
            return [];
        }
        return Object(field).EnumerateObject();
    }
}
