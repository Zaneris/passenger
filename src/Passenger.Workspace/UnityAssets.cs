namespace Passenger.Workspace;

/// <summary>A place in an asset's text naming a script or one of its members: the asset's path, where it starts and how long.</summary>
public readonly record struct UnityUse(string Path, int Start, int Length);

/// <summary>A script whose objects may store a field or call a method: its .meta's guid, its class's whole name (namespace
/// and name) and the property path the field takes from it (<c>speed</c>, <c>stats.hp</c>, <c>waves.Array.data[].count</c>),
/// or the method's name.</summary>
public readonly record struct UnityScript(string Guid, string Type, string Path);

/// <summary>A Unity project's text-serialized assets by path and the guids its .meta files give its files (and its fetched
/// packages' scripts, <paramref name="packaged"/>), as read at one moment, and what they say of a script: the objects running
/// it (by its .meta's guid), the fields they store, nested ones too, the UnityEvent calls naming its methods (a prefab
/// instance's change of one too) and the animation events of the clips its objects play, a prefab instance's changes
/// followed into the prefab (and the prefabs that prefab instances) to the object they change. Pure.</summary>
public sealed class UnityAssets(string folder, IReadOnlyDictionary<string, UnityAssetFile> files, IReadOnlyDictionary<string, string> metas,
    IReadOnlyDictionary<string, string> pathsByGuid, IReadOnlyDictionary<string, string> settings, IReadOnlyDictionary<string, string>? packaged = null)
{
    private UnityProjectNames? names;
    /// <summary>How many prefabs deep an object is followed, past which a prefab instancing itself is taken for none.</summary>
    private const int Deepest = 16;

    public string Folder => folder;

    /// <summary>The fetched packages' scripts by their guids, as read with these assets.</summary>
    public IReadOnlyDictionary<string, string>? Packaged => packaged;

    public IReadOnlyDictionary<string, UnityAssetFile> Files => files;

    /// <summary>What the project defines that its scripts name by strings, from its settings and actions assets as read
    /// (<paramref name="settings"/>, each text by its path).</summary>
    public UnityProjectNames Names => names ??= UnityProjectNames.Read(settings.GetValueOrDefault(Path.Combine(folder, UnityProjectNames.TagManager)),
        settings.GetValueOrDefault(Path.Combine(folder, UnityProjectNames.BuildSettings)), settings.GetValueOrDefault(Path.Combine(folder, UnityProjectNames.InputManager)),
        [.. settings.Where(s => s.Key.EndsWith(UnityProjectNames.ActionsExtension, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Value)]);

    /// <summary>The file a guid is of, the project's own or a fetched package's script; null for one no .meta gives.</summary>
    public string? PathOf(string guid) => pathsByGuid.GetValueOrDefault(guid) ?? packaged?.GetValueOrDefault(guid);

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

    /// <summary>Each place the assets store a field, by the scripts whose objects store it and its path from each: its key on
    /// each object running one (nested under the keys of the fields holding it), and the part naming it in each prefab
    /// instance's change of it (<c>speed</c>, <c>stats.hp</c>, <c>words.Array.size</c>) on such an object.</summary>
    public IEnumerable<UnityUse> FieldUses(IReadOnlyList<UnityScript> stores)
    {
        HashSet<string> firsts = new(stores.Select(s => FirstPart(s.Path)), StringComparer.Ordinal);
        foreach ((string path, UnityAssetFile file) in Ordered())
        {
            HashSet<int> found = [];
            foreach (UnityObject read in file.Objects)
            {
                if (read.Fields.Count > 0 && read.Fields.Any(f => firsts.Contains(f.Name)) && ScriptOf(path, read) is { } guid
                    && stores.Where(s => Same(s.Guid, guid)).ToList() is { Count: > 0 } running)
                {
                    foreach (UnityScript store in running.Where(s => !s.Path.Contains('.', StringComparison.Ordinal)))
                    {
                        if (read.Fields.FirstOrDefault(f => f.Name == store.Path) is { Name: not null } key && found.Add(key.Start))
                        {
                            yield return new UnityUse(path, key.Start, key.Name.Length);
                        }
                    }
                    if (running.Any(s => s.Path.Contains('.', StringComparison.Ordinal)))
                    {
                        foreach (UnityProperty stored in file.Properties(read))
                        {
                            if (stored.Path.Contains('.', StringComparison.Ordinal) && running.Any(s => s.Path == Pattern(stored.Path)) && found.Add(stored.Start))
                            {
                                yield return new UnityUse(path, stored.Start, stored.Length);
                            }
                        }
                    }
                }
                foreach (UnityModification change in read.Modifications)
                {
                    string changed = Pattern(change.Path);
                    foreach (UnityScript store in stores.Where(s => changed == s.Path || changed.StartsWith(s.Path + ".", StringComparison.Ordinal)))
                    {
                        if (Resolve(path, change.Target) is ({ } into, { } target) && Same(ScriptOf(into, target), store.Guid)
                            && PartOf(change.Path, store.Path.Split('.').Length - 1) is (int at, int length) && found.Add(change.PathStart + at))
                        {
                            yield return new UnityUse(path, change.PathStart + at, length);
                        }
                    }
                }
            }
        }
    }

    /// <summary>Each place the assets name a method of the scripts given (each its guid and class's whole name): a UnityEvent
    /// call whose target runs one, or names no object of the asset and was written for one's class; a prefab instance's change
    /// of a call's method whose call targets one; and an event of an animation clip that a GameObject running one plays.</summary>
    public IEnumerable<UnityUse> MethodUses(IReadOnlyList<UnityScript> scripts, string method)
    {
        HashSet<string> guids = new(scripts.Select(s => s.Guid), StringComparer.OrdinalIgnoreCase);
        HashSet<string> types = new(scripts.Select(s => s.Type), StringComparer.Ordinal);
        foreach ((string path, UnityAssetFile file) in Ordered())
        {
            foreach (UnityObject read in file.Objects)
            {
                foreach (UnityCall call in read.Calls.Where(c => c.Method == method))
                {
                    if (file.Find(call.Target) is { } target ? ScriptOf(path, target) is { } runs && guids.Contains(runs) : TypeOf(call.TypeName) is { } type && types.Contains(type))
                    {
                        yield return new UnityUse(path, call.MethodStart, method.Length);
                    }
                }
                foreach (UnityModification change in read.Modifications.Where(m => m.Value == method && m.ValueStart >= 0 && m.Path.EndsWith(MethodName, StringComparison.Ordinal)))
                {
                    if (CallRuns(path, read, change, guids, types))
                    {
                        yield return new UnityUse(path, change.ValueStart, method.Length);
                    }
                }
                if (read.Events.Count > 0 && read.Events.Any(e => e.Name == method) && PlayingScripts(path).Overlaps(guids))
                {
                    foreach (UnityKey called in read.Events.Where(e => e.Name == method))
                    {
                        yield return new UnityUse(path, called.Start, method.Length);
                    }
                }
            }
        }
    }

    /// <summary>The end of a prefab instance's change of a UnityEvent call's method.</summary>
    private const string MethodName = ".m_MethodName";

    /// <summary>Whether a prefab instance's change of a call's method changes a call to one of the scripts given: the call's
    /// target as the instance changes it, else as its prefab has it, else the type it was written for.</summary>
    public bool CallRuns(string path, UnityObject instance, UnityModification change, IReadOnlySet<string> guids, IReadOnlySet<string> types) =>
        CallTargetOf(path, instance, change) is ({ } into, { } target) ? ScriptOf(into, target) is { } runs && guids.Contains(runs)
        : CallTypeOf(path, instance, change) is { } type && types.Contains(type);

    /// <summary>The object a call a prefab instance changes targets: as the instance changes it, else as its prefab has it.</summary>
    public (string Path, UnityObject Object)? CallTargetOf(string path, UnityObject instance, UnityModification change)
    {
        string call = change.Path[..^MethodName.Length];
        if (instance.Modifications.FirstOrDefault(m => m.Path == call + ".m_Target" && SameTarget(m, change)) is { Reference: { FileId: not 0 } named })
        {
            return Resolve(path, named);
        }
        return HeldBy(path, change, call + ".m_Target") is ({ } into, { } value) && UnityAssetFile.ReferenceIn(value, 0) is { FileId: not 0 } held ? Resolve(into, held) : null;
    }

    /// <summary>The type a call a prefab instance changes was written for, as the instance changes it, else as its prefab has it.</summary>
    private string? CallTypeOf(string path, UnityObject instance, UnityModification change)
    {
        string call = change.Path[..^MethodName.Length];
        return instance.Modifications.FirstOrDefault(m => m.Path == call + ".m_TargetAssemblyTypeName" && SameTarget(m, change)) is { Value: { } changed }
            ? TypeOf(changed)
            : HeldBy(path, change, call + ".m_TargetAssemblyTypeName") is (_, { } value) ? TypeOf(YamlScalars.Read(value)) : null;
    }

    /// <summary>The value an object a prefab instance changes stores at a property path in its prefab, with the prefab's path.</summary>
    private (string Path, string Value)? HeldBy(string path, UnityModification change, string property) =>
        Resolve(path, change.Target) is ({ } into, { } held) && files[into].Properties(held).FirstOrDefault(p => p.Path == property) is { Path: not null } stored
            ? (into, files[into].Text.Substring(stored.ValueStart, stored.ValueLength))
            : null;

    /// <summary>The guids of the scripts on the GameObjects playing an animation clip (an asset's path): through an Animator's
    /// controller (an animator controller, or an override of one, naming the clip, or a controller naming one that does), or
    /// a legacy Animation's clips.</summary>
    public IReadOnlySet<string> PlayingScripts(string clip)
    {
        HashSet<string> scripts = new(StringComparer.OrdinalIgnoreCase);
        if (GuidOf(clip) is not { } guid)
        {
            return scripts;
        }
        HashSet<string> played = new([guid], StringComparer.OrdinalIgnoreCase);
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach ((string path, UnityAssetFile file) in files.Where(f => f.Key.EndsWith(".controller", StringComparison.OrdinalIgnoreCase) || f.Key.EndsWith(".overrideController", StringComparison.OrdinalIgnoreCase)))
            {
                if (GuidOf(path) is { } controller && !played.Contains(controller) && played.Any(p => file.Text.Contains(p, StringComparison.OrdinalIgnoreCase)))
                {
                    grew = played.Add(controller);
                }
            }
        }
        foreach ((string path, UnityAssetFile file) in Ordered())
        {
            foreach (UnityObject player in file.Objects.Where(o => o.Plays.Any(p => p.Guid is { } named && played.Contains(named))))
            {
                foreach (long component in file.Find(player.GameObject)?.Components ?? [])
                {
                    if (file.Find(component) is { } held && ScriptOf(path, held) is { } script)
                    {
                        scripts.Add(script);
                    }
                }
            }
        }
        return scripts;
    }

    /// <summary>A property path with its items' indices taken out (<c>waves.Array.data[]</c>), as a field's paths are given.</summary>
    public static string Pattern(string path)
    {
        int at = path.IndexOf("data[", StringComparison.Ordinal);
        if (at < 0)
        {
            return path;
        }
        System.Text.StringBuilder written = new(path.Length);
        int from = 0;
        for (; at >= 0; at = path.IndexOf("data[", from, StringComparison.Ordinal))
        {
            int close = path.IndexOf(']', at);
            if (close < 0)
            {
                break;
            }
            written.Append(path, from, at + 5 - from);
            from = close;
        }
        return written.Append(path, from, path.Length - from).ToString();
    }

    /// <summary>Where a part of a property path (by its place among the parts) starts in it and how long it is.</summary>
    private static (int At, int Length)? PartOf(string path, int part)
    {
        int at = 0;
        for (int index = 0; index < part; index++)
        {
            at = path.IndexOf('.', at) + 1;
            if (at == 0)
            {
                return null;
            }
        }
        int end = path.IndexOf('.', at) is >= 0 and int dot ? dot : path.Length;
        return (at, end - at);
    }

    /// <summary>Whether two of a prefab instance's changes change the same object.</summary>
    private static bool SameTarget(UnityModification one, UnityModification other) =>
        one.Target.FileId == other.Target.FileId && string.Equals(one.Target.Guid, other.Target.Guid, StringComparison.OrdinalIgnoreCase);

    private static bool Same(string? guid, string other) => string.Equals(guid, other, StringComparison.OrdinalIgnoreCase);

    /// <summary>The type an assembly-qualified name Unity writes names (<c>Game.Mover, Assembly-CSharp</c> to <c>Game.Mover</c>).</summary>
    public static string? TypeOf(string? qualified) => qualified is null ? null : qualified.Split(',')[0].Trim();

    /// <summary>A property path's first part, the field it starts in.</summary>
    private static string FirstPart(string path) => path.IndexOf('.') is >= 0 and int dot ? path[..dot] : path;

    private IEnumerable<KeyValuePair<string, UnityAssetFile>> Ordered() => files.OrderBy(f => f.Key, StringComparer.Ordinal);
}
