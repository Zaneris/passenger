using System.Globalization;

namespace Passenger.Workspace;

/// <summary>A reference Unity writes to an object, <c>{fileID: N, guid: G, type: T}</c>: its file id, and the guid of the
/// asset holding it (null for an object of the same file) with where the guid's text starts.</summary>
public readonly record struct UnityReference(long FileId, string? Guid, int GuidStart);

/// <summary>A key written at an object's top (a script's serialized field), with where its name starts.</summary>
public readonly record struct UnityKey(string Name, int Start);

/// <summary>A persistent call of a UnityEvent an object stores: the object it calls (in the same file), the type Unity
/// wrote for it, the method's name and where that name starts.</summary>
public sealed record UnityCall(long Target, string? TypeName, string Method, int MethodStart);

/// <summary>A prefab instance's change of a property: the object it changes in the prefab, the property's path
/// (<c>speed</c>, <c>words.Array.size</c>) and where the path starts, and the value it sets, where its text starts, or the
/// object it names.</summary>
public sealed record UnityModification(UnityReference Target, string Path, int PathStart)
{
    public string? Value { get; init; }

    public int ValueStart { get; init; } = -1;

    public UnityReference? Reference { get; init; }
}

/// <summary>A key an object stores, by its property path as a prefab instance's change names it (<c>stats.hp</c>,
/// <c>waves.Array.data[2].count</c>), where its name starts and how long, and its value's text on its line.</summary>
public readonly record struct UnityProperty(string Path, int Start, int Length, int ValueStart, int ValueLength);

/// <summary>An object of a text-serialized asset, one document of its YAML: its class id and file id, whether it is a stub
/// of an object a prefab instance brings in (stripped), its type's name, where it starts and ends, and what Passenger reads
/// of it by its type: a GameObject's name, tag and components; a transform's GameObject, parent and children; a component's
/// GameObject; a MonoBehaviour's script, the fields it stores and the calls its UnityEvents make; a prefab instance's
/// prefab, parent and changes; a stub's object in its prefab and the instance bringing it in; an animation clip's events'
/// functions; an Animator's controller and a legacy Animation's clips.</summary>
public sealed class UnityObject
{
    internal UnityObject(int classId, long fileId, bool stripped, string type, int start, int line)
    {
        ClassId = classId;
        FileId = fileId;
        Stripped = stripped;
        Type = type;
        Start = start;
        Line = line;
    }

    public int ClassId { get; }

    public long FileId { get; }

    public bool Stripped { get; }

    public string Type { get; }

    /// <summary>Where its document's <c>---</c> line starts, and its line (from zero).</summary>
    public int Start { get; }

    public int Line { get; }

    /// <summary>Where its document ends: the next one's start, or the text's end.</summary>
    public int End { get; internal set; }

    /// <summary>Its m_Name as Unity reads it, and where the value starts; null for none.</summary>
    public string? Name { get; internal set; }

    public int NameStart { get; internal set; } = -1;

    /// <summary>A GameObject's m_TagString, and where the value starts.</summary>
    public string? Tag { get; internal set; }

    public int TagStart { get; internal set; } = -1;

    /// <summary>A component's GameObject (m_GameObject), a transform's parent (m_Father), its children and a GameObject's components, by file id.</summary>
    public long GameObject { get; internal set; }

    public long Father { get; internal set; }

    public IReadOnlyList<long> Children { get; internal set; } = [];

    public IReadOnlyList<long> Components { get; internal set; } = [];

    /// <summary>A MonoBehaviour's or ScriptableObject's script (m_Script).</summary>
    public UnityReference? Script { get; internal set; }

    /// <summary>The class a script's object runs as Unity names it (<c>UnityEngine.UI::UnityEngine.UI.Button</c>, its
    /// assembly then its full name); null where Unity wrote none.</summary>
    public string? ClassIdentifier { get; internal set; }

    /// <summary>The fields a script's object stores: the keys after Unity's own at its top.</summary>
    public IReadOnlyList<UnityKey> Fields { get; internal set; } = [];

    public IReadOnlyList<UnityCall> Calls { get; internal set; } = [];

