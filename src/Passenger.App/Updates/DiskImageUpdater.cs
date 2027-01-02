using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.App.Updates;

/// <summary>macOS's update, from the disk image a person downloads (Passenger-macos-arm64.dmg or -x64), opened on the
/// startup disk (<see cref="ImageFolder"/>): its SHA-256 checked against the release's SHA256SUMS, its Passenger.app
/// copied out into the state folder's <c>updates/</c> and checked again (bundle, version, signature, and the running
/// app's team once there is one). As the process ends the two apps trade places in one step where the volume allows
/// (renamex_np's swap), and Restart to Update starts the new one through LaunchServices: nothing of the update runs
/// after Passenger has gone.</summary>
[SupportedOSPlatform("macos")]
public sealed partial class DiskImageUpdater : InPlaceUpdater
{
    /// <summary>The app at the image's top, as tools/package-mac.sh makes it.</summary>
    private const string AppName = "Passenger.app";

    /// <summary>The app made ready, named so LaunchServices never takes it for an app to open until it is in place.</summary>
    private const string ReadyApp = "Passenger.update";

    /// <summary>The app while a patch makes it, which no start takes for one made ready.</summary>
    private const string MakingApp = "Passenger.making";

    private const string Sums = ReleaseSums.Name;

    private static readonly TimeSpan ToolLimit = TimeSpan.FromMinutes(10);

    /// <param name="bundle">The installed Passenger.app.</param>
    /// <param name="staging">Where downloads are made ready: the state folder's <c>updates/</c>.</param>
    /// <param name="start">How the installed app is started again by Restart to Update: LaunchServices' open by
    /// default.</param>
    public DiskImageUpdater(string bundle, string staging, Func<string, Task>? start = null)
        : base(start ?? Open)
    {
        Bundle = bundle;
        Staging = staging;
        ImageFolder = PathNames.Canonical(UserTemporary.Of(staging, "updates"));
    }

    /// <summary>The installed Passenger.app this copy runs from.</summary>
    public string Bundle { get; }

    /// <summary>The folder downloads are made ready in.</summary>
    public string Staging { get; }

    /// <summary>The folder each release's disk image is downloaded to and opened in, by version: the state's own in the
    /// user's temporary folder on the startup disk (<see cref="UserTemporary.Of"/>) unless a test names one, never under
    /// <see cref="Staging"/>, which a home folder on an external drive takes with it, where macOS's disk image tools may
    /// refuse what the startup disk lets them do ("hdiutil: attach failed - Permission denied").</summary>
    public string ImageFolder { get; init; }

    public override string Installed => Bundle;

