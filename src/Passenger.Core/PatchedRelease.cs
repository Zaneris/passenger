using System.IO.Compression;
using System.Runtime.Versioning;

namespace Passenger.Core;

/// <summary>A release put together from a patch and the older release installed, in a folder or a Windows package of its own, then
/// read back from the disk and held to the release's list file for file: only one that is the release throughout is left, and
/// nothing is where it can't be had (<see cref="ReleaseRefusedException"/>, or what the disk says). The install is only read.</summary>
public static class PatchedRelease
{
    /// <summary>The release's files in <paramref name="folder"/>, which is made anew, from those in <paramref name="install"/>.</summary>
    public static void InFolder(string patch, ReleasedFiles release, string from, string install, string folder, CancellationToken cancel)
    {
        Made(folder, () =>
        {
            Directory.CreateDirectory(folder);
            using (FileStream read = File.OpenRead(patch))
            {
                ReleasePatch.Apply(read, release, from, path => Path.Combine(install, path), file => Opened(folder, file),
                    OperatingSystem.IsMacOS() ? Signing(folder) : null, cancel);
            }
            if (!OperatingSystem.IsWindows())
            {
                foreach (ReleasedFile file in release.Files.Where(f => f.Mode != 0))
                {
                    File.SetUnixFileMode(Path.Combine(folder, file.Path), (UnixFileMode)file.Mode);
                }
            }
            return release.Differs(folder, cancel);
        });
    }

    /// <summary>The release's package for Velopack at <paramref name="package"/>, its files uncompressed, from those an install has in
    /// its current folder <paramref name="install"/>.</summary>
    public static void AsPackage(string patch, ReleasedFiles release, string from, string install, string package, CancellationToken cancel)
    {
        Made(package, () =>
        {
            using (FileStream read = File.OpenRead(patch))
            using (ZipArchive zip = new(new FileStream(package, FileMode.CreateNew), ZipArchiveMode.Create))
            {
                ReleasePatch.Apply(read, release, from, path => path.StartsWith(ReleasePatch.WindowsApp, StringComparison.Ordinal) ? Path.Combine(install, path[ReleasePatch.WindowsApp.Length..]) : null,
                    file => zip.CreateEntry(file.Path, CompressionLevel.NoCompression).Open(), sign: null, cancel);
            }
            return DiffersPacked(package, release, cancel);
        });
    }

    /// <summary>How a package is other than the release's files, null where it is them (<see cref="ReleasedFiles.Differs(ZipEntries, CancellationToken)"/>);
    /// what is no package at all said too.</summary>
    public static string? DiffersPacked(string package, ReleasedFiles release, CancellationToken cancel)
    {
        try
        {
            using ZipEntries zip = ZipEntries.Open(package);
            return release.Differs(zip, cancel);
        }
        catch (Exception unread) when (unread is InvalidDataException or PastMostException)
        {
            return unread.Message;
        }
    }

    private static void Made(string place, Func<string?> make)
    {
        Remove(place);
        bool whole = false;
        try
        {
            if (make() is { } other)
            {
                throw new ReleaseRefusedException($"what the patch made is not the release: {other}");
            }
            whole = true;
        }
        finally
        {
            if (!whole)
            {
                Remove(place);
            }
        }
    }

    private static void Remove(string place)
    {
        if (Directory.Exists(place))
        {
            Directory.Delete(place, recursive: true);
        }
        // Asked first, as File.Delete throws where the folder it is to be in isn't there yet.
        else if (File.Exists(place))
        {
            File.Delete(place);
        }
    }

    /// <summary>Gives each file made its signature's attributes.</summary>
    [SupportedOSPlatform("macos")]
    private static Action<ReleasedFile, ReleasedAttribute, byte[]> Signing(string folder) =>
        (file, attribute, value) => Libc.SetAttribute(Path.Combine(folder, file.Path), attribute.Name, value);

    private static FileStream Opened(string folder, ReleasedFile file)
    {
        string path = Path.Combine(folder, file.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }
}
