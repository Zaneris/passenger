using System.Diagnostics;
using System.Globalization;
using Passenger.Core;
using Velopack.Locators;

namespace Passenger.App.Updates;

/// <summary>How this copy of Passenger installs a newer release: it downloads the release's package for this system in
/// the background, checks it against the SHA-256 the release gives (and the app's signature on macOS), and installs it
/// as Passenger ends, starting the new version when the person chose Restart to Update. Only a copy that Passenger's
/// installer (Windows), disk image (macOS) or archive (Linux) put in place has one.</summary>
public abstract partial class Updater
{
    /// <summary>Where this copy is installed, for the log.</summary>
    public abstract string Installed { get; }

    /// <summary>The version made ready to install, or null.</summary>
    public string? Ready { get; protected set; }

    /// <summary>How large what is being downloaded is, in bytes, as the release says; 0 before anything is.</summary>
    public long Downloading { get; protected set; }

    /// <summary>The version a patch failed to make here, which is downloaded whole from then on; kept across starts by who keeps
    /// this copy's state, so a patch that fails once isn't tried at each start.</summary>
    public string? Unpatched { get; set; }

    /// <summary>The version whose installed files were found other than released, which no patch fits: this copy takes each
    /// release whole until an update has put them right. Kept as <see cref="Unpatched"/> is.</summary>
    public string? Altered { get; set; }

    /// <summary>The version of this copy, which a patch is from.</summary>
    protected virtual string Running => Product.Version;

    /// <summary>The release's SHA256SUMS as read for the download under way, for every file of it.</summary>
    private (Uri From, string Text)? sums;

    /// <summary>Why the last <see cref="Install"/> left the copy as it was, for the next start to say; null when it
    /// installed, or had nothing to install.</summary>
    public Words? NotInstalled { get; private set; }

    /// <summary>What <see cref="Install"/> was given to keep why it leaves the copy as it was, while it runs.</summary>
    private Action<Words>? keeping;

    /// <summary>Why a version that was to install as the last session ended did not, in the installer's own words, read
    /// off the window's thread at the next start: null where the installer keeps none, or said nothing.</summary>
    public virtual Words? WhyNotInstalled(string version) => null;

    /// <summary>What installing asks of the person, said before Restart to Update (an administrator's password); null for
    /// an install that asks nothing, which closing Passenger installs too.</summary>
    public virtual Words? Asks => null;

    /// <summary>How installing goes, said before Restart to Update where it asks nothing but is worth knowing (as root
    /// through sudo, with no password); null for none to say.</summary>
    public virtual Words? HowInstalled => null;

    /// <summary>Whether this copy leaves a newer release to something else after all (a package manager), found off the
    /// caller's thread before anything is downloaded: null when it installs the release itself.</summary>
    public virtual Task<UpdatedElsewhere?> ElsewhereAsync(CancellationToken cancel) => Task.FromResult<UpdatedElsewhere?>(null);

    /// <summary>Removes what an earlier update left beside this copy (the release it replaced), as the copy starts.</summary>
    public virtual Task TidyAsync() => Task.CompletedTask;

    /// <summary>What this copy does about a newer release, for the start's log, once whether a package manager owns it is
    /// known: a package's is updated by its package manager, an unpacked copy's by hand, an installed copy's by itself.</summary>
    public async Task<string> UpdatedByAsync(CancellationToken cancel) =>
        await ElsewhereAsync(cancel).ConfigureAwait(false) is { } elsewhere ? elsewhere.Why.English : $"This copy installs updates itself, in {Installed}.";

    /// <summary>Downloads the release's package for this system and checks it, off the caller's thread, reporting the
    /// percent done. Never throws but for <paramref name="cancel"/>: a refusal or a failure is an answer.</summary>
    public async Task<UpdateOutcome> DownloadAsync(LatestRelease release, Action<int> progress, CancellationToken cancel)
    {
        Ready = null;
        sums = null;
        Downloading = 0;
        try
        {
            UpdateOutcome outcome = await PrepareAsync(release, progress, cancel).ConfigureAwait(false);
            if (outcome is UpdateOutcome.Ready)
            {
                Ready = release.Version;
            }
            return outcome;
        }
        catch (UpdateRefusedException refused)
        {
            await DiscardAsync().ConfigureAwait(false);
            return new UpdateOutcome.Refused(refused.Why,
                $"Passenger {release.Version} was not installed: {refused.Message}{(refused.Detail is { } detail ? $" ({detail})" : string.Empty)}");
        }
        catch (Exception error) when (error is UpdateFailedException or IOException or UnauthorizedAccessException or TimeoutException
            or System.ComponentModel.Win32Exception)
        {
            await DiscardAsync().ConfigureAwait(false);
            return new UpdateOutcome.Failed(RefusedException.Of(error), $"could not download Passenger {release.Version}: {error.Message}");
        }
    }

