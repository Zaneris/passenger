using System.Diagnostics;
using System.Security.Cryptography;

namespace Passenger.WindowsForms;

/// <summary>What a publish has beside an app, brought to a folder of the person's (<see cref="OwnFolder"/>), once for each version: the app's own files as copies, its assemblies and
/// libraries as links. What the app changed, made or took away there stays so; what it left as it was is the new version's. Which is which is told by the sum of each file as a
/// publish gave it, noted once all of it is there, so that a start that was ended in the middle is done again by the next.</summary>
/// <param name="lies">The folder the app lies in, with the separator after it.</param>
/// <param name="list">The publish's list: the app's id, then each of its own files after a <c>=</c> with its sum before the name, and each assembly after a <c>&gt;</c>.</param>
/// <param name="drives">The app's folder among the person's data.</param>
/// <param name="runs">The app's program.</param>
[DebuggerNonUserCode]
internal sealed class BesideFiles(string lies, IReadOnlyList<string> list, string drives, string? runs)
{
    /// <summary>The list, in the folder of what the app runs over.</summary>
    public const string ListName = "beside.txt";

    /// <summary>All a publish for a Mac put in the bundle, by which what an app wrote there itself is told.</summary>
    private const string PublishedName = "published.txt";

    private const string FolderName = "Beside the app", StateName = ".state", Taking = ".taking", Ours = "Passenger.WindowsForms/";

    /// <summary>How a file beside a database begins that has the last of what was saved in it: SQLite's.</summary>
    private static readonly string[] Unsettled = ["-wal", "-journal"];

    private const char Own = '=', Linked = '>', Written = '+';

    /// <summary>A folder of the person's: whose it is, each file as the publish gave it, the links, and what was taken over from the bundle.</summary>
    private sealed record State(string Folder, string Id, string Lies, string Stamp, Dictionary<string, string> Given, IReadOnlyList<string> Links, IReadOnlyList<string> Taken)
    {
        public string File => Folder + StateName;
    }

    private readonly string id = list[0];

    /// <summary>What a version is known by: its list has the sum of every file.</summary>
    private readonly string stamp = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', list))));

    /// <summary>Called before each thing done to the person's folder, for a test to end the work there.</summary>
    internal Action? Between { get; init; }

    /// <summary>What is to be said of files that a new version has another of and the app has changed.</summary>
    public List<string> Kept { get; } = [];

    /// <summary>Whether the app has never had such a folder.</summary>
    public bool IsFirst => !States().Any(each => each.Id == id);

    /// <summary>The folder for the app where it lies now, with this version's files in it; null where there can be none. With what went wrong, where not all could be put there.</summary>
    public (string? Takes, string? Why) Lay()
    {
        State? mine = null;
        try
        {
            mine = Mine();
            if (mine is null || !IsLaid(mine))
            {
                Directory.CreateDirectory(drives);
                using FileStream alone = Alone(Path.Combine(drives, FolderName + ".lock"));
                mine = Mine() ?? new State(Free(), id, lies, string.Empty, [], [], []);
                if (!IsLaid(mine))
                {
                    Bring(mine);
                }
            }
            return (mine.Folder + Path.DirectorySeparatorChar, null);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            // One it has had holds what it saved, whichever version's files are in it.
            return (mine is not null && File.Exists(mine.File) ? mine.Folder + Path.DirectorySeparatorChar : null, refused.Message);
        }
    }

    private bool IsLaid(State mine) => mine.Stamp == stamp && mine.Lies == lies;

    /// <summary>The app's folder: that of this very place, or of one it has lain in and doesn't any more, moved or replaced. A second of it beside the first has its own.</summary>
    private State? Mine()
    {
        State[] ofApp = [.. States().Where(each => each.Id == id)];
        return ofApp.FirstOrDefault(each => each.Lies == lies) ?? ofApp.Where(each => IsGone(each.Lies)).MaxBy(each => File.GetLastWriteTimeUtc(each.File));
    }