    /// <summary>A prefab instance's prefab (m_SourcePrefab), the transform it hangs under and its changes.</summary>
    public UnityReference? SourcePrefab { get; internal set; }

    public long TransformParent { get; internal set; }

    public IReadOnlyList<UnityModification> Modifications { get; internal set; } = [];

    /// <summary>The object a stub or an instance's object stands for in its prefab (m_CorrespondingSourceObject), and the
    /// prefab instance bringing it in (m_PrefabInstance).</summary>
    public UnityReference? Source { get; internal set; }

    public long PrefabInstance { get; internal set; }

    /// <summary>An animation clip's events, each by the function it calls on the GameObject playing it.</summary>
    public IReadOnlyList<UnityKey> Events { get; internal set; } = [];

    /// <summary>What an Animator plays (its controller) or a legacy Animation (its clips).</summary>
    public IReadOnlyList<UnityReference> Plays { get; internal set; } = [];

    /// <summary>Whether it is a transform, which Unity nests GameObjects by.</summary>
    public bool IsTransform => ClassId is UnityAssetFile.TransformClass or UnityAssetFile.RectTransformClass;
}

/// <summary>A text-serialized Unity asset (a scene, a prefab, a ScriptableObject's .asset, an animator controller) read as
/// Unity writes it with Force Text: YAML 1.1 under Unity's tag, one document per object headed <c>--- !u!CLASS &amp;FILEID</c>
/// (with <c>stripped</c> for a stub), its type's name as its one key and its properties two spaces in, a sequence at its
/// key's indent, an object referenced as <c>{fileID: N, guid: G, type: T}</c>. One pass over its lines, reading only what
/// <see cref="UnityObject"/> keeps, so a scene of tens of thousands of objects reads in a fraction of a second. Pure.</summary>
public sealed class UnityAssetFile
{
    public const int GameObjectClass = 1;

    public const int TransformClass = 4;

    public const int AnimationClipClass = 74;

    public const int AnimatorClass = 95;

    public const int AnimationClass = 111;

    public const int MonoBehaviourClass = 114;

    public const int RectTransformClass = 224;

    public const int PrefabInstanceClass = 1001;

    /// <summary>The file id Unity gives a script's class within its .cs, which a MonoBehaviour's m_Script names.</summary>
    public const long ScriptFileId = 11500000;

    /// <summary>The extensions of the assets Unity serializes as YAML under Force Text that may name a script or a method:
    /// scenes, prefabs, ScriptableObjects, animation clips (an event's function), animator controllers (a state's behaviour,
    /// the clips an Animator plays), timelines, signals and presets.</summary>
    public static IReadOnlySet<string> Extensions { get; } = new HashSet<string>(
        [".unity", ".prefab", ".asset", GodotFileKinds.Animation, ".controller", ".overrideController", ".playable", ".signal", ".preset"],
        StringComparer.OrdinalIgnoreCase);

    private const string Header = "--- !u!";
    private const string MetaGuid = "guid:";

    private readonly Dictionary<long, UnityObject> byId;

    private UnityAssetFile(string text, IReadOnlyList<UnityObject> objects)
    {
        Text = text;
        Objects = objects;
        byId = new Dictionary<long, UnityObject>(objects.Count);
        foreach (UnityObject read in objects)
        {
            byId.TryAdd(read.FileId, read);
        }
    }

    public string Text { get; }

    public IReadOnlyList<UnityObject> Objects { get; }

    /// <summary>The object of a file id; null for none.</summary>
    public UnityObject? Find(long fileId) => byId.GetValueOrDefault(fileId);

    /// <summary>Whether a file is one Unity may serialize as YAML (<see cref="Extensions"/>).</summary>
    public static bool IsAsset(string path) => Extensions.Contains(Path.GetExtension(path));

    /// <summary>Whether a text is Unity's text serialization: it starts as YAML does.</summary>
    public static bool IsText(string text) => text.StartsWith("%YAML", StringComparison.Ordinal);

