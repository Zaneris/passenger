using System.Diagnostics;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Passenger.Core;
using Passenger.Terminal;

namespace Passenger.App.Updates;

/// <summary>Linux's update, of a Passenger the archive's install.sh installed (Passenger-linux-x64.tar.gz or -arm64):
/// downloaded into the state folder's <c>updates/</c>, which only the person may write, its SHA-256 checked against the
/// release's SHA256SUMS, unpacked and checked again (its layout and version). One person's install
/// (~/.local/opt/passenger) has it unpacked beside it (<see cref="UpdateFolders"/>); as the process ends the two folders
/// trade places in one step, the release replaced kept beside until the new one starts, and the new install.sh refreshes
/// the menu entry, icons and command as it installs them. An install for everyone (/opt/passenger) keeps the archive, which
/// its own install.sh, as root through sudo or pkexec (<see cref="RootInstalls"/>) or by a command the person is given,
/// checks against that SHA-256 again and unpacks where only root writes before it installs it, keeping the release
/// replaced in the update's folder until the new one starts, as a person's does; a copy a package manager installed is
/// left to it.</summary>
[SupportedOSPlatform("linux")]
public sealed partial class LinuxUpdater : InPlaceUpdater
{
    /// <summary>Where install.sh installs for everyone, with <c>--system</c>.</summary>
    public const string SystemFolder = "/opt/passenger";

    /// <summary>The id of the desktop entry install.sh puts in the applications menu, by which desktops know Passenger's icon.</summary>
    public const string DesktopEntry = "io.github.zaneris.passenger";

    /// <summary>How long install.sh may take, an administrator's password asked for included.</summary>
    private static readonly TimeSpan ScriptLimit = TimeSpan.FromMinutes(10);

    /// <summary>How long a package manager may take to say whether it owns the app, and sudo or polkit whether they would
    /// run install.sh as root.</summary>
    private static readonly TimeSpan AskLimit = TimeSpan.FromSeconds(20);

    private readonly InstallKind kind;
    private readonly bool mayAsk;
    private readonly string running;
    private readonly IReadOnlyDictionary<string, string> environment;
    private Task<UpdatedElsewhere?>? elsewhere;

    /// <summary>How Restart to Update installs the update as root, found as it was made ready (<see cref="RootInstalls"/>),
    /// with the program that does it: none where the person is given a command.</summary>
    private (RootInstall Way, string? Program) asRoot;

    /// <summary>The SHA-256 the release's SHA256SUMS gives the archive made ready for everyone, which install.sh checks
    /// the archive against as it installs it; or null.</summary>
    private string? sum;

    /// <summary>The updater of the installed passenger/ folder <paramref name="install"/>, of the <paramref name="running"/>
    /// version (this build's by default); <paramref name="mayAsk"/> whether one this user cannot write is installed as root
    /// through sudo or pkexec where either can, <paramref name="environment"/> what install.sh is given beside this
    /// process's own variables (a test's HOME), <paramref name="start"/> how Restart to Update starts it (its launcher, apart,
    /// by default).</summary>
    public LinuxUpdater(string install, string staging, InstallKind kind, bool mayAsk = true, string? running = null,
        IReadOnlyDictionary<string, string>? environment = null, Func<string, Task>? start = null)
        : base(start ?? Launch)
    {
        Folder = install;
        Staging = staging;
        this.kind = kind;
        this.mayAsk = mayAsk;
        this.running = running ?? Product.Version;
        this.environment = environment ?? new Dictionary<string, string>();
    }

    /// <summary>Whose install a copy is, by where install.sh put it.</summary>
    public enum InstallKind
    {
        /// <summary>Run where its archive was unpacked, or anywhere else install.sh does not install.</summary>
        Unpacked,

        /// <summary>One person's, in ~/.local/opt/passenger.</summary>
        PerUser,

        /// <summary>Everyone's, in /opt/passenger, with <c>--system</c>.</summary>
        System,
    }

    /// <summary>The installed passenger/ folder this copy runs from.</summary>
    public string Folder { get; }

    /// <summary>The folder downloads are made ready in.</summary>
    public string Staging { get; }

    public override string Installed => Folder;

    protected override string Running => running;

    public override Words? Asks => kind == InstallKind.System && asRoot.Way == RootInstall.Pkexec && !Writable()
        ? UpdatesWords.AsksPassword(Words.Verbatim(Folder)) : null;