    /// <summary>Whether nothing lies in a place any more. On a disk that isn't there now it may be there again; the place macOS starts a downloaded app in is another each time.</summary>
    private static bool IsGone(string place)
    {
        const string Disks = "/Volumes/", Passing = "/AppTranslocation/";
        return place.Contains(Passing, StringComparison.Ordinal) || !Directory.Exists(place) && (!place.StartsWith(Disks, StringComparison.Ordinal) || Directory.Exists(place[..(place.IndexOf('/', Disks.Length) is > 0 and var end ? end : place.Length)]));
    }

    private IEnumerable<State> States() => Directory.Exists(drives) ? Directory.EnumerateFiles(drives, FolderName + "*" + StateName).Order(StringComparer.Ordinal).Select(Read).OfType<State>() : [];

    /// <summary>A folder by its note. A line nobody can read is passed over: its file is then taken for the app's own, and stays.</summary>
    private static State? Read(string file)
    {
        string[] lines = File.ReadAllLines(file);
        return lines.Length < 3 ? null : new State(file[..^StateName.Length], lines[0], lines[1], lines[2],
            lines[3..].Where(each => each.StartsWith(Own) && each.IndexOf(' ', StringComparison.Ordinal) > 0).Select(Parted).DistinctBy(each => each.Name).ToDictionary(each => each.Name, each => each.Sum, StringComparer.Ordinal),
            [.. lines[3..].Where(each => each.StartsWith(Linked)).Select(each => each[1..])], [.. lines[3..].Where(each => each.StartsWith(Written)).Select(each => each[1..])]);
    }