    /// <summary>The guid a .meta's text gives the asset beside it; null for none.</summary>
    public static string? GuidOf(string meta)
    {
        int start = 0;
        while (start < meta.Length)
        {
            int end = meta.IndexOf('\n', start) is >= 0 and int found ? found : meta.Length;
            ReadOnlySpan<char> line = meta.AsSpan(start, end - start).TrimEnd('\r');
            if (line.StartsWith(MetaGuid, StringComparison.Ordinal) && line[MetaGuid.Length..].Trim() is { Length: 32 } guid)
            {
                return guid.ToString();
            }
            start = end + 1;
        }
        return null;
    }

    /// <summary>An asset's objects read from its text; none for a text that is no Unity serialization.</summary>
    public static UnityAssetFile Parse(string text)
    {
        List<UnityObject> objects = [];
        Reading? reading = null;
        int line = 0;
        for (int start = 0; start < text.Length; line++)
        {
            int newline = text.IndexOf('\n', start);
            int end = newline < 0 ? text.Length : newline;
            int content = end > start && text[end - 1] == '\r' ? end - 1 : end;
            ReadOnlySpan<char> read = text.AsSpan(start, content - start);
            if (read.StartsWith(Header, StringComparison.Ordinal))
            {
                reading?.Finish(start);
                reading = Opened(text, read, start, line);
                if (reading is not null)
                {
                    objects.Add(reading.Object);
                }
            }
            else if (reading is not null)
            {
                reading.Line(text, read, start);
            }
            start = newline < 0 ? text.Length : newline + 1;
        }
        reading?.Finish(text.Length);
        return new UnityAssetFile(text, objects);
    }

    /// <summary>The object a document's header line opens, its type read from the next line; null for a header misread.</summary>
    private static Reading? Opened(string text, ReadOnlySpan<char> header, int start, int line)
    {
        ReadOnlySpan<char> rest = header[Header.Length..];
        int space = rest.IndexOf(' ');
        if (space < 0 || !int.TryParse(rest[..space], NumberStyles.None, CultureInfo.InvariantCulture, out int classId))
        {
            return null;
        }
        rest = rest[(space + 1)..];
        if (rest.IsEmpty || rest[0] != '&')
        {
            return null;
        }
        int idEnd = rest.IndexOf(' ') is >= 0 and int at ? at : rest.Length;
        if (!long.TryParse(rest[1..idEnd], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long fileId))
        {
            return null;
        }
        bool stripped = rest[idEnd..].Trim().SequenceEqual("stripped");
        int next = text.IndexOf('\n', start) is >= 0 and int newline ? newline + 1 : text.Length;
        int nextEnd = text.IndexOf('\n', next) is >= 0 and int after ? after : text.Length;
        int colon = text.IndexOf(':', next, nextEnd - next);
        return new Reading(new UnityObject(classId, fileId, stripped, string.Intern(colon < 0 ? string.Empty : text[next..colon]), start, line));
    }

    /// <summary>A reference's file id and guid read from its text (<c>{fileID: N, guid: G, type: T}</c>), where the text
    /// starts at <paramref name="at"/>; null for a text that is none.</summary>
    public static UnityReference? ReferenceIn(ReadOnlySpan<char> value, int at)
    {
        value = value.TrimEnd();
        const string file = "{fileID: ";
        if (!value.StartsWith(file, StringComparison.Ordinal))
        {
            return null;
        }
        ReadOnlySpan<char> rest = value[file.Length..];
        int idEnd = rest.IndexOfAny(',', '}');
        if (idEnd < 0 || !long.TryParse(rest[..idEnd], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long id))
        {
            return null;
        }
        const string guid = "guid: ";
        int guidAt = value.IndexOf(guid, StringComparison.Ordinal);
        if (guidAt < 0 || guidAt + guid.Length + 32 > value.Length)
        {
            return new UnityReference(id, null, -1);
        }
        return new UnityReference(id, value.Slice(guidAt + guid.Length, 32).ToString(), at + guidAt + guid.Length);
    }

