using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Tools;

namespace Passenger.NodePackages;

/// <summary>Puts every package a package-lock.json pins into a folder's node_modules, as <c>npm ci --ignore-scripts</c>
/// lays them out, with no Node.js: each tarball is downloaded from the registry the lock file names (or taken from the
/// cache it was downloaded to before), checked against the lock file's sha512 <c>integrity</c>, and unpacked; where told,
/// node_modules is written as one archive too (<see cref="Inputs.Archive"/>). What the build hands over is a file of
/// <c>name=value</c> lines. A tarball whose hash differs, a package only for some systems (unless told to take this
/// system's, <see cref="Inputs.ThisSystem"/>), or a file to leave out that no package carries any longer fails the build,
/// naming it.</summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Passenger.NodePackages : error PNP0001: takes one argument, the file of what to do");
            return 1;
        }
        try
        {
            Inputs inputs = Inputs.Read(args[0]);
            await Packages.InstallAsync(inputs);
            return 0;
        }
        catch (PackageException e)
        {
            // MSBuild's own form, so the build fails with the line as an error.
            Console.Error.WriteLine($"Passenger.NodePackages : error PNP0002: {e.Message}");
            return 1;
        }
    }
}

/// <summary>Why the packages could not be put in place.</summary>
public sealed class PackageException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>What the build hands over: the lock file, where downloaded tarballs are kept, the folder the packages go in,
/// the stamp written once they are all there, and the files left out of them (globs from that folder).</summary>
public sealed class Inputs
{
    public string Lock { get; private set; } = "";
    public string Cache { get; private set; } = "";
    public string Out { get; private set; } = "";
    public string Stamp { get; private set; } = "";
    public List<string> LeftOut { get; } = [];

    /// <summary>Files moved where a package looks for them rather than where npm lays them (a glob, and the folder they go
    /// to, both from the folder the packages go in).</summary>
    public List<(string Glob, string To)> Moved { get; } = [];

    /// <summary>Whether a package only for some systems is put in place where it is for this one and passed over elsewhere,
    /// as npm installs one (packages built on each system that uses them, the tests'), rather than refused.</summary>
    public bool ThisSystem { get; private set; }

    /// <summary>Where node_modules is written as one archive as well (<see cref="NodeArchive"/>), its SHA-256 beside it;
    /// null for none.</summary>
    public string? Archive { get; private set; }

    public static Inputs Read(string path)
    {
        Inputs inputs = new();
        InputsFile file = new(path, problem => new PackageException(problem));
        foreach ((string name, string value) in file.Lines())
        {
            switch (name)
            {
                case "lock":
                    inputs.Lock = value;
                    break;
                case "cache":
                    inputs.Cache = value;
                    break;
                case "out":
                    inputs.Out = value;
                    break;
                case "stamp":
                    inputs.Stamp = value;
                    break;
                case "leaveOut":
                    inputs.LeftOut.Add(value.Replace('\\', '/'));
                    break;
                case "systems" when value == "this":
                    inputs.ThisSystem = true;
                    break;
                case "archive":
                    inputs.Archive = value;
                    break;
                case "move":
                    (string glob, string to) = file.Pair(name, value, "a glob and the folder its files go to, as glob|folder");
                    inputs.Moved.Add((glob.Replace('\\', '/'), to.Replace('\\', '/')));
                    break;
                default:
                    throw file.Failure($"'{name}' is not something this tool reads");
            }
        }
        if (inputs.Lock.Length == 0 || inputs.Cache.Length == 0 || inputs.Out.Length == 0 || inputs.Stamp.Length == 0)
        {
            throw new PackageException($"{path} needs lock, cache, out and stamp");
        }
        return inputs;
    }
}

/// <summary>One package as the lock file pins it: where it goes under the folder, its version, its tarball and the hash
/// that tarball must have; one for some systems only (<see cref="Native"/>) carries a program built for this one.</summary>
public sealed record Locked(string Place, string Version, Uri Tarball, byte[] Sha512, bool Native = false)
{
    /// <summary>Its tarball's name in the cache, from its hash, so a tarball cached is the one the lock file names.</summary>
    public string CacheName => $"{Path.GetFileName(Place)}-{Version}-{Convert.ToHexStringLower(Sha512)[..32]}.tgz";
}