    private static (string Sum, string Name) Parted(string line) => (line[1..line.IndexOf(' ', StringComparison.Ordinal)], line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..]);

    private string Free()
    {
        string first = Path.Combine(drives, FolderName), free = first;
        for (int i = 2; File.Exists(free + StateName); i++)
        {
            free = $"{first} {i}";
        }
        return free;
    }

    private void Bring(State mine)
    {
        string taking = mine.Folder + Taking;
        if (Directory.Exists(taking))
        {
            Directory.Delete(taking, recursive: true);
        }
        Directory.CreateDirectory(mine.Folder);
        Directory.CreateDirectory(taking);
        // The same version in another place has other links alone.
        bool isMoved = mine.Stamp == stamp;
        Dictionary<string, string> given = isMoved ? mine.Given : BringGiven(mine, taking);
        IReadOnlyList<string> written = isMoved ? mine.Taken : BringWritten(mine, taking, given);
        List<string> links = Link(mine);
        Between?.Invoke();
        Directory.Delete(taking, recursive: true);
        string noted = mine.File + Taking;
        using (FileStream state = new(noted, FileMode.Create))
        {
            state.Write(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', [id, lies, stamp, .. given.Select(each => $"{Own}{each.Value} {each.Key}"), .. links.Select(each => Linked + each), .. written.Select(each => Written + each)]) + "\n"));
            state.Flush(flushToDisk: true);
        }
        Between?.Invoke();
        File.Move(noted, mine.File, overwrite: true);
    }

    /// <summary>Brings the files a publish put beside the app; each with its sum.</summary>
    private Dictionary<string, string> BringGiven(State mine, string taking)
    {
        Dictionary<string, string> given = [];
        foreach ((string sum, string name) in list.Where(each => each[0] == Own).Select(Parted))
        {
            given[name] = sum;
            string there = Path.Combine(mine.Folder, name), from = lies + name;
            bool isKnown = mine.Given.TryGetValue(name, out string? was);
            if (!File.Exists(there))
            {
                // One that was there and isn't has been taken away by the app.
                if (!isKnown)
                {
                    Put(from, there, taking);
                }
            }
            else if (was != sum && Sum(there) is var now && now != sum)
            {
                if (isKnown && now == was && IsSettled(there))
                {
                    Put(from, there, taking);
                }
                else
                {
                    Kept.Add($"{there} is as the app left it, and this version has another: {from}");
                }
            }
        }
        // Of the version before, and in this one no more.
        foreach ((string name, string was) in mine.Given.Where(each => !given.ContainsKey(each.Key)))
        {
            if (Path.Combine(mine.Folder, name) is var there && File.Exists(there) && Sum(there) == was && IsSettled(there))
            {
                Between?.Invoke();
                File.Delete(there);
            }
        }
        return given;
    }

    /// <summary>Whether all that was saved in a file is in it, and none in one beside it.</summary>
    private static bool IsSettled(string file) => !Unsettled.Any(each => File.Exists(file + each));

    /// <summary>What the app itself has written into its bundle, as it did before it had a folder for it: taken over once, where the folder has none of that name,
    /// and left where it is; all that ever was.</summary>
    private IReadOnlyList<string> BringWritten(State mine, string taking, Dictionary<string, string> given)
    {
        const string Bundle = ".app/";
        string published = Path.Combine(lies, Ours, PublishedName);
        if (!File.Exists(published))
        {
            return mine.Taken;
        }
        HashSet<string> names = [.. File.ReadAllLines(published).Select(line => line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..])];
        string at = lies[(lies.LastIndexOf(Bundle + "Contents/", StringComparison.Ordinal) + Bundle.Length)..];
        string[] written = [.. Directory.EnumerateFiles(lies, "*", SearchOption.AllDirectories).Select(each => each[lies.Length..])
            .Where(each => !names.Contains(at + each) && !each.StartsWith(Ours, StringComparison.Ordinal) && !given.ContainsKey(each) && !mine.Taken.Contains(each) && Path.GetFileName(each) != ".DS_Store" && !each.EndsWith("-shm", StringComparison.Ordinal))];
        // A database's last part goes before it: where this is ended between the two, the next start brings what is missing before the app opens any.
        foreach (string name in written.OrderBy(each => Unsettled.Any(end => each.EndsWith(end, StringComparison.Ordinal)) ? 0 : 1))
        {
            if (!File.Exists(Path.Combine(mine.Folder, name)))
            {
                Put(lies + name, Path.Combine(mine.Folder, name), taking);
            }
        }
        return [.. mine.Taken, .. written];
    }

    /// <summary>The app's assemblies and its program, for one that looks for them beside itself: links, as they are the bundle's, and none of the version before.</summary>
    private List<string> Link(State mine)
    {
        foreach (string each in mine.Links.Select(each => Path.Combine(mine.Folder, each)))
        {
            if (new FileInfo(each).LinkTarget is not null)
            {
                Between?.Invoke();
                File.Delete(each);
            }
        }
        List<string> links = [];
        foreach ((string name, string target) in list.Where(each => each[0] == Linked).Select(each => (each[1..], lies + each[1..])).Concat(runs is null ? [] : [(Path.GetFileName(runs), runs)]))
        {
            string link = Path.Combine(mine.Folder, name);
            if (!File.Exists(target))
            {
                continue;
            }
            // One that a start made which was ended before it noted that.
            if (new FileInfo(link).LinkTarget is { } led && led != target)
            {
                File.Delete(link);
            }
            if (new FileInfo(link) is { Exists: false, LinkTarget: null })
            {
                Between?.Invoke();
                Directory.CreateDirectory(Path.GetDirectoryName(link)!);
                File.CreateSymbolicLink(link, target);
            }
            if (new FileInfo(link).LinkTarget is not null)
            {
                links.Add(name);
            }
        }
        return links;
    }

    /// <summary>Puts a copy of a file in a place, whole or not at all: on the disk before it has its name.</summary>
    private void Put(string from, string to, string taking)
    {
        string made = Path.Combine(taking, "file");
        Between?.Invoke();
        File.Copy(from, made, overwrite: true);
        Between?.Invoke();
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(made, File.GetUnixFileMode(made) | UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        using (FileStream whole = new(made, FileMode.Open, FileAccess.ReadWrite))
        {
            whole.Flush(flushToDisk: true);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Move(made, to, overwrite: true);
    }

    private static string Sum(string file)
    {
        using FileStream read = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(read));
    }

    /// <summary>This start's alone until it is let go of: of two at once, the second finds all of it done.</summary>
    private static FileStream Alone(string file)
    {
        const int Tries = 1200, Between = 50;
        for (int tries = 0; ; tries++)
        {
            try
            {
                return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (tries < Tries)
            {
                Thread.Sleep(Between);
            }
        }
    }
}
