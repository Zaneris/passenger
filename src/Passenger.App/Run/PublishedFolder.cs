using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>The folder a project from before the SDK is published to, whose profile may ask for what is there to be deleted
/// first: nothing is ever emptied. What an earlier publish put there and this one doesn't is taken away, file by file, each as
/// that publish left it, by a list kept in the project's obj folder; a file anybody else put or changed there stays. A folder
/// holding the project itself or another's sources is never published to, as pages would be written over them.</summary>
public static class PublishedFolder
{
    /// <summary>The first of these files (projects, a solution) a folder holds, at any depth and however its path is spelled: in
    /// another case, through a link, or as a share or a drive standing for it, which the disk is asked by each end of the
    /// file's own path; null for none. Asks the disk.</summary>
    public static string? Holds(string folder, IEnumerable<string> files)
    {
        string real = PathNames.Canonical(folder);
        foreach (string file in files)
        {
            string whole = PathNames.Canonical(file);
            if (PathNames.IsUnder(whole, real))
            {
                return file;
            }
            string end = Path.GetFileName(whole);
            for (string? above = Path.GetDirectoryName(whole); above is not null; above = Path.GetDirectoryName(above))
            {
                if (File.Exists(Path.Combine(real, end)))
                {
                    return file;
                }
                end = Path.Combine(Path.GetFileName(above), end);
            }
        }
        return null;
    }

    /// <summary>Where a project's list of what it published to a folder is kept.</summary>
    public static string ListOf(string project, string folder) =>
        Path.Combine(Path.GetDirectoryName(project)!, "obj", "passenger", "published", FileNames.Hash(PathNames.Canonical(folder), 16) + ".txt");

    /// <summary>What a publish that ended well leaves of the ones before it: with <paramref name="clears"/>, each file they put in
    /// the folder that this one (<paramref name="published"/>, from the folder) doesn't, unchanged since, deleted, and a folder
    /// left empty by that. The list is then this publish's, with those still there. The files deleted, and whether the folder
    /// holds any that none of these publishes put there or that were changed since. Asks and changes the disk.</summary>
    public static (IReadOnlyList<string> Gone, bool Others) Settle(string list, string folder, IReadOnlyList<string> published, bool clears)
    {
        string real = PathNames.Canonical(folder);
        HashSet<string> now = new(published.Select(p => p.Replace('\\', '/')), PathNames.Comparer);
        List<string> gone = [];
        List<string> kept = [];
        foreach (string line in File.Exists(list) ? File.ReadAllLines(list) : [])
        {
            if (line.Split('|', 3) is not [_, _, var relative] || now.Contains(relative) || At(real, relative) is not { } file || Line(file, relative) != line)
            {
                continue;
            }
            if (!clears)
            {
                kept.Add(line);
                continue;
            }
            File.Delete(file);
            gone.Add(relative);
            for (string? above = Path.GetDirectoryName(file); above is not null && PathNames.IsUnder(above, real) && !Directory.EnumerateFileSystemEntries(above).Any(); above = Path.GetDirectoryName(above))
            {
                Directory.Delete(above);
            }
        }
        string[] lines = [.. now.Order(StringComparer.Ordinal).Select(relative => At(real, relative) is { } file ? Line(file, relative) : null).OfType<string>(), .. kept];
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        AtomicFile.Write(list, System.Text.Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n"));
        HashSet<string> ours = new(now.Concat(kept.Select(line => line.Split('|', 3)[2])), PathNames.Comparer);
        return (gone, clears && PathNames.FilesUnder(real, _ => true).SelectMany(f => f.Files).Take(now.Count + kept.Count + 1).Any(file => PathNames.Relative(file, real) is { } relative && !ours.Contains(relative)));
    }

    /// <summary>A file named from the folder, null where the name leads out of it, by itself or through a link, or is a link's.</summary>
    private static string? At(string real, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Split('/').Any(part => part is "" or "." or ".."))
        {
            return null;
        }
        string file = Path.Combine(real, Path.Combine(relative.Split('/')));
        string holding = PathNames.Canonical(Path.GetDirectoryName(file)!);
        return (PathNames.Same(holding, real) || PathNames.IsUnder(holding, real)) && new FileInfo(file) is { Exists: true, LinkTarget: null } ? file : null;
    }

    /// <summary>A published file as the list has it: its length, the time it was last written, and its name from the folder.</summary>
    private static string Line(string file, string relative)
    {
        FileInfo there = new(file);
        return string.Create(CultureInfo.InvariantCulture, $"{there.Length}|{there.LastWriteTimeUtc.Ticks}|{relative}");
    }
}
