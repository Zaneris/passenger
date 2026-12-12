using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace Passenger.Core;

/// <summary>The .NET build of Godot's latest stable release this system runs, as Godot's GitHub release lists it in its
/// SHA512-SUMS.txt (<see cref="Sha512"/> its archive's): <see cref="Version"/> as its files name it ("4.8-stable").</summary>
public sealed record GodotDownload(string Version, string FileName, Uri Url, string Sha512)
{
    /// <summary>The version as a person reads it ("4.8").</summary>
    public string Shown => Version.EndsWith(GodotInstall.Stable, StringComparison.Ordinal) ? Version[..^GodotInstall.Stable.Length] : Version;
}

/// <summary>Install Godot's download and placing: the latest stable release's SHA512-SUMS.txt read for this system's .NET
/// build (<see cref="ChooseAsync"/>), its archive downloaded and held to the SHA-512 it lists, unpacked and moved into
/// <see cref="Folder"/>, then read back as a Godot that runs C# (<see cref="InstallAsync"/>). Only a release Godot marks
/// as its latest is taken: a project's Godot.NET.Sdk may be older than the Godot that runs it, never newer.</summary>
public static partial class GodotInstall
{
    /// <summary>Where Godot's releases are asked, in place of GitHub's: the address of a folder holding
    /// <c>latest/download/SHA512-SUMS.txt</c> and <c>download/{version}/{archive}</c>, as GitHub serves them.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_GODOT_RELEASES";

    public static readonly Uri GitHub = new("https://github.com/godotengine/godot/releases/");

    /// <summary>What ends a stable release's version in its files' names.</summary>
    public const string Stable = "-stable";

    /// <summary>The list of a release's files and their SHA-512s.</summary>
    private const string Sums = "SHA512-SUMS.txt";

    /// <summary>The most SHA512-SUMS.txt may be: a few kilobytes.</summary>
    private const long MostSums = 1024 * 1024;

    private static readonly HttpClient SumsHttp = OutboundHttp.Client(TimeSpan.FromSeconds(60), MostSums);

    private static readonly HttpClient Http = OutboundHttp.Client(Timeout.InfiniteTimeSpan, most: 64 * 1024 * 1024);

    /// <summary>A test's stand-in for <see cref="Folder"/>; null for the person's own.</summary>
    public static string? FolderStandIn { get; set; }

    /// <summary>Where Passenger installs Godot, beside the person's own programs: <c>~/Applications</c> on macOS,
    /// <c>%LOCALAPPDATA%\Programs\Godot</c> on Windows, <c>~/.local/opt/godot</c> on Linux.</summary>
    public static string Folder
    {
        get
        {
            if (FolderStandIn is { } standIn)
            {
                return standIn;
            }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return OperatingSystem.IsMacOS() ? Path.Combine(home, "Applications")
                : OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Godot")
                : Path.Combine(home, ".local", "opt", "godot");
        }
    }

    /// <summary>GitHub's, or the one <see cref="Variable"/> names (<see cref="EnvironmentValues.Address(string, string)"/>).</summary>
    public static Uri Feed =>
        EnvironmentValues.Address(Variable, "of a folder holding Godot's releases as GitHub serves them") is { } named ? WebAddress.Folder(named) : GitHub;

    /// <summary>How Godot's .NET archives for this system end, the first taken first: the processor's own build before a
    /// universal one.</summary>
    public static IReadOnlyList<string> ArchiveEndings(OSPlatform system, Architecture processor) => (system, processor) switch
    {
        _ when system == OSPlatform.OSX => processor == Architecture.Arm64 ? ["_mono_macos.arm64.zip", "_mono_macos.universal.zip"]
            : processor == Architecture.X64 ? ["_mono_macos.x86_64.zip", "_mono_macos.universal.zip"] : [],
        _ when system == OSPlatform.Windows => processor switch
        {
            Architecture.X64 => ["_mono_win64.zip"],
            Architecture.Arm64 => ["_mono_windows_arm64.zip"],
            Architecture.X86 => ["_mono_win32.zip"],
            _ => [],
        },
        _ => processor switch
        {
            Architecture.X64 => ["_mono_linux_x86_64.zip"],
            Architecture.Arm64 => ["_mono_linux_arm64.zip"],
            Architecture.Arm => ["_mono_linux_arm32.zip"],
            Architecture.X86 => ["_mono_linux_x86_32.zip"],
            _ => [],
        },
    };

