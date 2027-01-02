using System.Globalization;
using Passenger.App.Editors;
using Passenger.App.Godot;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>A Godot project's C# symbols as its scenes name them: a script's method a connection calls, a <c>[Signal]</c>
/// delegate a connection is made to, an <c>[Export]</c> member a node or resource sets, and a script's class its scenes
/// load (<see cref="GodotNamed"/>); and as the code names them by Godot's other names, those its source generator writes
/// and the strings its calls take (<see cref="GodotNamesAsync"/>). Find Usages lists those places beside the code's, a C#
/// rename from any of the names renames them all in the one command of Undo the code's rename is, and a script whose file
/// a rename moves is followed by the scenes that load it, its <c>.uid</c> moving beside it.</summary>
internal sealed partial class CSharpAssist
{
    internal enum GodotKind
    {
        Method,
        Signal,
        Export,
        Script,
    }

    /// <summary>A symbol the scenes name: the scenes read from its declaring file, its class, what it is, and its name as the
    /// scenes write it (a signal's less EventHandler).</summary>
    internal sealed record GodotNamed(GodotRead Read, GodotClassFound Type, GodotKind Kind, string Name);

    /// <summary>What a symbol the server named is to the Godot scenes; null for one they never name, or one of no Godot project.</summary>
    internal async Task<GodotNamed?> GodotNamedAsync(NamedSymbol? named)
    {
        if (named is not { Id: { Length: > 2 } id, Path: { } declared } || context.CSharp is not { } csharp || csharp.GodotOf?.Invoke(PathNames.Canonical(declared)) is null
            || await csharp.GodotAsync(PathNames.Canonical(declared), CancellationToken.None) is not { } read)
        {
            return null;
        }
        string member = id[2..].Split('(')[0];
        int dot = member.LastIndexOf('.');
        string container = dot < 0 ? string.Empty : member[..dot];
        string name = member[(dot + 1)..];
        foreach (GodotClassFound type in read.Found.Classes)
        {
            if (id.StartsWith("T:", StringComparison.Ordinal) && member == type.FullName)
            {
                return new GodotNamed(read, type, GodotKind.Script, type.Name);
            }
            if (container != type.FullName)
            {
                continue;
            }
            if (id.StartsWith("M:", StringComparison.Ordinal))
            {
                return new GodotNamed(read, type, GodotKind.Method, name);
            }
            if (id.StartsWith("T:", StringComparison.Ordinal) && name.EndsWith("EventHandler", StringComparison.Ordinal) && type.Signals.Any(s => s.Name + "EventHandler" == name))
            {
                return new GodotNamed(read, type, GodotKind.Signal, name[..^"EventHandler".Length]);
            }
            if (id[0] is 'P' or 'F' && type.Exports.Any(e => e.Name == name))
            {
                return new GodotNamed(read, type, GodotKind.Export, name);
            }
        }
        return null;
    }

