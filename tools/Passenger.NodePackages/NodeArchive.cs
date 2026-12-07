using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Passenger.NodePackages;

/// <summary>A folder of packages written as one gzipped tar, so an app carries one file in place of its thousands, the
/// same bytes wherever and whenever it is made: its files alone, in the ordinal order of their paths, under the folder's
/// own name, each with one time, no owner and the mode 0644 (none is a program), and the gzip header naming no system.
/// Its SHA-256 goes beside it (<see cref="HashFile"/>), as <c>sha256sum</c> writes one, for the app to check.</summary>
public static class NodeArchive
{
    /// <summary>How an archive is made, which the stamp names, so a change to it makes the archive again.</summary>
    public const string Made = "gzipped tar of GNU entries, 2000-01-01, 0644";

    /// <summary>Every entry's time: a fixed one, so a build's archive is the same as the last's.</summary>
    private static readonly DateTimeOffset Time = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private const UnixFileMode Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    /// <summary>Where the gzip header names the system it was written on, which differs between systems.</summary>
    private const int SystemByte = 9;

    /// <summary>The gzip header's "unknown" system.</summary>
    private const byte NoSystem = 255;

    /// <summary>The file beside an archive holding its SHA-256.</summary>
    public static string HashFile(string archive) => archive + ".sha256";

    /// <summary>Writes <paramref name="folder"/>'s files to <paramref name="archive"/> and its SHA-256 beside it, each whole
    /// once written; the SHA-256, in lower-case hex.</summary>
    public static async Task<string> WriteAsync(string folder, string archive)
    {
        string root = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        string[] files = [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(archive))!);
        string partial = $"{archive}.{Guid.NewGuid():N}.partial";
        try
        {
            await using (FileStream written = File.Create(partial))
            {
                await using (GZipStream zipped = new(written, CompressionLevel.SmallestSize, leaveOpen: true))
                await using (TarWriter writer = new(zipped, TarEntryFormat.Gnu, leaveOpen: true))
                {
                    foreach (string file in files)
                    {
                        await using FileStream data = File.OpenRead(Path.Combine(folder, file));
                        await writer.WriteEntryAsync(new GnuTarEntry(TarEntryType.RegularFile, $"{root}/{file}")
                        {
                            DataStream = data,
                            ModificationTime = Time,
                            AccessTime = Time,
                            ChangeTime = Time,
                            Mode = Mode,
                            Uid = 0,
                            Gid = 0,
                            UserName = string.Empty,
                            GroupName = string.Empty,
                        });
                    }
                }
                written.Position = SystemByte;
                written.WriteByte(NoSystem);
            }
            string hash;
            await using (FileStream read = File.OpenRead(partial))
            {
                hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(read));
            }
            File.Move(partial, archive, overwrite: true);
            string hashPartial = $"{HashFile(archive)}.{Guid.NewGuid():N}.partial";
            await File.WriteAllTextAsync(hashPartial, $"{hash}  {Path.GetFileName(archive)}\n");
            File.Move(hashPartial, HashFile(archive), overwrite: true);
            Console.WriteLine($"Passenger.NodePackages: {files.Length} files of {root} in {archive}, SHA-256 {hash}");
            return hash;
        }
        finally
        {
            File.Delete(partial);
        }
    }
}