    public override Words? HowInstalled => kind == InstallKind.System && asRoot.Way == RootInstall.Sudo && !Writable()
        ? UpdatesWords.InstallsThroughSudo(Words.Verbatim(Folder)) : null;

    /// <summary>The running copy's updater: the archive's passenger/ folder its executable's app/ folder is in.</summary>
    internal static LinuxUpdater? OfThisInstall(string staging, out string why)
    {
        string? executable = Environment.ProcessPath;
        string? app = Path.GetDirectoryName(executable);
        if (executable is null || app is null || Path.GetFileName(app) != "app" || Path.GetDirectoryName(app) is not { } install)
        {
            why = $"{executable} is not in the app folder of an unpacked Passenger-linux archive, as a build from source is not";
            return null;
        }
        string? home = Environment.GetEnvironmentVariable("HOME");
        InstallKind kind = PathNames.Same(install, SystemFolder) ? InstallKind.System
            : home is { Length: > 0 } && PathNames.Same(install, PathNames.Canonical(Path.Combine(home, ".local", "opt", "passenger"))) ? InstallKind.PerUser
            : InstallKind.Unpacked;
        why = string.Empty;
        return new LinuxUpdater(install, staging, kind);
    }

    public override Task<UpdatedElsewhere?> ElsewhereAsync(CancellationToken cancel)
    {
        // Found once, unless a window closing cut the finding short.
        if (elsewhere is null || elsewhere.IsCanceled || elsewhere.IsFaulted)
        {
            elsewhere = FindElsewhereAsync(cancel);
        }
        return elsewhere;
    }

    private async Task<UpdatedElsewhere?> FindElsewhereAsync(CancellationToken cancel)
    {
        string executable = Path.Combine(Folder, "app", "Passenger");
        if (await MarkOfAsync(executable, cancel).ConfigureAwait(false) is { } mark)
        {
            return Packaged(mark);
        }
        if (await PackageOfAsync(executable, cancel).ConfigureAwait(false) is { } package)
        {
            return new UpdatedElsewhere(UpdatesWords.SystemPackage(Words.Verbatim(package.Manager), Words.Verbatim(package.Name)), Download: false) { OfPreview = UpdatesWords.PreviewNotPackaged };
        }
        if (kind == InstallKind.Unpacked || !File.Exists(Path.Combine(Folder, "install.sh")))
        {
            return new UpdatedElsewhere(UpdatesWords.UnpackedByHand(Words.Verbatim(Folder)), Download: true);
        }
        return null;
    }

    /// <summary>The package manager the file a package writes beside the app names (<see cref="ThisCopy.PackageManagerName"/>),
    /// or null where there is none; a file that reads as none is still a package manager's, unnamed.</summary>
    private static async Task<PackageManagerMark?> MarkOfAsync(string executable, CancellationToken cancel)
    {
        string marker = Path.Combine(Path.GetDirectoryName(executable)!, ThisCopy.PackageManagerName);
        return File.Exists(marker)
            ? ThisCopy.MarkOf(await File.ReadAllBytesAsync(marker, cancel).ConfigureAwait(false)) ?? new PackageManagerMark(null, null)
            : null;
    }

    /// <summary>The package a package manager installed the app from, as the person would name it, or null: the answer of
    /// each package database on the PATH for the app's path.</summary>
    private static async Task<(string Manager, string Name)?> PackageOfAsync(string executable, CancellationToken cancel)
    {
        (string Tool, string Manager, string[] Arguments)[] databases =
        [
            ("dpkg-query", "dpkg", ["-S", executable]),
            ("rpm", "rpm", ["-qf", "--queryformat", "%{NAME}", executable]),
            ("pacman", "pacman", ["-Qqo", executable]),
        ];
        foreach ((string tool, string manager, string[] arguments) in databases)
        {
            if (Programs.OnPath(tool) is not { } found)
            {
                continue;
            }
            ChildResult owner = await ToolAsync(ChildProcesses.Command(found, arguments), AskLimit, cancel).ConfigureAwait(false);
            // dpkg-query says "package: path", rpm and pacman the package alone.
            if (owner.Succeeded && owner.FirstLine is { Length: > 0 } line)
            {
                string name = tool == "dpkg-query" ? line.Split(':')[0].Trim() : line;
                return (manager, name);
            }
        }
        return null;
    }

