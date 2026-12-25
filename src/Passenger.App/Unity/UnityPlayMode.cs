using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Passenger.App.EditorLinks;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Inspector;

namespace Passenger.App.Unity;

/// <summary>A Unity Editor's Play mode as the Live Visual Tree and agents' app_ tools read it, through Passenger's package
/// linked to the window (scene, object): each loaded scene with its GameObjects as their transforms nest them, each by its
/// telling component; one looked at closely, its components' serialized properties as the Inspector shows them and its
/// script, each set (<see cref="UnitySetting"/>) from typed text or by the typed editors a Godot game's values take, a
/// rotation by its Euler angles, a reference by what its type takes (references), a list by its items; its Game view's
/// picture and input given the game (picture, click, key, type, scroll); its loop paused, stepped and let go, its audio
/// muted; Select Element's pick, outlined (pick, pickAt, outline); its counters read each second while someone looks
/// (counters). Up while the editor plays, ended as it stops; its tree asked again as the hierarchy changes. Each value set
/// here is recorded (<see cref="Tuning"/>) with where it is kept outside Play mode, where Keep writes it (keep). UI thread.</summary>
internal sealed class UnityPlayMode : Godot.ITunedGame, IMonitoredGame, ILiveTreeValues, Godot.IGodotValues
{
    internal UnityPlayMode(string name, UnityEditorPeer editor, Func<UnityEditorPeer?> linked)
    {
        Name = name;
        Editor = editor;
        this.linked = linked;
        Tuning = new Godot.GodotTuning(editor.Project);
        monitorReads = new Passenger.Editor.Debounce(MonitorsEvery, ReadMonitorsAsync,
            unheld: "Play mode's counters are read each second while someone looks at them, which nothing waits on");
        frameReads = new Passenger.Editor.Debounce(FramesEvery, ReadFramesAsync,
            unheld: "Play mode's frames are read as Unity records them while the profiler records the editor, which nothing waits on");
    }

    /// <summary>The editor linked to the window on the project now, which keeps values once Play mode has stopped.</summary>
    private readonly Func<UnityEditorPeer?> linked;

    /// <summary>The values set from here, kept or not, which outlive Play mode, so those not kept are listed as it stops.</summary>
    public Godot.GodotTuning Tuning { get; }

    /// <summary>The first link version of Passenger's package that keeps Play mode's values.</summary>
    internal const int PackageKeeps = 3;

    /// <summary>The first link version of Passenger's package that records Play mode's frames.</summary>
    internal const int PackageRecordsFrames = 4;

    /// <summary>The Unity Editor configuration's name.</summary>
    public string Name { get; }

    /// <summary>The editor's link it reads through, the latest where the editor linked again as it played.</summary>
    internal UnityEditorPeer Editor { get; private set; }

    public LiveAppState State { get; private set; } = LiveAppState.Waiting;

    public Words? Problem => null;

    public int? ProcessId => Editor.Editor;

    public string Framework => Editor.Unity is { } version ? $"Unity {version}" : "Unity";

    public event EventHandler? StateChanged;

    public event EventHandler? TreeChanged;

    public event EventHandler? LoopChanged;

    public event EventHandler? AudioChanged;

    /// <summary>The editor, not Passenger, holds Play mode's loop only as the person pauses it there, which Passenger lets go too.</summary>
    public Words? EditorHolds => null;

    public bool LoopHeld => Editor.Paused;

    public bool AudioMuted => Editor.Muted;