    /// <summary>The waits before each try again to open an image that would not open: a minute in all.</summary>
    public IReadOnlyList<TimeSpan> OpenAgainAfter { get; init; } =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)];

    /// <summary>Runs as each try to open the image begins, given the image and the try's number from 1: nothing but in a
    /// test, which holds the image there as another program may.</summary>
    public Func<string, int, Task>? Opening { get; init; }

    /// <summary>The waits before each try again to let the image go while something holds its disk: two minutes in all,
    /// forced from the fourth try.</summary>
    public IReadOnlyList<TimeSpan> LetGoAgainAfter { get; init; } =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    /// <summary>Runs as each try to let the image go begins, given its attachments and the try's number from 1: nothing but
    /// in a test, which holds a disk there as another program may.</summary>
    public Func<IReadOnlyList<AttachedImages.Attachment>, int, Task>? LettingGo { get; init; }

    /// <summary>What opens the image and lets it go: this Mac's own (<see cref="ThisMacs"/>) but in a test.</summary>
    public DiskImageTool Images { get; init; } = ThisMacs;

    /// <summary>diskutil image where macOS has it (from 26; a later macOS calls hdiutil's attach and detach deprecated), hdiutil before.</summary>
    public static DiskImageTool ThisMacs => OperatingSystem.IsMacOSVersionAtLeast(26) ? DiskImageTool.Diskutil : DiskImageTool.Hdiutil;

    /// <summary>The running copy's updater: the app bundle its executable is in, when this user can replace it.</summary>
    internal static DiskImageUpdater? OfThisBundle(string staging, out string why, out UpdatedElsewhere? elsewhere)
    {
        string? executable = Environment.ProcessPath;
        if (MacBundles.Of(executable) is not { } bundle)
        {
            why = $"{executable} is not in an app bundle, as a build from source is not";
            elsewhere = null;
            return null;
        }
        return OfBundle(bundle, staging, out why, out elsewhere);
    }

    /// <summary>The updater of an app bundle this user can replace; or null, with why for the log and what a newer release's
    /// notice says, linking its download, of a copy that would update itself once moved: one macOS runs from a hidden copy
    /// of its own (translocated, as it was opened where it was downloaded), or one in a folder this user cannot write (a
    /// disk image's, another user's).</summary>
    public static DiskImageUpdater? OfBundle(string bundle, string staging, out string why, out UpdatedElsewhere? elsewhere)
    {
        if (bundle.Contains("/AppTranslocation/", StringComparison.Ordinal))
        {
            why = $"macOS runs it from a copy of its own ({bundle}): moved to Applications, it updates itself";
            elsewhere = new UpdatedElsewhere(UpdatesWords.Translocated, Download: true);
            return null;
        }
        string parent = Path.GetDirectoryName(bundle)!;
        if (Libc.Access(parent, Libc.MayWrite) != 0 || Libc.Access(bundle, Libc.MayWrite) != 0)
        {
            why = $"this user cannot replace {bundle}: its folder is read-only (a disk image) or another user's";
            elsewhere = new UpdatedElsewhere(UpdatesWords.FolderUnwritable(Words.Verbatim(PathNames.Shown(parent, null))), Download: true);
            return null;
        }
        why = string.Empty;
        elsewhere = null;
        return new DiskImageUpdater(bundle, staging);
    }

    protected override async Task<UpdateOutcome> PrepareAsync(LatestRelease release, Action<int> progress, CancellationToken cancel)
    {
        if (PackageOf(release) is not { } package)
        {
            return Announced(release, "disk image for this processor");
        }
        string folder = Path.Combine(Staging, release.Version);
        string app = Path.Combine(folder, ReadyApp);
        // Not held: removing old copies is the disk's work, which nothing drawn waits for.
        await BackgroundWork.Unheld(() => CleanAsync(keep: release.Version), cancel).ConfigureAwait(false);
        string identifier = await PlistAsync(Bundle, MacBundles.IdentifierKey, cancel).ConfigureAwait(false)
            ?? throw new UpdateFailedException(UpdatesWords.NoBundleIdentifier(Words.Verbatim(Bundle)));
        string? team = await TeamAsync(Bundle, cancel).ConfigureAwait(false);
        if (Directory.Exists(app))
        {
            // Made ready by an earlier start: checked again rather than downloaded again.
            try
            {
                await CheckAsync(app, identifier, release.Version, team, cancel).ConfigureAwait(false);
                return new UpdateOutcome.Ready($"Passenger {release.Version} was downloaded before, to {app}, and its app checked again{Signed(team)}");
            }
            catch (UpdateRefusedException)
            {
                // Not held: removing old copies is the disk's work, which nothing drawn waits for.
                await BackgroundWork.Unheld(() => CleanAsync(keep: null), cancel).ConfigureAwait(false);
            }
        }
        Directory.CreateDirectory(folder);
        if (await PatchedAsync(release, package.Download, folder, progress, (files, patch) => MakeAsync(files, patch, folder, app, identifier, team, cancel), cancel).ConfigureAwait(false))
        {
            return new UpdateOutcome.Ready($"Passenger {release.Version} made ready at {app} from its patch: every file is the release's, and the app's signature holds{Signed(team)}");
        }
        string opened = Path.Combine(Directory.CreateDirectory(ImageFolder, OwnerOnly).FullName, release.Version);
        Directory.CreateDirectory(opened);
        (string saved, string expected) = await DownloadCheckedAsync(package, opened, progress, cancel).ConfigureAwait(false);
        await CopyOutAsync(saved, opened, app, cancel).ConfigureAwait(false);
        File.Delete(saved);
        RemoveEmpty(opened);
        RemoveEmpty(ImageFolder);
        await CheckAsync(app, identifier, release.Version, team, cancel).ConfigureAwait(false);
        return new UpdateOutcome.Ready($"Passenger {release.Version} downloaded to {app}: {package.Download.Name}'s SHA-256 is {Sums}' {expected}, and the app's signature holds{Signed(team)}");
    }

    /// <summary>The app made of the installed one and a patch, checked as one downloaded whole is, then made ready in one step.</summary>
    private async Task MakeAsync(ReleasedFiles files, string patch, string folder, string app, string identifier, string? team, CancellationToken cancel)
    {
        string making = Path.Combine(folder, MakingApp);
        try
        {
            PatchedRelease.InFolder(patch, files, Running, Bundle, making, cancel);
            await CheckAsync(making, identifier, files.Version, team, cancel).ConfigureAwait(false);
            Directory.Move(making, app);
        }
        finally
        {
            Remove(making);
        }
    }

    protected override string Staged(string version) => Path.Combine(Staging, version, ReadyApp);

    /// <summary>The new app takes the installed one's place: the two trade places in one step where the volume can swap
    /// folders (APFS), the app copied beside the installed one first (<see cref="Beside"/>) when the state folder is on
    /// another volume, and on a volume that cannot swap (HFS+) in two renames (<see cref="InPlaceUpdater.InTwoRenames"/>).
    /// The old app is left where the new one was, for <see cref="Tidy"/>.</summary>
    protected override Words? Replace(string staged, string version)
    {
        int failed = Swap(staged, Bundle);
        if (failed == 0)
        {
            return null;
        }
        if (failed is not (CrossDevice or NotSupported))
        {
            return Words.Verbatim(Marshal.GetPInvokeErrorMessage(failed));
        }
        string beside = Beside(version);
        Remove(beside);
        ChildResult copied = Run("ditto", [staged, beside]);
        if (!copied.Succeeded)
        {
            Remove(beside);
            return UpdatesWords.NotCopiedInto(Words.Verbatim(Path.GetDirectoryName(Bundle) ?? Bundle), Words.Verbatim(copied.Said));
        }
        failed = Swap(beside, Bundle);
        if (failed == 0)
        {
            return null;
        }
        if (failed != NotSupported)
        {
            Remove(beside);
            return Words.Verbatim(Marshal.GetPInvokeErrorMessage(failed));
        }
        (Words? why, bool leftAside) = InTwoRenames(beside, beside + Old, version);
        // The new app's copy goes unless the installed app could not be put back, when it is one of the two left.
        if (why is not null && !leftAside)
        {
            Remove(beside);
        }
        return why;
    }

    /// <summary>LaunchServices notices a bundle that changed by its date.</summary>
    protected override void Placed() => Directory.SetLastWriteTimeUtc(Bundle, DateTime.UtcNow);

    /// <summary>The old app, wherever <see cref="Replace"/> left it, and every download made ready.</summary>
    protected override void Tidy(string version)
    {
        Remove(Beside(version));
        Remove(Beside(version) + Old);
        // As the process ends, after its last window: nothing is left to await it.
        Synchronously.Run(() => CleanAsync(keep: null));
    }

    /// <summary>Where the new app is copied beside the installed one, on its volume, hidden.</summary>
    private string Beside(string version) => Path.Combine(Path.GetDirectoryName(Bundle)!, $".{Path.GetFileName(Bundle)}.{version}");

    /// <summary>The installed app's name while the new one takes its place in two renames.</summary>
    private const string Old = ".old";

    /// <summary>The image folder's mode: the user's alone.</summary>
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public override async Task DiscardAsync()
    {
        Ready = null;
        await CleanAsync(keep: null).ConfigureAwait(false);
    }

    protected override IReadOnlyList<int> RunningHere() => RunningAs(Path.Combine(MacBundles.Programs(Bundle), "Passenger"));

    /// <summary>The app at the image's top, copied out of it mounted read-only, and the image let go of, a failure included.</summary>
    private async Task CopyOutAsync(string image, string folder, string app, CancellationToken cancel)
    {
        string mount = Path.Combine(folder, "mount");
        Directory.CreateDirectory(mount);
        await AttachAsync(image, mount, cancel).ConfigureAwait(false);
        try
        {
            string inside = Path.Combine(mount, AppName);
            if (!Directory.Exists(inside))
            {
                throw new UpdateRefusedException(UpdatesWords.ImageHoldsNoApp(Words.Verbatim(Path.GetFileName(image)), Words.Verbatim(AppName)));
            }
            ChildResult copied = await RunAsync("ditto", [inside, app], cancel).ConfigureAwait(false);
            if (!copied.Succeeded)
            {
                throw new UpdateFailedException(UpdatesWords.NotCopiedOutOf(Words.Verbatim(AppName), Words.Verbatim(Path.GetFileName(image)), Words.Verbatim(copied.Said)));
            }
        }
        finally
        {
            await LetGoAsync(folder, LetGoAgainAfter, forcedFrom: 4).ConfigureAwait(false);
        }
    }

    /// <summary>The image mounted read-only at <paramref name="mount"/>, tried again while it will not open: its SHA-256 is
    /// the release's, so what refuses it is this Mac (a program holding the file just written, which hdiutil calls
    /// "Resource temporarily unavailable"), and that lets go. Refused once the tries are spent (<see cref="Refusal"/>).</summary>
    private async Task AttachAsync(string image, string mount, CancellationToken cancel)
    {
        string name = Path.GetFileName(image);
        for (int attempt = 1; ; attempt++)
        {
            if (Opening is { } opening)
            {
                await opening(image, attempt).ConfigureAwait(false);
            }
            ChildResult attached = await RunAsync(ImageTool(["image", "attach", "--readOnly", "--mountOptions", "nobrowse", "--mountPoint", mount, image],
                ["attach", image, "-readonly", "-nobrowse", "-noautoopen", "-mountpoint", mount]), cancel).ConfigureAwait(false);
            if (attached.Succeeded)
            {
                if (attempt > 1)
                {
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: {name} opened as a disk image at try {attempt}"));
                }
                return;
            }
            string said = FailureOf(attached);
            if (attempt > OpenAgainAfter.Count)
            {
                throw new UpdateRefusedException(Refusal(image, said), $"{attached.Said}; {await HeldAsync(image, cancel).ConfigureAwait(false)}");
            }
            TimeSpan pause = Waits.Of(OpenAgainAfter[attempt - 1]);
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: {name} did not open as a disk image at try {attempt} ({said}); trying again in {Durations.Said(pause)}"));
            await Task.Delay(pause, cancel).ConfigureAwait(false);
        }
    }

    /// <summary>Why the image did not open, as the update says it: where macOS refused access to it, the folder it was
    /// refused in and that the release's page has it to install by hand, the tool's words beside; else the tool's
    /// words.</summary>
    private static Words Refusal(string image, string said) => AttachedImages.RefusesAccess(said)
        ? UpdatesWords.ImageRefusedAccess(Words.Verbatim(Path.GetFileName(image)), Words.Verbatim(Path.GetDirectoryName(image) ?? image), Words.Verbatim(said))
        : UpdatesWords.ImageNotOpened(Words.Verbatim(Path.GetFileName(image)), Words.Verbatim(said));

    /// <summary>What has the image open, and where it is attached already, for a refusal to say.</summary>
    private static async Task<string> HeldAsync(string image, CancellationToken cancel)
    {
        string held = AttachedImages.Held(await AttachedImages.HoldersAsync([image], cancel).ConfigureAwait(false));
        (IReadOnlyList<AttachedImages.Attachment>? listed, string why) = await AttachedImages.ListAsync(cancel).ConfigureAwait(false);
        if (listed is null)
        {
            return $"{held}; {why}";
        }
        string canonical = PathNames.Canonical(image);
        string[] attached = [.. listed.Where(a => PathNames.Same(PathNames.Canonical(a.Image), canonical))
            .Select(a => a.Mounts.Count == 0 ? $"{a.Disk}, mounted nowhere" : $"{a.Disk} at {string.Join(", ", a.Mounts)}")];
        return attached.Length == 0 ? held : $"{held}; attached already as {string.Join("; ", attached)}";
    }

    /// <summary>What the tool said of an attach that failed, its last line but a warning, named as hdiutil names itself
    /// ("hdiutil: attach failed - Resource busy", "diskutil: The disk image is corrupted"); else how it ended.</summary>
    [VerbatimWords("another program's own words, under its name")]
    private string FailureOf(ChildResult attached) =>
        attached.Error.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .LastOrDefault(line => !line.StartsWith("hdiutil: WARNING", StringComparison.Ordinal)) is not { } said ? attached.Ended
            : Images == DiskImageTool.Diskutil ? $"diskutil: {(said.StartsWith(DiskutilError, StringComparison.Ordinal) ? said[DiskutilError.Length..] : said)}"
            : said;

    /// <summary>The app made ready is the release's: the installed app's bundle, the release's version, its signature
    /// whole, and the installed app's team's when that has one.</summary>
    private static async Task CheckAsync(string app, string identifier, string version, string? team, CancellationToken cancel)
    {
        string? id = await PlistAsync(app, MacBundles.IdentifierKey, cancel).ConfigureAwait(false);
        string? named = await PlistAsync(app, "CFBundleShortVersionString", cancel).ConfigureAwait(false);
        if (id != identifier || named != version)
        {
            throw new UpdateRefusedException((id, named) switch
            {
                ({ } bundle, { } number) => UpdatesWords.ImageAppIs(Words.Verbatim(AppName), Words.Verbatim(bundle), Words.Verbatim(number), Words.Verbatim(identifier), Words.Verbatim(version)),
                (null, { } number) => UpdatesWords.ImageAppIsNoBundle(Words.Verbatim(AppName), Words.Verbatim(number), Words.Verbatim(identifier), Words.Verbatim(version)),
                ({ } bundle, null) => UpdatesWords.ImageAppIsNoVersion(Words.Verbatim(AppName), Words.Verbatim(bundle), Words.Verbatim(identifier), Words.Verbatim(version)),
                _ => UpdatesWords.ImageAppIsNone(Words.Verbatim(AppName), Words.Verbatim(identifier), Words.Verbatim(version)),
            });
        }
        List<string> verify = ["--verify", "--deep", "--strict"];
        if (team is not null)
        {
            verify.AddRange(["-R", $"=anchor apple generic and certificate leaf[subject.OU] = \"{team}\""]);
        }
        ChildResult verified = await RunAsync("codesign", [.. verify, app], cancel).ConfigureAwait(false);
        if (!verified.Succeeded)
        {
            throw new UpdateRefusedException(team is null ? UpdatesWords.SignatureFails(Words.Verbatim(AppName)) : UpdatesWords.SignatureFailsFor(Words.Verbatim(AppName), Words.Verbatim(team)), verified.Said);
        }
    }

    /// <summary>The team a Developer ID signed the app for, or null when it is signed ad hoc.</summary>
    private static async Task<string?> TeamAsync(string app, CancellationToken cancel)
    {
        ChildResult shown = await RunAsync("codesign", ["-dv", app], cancel).ConfigureAwait(false);
        return Team().Match(shown.Error) is { Success: true } match && match.Groups[1].Value != "not set" ? match.Groups[1].Value : null;
    }

    private static Task<string?> PlistAsync(string app, string key, CancellationToken cancel) => MacBundles.InfoAsync(app, key, ToolLimit, cancel);

    /// <summary>Every download made ready but <paramref name="keep"/>'s, and every image downloaded, an image still mounted
    /// let go of first.</summary>
    private async Task CleanAsync(string? keep)
    {
        await CleanAsync(ImageFolder, keep: null).ConfigureAwait(false);
        RemoveEmpty(ImageFolder);
        // Staging may hold images too, mounted where an older Passenger opened them.
        await CleanAsync(Staging, keep).ConfigureAwait(false);
    }

    /// <summary>Every folder in <paramref name="root"/> but <paramref name="keep"/>, an image still mounted let go of first.</summary>
    private async Task CleanAsync(string root, string? keep)
    {
        if (!Directory.Exists(root))
        {
            return;
        }
        foreach (string folder in Directory.EnumerateDirectories(root))
        {
            if (Path.GetFileName(folder) == keep)
            {
                continue;
            }
            string mount = Path.Combine(folder, "mount");
            if (Directory.Exists(mount) && !await LetGoAsync(folder, [], forcedFrom: 1).ConfigureAwait(false))
            {
                // Still attached: all but its mount point goes, which the next clean tries again.
                foreach (string entry in Directory.EnumerateFileSystemEntries(folder).Where(entry => entry != mount))
                {
                    RemoveEntry(entry);
                }
                continue;
            }
            Remove(folder);
        }
    }

    /// <summary>A folder of the update's own once nothing is left in it, kept where something is.</summary>
    private static void RemoveEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Updates: {folder} could not be removed: {error.Message}");
        }
    }

    /// <summary>A folder or file of a download's, a failure logged.</summary>
    private static void RemoveEntry(string entry)
    {
        if (Directory.Exists(entry))
        {
            Remove(entry);
            return;
        }
        try
        {
            File.Delete(entry);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Updates: {entry} could not be removed: {error.Message}");
        }
    }

    /// <summary>Every image in a download's folder let go of by its disks (<see cref="AttachedImages.DetachAsync"/>), again
    /// after each of <paramref name="pauses"/> while one is listed, forced from the try <paramref name="forcedFrom"/>: a
    /// disk a process holds open stays attached once its volume is unmounted. Whether none is listed any more; its mount
    /// point is removed then, and kept where one still is, what held it in the log.</summary>
    private async Task<bool> LetGoAsync(string folder, IReadOnlyList<TimeSpan> pauses, int forcedFrom)
    {
        string under = PathNames.Canonical(folder);
        AttachedImages.LetGo letGo = await AttachedImages.DetachAsync(attachment => PathNames.IsUnder(PathNames.Canonical(attachment.Image), under),
            (disk, attempt) => attempt >= forcedFrom ? ImageTool(["eject", "force", disk], ["detach", disk, "-force"]) : ImageTool(["eject", disk], ["detach", disk]),
            [.. pauses.Select(Waits.Of)], LettingGo, CancellationToken.None).ConfigureAwait(false);
        string said = string.Join(" ", letGo.Said.Select(words => $"[{words}]"));
        if (!letGo.Detached)
        {
            IdeErrors.Write($"Updates: the disk image in {folder} is still attached after {Plural.Of(letGo.Tries, "try", "tries")} to let it go: {said}");
            return false;
        }
        if (letGo.Tries > 1)
        {
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Updates: the disk image in {folder} was let go of at try {letGo.Tries}, the tries before saying: {said}"));
        }
        string mount = Path.Combine(folder, "mount");
        try
        {
            if (Directory.Exists(mount))
            {
                Directory.Delete(mount);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Updates: {mount} could not be removed: {error.Message}");
        }
        return true;
    }

    /// <summary>LaunchServices starts the app as a new instance (this one is still ending), with the state folder, release
    /// feed and Discord this one was given, so a Passenger run on its own settings stays on them. The app is launchd's
    /// child, not Passenger's; open itself ends once it has asked.</summary>
    private static async Task Open(string bundle)
    {
        List<string> arguments = ["-n"];
        foreach (string variable in (string[])[State.StateStore.Variable, ReleaseFeed.Variable, Discord.DiscordIpc.Variable])
        {
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value)
            {
                arguments.AddRange(["--env", $"{variable}={value}"]);
            }
        }
        ChildResult opened = await ChildProcesses.RunAsync(ChildProcesses.Command("/usr/bin/open", [.. arguments, bundle]), limit: TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        if (!opened.Succeeded)
        {
            throw new RefusedException(UpdatesWords.BundleNotOpened(Words.Verbatim(bundle), opened.Worded));
        }
    }

    private static Task<ChildResult> RunAsync(string tool, IEnumerable<string> arguments, CancellationToken cancel) => RunAsync(Tool(tool, arguments), cancel);

    private static Task<ChildResult> RunAsync(ProcessStartInfo start, CancellationToken cancel) => ChildProcesses.RunAsync(start, limit: ToolLimit, cancel: cancel);

    private static ProcessStartInfo Tool(string tool, IEnumerable<string> arguments) => ChildProcesses.Command(Path.Combine("/usr/bin", tool), arguments);

    /// <summary>The image's tool run with these arguments: diskutil's or hdiutil's.</summary>
    private ProcessStartInfo ImageTool(IEnumerable<string> diskutil, IEnumerable<string> hdiutil) =>
        Images == DiskImageTool.Diskutil ? ChildProcesses.Command("/usr/sbin/diskutil", diskutil) : Tool("hdiutil", hdiutil);

    /// <summary>How diskutil begins a line saying why it failed.</summary>
    private const string DiskutilError = "Error: ";

    /// <summary>A tool waited for where nothing awaits: the install, as the process ends.</summary>
    private static ChildResult Run(string tool, IEnumerable<string> arguments) => Synchronously.Run(() => ToolAsync(tool, arguments));

    /// <summary>A tool run where nothing can be given up: one that could not start or finish is an exit code of -1 saying why.</summary>
    private static Task<ChildResult> ToolAsync(string tool, IEnumerable<string> arguments) => ToolAsync(Tool(tool, arguments), ToolLimit, CancellationToken.None);

    private static string Signed(string? team) => team is null ? " (signed ad hoc, as the installed app is)" : $" and is {team}'s";

    /// <summary>The two bundles trade places; 0, or the error.</summary>
    private static int Swap(string from, string to) => RenameEx(from, to, RenameSwap) == 0 ? 0 : Marshal.GetLastPInvokeError();

    private const uint RenameSwap = 0x2;

    /// <summary>EXDEV: the two are on different volumes.</summary>
    private const int CrossDevice = 18;

    /// <summary>ENOTSUP: the volume cannot swap two folders (HFS+), or not across volumes.</summary>
    private const int NotSupported = 45;

    [LibraryImport("libc", EntryPoint = "renamex_np", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameEx(string from, string to, uint flags);

    [GeneratedRegex(@"^TeamIdentifier=(.+)$", RegexOptions.Multiline)]
    private static partial Regex Team();
}

/// <summary>macOS's tool for disk images: diskutil image (from macOS 26), or hdiutil.</summary>
public enum DiskImageTool
{
    Hdiutil,
    Diskutil,
}
