using System.Text;
using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>A move from one working tree to another, as each tree's index takes it: the one left shows its file gone, and no
/// trace of one it never committed; the one reached takes the file as new, staged as it came.</summary>
public sealed partial class Git
{
    /// <summary>The files this tree tracks among moved ones, or below moved folders, each with where its move took it; a
    /// submodule, which is no file, left out.</summary>
    public async Task<IReadOnlyList<(string From, string To)>> TrackedOfAsync(IReadOnlyCollection<(string From, string To)> moves)
    {
        bool composed = moves.Any(m => !Ascii.IsValid(m.From)) && await ComposesAsync();
        List<string> held = [.. (await StageZeroAsync()).Where(e => e.Value.Mode != "160000").Select(e => e.Key)];
        List<(string, string)> tracked = [];
        foreach ((string from, string to) in moves)
        {
            string name = GitForm(Relative(from), composed);
            tracked.AddRange(held.Where(h => h == name || h.StartsWith(name + "/", StringComparison.Ordinal)).Select(h => (Full(h), h == name ? to : Path.Join(to, h[(name.Length + 1)..]))));
        }
        return tracked;
    }

    /// <summary>Those of some files this tree tracks.</summary>
    public async Task<IReadOnlySet<string>> TrackedAmongAsync(IReadOnlyCollection<string> files)
    {
        bool composed = files.Any(f => !Ascii.IsValid(f)) && await ComposesAsync();
        Dictionary<string, (string Mode, string Blob)> held = await StageZeroAsync();
        return files.Where(f => held.ContainsKey(GitForm(Relative(f), composed))).ToHashSet(PathNames.Comparer);
    }

    /// <summary>Takes files gone from the disk that the last commit doesn't have out of the index, where each would show as
    /// one added and deleted; one it has is left, as a deletion.</summary>
    public async Task<GitResult> ForgetAddedAsync(IReadOnlyCollection<string> files)
    {
        HashSet<string> added = [.. Split(Sure(await RunAsync(Root, ["diff", "--cached", "--no-renames", "--ita-visible-in-index", "--name-only", "-z", "--diff-filter=A"])).Output)];
        bool composed = files.Any(f => !Ascii.IsValid(f)) && await ComposesAsync();
        string[] names = [.. files.Where(f => !File.Exists(f)).Select(f => GitForm(Relative(f), composed)).Where(added.Contains)];
        return names.Length == 0 ? Done : await RunAsync(Root, ["update-index", "--force-remove", "-z", "--stdin"], string.Concat(names.Select(n => n + '\0')));
    }

    /// <summary>Stages files of the disk that came from another tree, those this one ignores or has already left alone: how that went, and
    /// each with the object staged of it.</summary>
    public async Task<(GitResult Ran, IReadOnlyDictionary<string, string> Staged)> TakeNewAsync(IReadOnlyCollection<string> files)
    {
        string[] there = [.. files.Where(File.Exists)];
        IReadOnlySet<string> tracked = there.Length == 0 ? new HashSet<string>() : await TrackedAmongAsync(there);
        IReadOnlySet<string> ignored = there.Length == 0 ? new HashSet<string>() : await IgnoredAsync(there);
        string[] taken = [.. there.Where(f => !tracked.Contains(f) && !ignored.Contains(f))];
        string[] names = [.. taken.Select(Relative)];
        Dictionary<string, string> staged = new(PathNames.Comparer);
        GitResult added = names.Length == 0 ? Done : await UnfilteredAsync(names) ?? await OnFilesAsync(["add"], names);
        if (added.Succeeded && names.Length > 0)
        {
            bool composed = names.Any(n => !Ascii.IsValid(n)) && await ComposesAsync();
            Dictionary<string, (string Mode, string Blob)> held = await StageZeroAsync();
            foreach (string file in taken)
            {
                if (held.TryGetValue(GitForm(Relative(file), composed), out (string Mode, string Blob) entry))
                {
                    staged[file] = entry.Blob;
                }
            }
        }
        return (added, staged);
    }
}
