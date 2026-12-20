using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.Core;

/// <summary>The user's own temporary folder, whatever TMPDIR says: macOS's per-user one as the system names it, on the
/// startup disk wherever the home folder is; Linux's XDG_RUNTIME_DIR, else /tmp; Windows' temporary folder. A state
/// folder's own folders in it are named by a short hash of the user and the state folder (<see cref="Of"/>), so each
/// state has its own whatever its path's length.</summary>
public static partial class UserTemporary
{
    /// <summary>The user's own temporary folder (an agent's environment may point TMPDIR elsewhere).</summary>
    public static string Folder()
    {
        if (OperatingSystem.IsMacOS() && DarwinUserTemp() is { } own)
        {
            return own;
        }
        if (OperatingSystem.IsLinux())
        {
            return Environment.GetEnvironmentVariable(SocketFolders.RuntimeVariable) is { Length: > 0 } runtime && Path.IsPathFullyQualified(runtime) && Directory.Exists(runtime)
                ? runtime
                : "/tmp";
        }
        return Path.GetTempPath();
    }

    /// <summary>The variables a program takes its temporary folder from: on Windows TMP, else TEMP; elsewhere TMPDIR.</summary>
    public static IReadOnlyList<string> Variables { get; } = OperatingSystem.IsWindows() ? ["TMP", "TEMP"] : ["TMPDIR"];

    /// <summary>A state folder's own folder in <see cref="Folder"/>, <c>passenger-HASH</c>, or <c>passenger-HASH-KIND</c>
    /// for a <paramref name="kind"/> of it; made by its caller.</summary>
    public static string Of(string state, string? kind = null)
    {
        string key = $"{Environment.UserName}\n{Path.TrimEndingDirectorySeparator(PathNames.Canonical(state))}";
        string hash = FileNames.Hash(key, Hashed);
        return Path.Combine(Folder(), kind is null ? $"{Prefix}{hash}" : $"{Prefix}{hash}-{kind}");
    }

    /// <summary>What begins the name of every state's own folder (<see cref="Of"/>).</summary>
    private const string Prefix = "passenger-";

    /// <summary>Removes the folders of states let go of for good (a screenshot's, a test run's): each one's own and those of
    /// each kind of it (<see cref="Of"/>), found in one look through <see cref="Folder"/>. One that cannot be removed stays.</summary>
    public static void LetGoOf(IEnumerable<string> states)
    {
        HashSet<string> names = new(states.Select(state => Path.GetFileName(Of(state))), StringComparer.Ordinal);
        if (names.Count == 0 || !Directory.Exists(Folder()))
        {
            return;
        }
        foreach (string folder in Directory.EnumerateDirectories(Folder(), Prefix + "*"))
        {
            string name = Path.GetFileName(folder);
            int kind = name.IndexOf('-', Prefix.Length);
            if (names.Contains(kind < 0 ? name : name[..kind]))
            {
                Remove(folder);
            }
        }
    }

    /// <summary>A folder of this process's own in <paramref name="kept"/> (a state's own folder of a kind, made the user's by
    /// <see cref="Own"/>): named for its id, then <paramref name="suffix"/>, and made the user's alone. Those of processes no
    /// longer running go as it is made (<see cref="LetGoOfGone"/>); this process's, and <paramref name="kept"/> left empty,
    /// with the watchdog once Passenger and its children have ended (<see cref="ChildProcesses.AtIdeEnd"/>), else at the next
    /// start, every state's (<see cref="LetGoOfLeft"/>). An <see cref="IOException"/> where it cannot be the user's own.</summary>
    public static string OfThisProcess(string kept, string suffix = "")
    {
        string id = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        string own = Own(Path.Combine(kept, id + suffix));
        // Another Passenger's look may have taken it as empty before the folder above made it again: the user's alone still.
        Own(kept);
        LetGoOfGone(kept);
        string named = Path.Combine(kept, id);
        ChildProcesses.AtIdeEnd($"{nameof(UserTemporary)} {kept}",
            $"rm -rf -- {ShellKinds.QuotedAsSh(named)} {ShellKinds.QuotedAsSh(named)}-*; rmdir -- {ShellKinds.QuotedAsSh(kept)} 2>/dev/null");
        if (Path.GetDirectoryName(kept) is { } within && KindOf(Path.GetFileName(kept)) is { } kind && LookedThrough.TryAdd(kind, true))
        {
            // Unheld: a look through every state's folders, which nothing shown waits for and the folder made above never needs.
            UnawaitedWork.Observe(BackgroundWork.Unheld(() => LetGoOfLeft(within, kind)));
        }
        return own;
    }