    /// <summary>This system and its processor, as <see cref="ArchiveEndings"/> takes them.</summary>
    public static (OSPlatform System, Architecture Processor) ThisSystem() =>
        (OperatingSystem.IsMacOS() ? OSPlatform.OSX : OperatingSystem.IsWindows() ? OSPlatform.Windows : OSPlatform.Linux, RuntimeInformation.OSArchitecture);

    /// <summary>The archive a release's SHA512-SUMS.txt lists for a system (<paramref name="endings"/>, the first taken
    /// first), from <paramref name="feed"/>; null where it lists none, or none of a stable Godot 4 or later.</summary>
    public static GodotDownload? Choose(string sums, IReadOnlyList<string> endings, Uri feed)
    {
        (string Sha512, string Name)[] listed = [.. sums.Split('\n').Select(l => l.Trim().Split((char[])[' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 2).Select(parts => (parts[0], parts[1].TrimStart('*').Trim()))];
        foreach (string ending in endings)
        {
            foreach ((string sha512, string name) in listed)
            {
                if (name.StartsWith("Godot_v", StringComparison.Ordinal) && name.EndsWith(ending, StringComparison.Ordinal)
                    && name["Godot_v".Length..^ending.Length] is { } version && version.EndsWith(Stable, StringComparison.Ordinal)
                    && int.TryParse(version.Split('.')[0], CultureInfo.InvariantCulture, out int major) && major >= 4 && sha512.Length == 128)
                {
                    return new GodotDownload(version, name, new Uri(feed, $"download/{Uri.EscapeDataString(version)}/{Uri.EscapeDataString(name)}"), sha512);
                }
            }
        }
        return null;
    }

    /// <summary>The .NET build of Godot's latest stable release for this system. A <see cref="GodotInstallFailed"/> saying why
    /// where its list does not come or names none.</summary>
    public static async Task<GodotDownload> ChooseAsync(CancellationToken cancel)
    {
        Uri feed = Feed;
        Uri listing = new(feed, $"latest/download/{Sums}");
        (byte[]? read, Words? unread) = await OutboundHttp.ReadAsync(SumsHttp, listing, MostSums, ListNamed, NoList(listing.ToString()), cancel).ConfigureAwait(false);
        if (read is null)
        {
            throw new GodotInstallFailed(ListUnread(unread!));
        }
        string sums = System.Text.Encoding.UTF8.GetString(read);
        (OSPlatform system, Architecture processor) = ThisSystem();
        return Choose(sums, ArchiveEndings(system, processor), feed)
            ?? throw new GodotInstallFailed(NoneForSystem($"{RuntimeInformation.OSDescription} {processor.ToString().ToLowerInvariant()}"));
    }

    /// <summary>Downloads, checks, unpacks and moves <paramref name="godot"/> into <paramref name="into"/>, saying each step as
    /// it begins: the Godot it placed, read back (one placed there before is taken as it is). A
    /// <see cref="GodotInstallFailed"/> saying why when it does not, nothing of it left behind.</summary>
    public static async Task<GodotFound> InstallAsync(GodotDownload godot, string into, Action<Words> stage, CancellationToken cancel)
    {
        string version = godot.Shown;
        string shownInto = PathNames.Shown(into, null);
        string staging = Path.Combine(into, $".passenger-install-{Guid.NewGuid():N}");
        bool made = !Directory.Exists(into);
        bool installed = false;
        try
        {
            Directory.CreateDirectory(staging);
            string archive = Path.Combine(staging, godot.FileName);
            stage(Downloading(version));
            string sha512;
            try
            {
                sha512 = await CheckedDownload.ToFileAsync(Http, godot.Url, archive,
                    (done, length) => stage(length is { } whole ? DownloadingOf(version, Sizes.Words(done), Sizes.Words(whole)) : DownloadingSoFar(version, Sizes.Words(done))), cancel).ConfigureAwait(false);
            }
            catch (DownloadFailed failed)
            {
                throw new GodotInstallFailed(failed switch
                {
                    { LandedOn: { } landed } => SentOn(version, landed.ToString()),
                    { Status: { } status } => NotDownloadedAnswered(version, godot.Url.ToString(), status.ToString(CultureInfo.InvariantCulture), failed.Reason),
                    { Stalled: true } => Stalled(version, Durations.Words(CheckedDownload.Stall)),
                    _ => NotDownloaded(version, SystemFailures.Of(failed.InnerException ?? failed)),
                }, failed);
            }
            stage(Checking(version));
            if (!string.Equals(sha512, godot.Sha512, StringComparison.OrdinalIgnoreCase))
            {
                PassengerLog.Write($"Godot {godot.Version}'s archive from {godot.Url} has the SHA-512 {sha512}, where Godot publishes {godot.Sha512}");
                throw new GodotInstallFailed(NotPublished(version));
            }
            stage(Unpacking(version));
            string files = Path.Combine(staging, "files");
            await ZipFile.ExtractToDirectoryAsync(archive, files, overwriteFiles: false, cancel).ConfigureAwait(false);
            string[] top = [.. Directory.EnumerateFileSystemEntries(files)];
            if (top is not [{ } unpacked] || !Directory.Exists(unpacked))
            {
                throw new GodotInstallFailed(NotOneFolder(version));
            }
            // A macOS bundle takes the release's name, so a later version goes beside it rather than over it.
            string placed = Path.Combine(into, MacBundles.Named(unpacked) ? Path.GetFileNameWithoutExtension(godot.FileName) + ".app" : Path.GetFileName(unpacked));
            stage(Moving(version, shownInto));
            if (!Directory.Exists(placed))
            {
                Directory.Move(unpacked, placed);
            }
            GodotFound read = Read(placed, version);
            installed = true;
            return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new GodotInstallFailed(NotInstalledInto(version, shownInto, SystemFailures.Of(error)), error);
        }
        finally
        {
            Remove(staging);
            // A folder the install made for itself goes with it, where nothing else came into it meanwhile.
            if (!installed && made && Directory.Exists(into) && !Directory.EnumerateFileSystemEntries(into).Any())
            {
                Remove(into);
            }
        }
    }

    /// <summary>A folder of the install's own taken out, logged where something holds it rather than hiding why it ended.</summary>
    private static void Remove(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            PassengerLog.Write($"Install Godot could not take out {folder}: {left.Message}");
        }
    }

    /// <summary>The Godot an install placed at <paramref name="placed"/>: the bundle itself on macOS, else the program in its
    /// folder (on Windows the .exe that is not its console wrapper), made runnable where its archive did not say so.</summary>
    private static GodotFound Read(string placed, string version)
    {
        bool windows = OperatingSystem.IsWindows();
        string? program = MacBundles.Named(placed) ? placed
            : Directory.EnumerateFiles(placed).Where(f => Path.GetFileName(f).StartsWith("Godot", StringComparison.OrdinalIgnoreCase))
                .Where(f => windows ? f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !f.EndsWith("_console.exe", StringComparison.OrdinalIgnoreCase) : !f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal).FirstOrDefault();
        if (program is null)
        {
            throw new GodotInstallFailed(NoProgram(version, PathNames.Shown(placed, null)));
        }
        if (!windows)
        {
            foreach (string file in MacBundles.Named(placed) ? Directory.EnumerateFiles(Path.Combine(placed, "Contents", "MacOS")) : [program])
            {
                File.SetUnixFileMode(file, File.GetUnixFileMode(file) | UnixFileMode.UserExecute);
            }
        }
        GodotFound found = GodotExecutables.At(program, Installed, windows);
        return found.WhyNot is { } why ? throw new GodotInstallFailed(Unrunnable(version, why)) : found;
    }
}

/// <summary>A Godot not installed, in words a person reads (<see cref="Why"/>, its message their English): the list of
/// the release's files or its archive did not come, was not what Godot publishes (its SHA-512), could not be written, or
/// held no Godot that runs C#.</summary>
public sealed class GodotInstallFailed(Words reason, Exception? inner = null) : Exception(reason.English, inner), IWordedFailure
{
    public Words Why { get; } = reason;
}