    protected override async Task<UpdateOutcome> PrepareAsync(LatestRelease release, Action<int> progress, CancellationToken cancel)
    {
        asRoot = default;
        sum = null;
        if (PackageOf(release) is not { } package)
        {
            return Announced(release, "archive for this processor");
        }
        // Not held: removing old copies is the disk's work, which nothing drawn waits for.
        await BackgroundWork.Unheld(() => Clean(keep: release.Version), cancel).ConfigureAwait(false);
        // Only the person writes where a release is made ready, so no one else changes it before it is installed.
        Containers.OwnFiles.Folder(Staging);
        string folder = Path.Combine(Staging, release.Version);
        Containers.OwnFiles.Folder(folder);
        return kind == InstallKind.System
            ? await ForEveryoneAsync(release, package, folder, progress, cancel).ConfigureAwait(false)
            : await ForOneAsync(release, package, folder, progress, cancel).ConfigureAwait(false);
    }

    /// <summary>One person's release, unpacked beside the install from the archive downloaded into
    /// <paramref name="folder"/>, which goes once it is unpacked.</summary>
    private async Task<UpdateOutcome> ForOneAsync(LatestRelease release, ReleasePackage package, string folder, Action<int> progress, CancellationToken cancel)
    {
        string unpacked = UpdateFolders.Beside(Folder, release.Version);
        string passenger = Path.Combine(unpacked, "passenger");
        if (Directory.Exists(passenger))
        {
            // Made ready by an earlier start: checked again rather than downloaded again.
            try
            {
                Check(passenger, release.Version);
                return new UpdateOutcome.Ready($"Passenger {release.Version} was unpacked before, to {passenger}, and checked again");
            }
            catch (UpdateRefusedException)
            {
                Remove(unpacked);
            }
        }
        if (await PatchedAsync(release, package.Download, folder, progress, (files, patch) => Make(files, patch, unpacked, cancel), cancel).ConfigureAwait(false))
        {
            return new UpdateOutcome.Ready($"Passenger {release.Version} made ready at {passenger} from its patch: every file is the release's");
        }
        (string saved, string expected) = await DownloadCheckedAsync(package, folder, progress, cancel).ConfigureAwait(false);
        await UnpackAsync(saved, unpacked, cancel).ConfigureAwait(false);
        File.Delete(saved);
        Check(passenger, release.Version);
        return new UpdateOutcome.Ready(
            $"Passenger {release.Version} downloaded to {saved} and unpacked to {passenger}: {package.Download.Name}'s SHA-256 is {ReleaseSums.Name}' {expected}");
    }

    /// <summary>One person's release made of the install and a patch in the folder an archive is unpacked in, put in place once it is
    /// checked as an unpacked one is.</summary>
    private Task Make(ReleasedFiles files, string patch, string unpacked, CancellationToken cancel)
    {
        string partial = Path.Combine(unpacked, "partial");
        Remove(partial);
        try
        {
            string making = Path.Combine(partial, "passenger");
            PatchedRelease.InFolder(patch, files, running, Folder, making, cancel);
            Check(making, files.Version);
            Directory.Move(making, Path.Combine(unpacked, "passenger"));
        }
        finally
        {
            Remove(partial);
        }
        return Task.CompletedTask;
    }

    /// <summary>The release for everyone: its archive kept in <paramref name="folder"/>, for install.sh to check and
    /// unpack again as it installs it, once its unpacked passenger folder here was checked and removed.</summary>
    private async Task<UpdateOutcome> ForEveryoneAsync(LatestRelease release, ReleasePackage package, string folder, Action<int> progress, CancellationToken cancel)
    {
        string archive = Path.Combine(folder, package.Download.Name);
        if (File.Exists(archive))
        {
            // Downloaded by an earlier start: its SHA-256 checked again rather than downloaded again.
            string given = await SumAsync(package, cancel).ConfigureAwait(false);
            if (await Releases.Sha256Async(archive, cancel).ConfigureAwait(false) == given)
            {
                return await MadeAsync(archive, given,
                    $"Passenger {release.Version} was downloaded before, to {archive}, and its SHA-256 checked again", cancel).ConfigureAwait(false);
            }
            File.Delete(archive);
        }
        (string saved, string expected) = await DownloadCheckedAsync(package, folder, progress, cancel).ConfigureAwait(false);
        string passenger = Path.Combine(folder, "passenger");
        await UnpackAsync(saved, folder, cancel).ConfigureAwait(false);
        Check(passenger, release.Version);
        Remove(passenger);
        return await MadeAsync(saved, expected,
            $"Passenger {release.Version} downloaded to {saved} and checked: its SHA-256 is {ReleaseSums.Name}' {expected}", cancel).ConfigureAwait(false);
    }

