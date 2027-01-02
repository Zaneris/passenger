using System.Text.Json.Nodes;
using Passenger.App.Containers;
using Passenger.App.State;

namespace Passenger.App.Run;

/// <summary>The values of a folder's run configurations' secret environment variables (a name <see cref="ContainerSecrets.Secret"/>
/// reads as one), kept in the person's state folder where the configurations are kept in the folder's .passenger, so none
/// reaches a file a team may share: there each keeps its variable with an empty value, which the kept value fills again as
/// it is read. By where each was: a configuration's own variables, a part's of a run of several parts, a change's to a
/// generated one.</summary>
public sealed record RunSecretsState : IStateDocument<RunSecretsState>
{
    public Dictionary<string, Dictionary<string, string>> Values { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public RunSecretsState Clamped() => this with
    {
        Values = (Values ?? []).Where(v => v.Key.Length > 0 && v.Value is not null)
            .ToDictionary(v => v.Key, v => v.Value.Where(e => e.Key.Length > 0 && e.Value is { Length: > 0 }).ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal), StringComparer.Ordinal),
    };

    /// <summary>A folder's configurations as its .passenger keeps them, each secret value taken out, and those values.</summary>
    public static (RunConfigurationsState Shared, RunSecretsState Secrets) Split(RunConfigurationsState state)
    {
        Dictionary<string, Dictionary<string, string>> taken = new(StringComparer.Ordinal);
        RunConfigurationsState shared = state with
        {
            Configurations = [.. state.Configurations.Select(c => c with
            {
                Environment = Out(c.Environment, OwnKey(c.Name), taken),
                Starts = [.. c.Starts.Select((s, at) => s with { Environment = Out(s.Environment, PartKey(c.Name, at), taken) })],
            })],
            Edits = state.Edits.ToDictionary(e => e.Key, e => EditOut(e.Value, EditKey(e.Key), taken), StringComparer.OrdinalIgnoreCase),
        };
        return (shared, new RunSecretsState { Values = taken });
    }

    /// <summary>A folder's configurations as read from its .passenger, each secret value kept apart put back by its
    /// configuration's name alone, whatever it runs by now: whoever can change that can change the code it runs too.</summary>
    public RunConfigurationsState Into(RunConfigurationsState shared) => Values.Count == 0 ? shared : shared with
    {
        Configurations = [.. shared.Configurations.Select(c => c with
        {
            Environment = In(c.Environment, OwnKey(c.Name)),
            Starts = [.. c.Starts.Select((s, at) => s with { Environment = In(s.Environment, PartKey(c.Name, at)) })],
        })],
        Edits = shared.Edits.ToDictionary(e => e.Key, e => EditIn(e.Value, EditKey(e.Key)), StringComparer.OrdinalIgnoreCase),
    };

    /// <summary>The values with those of each configuration <paramref name="renamed"/> (its name, then its new one) kept under
    /// its new name too.</summary>
    public RunSecretsState Following(IReadOnlyDictionary<string, string> renamed)
    {
        Dictionary<string, Dictionary<string, string>> values = new(Values, StringComparer.Ordinal);
        foreach ((string key, Dictionary<string, string> kept) in Values)
        {
            foreach ((string from, string to) in renamed)
            {
                if (key == OwnKey(from))
                {
                    values[OwnKey(to)] = kept;
                }
                else if (key.StartsWith("part:", StringComparison.Ordinal) && key.EndsWith(":" + from, StringComparison.Ordinal))
                {
                    values[key[..^from.Length] + to] = kept;
                }
            }
        }
        return this with { Values = values };
    }

    private static string OwnKey(string name) => "configuration:" + name;

    private static string PartKey(string name, int at) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"part:{at}:{name}");

    private static string EditKey(string name) => "change:" + name;

    /// <summary>The member a change keeps its environment under.</summary>
    private static string EnvironmentMember => StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(RunConfiguration.Environment));

    /// <summary>Variables with each secret value emptied, the values taken under <paramref name="key"/>.</summary>
    private static Dictionary<string, string> Out(Dictionary<string, string> environment, string key, Dictionary<string, Dictionary<string, string>> taken)
    {
        Dictionary<string, string> secret = environment.Where(e => e.Value.Length > 0 && ContainerSecrets.Secret(e.Key)).ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
        if (secret.Count == 0)
        {
            return environment;
        }
        taken[key] = secret;
        return environment.ToDictionary(e => e.Key, e => secret.ContainsKey(e.Key) ? string.Empty : e.Value);
    }

    /// <summary>Variables with each emptied secret value kept under <paramref name="key"/> put back.</summary>
    private Dictionary<string, string> In(Dictionary<string, string> environment, string key) =>
        Values.TryGetValue(key, out Dictionary<string, string>? secret)
            ? environment.ToDictionary(e => e.Key, e => e.Value.Length == 0 && secret.TryGetValue(e.Key, out string? value) ? value : e.Value)
            : environment;

    private static JsonNode? EditOut(JsonNode? edit, string key, Dictionary<string, Dictionary<string, string>> taken) =>
        edit is JsonObject change && change[EnvironmentMember] is JsonObject variables
            && Out(Texts(variables), key, taken) is { } shared && taken.ContainsKey(key)
            ? Changed(change, shared) : edit;

    private JsonNode? EditIn(JsonNode? edit, string key) =>
        edit is JsonObject change && change[EnvironmentMember] is JsonObject variables && Values.ContainsKey(key)
            ? Changed(change, In(Texts(variables), key)) : edit;

    /// <summary>A change's variables that are texts.</summary>
    private static Dictionary<string, string> Texts(JsonObject variables) =>
        variables.Where(v => v.Value is JsonValue value && value.TryGetValue(out string? _)).ToDictionary(v => v.Key, v => v.Value!.GetValue<string>(), StringComparer.Ordinal);

    /// <summary>A copy of a change with these variables in place of its texts.</summary>
    private static JsonObject Changed(JsonObject change, Dictionary<string, string> variables)
    {
        JsonObject copy = (JsonObject)change.DeepClone();
        JsonObject written = (JsonObject)copy[EnvironmentMember]!;
        foreach ((string name, string value) in variables)
        {
            written[name] = value;
        }
        return copy;
    }
}