    /// <summary>Where the scenes name a symbol, by file: each connection calling a method or made to a signal, each node and
    /// resource setting an exported member (its key), each scene loading a script (its path); with each place's range.</summary>
    internal static IReadOnlyList<(string Path, string Text, IReadOnlyList<TextRange> Uses)> GodotUses(GodotNamed named)
    {
        GodotScenes scenes = named.Read.Scenes;
        IReadOnlyList<string> scripts = named.Type.Scripts;
        Dictionary<string, List<TextRange>> found = new(StringComparer.Ordinal);
        void Add(string res, int start, int end)
        {
            if (!found.TryGetValue(res, out List<TextRange>? list))
            {
                found[res] = list = [];
            }
            if (!list.Any(r => r.Start == start))
            {
                list.Add(new TextRange(start, end - start));
            }
        }
        HashSet<string> runs = [.. scripts.SelectMany(scenes.RunsOf).Select(r => r.Scene)];
        if (named.Kind is GodotKind.Method or GodotKind.Signal)
        {
            foreach (GodotChecks.Connected connected in runs.Order(StringComparer.Ordinal).SelectMany(scene => GodotChecks.Connections(scenes, scene)))
            {
                bool method = named.Kind == GodotKind.Method && connected.To?.Script is { } to && scripts.Contains(to) && connected.Connection.Method == named.Name;
                bool signal = named.Kind == GodotKind.Signal && connected.From?.Script is { } from && scripts.Contains(from) && connected.Connection.Signal == named.Name;
                if ((method || signal) && connected.Connection.Section.Attribute(method ? "method" : "signal")?.Value is { Plain: true } value)
                {
                    Add(connected.Scene, value.TextStart, value.TextEnd);
                }
            }
        }
        else if (named.Kind == GodotKind.Export)
        {
            foreach ((string scene, GodotTreeNode node) in scripts.SelectMany(scenes.RunsOf))
            {
                foreach ((string written, Passenger.Workspace.GodotNode section) in node.Written)
                {
                    if (section.Section.Property(named.Name) is { } property)
                    {
                        Add(written, property.NameStart, property.NameStart + named.Name.Length);
                    }
                }
            }
            foreach ((string res, GodotEntry property) in scenes.ResourceKeys(scripts.Contains, named.Name))
            {
                Add(res, property.NameStart, property.NameStart + named.Name.Length);
            }
        }
        else
        {
            foreach ((string res, GodotFile file) in scenes.Files)
            {
                foreach (GodotExternal external in file.Externals.Where(e => e.Path is { } path && scripts.Take(1).Contains(path)))
                {
                    if (external.Section.Attribute("path")?.Value is { Plain: true } value)
                    {
                        Add(res, value.TextStart, value.TextEnd);
                    }
                }
            }
        }
        return [.. found.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => (scenes.FileOf(f.Key) ?? f.Key, scenes.Files[f.Key].Text, (IReadOnlyList<TextRange>)f.Value))];
    }

    /// <summary>Where the scenes name the C# member at an offset (<see cref="GodotUses"/>) and where the code names it by
    /// Godot's other names for it (<see cref="GodotNamesAsync"/>), or every place a name of a kind at it is written
    /// (<see cref="KindUsesAsync"/>), as places for the Find window; none for a member neither does.</summary>
    internal async Task<IReadOnlyList<LspLocation>> GodotUsesAsync(OpenDocument document, LspDocument lsp, int offset)
    {
        if (GodotFileKinds.IsScript(document.Path))
        {
            return await GodotScriptUsesAsync(document, offset);
        }
        if (document.Language != Languages.Language.CSharp)
        {
            return [];
        }
        using ChangeTracker waited = new(document.Text);
        if (await GodotKindAtAsync(document, offset) is { } kind)
        {
            return await KindUsesAsync(kind);
        }
        GodotNamesFound? names = await GodotNamesAsync(document, lsp, waited.MapOffset(offset), uses: true);
        IReadOnlyList<LspLocation> scenes = GodotLocations(await GodotNamedAsync(names?.Symbol ?? await lsp.SymbolAtAsync(waited.MapOffset(offset))));
        return names is null ? scenes : [.. scenes, .. names.Uses.Select(u => new LspLocation(DocumentUris.FromPath(u.Path),
            new LspRange(new LspPosition(u.At.Line, u.At.Character), new LspPosition(u.End.Line, u.End.Character))))];
    }

    /// <summary>The uses of a GDScript's member at an offset of the script declaring it beside the scripts: the scenes'
    /// connections and keys, the C# strings naming it (<see cref="GodotScriptNamedAsync"/>), as places for the Find window.</summary>
    internal Task<IReadOnlyList<LspLocation>> GodotScriptUsesOfAsync(OpenDocument document, int offset) => GodotScriptUsesAsync(document, offset);

    /// <summary>The uses of a GDScript's member at an offset (<see cref="GodotScriptNamedAsync"/>), as places for the Find window.</summary>
    private async Task<IReadOnlyList<LspLocation>> GodotScriptUsesAsync(OpenDocument document, int offset) =>
        await GodotScriptNamedAsync(document, offset) is { } named ? [.. named.Scenes, .. named.Code] : [];

    /// <summary>The places beside the scripts that name a GDScript's member at an offset (<see cref="GodotScriptNamedAsync"/>):
    /// each scene's connection (unless <paramref name="withScenes"/> is false) and each C# string, by file and line, for a
    /// refactoring that cannot follow them; a call whose arguments a change of signature rewrites aside when
    /// <paramref name="followingCalls"/>.</summary>
    internal async Task<IReadOnlyList<Passenger.Workspace.GDScript.GDScriptPlace>> GodotScriptElsewhereAsync(OpenDocument document, int offset, bool followingCalls = false,
        bool withScenes = true)
    {
        if (await GodotScriptNamedWithCallsAsync(document, offset) is not { } named)
        {
            return [];
        }
        static Passenger.Workspace.GDScript.GDScriptPlace Placed(LspLocation at, Words what) =>
            new(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(DocumentUris.ToPath(at.Uri))}:{at.Range.Start.Line + 1}"), 0, 0, what);
        return [.. named.Scenes.Where(_ => withScenes).Select(s => Placed(s, GodotWording.SceneConnectionNamesIt)),
            .. named.Code.Where((_, i) => !followingCalls || named.Calls[i].Rest is null).Select(c => Placed(c, GodotWording.CSharpStringNamesIt))];
    }

    /// <summary>The edits a GDScript member's C# calls by its name take as its signature changes: each call's arguments after
    /// the name (<c>Call("f", 1, 2)</c>, <c>EmitSignal("s", 1)</c>) given as <paramref name="rearranged"/> makes them, by
    /// file, in the server's places.</summary>
    internal async Task<IReadOnlyList<PlacedEdits>> GodotScriptCallEditsAsync(OpenDocument document, int offset, Func<IReadOnlyList<string>, IReadOnlyList<string>> rearranged) =>
        await GodotScriptNamedWithCallsAsync(document, offset) is { } named
            ? [.. named.Calls.Where(c => c.Rest is not null).GroupBy(c => c.File, PathNames.Comparer).Select(file => new PlacedEdits(file.Key, [.. file.Select(c =>
            {
                IReadOnlyList<string> made = rearranged(c.Rest!.Arguments);
                return new LspTextEdit(new LspRange(new LspPosition(c.Rest.From.Line, c.Rest.From.Character), new LspPosition(c.Rest.To.Line, c.Rest.To.Character)),
                    string.Concat(made.Select(a => ", " + a)));
            })]))]
            : [];

    /// <summary>Where the project's files set an exported variable of a GDScript (<paramref name="script"/>, a res:// path) on a
    /// node or resource whose class takes in the script, by file and line, for Safe Delete to refuse.</summary>
    internal async Task<IReadOnlyList<Passenger.Workspace.GDScript.GDScriptPlace>> GodotSetsAsync(string path, string script, string property)
    {
        if (context.GodotOf(path) is not ({ } index, { } folder))
        {
            return [];
        }
        GodotScenes scenes = await index.ScenesAsync(folder);
        return await BackgroundWork.Run(() =>
        {
            List<Passenger.Workspace.GDScript.GDScriptPlace> sets = [];
            foreach (string scene in scenes.Files.Where(f => f.Value.Header?.Tag == "gd_scene").Select(f => f.Key).Order(StringComparer.Ordinal))
            {
                foreach (GodotTreeNode node in scenes.Tree(scene)?.Below() ?? [])
                {
                    if (GodotChecks.ChainOf(scenes, node)?.Runs(script) != true)
                    {
                        continue;
                    }
                    foreach ((string written, Passenger.Workspace.GodotNode at) in node.Written.Where(w => w.Node.Section.Properties.Any(p => p.Key == property)))
                    {
                        sets.Add(new(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(scenes.FileOf(written) ?? written)}:{at.Section.Line + 1}"), 0, 0, GodotWording.SceneSetsItOn(Words.Verbatim(node.Name))));
                    }
                }
            }
            foreach ((string res, GodotEntry key) in scenes.ResourceKeys(s => TakesIn(scenes, s, script), property))
            {
                sets.Add(new(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(scenes.FileOf(res) ?? res)}:{scenes.Files[res].LineOf(key.KeyStart) + 1}"), 0, 0, GodotWording.ResourceSetsIt));
            }
            return (IReadOnlyList<Passenger.Workspace.GDScript.GDScriptPlace>)[.. sets.Distinct()];
        });
    }

    /// <summary>The functions the scenes' connections of a GDScript's signal (of <paramref name="script"/>, a res:// path) call,
    /// and the connections a change of its parameters can't follow (<see cref="GodotChecks.SignalHandlers"/>).</summary>
    internal async Task<(IReadOnlyList<Passenger.Workspace.GDScript.GDScriptHandler> Handlers, IReadOnlyList<Passenger.Workspace.GDScript.GDScriptPlace> Unfollowed)> GodotSignalHandlersAsync(
        string path, string script, string signal)
    {
        if (context.GodotOf(path) is not ({ } index, { } folder))
        {
            return ([], []);
        }
        GodotScenes scenes = await index.ScenesAsync(folder);
        return await BackgroundWork.Run(() => GodotChecks.SignalHandlers(scenes, script, signal));
    }

    /// <summary>The edits a GDScript's member's uses beside its own language's take as it is renamed to <paramref name="name"/>
    /// (<see cref="GodotScriptNamedAsync"/>): each scene's connection's method or signal and each string of the C# naming it,
    /// by file, in the server's places.</summary>
    internal async Task<IReadOnlyList<PlacedEdits>> GodotScriptRenameAsync(OpenDocument document, int offset, string name) =>
        await GodotScriptNamedWithCallsAsync(document, offset) is { } named
            ? [.. named.Scenes.Concat(named.Sets).Concat(named.Code).GroupBy(u => DocumentUris.ToPath(u.Uri), PathNames.Comparer)
                .Select(file => new PlacedEdits(file.Key, [.. file.Select(u => new LspTextEdit(u.Range, name))], named.Read.ResPathOf(file.Key) is { } res && named.Read.Files.TryGetValue(res, out GodotFile? read) ? read.Text : null))]
            : [];

    /// <summary>The project files of the projects building a Godot project's game, as the extension is told them.</summary>
    private IReadOnlyList<string> GodotBuilding(string folder) => context.CSharp?.GodotProjects?.Invoke(folder) ?? [];

    /// <summary>The uses of a GDScript's member at an offset (the name there, where its class, it or a script it extends,
    /// declares one) beside its own language's: each scene's connection calling it or made to it, and each key setting it as a
    /// variable, on a node whose class takes in the declaring script, and each string of the project's C# naming it on a node
    /// the code tells is one (<see cref="Handlers.GodotNameStrings"/>); null for an offset on no such member.</summary>
    private async Task<(IReadOnlyList<LspLocation> Scenes, IReadOnlyList<LspLocation> Code)?> GodotScriptNamedAsync(OpenDocument document, int offset) =>
        await GodotScriptNamedWithCallsAsync(document, offset) is { } named ? ([.. named.Scenes, .. named.Sets], named.Code) : null;

    /// <summary><see cref="GodotScriptNamedAsync"/> with the scenes' connections apart from their keys setting a variable,
    /// and the C# uses as the extension gave them, each call's arguments after the name among them.</summary>
    private async Task<(IReadOnlyList<LspLocation> Scenes, IReadOnlyList<LspLocation> Sets, IReadOnlyList<LspLocation> Code, IReadOnlyList<GodotKindUse> Calls, GodotScenes Read)?>
        GodotScriptNamedWithCallsAsync(OpenDocument document, int offset)
    {
        TextSnapshot text = document.Text.Snapshot;
        int at = Math.Clamp(offset, 0, text.Length);
        int start = GDScriptAssist.NameStart(text, at);
        int end = GDScriptAssist.NameEnd(text, at);
        if (end == start || context.GodotOf(document.Path) is not ({ } index, { } folder))
        {
            return null;
        }
        string name = text.GetText(start, end - start);
        GodotScenes scenes = await index.ScenesAsync(folder);
        if (scenes.ResPathOf(document.Path) is not { } res
            || await BackgroundWork.Run(() => scenes.ChainOf(res) is var chain ? chain.Find(GodotScriptKind.Function, name) ?? chain.Find(GodotScriptKind.Signal, name)
                ?? chain.Find(GodotScriptKind.Variable, name) ?? chain.Find(GodotScriptKind.Constant, name) : null) is not ({ } script, { } member))
        {
            return null;
        }
        IReadOnlyList<LspLocation> uses = [.. await BackgroundWork.Run(() => SceneUses(scenes, script, member))];
        IReadOnlyList<LspLocation> sets = member.Kind == GodotScriptKind.Variable ? [.. await BackgroundWork.Run(() => SceneSets(scenes, script, member.Name))] : [];
        if (member.Kind is not (GodotScriptKind.Function or GodotScriptKind.Signal or GodotScriptKind.Variable) || context.CSharp?.Session is not { } session)
        {
            return (uses, sets, [], [], scenes);
        }
        GodotNameKind kind = member.Kind switch { GodotScriptKind.Function => GodotNameKind.Method, GodotScriptKind.Signal => GodotNameKind.Signal, _ => GodotNameKind.Property };
        GodotKindUses found;
        try
        {
            found = await session.ExtensionAsync<GodotKindUses>(Handlers.GodotNameStrings, new GodotNameStringsAsked(folder, kind, name, GodotBuilding(folder)));
        }
        catch (LanguageServerFailed)
        {
            return (uses, sets, [], [], scenes);
        }
        List<GodotKindUse> calls = [.. found.Uses.Where(u => GodotChecks.Told(scenes, u.Scripts, u.Node, u.Export).Told.Any(n => GodotChecks.ChainOf(scenes, n)?.Runs(script) == true))];
        return (uses, sets, [.. calls.Select(u => new LspLocation(DocumentUris.FromPath(u.File), new LspRange(new LspPosition(u.At.Line, u.At.Character), new LspPosition(u.End.Line, u.End.Character))))],
            calls, scenes);

        // Each scene's connection naming the member as its method or signal, on a node whose class takes in its script.
        static IEnumerable<LspLocation> SceneUses(GodotScenes scenes, string script, GodotScriptDeclared member)
        {
            bool method = member.Kind == GodotScriptKind.Function;
            if (!method && member.Kind != GodotScriptKind.Signal)
            {
                yield break;
            }
            foreach ((string scene, GodotFile file) in scenes.Files.Where(f => f.Value.Header?.Tag == "gd_scene").OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                ServerLines? lines = null;
                foreach (GodotChecks.Connected connected in GodotChecks.Connections(scenes, scene))
                {
                    GodotTreeNode? node = method ? connected.To : connected.From;
                    if ((method ? connected.Connection.Method : connected.Connection.Signal) != member.Name || node is null || GodotChecks.ChainOf(scenes, node)?.Runs(script) != true
                        || connected.Connection.Section.Attribute(method ? "method" : "signal")?.Value is not { } value || scenes.FileOf(scene) is not { } path)
                    {
                        continue;
                    }
                    lines ??= ServerLines.Of(TextSnapshot.From(file.Text));
                    yield return new LspLocation(DocumentUris.FromPath(path), lines.RangeOf(new TextRange(value.TextStart, value.TextEnd - value.TextStart)));
                }
            }
        }
    }

    /// <summary>Whether a script of a resource is a GDScript whose class takes in another.</summary>
    private static bool TakesIn(GodotScenes scenes, string running, string script) => GodotFileKinds.IsScript(running) && scenes.ChainOf(running).Runs(script);

    /// <summary>Each key of the project's files setting a GDScript's variable (<paramref name="script"/>, a res:// path) on a
    /// node whose class takes in the script, its section's own or a scene's instancing it, or on a resource whose does, each once.</summary>
    private static IEnumerable<LspLocation> SceneSets(GodotScenes scenes, string script, string variable)
    {
        HashSet<(string, int)> seen = [];
        Dictionary<string, ServerLines> lines = new(StringComparer.Ordinal);
        foreach (string scene in scenes.Files.Where(f => f.Value.Header?.Tag == "gd_scene").Select(f => f.Key).Order(StringComparer.Ordinal))
        {
            foreach (GodotTreeNode node in scenes.Tree(scene)?.Below() ?? [])
            {
                if (GodotChecks.ChainOf(scenes, node)?.Runs(script) != true)
                {
                    continue;
                }
                foreach ((string written, Passenger.Workspace.GodotNode at) in node.Written)
                {
                    foreach (GodotEntry key in at.Section.Properties.Where(p => p.Key == variable))
                    {
                        if (Placed(written, key) is { } place)
                        {
                            yield return place;
                        }
                    }
                }
            }
        }
        foreach ((string res, GodotEntry key) in scenes.ResourceKeys(s => TakesIn(scenes, s, script), variable))
        {
            if (Placed(res, key) is { } place)
            {
                yield return place;
            }
        }

        LspLocation? Placed(string written, GodotEntry key)
        {
            if (!seen.Add((written, key.KeyStart)) || scenes.FileOf(written) is not { } path || !scenes.Files.TryGetValue(written, out GodotFile? file))
            {
                return null;
            }
            ServerLines read = lines.TryGetValue(written, out ServerLines? kept) ? kept : lines[written] = ServerLines.Of(TextSnapshot.From(file.Text));
            return new LspLocation(DocumentUris.FromPath(path), read.RangeOf(new TextRange(key.NameStart, variable.Length)));
        }
    }

    internal static IReadOnlyList<LspLocation> GodotLocations(GodotNamed? named) => named is null ? [] : [.. GodotUses(named).SelectMany(file =>
    {
        ServerLines lines = ServerLines.Of(TextSnapshot.From(file.Text));
        string uri = DocumentUris.FromPath(file.Path);
        return file.Uses.Select(use => new LspLocation(uri, lines.RangeOf(use)));
    })];

    /// <summary>The edits the scenes take as a C# symbol they name is renamed to <paramref name="name"/>: a connection's method
    /// or signal, an exported member's key where it is set; or why the rename cannot follow them (a <c>[Signal]</c> delegate's
    /// name that would not end with EventHandler, which Godot's source generator needs). None for a script's class, whose
    /// scenes follow its file instead (<see cref="MovesFollowAsync"/>).</summary>
    internal async Task<(IReadOnlyList<PlacedEdits> Files, string? Problem)> GodotRenameAsync(NamedSymbol? symbol, string name)
    {
        if (await GodotNamedAsync(symbol) is not { Kind: not GodotKind.Script } named)
        {
            return ([], null);
        }
        string written = name;
        if (named.Kind == GodotKind.Signal)
        {
            if (!name.EndsWith("EventHandler", StringComparison.Ordinal) || name.Length == "EventHandler".Length)
            {
                return ([], $"{named.Name}EventHandler is a [Signal] delegate, whose name ends with EventHandler for Godot's source generator");
            }
            written = name[..^"EventHandler".Length];
        }
        return ([.. GodotUses(named).Select(file =>
        {
            ServerLines lines = ServerLines.Of(TextSnapshot.From(file.Text));
            return new PlacedEdits(file.Path, [.. file.Uses.Select(use => new LspTextEdit(lines.RangeOf(use), written))], file.Text);
        })], null);
    }

    /// <summary>The member of a Godot script's code at an offset by any name Godot knows it by (<see cref="GodotGenerated"/>):
    /// its own, one Godot's source generator writes for it, or a string Godot's calls take; with its uses by those other
    /// names when <paramref name="uses"/>. Null for an offset on none, and in a file of no Godot project.</summary>
    internal Task<GodotNamesFound?> GodotNamesAsync(OpenDocument document, LspDocument lsp, int offset, bool uses) =>
        document.Language == Languages.Language.CSharp ? GodotNamesAsync(document.Path, lsp, offset, uses) : Task.FromResult<GodotNamesFound?>(null);

    /// <summary>As <see cref="GodotNamesAsync(OpenDocument, LspDocument, int, bool)"/>, in a C# file open or not.</summary>
    internal async Task<GodotNamesFound?> GodotNamesAsync(string path, LspDocument lsp, int offset, bool uses)
    {
        if (context.CSharp?.GodotOf?.Invoke(path) is null)
        {
            return null;
        }
        try
        {
            GodotNamesFound found = await lsp.ExtensionAsync<GodotNamesFound>(Handlers.GodotNames, new GodotNamesAsked(lsp.PlaceOf(offset), uses));
            return found.Symbol is null ? null : found;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>What a Godot script's member renamed from one of its names to <paramref name="name"/> is called: the code's
    /// own name (a signal's delegate's, ending with EventHandler as Godot's source generator needs) and the name Godot
    /// knows it by, which its other names take; or why the name cannot be.</summary>
    internal static (string Own, string Written, string? Problem) GodotRenamed(GodotNamesFound found, string name)
    {
        const string handler = "EventHandler";
        const string emit = "EmitSignal";
        if (found.Kind != GodotNameKind.Signal)
        {
            return (name, name, null);
        }
        return found.Via switch
        {
            GodotNameVia.Own when !name.EndsWith(handler, StringComparison.Ordinal) || name.Length == handler.Length =>
                (name, name, $"{found.Written}{handler} is a [Signal] delegate, whose name ends with {handler} for Godot's source generator"),
            GodotNameVia.Own => (name, name[..^handler.Length], null),
            GodotNameVia.Emit when !name.StartsWith(emit, StringComparison.Ordinal) || name.Length == emit.Length =>
                (name, name, $"{emit}{found.Written} is what Godot's source generator writes to emit the signal {found.Written}, so its name starts with {emit}"),
            GodotNameVia.Emit => (name[emit.Length..] + handler, name[emit.Length..], null),
            _ => (name + handler, name, null),
        };
    }

    /// <summary>The edits a Godot script's member's other names take as it is renamed to <paramref name="written"/>, by
    /// file, in the server's places.</summary>
    internal static IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> GodotNameEdits(GodotNamesFound found, string written) =>
        [.. found.Uses.GroupBy(u => u.Path, PathNames.Comparer).Select(file => (file.Key, (IReadOnlyList<LspTextEdit>)[.. file.Select(u =>
            new LspTextEdit(new LspRange(new LspPosition(u.At.Line, u.At.Character), new LspPosition(u.End.Line, u.End.Character)), u.Before + written))]))];

    /// <summary>Where Go to Declaration goes from a member Godot's source generator writes for a script, to the member of
    /// the code it stands for: <c>SignalName.X</c> and a <c>[Signal]</c>'s event <c>X</c> to the delegate XEventHandler,
    /// <c>MethodName.X</c> and <c>PropertyName.X</c> to X; null where the server's places are not all a generator's, or the
    /// symbol is none of those.</summary>
    private async Task<Declared?> GodotGeneratedDeclaredAsync(LspDocument lsp, OpenDocument document, int offset, IReadOnlyList<LspLocation> found)
    {
        if (found.Count == 0 || !found.All(f => DocumentUris.GeneratedName(f.Uri) is not null) || context.CSharp is not { Session: { } session } csharp
            || csharp.GodotOf?.Invoke(document.Path) is null || await lsp.SymbolAtAsync(offset) is not { Id: { Length: > 2 } id })
        {
            return null;
        }
        string member = id[2..].Split('(')[0];
        int dot = member.LastIndexOf('.');
        string container = dot < 0 ? string.Empty : member[..dot];
        int inner = container.LastIndexOf('.');
        string owner = inner < 0 ? container : container[..inner];
        string named = member[(dot + 1)..];
        string? declared = (id[0], inner < 0 ? container : container[(inner + 1)..]) switch
        {
            ('F', "SignalName") => $"{Simple(owner)}.{named}EventHandler",
            ('F', "MethodName" or "PropertyName") => $"{Simple(owner)}.{named}",
            ('E', _) when container.Length > 0 => $"{Simple(container)}.{named}EventHandler",
            _ => null,
        };
        if (declared is null)
        {
            return null;
        }
        SymbolsFound symbols;
        try
        {
            symbols = await session.SymbolsNamedAsync(declared, 5);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
        IReadOnlyList<LspLocation> places = [.. symbols.Symbols.Where(s => s.Path is not null && s.At is not null && !GeneratedCode.IsCopy(s.Path))
            .Select(s => new LspLocation(DocumentUris.FromPath(s.Path!), new LspRange(new LspPosition(s.At!.Line, s.At.Character), new LspPosition(s.At.Line, s.At.Character))))];
        return places.Count == 0 ? null : new Declared(places, Refusals.NoDeclaration);

        static string Simple(string full) => full[(full.LastIndexOf('.') + 1)..];
    }

    /// <summary>Why a Godot project's files must not take edits placed in them as they were read: the words for the first
    /// whose text is another now (<see cref="WorkspaceEdits.OutOfDateAsync"/>), saved before the folder's watcher told of it.
    /// The index reads it again at once, so that a command's next attempt (<paramref name="patience"/>) finds its places in
    /// it as it is. Null when each is as read.</summary>
    internal async Task<Words?> GodotOutOfDateAsync(IReadOnlyList<PlacedEdits> files, Asked? asked, Patience? patience)
    {
        if (await WorkspaceEdits.OutOfDateAsync(context.Editors, files, asked) is not { } path)
        {
            return null;
        }
        context.GodotScenes?.Invoke()?.FilesChanged([path]);
        Words said = Refusals.ChangedSinceRead(Words.Verbatim(Path.GetFileName(path)));
        return patience?.Behind([path], null, said, said) ?? said;
    }

    /// <summary>Why a rename of a Godot name must not change files as it read them (<paramref name="read"/>, each file's text
    /// by its path), the index told at once (<see cref="GodotOutOfDateAsync"/>); null when each is as read.</summary>
    private async Task<Words?> GodotBehindAsync(IReadOnlyDictionary<string, string> read, string old, Patience? patience) =>
        await GodotOutOfDateAsync([.. read.Select(r => new PlacedEdits(r.Key, [], r.Value))], null, patience) is { } unread ? Refusals.NotRenamed(Words.Verbatim(old), unread) : null;

    /// <summary>Why a rename stopped at a file whose text is not what it was told of, a language server's places in it or the
    /// index's: the file waited for by <paramref name="patience"/> before the next attempt.</summary>
    private static Words Overtaken(string file, string old, Patience? patience)
    {
        Words said = Refusals.ChangedAsRead(old, Path.GetFileName(file));
        return patience?.Behind([file], null, said, said) ?? said;
    }

    /// <summary>The Godot projects' files following files and folders of theirs moved within a command, the moves made, their
    /// .uid and .import with them (<paramref name="companions"/>, <see cref="MovesFollowAsync"/>): each res:// path naming one
    /// written anew in the texts and C# strings (<see cref="GodotFollowedAsync"/>), the binary scenes and resources and the uid
    /// caches following (<see cref="GodotRewriteAsync"/>). Null once they follow, else why one could not; what Passenger
    /// cannot rewrite said into <paramref name="left"/>.</summary>
    private async Task<Words?> GodotFollowAsync(IReadOnlyList<(string From, string To)> moved, IReadOnlyList<(string From, string To)> companions,
        CommandHistory.Recording recording, List<string> left)
    {
        if (moved.Count == 0 || context.GodotScenes?.Invoke() is not { } index || !moved.Any(m => index.GameOf(m.To) is not null))
        {
            return null;
        }
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        GodotFollowed followed = await GodotFollowedAsync(index, moved, companions);
        left.AddRange(followed.Left);
        return await FollowedAsync(followed.Files, recording, asked) ?? await GodotRewriteAsync(followed.Binary, followed.Projects, recording);
    }

    /// <summary>What the Godot projects' files take once files and folders of theirs moved (<see cref="GodotFollowedAsync"/>):
    /// the texts' edits by file, the binary files rewritten, each project's moves by res:// path, and why a binary file was
    /// left as it was.</summary>
    private sealed record GodotFollowed(IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> Files,
        IReadOnlyList<GodotRewritten> Binary, IReadOnlyList<(string Folder, IReadOnlyList<(string From, string To)> Paths)> Projects, IReadOnlyList<string> Left);

    /// <summary>The edits the Godot projects' files take once files and folders of theirs have moved (already made, the .uid and .import beside
    /// each moved with them, <paramref name="companions"/>): every res:// path naming one, or a file inside a moved folder, written anew in each
    /// scene, resource, GDScript, shader's <c>#include</c>, .import moved, project.godot, export_presets.cfg and C# string
    /// (<see cref="GodotCodePaths"/>; the server asked only of code from outside its projects' folders), by file at its path now, in the server's
    /// places; and the binary scenes and resources rewritten (<see cref="GodotBinaryMoved"/>), and why any was left as it was.</summary>
    private async Task<GodotFollowed> GodotFollowedAsync(GodotSceneIndex index, IReadOnlyList<(string From, string To)> moved, IReadOnlyList<(string From, string To)> companions)
    {
        List<(string, IReadOnlyList<LspTextEdit>)> files = [];
        List<GodotRewritten> binary = [];
        List<(string, IReadOnlyList<(string, string)>)> projects = [];
        List<string> left = [];
        Func<string, string?> godotOf = index.GameOf;
        OpenTexts open = context.Editors.Texts();
        // The index takes the moves in first, so the scenes are read where they are now.
        index.CameOrWent([.. moved.Concat(companions).SelectMany(m => new[] { m.From, m.To })]);
        foreach (IGrouping<string, (string From, string To)> project in moved.Where(m => godotOf(m.To) is { } folder && PathNames.Same(godotOf(m.From) ?? string.Empty, folder))
            .GroupBy(m => godotOf(m.To)!, PathNames.Comparer))
        {
            string folder = project.Key;
            List<(string From, string To)> paths = [];
            foreach ((string from, string to) in project)
            {
                bool isFolder = Directory.Exists(to);
                if (GodotResPaths.Of(folder, from) is { } was && GodotResPaths.Of(folder, to) is { } now)
                {
                    paths.Add(isFolder ? (was + "/", now + "/") : (was, now));
                }
            }
            if (paths.Count == 0)
            {
                continue;
            }
            projects.Add((folder, paths));
            GodotScenes scenes = await index.ScenesAsync(folder);
            // Each text the moves reach, where it is read from and its path once every move is made: the scenes, project.godot, the .import files moved.
            List<(string Path, string From)> texts = [.. scenes.Files.Keys.Select(scenes.FileOf).OfType<string>().Select(f => (f, f)), (Path.Combine(folder, "project.godot"), Path.Combine(folder, "project.godot")),
                .. companions.Where(c => c.To.EndsWith(".import", StringComparison.OrdinalIgnoreCase) && PathNames.IsUnder(c.To, folder)).Select(c => (c.To, c.To))];
            // A script's or shader's text is read at its path now, its paths written from the folder it was in.
            List<(string Path, string Res)> scripts = [.. scenes.Texts.Keys.Where(res => GodotFileKinds.IsScript(res) || GodotFileKinds.IsShader(res))
                .Select(res => (Path: scenes.FileOf(res), res)).Where(s => s.Path is not null).Select(s => (s.Path!, s.res))];
            List<(string, string)> back = [.. paths.Select(p => (p.To, p.From))];
            string Was(string res) => GodotScenes.Moved(back, res) ?? res;
            string presets = Path.Combine(folder, GodotExports.FileName);
            // The game's own folder, and those of the projects built into it, which may stand beside or above it.
            string[] coded = [folder, .. GodotBuilding(folder).Select(p => PathNames.Canonical(Path.GetDirectoryName(p)!)).Where(p => !PathNames.IsUnder(p, folder))];
            HashSet<string> code = await BackgroundWork.Run(() => coded.SelectMany(from => FolderWalk.Files(from, built: true)).Where(f => PathNames.HasExtension(f, [".cs"])).ToHashSet(PathNames.Comparer));
            IReadOnlyList<(string Path, string Text, IReadOnlyList<TextEdit> Edits)> edited = await BackgroundWork.Run(() => (IReadOnlyList<(string, string, IReadOnlyList<TextEdit>)>)
                [.. texts.Select(t => (t.Path, Text: open.Text(t.From))).Where(t => t.Text is not null)
                    .Select(t => (t.Path, t.Text!, GodotScenes.MovedEdits(GodotFile.Parse(t.Text!), paths, Was(GodotResPaths.Of(folder, t.Path) ?? GodotResPaths.Scheme)))).Where(t => t.Item3.Count > 0),
                .. scripts.Select(s => (s.Path, s.Res, Text: open.Text(s.Path))).Where(s => s.Text is not null)
                    .Select(s => (s.Path, s.Text!, GodotFileKinds.IsScript(s.Res) ? GodotScenes.MovedScriptEdits(s.Text!, Was(s.Res), paths) : GodotScenes.MovedShaderEdits(s.Text!, Was(s.Res), paths)))
                    .Where(s => s.Item3.Count > 0),
                .. code.Select(c => (c, Text: open.Text(c))).Where(c => c.Text is not null).Select(c => (c.c, c.Text!, GodotCodePaths.MovedEdits(c.Text!, paths))).Where(c => c.Item3.Count > 0),
                .. open.Text(presets) is { } exported && GodotExports.MovedEdits(exported, paths) is { Count: > 0 } followed ? [(presets, exported, followed)]
                    : Array.Empty<(string, string, IReadOnlyList<TextEdit>)>()]);
            foreach ((string path, string text, IReadOnlyList<TextEdit> edits) in edited)
            {
                ServerLines lines = ServerLines.Of(TextSnapshot.From(text));
                files.Add((path, [.. edits.Select(e => new LspTextEdit(lines.RangeOf(new TextRange(e.Start, e.Length)), e.Text))]));
            }
            IReadOnlyList<string> listed = index.FilesUnder(folder);
            (IReadOnlyList<GodotRewritten> rewritten, IReadOnlyList<string> unread) = await BackgroundWork.Run(() => GodotBinaryMoved(folder, listed, moved, paths, Was));
            binary.AddRange(rewritten);
            left.AddRange(unread);
            if (context.CSharp?.Session is { } session)
            {
                GodotPathsFound found;
                try
                {
                    found = await session.ExtensionAsync<GodotPathsFound>(Handlers.GodotPaths, new GodotPathsAsked(folder, [.. paths.Select(p => p.From)], GodotBuilding(folder)));
                }
                catch (LanguageServerFailed)
                {
                    continue;
                }
                // A C# file moved itself is written where it went, which the server may not know yet; those read above are written already.
                string Now(string file) => PathNames.AfterMoves(file, moved);
                files.AddRange(found.Uses.Where(u => GodotScenes.Moved(paths, u.Path) is not null && !code.Contains(Now(u.File))).GroupBy(u => Now(u.File), PathNames.Comparer).Select(file => (file.Key,
                    (IReadOnlyList<LspTextEdit>)[.. file.Select(u => new LspTextEdit(new LspRange(new LspPosition(u.At.Line, u.At.Character), new LspPosition(u.End.Line, u.End.Character)),
                        GodotScenes.Moved(paths, u.Path)!))])));
            }
        }
        return new GodotFollowed(files, binary, projects, left);
    }

    /// <summary>The scenes and resources in Godot's binary format of a project's files (<paramref name="listed"/>, by the index,
    /// taken where the moves left each whether or not it has heard of them) rewritten for its files' and folders' moves
    /// (<paramref name="paths"/>, by res:// path; <paramref name="was"/>, a res:// path before them): those whose bytes changed,
    /// and why each Passenger cannot rewrite was left as it was. Off the window's thread; a file it cannot read passed over.</summary>
    private static (IReadOnlyList<GodotRewritten> Rewritten, IReadOnlyList<string> Left) GodotBinaryMoved(string folder, IReadOnlyList<string> listed,
        IReadOnlyList<(string From, string To)> moved, IReadOnlyList<(string From, string To)> paths, Func<string, string> was)
    {
        List<GodotRewritten> rewritten = [];
        List<string> left = [];
        IEnumerable<string> now = listed.Select(f => File.Exists(f) ? f : PathNames.AfterMoves(f, moved));
        foreach (string path in now.Concat(moved.Select(m => m.To)).Where(f => !GodotFileKinds.IsText(f) && !GodotUids.IsBeside(f)).Distinct(PathNames.Comparer))
        {
            try
            {
                if (GodotBinaryOf(path) is not { } bytes || GodotResPaths.Of(folder, path) is not { } res)
                {
                    continue;
                }
                byte[]? after = GodotScenes.MovedBinary(bytes, paths, was(res), out string? unread);
                if (after is not null && after != bytes)
                {
                    string before = PathNames.BeforeMoves(path, moved);
                    rewritten.Add(new GodotRewritten(before, path, bytes, after));
                }
                else if (unread is not null)
                {
                    left.Add($"{PathNames.Relative(path, folder)} is left as it was: {unread}");
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // One gone or held since the listing names nothing the moves reach.
            }
        }
        return (rewritten, left);
    }

    /// <summary>A file's bytes where they begin as Godot's binary format does; null for any other file, and a link.</summary>
    private static byte[]? GodotBinaryOf(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).LinkTarget is not null)
        {
            return null;
        }
        using (FileStream file = File.OpenRead(path))
        {
            Span<byte> start = stackalloc byte[4];
            if (file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) < start.Length || !GodotBinaryResource.Starts(start))
            {
                return null;
            }
        }
        return File.ReadAllBytes(path);
    }

    /// <summary>The bytes moves change, written within their command (<paramref name="recording"/>): each project's uid cache
    /// naming its moved files where they went (<see cref="GodotCacheMoved"/>), Undo and Redo naming them where each leaves
    /// them; and each binary scene or resource rewritten, which Undo puts back as it was and Redo writes again, unless it has
    /// changed since. Null once written, else why one could not be, those before it kept in the command.</summary>
    private async Task<Words?> GodotRewriteAsync(IReadOnlyList<GodotRewritten> binary, IReadOnlyList<(string Folder, IReadOnlyList<(string From, string To)> Paths)> projects,
        CommandHistory.Recording recording)
    {
        // First, as the moves stand whatever becomes of the rest.
        foreach ((string folder, IReadOnlyList<(string From, string To)> paths) in projects)
        {
            string cache = Path.Combine(folder, GodotUids.CacheFile);
            IReadOnlyList<(string From, string To)> back = [.. paths.Select(p => (p.To, p.From))];
            if (await BackgroundWork.Run(() => GodotCacheMoved(cache, paths, null)) is { } ids)
            {
                recording.Also(new CommandHistory.Part(Words.Verbatim(Path.GetFileName(cache)), _ => null, async redo =>
                {
                    await BackgroundWork.Run(() => GodotCacheMoved(cache, redo ? paths : back, ids));
                    return null;
                }));
            }
        }
        if (binary.Count == 0)
        {
            return null;
        }
        if (await recording.ClearAsync([.. binary.Select(b => b.Path)]) is { } held)
        {
            return held;
        }
        foreach (GodotRewritten rewritten in binary)
        {
            string name = Path.GetFileName(rewritten.Path);
            if (await BackgroundWork.Run(() => Put(rewritten.Path, rewritten.After)) is { } unwritten)
            {
                return AssistWords.CouldNotFollow(Words.Verbatim(name), Words.Verbatim(unwritten));
            }
            recording.Also(new CommandHistory.Part(name, _ => null, async redo => await context.Editors.ClearAsync([redo ? rewritten.Path : rewritten.Was]) is { } unclear ? unclear
                : await BackgroundWork.Run(() => redo ? Put(rewritten.Path, rewritten.After) : Put(rewritten.Was, rewritten.Before)) is { } unput ? Words.Verbatim(unput) : null)
            {
                // Before the moves go back, or are made again: where it stands then.
                Read = redo => BackgroundWork.Run(() => Holds(redo ? rewritten.Was : rewritten.Path, redo ? rewritten.Before : rewritten.After) ? null : EditorWords.ChangedSince(name)),
            });
        }
        return null;

        static string? Put(string path, byte[] bytes)
        {
            try
            {
                FileText.Restore(path, bytes);
                return null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return error.Message;
            }
        }

        static bool Holds(string path, byte[] bytes)
        {
            try
            {
                return File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>A project's uid cache (<paramref name="cache"/>) naming the files moves moved where they went, only the ids of
    /// <paramref name="ids"/> where given (<see cref="GodotUids.CacheMoved"/>), written whole: the ids it changed; null where
    /// it changed none, or there is none or it could not be read or written. Off the window's thread.</summary>
    private static IReadOnlySet<long>? GodotCacheMoved(string cache, IReadOnlyList<(string From, string To)> paths, IReadOnlySet<long>? ids)
    {
        try
        {
            if (!File.Exists(cache) || new FileInfo(cache).LinkTarget is not null || GodotUids.CacheMoved(File.ReadAllBytes(cache), paths, ids) is not { } mended)
            {
                return null;
            }
            AtomicFile.Write(cache, mended.Bytes);
            return mended.Ids;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Left as it was, its moves stand all the same.
            return null;
        }
    }

    /// <summary>A copy made in a Godot project (<paramref name="source"/> to <paramref name="target"/>, a file or a folder) left
    /// as Godot's own duplicate leaves one (<see cref="GodotUids.Copied"/>), off the window's thread, links passed over: its uids
    /// made anew, a folder's scenes naming what was copied with them, a file's copy given the .uid and .import of its original
    /// where none is there (a replaced file's, whose uid it takes). The files it made beside the copy, or why it could not;
    /// and what of it keeps its original's uid, a binary resource Passenger cannot rewrite, saying why.</summary>
    internal async Task<(IReadOnlyList<string> Made, string? Why, IReadOnlyList<string> Kept)> GodotCopiedAsync(string source, string target)
    {
        if (context.GodotScenes?.Invoke() is not { } index || index.GameOf(target) is not { } folder)
        {
            return ([], null, []);
        }
        bool whole = Directory.Exists(target);
        GodotScenes? scenes = whole && index.GameOf(source) is { } from && PathNames.Same(from, folder) ? await index.ScenesAsync(folder) : null;
        Func<string, bool> named = scenes is null ? _ => false : uid => scenes.ResOfUid(uid) is not null;
        return await BackgroundWork.Run(() => Copied(folder, source, target, whole, scenes is not null, named));

        static (IReadOnlyList<string> Made, string? Why, IReadOnlyList<string> Kept) Copied(string folder, string source, string target, bool whole, bool within, Func<string, bool> named)
        {
            List<string> made = [];
            List<string> kept = [];
            try
            {
                // Each file of the copy with the file it is a copy of; Godot's own beside them go as theirs.
                List<(string From, string To)> pairs = whole
                    ? [.. Files(target).Where(f => !GodotUids.IsBeside(f)).Select(f => (Path.Combine(source, Path.GetRelativePath(target, f)), f))]
                    : [(source, target)];
                // A file's copy takes its original's .uid and .import, a folder's those copied with it.
                string Beside(string from, string to, string kept) => whole ? to + kept : File.Exists(to + kept) ? string.Empty : from + kept;
                List<(GodotCopy Copy, string Path, FileText? Text, FileText? Uid, FileText? Import)> read = [];
                foreach ((string from, string to) in pairs)
                {
                    FileText? text = GodotFileKinds.IsText(to) ? FileText.Load(to) : null;
                    FileText? uid = Read(Beside(from, to, ".uid"));
                    FileText? import = Read(Beside(from, to, ".import"));
                    byte[]? binary = text is null && import is null ? GodotBinaryOf(to) : null;
                    read.Add((new GodotCopy(GodotResPaths.Of(folder, from) ?? from, GodotResPaths.Of(folder, to) ?? to, text?.Text, uid?.Text, import?.Text, binary),
                        to, text, uid, import));
                }
                IReadOnlyList<GodotCopy> copied = GodotUids.Copied([.. read.Select(r => r.Copy)], within, named, Random.Shared);
                for (int i = 0; i < read.Count; i++)
                {
                    (GodotCopy was, string to, FileText? text, FileText? uid, FileText? import) = read[i];
                    GodotCopy now = copied[i];
                    if (text is not null && now.Text != was.Text)
                    {
                        FileText.SaveOver(to, text, now.Text!);
                    }
                    if (now.Binary is { } bytes && bytes != was.Binary)
                    {
                        FileText.Restore(to, bytes);
                    }
                    if (now.Unread is { } unread)
                    {
                        kept.Add($"{(whole ? PathNames.Relative(to, Path.GetDirectoryName(target)!) : Path.GetFileName(to))} keeps its original's uid: {unread}");
                    }
                    Write(to + ".uid", uid, was.Uid, now.Uid, now.Uid != was.Uid);
                    // An .import goes with a file's copy whatever it gives, as Godot's duplicate keeps its settings.
                    Write(to + ".import", import, was.Import, now.Import, true);
                }
                return (made, null, kept);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return (made, error.Message, []);
            }

            static FileText? Read(string path) => path.Length > 0 && File.Exists(path) && new FileInfo(path).LinkTarget is null ? FileText.Load(path) : null;

            // Written over in a folder's copy where it changed, else made beside a file's copy.
            void Write(string path, FileText? had, string? was, string? now, bool makes)
            {
                if (had is null || now is null)
                {
                    return;
                }
                if (whole)
                {
                    if (now != was)
                    {
                        FileText.SaveOver(path, had, now);
                    }
                }
                else if (makes && FileText.SaveNewOnly(path, now) is not null)
                {
                    made.Add(path);
                }
            }
        }

        // The files under a folder, those of its links passed over.
        static IEnumerable<string> Files(string under)
        {
            foreach (FileSystemInfo entry in new DirectoryInfo(under).EnumerateFileSystemInfos())
            {
                if (entry.LinkTarget is not null)
                {
                    continue;
                }
                if (entry is DirectoryInfo)
                {
                    foreach (string file in Files(entry.FullName))
                    {
                        yield return file;
                    }
                }
                else
                {
                    yield return entry.FullName;
                }
            }
        }
    }
}

/// <summary>A scene's or resource's bytes in Godot's binary format a move of files rewrote: where it stood before the
/// command and stands after it, and its bytes before and after.</summary>
internal sealed record GodotRewritten(string Was, string Path, byte[] Before, byte[] After);