    /// <summary>The archive for everyone checked: ready to install as Passenger ends, by install.sh as root, through sudo or
    /// pkexec (<see cref="AsRootAsync"/>) unless this user can write the install, or else by a command the person runs.</summary>
    private async Task<UpdateOutcome> MadeAsync(string archive, string expected, string said, CancellationToken cancel)
    {
        sum = expected;
        if (Writable())
        {
            return new UpdateOutcome.Ready(said);
        }
        if (mayAsk && await BackgroundWork.Unheld(() => AsRootAsync(cancel), cancel).ConfigureAwait(false) is { Program: { } program } found)
        {
            asRoot = found;
            return new UpdateOutcome.Ready($"{said}; Restart to Update installs it in {Folder} as root through {program}"
                + (found.Way == RootInstall.Sudo ? ", which runs it without a password here" : string.Empty));
        }
        string command = Command(archive, expected);
        return new UpdateOutcome.ByHand(command, $"{said}; this user cannot write {Folder}, sudo asks for a password and polkit cannot ask for one here, "
            + $"so it is installed by hand: {command}");
    }

    /// <summary>The command that installs a release's archive kept here for everyone, as a person types it: install.sh
    /// checks the archive against <paramref name="sha256"/> before it installs anything, and keeps the release it replaces
    /// for the new one's start to remove.</summary>
    [VerbatimWords("a command line, as a shell takes it")]
    public string Command(string archive, string sha256) =>
        $"sudo {ShellWords.Quoted(Path.Combine(Folder, "install.sh"), ShellKind.Posix)} --system --archive {ShellWords.Quoted(archive, ShellKind.Posix)} --sha256 {sha256} --keep-replaced";

