using System.Text.Json.Nodes;
using Passenger.App.Containers;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Database;

/// <summary>What is kept beside each copy of a folder's consoles (<see cref="ConsoleCopies"/>), in the person's state folder, by the console's
/// file name, and the top whose .passenger has them.</summary>
public sealed record ConsoleCopiesState : IStateDocument<ConsoleCopiesState>
{
    public string Top { get; init; } = string.Empty;

    public Dictionary<string, ConsoleCopy> Copies { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public ConsoleCopiesState Clamped() => this with
    {
        Top = Top ?? string.Empty,
        Copies = (Copies ?? []).Where(c => c.Value is not null && c.Key == Path.GetFileName(c.Key) && c.Key.Length > 0).Take(DatabaseState.MostConsoles).ToDictionary(c => c.Key, c => c.Value, PathNames.Comparer),
    };
}

/// <summary>A console's copy: when it was last made, whether Git tracked the console then, and what it runs on, a connection made by
/// hand as the folder's .passenger keeps it, without its secrets, or the key of one found, and the database chosen.</summary>
public sealed record ConsoleCopy(DateTimeOffset At, bool Tracked)
{
    public KeptConnection? Connection { get; init; }

    public string? Found { get; init; }

    public string? Database { get; init; }
}

/// <summary>A copy of each of DB Deck's consoles a folder keeps in its .passenger, in the person's state folder, so SQL written by
/// hand outlasts a cleaned repository ("git clean -xdf"): the console is the truth while it is there, its copy made anew as it
/// changes. One gone that Passenger did not take away, nor Git, is put back. Files are read and written on any thread.</summary>
public static class ConsoleCopies
{
    /// <summary>The copies' folder in the folder's place in the state folder.</summary>
    public const string Folder = "consoleCopies";

    /// <summary>How long the copies of a repository that is gone are kept.</summary>
    private static readonly TimeSpan GoneFor = TimeSpan.FromDays(90);

    /// <summary>What a look found: each console there with whether Git tracks it (null where Git could not say), those whose copy was made anew, and those gone: lost,
    /// or taken away by Git.</summary>
    public sealed record Look(IReadOnlyDictionary<string, bool?> There, IReadOnlySet<string> Copied, IReadOnlyList<string> Lost, IReadOnlyList<string> Gits);

    /// <summary>Copies the consoles that changed since their copies were made and tells what became of those gone. Where
    /// Git can't say, or <paramref name="refused"/> the repository, one gone is in neither list, and looked for again the next time.</summary>
    public static async Task<Look> LookAsync(string consoles, string copies, ConsoleCopiesState known, Git? git, bool refused)
    {
        Dictionary<string, bool?> there = new(PathNames.Comparer);
        HashSet<string> copied = new(PathNames.Comparer);
        foreach (string console in Directory.Exists(consoles) ? Directory.EnumerateFiles(consoles).Where(IsConsole).Take(DatabaseState.MostConsoles) : [])
        {
            string name = Path.GetFileName(console);
            byte[] held = FileText.Read(console);
            string copy = Path.Join(copies, name);
            if (!File.Exists(copy) || !File.ReadAllBytes(copy).AsSpan().SequenceEqual(held))
            {
                OwnFiles.Made(copies);
                AtomicFile.Write(copy, held, OperatingSystem.IsWindows() ? null : OwnFiles.OwnersFile);
                copied.Add(name);
            }
            there[name] = null;
        }
        string[] gone = [.. known.Copies.Keys.Where(name => !there.ContainsKey(name))];
        List<string> lost = [];
        List<string> gits = [];
        if (refused)
        {
            return new Look(there, copied, lost, gits);
        }
        try
        {
            if (there.Count > 0)
            {
                IReadOnlySet<string> tracked = git is null ? new HashSet<string>() : await git.TrackedAmongAsync([.. there.Keys.Select(name => Path.Join(consoles, name))]);
                foreach (string name in there.Keys.ToArray())
                {
                    there[name] = tracked.Contains(Path.Join(consoles, name));
                }
            }
            foreach (string name in gone)
            {
                ConsoleCopy copy = known.Copies[name];
                bool taken = copy.Tracked || (git is not null && await git.HeldSinceAsync(Path.Join(consoles, name), copy.At));
                (taken ? gits : lost).Add(name);
            }
        }
        catch (GitUnreadException)
        {
            // Asked again at the next look.
            return new Look(there, copied, [], []);
        }
        return new Look(there, copied, lost, gits);
    }

    /// <summary>Puts a console back from its copy where none is there; whether it did.</summary>
    public static bool PutBack(string consoles, string copies, string name)
    {
        string copy = Path.Join(copies, name);
        string console = Path.Join(consoles, name);
        if (!File.Exists(copy) || File.Exists(console))
        {
            return false;
        }
        Directory.CreateDirectory(consoles);
        using FileStream made = new(console, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        made.Write(File.ReadAllBytes(copy));
        return true;
    }

    /// <summary>Lets go of a console's copy.</summary>
    public static void LetGo(string copies, string name)
    {
        try
        {
            File.Delete(Path.Join(copies, name));
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            // Without its entry it is put back nowhere, and written over by the next console of its name.
            StateFile.Log($"{Path.Join(copies, name)} could not be deleted: {kept.Message}");
        }
    }

    /// <summary>Lets go of the copies in the state folder at <paramref name="root"/> of repositories gone for <see cref="GoneFor"/>, one on a
    /// share never asked for.</summary>
    public static void SweepGone(string root, DateTime now)
    {
        string places = Path.Join(root, "workspaces");
        foreach (string place in Directory.Exists(places) ? Directory.EnumerateDirectories(places) : [])
        {
            string document = Path.Join(place, ProjectState.ConsoleCopiesFile);
            if (File.Exists(document) && now - File.GetLastWriteTimeUtc(document) > GoneFor && StateDocument<ConsoleCopiesState>.KeptUnwritten(document) is { Top.Length: > 0 } kept
                && FoundPaths.Askable(kept.Top) && !Directory.Exists(kept.Top))
            {
                if (Directory.Exists(Path.Join(place, Folder)))
                {
                    Directory.Delete(Path.Join(place, Folder), recursive: true);
                }
                File.Delete(document);
            }
        }
    }

    /// <summary>Whether a file is a console's, not one a save is still making beside it.</summary>
    private static bool IsConsole(string path) => !path.EndsWith(FileText.SaveSuffix, StringComparison.Ordinal) && !path.EndsWith(AtomicFile.Temporary, StringComparison.Ordinal);
}