    /// <summary>Every key an object stores below its type's line, read from its text as it is asked: a mapping's keys deeper
    /// than their parent's, a sequence's items at their key's indent (each item's keys under <c>Array.data[i]</c>), a quoted
    /// value's lines passed over.</summary>
    public IEnumerable<UnityProperty> Properties(UnityObject read)
    {
        List<(int Indent, string Path)> frames = [(2, string.Empty)];
        Dictionary<int, string?> sequences = [];
        Dictionary<string, int> items = new(StringComparer.Ordinal);
        char quoted = '\0';
        int start = Next(Next(read.Start));
        for (; start < read.End; start = Next(start))
        {
            int end = Math.Min(read.End, Text.IndexOf('\n', start) is >= 0 and int newline ? newline : Text.Length);
            string line = Text[start..end].TrimEnd('\r');
            if (quoted != '\0')
            {
                quoted = Closes(line, 0, quoted) ? '\0' : quoted;
                continue;
            }
            int indent = line.Length - line.TrimStart(' ').Length;
            if (indent == line.Length)
            {
                continue;
            }
            while (frames.Count > 1 && frames[^1].Indent > indent)
            {
                frames.RemoveAt(frames.Count - 1);
            }
            int key = indent;
            string within;
            if (line[indent] == '-' && (indent + 1 == line.Length || line[indent + 1] == ' '))
            {
                if (sequences.GetValueOrDefault(indent) is not { } sequence)
                {
                    continue;
                }
                foreach (int deeper in sequences.Keys.Where(k => k > indent).ToList())
                {
                    sequences.Remove(deeper);
                }
                int index = items.GetValueOrDefault(sequence);
                items[sequence] = index + 1;
                within = string.Create(CultureInfo.InvariantCulture, $"{sequence}.Array.data[{index}]");
                key = indent + 2;
                frames.Add((key, within));
            }
            else if (frames[^1].Indent == indent)
            {
                within = frames[^1].Path;
            }
            else if (sequences.GetValueOrDefault(frames[^1].Indent) is { } opened && indent > frames[^1].Indent)
            {
                within = opened;
                frames.Add((indent, within));
            }
            else
            {
                continue;
            }
            int colon = line.IndexOf(':', key);
            if (colon <= key || (colon + 1 < line.Length && line[colon + 1] != ' ') || line[key] is '{' or '[' or '\'' or '"')
            {
                continue;
            }
            int from = colon + 1;
            while (from < line.Length && line[from] == ' ')
            {
                from++;
            }
            string path = within.Length == 0 ? line[key..colon] : $"{within}.{line[key..colon]}";
            foreach (int deeper in sequences.Keys.Where(k => k >= key).ToList())
            {
                sequences.Remove(deeper);
            }
            sequences[key] = from == line.Length ? path : null;
            if (from < line.Length && line[from] is '\'' or '"' && !Closes(line, from + 1, line[from]))
            {
                quoted = line[from];
            }
            yield return new UnityProperty(path, start + key, colon - key, start + from, line.Length - from);
        }

        int Next(int at) => Text.IndexOf('\n', at) is >= 0 and int newline ? newline + 1 : Text.Length;
    }

    /// <summary>Whether a quoted value closes on a line from a place: its quote not doubled (single) or escaped (double).</summary>
    private static bool Closes(string line, int from, char quote)
    {
        for (int at = from; at < line.Length; at++)
        {
            if (quote == '"' && line[at] == '\\')
            {
                at++;
            }
            else if (line[at] == quote)
            {
                if (quote == '\'' && at + 1 < line.Length && line[at + 1] == '\'')
                {
                    at++;
                    continue;
                }
                return true;
            }
        }
        return false;
    }

    /// <summary>The value of a <c>key: value</c> line at its indent, and where it starts; false for a line of another key.</summary>
    private static bool Value(ReadOnlySpan<char> line, int indent, string key, int lineStart, out ReadOnlySpan<char> value, out int at)
    {
        value = default;
        at = -1;
        if (line.Length < indent + key.Length + 1 || !line[indent..].StartsWith(key, StringComparison.Ordinal) || line[indent + key.Length] != ':')
        {
            return false;
        }
        int from = indent + key.Length + 1;
        while (from < line.Length && line[from] == ' ')
        {
            from++;
        }
        value = line[from..];
        at = lineStart + from;
        return true;
    }

