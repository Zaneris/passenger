using Passenger.App.Navigation;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>A Unity scene's or prefab's outline as Unity's Hierarchy nests it: each GameObject by its name, under its
/// transform's parent, in the order the scene's roots and each transform's children are written, with its components under
/// it (a script's by its class: the name of its file, or a package's as Unity names it); a prefab instance by its prefab's name, what the scene adds under
/// its objects nested under it; and any other asset's objects in a row each (a ScriptableObject by its script). A row spans
/// the lines its object's document does. Pure.</summary>
internal static class UnityAssetOutline
{
    /// <summary>The SceneRoots object's class id, which lists a scene's roots in the Hierarchy's order.</summary>
    private const int SceneRootsClass = 1660057539;

    /// <summary>The outline of an asset of a project's assets, the asset's file at <paramref name="path"/>.</summary>
    public static Outline<SymbolRow> Of(UnityAssets assets, UnityAssetFile file, string path, Outline<SymbolRow>? before = null, CancellationToken cancel = default)
    {
        TextSnapshot text = TextSnapshot.From(file.Text);
        Dictionary<long, List<UnityObject>> under = [];
        List<UnityObject> roots = [];
        foreach (UnityObject read in file.Objects)
        {
            long parent = read.IsTransform && !read.Stripped ? read.Father
                : read.ClassId == UnityAssetFile.PrefabInstanceClass ? read.TransformParent
                : -1;
            if (parent == 0)
            {
                roots.Add(read);
            }
            else if (parent > 0 || parent < -1)
            {
                // A transform under an instance's object hangs under that instance.
                long holder = file.Find(parent) is { Stripped: true, PrefabInstance: not 0 and var instance } ? instance : parent;
                (under.TryGetValue(holder, out List<UnityObject>? list) ? list : under[holder] = []).Add(read);
            }
        }
        if (file.Objects.FirstOrDefault(o => o.ClassId == SceneRootsClass) is { } listed)
        {
            roots = [.. roots.OrderBy(r => Ordered(file, listed, r))];
        }
        List<Part> parts = roots.Count > 0 || file.Objects.Any(o => o.ClassId == UnityAssetFile.GameObjectClass)
            ? [.. roots.Select(root => Node(root, 0)).OfType<Part>()]
            : [.. file.Objects.Where(o => !o.Stripped).Select(o => Component(o))];
        return Outline<SymbolRow>.Of<Part>(parts, part => part.Children, (part, depth) => (part.Row with { Depth = depth }, part.First, part.Last), before, cancel);

        // A transform's GameObject with its components and the transforms under it, or a prefab instance with what hangs under it.
        Part? Node(UnityObject at, int depth)
        {
            if (depth > 256)
            {
                return null;
            }
            if (at.ClassId == UnityAssetFile.PrefabInstanceClass)
            {
                string named = at.SourcePrefab is { Guid: { } guid } && assets.PathOf(guid) is { } prefab ? Path.GetFileNameWithoutExtension(prefab) : at.Type;
                return new Part(Row(named, UnityWording.PrefabInstance, SymbolRow.NodeKind, at.Start), Lines(at).First, Lines(at).Last, Below(at.FileId, depth));
            }
            if (file.Find(at.GameObject) is not { } gameObject)
            {
                return null;
            }
            List<Part> children = [.. gameObject.Components.Select(file.Find).OfType<UnityObject>().Where(c => !c.IsTransform).Select(Component)];
            children.AddRange(at.Children.Select(file.Find).OfType<UnityObject>().Select(c => Node(c, depth + 1)).OfType<Part>());
            children.AddRange(Below(at.FileId, depth).Where(p => !at.Children.Contains(p.Id)));
            return new Part(Row(gameObject.Name ?? string.Empty, null, SymbolRow.NodeKind, gameObject.NameStart >= 0 ? gameObject.NameStart : gameObject.Start),
                Lines(gameObject).First, Lines(gameObject).Last, children) { Id = at.FileId };
        }

        // What hangs under an object written elsewhere in the file: a prefab instance's, a transform's not listed as its child.
        List<Part> Below(long fileId, int depth) => under.TryGetValue(fileId, out List<UnityObject>? hung) ? [.. hung.Select(h => Node(h, depth + 1)).OfType<Part>()] : [];

        Part Component(UnityObject component)
        {
            string name = component.Script is { Guid: { } guid } && assets.PathOf(guid) is { } script ? Path.GetFileNameWithoutExtension(script)
                : component.ClassIdentifier is { } named ? named[(Math.Max(named.LastIndexOf(':'), named.LastIndexOf('.')) + 1)..]
                : component.Type;
            Words? detail = component.ClassId == UnityAssetFile.MonoBehaviourClass && name != component.Type ? $": {component.Type}" : null;
            return new Part(Row(name, detail, SymbolRow.ComponentKind, component.Start), Lines(component).First, Lines(component).Last, []);
        }

        SymbolRow Row(string name, Words? detail, Passenger.Lsp.SymbolKind kind, int at) => new(name, detail, null, kind, path, text.GetPosition(at));

        (int First, int Last) Lines(UnityObject read) => (text.GetLineFromOffset(read.Start), text.GetLineFromOffset(Math.Max(read.Start, read.End - 1)));
    }

    /// <summary>Where a root stands in the scene's own list of its roots; past the end for one it does not list.</summary>
    private static int Ordered(UnityAssetFile file, UnityObject roots, UnityObject root)
    {
        int at = file.Text.IndexOf($"{{fileID: {root.FileId.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}", roots.Start, roots.End - roots.Start, StringComparison.Ordinal);
        return at < 0 ? int.MaxValue : at;
    }

    /// <summary>A row and the lines (from zero) it spans, with the rows under it, and the transform it stands for.</summary>
    private sealed record Part(SymbolRow Row, int First, int Last, IReadOnlyList<Part> Children)
    {
        public long Id { get; init; }
    }

    /// <summary>An open asset's outline, read from its project's assets as they stand (an open file's as the editor has it).</summary>
    internal sealed class Source(UnityAssetIndex index, string folder) : FileOutline
    {
        public override async Task<Outline<SymbolRow>> ReadAsync(string path, Outline<SymbolRow>? before, CancellationToken cancel)
        {
            UnityAssets assets = await index.AssetsAsync(folder);
            cancel.ThrowIfCancellationRequested();
            return assets.Files.TryGetValue(path, out UnityAssetFile? file)
                ? await BackgroundWork.Run(() => Of(assets, file, path, before, cancel), cancel)
                : Outline<SymbolRow>.Empty;
        }
    }
}
