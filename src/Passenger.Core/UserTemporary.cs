using System.Diagnostics;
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
        if (Path.GetDirectoryName(kept) is { } within && Interlocked.Exchange(ref lookedThrough, 1) == 0)
        {
            // Unheld: a look through every state's folders, which nothing shown waits for and the folder made above never needs.
            UnawaitedWork.Observe(BackgroundWork.Unheld(() => LetGoOfLeft(within)));
        }
        return own;
    }

    /// <summary>1 once this process has looked through every state's folders (<see cref="LetGoOfLeft"/>).</summary>
    private static int lookedThrough;

    /// <summary>The kind of a state's own folder holding each C# language server's own, a process's own each.</summary>
    public const string LanguageServers = "roslyn";

    /// <summary>The kind of a state's own folder holding what a look through a program for native AOT writes, a process's own each.</summary>
    public const string AotLooks = "aot";

    /// <summary>The kind of a state's own folder holding the commands typed in place in a run configuration, as the files its shell runs, a process's own each.</summary>
    public const string ShellCommands = "commands";

    /// <summary>The kind of a state's own folder holding the keys that sign a build under way, a process's own each.</summary>
    public const string SigningKeys = "keys";

    /// <summary>The kind of a state's own folder holding the profile of each browser that draws a page unseen, a process's own each.</summary>
    public const string PageBrowsers = "pages";

    /// <summary>What an app is built into to see whether it builds for each system (<see cref="OfThisProcess"/>).</summary>
    public const string Proofs = "proofs";

    /// <summary>What begins the kind of a state's own folder holding an installation's dotnet alone, a process's own each.</summary>
    public const string DotnetHosts = "dotnet-";

    /// <summary>How long a state's own folder (its sockets') stays empty and untouched before another Passenger's start takes
    /// it: one a process has just made is used at once.</summary>
    private static readonly TimeSpan Idle = TimeSpan.FromHours(1);

    /// <summary>How many hex digits name a state (<see cref="Of"/>).</summary>
    private const int Hashed = 10;

    /// <summary>The kind a state's folder is named for (<see cref="Of"/>), empty for the state's own; null for any other name.</summary>
    private static string? KindOf(string name) =>
        name.Length >= Prefix.Length + Hashed && name.StartsWith(Prefix, StringComparison.Ordinal) && !name.AsSpan(Prefix.Length, Hashed).ContainsAnyExcept("0123456789abcdef")
            ? name.Length == Prefix.Length + Hashed ? string.Empty
            : name.Length > Prefix.Length + Hashed + 1 && name[Prefix.Length + Hashed] == '-' ? name[(Prefix.Length + Hashed + 1)..] : null
            : null;

    /// <summary>Whether a kind of state's folder holds only what processes made for themselves, each named for its process
    /// first: the state's own (its sockets, <see cref="SocketFolders"/>), and the language servers', looks for AOT, shell commands', SDK's and dotnet's.</summary>
    private static bool ByProcess(string kind) => kind.Length == 0 || kind == LanguageServers || kind == AotLooks || kind == ShellCommands || kind == SigningKeys || kind == Proofs || kind == SdkTemporary.Kind || kind.StartsWith(DotnetHosts, StringComparison.Ordinal);

    /// <summary>Takes from <paramref name="within"/> what Passengers no longer running left of every state's folders, killed
    /// with their watchdog or as the machine stopped: in each kind made a process's own at a time (<see cref="ByProcess"/>),
    /// what each gone process made (<see cref="LetGoOfGone"/>), then the folder left empty, never one a running process's is
    /// in, nor one made again meanwhile; a state's own folder only once untouched for <see cref="Idle"/>, and a dotnet's
    /// link an older Passenger kept for every process of a state only once no process of the state runs.</summary>
    internal static void LetGoOfLeft(string within)
    {
        DateTime untouched = DateTime.UtcNow - Idle;
        foreach (IGrouping<string, (string Folder, string Kind)> state in Directory.EnumerateDirectories(within, $"{Prefix}*")
            .Select(folder => (Folder: folder, Kind: KindOf(Path.GetFileName(folder))))
            .Where(each => each.Kind is { } kind && ByProcess(kind)).Select(each => (each.Folder, Kind: each.Kind!))
            .GroupBy(each => Path.GetFileName(each.Folder)[..(Prefix.Length + Hashed)], StringComparer.Ordinal))
        {
            bool held = false;
            HashSet<string> idle = new(StringComparer.Ordinal);
            foreach ((string folder, string kind) in state)
            {
                Try(() =>
                {
                    // Untouched as found, before what gone processes left is taken out of it.
                    if (kind.Length > 0 || Directory.GetLastWriteTimeUtc(folder) < untouched)
                    {
                        idle.Add(folder);
                    }
                    LetGoOfGone(folder);
                    held |= Directory.EnumerateFileSystemEntries(folder).Any(entry => OwnerOf(Path.GetFileName(entry)) is not null);
                });
            }
            foreach ((string folder, string kind) in state)
            {
                Try(() =>
                {
                    if (!held && kind.StartsWith(DotnetHosts, StringComparison.Ordinal))
                    {
                        Remove(Path.Combine(folder, Dotnet.HostName));
                        Remove(Path.Combine(folder, Dotnet.HostCommand));
                    }
                    if (idle.Contains(folder))
                    {
                        // Removed only while empty, as rmdir does: a folder another Passenger makes in it meanwhile keeps it.
                        Directory.Delete(folder, recursive: false);
                    }
                });
            }
        }

        static void Try(Action look)
        {
            try
            {
                look();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Something still in it, another user's on a shared /tmp, or gone already: it stays as it is.
            }
        }
    }

    /// <summary>Removes each file or folder in <paramref name="kept"/> named for a process (its id, then a dash, a dot or
    /// nothing) that is no longer running, nor this one: what a Passenger killed, or one on Windows, left of its own
    /// (<see cref="OfThisProcess"/>, a socket of <see cref="SocketFolders"/>).</summary>
    public static void LetGoOfGone(string kept)
    {
        foreach (string left in Directory.EnumerateFileSystemEntries(kept))
        {
            if (OwnerOf(Path.GetFileName(left)) is int owner && owner != Environment.ProcessId && !DotnetProcesses.Runs(owner))
            {
                Remove(left);
            }
        }
    }

    /// <summary>The process an entry of a state's folder is named for (its id, then a dash, a dot or nothing); null for none.</summary>
    internal static int? OwnerOf(ReadOnlySpan<char> name)
    {
        int end = name.IndexOfAny('-', '.');
        return int.TryParse(end < 0 ? name : name[..end], NumberStyles.None, CultureInfo.InvariantCulture, out int owner) ? owner : null;
    }

    /// <summary>A state's folder of its own when it is there and the user's alone (<see cref="Own"/>), else null: one never
    /// made, a link, or one another user made first.</summary>
    public static string? Found(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return null;
        }
        try
        {
            return Own(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Removes a folder of this process's own (<see cref="OfThisProcess"/>) once what it was made for has ended, what
    /// that wrote in it with it; one that cannot be removed stays for the watchdog or the next start.</summary>
    public static void LetGo(string own) => Remove(own);

    /// <summary><see cref="LetGo"/> of a folder a program loaded libraries from, which Windows may hold for a while after that
    /// program's end: tried again each second until <paramref name="limit"/>, then left to the next start.</summary>
    public static async Task LetGoOfLoadedAsync(string own, TimeSpan limit)
    {
        long from = Stopwatch.GetTimestamp();
        while (WhyKept(own) is { } why)
        {
            if (!OperatingSystem.IsWindows() || Stopwatch.GetElapsedTime(from) > limit)
            {
                Say(own, why);
                return;
            }
            await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }
    }

    private static void Remove(string folder)
    {
        if (WhyKept(folder) is { } why)
        {
            Say(folder, why);
        }
    }

    private static void Say(string folder, Exception why) =>
        PassengerLog.Write($"A temporary folder Passenger no longer needs stays, {folder}: {why.Message}");

    /// <summary>Removes a folder, a file or a link; what the system refused it with, or null once it is gone.</summary>
    private static Exception? WhyKept(string folder)
    {
        try
        {
            if (new DirectoryInfo(folder) is { Exists: true, LinkTarget: null })
            {
                Directory.Delete(folder, recursive: true);
            }
            else if (new FileInfo(folder) is { Exists: true } or { LinkTarget: not null })
            {
                // A socket, a file kept beside one, or a link, which goes alone.
                File.Delete(folder);
            }
        }
        catch (DirectoryNotFoundException)
        {
            // Gone already: nothing is left of it.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error;
        }
        return null;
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