    /// <summary>A document read line by line into its object.</summary>
    private sealed class Reading(UnityObject read)
    {
        private List<long>? children;
        private List<long>? components;
        private List<UnityKey>? fields;
        private List<UnityCall>? calls;
        private List<UnityModification>? modifications;
        private List<UnityKey>? events;
        private List<UnityReference>? plays;
        private bool afterIdentifier;
        private bool inComponents;
        private bool inChildren;
        private bool inAnimations;
        private UnityReference? callTarget;
        private long callTargetId;
        private string? callType;
        private UnityReference? modified;

        public UnityObject Object => read;

        public void Line(string text, ReadOnlySpan<char> line, int start)
        {
            if (line.Length < 3 || line[0] != ' ' || line[1] != ' ')
            {
                return;
            }
            if (line[2] != ' ' && line[2] != '-')
            {
                inComponents = inChildren = inAnimations = false;
                Top(text, line, start);
                return;
            }
            if (line[2] == '-' && line.Length > 4)
            {
                if (inComponents && ReferenceIn(line[4..].StartsWith("component: ", StringComparison.Ordinal) ? line[15..] : [], 0) is { } component)
                {
                    (components ??= []).Add(component.FileId);
                }
                else if (inChildren && ReferenceIn(line[4..], 0) is { } child)
                {
                    (children ??= []).Add(child.FileId);
                }
                else if (inAnimations && ReferenceIn(line[4..], start + 4) is { } clip)
                {
                    (plays ??= []).Add(clip);
                }
                return;
            }
            Deep(line, start);
        }

        /// <summary>A key at the object's top.</summary>
        private void Top(string text, ReadOnlySpan<char> line, int start)
        {
            ReadOnlySpan<char> value;
            int at;
            if (afterIdentifier)
            {
                int colon = line.IndexOf(':');
                if (colon > 2 && (colon + 1 == line.Length || line[colon + 1] == ' '))
                {
                    (fields ??= []).Add(new UnityKey(text.Substring(start + 2, colon - 2), start + 2));
                }
                return;
            }
            if (Value(line, 2, "m_Name", start, out value, out at))
            {
                read.Name = YamlScalars.Read(value.ToString());
                read.NameStart = at;
                if (read.ClassId == MonoBehaviourClass)
                {
                    // A script's object written before m_EditorClassIdentifier came stores its fields after its name.
                    afterIdentifier = !HasIdentifier(text, start);
                }
            }
            else if (Value(line, 2, "m_EditorClassIdentifier", start, out value, out _))
            {
                afterIdentifier = read.ClassId == MonoBehaviourClass;
                read.ClassIdentifier = value.IsEmpty ? null : value.ToString();
            }
            else if (Value(line, 2, "m_TagString", start, out value, out at))
            {
                read.Tag = YamlScalars.Read(value.ToString());
                read.TagStart = at;
            }
            else if (Value(line, 2, "m_GameObject", start, out value, out at))
            {
                read.GameObject = ReferenceIn(value, at)?.FileId ?? 0;
            }
            else if (Value(line, 2, "m_Father", start, out value, out at))
            {
                read.Father = ReferenceIn(value, at)?.FileId ?? 0;
            }
            else if (Value(line, 2, "m_Children", start, out value, out _))
            {
                inChildren = value.IsEmpty;
            }
            else if (Value(line, 2, "m_Component", start, out value, out _))
            {
                inComponents = value.IsEmpty;
            }
            else if (Value(line, 2, "m_Script", start, out value, out at))
            {
                read.Script = ReferenceIn(value, at);
            }
            else if (Value(line, 2, "m_SourcePrefab", start, out value, out at))
            {
                read.SourcePrefab = ReferenceIn(value, at);
            }
            else if (Value(line, 2, "m_CorrespondingSourceObject", start, out value, out at))
            {
                read.Source = ReferenceIn(value, at);
            }
            else if (Value(line, 2, "m_PrefabInstance", start, out value, out at))
            {
                read.PrefabInstance = ReferenceIn(value, at)?.FileId ?? 0;
            }
            else if (read.ClassId is AnimatorClass or AnimationClass && (Value(line, 2, "m_Controller", start, out value, out at) || Value(line, 2, "m_Animation", start, out value, out at)))
            {
                if (ReferenceIn(value, at) is { Guid: not null } played)
                {
                    (plays ??= []).Add(played);
                }
            }
            else if (read.ClassId == AnimationClass && Value(line, 2, "m_Animations", start, out value, out _))
            {
                inAnimations = value.IsEmpty;
            }
        }

