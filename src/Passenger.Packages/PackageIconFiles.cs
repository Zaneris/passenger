using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A package icon file. The manifest names the file in <c>icon</c>. The package author packed the file, so the bytes
/// are untrusted. The read stops at <see cref="Most"/>. The bytes count as a picture only when <see cref="IsPicture"/> returns true.</summary>
public static class PackageIconFiles
{
    /// <summary>The most bytes an icon file is read to. The limit is 1 megabyte, which is the most NuGet allows for a package icon.</summary>
    public const int Most = 1 << 20;

    /// <summary>The most pixels on one side of an icon that is decoded. NuGet asks for 128 pixels. Decode memory grows with both sides.</summary>
    public const int MostSide = 2048;

    /// <summary>The most pixels on one side of a decoded icon that is kept. The largest shown size is 32 pixels, on a display scaled by 3.</summary>
    public const int KeptSide = 96;

    private static ReadOnlySpan<byte> Png => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> Jpeg => [0xFF, 0xD8, 0xFF];

    /// <summary>Whether a file begins as a PNG or a JPEG. Those are the two kinds NuGet allows for an icon.</summary>
    public static bool IsPicture(ReadOnlySpan<byte> file) => file.StartsWith(Png) || file.StartsWith(Jpeg);

    /// <summary>The size a picture is kept at. The shape stays the same. The picture is not enlarged, and each side is at most
    /// <see cref="KeptSide"/>. Null when the picture has no pixels or a side is over <see cref="MostSide"/>, because that picture
    /// is not decoded.</summary>
    public static (int Width, int Height)? Kept(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > MostSide || height > MostSide)
        {
            return null;
        }
        int longer = Math.Max(width, height);
        return longer <= KeptSide ? (width, height) : (Math.Max(1, ((width * KeptSide) + (longer / 2)) / longer), Math.Max(1, ((height * KeptSide) + (longer / 2)) / longer));
    }

    /// <summary>The icon path in a manifest's metadata. Folders in the path are separated by "/". Null when the manifest names no icon.</summary>
    public static string? NamedBy(XElement metadata) =>
        metadata.Elements().FirstOrDefault(e => e.Name.LocalName == "icon")?.Value.Trim() is { Length: > 0 } named ? named.Replace('\\', '/') : null;

    /// <summary>An installed version's icon from a package cache, in the layout a restore writes. The file is the one the manifest names.
    /// The package folder must be inside the cache. The file must be inside that folder, including through a link. Null when there
    /// is no file, or when the file is past <see cref="Most"/>.</summary>
    public static byte[]? InCache(string cache, string id, string version)
    {
        try
        {
            string lower = id.ToLowerInvariant();
            string folder = PathNames.Canonical(Path.Combine(cache, lower, version.ToLowerInvariant()));
            string manifest = Path.Combine(folder, $"{lower}.nuspec");
            if (!PathNames.IsUnder(folder, PathNames.Canonical(cache)) || !File.Exists(manifest) || new FileInfo(manifest).Length > ZipEntries.MostManifest)
            {
                return null;
            }
            using XmlReader reader = XmlReader.Create(manifest, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            if (XDocument.Load(reader).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "metadata") is not { } metadata || NamedBy(metadata) is not { } named || Path.IsPathRooted(named))
            {
                return null;
            }
            string file = PathNames.Canonical(Path.Combine(folder, named));
            if (!PathNames.IsUnder(file, folder) || !File.Exists(file))
            {
                return null;
            }
            using FileStream stream = File.OpenRead(file);
            return stream.Length > Most ? null : Streams.Bounded(stream, Most);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or XmlException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