public static class Packages
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { UseCookies = false, ActivityHeadersPropagator = null })
    {
        Timeout = TimeSpan.FromMinutes(5),
    };

    public static Task InstallAsync(Inputs inputs) => InstallAsync(inputs, Http.GetByteArrayAsync);

    /// <summary>Puts the packages in place as <see cref="InstallAsync(Inputs)"/> does, each tarball not cached fetched by
    /// <paramref name="download"/>.</summary>
    public static async Task InstallAsync(Inputs inputs, Func<Uri, Task<byte[]>> download)
    {
        byte[] lockBytes = await File.ReadAllBytesAsync(inputs.Lock);
        IReadOnlyList<Locked> packages = Read(lockBytes, inputs.Lock, inputs.ThisSystem);
        Directory.CreateDirectory(inputs.Cache);
        string staging = inputs.Out.TrimEnd('/', '\\') + ".new";
        // Two builds at once (a solution's and a publish's) take turns, the second finding the packages in place.
        await using FileStream turn = await TakeTurnAsync(inputs.Out.TrimEnd('/', '\\') + ".lock");
        string stamp = Stamp(lockBytes, inputs);
        if (File.Exists(inputs.Stamp) && await File.ReadAllTextAsync(inputs.Stamp) == stamp && Directory.Exists(inputs.Out)
            && (inputs.Archive is not { } made || File.Exists(made) && File.Exists(NodeArchive.HashFile(made))))
        {
            return;
        }
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }
        Directory.CreateDirectory(staging);
        // Unpacked in the lock file's order, so a package's folder is there before one nested in it is unpacked.
        using SemaphoreSlim downloads = new(6);
        byte[][] tarballs = await Task.WhenAll(packages.Select(async package =>
        {
            await downloads.WaitAsync();
            try
            {
                return await TarballAsync(package, inputs.Cache, download);
            }
            finally
            {
                downloads.Release();
            }
        }));
        for (int i = 0; i < packages.Count; i++)
        {
            await UnpackAsync(tarballs[i], Path.Combine(staging, packages[i].Place), packages[i]);
        }
        LeaveOut(staging, inputs.LeftOut);
        Move(staging, inputs.Moved);
        if (File.Exists(inputs.Stamp))
        {
            File.Delete(inputs.Stamp);
        }
        if (inputs.Archive is { } archive)
        {
            await NodeArchive.WriteAsync(Path.Combine(staging, "node_modules"), archive);
        }
        if (Directory.Exists(inputs.Out))
        {
            Directory.Delete(inputs.Out, recursive: true);
        }
        Directory.Move(staging, inputs.Out);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(inputs.Stamp))!);
        await File.WriteAllTextAsync(inputs.Stamp, stamp);
        Console.WriteLine($"Passenger.NodePackages: {packages.Count} packages from {Path.GetFileName(inputs.Lock)}, each checked against its sha512, in {inputs.Out}");
    }

    /// <summary>The packages a lock file (npm's lockfileVersion 2 or 3) pins, in its order: every one under node_modules/
    /// but a development one or a link, and with <paramref name="thisSystem"/> one only for other systems.</summary>
    public static IReadOnlyList<Locked> Read(byte[] lockFile, string path, bool thisSystem = false)
    {
        using JsonDocument document = JsonDocument.Parse(lockFile);
        if (JsonMembers.Object(document.RootElement, "packages") is not { } entries)
        {
            throw new PackageException($"{path} has no \"packages\": it is not a lock file of npm 7 or later (lockfileVersion 2 or 3)");
        }
        List<Locked> packages = [];
        foreach (JsonProperty entry in entries.EnumerateObject())
        {
            if (entry.Name.Length == 0)
            {
                continue;
            }
            JsonElement value = entry.Value;
            if (JsonMembers.Bool(value, "dev") == true || JsonMembers.Bool(value, "link") == true)
            {
                continue;
            }
            if (!entry.Name.StartsWith("node_modules/", StringComparison.Ordinal) || entry.Name.Split('/').Any(part => part is "" or "." or ".."))
            {
                throw new PackageException($"{path}: '{entry.Name}' is not a place under node_modules/");
            }
            if (JsonMembers.Value(value, "os") is not null || JsonMembers.Value(value, "cpu") is not null || JsonMembers.Value(value, "libc") is not null)
            {
                if (!thisSystem)
                {
                    throw new PackageException($"{path}: {entry.Name} is only for some systems, and Passenger carries one copy of these packages for every system");
                }
                if (!Systems.Takes(value))
                {
                    continue;
                }
            }
            string version = JsonMembers.Text(value, "version") ?? throw new PackageException($"{path}: {entry.Name} has no version");
            string resolved = JsonMembers.Text(value, "resolved") ?? throw new PackageException($"{path}: {entry.Name} has no resolved tarball");
            string integrity = JsonMembers.Text(value, "integrity") ?? throw new PackageException($"{path}: {entry.Name} has no integrity");
            if (!Uri.TryCreate(resolved, UriKind.Absolute, out Uri? tarball) || tarball.Scheme != Uri.UriSchemeHttps)
            {
                throw new PackageException($"{path}: {entry.Name}'s tarball {resolved} is not an https URL");
            }
            string? sha512 = integrity.Split(' ').FirstOrDefault(h => h.StartsWith("sha512-", StringComparison.Ordinal));
            if (sha512 is null)
            {
                throw new PackageException($"{path}: {entry.Name} has no sha512 integrity ('{integrity}'), the only hash this tool takes");
            }
            bool native = JsonMembers.Value(value, "os") is not null || JsonMembers.Value(value, "cpu") is not null || JsonMembers.Value(value, "libc") is not null;
            packages.Add(new Locked(entry.Name, version, tarball, Convert.FromBase64String(sha512["sha512-".Length..]), native));
        }
        return packages;
    }

    /// <summary>What the folder was made from: the lock file's hash, the files left out and moved, whether it took this
    /// system's packages (with their programs executable), and the archive written of it, which a build compares.</summary>
    private static string Stamp(byte[] lockFile, Inputs inputs) =>
        $"{Convert.ToHexStringLower(SHA256.HashData(lockFile))}\n{string.Join('\n', inputs.LeftOut)}\n{string.Join('\n', inputs.Moved.Select(m => $"{m.Glob}|{m.To}"))}\n"
        + (inputs.ThisSystem ? "systems=this, programs executable\n" : string.Empty)
        + (inputs.Archive is { } archive ? $"archive={archive}, {NodeArchive.Made}\n" : string.Empty);

    private static async Task<FileStream> TakeTurnAsync(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        DateTime until = DateTime.UtcNow + TimeSpan.FromMinutes(10);
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < until)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500));
            }
        }
    }

    /// <summary>The package's tarball as the lock file pins it: the cache's, or downloaded into the cache when it is not there
    /// or not the one the lock file names.</summary>
    private static async Task<byte[]> TarballAsync(Locked package, string cache, Func<Uri, Task<byte[]>> download)
    {
        string path = Path.Combine(cache, package.CacheName);
        if (await CachedAsync(path) is { } cached && Matches(cached, package.Sha512))
        {
            return cached;
        }
        byte[] downloaded = [];
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                downloaded = await download(package.Tarball);
                break;
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException && attempt < 3)
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
            {
                throw new PackageException($"{package.Place} {package.Version} could not be downloaded from {package.Tarball}: {error.Message}", error);
            }
        }
        if (!Matches(downloaded, package.Sha512))
        {
            throw new PackageException($"{package.Place} {package.Version} from {package.Tarball} is not the tarball the lock file pins: its sha512 differs");
        }
        // A file of this download's own, so installs filling one cache at once never write or move each other's.
        string partial = Path.Combine(cache, $"{Guid.NewGuid():N}.partial");
        try
        {
            await File.WriteAllBytesAsync(partial, downloaded);
            File.Move(partial, path, overwrite: true);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            // Another install put the same tarball there first, which it may be reading or replacing still (Windows refuses the move then).
            if (await CachedAsync(path) is not { } other || !Matches(other, package.Sha512))
            {
                throw;
            }
        }
        finally
        {
            File.Delete(partial);
        }
        return downloaded;
    }

    /// <summary>A tarball in the cache, read whole as it stands, or null where the cache has none. Windows refuses a read while
    /// another install's move replaces the file, so a refused read is tried again until the move is done.</summary>
    private static async Task<byte[]?> CachedAsync(string path)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            try
            {
                return await File.ReadAllBytesAsync(path);
            }
            catch (Exception missing) when (missing is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException && DateTime.UtcNow < until)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                throw new PackageException($"{path}, a tarball in the cache, could not be read: {refused.Message}", refused);
            }
        }
    }

    private static bool Matches(byte[] tarball, byte[] sha512) => CryptographicOperations.FixedTimeEquals(SHA512.HashData(tarball), sha512);

    private const UnixFileMode Executable = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>A tarball's files under a package's folder, without the one folder npm packs them in (<c>package/</c>).</summary>
    private static async Task UnpackAsync(byte[] tarball, string folder, Locked package)
    {
        string root = Path.GetFullPath(folder);
        Directory.CreateDirectory(root);
        await using MemoryStream file = new(tarball, writable: false);
        await using GZipStream unzipped = new(file, CompressionMode.Decompress);
        using TarReader reader = new(unzipped);
        while (await reader.GetNextEntryAsync() is { } entry)
        {
            int slash = entry.Name.IndexOf('/', StringComparison.Ordinal);
            string inside = slash < 0 ? string.Empty : entry.Name[(slash + 1)..];
            if (inside.Length == 0)
            {
                continue;
            }
            string target = Path.GetFullPath(Path.Combine(root, inside));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new PackageException($"{package.Place} {package.Version}'s tarball has {entry.Name}, which is outside its folder");
            }
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    Directory.CreateDirectory(target);
                    break;
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile:
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    await using (FileStream written = File.Create(target))
                    {
                        if (entry.DataStream is { } data)
                        {
                            await data.CopyToAsync(written);
                        }
                    }
                    // A program built for this system (Biome's) runs only as the tarball marks it, executable.
                    if (package.Native && !OperatingSystem.IsWindows() && (entry.Mode & Executable) != 0)
                    {
                        File.SetUnixFileMode(target, File.GetUnixFileMode(target) | (entry.Mode & Executable));
                    }
                    break;
                default:
                    throw new PackageException($"{package.Place} {package.Version}'s tarball has {entry.Name}, a {entry.EntryType}, which npm would not unpack either");
            }
        }
    }

    /// <summary>Deletes the files the globs name (from the folder, '/' between parts, '*' within a part, '**' across them);
    /// a glob that names nothing is stale and fails.</summary>
    private static void LeaveOut(string folder, IReadOnlyList<string> globs)
    {
        foreach (string glob in globs)
        {
            foreach (string file in Matching(folder, glob, "left out"))
            {
                File.Delete(Path.Combine(folder, file));
            }
        }
    }

    /// <summary>Moves the files the globs name into the folders given (from the folder): where a package reads them, its
    /// own path to them wrong for npm's layout. A glob that names nothing is stale and fails.</summary>
    private static void Move(string folder, IReadOnlyList<(string Glob, string To)> moves)
    {
        foreach ((string glob, string to) in moves)
        {
            string target = Path.Combine(folder, to);
            Directory.CreateDirectory(target);
            foreach (string file in Matching(folder, glob, "moved"))
            {
                File.Move(Path.Combine(folder, file), Path.Combine(target, Path.GetFileName(file)));
            }
        }
    }

    /// <summary>The files under the folder a glob names ('/' between parts, '*' within a part, '**' across them), from it.</summary>
    private static string[] Matching(string folder, string glob, string what)
    {
        Regex pattern = new("^" + Regex.Escape(glob).Replace(@"\*\*/", "(.*/)?", StringComparison.Ordinal).Replace(@"\*", "[^/]*", StringComparison.Ordinal) + "$");
        string[] matched = [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/'))
            .Where(f => pattern.IsMatch(f))];
        if (matched.Length == 0)
        {
            throw new PackageException($"no package carries {glob}, which is {what}: the packages have changed, so check what is {what} again");
        }
        return matched;
    }
}

