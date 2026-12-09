using System.Collections.Concurrent;
using System.Text.Json;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>The packages Unity fetched for a Unity project, each in a folder of its own under the project's
/// Library/PackageCache, whose files an editor opens read-only: Unity keeps a package there as fetched and puts back
/// whatever is changed in it. A file is told as one by where it lies, whichever window shows it or none, the folder above
/// its Library asked once whether it is a Unity project.</summary>
public static class UnityPackageCache
{
    private static readonly ConcurrentDictionary<string, string> Shown = new(PathNames.Comparer);

    /// <summary>Whether each folder a fetched package's file would lie under is a Unity project, by its canonical path,
    /// asked of the disk once.</summary>
    private static readonly ConcurrentDictionary<string, bool> Projects = new(PathNames.Comparer);

    /// <summary>What lies between a Unity project's folder and its fetched packages' folders.</summary>
    private static readonly string Between = Path.DirectorySeparatorChar + UnityProject.PackageCache + Path.DirectorySeparatorChar;

    /// <summary>A fetched package's source is a library's a C# language server reads where it lies, from the first one asked about.</summary>
    static UnityPackageCache() => Lsp.MetadataAsSource.ReadInPlace = Holds;

    /// <summary>Takes a Unity project a window read (a canonical path) as one, so a language server reads its fetched
    /// packages where they lie from now on, before any of their files is asked about.</summary>
    public static void Learn(string project) => Projects[project] = true;

    /// <summary>Whether a file (a canonical path) is a fetched package's.</summary>
    public static bool Holds(string path) => FolderOf(path) is not null;

    /// <summary>The package a file (a canonical path) is part of, by its name and version as its manifest gives them
    /// ("com.example.kit 1.2.0"), or as its folder names it where that cannot be read; null for a file of no fetched package.</summary>
    public static string? PackageOf(string path) => FolderOf(path) is { } folder ? Shown.GetOrAdd(folder, Read) : null;

    /// <summary>The folder of the fetched package a path lies in, below a Unity project's package cache, as Unity spells it.</summary>
    private static string? FolderOf(string path)
    {
        int at = path.IndexOf(Between, StringComparison.Ordinal);
        return at > 0 && path.IndexOf(Path.DirectorySeparatorChar, at + Between.Length) is > 0 and var end
            && Projects.GetOrAdd(path[..at], UnityProject.IsProject) ? path[..end] : null;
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
