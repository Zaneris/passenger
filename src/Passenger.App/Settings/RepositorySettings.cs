using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Settings;

/// <summary>A repository's settings, in its .passenger's settings.json, by the names the person's settings.json gives them:
/// kept as written, whatever they are, so a hand edit or a later build's stays.</summary>
public sealed record RepositorySettingsState : IStateDocument<RepositorySettingsState>
{
    /// <summary>The file's members but its version.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement> Values { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public RepositorySettingsState Clamped() => this with { Values = (Values ?? []).Where(v => v.Key != "version").ToDictionary(StringComparer.Ordinal) };
}

/// <summary>The settings of the repository a window's folder is in (the top of the innermost work tree holding it), read
/// once the folder is trusted, and followed as its file changes: those it may set (<see cref="AppSettings.ByRepository"/>)
/// put over the person's own in the window, an object's entry by entry; one it may not passed over and said once. Only a
/// window on the person's own state writes it (<see cref="Writes"/>). A UI-thread object of its window.</summary>
public sealed class RepositorySettings : IDisposable
{
    /// <summary>The file in a .passenger.</summary>
    public const string FileName = "settings.json";

    private readonly StateDocument<RepositorySettingsState> document;
    private readonly FollowedDocument<RepositorySettingsState> followed;
    private readonly KeptPaths where;

    private RepositorySettings(KeptPaths where, bool writes)
    {
        this.where = where;
        Writes = writes;
        File = Path.Join(Top, PassengerFolder.Name, FileName);
        document = new StateDocument<RepositorySettingsState>(File, gone: () => where.Gone, unwritten: !writes, repositorys: true);
        followed = new(document, "Repository settings");
        followed.Changed += (_, e) => Changed?.Invoke(this, e);
    }

    /// <summary>The repository settings of a trusted folder, read off the window's thread; null for one not trusted.</summary>
    public static async Task<RepositorySettings?> OpenAsync(string folder, bool writes)
    {
        UiThread.Check();
        if (!WorkspaceTrust.Trusts(folder))
        {
            return null;
        }
        KeptPaths where = await BackgroundWork.Run(() => new KeptPaths(PassengerFolder.TopOf(folder)));
        RepositorySettings settings = new(where, writes);
        await settings.document.ValueAsync();
        return settings;
    }

    /// <summary>The top of the work tree whose .passenger holds the file.</summary>
    public string Top => where.Top;

    /// <summary>The file, there or not yet.</summary>
    public string File { get; }

    /// <summary>Whether this window writes the file: one on the person's own state.</summary>
    public bool Writes { get; }

    /// <summary>The file changed, by this window or another program.</summary>
    public event EventHandler? Changed;

    /// <summary>The members the file sets, as written; without solution-wide analysis in a Passenger that answers about a
    /// worktree (<see cref="Mcp.McpProxy.Worktree"/>), which begins it only as an agent asks for the solution's problems.</summary>
    public IReadOnlyDictionary<string, JsonElement> Values => Mcp.McpProxy.Worktree is null ? Named(document.Value.Values)
        : Named(document.Value.Values).Where(v => AppSettings.PropertyNamed(v.Key) != nameof(AppSettings.SolutionWideAnalysis)).ToDictionary(StringComparer.Ordinal);

