using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>Which files Git ignores in the open folder, for what hears many change at once (a build making its generated
/// files again): asked of git for a whole batch together, by the repository holding each, off the window's thread, and what
/// it said kept until an ignore file changes or a repository's own state does, as what Git tracks it never ignores. What git
/// could not say is not known, never ignored, and asked again the next time; nor is a file in no repository ignored.
/// Thread-safe.</summary>
public sealed class IgnoredFiles(string? folder, Func<Task<IReadOnlyList<IgnoredFiles.Place>>> places)
{
    /// <summary>How many answers are kept before all are let go of.</summary>
    private const int Most = 100_000;

    private readonly Lock gate = new();
    private readonly Dictionary<string, bool> said = new(PathNames.Comparer);

    /// <summary>The ignore files no watcher of the folder hears (those above it, a repository's own, the person's), as they stood.</summary>
    private Dictionary<string, FileStamp?> unheard = new(PathNames.Comparer);
    private int forgotten;
    private int asked;

    /// <summary>A repository of the folder's, and the submodules it leaves to their own.</summary>
    public sealed record Place(Git Repository, IReadOnlyList<string> Submodules);

    /// <summary>How many times git was asked, for a test of what a rebuild costs.</summary>
    public int Asked => Volatile.Read(ref asked);

    /// <summary>Files another program changed: an ignore file among them may ignore others than before.</summary>
    public void Heard(IReadOnlyCollection<string> changed, bool lost)
    {
        if (lost || changed.Any(path => PathNames.Same(Path.GetFileName(path), Git.IgnoreFileName)))
        {
            Forget();
        }
    }

    /// <summary>What git said counts no more.</summary>
    public void Forget()
    {
        lock (gate)
        {
            forgotten++;
            said.Clear();
        }
    }

    /// <summary>Those of some files, there or not, that Git ignores.</summary>
    public async Task<IReadOnlySet<string>> AmongAsync(IReadOnlyCollection<string> paths)
    {
        HashSet<string> ignored = new(PathNames.Comparer);
        IReadOnlyList<Place> repositories = await places();
        if (repositories.Count == 0)
        {
            return ignored;
        }
        LookAtUnheard(repositories);
        List<string> unsaid = [];
        int asOf;
        lock (gate)
        {
            asOf = forgotten;
            foreach (string path in paths)
            {
                if (!said.TryGetValue(path, out bool known))
                {
                    unsaid.Add(path);
                }
                else if (known)
                {
                    ignored.Add(path);
                }
            }
        }
        foreach (IGrouping<Place, string> held in unsaid.Distinct(PathNames.Comparer).Select(path => (Path: path, Place: HolderOf(path, repositories)))
            .Where(file => file.Place is not null).GroupBy(file => file.Place!, file => file.Path))
        {
            string[] files = [.. held];
            Interlocked.Increment(ref asked);
            IReadOnlySet<string> answer;
            try
            {
                answer = await held.Key.Repository.IgnoredAsync(files);
            }
            catch (GitUnreadException unread)
            {
                IdeErrors.Write($"What Git ignores in {held.Key.Repository.Root} could not be read, so nothing there is taken for ignored: {unread.Message}");
                continue;
            }
            ignored.UnionWith(answer);
            lock (gate)
            {
                if (forgotten == asOf)
                {
                    if (said.Count + files.Length > Most)
                    {
                        said.Clear();
                    }
                    foreach (string file in files)
                    {
                        said[file] = answer.Contains(file);
                    }
                }
            }
        }
        return ignored;
    }

    /// <summary>The innermost repository holding a file; none for a submodule's, whose own repository is not asked.</summary>
    private static Place? HolderOf(string path, IReadOnlyList<Place> repositories) =>
        repositories.Where(place => PathNames.Within(path, place.Repository.Root)).MaxBy(place => place.Repository.Root.Length) is { } holder
            && !holder.Submodules.Any(submodule => PathNames.Within(path, submodule)) ? holder : null;

    private void LookAtUnheard(IReadOnlyList<Place> repositories)
    {
        Dictionary<string, FileStamp?> now = new(PathNames.Comparer);
        foreach (Place place in repositories)
        {
            Look(Path.Combine(place.Repository.CommonDir, "info", "exclude"));
            for (string? above = Path.GetDirectoryName(folder); above is not null && PathNames.Within(above, place.Repository.Root); above = Path.GetDirectoryName(above))
            {
                Look(Path.Combine(above, Git.IgnoreFileName));
            }
        }
        if (XdgFolders.Config(XdgFolders.Own) is { } config)
        {
            Look(Path.Combine(config, "git", "ignore"));
        }
        lock (gate)
        {
            if (unheard.Count != now.Count || now.Any(file => !unheard.TryGetValue(file.Key, out FileStamp? stood) || stood != file.Value))
            {
                forgotten++;
                said.Clear();
                unheard = now;
            }
        }

        void Look(string file) => now[file] = FileStamp.Of(file);
    }
}
