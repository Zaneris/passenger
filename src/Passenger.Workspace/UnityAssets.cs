namespace Passenger.Workspace;

/// <summary>A place in an asset's text naming a script or one of its members: the asset's path, where it starts and how long.</summary>
public readonly record struct UnityUse(string Path, int Start, int Length);

/// <summary>A Unity project's text-serialized assets by path and the guids its .meta files give its files, as read at one
/// moment, and what they say of a script: the objects running it (by its .meta's guid), the fields they store and the
/// UnityEvent calls naming its methods, a prefab instance's changes followed into the prefab (and the prefabs that prefab
/// instances) to the object they change. Pure.</summary>
public sealed class UnityAssets(string folder, IReadOnlyDictionary<string, UnityAssetFile> files, IReadOnlyDictionary<string, string> metas,
    IReadOnlyDictionary<string, string> pathsByGuid, IReadOnlyDictionary<string, string> settings)
{
    private UnityProjectNames? names;
    /// <summary>How many prefabs deep an object is followed, past which a prefab instancing itself is taken for none.</summary>
    private const int Deepest = 16;

    public string Folder => folder;

    public IReadOnlyDictionary<string, UnityAssetFile> Files => files;

    /// <summary>What the project defines that its scripts name by strings, from its settings and actions assets as read
    /// (<paramref name="settings"/>, each text by its path).</summary>
    public UnityProjectNames Names => names ??= UnityProjectNames.Read(settings.GetValueOrDefault(Path.Combine(folder, UnityProjectNames.TagManager)),
        settings.GetValueOrDefault(Path.Combine(folder, UnityProjectNames.BuildSettings)), settings.GetValueOrDefault(Path.Combine(folder, UnityProjectNames.InputManager)),
        [.. settings.Where(s => s.Key.EndsWith(UnityProjectNames.ActionsExtension, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Value)]);

    /// <summary>The file a guid is of; null for one no .meta of the project gives.</summary>
    public string? PathOf(string guid) => pathsByGuid.GetValueOrDefault(guid);

    /// <summary>The guid a file's .meta gives it; null for none.</summary>
    public string? GuidOf(string path) => metas.GetValueOrDefault(path + ".meta");

    /// <summary>The object a reference names from an asset: in the asset itself, or in the asset its guid is of, an object a
    /// prefab instance there brings in followed into its prefab; null for one not read.</summary>
    public (string Path, UnityObject Object)? Resolve(string path, UnityReference reference) =>
        Resolve(reference.Guid is { } guid ? PathOf(guid) : path, reference.FileId, 0);

    private (string Path, UnityObject Object)? Resolve(string? path, long fileId, int depth)
    {
        if (path is null || depth > Deepest || !files.TryGetValue(path, out UnityAssetFile? file))
        {
            return null;
        }
        if (file.Find(fileId) is { } found)
        {
            return (path, found);
        }
        foreach (UnityObject instance in file.Objects.Where(o => o.ClassId == UnityAssetFile.PrefabInstanceClass && o.SourcePrefab?.Guid is not null))
        {
            if (Resolve(PathOf(instance.SourcePrefab!.Value.Guid!), UnityAssetFile.InstancedId(instance.FileId, fileId), depth + 1) is { } brought)
            {
                return brought;
            }
        }
        return null;
    }

    /// <summary>The guid of the script an object of an asset runs: its own m_Script's, or for a stub of an object a prefab
    /// instance brings in, its object's in the prefab; null for an object running none.</summary>
    public string? ScriptOf(string path, UnityObject read)
    {
        for (int depth = 0; depth <= Deepest; depth++)
        {
            if (read.Script is { Guid: { } guid })
            {
                return guid;
            }
            if (read.Source is not { Guid: not null } source || Resolve(path, source) is not ({ } into, { } brought))
            {
                return null;
            }
            (path, read) = (into, brought);
        }
        return null;
    }

    /// <summary>Each object of the assets running a script (by its guid), where its m_Script names it.</summary>
    public IEnumerable<UnityUse> ScriptUses(string guid)
    {
        foreach ((string path, UnityAssetFile file) in Ordered())
        {
            foreach (UnityObject read in file.Objects)
            {
                if (read.Script is { Guid: { } named, GuidStart: >= 0 } script && string.Equals(named, guid, StringComparison.OrdinalIgnoreCase))
                {
                    yield return new UnityUse(path, script.GuidStart, guid.Length);
                }
            }
        }
    }

    /// <summary>Each place the assets store a script's field (by the script's guid): its key on each object running the
    /// script, and the start of each prefab instance's change of it (<c>speed</c>, <c>words.Array.size</c>) on such an object.</summary>
    public IEnumerable<UnityUse> FieldUses(string guid, string field)
    {
        foreach ((string path, UnityAssetFile file) in Ordered())
        {
            foreach (UnityObject read in file.Objects)
            {
                if (read.Fields.Count > 0 && read.Fields.Any(f => f.Name == field) && string.Equals(ScriptOf(path, read), guid, StringComparison.OrdinalIgnoreCase))
                {
                    yield return new UnityUse(path, read.Fields.First(f => f.Name == field).Start, field.Length);
                }
                foreach (UnityModification change in read.Modifications)
                {
                    if (FirstPart(change.Path) == field && Resolve(path, change.Target) is ({ } into, { } changed) && string.Equals(ScriptOf(into, changed), guid, StringComparison.OrdinalIgnoreCase))
                    {
                        yield return new UnityUse(path, change.PathStart, field.Length);
                    }
                }
            }
        }
    }

    /// <summary>Each UnityEvent call the assets store naming a script's method (by the script's guid): one whose target
    /// runs the script, or names no object of the asset and was written for the script's class (<paramref name="typeName"/>,
    /// its full name).</summary>
    public IEnumerable<UnityUse> MethodUses(string guid, string typeName, string method)
    {
        foreach ((string path, UnityAssetFile file) in Ordered())
        {
            foreach (UnityObject read in file.Objects)
            {
                foreach (UnityCall call in read.Calls)
                {
                    if (call.Method != method)
                    {
                        continue;
                    }
                    bool runs = file.Find(call.Target) is { } target ? string.Equals(ScriptOf(path, target), guid, StringComparison.OrdinalIgnoreCase)
                        : TypeOf(call.TypeName) == typeName;
                    if (runs)
                    {
                        yield return new UnityUse(path, call.MethodStart, method.Length);
                    }
                }
            }
        }
    }

    /// <summary>The type an assembly-qualified name Unity writes names (<c>Game.Mover, Assembly-CSharp</c> to <c>Game.Mover</c>).</summary>
    public static string? TypeOf(string? qualified) => qualified is null ? null : qualified.Split(',')[0].Trim();

    /// <summary>A property path's first part, the field it starts in.</summary>
    private static string FirstPart(string path) => path.IndexOf('.') is >= 0 and int dot ? path[..dot] : path;

    private IEnumerable<KeyValuePair<string, UnityAssetFile>> Ordered() => files.OrderBy(f => f.Key, StringComparer.Ordinal);
}
