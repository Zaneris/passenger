using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Passenger.Core;

/// <summary>A build's runtime configuration, as the runtimeconfig.json beside its assembly gives it: the target framework
/// it was built for (net10.0), the shared frameworks it runs on with their versions (its one framework, its several, or
/// those a self-contained build carries), and its configProperties as text, the form .NET's host gives the runtime them
/// in, which Passenger's helper host gives a helper. Another program's JSON, read leniently (comments and trailing commas
/// taken), with the properties of the development one a Debug build may write beside it (.runtimeconfig.dev.json) over it,
/// as .NET's host lays them: .NET 11's SDK turns startup hooks back on there. Read off the window's thread.</summary>
public sealed record RuntimeConfig(string? TargetFramework, IReadOnlyList<(string Name, string? Version)> Frameworks, IReadOnlyDictionary<string, string> Properties)
{
    /// <summary>Whether the build carries its runtime (its frameworks those it includes), so no installation's is taken.</summary>
    public bool SelfContained { get; init; }

    /// <summary>How the host rolls forward to a later framework than it names (Major, LatestPatch), as written; null for its default.</summary>
    public string? RollForward { get; init; }

    /// <summary>JSON's writing of a value that is no string, number or switch: on one line, its text unescaped.</summary>
    private static readonly JsonWriterOptions OneLine = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The configuration of a built assembly (an app's dll or apphost, the SDK's dotnet.dll); null for one with
    /// none, or one that does not read.</summary>
    public static RuntimeConfig? Read(string assembly) => ReadFile(FileOf(assembly));

    /// <summary>The configuration an assembly runs on, started by <paramref name="host"/>'s words, those a <c>dotnet</c> takes
    /// before it: the one its <c>--runtimeconfig</c> names, else its own (<see cref="Read"/>).</summary>
    public static RuntimeConfig? OfRun(string assembly, IEnumerable<string> host) =>
        ReadFile(host.TakeWhile(word => !word.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).SkipWhile(word => word != "--runtimeconfig").ElementAtOrDefault(1) ?? FileOf(assembly));

    /// <summary>The configuration at <paramref name="path"/>, the development one beside it laid over it.</summary>
    private static RuntimeConfig? ReadFile(string path)
    {
        if (ReadAlone(path) is not { } config)
        {
            return null;
        }
        if (ReadAlone(DevelopmentOf(path)) is not { Properties.Count: > 0 } development)
        {
            return config;
        }
        Dictionary<string, string> properties = new(config.Properties, StringComparer.Ordinal);
        foreach ((string name, string value) in development.Properties)
        {
            properties[name] = value;
        }
        return config with { Properties = properties };
    }

    private static RuntimeConfig? ReadAlone(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            using JsonDocument read = JsonDocument.Parse(stream, LenientJson.Document);
            JsonElement? options = JsonMembers.Object(read.RootElement, "runtimeOptions");
            List<JsonElement> named = [.. JsonMembers.Items(options, "frameworks"), .. JsonMembers.Items(options, "includedFrameworks")];
            if (JsonMembers.Object(options, "framework") is { } one)
            {
                named.Insert(0, one);
            }
            List<(string Name, string? Version)> frameworks = [];
            foreach (JsonElement framework in named)
            {
                if (JsonMembers.Text(framework, "name") is { Length: > 0 } name)
                {
                    frameworks.Add((name, JsonMembers.Text(framework, "version")));
                }
            }
            Dictionary<string, string> properties = new(StringComparer.Ordinal);
            foreach (JsonProperty property in JsonMembers.Properties(options, "configProperties"))
            {
                properties[property.Name] = Given(property.Value);
            }
            return new RuntimeConfig(JsonMembers.Text(options, "tfm"), frameworks, properties)
            {
                SelfContained = JsonMembers.Items(options, "includedFrameworks").Count > 0,
                RollForward = JsonMembers.Text(options, "rollForward"),
            };
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>A property's value as the host gives it: a string's text, true or false, a number as written, and anything
    /// else (an object, a list, null) as its JSON on one line.</summary>
    private static string Given(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                return value.GetString()!;
            case JsonValueKind.True:
                return "true";
            case JsonValueKind.False:
                return "false";
            case JsonValueKind.Number:
                return value.GetRawText();
            default:
                ArrayBufferWriter<byte> written = new();
                using (Utf8JsonWriter writer = new(written, OneLine))
                {
                    value.WriteTo(writer);
                }
                return Encoding.UTF8.GetString(written.WrittenSpan);
        }
    }

    /// <summary>Whether it runs on the Windows desktop's shared framework: a WPF or Windows Forms app's.</summary>
    public bool OnWindowsDesktop => Frameworks.Any(f => FrameworkNames.IsWindowsDesktop(f.Name));

    /// <summary>The version of a shared framework it runs on (Microsoft.NETCore.App's 10.0.0); null for one it does not.</summary>
    public string? VersionOf(string framework) =>
        Frameworks.FirstOrDefault(f => f.Name.Equals(framework, StringComparison.OrdinalIgnoreCase)).Version;

    /// <summary>A switch its configProperties set (System.StartupHookProvider.IsSupported), true or false in any letter
    /// case, as JSON's or as text; null for one they do not set.</summary>
    public bool? Switch(string name) => Properties.TryGetValue(name, out string? value) && bool.TryParse(value, out bool on) ? on : null;

    /// <summary>The runtimeconfig.json of a built assembly with each of <paramref name="switches"/> its build turns off turned
    /// on, and the rest as the build wrote it, for a program Passenger starts for what it does itself (the development one
    /// goes beside it, <see cref="DevelopmentOf"/>); null where the build turns none of them off, or has no configuration
    /// that reads.</summary>
    public static byte[]? TurnedOn(string assembly, IReadOnlyList<string> switches)
    {
        if (Read(assembly) is not { } config || switches.Where(name => config.Switch(name) == false).ToList() is not { Count: > 0 } off)
        {
            return null;
        }
        try
        {
            JsonNode? root = JsonNode.Parse(File.ReadAllText(FileOf(assembly)), documentOptions: LenientJson.Document);
            JsonNode properties = root!["runtimeOptions"]!["configProperties"]!;
            foreach (string name in off)
            {
                properties[name] = true;
            }
            return Encoding.UTF8.GetBytes(root.ToJsonString());
        }
        // ArgumentException: a name written twice, which a JsonNode refuses.
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Where a built program's runtime configuration is, named as its assembly: an apphost has no extension but
    /// Windows' .exe, whatever dots its name holds.</summary>
    public static string FileOf(string program) =>
        (Path.GetExtension(program).ToUpperInvariant() is ".DLL" or ".EXE" ? program[..^4] : program) + ".runtimeconfig.json";

    /// <summary>The development configuration .NET's host reads beside <paramref name="path"/>.</summary>
    public static string DevelopmentOf(string path) => Path.ChangeExtension(path, ".dev.json");
}
