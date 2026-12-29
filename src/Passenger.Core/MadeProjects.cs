namespace Passenger.Core;

/// <summary>The projects Passenger gives the language server that no project file describes (a part of a web site): each named by a path that
/// no file has, so nothing opens, restores or builds one.</summary>
public static class MadeProjects
{
    /// <summary>What ends such a project's path.</summary>
    public const string Extension = ".aspnet";

    public static bool Is(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
}
