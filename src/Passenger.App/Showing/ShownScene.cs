using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Showing;

/// <summary>A Godot scene told by its text, as Passenger draws none: each node under the one that holds it, with its type or
/// the scene it is an instance of, its script, and the properties the scene sets, then its signals' connections.</summary>
internal static class ShownScene
{
    /// <summary>How much of a property's value that is no text is told.</summary>
    private const int LongestValue = 60;

    public static bool Is(string path) => GodotFileKinds.Is(path, GodotFileKinds.TextScene);

    [VerbatimWords(ShownViews.AgentsWords)]
    public static ShownPicture OfText(string file, string text)
    {
        GodotFile scene = GodotFile.Parse(text);
        List<ShownPart> parts = [];
        Dictionary<string, int> placed = new(StringComparer.Ordinal);
        foreach (GodotNode node in scene.Nodes)
        {
            string type = node.Type ?? (scene.External(node.Instance)?.Path is { } instance ? $"instance of {instance}" : "node of the scene inherited");
            string[] set =
            [
                .. node.Section.Properties.Where(p => p.Key != "script").Select(p => $"{p.Key} = {Told(p.Value)}"),
                .. scene.External(node.Script)?.Path is { } script ? new[] { $"script {script}" } : [],
            ];
            placed.TryAdd(node.PathInScene, parts.Count);
            parts.Add(new ShownPart(type, new LookBox(0, 0, 0, 0))
            {
                Name = node.Name,
                Line = node.Section.Line + 1,
                State = set.Length == 0 ? null : string.Join(", ", set),
                Holder = node.Parent is { } parent && placed.TryGetValue(parent, out int holder) ? holder : null,
            });
        }
        return new ShownPicture(file)
        {
            Parts = parts,
            Lines = [.. scene.Connections.Select(c => $"{Named(c.From)}.{c.Signal} -> {Named(c.To)}.{c.Method}")],
            Notes = ["No picture and no places: Passenger draws no Godot scene as it stands. Run the game, and its window is shown by app"],
        };

        // A text goes whole to the mask, which a secret cut short would pass.
        string Told(GodotValue value) => scene.Written(value).ReplaceLineEndings(" ") is var written && value.Text is null ? TextCuts.To(written, LongestValue) : written;

        // A scene's root, which its paths write as ".", by its name.
        string Named(string path) => path == "." && scene.Nodes is [var root, ..] ? root.Name : path;
    }
}
