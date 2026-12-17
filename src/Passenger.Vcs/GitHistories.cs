using System.Globalization;
using System.Text;
using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>A file's copies in a repository's history, read as data: every git here runs as one in a folder not trusted
/// does (<see cref="UntrustedGit"/>), whatever the folder's trust, so no hook, fsmonitor or filter runs, and it reaches at
/// most the one remote it is given. A remote's history is kept as a blobless partial clone in a folder of the caller's
/// (commits and trees, nothing checked out), each copy's bytes fetched only as it is read; a folder in a checkout reads its
/// own. Paths go on git's input, never its command line; what a walk took is kept by refs of its own.</summary>
public sealed partial class Git
{
    /// <summary>The ref a remote history's fetch keeps the remote's default branch at.</summary>
    private const string HistoryHead = "refs/passenger/head";

    /// <summary>Where a walk keeps the copy it took of a file, and the commit it walked from, each by a hash of the file's path.</summary>
    private const string TakenRefs = "refs/passenger/taken/";

    private const string WalkedRefs = "refs/passenger/walked/";

    /// <summary>A remote repository's history fetched into <paramref name="folder"/>, cloned there first where nothing is:
    /// its commits and trees, those it has already passed over. The commit its default branch is at, or why not.</summary>
    public static async Task<(string? Head, Words? Why)> FetchHistoryAsync(string address, string folder, CancellationToken cancel)
    {
        string reach = ProtocolOf(address);
        if (!File.Exists(Path.Combine(folder, "HEAD")))
        {
            // What a clone ended partway left is no repository to fetch into.
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
            string parent = Path.GetDirectoryName(folder)!;
            Directory.CreateDirectory(parent);
            // After "--" an address that begins with a dash is an address, never an option.
            (GitResult cloned, _) = await RunAsync(parent, ["clone", "--bare", "--filter=blob:none", "--no-tags", "--quiet", "--", address, folder], TextAsync,
                cancel: cancel, reaching: reach);
            if (!cloned.Succeeded)
            {
                return (null, cloned.SaidInLine);
            }
        }
        (GitResult fetched, _) = await RunAsync(folder, ["fetch", "--quiet", "--no-tags", "--filter=blob:none", "origin", $"+HEAD:{HistoryHead}"], TextAsync,
            cancel: cancel, reaching: reach);
        if (!fetched.Succeeded)
        {
            return (null, fetched.SaidInLine);
        }
        return await CommitOfAsync(folder, HistoryHead, cancel);
    }

    /// <summary>The checkout a folder is in, as git finds it: its top, and the folder's path from there ("" at the top,
    /// else ending in /); null where it is in none.</summary>
    public static async Task<(string Top, string Prefix)?> CheckoutOfAsync(string folder, CancellationToken cancel)
    {
        (GitResult found, string? said) = await RunAsync(folder, ["rev-parse", "--show-toplevel", "--show-prefix"], TextAsync, cancel: cancel, reaching: string.Empty);
        return found.Succeeded && said?.Split('\n') is [{ Length: > 0 } top, var prefix, ..] ? (top, prefix) : null;
    }

    /// <summary>The commit a revision names in a repository, or why not.</summary>
    public static async Task<(string? Head, Words? Why)> CommitOfAsync(string repository, string revision, CancellationToken cancel)
    {
        (GitResult named, string? commit) = await RunAsync(repository, ["rev-parse", "--verify", "--quiet", $"{revision}^{{commit}}"], TextAsync,
            cancel: cancel, reaching: string.Empty);
        return named.Succeeded && commit?.Trim() is { Length: > 0 } sha ? (sha, null) : (null, named.SaidInLine);
    }