    /// <summary>How install.sh is run as root here, with the program that runs it (<see cref="RootInstalls.Of"/>): sudo asked
    /// whether it runs a command without a password, and polkit, where pkexec could show its question, whether it would let
    /// this process run one as root.</summary>
    private static async Task<(RootInstall Way, string? Program)> AsRootAsync(CancellationToken cancel)
    {
        string? sudo = Programs.OnPath("sudo");
        bool asksNothing = sudo is not null && (await ToolAsync(ChildProcesses.Command(sudo, ["-n", "true"]), AskLimit, cancel).ConfigureAwait(false)).Succeeded;
        string? pkexec = Programs.OnPath("pkexec");
        bool desktop = Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 } || Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };
        int? polkit = !asksNothing && pkexec is not null && desktop && Programs.OnPath("pkcheck") is { } pkcheck
            ? (await ToolAsync(ChildProcesses.Command(pkcheck, ["--action-id", "org.freedesktop.policykit.exec", "--process",
                Environment.ProcessId.ToString(CultureInfo.InvariantCulture)]), AskLimit, cancel).ConfigureAwait(false)).ExitCode
            : null;
        RootInstall way = RootInstalls.Of(asksNothing, pkexec is not null, desktop, polkit);
        return (way, way switch
        {
            RootInstall.Sudo => sudo,
            RootInstall.Pkexec => pkexec,
            _ => null,
        });
    }

    /// <summary>Unpacks the archive into a folder of its own, its passenger/ folder put in place only once all of it came
    /// out, so a folder an interrupted unpacking left is never taken for a release.</summary>
    private static async Task UnpackAsync(string archive, string unpacked, CancellationToken cancel)
    {
        // The folder may hold the archive itself, which stays.
        Remove(Path.Combine(unpacked, "passenger"));
        Remove(Path.Combine(unpacked, "partial"));
        string partial = Directory.CreateDirectory(Path.Combine(unpacked, "partial")).FullName;
        try
        {
            await using FileStream file = File.OpenRead(archive);
            await using GZipStream gzip = new(file, CompressionMode.Decompress);
            await TarFile.ExtractToDirectoryAsync(gzip, partial, overwriteFiles: false, cancel).ConfigureAwait(false);
        }
        catch (InvalidDataException error)
        {
            throw new UpdateRefusedException(UpdatesWords.NotTarArchive(Words.Verbatim(Path.GetFileName(archive))), error.Message);
        }
        string[] top = [.. Directory.EnumerateFileSystemEntries(partial).Select(Path.GetFileName).OfType<string>()];
        if (!top.SequenceEqual(["passenger"]))
        {
            throw new UpdateRefusedException(top.Length == 0 ? UpdatesWords.ArchiveHoldsNothing(Words.Verbatim(Path.GetFileName(archive)))
                : UpdatesWords.ArchiveHolds(Words.Verbatim(Path.GetFileName(archive)), Words.Verbatim(string.Join(", ", top))));
        }
        Directory.Move(Path.Combine(partial, "passenger"), Path.Combine(unpacked, "passenger"));
        Directory.Delete(partial);
    }

    /// <summary>The release unpacked is the release's: install.sh's layout, its launcher, script and app executable, and
    /// the version its app's deps.json gives Passenger.</summary>
    private static void Check(string passenger, string version)
    {
        foreach (string part in (string[])["passenger", "install.sh", "app/Passenger"])
        {
            string path = Path.Combine(passenger, part);
            if (!File.Exists(path) || !File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserExecute))
            {
                throw new UpdateRefusedException(UpdatesWords.NoExecutable(Words.Verbatim(part)));
            }
        }
        if (!File.Exists(Path.Combine(passenger, DesktopEntry + ".desktop")))
        {
            throw new UpdateRefusedException(UpdatesWords.NoDesktopEntry);
        }
        string deps = Path.Combine(passenger, "app", "Passenger.deps.json");
        string? named = File.Exists(deps) ? UpdateFolders.AppVersion(File.ReadAllText(deps)) : null;
        if (named != version)
        {
            throw new UpdateRefusedException(named is null ? UpdatesWords.ArchiveIsNoVersion(Words.Verbatim(version)) : UpdatesWords.ArchiveIs(Words.Verbatim(named), Words.Verbatim(version)));
        }
    }

    /// <summary>The release's passenger/ folder unpacked beside one person's install, or the archive for everyone in the
    /// state's folder for it.</summary>
    protected override string Staged(string version) => kind == InstallKind.System
        ? Path.Combine(Staging, version, Releases.ThisSystemsAsset() ?? string.Empty)
        : Path.Combine(UpdateFolders.Beside(Folder, version), "passenger");

    protected override Words? Replace(string staged, string version) => kind == InstallKind.System ? InstallForEveryone(staged) : Swap(staged, version);

    /// <summary>The download's folder, of one person's install; an install for everyone left the release it replaced
    /// there, for the new one's start to remove (<see cref="TidyAsync"/>).</summary>
    protected override void Tidy(string version)
    {
        if (kind != InstallKind.System)
        {
            Remove(Path.Combine(Staging, version));
        }
    }

    /// <summary>The release unpacked beside the install and the install trade places in one step, where the file system
    /// can exchange two folders (renameat2's RENAME_EXCHANGE), else in two renames (<see cref="InPlaceUpdater.InTwoRenames"/>);
    /// the release replaced is left beside, where the unpacked one was. Gives why not.</summary>
    private Words? Swap(string passenger, string version)
    {
        int failed;
        try
        {
            failed = RenameAt(WorkingFolder, passenger, WorkingFolder, Folder, RenameExchange) == 0 ? 0 : Marshal.GetLastPInvokeError();
        }
        catch (EntryPointNotFoundException)
        {
            failed = NotImplemented;
        }
        if (failed == 0)
        {
            return null;
        }
        if (failed is not (InvalidArgument or NotImplemented))
        {
            return Words.Verbatim(Marshal.GetPInvokeErrorMessage(failed));
        }
        return InTwoRenames(passenger, Path.Combine(Path.GetDirectoryName(passenger)!, "replaced"), version).Why;
    }

    /// <summary>The install for everyone put in place by its own install.sh, from the archive kept here, which it checks
    /// against the release's SHA-256 and unpacks where only root writes: as root through sudo or pkexec, or itself where this
    /// user can write the install (root), the release it replaces kept beside the archive, given to this user, for the new
    /// one's start to remove. Gives why not.</summary>
    private Words? InstallForEveryone(string archive)
    {
        if (sum is not { } expected)
        {
            return UpdatesWords.NoSumRead(Words.Verbatim(archive), Words.Verbatim(ReleaseSums.Name));
        }
        string script = Path.Combine(Folder, "install.sh");
        string[] arguments = ["--system", "--archive", archive, "--sha256", expected, "--keep-replaced"];
        RootInstall way = Writable() ? RootInstall.ByHand : asRoot.Way;
        ProcessStartInfo command = way == RootInstall.ByHand || asRoot.Program is not { } program
            ? ChildProcesses.Command("/bin/sh", [script, .. arguments])
            : ChildProcesses.Command(program, way == RootInstall.Sudo ? ["-n", script, .. arguments] : [script, .. arguments]);
        ChildResult ran = Run(command);
        IdeErrors.Write($"Updates: {ChildProcesses.Display(command)} said: {ran.Said}");
        return ran.Succeeded ? null
            : ran.ExitCode == 126 && way == RootInstall.Pkexec ? UpdatesWords.NoPasswordGiven(Words.Verbatim(Command(archive, expected)))
            : ran.ExitCode == 127 && way == RootInstall.Pkexec ? UpdatesWords.PkexecFailed(Words.Verbatim(ran.Said), Words.Verbatim(Command(archive, expected)))
            : UpdatesWords.InstallScriptFailed(Words.Verbatim(ran.Said), Words.Verbatim(Command(archive, expected)));
    }

    /// <summary>One person's menu entry, its icons and file types and the command's link, refreshed by the installed
    /// install.sh, the new release's, as it installs them; a failure is logged, the release being in place all the same.
    /// An install for everyone's were refreshed by the install.sh that put the release in place.</summary>
    protected override void Placed()
    {
        if (kind == InstallKind.System)
        {
            return;
        }
        ProcessStartInfo command = ChildProcesses.Command("/bin/sh", [Path.Combine(Folder, "install.sh")]);
        command.Environment.Remove("SUDO_USER");
        ChildResult ran = Run(command);
        IdeErrors.Write(ran.Succeeded
            ? $"Updates: install.sh refreshed the menu entry, icons and command: {ran.Said}"
            : $"Updates: install.sh did not refresh the menu entry, icons and command: {ran.Said}");
    }

    public override Task DiscardAsync()
    {
        Ready = null;
        asRoot = default;
        sum = null;
        // Every one: no version is named so.
        Clean(keep: string.Empty);
        return Task.CompletedTask;
    }

    public override Task TidyAsync()
    {
        Clean(keep: null);
        return Task.CompletedTask;
    }

    /// <summary>Every download and unpacked release but <paramref name="keep"/>'s; with none kept, only those not newer than
    /// the running version (<see cref="UpdateFolders.Stale"/>), so a release unpacked and not yet in place stays.</summary>
    private void Clean(string? keep)
    {
        List<string> stale = [];
        if (Directory.Exists(Staging))
        {
            stale.AddRange(Directory.EnumerateDirectories(Staging).Where(folder => UpdateFolders.Stale(Path.GetFileName(folder), running, keep)));
        }
        if (Path.GetDirectoryName(Folder) is { } parent && Directory.Exists(parent))
        {
            stale.AddRange(Directory.EnumerateDirectories(parent, UpdateFolders.Prefix + "*")
                .Where(folder => UpdateFolders.VersionOf(folder) is { } version && UpdateFolders.Stale(version, running, keep)));
        }
        foreach (string folder in stale)
        {
            Remove(folder);
        }
    }

    protected override IReadOnlyList<int> RunningHere() => RunningAs(Path.Combine(Folder, "app", "Passenger"));

    /// <summary>Whether this user can write the install and the folder it is in, as replacing it needs.</summary>
    private bool Writable() =>
        Path.GetDirectoryName(Folder) is { } parent && Libc.Access(parent, Libc.MayWrite) == 0 && Libc.Access(Folder, Libc.MayWrite) == 0;

    /// <summary>The install's launcher, started apart from this process, which it outlives, with this process's
    /// environment (its state folder, release feed and Discord as they were given).</summary>
    private static Task Launch(string install)
    {
        ChildProcesses.StartApart(ChildProcesses.Command(Path.Combine(install, "passenger"), [], Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        return Task.CompletedTask;
    }

    /// <summary>A script run where nothing awaits it, as the process ends, with the variables given for it.</summary>
    private ChildResult Run(ProcessStartInfo command)
    {
        ChildProcesses.WithVariables(command, environment);
        return Synchronously.Run(() => ToolAsync(command, ScriptLimit, CancellationToken.None));
    }

    /// <summary>AT_FDCWD: a path relative to the working folder, or absolute.</summary>
    private const int WorkingFolder = -100;

    private const uint RenameExchange = 0x2;

    /// <summary>EINVAL: the file system cannot exchange two folders.</summary>
    private const int InvalidArgument = 22;

    /// <summary>ENOSYS: the kernel has no renameat2.</summary>
    private const int NotImplemented = 38;

    [LibraryImport("libc", EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameAt(int fromFolder, string from, int toFolder, string to, uint flags);
}