    /// <summary>What <see cref="DownloadAsync"/> does for this system: throws <see cref="UpdateRefusedException"/> for a
    /// package that is not what the release says, <see cref="UpdateFailedException"/> for one that would not come.</summary>
    protected abstract Task<UpdateOutcome> PrepareAsync(LatestRelease release, Action<int> progress, CancellationToken cancel);

    /// <summary>Installs the version made ready, as the process ends (its window closed, what it started ended), and
    /// starts it when <paramref name="restart"/>. A failure is logged, and leaves the copy as it was, why given to
    /// <paramref name="keep"/> as soon as it is known, before anything starts: a new start may read what is kept at once.</summary>
    public void Install(bool restart, Action<Words> keep)
    {
        NotInstalled = null;
        keeping = keep;
        try
        {
            InstallReady(restart);
        }
        finally
        {
            keeping = null;
        }
    }

    /// <summary>What <see cref="Install"/> does for this system.</summary>
    protected abstract void InstallReady(bool restart);

    /// <summary>The copy stays as it was: why, kept at once through what <see cref="Install"/> was given.</summary>
    protected void LeftAsItWas(Words why)
    {
        NotInstalled = why;
        keeping?.Invoke(why);
    }

    /// <summary>Drops a download made or under way, as Check for updates turned off asks.</summary>
    public abstract Task DiscardAsync();

    /// <summary>The other processes running from this install, by id: each system's own look.</summary>
    protected abstract IReadOnlyList<int> RunningHere();

    /// <summary>This system's package of a release and the release's SHA256SUMS, or null where it carries either not, which
    /// <see cref="Announced"/> says.</summary>
    protected static ReleasePackage? PackageOf(LatestRelease release) =>
        Releases.ThisSystemsAsset() is { } asset && release.File(asset) is { } download && release.File(ReleaseSums.Name) is { } sums
            ? new ReleasePackage(download, sums)
            : null;

    /// <summary>A release only announced, saying what it does not carry: this system's package, <paramref name="kind"/> where
    /// this processor has no asset's name, else its SHA256SUMS.</summary>
    protected static UpdateOutcome.Unavailable Announced(LatestRelease release, string kind)
    {
        string? asset = Releases.ThisSystemsAsset();
        string missing = asset is null || release.File(asset) is null ? asset ?? kind : ReleaseSums.Name;
        return new UpdateOutcome.Unavailable($"Passenger {release.Version} is only announced: its release carries no {missing}");
    }

    /// <summary>Downloads a release's package into <paramref name="folder"/>, checked against the SHA-256 the release's
    /// SHA256SUMS gives it: the file saved and that SHA-256. An <see cref="UpdateRefusedException"/> where the sums give
    /// none or the download's differs; the file is the caller's to remove then.</summary>
    protected async Task<(string Saved, string Sha256)> DownloadCheckedAsync(ReleasePackage package, string folder, Action<int> progress, CancellationToken cancel)
    {
        string name = package.Download.Name;
        string expected = await SumAsync(package, cancel).ConfigureAwait(false);
        string saved = Path.Combine(folder, name);
        Downloading = package.Download.Size;
        string actual = await Releases.DownloadAsync(package.Download, saved, progress, cancel).ConfigureAwait(false);
        if (actual != expected)
        {
            throw new UpdateRefusedException(UpdatesWords.NoMatch(Words.Verbatim(name), Words.Verbatim(ReleaseSums.Name)),
                $"it is {actual}; {ReleaseSums.Name} says {expected}");
        }
        return (saved, expected);
    }

