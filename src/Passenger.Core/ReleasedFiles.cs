using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Passenger.Core;

/// <summary>An extended attribute a release's file carries on macOS, a part of its signature.</summary>
public sealed record ReleasedAttribute(string Name, long Size, string Sha256);

/// <summary>A file of a release: its path below the release's folder with '/' between its parts, its size, its SHA-256 in
/// lowercase hex, its Unix mode (0 on Windows) and its attributes, in order of name.</summary>
public sealed record ReleasedFile(string Path, long Size, string Sha256, int Mode, IReadOnlyList<ReleasedAttribute> Attributes);

/// <summary>The files a release is made of on one system (Passenger-files-osx-arm64.json), which the release carries beside
/// its package and names in its SHA256SUMS: the measure of a release put together from a patch. It knows nothing of patches,
/// so what one gives is judged by nothing of its own making. A list is read as untrusted: what it may name and how much is
/// bounded here. A release's files hold no link, and one that did would have no list.</summary>
[VerbatimWords("why a release's list or folder is refused, which the log alone says: the person is given the whole download")]
public sealed partial class ReleasedFiles
{
    private const int Format = 1;

    /// <summary>The most a list may be in bytes, name in files, and come to, far above a release's 1,500 files and 700 MB.</summary>
    public const int MostList = 16 << 20, MostFiles = 20_000;
    public const long MostBytes = 4L << 30;

    /// <summary>The most one file may be.</summary>
    public const long MostFile = 1L << 30;

    /// <summary>The most an attribute may be, and all of them together.</summary>
    public const long MostAttribute = 1 << 20, MostAttributes = 256 << 20;

    /// <summary>How the attributes that are a file's signature begin; macOS gives a file others of its own, which say nothing of it.</summary>
    public const string Signature = "com.apple.cs.";

    /// <summary>The mode of another system's file where the disk keeps none, on Windows: read and written by its owner, read by all.</summary>
    private const int Plain = 0b110_100_100;

    private readonly Dictionary<string, ReleasedFile> named;

    private ReleasedFiles(string version, string system, IReadOnlyList<ReleasedFile> files)
    {
        Version = version;
        System = system;
        Files = files;
        named = files.ToDictionary(f => f.Path, StringComparer.Ordinal);
    }

    public string Version { get; }

    /// <summary>The system the release is for, by its runtime (osx-arm64).</summary>
    public string System { get; }

    /// <summary>In order of path.</summary>
    public IReadOnlyList<ReleasedFile> Files { get; }

    /// <summary>What they come to in all.</summary>
    public long Bytes => Files.Sum(f => f.Size);

    /// <summary>The name of a system's list among its release's files.</summary>
    public static string NameFor(string system) => $"Passenger-files-{system}.json";

    public ReleasedFile? Named(string path) => named.GetValueOrDefault(path);

    /// <summary>A list as its release carries it, refused (<see cref="ReleaseRefusedException"/>) where it is none, is of another
    /// version or system, or names what no release holds.</summary>
    public static ReleasedFiles Read(ReadOnlySpan<byte> json, string version, string system)
    {
        Written? read;
        try
        {
            read = json.Length > MostList ? throw new ReleaseRefusedException($"the list of files is {Numbers.Said(json.Length)} bytes")
                : JsonSerializer.Deserialize(json, Listed.Default.Written);
        }
        catch (JsonException unread)
        {
            throw new ReleaseRefusedException($"the list of files doesn't read: {unread.Message}");
        }
        if (read is not { Format: Format, Version: { } of, System: { } on, Files: { } entries })
        {
            throw new ReleaseRefusedException($"the list of files is of format {Numbers.Said(read?.Format ?? 0)}, not {Numbers.Said(Format)}, or not whole");
        }
        if (of != version || on != system)
        {
            throw new ReleaseRefusedException($"the list of files is of {of} for {on}, not of {version} for {system}");
        }
        List<ReleasedFile> files = [.. entries.Select(Checked)];
        Check(files);
        if (files.FirstOrDefault(f => f.Mode == 0 != OnWindows(system)) is { } moded)
        {
            throw new ReleaseRefusedException($"{moded.Path} is listed {(moded.Mode == 0 ? "without" : "with")} a mode for {system}");
        }
        return new ReleasedFiles(version, system, files);
    }

    /// <summary>The list of a release's folder, which a release that can have none refuses (<see cref="ReleaseRefusedException"/>).</summary>
    public static ReleasedFiles Of(string folder, string version, string system)
    {
        (List<string> paths, _) = Walk(folder);
        List<ReleasedFile> files = [.. paths.Select(path => Found(folder, path, system))];
        Check(files);
        return new ReleasedFiles(version, system, files);
    }

