using System.Collections.Concurrent;
using System.Text.Json;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>The packages Unity fetched for the Unity projects opened, each in a folder of its own under its project's
/// Library/PackageCache, whose files an editor opens read-only: Unity keeps a package there as fetched and puts back
/// whatever is changed in it. The folders are learned as each window reads its folder, and the process keeps them, as a
/// file is read-only by where it lies whichever window shows it.</summary>
public static class UnityPackageCache
{
    private static readonly ConcurrentDictionary<string, string> Shown = new(PathNames.Comparer);
    private static readonly Lock Learning = new();
    private static volatile string[] folders = [];

    /// <summary>A fetched package's source is a library's a C# language server reads where it lies, from the first project learned.</summary>
    static UnityPackageCache() => Lsp.MetadataAsSource.ReadInPlace = Holds;

    /// <summary>Takes a Unity project (a canonical path) as one whose fetched packages are read-only from now on.</summary>
    public static void Learn(string project)
    {
        string folder = Path.Combine(project, UnityProject.PackageCache);
        lock (Learning)
        {
            if (!folders.Contains(folder, PathNames.Comparer))
            {
                folders = [.. folders, folder];
            }
        }
    }

    /// <summary>Whether a file (a canonical path) is a fetched package's.</summary>
    public static bool Holds(string path) => FolderOf(path) is not null;

    /// <summary>The package a file (a canonical path) is part of, by its name and version as its manifest gives them
    /// ("com.example.kit 1.2.0"), or as its folder names it where that cannot be read; null for a file of no fetched package.</summary>
    public static string? PackageOf(string path) => FolderOf(path) is { } folder ? Shown.GetOrAdd(folder, Read) : null;

    /// <summary>The folder of the fetched package a path lies in, below a project's package cache.</summary>
    private static string? FolderOf(string path)
    {
        foreach (string folder in folders)
        {
            if (PathNames.IsUnder(path, folder) && path.IndexOf(Path.DirectorySeparatorChar, folder.Length + 1) is > 0 and var end)
            {
                return path[..end];
            }
        }
        return null;
    }

    /// <summary>A package's name and version as its manifest writes them, else its folder's name without what Unity adds
    /// after it (com.example.kit@1a2b3c).</summary>
    private static string Read(string folder)
    {
        try
        {
            using JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, UnityPackage.Manifest)));
            if (JsonMembers.Text(manifest.RootElement, "name") is { Length: > 0 } name && JsonMembers.Text(manifest.RootElement, "version") is { Length: > 0 } version)
            {
                return $"{name} {version}";
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Named by its folder, as below.
        }
        return Path.GetFileName(folder).Split('@')[0];
    }
}
