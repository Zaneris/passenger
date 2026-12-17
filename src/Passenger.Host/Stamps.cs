using Passenger.Core;

namespace Passenger.Host;

/// <summary>What says an evaluation still stands, one definition for both ends (the app compiles this file too): a file's
/// last write and length, a folder's names, which change only when something in it comes, goes or is renamed, and a
/// file-based program's directives. A folder's own last write would change with a build's obj and bin folders made in it,
/// which no wildcard takes in, so its names are hashed instead, those left out the same as the folders a wildcard never
/// enters.</summary>
public static class Stamps
{
    /// <summary>Whether a folder's entry, by its path, is one a wildcard may take in or enter: a folder a project's wildcards
    /// enter (<see cref="ProjectFolders.Enters"/>), any file but the system's own (<see cref="PathNames.IsSystemFile"/>) and
    /// the project a WPF build writes beside its own for the build's length (<see cref="ProjectFolders.IsMarkupProject"/>).</summary>
    public static bool Counts(string path, bool folder) =>
        !PathNames.IsSystemFile(Path.GetFileName(path)) && !ProjectFolders.IsMarkupProject(path) && (!folder || ProjectFolders.Enters(path));

    public static Stamp File(string path)
    {
        FileInfo file = new(path);
        return file.Exists ? new Stamp(path, file.LastWriteTimeUtc.Ticks, file.Length) : new Stamp(path, 0, -1);
    }

    /// <summary>A program's C# file (<see cref="ProgramFiles"/>) by its head alone, the directives its project is made of,
    /// hashed, with how many: an edit of its code changes nothing MSBuild reads of it.</summary>
    public static Stamp Head(string path)
    {
        if (!System.IO.File.Exists(path))
        {
            return new Stamp(path, 0, -1, Head: true);
        }
        List<string> head = ProgramFiles.Head(path);
        return new Stamp(path, Hash(head), head.Count, Head: true);
    }

    /// <summary>A file as its reader found it, by its last write then (<paramref name="written"/>, as the reader kept it, in
    /// local time or UTC by its kind; none for text given it in place of the file's), its length now: one written since it was
    /// read stamped as no file is, so what read it is read again.</summary>
    public static Stamp AsRead(string path, DateTime written)
    {
        Stamp now = File(path);
        DateTime then = new(now.Ticks, DateTimeKind.Utc);
        return written == default || now.Length >= 0 && (written.Kind == DateTimeKind.Utc ? then : then.ToLocalTime()) == written ? now : Unread(path);
    }

    /// <summary>A file stamped after its reader began at <paramref name="began"/> (UTC ticks), as it is now unless it was
    /// written since, as the reader may have read it before: then as no file is, so what read it is read again.</summary>
    public static Stamp Since(string path, long began)
    {
        Stamp now = File(path);
        return now.Length >= 0 && now.Ticks >= began ? Unread(path) : now;
    }

    /// <summary>A file read as it may no longer be, which no file's stamp is.</summary>
    private static Stamp Unread(string path) => new(path, 0, 0);

    /// <summary>A file that counts only by being there or not, as its reader found it (<paramref name="there"/>): an edit of it
    /// is no change, its coming or going is.</summary>
    public static Stamp Presence(string path, bool there) => new(path, 0, there ? 0 : -1, Presence: true);

    /// <summary>A project's own file as its evaluation reads it: a program's by its head, any other whole.</summary>
    public static Stamp Project(string path) => ProgramFiles.IsProgram(path) ? Head(path) : File(path);

    /// <summary>A folder's names as a hash, with how many there are; a folder not there has none.</summary>
    public static Stamp Folder(string path)
    {
        List<string> names = [];
        try
        {
            foreach (FileSystemInfo entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
            {
                bool folder = entry is DirectoryInfo;
                if (Counts(entry.FullName, folder))
                {
                    names.Add(folder ? entry.Name + "/" : entry.Name);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Stamp(path, 0, -1, Folder: true);
        }
        names.Sort(StringComparer.Ordinal);
        return new Stamp(path, Hash(names), names.Count, Folder: true);
    }

    /// <summary>FNV-1a, the same in every process, over each text and a separator.</summary>
    private static long Hash(List<string> texts)
    {
        ulong hash = 14695981039346656037;
        foreach (string text in texts)
        {
            foreach (char c in text)
            {
                hash = (hash ^ c) * 1099511628211;
            }
            hash = (hash ^ '\n') * 1099511628211;
        }
        return unchecked((long)hash);
    }

    /// <summary>Whether what was stamped is as it was.</summary>
    public static bool Holds(Stamp stamp) =>
        (stamp.Folder ? Folder(stamp.Path) : stamp.Head ? Head(stamp.Path) : stamp.Presence ? Presence(stamp.Path, System.IO.File.Exists(stamp.Path)) : File(stamp.Path)) == stamp;
}