    /// <summary>The list as its release carries it.</summary>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(new Written(Format, Version, System,
        [.. Files.Select(f => new WrittenFile(f.Path, f.Size, f.Sha256, f.Mode == 0 ? null : Convert.ToString(f.Mode, 8),
            f.Attributes.Count == 0 ? null : [.. f.Attributes.Select(a => new WrittenAttribute(a.Name, a.Size, a.Sha256))]))]), Listed.Default.Written);

    /// <summary>The first way a folder is other than the release: a file missing, one too many, a link, or another size, SHA-256,
    /// mode or signature; null where it is the release file for file. Every byte is read from the disk.</summary>
    public string? Differs(string folder, CancellationToken cancel = default)
    {
        List<string> paths, folders;
        try
        {
            (paths, folders) = Walk(folder);
        }
        catch (ReleaseRefusedException other)
        {
            return other.Message;
        }
        if (paths.FirstOrDefault(path => !named.ContainsKey(path)) is { } more)
        {
            return $"{more} is no file of the release";
        }
        HashSet<string> holding = [.. Files.SelectMany(f => Above(f.Path))];
        if (folders.FirstOrDefault(f => !holding.Contains(f)) is { } empty)
        {
            return $"{empty} is no folder of the release";
        }
        HashSet<string> there = [.. paths];
        foreach (ReleasedFile file in Files)
        {
            cancel.ThrowIfCancellationRequested();
            if (!there.Contains(file.Path))
            {
                return $"{file.Path} is missing";
            }
            ReleasedFile found = Found(folder, file.Path, System);
            if (found.Size != file.Size || found.Sha256 != file.Sha256)
            {
                return $"{file.Path} has {Numbers.Said(found.Size)} bytes and SHA-256 {found.Sha256}, where the release's has {Numbers.Said(file.Size)} and {file.Sha256}";
            }
            if (found.Mode != file.Mode)
            {
                return $"{file.Path} has mode {Convert.ToString(found.Mode, 8)}, where the release's has {Convert.ToString(file.Mode, 8)}";
            }
            if (!found.Attributes.SequenceEqual(file.Attributes))
            {
                return $"{file.Path}'s signature is not the release's";
            }
        }
        return null;
    }

    /// <summary><see cref="Differs(string, CancellationToken)"/> of a release packed in a zip, its entries the release's files.</summary>
    public string? Differs(ZipEntries zip, CancellationToken cancel = default)
    {
        HashSet<string> met = new(StringComparer.Ordinal);
        foreach (ZipEntry entry in zip.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            if (Named(entry.Path) is not { } file || !met.Add(entry.Path))
            {
                return $"{entry.Path} is no file of the release, or there twice";
            }
            if (entry.Length != file.Size)
            {
                return $"{entry.Path} has {Numbers.Said(entry.Length)} bytes, where the release's has {Numbers.Said(file.Size)}";
            }
            using Stream unpacked = entry.Open(file.Size);
            string sha256 = Convert.ToHexStringLower(SHA256.HashData(unpacked));
            if (sha256 != file.Sha256)
            {
                return $"{entry.Path} has SHA-256 {sha256}, where the release's has {file.Sha256}";
            }
        }
        return Files.FirstOrDefault(f => !met.Contains(f.Path)) is { } missing ? $"{missing.Path} is missing" : null;
    }

    /// <summary>Every file below a folder by its path, in order, and every folder; a link, or anything else that is no file, refused.</summary>
    private static (List<string> Files, List<string> Folders) Walk(string folder)
    {
        List<string> files = [], folders = [];
        EnumerationOptions all = new() { AttributesToSkip = 0, IgnoreInaccessible = false };
        Stack<(DirectoryInfo Folder, string Path)> left = new([(new DirectoryInfo(folder), string.Empty)]);
        while (left.TryPop(out (DirectoryInfo Folder, string Path) next))
        {
            foreach (FileSystemInfo entry in next.Folder.EnumerateFileSystemInfos("*", all))
            {
                string path = next.Path + entry.Name;
                if (FileLinks.Is(entry))
                {
                    throw new ReleaseRefusedException($"{path} is a link, which no release holds");
                }
                if (entry is DirectoryInfo below)
                {
                    folders.Add(path);
                    left.Push((below, path + "/"));
                }
                else
                {
                    files.Add(path);
                }
                if (files.Count > MostFiles)
                {
                    throw new ReleaseRefusedException($"it holds more than {Numbers.Said(MostFiles)} files");
                }
            }
        }
        files.Sort(StringComparer.Ordinal);
        return (files, folders);
    }

    /// <summary>A file as it stands on the disk.</summary>
    private static ReleasedFile Found(string folder, string path, string system)
    {
        string file = Path.Combine(folder, path);
        using FileStream read = new(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        long size = read.Length;
        string sha256 = Convert.ToHexStringLower(SHA256.HashData(read));
        return new ReleasedFile(path, size, sha256, OnWindows(system) ? 0 : OperatingSystem.IsWindows() ? Plain : (int)File.GetUnixFileMode(file),
            system.StartsWith("osx", StringComparison.Ordinal) && OperatingSystem.IsMacOS() ? SignatureOf(file) : []);
    }

    /// <summary>A file's attributes that are its signature, in order of name.</summary>
    [SupportedOSPlatform("macos")]
    private static List<ReleasedAttribute> SignatureOf(string file)
    {
        List<ReleasedAttribute> signature = [];
        foreach (string name in Libc.Attributes(file).Where(a => a.StartsWith(Signature, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            byte[] value = Libc.Attribute(file, name);
            signature.Add(new ReleasedAttribute(name, value.Length, Convert.ToHexStringLower(SHA256.HashData(value))));
        }
        return signature;
    }

    /// <summary>The folders a path lies in below the release's.</summary>
    private static IEnumerable<string> Above(string path)
    {
        for (int at = path.LastIndexOf('/'); at > 0; at = path.LastIndexOf('/', at - 1))
        {
            yield return path[..at];
        }
    }

    private static ReleasedFile Checked(WrittenFile? entry)
    {
        if (entry is not { Path: { } path, Sha256: { } sha256, Size: >= 0 and <= MostFile } || !IsHash(sha256))
        {
            throw new ReleaseRefusedException($"the list of files holds an entry that is none: {entry?.Path}");
        }
        int mode = 0;
        if (entry.Mode is { } written && (written.Length != 3 || written.Any(c => c is < '0' or > '7') || (mode = Convert.ToInt32(written, 8)) == 0))
        {
            throw new ReleaseRefusedException($"{path} is listed with the mode {written}");
        }
        List<ReleasedAttribute> attributes = [];
        foreach (WrittenAttribute? attribute in entry.Attributes ?? [])
        {
            if (attribute is not { Name: { } name, Sha256: { } value, Size: >= 0 and <= MostAttribute } || !IsHash(value)
                || !name.StartsWith(Signature, StringComparison.Ordinal) || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')
                || attributes is [.., { Name: var before }] && string.CompareOrdinal(before, name) >= 0)
            {
                throw new ReleaseRefusedException($"{path} is listed with an attribute that is none of a signature: {attribute?.Name}");
            }
            attributes.Add(new ReleasedAttribute(name, attribute.Size, value));
        }
        return new ReleasedFile(path, entry.Size, sha256, mode, attributes);
    }

    /// <summary>What a list may name in all: files in order, none twice even where letter case is not told apart, none that
    /// another lies in, each where <see cref="WhyNotPath"/> lets it lie, within the limits.</summary>
    private static void Check(List<ReleasedFile> files)
    {
        if (files.Count is 0 or > MostFiles || files.Sum(f => f.Size) > MostBytes || files.Sum(f => f.Attributes.Sum(a => a.Size)) > MostAttributes)
        {
            throw new ReleaseRefusedException($"{Plural.Of(files.Count, "file")} of {Sizes.Said(files.Sum(f => f.Size))} are no release");
        }
        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        string? before = null;
        foreach (ReleasedFile file in files)
        {
            if (WhyNotPath(file.Path) is { } why)
            {
                throw new ReleaseRefusedException(why);
            }
            if (before is not null && string.CompareOrdinal(before, file.Path) >= 0 || !paths.Add(file.Path))
            {
                throw new ReleaseRefusedException($"{file.Path} is listed twice or out of order");
            }
            before = file.Path;
        }
        if (files.SelectMany(f => Above(f.Path)).FirstOrDefault(paths.Contains) is { } both)
        {
            throw new ReleaseRefusedException($"{both} is listed as a file and as a folder");
        }
    }

    /// <summary>Why a path is none a release's file may have on any system, null for one that is: plain ASCII, relative, and
    /// nothing Windows reads another way (a drive, a stream, a device, a name ending in a dot or a space).</summary>
    public static string? WhyNotPath(string path)
    {
        bool plain = path.Length is > 0 and <= 400 && path.All(c => c is >= ' ' and <= '~' && !"<>:\"|?*\\".Contains(c))
            && path.Split('/').All(part => part.Length > 0 && part[^1] is not ('.' or ' ') && !IsDevice(part));
        return plain ? null : $"{TextCuts.To(path, 200)} is no path of a release's file";
    }

    private static bool OnWindows(string system) => system.StartsWith("win", StringComparison.Ordinal);

    private static bool IsDevice(string part)
    {
        string name = part.Split('.')[0].TrimEnd().ToUpperInvariant();
        return name is "CON" or "PRN" or "AUX" or "NUL" || name.Length == 4 && name[..3] is "COM" or "LPT" && char.IsAsciiDigit(name[3]);
    }

    public static bool IsHash(string text) => text.Length == 64 && text.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    private sealed record Written(int Format, string? Version, string? System, IReadOnlyList<WrittenFile>? Files);

    private sealed record WrittenFile(string? Path, long Size, string? Sha256, string? Mode, IReadOnlyList<WrittenAttribute>? Attributes);

    private sealed record WrittenAttribute(string? Name, long Size, string? Sha256);

    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(Written))]
    private sealed partial class Listed : JsonSerializerContext;
}