        /// <summary>Whether the document going on from a line holds an m_EditorClassIdentifier before its next document.</summary>
        private static bool HasIdentifier(string text, int from)
        {
            int next = text.IndexOf("\n---", from, StringComparison.Ordinal) is >= 0 and int found ? found : text.Length;
            return text.IndexOf("\n  m_EditorClassIdentifier:", from, next - from, StringComparison.Ordinal) >= 0;
        }

        /// <summary>A line deeper than the top: a UnityEvent's call, a prefab instance's change or an animation clip's event.</summary>
        private void Deep(ReadOnlySpan<char> line, int start)
        {
            int indent = 0;
            while (indent < line.Length && line[indent] == ' ')
            {
                indent++;
            }
            ReadOnlySpan<char> value;
            int at;
            if (read.ClassId == AnimationClipClass)
            {
                if ((Value(line, indent, "functionName", start, out value, out at) || Value(line, indent, "- functionName", start, out value, out at)) && !value.IsEmpty)
                {
                    (events ??= []).Add(new UnityKey(value.ToString(), at));
                }
                return;
            }
            if (read.ClassId == PrefabInstanceClass)
            {
                if (Value(line, indent, "- target", start, out value, out at))
                {
                    modified = ReferenceIn(value, at);
                }
                else if (modified is { } target && Value(line, indent, "propertyPath", start, out value, out at))
                {
                    (modifications ??= []).Add(new UnityModification(target, value.ToString(), at));
                    modified = null;
                }
                else if (modifications is [.., { ValueStart: < 0, Reference: null } last] && Value(line, indent, "value", start, out value, out at))
                {
                    modifications[^1] = last with { Value = YamlScalars.Read(value.ToString()), ValueStart = value.Length > 0 && value[0] is '\'' or '"' ? at + 1 : at };
                }
                else if (modifications is [.., { Reference: null } named] && Value(line, indent, "objectReference", start, out value, out at))
                {
                    modifications[^1] = named with { Reference = ReferenceIn(value, at) };
                }
                else if (Value(line, indent, "m_TransformParent", start, out value, out at))
                {
                    read.TransformParent = ReferenceIn(value, at)?.FileId ?? 0;
                }
                return;
            }
            if (Value(line, indent, "- m_Target", start, out value, out at))
            {
                callTarget = ReferenceIn(value, at);
                callTargetId = callTarget?.FileId ?? 0;
                callType = null;
            }
            else if (callTarget is not null && Value(line, indent, "m_TargetAssemblyTypeName", start, out value, out _))
            {
                callType = value.IsEmpty ? null : value.ToString();
            }
            else if (callTarget is not null && Value(line, indent, "m_MethodName", start, out value, out at))
            {
                if (!value.IsEmpty)
                {
                    (calls ??= []).Add(new UnityCall(callTargetId, callType, value.ToString(), at));
                }
                callTarget = null;
            }
        }

        public void Finish(int end)
        {
            read.End = end;
            read.Children = children ?? [];
            read.Components = components ?? [];
            read.Fields = fields ?? [];
            read.Calls = calls ?? [];
            read.Modifications = modifications ?? [];
            read.Events = events ?? [];
            read.Plays = plays ?? [];
        }
    }

    /// <summary>The file id Unity gives an object a prefab instance brings in: the instance's id and the object's id in its
    /// prefab, exclusive-or'd, kept positive, as Unity writes a stub's (<c>stripped</c>) id.</summary>
    public static long InstancedId(long instance, long source) => (instance ^ source) & long.MaxValue;
}
