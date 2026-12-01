using System.Text.Json;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>What installing Passenger's package in a Unity project writes: its files where they differ from Passenger's
/// (<see cref="PluginFiles"/>), in
/// its folder under Packages, which Unity takes as an embedded package of the project; none where the copy there is a newer
/// Passenger's (<see cref="Newer"/>).</summary>
public sealed record UnityPackageInstall(string Folder, IReadOnlyList<PluginFile> Files, bool Updated, string? Newer)
{
    /// <summary>Whether the project has the package as Passenger carries it.</summary>
    public bool Done => Files.Count == 0 && Newer is null;
}

/// <summary>Passenger's package for Unity's editor in a project: an embedded package, its folder under the project's Packages
/// named for it, which Unity finds with no line in the manifest, and the team that keeps the project shares as the project's
/// own; its package.json names its version.</summary>
public static class UnityPackage
{
    /// <summary>The package's name, and its folder's under Packages.</summary>
    public const string Name = "net.passenger-ide.unity";

    /// <summary>The file naming the package and its version.</summary>
    public const string Manifest = "package.json";

    /// <summary>The package's folder in a project.</summary>
    public static string FolderIn(string project) => Path.Combine(project, UnityProject.Packages, Name);

    /// <summary>The install of the files Passenger carries (each by its path in the package's folder) into a project, a file's
    /// text now read by <paramref name="read"/> (null where there is none).</summary>
    public static UnityPackageInstall Plan(string project, IReadOnlyList<(string Name, string Text)> carried, Func<string, string?> read)
    {
        string folder = FolderIn(project);
        string? there = read(Path.Combine(folder, Manifest)) is { } manifest ? VersionIn(manifest) : null;
        string? ours = carried.Where(c => c.Name == Manifest).Select(c => VersionIn(c.Text)).FirstOrDefault();
        if (there is not null && ours is not null && VersionOrder.Instance.Compare(there, ours) > 0)
        {
            return new UnityPackageInstall(folder, [], true, there);
        }
        return new UnityPackageInstall(folder, PluginFiles.Differing(folder, carried, read), there is not null, null);
    }

    /// <summary>The version a package.json's text gives, or null.</summary>
    public static string? VersionIn(string manifest)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(manifest);
            return read.RootElement.ValueKind == JsonValueKind.Object ? JsonMembers.Text(read.RootElement, "version") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
