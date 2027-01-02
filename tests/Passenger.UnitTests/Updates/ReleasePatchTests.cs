using System.IO.Compression;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using Passenger.Core;

namespace Passenger.UnitTests.Updates;

/// <summary>A release made of an older one and a patch is the release file for file, or there is none: whatever is damaged, missing
/// or meant ill, in the patch, its list or the install, nothing else is ever left.</summary>
public sealed class ReleasePatchTests : IDisposable
{
    private const string Older = "1.0.0", Newer = "1.0.1", System = "linux-x64";

    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);
    private readonly Random random = new(4345);

    private string Install => Path.Combine(root, "install");

    private string Release => Path.Combine(root, "release");

    private string Patch => Path.Combine(root, "patch");

    /// <summary>Where the release is made, in a folder that isn't there before.</summary>
    private string Made => Path.Combine(root, "making", "made");

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_release_made_of_an_older_one_and_its_patch_is_it_file_for_file_and_the_install_only_read()
    {
        ReleasedFiles list = Releases(System);
        string before = Written(Install);
        PatchedRelease.InFolder(Patch, list, Older, Install, Made, TestContext.Current.CancellationToken);
        Assert.Null(list.Differs(Made, TestContext.Current.CancellationToken));
        Assert.Equal(Written(Release), Written(Made));
        Assert.Equal(before, Written(Install));
        long whole = new DirectoryInfo(Release).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        Assert.True(new FileInfo(Patch).Length < whole / 4, $"The patch is {new FileInfo(Patch).Length} bytes for a release of {whole} of which little changed");
    }

    [Fact]
    public void A_patch_damaged_anywhere_makes_the_release_or_nothing()
    {
        ReleasedFiles list = Releases(System);
        byte[] patch = File.ReadAllBytes(Patch);
        string release = Written(Release);
        int refused = 0;
        void Tried(byte[] damaged, string how)
        {
            File.WriteAllBytes(Patch, damaged);
            try
            {
                PatchedRelease.InFolder(Patch, list, Older, Install, Made, TestContext.Current.CancellationToken);
            }
            catch (ReleaseRefusedException)
            {
                refused++;
                Assert.False(Path.Exists(Made), $"The patch {how} was refused, and what it had made so far left");
                return;
            }
            Assert.True(Written(Made) == release, $"The patch {how} made another release, which was taken");
        }
        for (int at = 0; at < patch.Length; at += 1 + random.Next(patch.Length / 150))
        {
            byte[] changed = [.. patch];
            changed[at] ^= (byte)(1 << random.Next(8));
            Tried(changed, $"with byte {at} changed");
        }
        for (int cut = 0; cut < 20; cut++)
        {
            int length = random.Next(patch.Length);
            Tried(patch[..length], $"cut short at {length}");
        }
        Tried([.. patch, 0], "with a byte more");
        Assert.True(refused > 100, $"Only {refused} damaged patches were refused");
    }

    [Fact]
    public void An_install_that_isnt_as_it_was_released_and_a_patch_of_another_are_refused()
    {
        ReleasedFiles list = Releases(System);
        (string What, Action Change, string From, ReleasedFiles List, bool OfInstall)[] cases =
        [
            ("a changed file's older one edited", () => File.AppendAllText(Path.Combine(Install, "app/changed.bin"), "x"), Older, list, true),
            ("a byte of it changed", () => Flip(Path.Combine(Install, "app/changed.bin")), Older, list, true),
            ("an unchanged file edited", () => Flip(Path.Combine(Install, "app/same.bin")), Older, list, true),
            ("an unchanged file gone", () => File.Delete(Path.Combine(Install, "app/same.bin")), Older, list, true),
            ("a file moved since edited", () => Flip(Path.Combine(Install, "app/moved.bin")), Older, list, true),
            ("a patch from another version", () => { }, "0.9.9", list, false),
            ("a list of another version", () => { }, Older, ReleasedFiles.Of(Release, "1.0.2", System), false),
            ("a list of another system", () => { }, Older, ReleasedFiles.Of(Release, Newer, "linux-arm64"), false),
        ];
        foreach ((string what, Action change, string from, ReleasedFiles of, bool ofInstall) in cases)
        {
            Filled();
            change();
            Assert.True(Record.Exception(() => PatchedRelease.InFolder(Patch, of, from, Install, Made, TestContext.Current.CancellationToken)) is ReleaseRefusedException refused && refused.OfInstall == ofInstall, $"With {what} the patch was taken, or what was at fault mistaken");
            Assert.False(Path.Exists(Made), $"With {what} something was left");
        }
    }

    [Fact]
    public void A_disk_that_fails_as_a_release_is_made_is_told_from_a_patch_that_does_not_do()
    {
        ReleasedFiles list = Releases(System);
        int tried = 0;
        foreach (ReleasedFile full in list.Files.Where(f => f.Size > 0))
        {
            tried++;
            using FileStream patch = File.OpenRead(Patch);
            Assert.IsType<IOException>(Record.Exception(() => ReleasePatch.Apply(patch, list, Older, path => Path.Combine(Install, path), file => new Filling(file == full), null, TestContext.Current.CancellationToken)));
        }
        Assert.True(tried > 3, "Too few files were written for this to show anything");
    }

    [Fact]
    public void A_package_for_Windows_made_of_an_installs_current_folder_holds_the_release_entry_for_entry()
    {
        ReleasedFiles list = Releases("win-x64");
        string current = Path.Combine(root, "current"), package = Path.Combine(root, "package.nupkg");
        Directory.Move(Path.Combine(Install, "lib", "app"), current);
        Directory.Delete(Install, recursive: true);
        PatchedRelease.AsPackage(Patch, list, Older, current, package, TestContext.Current.CancellationToken);
        Assert.Null(PatchedRelease.DiffersPacked(package, list, TestContext.Current.CancellationToken));
        string unpacked = Path.Combine(root, "unpacked");
        ZipFile.ExtractToDirectory(package, unpacked);
        Assert.Equal(Written(Release), Written(unpacked));
        using (ZipArchive more = ZipFile.Open(package, ZipArchiveMode.Update))
        {
            more.CreateEntry("lib/app/more.dll");
        }
        Assert.NotNull(PatchedRelease.DiffersPacked(package, list, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_folder_is_the_release_only_where_nothing_in_it_is_other()
    {
        ReleasedFiles list = Releases(System);
        (string What, Action<string> Change)[] cases =
        [
            ("a file more", f => File.WriteAllText(Path.Combine(f, "app/more.txt"), "more")), ("a folder more", f => Directory.CreateDirectory(Path.Combine(f, "more"))),
            ("a file missing", f => File.Delete(Path.Combine(f, "app/empty.txt"))), ("a byte changed", f => Flip(Path.Combine(f, "app/same.bin"))),
            ("a file longer", f => File.AppendAllText(Path.Combine(f, "app/same.bin"), " ")),
            .. OperatingSystem.IsWindows() ? [] : ((string, Action<string>)[])
            [
                ("another mode", f => MadeToRun(Path.Combine(f, "app/same.bin"))),
                ("a link in a file's place", f => { File.Move(Path.Combine(f, "app/same.bin"), Path.Combine(root, "elsewhere")); File.CreateSymbolicLink(Path.Combine(f, "app/same.bin"), Path.Combine(root, "elsewhere")); }),
                ("a link to a folder", f => Directory.CreateSymbolicLink(Path.Combine(f, "link"), root)),
            ],
        ];
        foreach ((string what, Action<string> change) in cases)
        {
            PatchedRelease.InFolder(Patch, list, Older, Install, Made, TestContext.Current.CancellationToken);
            change(Made);
            Assert.True(list.Differs(Made, TestContext.Current.CancellationToken) is not null, $"A folder with {what} is taken for the release");
            Directory.Delete(Made, recursive: true);
        }
    }

    private static void MadeToRun(string file)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void A_list_that_names_what_no_release_holds_is_refused()
    {
        ReleasedFiles list = Releases(System);
        byte[] json = list.ToJson();
        Assert.Equal(list.Files.Select(f => (f.Path, f.Size, f.Sha256, f.Mode)), ReleasedFiles.Read(json, Newer, System).Files.Select(f => (f.Path, f.Size, f.Sha256, f.Mode)));
        foreach (string path in (string[])["../out", "/etc/passwd", "app/../../out", "app//x", "app/", "./x", "C:\\x", "C:/x", "a\\b", "x:stream", "CON", "app/nul.txt", "app/com1", "x.", "x ", "", "a\0b", "é", new string('a', 500)])
        {
            Assert.True(ReleasedFiles.WhyNotPath(path) is not null, $"'{path}' is taken for a path of a release's file");
            Refused($"the path '{path}'", o => o["files"]![0]!["path"] = path);
        }
        Assert.Null(ReleasedFiles.WhyNotPath("lib/app/[Content_Types].xml"));
        Refused("a file twice", o => o["files"]!.AsArray().Add(o["files"]![0]!.DeepClone()));
        Refused("a file twice but for its case", o => { JsonNode again = o["files"]![0]!.DeepClone(); again["path"] = "app/CHANGED.bin"; o["files"]!.AsArray().Insert(0, again); });
        Refused("a file in a file", o => { JsonNode below = o["files"]![0]!.DeepClone(); below["path"] = (string)o["files"]![0]!["path"]! + "/below"; o["files"]!.AsArray().Insert(1, below); });
        Refused("a size below nothing", o => o["files"]![0]!["size"] = -1);
        Refused("a file of two gigabytes", o => o["files"]![0]!["size"] = 2L << 30);
        Refused("no SHA-256", o => o["files"]![0]!.AsObject().Remove("sha256"));
        Refused("a SHA-256 that is none", o => o["files"]![0]!["sha256"] = new string('g', 64));
        Refused("no mode", o => o["files"]![0]!.AsObject().Remove("mode"));
        Refused("a set-user-id mode", o => o["files"]![0]!["mode"] = "4755");
        Refused("an attribute of no signature", o => o["files"]![0]!["attributes"] = new JsonArray(new JsonObject { ["name"] = "com.apple.quarantine", ["size"] = 1, ["sha256"] = new string('0', 64) }));
        Refused("another format", o => o["format"] = 2);
        Refused("no files", o => o["files"] = new JsonArray());
        Assert.Throws<ReleaseRefusedException>(() => ReleasedFiles.Read(json, "1.0.2", System));
        Assert.Throws<ReleaseRefusedException>(() => ReleasedFiles.Read(json, Newer, "win-x64"));
        Assert.Throws<ReleaseRefusedException>(() => ReleasedFiles.Read("nonsense"u8, Newer, System));

        void Refused(string what, Action<JsonNode> change)
        {
            JsonNode changed = JsonNode.Parse(json)!;
            change(changed);
            Assert.True(Record.Exception(() => ReleasedFiles.Read(Encoding.UTF8.GetBytes(changed.ToJsonString()), Newer, System)) is ReleaseRefusedException, $"A list with {what} was taken");
        }
    }

    [Fact]
    [SupportedOSPlatform("macos")]
    public void A_Macs_signatures_kept_beside_its_files_come_with_the_patch_and_count()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS keeps a signature in a file's extended attributes");
        Filled();
        Sign(Install, "older");
        Sign(Release, "newer");
        ReleasedFiles list = Listed("osx-arm64");
        Assert.Contains(list.Files, f => f.Attributes.Count == 2);
        PatchedRelease.InFolder(Patch, list, Older, Install, Made, TestContext.Current.CancellationToken);
        Assert.Null(list.Differs(Made, TestContext.Current.CancellationToken));
        Assert.Equal("newer same.bin", Encoding.UTF8.GetString(Libc.Attribute(Path.Combine(Made, "app/same.bin"), "com.apple.cs.CodeSignature")));
        Libc.SetAttribute(Path.Combine(Made, "app/same.bin"), "com.apple.cs.CodeSignature", "other"u8);
        Assert.NotNull(list.Differs(Made, TestContext.Current.CancellationToken));

        static void Sign(string folder, string with)
        {
            foreach (string file in (string[])["app/same.bin", "app/changed.bin", "app/new.txt"])
            {
                string path = Path.Combine(folder, file);
                if (OperatingSystem.IsMacOS() && File.Exists(path))
                {
                    Libc.SetAttribute(path, "com.apple.cs.CodeSignature", Encoding.UTF8.GetBytes($"{with} {Path.GetFileName(file)}"));
                    Libc.SetAttribute(path, "com.apple.cs.CodeDirectory", "the same"u8);
                }
            }
        }
    }

    /// <summary>The two releases written and the patch between them made: the newer one's list.</summary>
    private ReleasedFiles Releases(string system)
    {
        Filled(system == "win-x64" ? "lib/app" : "app");
        return Listed(system);
    }

    private ReleasedFiles Listed(string system)
    {
        ReleasedFiles list = ReleasedFiles.Of(Release, Newer, system);
        using FileStream into = File.Create(Patch);
        ReleasePatch.Make(into, list, Release, ReleasedFiles.Of(Install, Older, system), Install, Directory.CreateDirectory(Path.Combine(root, "work")).FullName, 2, TestContext.Current.CancellationToken);
        return list;
    }

    /// <summary>An older release in the install's folder and a newer one: a file changed a little, one the same, one moved, one gone,
    /// one new, one empty, and one that is a package's own.</summary>
    private void Filled(string app = "app")
    {
        Random same = new(4345);
        byte[] changed = Bytes(60_000), steady = Bytes(90_000), moved = Bytes(20_000);
        byte[] after = [.. changed[..20_000], .. Encoding.UTF8.GetBytes("a little more"), .. changed[20_000..]];
        after[100] ^= 1;
        Write(Install, [($"{app}/changed.bin", changed), ($"{app}/same.bin", steady), ($"{app}/moved.bin", moved), ($"{app}/gone.txt", Bytes(50)), ("top.xml", Bytes(80))]);
        Write(Release, [($"{app}/changed.bin", after), ($"{app}/same.bin", steady), ($"{app}/below/moved.bin", moved), ($"{app}/new.txt", Bytes(300)), ($"{app}/empty.txt", []), ("top.xml", Bytes(90))]);

        byte[] Bytes(int length)
        {
            byte[] bytes = new byte[length];
            same.NextBytes(bytes);
            return bytes;
        }

        static void Write(string folder, (string Path, byte[] Bytes)[] files)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
            foreach ((string path, byte[] bytes) in files)
            {
                string file = Path.Combine(folder, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, bytes);
            }
        }
    }

    private static void Flip(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        bytes[bytes.Length / 2] ^= 1;
        File.WriteAllBytes(file, bytes);
    }

    /// <summary>A folder's files with what each holds, to compare one folder with another by nothing of Passenger's.</summary>
    private static string Written(string folder) => string.Join('\n', Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Select(f => $"{Path.GetRelativePath(folder, f).Replace('\\', '/')} {Convert.ToHexString(global::System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))}").Order(StringComparer.Ordinal));

    /// <summary>A file on a disk, one with no room left where <paramref name="full"/>.</summary>
    private sealed class Filling(bool full) : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer) => Write();

        public override void Write(byte[] buffer, int offset, int count) => Write();

        private void Write()
        {
            if (full)
            {
                throw new IOException("No space left on device");
            }
        }
    }
}
