using Passenger.Core;
using Passenger.Packages;

namespace Passenger.UnitTests.Packages;

/// <summary>PackageIconFiles reads an installed package's icon from the package cache. The file is the one the manifest names,
/// inside that package's folder, and not past the icon size limit. Kept sizes and PNG or JPEG prefixes are checked here too.</summary>
public sealed class PackageIconFilesTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    private string Cache => Path.Combine(root, "cache");

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Written(string path, byte[] bytes)
    {
        string file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes);
        return file;
    }

    /// <summary>A package in the cache as a restore lays it out, its manifest naming <paramref name="icon"/> as written.</summary>
    private void Restored(string id, string version, string? icon)
    {
        string named = icon is null ? string.Empty : $"<icon>{icon}</icon>";
        Written($"cache/{id}/{version}/{id}.nuspec", System.Text.Encoding.UTF8.GetBytes(
            $"<?xml version=\"1.0\"?><package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata><id>{id}</id><version>{version}</version>{named}</metadata></package>"));
    }

    [Fact]
    public void An_installed_packages_icon_is_the_file_its_manifest_names_inside_its_own_folder_of_the_cache() => Cases.All(
        ("the file the manifest names is read, a backslash in its name a folder's, the id and version asked in any case", () =>
        {
            Restored("kit", "1.0.0-beta", @"images\icon.png");
            Written("cache/kit/1.0.0-beta/images/icon.png", [1, 2, 3]);

            Assert.Equal([1, 2, 3], PackageIconFiles.InCache(Cache, "Kit", "1.0.0-Beta"));
        }),
        ("a manifest naming no icon, a named file that is not there and a package the cache lacks give none", () =>
        {
            Restored("plain", "1.0.0", null);
            Restored("lost", "1.0.0", "icon.png");

            Assert.Null(PackageIconFiles.InCache(Cache, "plain", "1.0.0"));
            Assert.Null(PackageIconFiles.InCache(Cache, "lost", "1.0.0"));
            Assert.Null(PackageIconFiles.InCache(Cache, "absent", "1.0.0"));
        }),
        ("a name leading out of the package's folder, or a whole path, gives none though a file is there", () =>
        {
            string outside = Written("cache/secret.png", [7]);
            Restored("dotted", "1.0.0", @"..\..\secret.png");
            Restored("rooted", "1.0.0", outside);

            Assert.Null(PackageIconFiles.InCache(Cache, "dotted", "1.0.0"));
            Assert.Null(PackageIconFiles.InCache(Cache, "rooted", "1.0.0"));
        }),
        ("an id or version leading out of the cache gives none though a package is laid out there", () =>
        {
            Written("outside/1.0.0/outside.nuspec", "<package><metadata><icon>icon.png</icon></metadata></package>"u8.ToArray());
            Written("outside/1.0.0/icon.png", [7]);

            Assert.Null(PackageIconFiles.InCache(Cache, "../outside", "1.0.0"));
        }),
        ("a file of the most an icon may be is read and one a byte longer gives none", () =>
        {
            Restored("full", "1.0.0", "icon.png");
            Written("cache/full/1.0.0/icon.png", new byte[PackageIconFiles.Most]);
            Restored("vast", "1.0.0", "icon.png");
            Written("cache/vast/1.0.0/icon.png", new byte[PackageIconFiles.Most + 1]);

            Assert.Equal(PackageIconFiles.Most, PackageIconFiles.InCache(Cache, "full", "1.0.0")?.Length);
            Assert.Null(PackageIconFiles.InCache(Cache, "vast", "1.0.0"));
        }),
        ("a manifest that is no XML gives none", () =>
        {
            Written("cache/torn/1.0.0/torn.nuspec", "<package><metadata><icon>icon.png"u8.ToArray());
            Written("cache/torn/1.0.0/icon.png", [7]);

            Assert.Null(PackageIconFiles.InCache(Cache, "torn", "1.0.0"));
        }));

    [Fact]
    public void An_icon_that_is_a_link_to_a_file_outside_its_packages_folder_gives_none()
    {
        string outside = Written("elsewhere/secret.png", [7]);
        Restored("linked", "1.0.0", "icon.png");
        try
        {
            File.CreateSymbolicLink(Path.Combine(Cache, "linked", "1.0.0", "icon.png"), outside);
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Windows lets this user make no symlink: {refused.Message}");
        }

        Assert.Null(PackageIconFiles.InCache(Cache, "linked", "1.0.0"));
    }

    [Fact]
    public void An_icon_is_kept_in_its_own_shape_at_most_96_pixels_a_side_and_one_past_2048_a_side_is_not_decoded() =>
        Cases.Each<(string Kind, int Width, int Height, (int Width, int Height)? Kept)>(
        [
            ("a small icon keeps its size", 32, 16, (32, 16)),
            ("an icon of the kept side keeps its size", 96, 96, (96, 96)),
            ("NuGet's own size is made smaller", 128, 128, (96, 96)),
            ("a wide icon keeps its shape", 512, 256, (96, 48)),
            ("a tall icon keeps its shape", 100, 300, (32, 96)),
            ("a line keeps a pixel of its short side", 2048, 1, (96, 1)),
            ("the most a side may be is decoded", 2048, 2048, (96, 96)),
            ("a pixel more a side is not", 2049, 8, null),
            ("a pixel more the other side is not", 8, 2049, null),
            ("an empty picture is not", 0, 16, null),
            ("a size below nothing is not", 16, -1, null),
        ],
        row => Assert.Equal(row.Kept, PackageIconFiles.Kept(row.Width, row.Height)),
        row => row.Kind);

    [Fact]
    public void Only_bytes_beginning_as_a_PNG_or_a_JPEG_does_are_a_picture() => Cases.Each<(string Kind, byte[] Bytes, bool Picture)>(
        [
            ("a PNG", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0], true),
            ("a JPEG", [0xFF, 0xD8, 0xFF, 0xE0, 0, 0], true),
            ("a GIF", "GIF89a"u8.ToArray(), false),
            ("an SVG", "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray(), false),
            ("a PNG's signature cut short", [0x89, 0x50, 0x4E, 0x47], false),
            ("nothing", [], false),
        ],
        row => Assert.Equal(row.Picture, PackageIconFiles.IsPicture(row.Bytes)),
        row => row.Kind);
}
