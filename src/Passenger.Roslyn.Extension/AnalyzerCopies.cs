using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis.ProjectSystem;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>Each analyzer a project's compiler loads from another project of the solution's own build (a generator
/// project), given the server as a copy of its build's folder named by what it holds, and the projects using it loaded
/// again as that build changes. The server loads every analyzer of the solution anew, into load contexts that never
/// unload, whenever one changes at a path it loaded it from; a copy by content is a path it never loaded, which it adds
/// beside the others, loading only what changed (#2820). A copy no project uses is taken out of the server's set at once;
/// its files, in the folder <see cref="ProjectMethods.AnalyzerCopiesVariable"/> names, are held (a file under <c>.running</c>
/// open) a while longer, and one no running server holds is removed. Unset, every analyzer is given as built. Any thread.</summary>
internal static class AnalyzerCopies
{
    /// <summary>The most a build's folder may hold to be copied: past it the analyzer is given as built.</summary>
    private const long LargestFolder = 64L * 1024 * 1024;

    /// <summary>How long a copy no project uses any more stays held, for work on the solution as it was before.</summary>
    private static readonly TimeSpan KeptAfterUse = TimeSpan.FromMinutes(2);

    /// <summary>How often the folder of copies is pruned, at most.</summary>
    private static readonly TimeSpan PruneEvery = TimeSpan.FromMinutes(5);

    private const string Running = ".running";

    private static readonly string? Folder = Environment.GetEnvironmentVariable(ProjectMethods.AnalyzerCopiesVariable) is { Length: > 0 } named ? named : null;

    private static readonly Lock Gate = new();

    /// <summary>Each project's outputs, by path: what a project of the solution builds, the analyzers among which are copied.</summary>
    private static readonly Dictionary<string, string> Outputs = new(PathNames.Comparer);

    /// <summary>Each analyzer path a project's compiler loads, as built, by project.</summary>
    private static readonly Dictionary<string, HashSet<string>> AnalyzersOf = new(PathNames.Comparer);

    /// <summary>Each build copied, by the analyzer's path as built.</summary>
    private static readonly Dictionary<string, Built> Builds = new(PathNames.Comparer);

    /// <summary>Each copy, by its folder's name.</summary>
    private static readonly Dictionary<string, Copy> Copies = new(StringComparer.Ordinal);

    /// <summary>Each analyzer path given the server as a copy, with the path it was built at.</summary>
    private static readonly Dictionary<string, string> CopiedFrom = new(PathNames.Comparer);

    /// <summary>The builds of analyzers watched, each for as long as the server runs.</summary>
    private static readonly Dictionary<string, IWatchedFile> Watched = new(PathNames.Comparer);

    private static IFileChangeContext? watching;
    private static Action<IReadOnlyCollection<string>> reload = static _ => { };

    /// <summary>When the folder of copies was last pruned, a timestamp of Stopwatch's; 0 before.</summary>
    private static long prunedAt;

    /// <summary>Hears the builds of analyzers through <paramref name="watcher"/> (the server's, which Passenger feeds), and
    /// loads again through <paramref name="loadAgain"/> the projects using one that changes.</summary>
    public static void Follow(IFileChangeWatcher watcher, Action<IReadOnlyCollection<string>> loadAgain)
    {
        lock (Gate)
        {
            reload = loadAgain;
            if (watching is null)
            {
                watching = watcher.CreateContext([]);
                watching.FileChanged += (_, changed) => Changed(changed.FilePath);
            }
        }
    }

    /// <summary>The path an analyzer was built at, where the server was given it as a copy; else the path itself.</summary>
    public static string OriginalOf(string path)
    {
        lock (Gate)
        {
            return CopiedFrom.TryGetValue(path, out string? built) ? built : path;
        }
    }

    /// <summary>Takes in what a project builds (each of its frameworks' output, final and intermediate), loading again the
    /// projects whose analyzers it turns out to build, which were given them as built.</summary>
    public static void Building(string project, IEnumerable<string?> outputs)
    {
        if (Folder is null)
        {
            return;
        }
        HashSet<string> using_ = new(PathNames.Comparer);
        lock (Gate)
        {
            foreach (string output in outputs.OfType<string>())
            {
                if (Outputs.TryAdd(output, project))
                {
                    using_.UnionWith(AnalyzersOf.Where(each => each.Value.Contains(output)).Select(each => each.Key));
                }
            }
        }
        if (using_.Count > 0)
        {
            reload(using_);
        }
    }

    /// <summary>The compiler arguments of each of a project's builds (its frameworks', each with its folder), with each
    /// analyzer another project of the solution builds given as its copy (<c>/analyzer:</c>), the copies the project no
    /// longer uses let go of. A build that cannot be read whole (written as it was read) keeps the copy given before; the
    /// next change of it loads the project again.</summary>
    public static string[][] Given(string project, IReadOnlyList<(string Directory, string[] Arguments)> builds)
    {
        if (Folder is null)
        {
            return [.. builds.Select(b => b.Arguments)];
        }
        HashSet<string> analyzers = new(PathNames.Comparer);
        HashSet<string> used = new(StringComparer.Ordinal);
        string[][] given = new string[builds.Count][];
        for (int b = 0; b < builds.Count; b++)
        {
            (string directory, string[] arguments) = builds[b];
            given[b] = [.. arguments];
            for (int i = 0; i < arguments.Length; i++)
            {
                if (AnalyzerOf(arguments[i], directory) is not { } built)
                {
                    continue;
                }
                analyzers.Add(built);
                if (CopyOf(built) is { } copy)
                {
                    given[b][i] = "/analyzer:\"" + copy.Path + "\"";
                    used.Add(copy.Name);
                }
            }
        }
        lock (Gate)
        {
            AnalyzersOf[project] = analyzers;
        }
        Using(project, used);
        return given;
    }

    /// <summary>A project let go of: its copies are no longer its.</summary>
    public static void LetGo(string project)
    {
        lock (Gate)
        {
            AnalyzersOf.Remove(project);
        }
        Using(project, new HashSet<string>(StringComparer.Ordinal));
    }

    /// <summary>The path a compiler argument names as an analyzer, made whole against the project's folder; null for any
    /// other argument, or one naming several.</summary>
    internal static string? AnalyzerOf(string argument, string directory)
    {
        string? value = argument.StartsWith("/analyzer:", StringComparison.OrdinalIgnoreCase) || argument.StartsWith("-analyzer:", StringComparison.OrdinalIgnoreCase)
            ? argument["/analyzer:".Length..]
            : argument.StartsWith("/a:", StringComparison.OrdinalIgnoreCase) || argument.StartsWith("-a:", StringComparison.OrdinalIgnoreCase) ? argument["/a:".Length..]
            : null;
        if (value is null)
        {
            return null;
        }
        value = value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
        return value.Length == 0 || value.Contains('"') || value.Contains(';') || value.Contains(',') ? null : Path.GetFullPath(value, directory);
    }

    /// <summary>The copy an analyzer is given as: of another project's build, held, made where it is not yet; null for one
    /// no project of the solution builds, or a build too large to copy.</summary>
    private static (string Path, string Name)? CopyOf(string built)
    {
        Built? known;
        lock (Gate)
        {
            if (!Outputs.ContainsKey(built))
            {
                return null;
            }
            known = Builds.GetValueOrDefault(built);
            if (watching is not null && !Watched.ContainsKey(built))
            {
                Watched[built] = watching.EnqueueWatchingFile(built);
            }
        }
        string folder = Path.GetDirectoryName(built)!;
        List<string> files = FilesOf(folder, out long size);
        if (size > LargestFolder || !files.Contains(built, PathNames.Comparer))
        {
            return known is null ? null : (known.Given, known.Name);
        }
        string stamps = string.Join('\n', files.Select(Stamp));
        if (known is not null && known.Stamps == stamps)
        {
            return (known.Given, known.Name);
        }
        if (!Whole(built) || NameOf(folder, files) is not { } name)
        {
            return known is null ? null : (known.Given, known.Name);
        }
        string given = Path.Combine(Folder!, name, Path.GetRelativePath(folder, built));
        if (!Hold(name) || !Made(name, folder, files))
        {
            return known is null ? null : (known.Given, known.Name);
        }
        lock (Gate)
        {
            Builds[built] = new Built(stamps, name, given);
            CopiedFrom[given] = built;
        }
        PruneNow();
        return (given, name);
    }

    /// <summary>The files of a build's folder a copy takes: its assemblies, and the satellite assemblies beside them, with
    /// their size together.</summary>
    private static List<string> FilesOf(string folder, out long size)
    {
        List<string> files = [];
        size = 0;
        try
        {
            files.AddRange(Directory.EnumerateFiles(folder, "*.dll"));
            foreach (string culture in Directory.EnumerateDirectories(folder))
            {
                files.AddRange(Directory.EnumerateFiles(culture, "*.resources.dll"));
            }
            foreach (string file in files)
            {
                size += new FileInfo(file).Length;
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            size = long.MaxValue;
        }
        files.Sort(StringComparer.Ordinal);
        return files;
    }

    /// <summary>What tells a file as it stands from itself as it stood: its path, length and last write.</summary>
    private static string Stamp(string path)
    {
        FileInfo file = new(path);
        return file.Exists ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{path}\t{file.Length}\t{file.LastWriteTimeUtc.Ticks}") : path;
    }

    /// <summary>Whether an assembly reads whole, its module named: one being written as it is read does not.</summary>
    private static bool Whole(string path)
    {
        try
        {
            using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using PEReader reader = new(file);
            MetadataReader metadata = reader.GetMetadataReader();
            return metadata.GetGuid(metadata.GetModuleDefinition().Mvid) != Guid.Empty;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>A copy's name: the start of the SHA-256 of each file's place in the folder and its bytes; null where one cannot be read.</summary>
    private static string? NameOf(string folder, List<string> files)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            foreach (string file in files)
            {
                hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(folder, file).Replace('\\', '/') + "\0"));
                hash.AppendData(File.ReadAllBytes(file));
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }

    /// <summary>Whether a copy stands, made of the build's files where none does: into a folder of its own beside it, then
    /// moved into place, so another server's copy that landed first is kept.</summary>
    private static bool Made(string name, string folder, List<string> files)
    {
        string copy = Path.Combine(Folder!, name);
        if (Directory.Exists(copy))
        {
            return true;
        }
        string making = Path.Combine(Folder!, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name}.{Environment.ProcessId}.making"));
        try
        {
            foreach (string file in files)
            {
                string to = Path.Combine(making, Path.GetRelativePath(folder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }
            Directory.Move(making, copy);
            return true;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            TakeAway(making);
            return Directory.Exists(copy);
        }
    }

    /// <summary>Holds a copy against every server's prune until this process lets it go: its file under <see cref="Running"/>
    /// open sharing all, which a prune's open sharing nothing is refused while any holds it. Whether it is held.</summary>
    private static bool Hold(string name)
    {
        lock (Gate)
        {
            if (Copies.TryGetValue(name, out Copy? kept) && kept.Hold is not null)
            {
                return true;
            }
        }
        string path = Path.Combine(Folder!, Running, name);
        for (int tries = 0; tries < 200; tries++)
        {
            FileStream held;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (IOException)
            {
                // Another server's prune has it for a moment.
                Thread.Sleep(5);
                continue;
            }
            // A prune that took the file away as this opened it leaves this holding nothing: it is had again.
            if (!File.Exists(path))
            {
                held.Dispose();
                continue;
            }
            lock (Gate)
            {
                Copy copy = Copies.TryGetValue(name, out Copy? had) ? had : Copies[name] = new Copy();
                if (copy.Hold is null)
                {
                    copy.Hold = held;
                    return true;
                }
            }
            held.Dispose();
            return true;
        }
        return false;
    }

    /// <summary>Notes the copies a project uses now; one no project uses any more is taken out of the server's set at once,
    /// and its files let go of a while later.</summary>
    private static void Using(string project, HashSet<string> names)
    {
        List<(string Name, Copy Copy)> unused = [];
        lock (Gate)
        {
            foreach ((string name, Copy copy) in Copies)
            {
                bool uses = names.Contains(name);
                if (uses)
                {
                    copy.Users.Add(project);
                }
                else if (copy.Users.Remove(project) && copy.Users.Count == 0)
                {
                    unused.Add((name, copy));
                }
            }
        }
        foreach ((string name, Copy copy) in unused)
        {
            ForgetInIsolatedSet(Path.Combine(Folder!, name));
            lock (Gate)
            {
                copy.Release ??= new Timer(_ => LetGoOf(name), null, KeptAfterUse, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>Lets go of a copy still unused, so a prune may remove it.</summary>
    private static void LetGoOf(string name)
    {
        lock (Gate)
        {
            if (!Copies.TryGetValue(name, out Copy? copy))
            {
                return;
            }
            copy.Release?.Dispose();
            copy.Release = null;
            if (copy.Users.Count > 0)
            {
                return;
            }
            copy.Hold?.Dispose();
            Copies.Remove(name);
            foreach (string built in Builds.Where(b => b.Value.Name == name).Select(b => b.Key).ToList())
            {
                Builds.Remove(built);
            }
            foreach (string given in CopiedFrom.Keys.Where(g => Path.GetFileName(Path.GetDirectoryName(g)) == name).ToList())
            {
                CopiedFrom.Remove(given);
            }
        }
        PruneNow();
    }

    /// <summary>Takes a copy no project uses out of the server's set of analyzers loaded in isolation: every list of the
    /// analyzers it was given that holds the copy, and the copy's identity, which the set would otherwise keep as long as
    /// the server runs, every list's analyzers with it. A list asked for again (work on the solution as it was) is made again.</summary>
    private static void ForgetInIsolatedSet(string copy)
    {
        if (!Microsoft.CodeAnalysis.IsolatedAnalyzerReferenceSet.s_gate.Wait(TimeSpan.FromSeconds(5)))
        {
            return;
        }
        try
        {
            if (Microsoft.CodeAnalysis.IsolatedAnalyzerReferenceSet.s_lastCreatedAnalyzerReferenceSet is not { } set)
            {
                return;
            }
            foreach (Microsoft.CodeAnalysis.Checksum list in set._analyzerReferences.Where(e => e.Value.Any(r => r.FullPath is { } path && PathNames.Within(path, copy))).Select(e => e.Key).ToList())
            {
                set._analyzerReferences.Remove(list);
                Microsoft.CodeAnalysis.IsolatedAnalyzerReferenceSet.s_checksumToReferenceSet.Remove(list);
            }
            foreach (string path in set._analyzerFileReferencePathToMvid.Keys.Where(p => PathNames.Within(p, copy)).ToList())
            {
                set._analyzerFileReferencePathToMvid.Remove(path);
            }
        }
        finally
        {
            Microsoft.CodeAnalysis.IsolatedAnalyzerReferenceSet.s_gate.Release();
        }
    }

    /// <summary>A build copied that changed: the projects using it loaded again, which copies it as it stands now.</summary>
    private static void Changed(string path)
    {
        HashSet<string> using_;
        lock (Gate)
        {
            if (!Watched.ContainsKey(path))
            {
                return;
            }
            using_ = [.. AnalyzersOf.Where(each => each.Value.Contains(path)).Select(each => each.Key)];
        }
        if (using_.Count > 0)
        {
            reload(using_);
        }
    }

    /// <summary>Removes each copy no server holds, and what a copy cut short left, at most once in <see cref="PruneEvery"/>.
    /// A copy whose files the system will not let go of (Windows, while loaded) is left to a later prune.</summary>
    private static void PruneNow()
    {
        long last = Interlocked.Read(ref prunedAt);
        if (last != 0 && Stopwatch.GetElapsedTime(last) < PruneEvery || Interlocked.CompareExchange(ref prunedAt, Stopwatch.GetTimestamp(), last) != last)
        {
            return;
        }
        try
        {
            foreach (string copy in Directory.EnumerateDirectories(Folder!))
            {
                string name = Path.GetFileName(copy);
                if (name.StartsWith('.'))
                {
                    continue;
                }
                if (name.EndsWith(".making", StringComparison.Ordinal))
                {
                    if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(copy) > PruneEvery)
                    {
                        TakeAway(copy);
                    }
                    continue;
                }
                lock (Gate)
                {
                    if (Copies.ContainsKey(name))
                    {
                        continue;
                    }
                }
                string hold = Path.Combine(Folder!, Running, name);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(hold)!);
                    using FileStream unheld = new(hold, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                    TakeAway(copy);
                }
                catch (IOException)
                {
                    // Held by a server still using it.
                }
            }
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be read now is pruned another time.
        }
    }

    /// <summary>Removes a folder, leaving it where the system refuses.</summary>
    private static void TakeAway(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            // Left to a later prune.
        }
    }

    /// <summary>A build copied: its files' stamps as copied, its copy's name and the analyzer's path in it.</summary>
    private sealed record Built(string Stamps, string Name, string Given);

    /// <summary>A copy this process holds, the projects using it, and the timer letting it go once none does.</summary>
    private sealed class Copy
    {
        public FileStream? Hold { get; set; }

        public HashSet<string> Users { get; } = new(PathNames.Comparer);

        public Timer? Release { get; set; }
    }
}