    /// <summary>The editor told its Play mode paused or let go, or its audio muted or let play.</summary>
    internal void Told()
    {
        UiThread.Check();
        LoopChanged?.Invoke(this, EventArgs.Empty);
        AudioChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Play mode paused at its frame, as the editor's Pause pauses it, or let go on: the frames it has run then.</summary>
    public async Task<long?> HoldLoopAsync(bool held)
    {
        JsonElement answer = await AskAsync(held ? "pause" : "unpause", []);
        Editor.Paused = held;
        LoopChanged?.Invoke(this, EventArgs.Empty);
        return JsonMembers.Number(answer, "frame");
    }

    /// <summary>One frame of Play mode paused run, as the editor's Step runs it: the frames it has run then.</summary>
    public async Task<long> StepAsync()
    {
        if (!LoopHeld)
        {
            throw new LiveAppException(LiveTreeWords.LoopRuns(Name));
        }
        JsonElement answer = await AskAsync("step", []);
        long frame = JsonMembers.Number(answer, "frame") ?? throw new LiveAppException(UnityWording.SceneMisread(Name, Words.Verbatim("no frame")));
        LoopChanged?.Invoke(this, EventArgs.Empty);
        return frame;
    }

    /// <summary>The editor's audio muted, or let play, as the Game view's Mute Audio does, which Unity keeps itself.</summary>
    public async Task MuteAudioAsync(bool muted)
    {
        JsonElement answer = await AskAsync("mute", new() { ["muted"] = muted });
        Editor.Muted = JsonMembers.Bool(answer, "muted") ?? muted;
        AudioChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool Picking { get; private set; }

    public int Picks { get; private set; }

    public LivePick? LastPicked { get; private set; }

    public event EventHandler<LivePick?>? ElementPicked;

    /// <summary>Has a click in the Game view pick the GameObject drawn there (its 3D and 2D alike), or takes picking off,
    /// through the package, which outlines the one picked.</summary>
    public async Task PickAsync(bool on, bool in3D, (double Red, double Green, double Blue) outline)
    {
        JsonElement answer = await AskAsync("pick", new() { ["on"] = on, ["outline"] = Colour(outline) });
        Picking = JsonMembers.Bool(answer, "picking") ?? on;
    }

    /// <summary>Outlines a GameObject in the Game view as one picked is, or takes the outline away (null).</summary>
    public async Task OutlineAsync(long? element, (double Red, double Green, double Blue) outline)
    {
        if (element is long chosen && sceneIds.Contains(chosen))
        {
            element = null;
        }
        await AskAsync("outline", new() { ["id"] = element is long id ? Id(id) : null, ["outline"] = Colour(outline) });
    }

    public Words PickHow(bool in3D) => Editor.Batch ? UnityWording.PickInBatch(Name) : UnityWording.PickInGameView(Name);

    public Words NothingPicked => UnityWording.NoGameObjectPicked(Name);

    /// <summary>Why the last click picked nothing, where no camera draws to the Game view at its point.</summary>
    public Task<Words?> MissedAsync() => Task.FromResult(noCamera ? UnityWording.NoCameraThere : null);

    /// <summary>Whether the last click that picked nothing came where no camera draws to the Game view.</summary>
    private bool noCamera;

    /// <summary>A click in the Game view picked a GameObject, or none there, as the package told or answered it: picking
    /// ends with the one picked, as the package ends it.</summary>
    internal void PickTold(JsonElement told)
    {
        UiThread.Check();
        if (!Picking)
        {
            return;
        }
        LivePick? picked = JsonMembers.Text(told, "id") is { Length: > 0 } ? new LivePick(IdOf(told), JsonMembers.Text(told, "type") ?? "GameObject") : null;
        Picks++;
        LastPicked = picked;
        noCamera = picked is null && JsonMembers.Number(told, "cameras") == 0;
        Picking = picked is null;
        ElementPicked?.Invoke(this, picked);
    }

    /// <summary>An agent's click while Select Element is on, at a GameObject's middle or a point of the Game view: the
    /// GameObject drawn there picked, the game taking no click, as a person's click there picks.</summary>
    internal async Task PickAtAsync(System.Text.Json.Nodes.JsonObject pointed) => PickTold(await AskAsync("pickAt", pointed));

    private static System.Text.Json.Nodes.JsonArray Colour((double Red, double Green, double Blue) outline) => [outline.Red, outline.Green, outline.Blue];

    /// <summary>Taken as the window's Play mode: up from now, the Live Visual Tree shown with its tree.</summary>
    internal void Begin()
    {
        UiThread.Check();
        if (State == LiveAppState.Waiting)
        {
            State = LiveAppState.Connected;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The editor linked again while it plays: read through its new link.</summary>
    internal void Relinked(UnityEditorPeer editor)
    {
        UiThread.Check();
        Editor = editor;
        Picking = false;
        TreeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The package told the hierarchy changed.</summary>
    internal void Changed()
    {
        UiThread.Check();
        TreeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The editor stopped playing, or went.</summary>
    internal void End()
    {
        UiThread.Check();
        if (State != LiveAppState.Ended)
        {
            monitorReads.Stop();
            read.Clear();
            Picking = false;
            State = LiveAppState.Ended;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task<AppTree> TreeAsync()
    {
        JsonElement answer = await AskAsync("scene", []);
        List<Element> elements = [];
        List<int> held = [];
        HashSet<long> scenes = [];
        foreach (JsonElement node in JsonMembers.Items(answer, "nodes"))
        {
            held.Add(JsonMembers.Number(node, "children") is int children and >= 0 ? children : 0);
            if (JsonMembers.Text(node, "scene") is { } scene)
            {
                // A scene has no id of Unity's that outlives it: the window's own, by its place among those loaded.
                long id = SceneIds + scenes.Count;
                scenes.Add(id);
                elements.Add(new Element(id, "Scene", JsonMembers.Text(node, "name") ?? scene, [], false, false, true, []));
                continue;
            }
            // Unity records no place in a file for a GameObject, so none is sourced: the tree opens its first levels.
            elements.Add(new Element(IdOf(node), JsonMembers.Text(node, "type") ?? "GameObject", JsonMembers.Text(node, "name"), [.. JsonMembers.Texts(node, "components")],
                false, false, JsonMembers.Bool(node, "active") != false, [])
            {
                Deeper = JsonMembers.Bool(node, "deeper") == true ? true : null,
            });
        }
        sceneIds = scenes;
        AppTree tree;
        try
        {
            tree = AppTree.Flat(elements, held);
        }
        catch (JsonException misread)
        {
            throw new LiveAppException(UnityWording.SceneMisread(Name, RefusedException.Of(misread)));
        }
        List<string> above = [];
        foreach ((Element node, int depth, _) in AppTree.Walk(tree.Roots))
        {
            above.RemoveRange(Math.Min(depth, above.Count), above.Count - Math.Min(depth, above.Count));
            above.Add(node.Name ?? node.Type);
            chains[node.Id] = [.. above];
        }
        return tree;
    }

    /// <summary>Each element's names from its scene down, as the tree read last placed it.</summary>
    private readonly Dictionary<long, IReadOnlyList<string>> chains = [];

    public async Task<ElementDetails> DetailsAsync(long element)
    {
        if (sceneIds.Contains(element))
        {
            throw new LiveAppException(UnityWording.SceneHasNoProperties);
        }
        JsonElement answer = await AskAsync("object", new() { ["id"] = Id(element) });
        string type = JsonMembers.Text(answer, "type") ?? "GameObject";
        string? script = JsonMembers.Text(answer, "script");
        SourcePlace? source = script is { Length: > 0 } && Path.IsPathRooted(script) ? new SourcePlace(PathNames.Canonical(script), 0, 0) : null;
        List<(PropertyValue Value, UnitySetting? Setting)> settings = [.. JsonMembers.Items(answer, "properties").Select(p => (new PropertyValue(
            JsonMembers.Text(p, "name") ?? string.Empty, JsonMembers.Text(p, "owner") ?? string.Empty, false, JsonMembers.Text(p, "type") ?? string.Empty,
            JsonMembers.Text(p, "value") ?? string.Empty, InspectorSays.AsWritten(JsonMembers.Text(p, "owner") ?? string.Empty), null, null),
            JsonMembers.Text(p, "path") is { Length: > 0 } path && JsonMembers.Text(p, "kind") is { Length: > 0 } kind
                ? new UnitySetting(JsonMembers.Number(p, "component") ?? -1, path, kind, [.. JsonMembers.Texts(p, "choices")], UnityValues.Held(JsonMembers.Value(p, "held"), kind, JsonMembers.Text(p, "element")))
                {
                    Element = JsonMembers.Text(p, "element"),
                }
                : null))];
        read[element] = settings;
        Tuning.Read((ulong)element, settings.Select(s => s.Setting is { } setting ? UnityValues.Typed(setting) : null).OfType<Godot.GodotProperty>());
        List<PropertyValue> properties = [.. settings.Select(s => s.Value)];
        Box none = new(0, 0, 0, 0);
        Edges flat = new(0, 0, 0, 0);
        return new ElementDetails(element, type, type, JsonMembers.Text(answer, "name"), [], [], source, source is null ? InspectorSaid.Of(UnityWording.NoProjectScript) : null, null,
            new LayoutInfo(none, null, 0, 0, flat, null, null, string.Empty, string.Empty), properties, []);
    }

    public Words? WhyNotSet(long element, PropertyValue value) =>
        State != LiveAppState.Connected ? Refusals.NotRunning(Name)
        : SettingOf(element, value) is not { } shown ? LiveTreeWords.NotAPropertyRead(value.Name)
        : shown.Setting is { } setting && UnityValues.Reads(setting.Kind) ? null
        : UnityWording.NotSetFromHere(value.Name, value.Type);

    /// <summary>Sets a GameObject's property to the value a text gives, through the package, one step of Unity's Undo.</summary>
    public async Task SetAsync(long element, PropertyValue value, string text)
    {
        if (WhyNotSet(element, value) is { } why)
        {
            throw new LiveAppException(why);
        }
        UnitySetting setting = SettingOf(element, value)!.Value.Setting!;
        (System.Text.Json.Nodes.JsonNode? typed, Words? wanted) = UnityValues.Read(setting, text);
        if (wanted is not null)
        {
            throw new LiveAppException(LiveTreeWords.PropertyTakesValue(value.Name, wanted));
        }
        JsonElement answer = await AskAsync("set", new() { ["id"] = Id(element), ["component"] = setting.Component, ["path"] = setting.Path, ["value"] = typed?.DeepClone() });
        using JsonDocument given = JsonDocument.Parse(typed?.ToJsonString() ?? "null");
        Tuned(element, value, setting, UnityValues.Typed(setting with { Held = UnityValues.Held(given.RootElement, setting.Kind, setting.Element) })?.Value, answer);
    }

    /// <summary>A property shown as the typed editors take it (a check box, a choice, a colour, a vector's axes), named by its
    /// component and path, as names repeat across components.</summary>
    public Godot.GodotProperty? PropertyOf(long element, PropertyValue shown) =>
        SettingOf(element, shown) is { Setting: { } setting } ? UnityValues.Typed(setting) : null;

    public Words? WhyNotSet(long element, string name) =>
        State != LiveAppState.Connected ? Refusals.NotRunning(Name) : Keyed(element, name) is null ? LiveTreeWords.NotAPropertyRead(name) : null;

    /// <summary>A value a typed editor gave, set through the package; one the person still drags is one step of Unity's Undo
    /// with the value it settles at.</summary>
    public async Task SetValueAsync(long element, string name, object? value, bool settles)
    {
        if (WhyNotSet(element, name) is { } why)
        {
            throw new LiveAppException(why);
        }
        UnitySetting setting = Keyed(element, name)!;
        if (UnityValues.Given(setting, value) is not { } given)
        {
            throw new LiveAppException(UnityWording.NotSetFromHere(setting.Path, setting.Kind));
        }
        JsonElement answer = await AskAsync("set", new() { ["id"] = Id(element), ["component"] = setting.Component, ["path"] = setting.Path, ["value"] = given, ["settles"] = settles });
        if (read.TryGetValue(element, out List<(PropertyValue Value, UnitySetting? Setting)>? shown) && shown.FirstOrDefault(p => p.Setting?.Key == name).Value is { } property)
        {
            Tuned(element, property, setting, value, answer);
        }
    }

    public Godot.GodotTuned? TunedOf(long element, string name) => Tuning.Of((ulong)element, name);

    /// <summary>A value set from here recorded among the values set, said as its component's and its own name (Spinner.Speed),
    /// with where the package said it is kept outside Play mode, or that it is kept nowhere.</summary>
    private void Tuned(long element, PropertyValue shown, UnitySetting setting, object? value, JsonElement answer)
    {
        if (UnityValues.Typed(setting) is not { } property)
        {
            return;
        }
        JsonElement? keep = JsonMembers.Object(answer, "keep");
        keeps[(element, setting.Key)] = new UnityKept(JsonMembers.Text(keep, "object"), JsonMembers.Text(keep, "scene"), setting);
        IReadOnlyList<string> chain = chains.GetValueOrDefault(element) ?? [shown.Owner];
        Tuning.Set((ulong)element, new Godot.GodotNodePlace([.. chain.Select(n => (n, string.Empty))], null), property, value, label: $"{shown.Owner}.{shown.Name}",
            writes: Written);
    }

    /// <summary>Where each value set from here is kept outside Play mode, by its GameObject and its key, as last set.</summary>
    private readonly Dictionary<(long Element, string Key), UnityKept> keeps = [];

    /// <summary>Where a value set from here is kept outside Play mode, or null for one set nowhere from here.</summary>
    internal UnityKept? KeptAs(Godot.GodotTuned tuned) => keeps.GetValueOrDefault(((long)tuned.Node, tuned.Name));

    /// <summary>Why a value set from here cannot be kept: its GameObject was made as the game ran, the package that set it
    /// kept nothing, or Passenger's package is older than one that keeps; null where it can.</summary>
    internal Words? WhyNotKept(Godot.GodotTuned tuned) =>
        (linked() ?? Editor) is { Package: < PackageKeeps } older ? Refusals.UnityPackageOlder(Path.GetFileName(older.Project), older.Package)
        : KeptAs(tuned) is not { Object: not null } ? UnityWording.MadeAtRunTime
        : tuned.Value is UnityReference { Asset: null, Keep: null, IsNone: false } named ? UnityWording.NamesMadeAtRunTime(named.Shown)
        : null;

    /// <summary>Values set from here kept in their scenes through the editor linked now, as one named step of Unity's Undo
    /// (<paramref name="step"/>, as Unity's Edit menu names it after "Passenger: "): waiting for Play mode to stop while it
    /// plays; what came of it, each value said kept marked so.</summary>
    internal async Task<UnityKeeping> KeepAsync(string step, IReadOnlyList<Godot.GodotTuned> values)
    {
        UiThread.Check();
        if (linked() is not { } editor)
        {
            throw new LiveAppException(Refusals.NoUnityEditorOn(Path.GetFileName(Editor.Project)));
        }
        System.Text.Json.Nodes.JsonArray kept = [];
        foreach (Godot.GodotTuned tuned in values)
        {
            if (KeptAs(tuned) is { Object: { } target } at)
            {
                kept.Add(new System.Text.Json.Nodes.JsonObject { ["object"] = target, ["path"] = at.Setting.Path, ["value"] = UnityValues.Given(at.Setting, tuned.Value), ["name"] = NameOf(tuned) });
            }
        }
        JsonElement answer;
        try
        {
            answer = await editor.RequestAsync("keep", new() { ["title"] = step, ["values"] = kept }, UnityEditorLink.Opening, CancellationToken.None);
        }
        catch (Exception refused) when (refused is EditorRefused or EditorUnanswered or EditorBroke)
        {
            throw new LiveAppException(((IWordedFailure)refused).Why);
        }
        UnityKeeping done = UnityKeeping.Read(answer);
        foreach (Godot.GodotTuned tuned in values.Where(t => done.Waiting || done.Kept.Contains(NameOf(t))))
        {
            Tuning.Kept(tuned);
        }
        return done;
    }

    /// <summary>A value as a person reads it in a note, a list or a preview: as the typed editors write values, a reference
    /// to nothing as None.</summary>
    private static string Written(object? value) => value is null ? Godot.GodotWording.None.Shown : Godot.GodotValueCell.Written(value);

    /// <summary>A keep's step of Unity's Undo, as an agent's steps there are named: keep Spinner.Speed of Wheel, keep 2 values
    /// of Wheel, keep 3 values.</summary>
    internal static string StepOf(IReadOnlyList<Godot.GodotTuned> values) =>
        values.Count == 1 ? $"keep {values[0].Label} of {values[0].NodeName}"
        : values.Select(v => v.Node).Distinct().Count() == 1 ? $"keep {Numbers.Said(values.Count)} values of {values[0].NodeName}"
        : $"keep {Numbers.Said(values.Count)} values";

    /// <summary>A value as a keep names it, its GameObject's and its own (Wheel.Spinner.Speed).</summary>
    internal static string NameOf(Godot.GodotTuned tuned) => $"{tuned.NodeName}.{tuned.Label}";

    /// <summary>A property of the GameObject last looked at closely by its component and path.</summary>
    private UnitySetting? Keyed(long element, string key) =>
        read.TryGetValue(element, out List<(PropertyValue Value, UnitySetting? Setting)>? shown) ? shown.Select(p => p.Setting).FirstOrDefault(s => s?.Key == key) : null;

    /// <summary>Each property of the GameObjects last looked at closely, with how it is set where it is.</summary>
    private readonly Dictionary<long, List<(PropertyValue Value, UnitySetting? Setting)>> read = [];

    /// <summary>A property as last read, the very value shown first, else one equal to it; null where none was read.</summary>
    private (PropertyValue Value, UnitySetting? Setting)? SettingOf(long element, PropertyValue value) =>
        !read.TryGetValue(element, out List<(PropertyValue Value, UnitySetting? Setting)>? shown) ? null
        : shown.FindIndex(p => ReferenceEquals(p.Value, value)) is >= 0 and int same ? shown[same]
        : shown.FindIndex(p => p.Value == value) is >= 0 and int equal ? shown[equal]
        : null;

    /// <summary>A GameObject's entity id as the package reads it.</summary>
    private static string Id(long element) => ((ulong)element).ToString(CultureInfo.InvariantCulture);

    /// <summary>Where the window's ids of the scenes begin, far from any GameObject's entity id.</summary>
    private const long SceneIds = long.MinValue;

    /// <summary>The scenes' ids in the tree read last.</summary>
    private HashSet<long> sceneIds = [];

    /// <summary>A GameObject's entity id as the package writes it, Unity's unsigned number kept whole in the tree's.</summary>
    private static long IdOf(JsonElement node) =>
        ulong.TryParse(JsonMembers.Text(node, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ? unchecked((long)id) : 0;

    /// <summary>How long input given over the game's frames (click, key, type, scroll) is waited for on a developer's machine.</summary>
    internal static readonly TimeSpan InputLimit = TimeSpan.FromSeconds(40);

    /// <summary>Input given the game through the package's Input System (click, key, type, scroll): what it came to, once the
    /// game has read it.</summary>
    internal Task<JsonElement> InputAsync(string method, System.Text.Json.Nodes.JsonObject parameters, CancellationToken cancel) =>
        AskAsync(method, parameters, InputLimit, cancel);

    /// <summary>The Game view as the game's cameras draw it, as a PNG, the package's pixels (RGBA, the bottom row first) laid
    /// top row first and opaque; with the Game view's own size, which it may be drawn smaller than.</summary>
    internal async Task<UnityPicture> PictureAsync()
    {
        JsonElement answer = await AskAsync("picture", []);
        int width = JsonMembers.Number(answer, "width") ?? 0;
        int height = JsonMembers.Number(answer, "height") ?? 0;
        byte[] rgba;
        try
        {
            rgba = Convert.FromBase64String(JsonMembers.Text(answer, "rgba") ?? string.Empty);
        }
        catch (FormatException misread)
        {
            throw new LiveAppException(UnityWording.SceneMisread(Name, RefusedException.Of(misread)));
        }
        if (width <= 0 || height <= 0 || rgba.Length != (long)width * height * 4)
        {
            throw new LiveAppException(UnityWording.SceneMisread(Name, Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"{Numbers.Said(rgba.Length)} bytes for {width}x{height} pixels"))));
        }
        byte[] png = await BackgroundWork.Run(() => Png(rgba, width, height));
        return new UnityPicture(png, width, height, JsonMembers.Number(answer, "viewWidth") ?? width, JsonMembers.Number(answer, "viewHeight") ?? height);
    }

    /// <summary>A PNG of pixels Unity read from the bottom row up.</summary>
    private static byte[] Png(byte[] rgba, int width, int height)
    {
        using WriteableBitmap bitmap = new(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Opaque);
        using (ILockedFramebuffer frame = bitmap.Lock())
        {
            for (int row = 0; row < height; row++)
            {
                Marshal.Copy(rgba, (height - 1 - row) * width * 4, frame.Address + (row * frame.RowBytes), width * 4);
            }
        }
        using MemoryStream png = new();
        bitmap.Save(png, PngBitmapEncoderOptions.Default);
        return png.ToArray();
    }

    /// <summary>How often the counters are read while someone looks at them.</summary>
    private static readonly TimeSpan MonitorsEvery = TimeSpan.FromSeconds(1);

    /// <summary>The next read of the counters, put off a second after each.</summary>
    private readonly Passenger.Editor.Debounce monitorReads;

    /// <summary>How many look at the counters: the Live Visual Tree while it shows, each agent's read while it waits.</summary>
    private int monitorsLooking;
    private bool monitorsShown;

    /// <summary>The counters as last read, null before.</summary>
    internal UnityMonitors? Monitors { get; private set; }

    public long? Frame => Monitors?.Frame;

    public Words? MonitorsSaid => Monitors?.Said;

    public IReadOnlyList<Passenger.Profiler.MetricReading> MonitorReadings => Monitors?.Readings() ?? [];

    public event EventHandler? MonitorsChanged;

    /// <summary>Its counters are read from Unity's profiler, not sent.</summary>
    public (Words Waiting, Words Coming) MonitorsCome => (UnityWording.WaitingForCounters(Name), UnityWording.CountersRead(Name));

    public void ShowMonitors(bool shown)
    {
        UiThread.Check();
        if (shown != monitorsShown)
        {
            monitorsShown = shown;
            Look(shown ? 1 : -1);
        }
    }

    /// <summary>The counters read each second until the one looking lets go.</summary>
    internal IDisposable LookAtMonitors()
    {
        Look(1);
        return new LookedAway(this);
    }

    private sealed class LookedAway(UnityPlayMode play) : IDisposable
    {
        private bool done;

        public void Dispose()
        {
            if (!done)
            {
                done = true;
                play.Look(-1);
            }
        }
    }

    private void Look(int by)
    {
        monitorsLooking += by;
        if (monitorsLooking > 0 && State == LiveAppState.Connected)
        {
            if (!monitorReads.IsWaiting)
            {
                monitorReads.Restart();
            }
        }
        else
        {
            monitorReads.Stop();
        }
    }

    /// <summary>The counters read, while someone looks and Play mode is up, and the next read put off a second; a read the
    /// package refuses (a moment it is busy) is tried again at the next.</summary>
    private async Task ReadMonitorsAsync()
    {
        if (monitorsLooking == 0 || State != LiveAppState.Connected)
        {
            return;
        }
        try
        {
            Monitors = UnityMonitors.Read(await AskAsync("counters", []));
            MonitorsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (LiveAppException)
        {
            // The next read, a second on, says it again where it lasts.
        }
        if (monitorsLooking > 0 && State == LiveAppState.Connected)
        {
            monitorReads.Restart();
        }
    }

    /// <summary>How often the frames Unity recorded are read, which has Unity go on recording: the package ends it two seconds
    /// after the last read.</summary>
    private static readonly TimeSpan FramesEvery = TimeSpan.FromMilliseconds(250);

    private readonly Passenger.Editor.Debounce frameReads;

    /// <summary>The profiler's recording Unity's frames go in, while one is under way.</summary>
    private Passenger.Profiler.GameRecording? recordingFrames;

    /// <summary>Has Unity record Play mode's frames into <paramref name="recording"/>, beside the profiler's samples of the
    /// editor, until it stops or Play mode ends; why it can't, where the project's copy of the package is older.</summary>
    internal Words? RecordFrames(Passenger.Profiler.GameRecording recording)
    {
        UiThread.Check();
        if (Editor.Package < PackageRecordsFrames)
        {
            return Refusals.UnityPackageRecordsNoFrames(Path.GetFileName(Editor.Project), Editor.Package);
        }
        recordingFrames = recording;
        recording.Stopped += (_, _) => UiThread.Post(() =>
        {
            if (recordingFrames == recording)
            {
                IdeErrors.Observe(EndFramesAsync());
            }
        });
        IdeErrors.Observe(ReadFramesAsync());
        return null;
    }

    /// <summary>The frames recorded since the last read, and the next read put off: one that fails (the editor held at a
    /// breakpoint, a moment unlinked) is tried again at the next.</summary>
    private async Task ReadFramesAsync()
    {
        if (recordingFrames is not { IsStopped: false } recording || State != LiveAppState.Connected)
        {
            return;
        }
        await FramesAsync(recording, on: true);
        if (recordingFrames == recording && State == LiveAppState.Connected)
        {
            frameReads.Restart();
        }
    }

    /// <summary>Ends Unity's recording, its last frames taken, before the profiler reads the run.</summary>
    internal async Task EndFramesAsync()
    {
        UiThread.Check();
        if (recordingFrames is not { } recording)
        {
            return;
        }
        recordingFrames = null;
        frameReads.Stop();
        if (State == LiveAppState.Connected)
        {
            await FramesAsync(recording, on: false).ConfigureAwait(false);
        }
    }

    /// <summary>How long the last frames are waited for: an editor too busy to answer ends its recording by itself.</summary>
    private static readonly TimeSpan FramesAnswer = TimeSpan.FromSeconds(3);

    private async Task FramesAsync(Passenger.Profiler.GameRecording recording, bool on)
    {
        try
        {
            UnityFrames.Take(await Editor.RequestAsync("frames", new() { ["on"] = on }, on ? UnityEditorLink.Answering : FramesAnswer, CancellationToken.None).ConfigureAwait(on), recording);
        }
        catch (Exception refused) when (refused is EditorRefused or EditorUnanswered or EditorBroke)
        {
            // The next read, a moment on, asks again; Play mode ended is told apart.
        }
        catch (Exception misread) when (misread is FormatException or IOException or ArgumentException)
        {
            IdeErrors.Write($"The frames {Name} recorded could not be read: {misread.Message}");
        }
    }

    /// <summary>What a GameObject's reference may name, as the package lists it: the loaded scenes' GameObjects or components
    /// of its type, then the project's assets of it, with each one's place, how many more there were, and the type.</summary>
    internal async Task<(IReadOnlyList<(UnityReference Reference, string Where)> Items, int Beyond, string Type)> ReferencesAsync(long element, string key)
    {
        UnitySetting setting = Keyed(element, key) ?? throw new LiveAppException(LiveTreeWords.NotAPropertyRead(key));
        JsonElement answer = await AskAsync("references", new() { ["id"] = Id(element), ["component"] = setting.Component, ["path"] = setting.Path });
        return ([.. JsonMembers.Items(answer, "items").Select(i => (UnityReference.Read(i), JsonMembers.Text(i, "where") ?? string.Empty))],
            JsonMembers.Number(answer, "beyond") ?? 0, JsonMembers.Text(answer, "type") ?? setting.Choices.FirstOrDefault() ?? string.Empty);
    }

    /// <summary>A list's items to set (<see cref="Godot.GodotItemsEditor"/>), named as its row is, each change sent whole and
    /// the list read again from the GameObject after.</summary>
    internal Godot.GodotItemsEditor ItemsEditor(long element, Godot.GodotProperty property, Godot.GodotHint hint, Godot.IGodotTuner tuner)
    {
        string named = read.GetValueOrDefault(element)?.FirstOrDefault(p => p.Setting?.Key == property.Name).Value is { } shown ? $"{shown.Owner}.{shown.Name}" : property.Name;
        return new Godot.GodotItemsEditor(named, property.Type, property.Value, hint, tuner, async value =>
        {
            await SetValueAsync(element, property.Name, value, settles: true);
            await DetailsAsync(element);
            return Keyed(element, property.Name) is { } now ? UnityValues.Typed(now)?.Value : value;
        }, () => tuner.Settled(element), (_, _) => new Avalonia.Controls.Border());
    }

    /// <summary>A request of the package, its refusal or silence said as the Live Visual Tree says an app's.</summary>
    private Task<JsonElement> AskAsync(string method, System.Text.Json.Nodes.JsonObject parameters) => AskAsync(method, parameters, UnityEditorLink.Answering, CancellationToken.None);

    private async Task<JsonElement> AskAsync(string method, System.Text.Json.Nodes.JsonObject parameters, TimeSpan limit, CancellationToken cancel)
    {
        UiThread.Check();
        if (State != LiveAppState.Connected)
        {
            throw new LiveAppException(LiveTreeWords.HasEnded(Name));
        }
        try
        {
            return await Editor.RequestAsync(method, parameters, limit, cancel);
        }
        catch (Exception refused) when (refused is EditorRefused or EditorUnanswered or EditorBroke)
        {
            throw new LiveAppException(((IWordedFailure)refused).Why);
        }
    }
}

/// <summary>A picture of a Unity Editor's Game view: the PNG, its size, and the Game view's, which it may be drawn smaller than.</summary>
internal sealed record UnityPicture(byte[] Png, int Width, int Height, int ViewWidth, int ViewHeight);

/// <summary>Where a value set in Play mode is kept outside it, as the package said: its object's id there (null where none
/// is, one made as the game ran) and its scene, and how the value is set.</summary>
internal sealed record UnityKept(string? Object, string? Scene, UnitySetting Setting);

/// <summary>What a keep came to, as the package answered or told it once Play mode stopped: waiting for Play mode to stop,
/// or the values kept by name, those refused each with why ("gone" where its object is no longer in its scene, else the
/// editor's words), the scenes saved and those left unsaved, holding other changes not saved.</summary>
internal sealed record UnityKeeping(bool Waiting, IReadOnlyList<string> Kept, IReadOnlyList<(string Name, string Why)> Refused, IReadOnlyList<string> Saved, IReadOnlyList<string> Unsaved)
{
    public static UnityKeeping Read(JsonElement answer) => new(JsonMembers.Bool(answer, "waiting") == true, [.. JsonMembers.Texts(answer, "kept")],
        [.. JsonMembers.Items(answer, "refused").Select(r => (JsonMembers.Text(r, "name") ?? string.Empty, JsonMembers.Text(r, "why") ?? string.Empty))],
        [.. JsonMembers.Texts(answer, "saved")], [.. JsonMembers.Texts(answer, "unsaved")]);

    /// <summary>What it came to, in words: values waiting for Play mode to stop, or kept in their scenes, each scene left unsaved
    /// said; and each value refused, with why.</summary>
    public (Words? Done, IReadOnlyList<Words> Refusals) Said()
    {
        List<Words> refusals = [.. Refused.Select(r => Godot.GodotWording.NotKept(r.Name, r.Why == "gone" ? UnityWording.GoneFromScene : Core.Words.Verbatim(r.Why)))];
        refusals.AddRange(Unsaved.Select(scene => UnityWording.KeptUnsaved(Path.GetFileName(scene))));
        IReadOnlyList<string> scenes = [.. Saved.Concat(Unsaved).Select(Path.GetFileName).OfType<string>().Distinct(StringComparer.Ordinal)];
        Words? said = Kept.Count == 0 ? null
            : Kept.Count == 1 ? Godot.GodotWording.KeptOne(Kept[0], scenes.Count == 1 ? scenes[0] : string.Join(", ", scenes))
            : Godot.GodotWording.KeptMany(Kept.Count, Plural.Listed(Core.Words.Names(scenes)));
        return (said, refusals);
    }
}