    /// <summary>The commits that changed a file, newest first from <paramref name="revision"/>, each with when it was made;
    /// null with why where git could not say.</summary>
    public static async Task<(IReadOnlyList<(string Commit, DateTimeOffset When)>? Commits, Words? Why)> ChangesOfAsync(string repository, string revision,
        string path, CancellationToken cancel)
    {
        (GitResult walked, string? listed) = await RunAsync(repository, ["log", "--stdin", "--format=%H %ct"], TextAsync,
            Encoding.UTF8.GetBytes($"{revision}\n--\n{Literal(path)}\n"), cancel: cancel, reaching: string.Empty);
        if (!walked.Succeeded || listed is null)
        {
            return (null, walked.SaidInLine);
        }
        List<(string, DateTimeOffset)> commits = [];
        foreach (string line in listed.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Split(' ') is [{ } commit, { } time] && long.TryParse(time, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds))
            {
                commits.Add((commit, DateTimeOffset.FromUnixTimeSeconds(seconds)));
            }
        }
        return (commits, null);
    }

    /// <summary>A file's bytes at a commit as git keeps them, no filter run, fetched from <paramref name="address"/> where the
    /// history holds no copy yet (none for a checkout's own): null where the commit has no such file or it is past
    /// <paramref name="most"/> bytes (its size then given), with why where git could not read it.</summary>
    public static async Task<(byte[]? Bytes, long Size, Words? Why)> CopyAtAsync(string repository, string commit, string path, long most, string? address,
        CancellationToken cancel)
    {
        string reaching = address is null ? string.Empty : ProtocolOf(address);
        if (path.AsSpan().IndexOfAny('\n', '\r') >= 0)
        {
            // The batch takes a name a line.
            return (null, 0, null);
        }
        long size = 0;
        (GitResult read, byte[]? bytes) = await RunAsync(repository, ["cat-file", "--batch"], async output =>
        {
            // "<object> blob <size>", its bytes and a line break; or "<name> missing".
            string header = await HeaderAsync(output);
            if (header.Split(' ') is not [_, "blob", { } length] || !long.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size > most)
            {
                return null;
            }
            byte[] copy = new byte[size];
            await output.ReadExactlyAsync(copy, cancel);
            return copy;
        }, Encoding.UTF8.GetBytes($"{commit}:{path}\n"), cancel: cancel, reaching: reaching);
        return (bytes, size, read.Succeeded || bytes is not null ? null : read.SaidInLine);
    }

    /// <summary>When a commit was made, or null where git could not say.</summary>
    public static async Task<DateTimeOffset?> CommittedAsync(string repository, string commit, CancellationToken cancel)
    {
        (GitResult read, string? time) = await RunAsync(repository, ["log", "-1", "--format=%ct", commit], TextAsync, cancel: cancel, reaching: string.Empty);
        return read.Succeeded && long.TryParse(time?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
    }

    /// <summary>What a walk took of a file's history as last kept: the commit it walked from, and the copy it took there,
    /// null where it found none; null where it never walked it.</summary>
    public static async Task<(string Walked, string? Taken)?> TakenAsync(string repository, string path, CancellationToken cancel)
    {
        string key = FileNames.Hash(path, 16);
        (GitResult listed, string? refs) = await RunAsync(repository, ["for-each-ref", "--format=%(refname) %(objectname)", "refs/passenger/"], TextAsync,
            cancel: cancel, reaching: string.Empty);
        if (!listed.Succeeded || refs is null)
        {
            return null;
        }
        Dictionary<string, string> named = refs.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' '))
            .Where(parts => parts.Length == 2).ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);
        return named.TryGetValue(WalkedRefs + key, out string? walked) ? (walked, named.GetValueOrDefault(TakenRefs + key)) : null;
    }

    /// <summary>Keeps what a walk of a file's history from <paramref name="walked"/> took: the copy's commit, or none.</summary>
    public static async Task<Words?> TakeAsync(string repository, string path, string walked, string? taken, CancellationToken cancel)
    {
        string key = FileNames.Hash(path, 16);
        string input = $"update {WalkedRefs}{key} {walked}\n" + (taken is null ? $"delete {TakenRefs}{key}\n" : $"update {TakenRefs}{key} {taken}\n");
        (GitResult kept, _) = await RunAsync(repository, ["update-ref", "--stdin"], TextAsync, Encoding.UTF8.GetBytes(input), cancel: cancel, reaching: string.Empty);
        return kept.Succeeded ? null : kept.SaidInLine;
    }

    /// <summary>The protocol git reaches an address by: a path's or a file address's is file.</summary>
    private static string ProtocolOf(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && !uri.IsFile ? uri.Scheme.ToLowerInvariant() : "file";

    /// <summary>A line of git's output up to its line break, read a byte at a time so the bytes after it stay unread.</summary>
    private static async Task<string> HeaderAsync(Stream output)
    {
        List<byte> line = [];
        byte[] one = new byte[1];
        while (line.Count < 4096 && await output.ReadAsync(one) == 1 && one[0] != (byte)'\n')
        {
            line.Add(one[0]);
        }
        return Encoding.UTF8.GetString([.. line]);
    }
}