    /// <summary>The SHA-256 the release's SHA256SUMS gives its package for this system; an
    /// <see cref="UpdateRefusedException"/> where it gives none.</summary>
    protected async Task<string> SumAsync(ReleasePackage package, CancellationToken cancel) =>
        ReleaseSums.Of(await SumsAsync(package.Sums, cancel).ConfigureAwait(false), package.Download.Name)
            ?? throw new UpdateRefusedException(UpdatesWords.NoSum(Words.Verbatim(ReleaseSums.Name), Words.Verbatim(package.Download.Name)));

    /// <summary>The release's SHA256SUMS, asked for once a download: what a patch is checked against is what the whole download
    /// after it is.</summary>
    protected async Task<string> SumsAsync(ReleaseFile file, CancellationToken cancel)
    {
        if (sums is not { } read || read.From != file.Url)
        {
            sums = read = (file.Url, await Releases.ReadTextAsync(file, cancel).ConfigureAwait(false));
        }
        return read.Text;
    }

    /// <summary>The other Passenger processes whose executable is <paramref name="executable"/>, as the system names a
    /// process's executable, links resolved: the look of macOS and Linux.</summary>
    protected static IReadOnlyList<int> RunningAs(string executable)
    {
        string named = PathNames.Canonical(executable);
        return OthersRunning(path => PathNames.Same(path, named));
    }

    /// <summary>The other Passenger processes whose executable, as the system started it, <paramref name="whose"/> takes:
    /// Windows' known before its loader has listed it among its modules.</summary>
    protected static IReadOnlyList<int> OthersRunning(Func<string, bool> whose)
    {
        List<int> here = [];
        foreach (Process running in Process.GetProcessesByName("Passenger"))
        {
            using (running)
            {
                if (running.Id != Environment.ProcessId && (OperatingSystem.IsWindows() ? Kernel32.ExecutableOf(running.Id) : Libc.ExecutableOf(running.Id)) is { } path
                    && whose(path))
                {
                    here.Add(running.Id);
                }
            }
        }
        return here;
    }

    /// <summary>Whether the Passengers but the agents' relays running from <paramref name="from"/> hold the install of
    /// <paramref name="version"/> back, each named in the log and in why it did not install (<see cref="NotInstalled"/>).</summary>
    protected bool HeldBack(IReadOnlyList<OtherCopy> others, string version, string from)
    {
        if (!others.Any(other => !other.Relay))
        {
            return false;
        }
        Words named = Listed(others.Where(other => !other.Relay));
        IdeErrors.Write($"Updates: Passenger {version} waits to install: another Passenger runs from {from}: {named.English}");
        LeftAsItWas(UpdatesWords.OtherPassengerRan(Words.Verbatim(from), named));
        return true;
    }

