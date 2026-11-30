namespace Passenger.Core;

/// <summary>Godot's node paths as a project's code writes them: an autoload is the node of its name under the scene tree's
/// root. Linked into Passenger's extension inside Roslyn's server, which reads them in a game's C#.</summary>
public static class GodotNodePaths
{
    /// <summary>The scene tree's root, which an autoload's path starts at.</summary>
    public const string Root = "/root/";

    /// <summary>The autoload a node path names by <c>/root/Name</c> (a node below it or a property after it aside); null for
    /// any other path.</summary>
    public static string? AutoloadOf(string path)
    {
        if (!path.StartsWith(Root, StringComparison.Ordinal))
        {
            return null;
        }
        int end = path.IndexOfAny(['/', ':'], Root.Length);
        string name = end < 0 ? path[Root.Length..] : path[Root.Length..end];
        return name.Length > 0 ? name : null;
    }
}