    /// <summary>The members by the names settings have now, the file left as written: XAML's own choice of applying a save is
    /// C#'s too, and as a repository writes only what it means, off where either is.</summary>
    public static IReadOnlyDictionary<string, JsonElement> Named(IReadOnlyDictionary<string, JsonElement> written)
    {
        if (!written.TryGetValue(AppSettings.FormerXamlOnSave, out JsonElement xaml))
        {
            return written;
        }
        string both = StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(AppSettings.HotReloadOnSave));
        Dictionary<string, JsonElement> named = written.Where(v => v.Key != AppSettings.FormerXamlOnSave).ToDictionary(StringComparer.Ordinal);
        named[both] = named.TryGetValue(both, out JsonElement code) && code.ValueKind == JsonValueKind.False ? code : xaml;
        return named;
    }

    /// <summary>The person's settings with those the repository may set put over them, each object's entries one by one; the
    /// file's members a repository may not set are said once (<see cref="StateFile.Refused"/>), and a value that can't be used
    /// leaves the person's own (<see cref="StateFile.Over"/>).</summary>
    public AppSettings Over(AppSettings persons)
    {
        List<Words> refused = [];
        List<KeyValuePair<string, JsonNode?>> given = [];
        foreach ((string member, JsonElement value) in Values)
        {
            string? property = AppSettings.PropertyNamed(member);
            if (property is null)
            {
                continue;
            }
            if (AppSettings.NotTheRepositorys(property, member) is { } why)
            {
                refused.Add(why);
                continue;
            }
            given.Add(new(member, JsonNode.Parse(value.GetRawText())));
        }
        StateFile.Refused(File, refused);
        return StateFile.Over(File, persons, given).Clamped();
    }

    /// <summary>What the file sets of a member at a path from its top ("xamlFormat.attributeStyle"), as a person reads it
    /// beside what an .editorconfig sets: "./.passenger/settings.json sets reformatOnSave = true"; null where it sets none.</summary>
    public Words? Said(string path, string folder)
    {
        string[] names = path.Split('.');
        if (!Values.TryGetValue(names[0], out JsonElement value))
        {
            return null;
        }
        foreach (string name in names.Skip(1))
        {
            if (JsonMembers.Value(value, name) is not { } member)
            {
                return null;
            }
            value = member;
        }
        return SaysOf(path, value.GetRawText(), folder);
    }

    /// <summary>What the file says of a member at a path set to a value written as JSON, as <see cref="Said"/> words it: a
    /// value Settings has yet to write there.</summary>
    public Words SaysOf(string path, string value, string folder) => SettingsWords.RepositorySets(file: WayFrom(folder), setting: path, value: value);

    /// <summary>The file by its way from a folder, as a row says what it sets: ./.passenger/settings.json.</summary>
    public string WayFrom(string folder) => PathNames.Route(File, folder) is var way && way.StartsWith("..", StringComparison.Ordinal) ? way : "./" + way;

    /// <summary>Whether the file sets a key: a member, or an object's entry ("xamlFormat.attributeStyle").</summary>
    public bool Sets(string key)
    {
        string[] names = key.Split('.', 2);
        return Values.TryGetValue(names[0], out JsonElement value) && (names.Length == 1 || JsonMembers.Value(value, names[1]) is not null);
    }

    /// <summary>What the file sets of what a change of the settings in force changes, each a member or an object's entry by its
    /// path from the top: changed in the person's own, it would stay as the file has it.</summary>
    public IReadOnlyList<string> Held(AppSettings from, AppSettings to)
    {
        KeyValuePair<string, JsonElement>[] set = [.. Values.Where(v => AppSettings.PropertyNamed(v.Key) is { } property && AppSettings.ByRepository.Contains(property))];
        if (set.Length == 0)
        {
            return [];
        }
        JsonNode was = JsonSerializer.SerializeToNode(from, StateFile.Options)!, asked = JsonSerializer.SerializeToNode(to, StateFile.Options)!;
        return [.. set.SelectMany(v => v.Value.ValueKind == JsonValueKind.Object ? v.Value.EnumerateObject().Select(entry => (Path: $"{v.Key}.{entry.Name}", Was: was[v.Key]?[entry.Name], Asked: asked[v.Key]?[entry.Name]))
            : [(Path: v.Key, Was: was[v.Key], Asked: asked[v.Key])]).Where(each => !JsonNode.DeepEquals(each.Was, each.Asked)).Select(each => each.Path)];
    }

    /// <summary>Settings with members changed, each a member or an object's entry at its path from the top.</summary>
    public static AppSettings With(AppSettings settings, IReadOnlyDictionary<string, JsonNode?> changed)
    {
        if (changed.Count == 0)
        {
            return settings;
        }
        JsonObject values = (JsonObject)JsonSerializer.SerializeToNode(settings, StateFile.Options)!;
        Put(values, changed);
        return values.Deserialize<AppSettings>(StateFile.Options)!;
    }

    private static void Put(JsonObject values, IReadOnlyDictionary<string, JsonNode?> changed)
    {
        foreach ((string path, JsonNode? set) in changed)
        {
            string[] names = path.Split('.', 2);
            if (names.Length == 1)
            {
                values[path] = set?.DeepClone();
            }
            else
            {
                if (values[names[0]] is not JsonObject held)
                {
                    held = [];
                    values[names[0]] = held;
                }
                held[names[1]] = set?.DeepClone();
            }
        }
    }

    /// <summary>Puts the members changed (each a member, or an object's entry, at its path from the top) over the file as it
    /// is, and takes those <paramref name="removed"/> out of it (an object left empty with them), its .passenger made with its
    /// .gitignore first.</summary>
    public async Task WriteAsync(IReadOnlyDictionary<string, JsonNode?> changed, IReadOnlyCollection<string>? removed = null)
    {
        UiThread.Check();
        removed ??= [];
        if (!Writes || (changed.Count == 0 && !removed.Any(Sets)))
        {
            return;
        }
        if (!await BackgroundWork.Run(Make))
        {
            return;
        }
        // As the file has them, one Values leaves out too.
        JsonObject values = new(document.Value.Values.Select(v => KeyValuePair.Create(v.Key, JsonNode.Parse(v.Value.GetRawText()))));
        Put(values, changed);
        foreach (string[] names in removed.Select(key => key.Split('.', 2)))
        {
            if (names.Length == 1)
            {
                values.Remove(names[0]);
            }
            else if (values[names[0]] is JsonObject held && held.Remove(names[1]) && held.Count == 0)
            {
                values.Remove(names[0]);
            }
        }
        document.Set(document.Value with { Values = values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value), StringComparer.Ordinal) });
        Changed?.Invoke(this, EventArgs.Empty);

        bool Make()
        {
            if (where.Gone)
            {
                return false;
            }
            PassengerFolder.Make(Top);
            return true;
        }
    }

    /// <summary>Looks again whether the file moved since it was last read, as a window comes in front.</summary>
    public void LookAgain() => followed.LookAgain();

    public void Dispose() => followed.Dispose();
}