/// <summary>Whether a package only for some systems is for this one, as npm reads a package's <c>os</c>, <c>cpu</c> and
/// <c>libc</c>: each list names this system's (Node.js's names for it) or, its names all negated (<c>!win32</c>), does not
/// negate it.</summary>
public static class Systems
{
    public static bool Takes(JsonElement package) =>
        Fits(JsonMembers.Value(package, "os"), Os) && Fits(JsonMembers.Value(package, "cpu"), Cpu) && Fits(JsonMembers.Value(package, "libc"), Libc);

    /// <summary>This system as Node.js's <c>process.platform</c> names it.</summary>
    private static string Os => OperatingSystem.IsWindows() ? "win32" : OperatingSystem.IsMacOS() ? "darwin" : OperatingSystem.IsFreeBSD() ? "freebsd" : "linux";

    /// <summary>This machine's processor as Node.js's <c>process.arch</c> names it.</summary>
    private static string Cpu => System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
    {
        System.Runtime.InteropServices.Architecture.X64 => "x64",
        System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
        System.Runtime.InteropServices.Architecture.X86 => "ia32",
        System.Runtime.InteropServices.Architecture.Arm => "arm",
        System.Runtime.InteropServices.Architecture other => other.ToString().ToLowerInvariant(),
    };

    /// <summary>This Linux's C library, musl where its loader is there, else glibc; none elsewhere.</summary>
    private static string? Libc => !OperatingSystem.IsLinux() ? null
        : Directory.Exists("/lib") && Directory.EnumerateFiles("/lib", "ld-musl-*").Any() ? "musl" : "glibc";

    private static bool Fits(JsonElement? list, string? ours)
    {
        if (list is not { ValueKind: JsonValueKind.Array } names)
        {
            return true;
        }
        string[] all = [.. names.EnumerateArray().Select(n => n.GetString() ?? string.Empty)];
        if (ours is null)
        {
            return false;
        }
        if (all.Contains("!" + ours))
        {
            return false;
        }
        return all.All(n => n.StartsWith('!')) || all.Contains(ours);
    }
}