    /// <summary>The kinds whose every state's folders this process has looked through (<see cref="LetGoOfLeft"/>).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> LookedThrough = new(StringComparer.Ordinal);

    /// <summary>How many hex digits name a state (<see cref="Of"/>).</summary>
    private const int Hashed = 10;

    /// <summary>The kind a state's own folder of a kind is named for (<see cref="Of"/>); null for any other name.</summary>
    private static string? KindOf(string name) =>
        name.Length > Prefix.Length + Hashed + 1 && name.StartsWith(Prefix, StringComparison.Ordinal) && name[Prefix.Length + Hashed] == '-'
        && !name.AsSpan(Prefix.Length, Hashed).ContainsAnyExcept("0123456789abcdef") ? name[(Prefix.Length + Hashed + 1)..] : null;

    /// <summary>Takes from <paramref name="within"/> what Passengers no longer running left of every state's folders of a
    /// <paramref name="kind"/> (<see cref="Of"/>), killed with their watchdog or as the machine stopped: each one's own
    /// (<see cref="LetGoOfGone"/>), then each state's folder of the kind left empty, never one a running process's folder
    /// is in, nor one made again meanwhile, which holds the folder of the process that made it.</summary>
    internal static void LetGoOfLeft(string within, string kind)
    {
        foreach (string kept in Directory.EnumerateDirectories(within, $"{Prefix}*-{kind}"))
        {
            if (KindOf(Path.GetFileName(kept)) != kind)
            {
                continue;
            }
            try
            {
                LetGoOfGone(kept);
                // Removed only while empty, as rmdir does: a folder another Passenger makes in it meanwhile keeps it.
                Directory.Delete(kept, recursive: false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Something still in it, another user's on a shared /tmp, or gone already: it stays as it is.
            }
        }
    }

    /// <summary>Removes each folder in <paramref name="kept"/> named for a process (its id, then a dash or nothing) that is no
    /// longer running, nor this one: what a Passenger killed, or one on Windows, left of its own (<see cref="OfThisProcess"/>).</summary>
    internal static void LetGoOfGone(string kept)
    {
        foreach (string left in Directory.EnumerateDirectories(kept))
        {
            ReadOnlySpan<char> name = Path.GetFileName(left.AsSpan());
            int dash = name.IndexOf('-');
            if (int.TryParse(dash < 0 ? name : name[..dash], NumberStyles.None, CultureInfo.InvariantCulture, out int owner)
                && owner != Environment.ProcessId && !DotnetProcesses.Runs(owner))
            {
                Remove(left);
            }
        }
    }

    /// <summary>Removes a folder of this process's own (<see cref="OfThisProcess"/>) once what it was made for has ended, what
    /// that wrote in it with it; one that cannot be removed stays for the watchdog or the next start.</summary>
    public static void LetGo(string own) => Remove(own);

    private static void Remove(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Gone already: nothing is left of it.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            PassengerLog.Write($"A temporary folder Passenger no longer needs stays, {folder}: {error.Message}");
        }
    }

    /// <summary><paramref name="folder"/> made the user's alone (mode 0700), or an <see cref="IOException"/> saying why not:
    /// a link, or one another user made first (on Linux's shared /tmp), whose mode only its owner may set. On Windows the
    /// user's temporary folder, under their profile, is theirs alone already.</summary>
    public static string Own(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            return folder;
        }
        const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        try
        {
            Directory.CreateDirectory(folder, Owner);
            if (new DirectoryInfo(folder).LinkTarget is not null)
            {
                throw new DiskRefusedException(LinkNotOwn(Words.Verbatim(folder)));
            }
            File.SetUnixFileMode(folder, Owner);
        }
        catch (UnauthorizedAccessException another)
        {
            throw new DiskRefusedException(NotOwn(Words.Verbatim(folder)), another);
        }
        return folder;
    }

    private static unsafe string? DarwinUserTemp()
    {
        const int DarwinUserTempDir = 65537;
        byte* buffer = stackalloc byte[1024];
        nuint length = Confstr(DarwinUserTempDir, buffer, 1024);
        return length is > 1 and <= 1024 ? Encoding.UTF8.GetString(buffer, (int)length - 1) : null;
    }

    [LibraryImport("libc", EntryPoint = "confstr")]
    private static unsafe partial nuint Confstr(int name, byte* buffer, nuint length);
}
