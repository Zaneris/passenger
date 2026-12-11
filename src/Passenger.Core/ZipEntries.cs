using System.IO.Compression;

namespace Passenger.Core;

/// <summary>A zip from outside Passenger (a workbook, a package, an extension, Godot's export templates) read entry by entry,
/// each unpacked never past the most its reader takes (<see cref="ZipEntry.Open"/>). Its entries are listed as it is read,
/// from the zip's directory, which unpacks nothing. Not for more than one thread at once.</summary>
public sealed class ZipEntries : IDisposable
{
    /// <summary>The most a file describing a package's contents unpacks to as it is read from it (a package's .nuspec, a
    /// template's template.json and its words, a Node package's package.json, the version file of Godot's templates): 16 MB,
    /// where the largest any real package carries is a few hundred kilobytes.</summary>
    public const long MostManifest = 16L << 20;

    private readonly ZipArchive zip;

    private ZipEntries(ZipArchive zip)
    {
        this.zip = zip;
        Entries = [.. zip.Entries.Select(e => new ZipEntry(e))];
    }

    /// <summary>Every entry, in the zip's order.</summary>
    public IReadOnlyList<ZipEntry> Entries { get; }

    /// <summary>The zip <paramref name="stream"/> holds, which it disposes with itself, or at once where it is no zip
    /// (<see cref="InvalidDataException"/>).</summary>
    public static ZipEntries Read(Stream stream)
    {
        try
        {
            return new ZipEntries(new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false));
        }
        catch (Exception unread) when (unread is InvalidDataException or IOException)
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>The zip file at <paramref name="path"/>, read as <see cref="Read"/> reads one, others reading it meanwhile.</summary>
    public static ZipEntries Open(string path) => Read(File.OpenRead(path));

    /// <summary>The entry whose path inside the zip is <paramref name="path"/> as written, or null.</summary>
    public ZipEntry? Entry(string path) => zip.GetEntry(path) is { } entry ? new ZipEntry(entry) : null;

    public void Dispose() => zip.Dispose();
}

/// <summary>An entry of a zip from outside Passenger, its path and the size its zip says it unpacks to, read only held to the
/// most its reader takes.</summary>
public sealed class ZipEntry
{
    private readonly ZipArchiveEntry entry;

    internal ZipEntry(ZipArchiveEntry entry) => this.entry = entry;

    /// <summary>Its path inside the zip, as written.</summary>
    public string Path => entry.FullName;

    /// <summary>The last part of its path.</summary>
    public string Name => entry.Name;

    /// <summary>What its zip says it unpacks to.</summary>
    public long Length => entry.Length;

    /// <summary>Its bytes unpacked as they are read, never past <paramref name="most"/>: refused unopened where its zip says it
    /// unpacks to more, and the read that would pass it throwing, either a <see cref="PastMostException"/> naming its path.</summary>
    public Stream Open(long most) => entry.Length > most
        ? throw new PastMostException(Words.Verbatim(entry.FullName), most)
        : Streams.Holding(entry.Open(), most, Words.Verbatim(entry.FullName));

    /// <summary>Its bytes, read whole as <see cref="Open"/> reads them.</summary>
    public byte[] Bytes(long most)
    {
        using Stream stream = Open(most);
        using MemoryStream read = new();
        stream.CopyTo(read);
        return read.ToArray();
    }

    /// <summary>Its text, as UTF-8 unless a byte order mark says otherwise, read as <see cref="Open"/> reads it.</summary>
    public string Text(long most)
    {
        using StreamReader reader = new(Open(most));
        return reader.ReadToEnd();
    }
}