    /// <summary>Removes a folder an update made, a failure logged.</summary>
    protected static void Remove(string? folder)
    {
        try
        {
            if (folder is not null && Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Updates: {folder} could not be removed: {error.Message}");
        }
    }

    /// <summary>A tool run where a failure to start or finish is an exit code of -1 saying why.</summary>
    protected static async Task<ChildResult> ToolAsync(ProcessStartInfo command, TimeSpan limit, CancellationToken cancel)
    {
        try
        {
            return await ChildProcesses.RunAsync(command, limit: limit, cancel: cancel).ConfigureAwait(false);
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            return new ChildResult(-1, string.Empty, error.Message);
        }
    }

    /// <summary>What runs from this install besides this process, whose files an install would change under it: agents'
    /// relays (<c>--mcp-attach</c>), which the install has follow it (<see cref="FollowRelays"/>), each with the folder it
    /// works in, and anything else, which holds the install back until it closes; one that answers about another worktree for
    /// either is no other, as it ends with it (<see cref="Mcp.WorktreeClaims.Holds"/>).</summary>
    public IReadOnlyList<OtherCopy> Others() =>
        [.. RunningHere().Where(id => !Mcp.WorktreeClaims.Holds(id)).Select(id => new OtherCopy(id, Mcp.McpProxy.RelayAt(id)))];

    /// <summary>A program in the install's way as a person is told of it: its process id and command line, or its
    /// executable where the system gives no command line.</summary>
    public static async Task<Words> NamedAsync(int processId)
    {
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                ChildResult shown = await ChildProcesses.RunAsync(ChildProcesses.Command("/bin/ps", ["-o", "args=", "-p", processId.ToString(CultureInfo.InvariantCulture)]),
                    limit: TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                if (shown.Succeeded && shown.Output.Trim() is { Length: > 0 } command)
                {
                    return UpdatesWords.ProcessRuns(Words.Verbatim(processId.ToString(CultureInfo.InvariantCulture)), Words.Verbatim(command));
                }
            }
            catch (Exception error) when (ChildFailures.Of(error))
            {
                // Named by its executable instead.
            }
        }
        try
        {
            using Process running = Process.GetProcessById(processId);
            string? executable = OperatingSystem.IsWindows() ? Kernel32.ExecutableOf(processId) : Libc.ExecutableOf(processId);
            return UpdatesWords.ProcessRuns(Words.Verbatim(processId.ToString(CultureInfo.InvariantCulture)), Words.Verbatim(executable ?? running.ProcessName));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return UpdatesWords.ProcessEnded(Words.Verbatim(processId.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>The relays ordered to follow the update (<see cref="HoldRelays"/>), until it is in place or given up.</summary>
    private readonly HashSet<int> ordered = [];

    /// <summary>Orders the agents' relays running from this install to follow the update about to be installed, on macOS
    /// and Linux: a call of theirs that finds no window waits for the updated app's from now on, rather than starting the
    /// app being replaced. Taken back by <see cref="LetRelaysGo"/>; nothing on Windows, where the install ends them.</summary>
    public void HoldRelays()
    {
        if (!OperatingSystem.IsWindows())
        {
            foreach (OtherCopy relay in Others().Where(other => other.Relay))
            {
                Order(relay);
            }
        }
    }

    /// <summary>Takes back each order to follow given (<see cref="HoldRelays"/>): the updated app is in place, or there is
    /// no update after all.</summary>
    public void LetRelaysGo()
    {
        int[] given;
        lock (ordered)
        {
            given = [.. ordered];
            ordered.Clear();
        }
        foreach (int relay in given)
        {
            try
            {
                Mcp.McpProxy.Unordered(relay);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: the agent's relay (process {relay}) was not told the update is in place, and waits up to two minutes for it: {error.Message}"));
            }
        }
    }

    private bool Order(OtherCopy relay)
    {
        try
        {
            Mcp.McpProxy.OrderFollowing(relay.ProcessId);
            lock (ordered)
            {
                ordered.Add(relay.ProcessId);
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: the agent's relay on {relay.Folder} (process {relay.ProcessId}) cannot be told to follow the update: {error.Message}"));
            return false;
        }
    }

    /// <summary>Has the agents' relays running from this install let go of it before it is replaced, each to start again
    /// from the updated app in its own process, as its agent's session: each ordered to follow, then SIGTERM, which it
    /// answers by waiting in a shell, off the app, until <see cref="LetRelaysGo"/>. One that has not let go within
    /// <see cref="RelayEnding"/> is ended (<see cref="EndRelays"/>), as every relay is on Windows, where a process cannot
    /// take another's place.</summary>
    protected void FollowRelays(IReadOnlyList<OtherCopy> others, string version)
    {
        if (OperatingSystem.IsWindows())
        {
            EndRelays(others, version);
            return;
        }
        List<OtherCopy> told = [];
        foreach (OtherCopy relay in others.Where(other => other.Relay))
        {
            if (Order(relay) && Libc.Signal(relay.ProcessId, Terminate) == 0)
            {
                told.Add(relay);
            }
        }
        Stopwatch waited = Stopwatch.StartNew();
        TimeSpan limit = Waits.Of(RelayEnding);
        List<OtherCopy> holding = [];
        foreach (OtherCopy relay in told)
        {
            TimeSpan left = limit - waited.Elapsed;
            if (SpinWait.SpinUntil(() => Mcp.McpProxy.LetGo(relay.ProcessId) || Libc.Signal(relay.ProcessId, 0) != 0, left > TimeSpan.Zero ? left : TimeSpan.Zero)
                && Mcp.McpProxy.LetGo(relay.ProcessId))
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: the agent's relay on {relay.Folder} (process {relay.ProcessId}) let go of the app to install Passenger {version}, ")
                    + "and starts again from it as its agent's session");
            }
            else if (Libc.Signal(relay.ProcessId, 0) == 0)
            {
                Mcp.McpProxy.Unordered(relay.ProcessId);
                holding.Add(relay);
            }
        }
        if (holding.Count > 0)
        {
            IdeErrors.Write($"Updates: {Plural.Of(holding.Count, "agent's relay", "agents' relays")} did not let go of the app within {Durations.Said(limit)}, and {Plural.Agreeing(holding.Count, "is", "are")} ended");
            EndRelays(holding, version);
        }
    }

    /// <summary>The programs in the install's way, named for the log, as the process ends.</summary>
    protected static Words Listed(IEnumerable<OtherCopy> blocking) =>
        blocking.Select(other => Synchronously.Run(() => NamedAsync(other.ProcessId))).Aggregate((first, then) => Clauses.Then(first, then));

    /// <summary>Ends the agents' relays running from this install before it is replaced, each told why first, which it
    /// says on its standard error: SIGTERM, then a kill for one still running after <see cref="RelayEnding"/>; on Windows
    /// a kill at once. Only the relay itself, never its process group, which is its agent's. Each agent reconnects.</summary>
    protected void EndRelays(IReadOnlyList<OtherCopy> others, string version)
    {
        string why = $"Passenger {version} is being installed in {Installed}, which ends this agent's connection to Passenger. "
            + "Reconnect the agent to Passenger to go on (/mcp in Claude Code).";
        List<(OtherCopy Relay, Process Process)> ending = [];
        foreach (OtherCopy relay in others.Where(o => o.Relay))
        {
            Process process;
            try
            {
                process = Process.GetProcessById(relay.ProcessId);
            }
            catch (ArgumentException)
            {
                // Ended meanwhile.
                continue;
            }
            try
            {
                Mcp.McpProxy.TellEnding(relay.ProcessId, why);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: the agent's relay on {relay.Folder} (process {relay.ProcessId}) ends without being told why: {error.Message}"));
            }
            try
            {
                if (OperatingSystem.IsWindows() || Libc.Signal(relay.ProcessId, Terminate) != 0)
                {
                    process.Kill();
                }
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Ended meanwhile.
            }
            ending.Add((relay, process));
        }
        TimeSpan limit = Waits.Of(RelayEnding);
        foreach ((OtherCopy relay, Process process) in ending)
        {
            using (process)
            {
                try
                {
                    string how = "it ended";
                    if (!process.WaitForExit(limit))
                    {
                        process.Kill();
                        process.WaitForExit(limit);
                        how = $"killed, still running {Durations.Said(limit)} after it was told to end";
                    }
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: ended the agent's relay on {relay.Folder} (process {relay.ProcessId}) to install Passenger {version}: {how}"));
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: the agent's relay on {relay.Folder} (process {relay.ProcessId}) could not be ended: {error.Message}"));
                }
            }
        }
    }

    /// <summary>How long a relay told to end has to end itself before it is killed.</summary>
    private static readonly TimeSpan RelayEnding = TimeSpan.FromSeconds(5);

    /// <summary>SIGTERM, as macOS and Linux number it.</summary>
    private const int Terminate = 15;

    /// <summary>What a copy that never installs a release itself, whatever put it in place, says of a newer one, linking
    /// the release's page: a portable one (<see cref="ThisCopy.Data"/>), its new build put in its place by hand, and one a
    /// package manager installed (<see cref="ThisCopy.PackageManager"/>), that manager's to update. Null for any other.</summary>
    public static UpdatedElsewhere? LeftElsewhere() =>
        ThisCopy.Data is { } data ? Portable(data, Releases.ThisSystemsAsset(portable: true))
        : ThisCopy.PackageManager is { } manager ? Packaged(manager)
        : null;

    /// <summary>What a portable copy keeping its state in <paramref name="data"/> says of a newer release.</summary>
    public static UpdatedElsewhere Portable(string data, string? asset) =>
        new(asset is null ? UpdatesWords.PortableBuild(Words.Verbatim(data), Words.Verbatim(ThisCopy.DataName))
            : UpdatesWords.Portable(Words.Verbatim(data), Words.Verbatim(asset), Words.Verbatim(ThisCopy.DataName)), Download: false);

    /// <summary>What a copy a package manager installed says of a newer release.</summary>
    public static UpdatedElsewhere Packaged(PackageManagerMark manager) =>
        new((manager.Manager, manager.Command) switch
        {
            ({ } named, { } command) => UpdatesWords.PackagedCommand(Words.Verbatim(named), Words.Verbatim(command)),
            ({ } named, null) => UpdatesWords.PackagedByManager(Words.Verbatim(named)),
            (null, { } command) => UpdatesWords.PackagedCommandByNone(Words.Verbatim(command)),
            _ => UpdatesWords.PackagedByNone,
        }, Download: false) { OfPreview = UpdatesWords.PreviewNotPackaged };

    /// <summary>The updater of the running copy, or null with why it cannot update itself: portable or a package manager's
    /// (<see cref="LeftElsewhere"/>), not in a disk image's app bundle or an installer's folder, or where it cannot replace
    /// itself; and, where the person can do something about it, what its notice of a newer release says
    /// (<paramref name="elsewhere"/>: a portable copy's, a package manager's, a Mac copy that would update itself once
    /// moved), null for a build from source.</summary>
    public static Updater? OfThisCopy(string stateFolder, out string why, out UpdatedElsewhere? elsewhere)
    {
        elsewhere = LeftElsewhere();
        if (elsewhere is not null)
        {
            why = elsewhere.Why.English;
            return null;
        }
        if (OperatingSystem.IsMacOS())
        {
            return DiskImageUpdater.OfThisBundle(Path.Combine(stateFolder, "updates"), out why, out elsewhere);
        }
        if (OperatingSystem.IsWindows())
        {
            if (!Installation.Installed || !VelopackLocator.IsCurrentSet || VelopackLocator.Current.CurrentlyInstalledVersion is null)
            {
                why = $"{AppContext.BaseDirectory} is not where Passenger's installer put it";
                return null;
            }
            why = string.Empty;
            return new VelopackUpdater(VelopackLocator.Current);
        }
        if (OperatingSystem.IsLinux())
        {
            return LinuxUpdater.OfThisInstall(Path.Combine(stateFolder, "updates"), out why);
        }
        why = "Passenger installs updates itself on macOS, Windows and Linux";
        return null;
    }
}

/// <summary>A release's package for this system, and the SHA256SUMS that gives its SHA-256.</summary>
public sealed record ReleasePackage(ReleaseFile Download, ReleaseFile Sums);

/// <summary>Another process running from the install: an agent's relay, with the folder it works in, when
/// <paramref name="Folder"/> is given.</summary>
public sealed record OtherCopy(int ProcessId, string? Folder)
{
    public bool Relay => Folder is not null;
}

/// <summary>A copy whose updates come from elsewhere: what the person is told in place of a download, and whether the
/// notice still links this system's download (a copy that would update itself once installed) or only the release's
/// page (a package manager's copy, which nothing else may write over).</summary>
public sealed record UpdatedElsewhere(Words Why, bool Download)
{
    /// <summary>What it says of a preview, where that isn't <see cref="Why"/>: a package manager is told of none.</summary>
    public Words? OfPreview { get; init; }

    /// <summary>What it says of <paramref name="release"/>.</summary>
    public Words WhyFor(LatestRelease release) => release.Preview && OfPreview is { } preview ? preview : Why;
}

/// <summary>What downloading an update came to, with a line for the IDE's log.</summary>
public abstract record UpdateOutcome(string Said)
{
    /// <summary>Downloaded and checked, to install as Passenger ends.</summary>
    public sealed record Ready(string Said) : UpdateOutcome(Said);

    /// <summary>Downloaded and checked, but installed only by a command the person runs (<paramref name="Command"/>):
    /// this user cannot write the install, and no one can be asked for an administrator's password here.</summary>
    public sealed record ByHand(string Command, string Said) : UpdateOutcome(Said);

    /// <summary>The release carries nothing this copy installs (no package for this system), so it is only announced.</summary>
    public sealed record Unavailable(string Said) : UpdateOutcome(Said);

    /// <summary>Downloaded, but not what the release says it is: removed, and the person told why.</summary>
    public sealed record Refused(Words Reason, string Said) : UpdateOutcome(Said);

    /// <summary>Not downloaded: no network, an error, a full disk.</summary>
    public sealed record Failed(Words Reason, string Said) : UpdateOutcome(Said);
}
