using System.Text.RegularExpressions;
using Passenger.WindowsForms;

namespace Passenger.UnitTests.Forms;

/// <summary>How a Windows Forms app's paths, written for Windows, are read on macOS and Linux: their text as Windows' own Path reads it,
/// held to that on Windows over random texts, and where each is on this system, over a disk of the test's own.</summary>
public sealed partial class WindowsPathTests
{
    [GeneratedRegex(@"[\\/]+")]
    private static partial Regex SeparatorRun();

    /// <summary>On Windows .NET itself answers, so the rows are Windows' own wherever they hold.</summary>
    [Fact]
    public void A_path_is_made_whole_by_a_folder_as_on_Windows() => Cases.Each<(string Path, string Folder, string Whole)>(
        [
            ("", @"C:\Data", @"C:\Data"), ("", @"C:\Data\", @"C:\Data\"), ("", @"C:\Data\..\other", @"C:\Data\..\other"), ("  ", @"C:\Data", @"C:\Data"), ("", @"\\server\share\in", @"\\server\share\in"),
            ("a.txt", @"C:\Data", @"C:\Data\a.txt"), (@"..\a.txt", @"C:\Data\in\", @"C:\Data\a.txt"), ("in/a.txt", @"C:\Data", @"C:\Data\in\a.txt"), (".", @"C:\Data", @"C:\Data"),
            (@"\a.txt", @"D:\Data", @"D:\a.txt"), (@"D:\a\.\b", @"C:\Data", @"D:\a\b"), ("C:a.txt", @"C:\Data", @"C:\Data\a.txt"), ("D:a.txt", @"C:\Data", @"D:\a.txt"), ("c:", @"C:\Data", @"C:\Data"),
        ],
        row => Assert.Equal(row.Whole, Paths.GetFullPath(row.Path, row.Folder)), row => $"'{row.Path}' in {row.Folder}");

    /// <summary>On Windows .NET itself answers these too.</summary>
    [Fact]
    public void A_path_is_reached_from_a_folder_as_on_Windows() => Cases.Each<(string Folder, string Path, string Reached)>(
        [
            (@"C:\App", @"C:\App\Images\a.png", @"Images\a.png"), (@"C:\App", @"D:\Pics\a.png", @"D:\Pics\a.png"), (@"C:\App", @"C:\app\a.txt", "a.txt"), (@"C:\App\", @"C:\App", "."),
            (@"C:\App\bin\x", @"C:\App\Data\", @"..\..\Data\"), (@"C:\App\bin", @"C:\App\", ".."), (@"C:\Application", @"C:\App\a", @"..\App\a"), (@"C:\", @"C:\a", "a"), (@"C:\a\..\b", @"C:/b/./c", "c"),
            (@"C:\Users\someone\Documents", @"C:\Data\a.txt", @"..\..\..\Data\a.txt"), (@"C:\Data", @"C:\Users\someone\a.txt", @"..\Users\someone\a.txt"),
            (@"\\server\share\in", @"\\server\share\out\a", @"..\out\a"), (@"\\server\share", @"\\server\other\a", @"\\server\other\a"), (@"C:\App", @"\\server\share\a", @"\\server\share\a"),
        ],
        row => Assert.Equal(row.Reached, Paths.GetRelativePath(row.Folder, row.Path)), row => $"{row.Path} from {row.Folder}");

    [Fact]
    public void A_folder_that_is_no_whole_path_is_refused() => Cases.Each<string>(["Data", @"Data\in", "C:Data", @"\Data"], folder => Assert.Throws<ArgumentException>(() => Paths.GetFullPath("", folder)), folder => folder);

    [Fact]
    public void A_paths_text_reads_as_Windows_reads_it()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows' own Path is there on Windows alone; what it answers is in the rows of the test beside this");
        const int Texts = 20_000;
        string[] parts = [@"\", "/", @"\\", "C:", "z:", "a", "data", ".", "..", ".txt", "b.tar.gz", "x y", "", "é"];
        Random random = new(3592);
        SortedSet<string> unlike = [];
        for (int i = 0; i < Texts; i++)
        {
            string path = string.Concat(Enumerable.Range(0, random.Next(1, 7)).Select(_ => parts[random.Next(parts.Length)]));
            string next = string.Concat(Enumerable.Range(0, random.Next(0, 4)).Select(_ => parts[random.Next(parts.Length)]));
            // Two slashes begin a network path on Windows alone: here they are this system's root.
            if (path.StartsWith("//", StringComparison.Ordinal) || path.StartsWith(@"/\", StringComparison.Ordinal) || path.StartsWith(@"\/", StringComparison.Ordinal))
            {
                continue;
            }
            Same(Path.GetFileName(path), WindowsPath.GetFileName(path).ToString(), nameof(Path.GetFileName), path);
            Same(Path.GetFileNameWithoutExtension(path), WindowsPath.GetFileNameWithoutExtension(path).ToString(), nameof(Path.GetFileNameWithoutExtension), path);
            Same(Path.GetExtension(path), WindowsPath.GetExtension(path).ToString(), nameof(Path.GetExtension), path);
            Same(Path.ChangeExtension(path, "bak"), WindowsPath.ChangeExtension(path, "bak"), nameof(Path.ChangeExtension), path);
            Same(Path.GetDirectoryName(path), WindowsPath.GetDirectoryName(path), nameof(Path.GetDirectoryName), path);
            Same(Path.GetPathRoot(path), WindowsPath.GetPathRoot(path), nameof(Path.GetPathRoot), path);
            Same($"{Path.IsPathRooted(path)}", $"{WindowsPath.IsPathRooted(path)}", nameof(Path.IsPathRooted), path);
            Same(Path.Combine(path, next), WindowsPath.Joined([path, next], takesRoots: true), nameof(Path.Combine), $"{path}\" and \"{next}");
            Same(Path.Join(path, next), WindowsPath.Joined([path, next], takesRoots: false), nameof(Path.Join), $"{path}\" and \"{next}");
            if (path.StartsWith(@"C:\", StringComparison.Ordinal) && !path.EndsWith('.') && !path.Contains(@".\", StringComparison.Ordinal) && !path.Contains("./", StringComparison.Ordinal))
            {
                Same(Path.GetFullPath(path), WindowsPath.FromRoot(path), nameof(Path.GetFullPath), path);
                string folder = $@"C:\{next.Replace(":", string.Empty, StringComparison.Ordinal)}";
                Same(Path.GetRelativePath(folder, path), WindowsPath.Relative(Path.GetFullPath(folder), Path.GetFullPath(path)), nameof(Path.GetRelativePath), $"{path}\" from \"{folder}");
            }
        }
        Assert.True(unlike.Count == 0, $"{unlike.Count} texts are read otherwise than by Windows:\n{string.Join('\n', unlike.OrderBy(each => each.Length).Take(40))}");
        Assert.Equal(Path.GetInvalidFileNameChars().Order(), WindowsPath.InvalidInNames.Order());
        Assert.Equal(Path.GetInvalidPathChars().Order(), WindowsPath.InvalidInPaths.Order());

        void Same(string? windows, string? ours, string member, string path)
        {
            if (Plain(windows) != Plain(ours))
            {
                unlike.Add($"{member} of \"{path}\" is \"{windows}\" on Windows, and \"{ours}\" here");
            }
        }

        // Windows writes a folder's separators anew, each as one backslash, where ours are the text's own.
        static string? Plain(string? path) => path is null ? null : path[..Math.Min(1, path.Length)].Replace('/', '\\') + SeparatorRun().Replace(path[Math.Min(1, path.Length)..], @"\");
    }

    [Fact]
    public void A_paths_text_is_parted_as_an_app_written_for_Windows_expects() => Cases.Each<(string Path, string Name, string? Folder, bool Rooted)>(
    [
        (@"Images\logo.png", "logo.png", "Images", false),
        (@"C:\Data\a.txt", "a.txt", @"C:\Data", true),
        (@"C:\a.txt", "a.txt", @"C:\", true),
        ("C:a.txt", "a.txt", "C:", true),
        (@"C:\", "", null, true),
        (@"\\server\share\a", "a", @"\\server\share", true),
        (@"\\server\share", "", null, true),
        (@"\\?\C:\a", "a", @"\\?\C:\", true),
        (@"/home/ann/app\data\a.txt", "a.txt", @"/home/ann/app\data", true),
        ("/home/ann/a.txt", "a.txt", "/home/ann", true),
        ("a.txt", "a.txt", "", false),
    ], row =>
    {
        Assert.Equal(row.Name, WindowsPath.GetFileName(row.Path).ToString());
        Assert.Equal(row.Folder, WindowsPath.GetDirectoryName(row.Path));
        Assert.Equal(row.Rooted, WindowsPath.IsPathRooted(row.Path));
    });

    /// <summary>A disk that tells letter case apart, as Linux's does: what is on it, and how often a folder of it was read.</summary>
    private sealed class Disk(params string[] files)
    {
        private readonly HashSet<string> there = [.. files.SelectMany(Above), "/", "."];

        public int Reads { get; private set; }

        private static IEnumerable<string> Above(string file)
        {
            for (string at = file; at.Length > 0; at = at.LastIndexOf('/') is > 0 and int above ? at[..above] : string.Empty)
            {
                yield return at;
            }
        }

        public PathPlaces Places() => new()
        {
            Drives = "/home/ann/.local/share/Shop",
            DrivesFollowed = "/var/home/ann/.local/share/Shop",
            Home = "/home/ann",
            Roaming = "/home/ann/.config",
            Local = "/home/ann/.local/share",
            Temporary = "/tmp/",
            Exists = there.Contains,
            Alike = (folder, wanted) =>
            {
                Reads++;
                string below = folder == "." ? string.Empty : folder.TrimEnd('/') + "/";
                return there.Where(each => each.StartsWith(below, StringComparison.Ordinal) && (below.Length > 0 || each[0] is not ('/' or '.'))).Select(each => each[below.Length..].Split('/')[0])
                    .Where(name => name.Equals(wanted, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).FirstOrDefault();
            },
        };
    }

    [Fact]
    public void A_path_written_for_Windows_is_found_where_it_is_here() => Cases.Each<(string Written, string Here)>(
    [
        // Parted by a backslash, from the folder worked in and from one the system named.
        (@"Images\logo.png", "Images/logo.png"),
        (@"/opt/shop\data.txt", "/opt/shop/data.txt"),
        (@".\Images\..\new.txt", "./Images/../new.txt"),
        // In another letter case than the file has, each part by itself, and as written from the first that is nowhere.
        (@"images\LOGO.PNG", "Images/logo.png"),
        ("images/Logo.png", "Images/logo.png"),
        ("/OPT/Shop/Data.TXT", "/opt/shop/data.txt"),
        (@"images\New\a.txt", "Images/New/a.txt"),
        // A drive is a folder of the app's own, whatever its letter's case; one with no letter is C.
        (@"C:\Data\a.txt", "/home/ann/.local/share/Shop/Drive C/Data/a.txt"),
        (@"c:/data/A.txt", "/home/ann/.local/share/Shop/Drive C/Data/a.txt"),
        (@"\Data\a.txt", "/home/ann/.local/share/Shop/Drive C/Data/a.txt"),
        (@"C:\Data\..\..\Data\.\a.txt", "/home/ann/.local/share/Shop/Drive C/Data/a.txt"),
        (@"\\?\C:\Data\a.txt", "/home/ann/.local/share/Shop/Drive C/Data/a.txt"),
        (@"D:\", "/home/ann/.local/share/Shop/Drive D"),
        ("C:", "/home/ann/.local/share/Shop/Drive C"),
        (@"C:Images\logo.png", "Images/logo.png"),
        // A person's own folder there is theirs here, whoever wrote the path.
        (@"C:\Users\Bob\Documents\list.csv", "/home/ann/Documents/list.csv"),
        (@"C:\Users\Bob", "/home/ann"),
        (@"C:\Users\Bob\AppData\Roaming\Shop\s.xml", "/home/ann/.config/Shop/s.xml"),
        (@"C:\Users\Bob\AppData\Local\Shop\s.xml", "/home/ann/.local/share/Shop/s.xml"),
        (@"C:\Users\Bob\AppData\Local\Temp\t.tmp", "/tmp/t.tmp"),
        (@"C:\Users\Public\a.txt", "/home/ann/.local/share/Shop/Drive C/Users/Public/a.txt"),
        // A folder's last separator stays.
        (@"C:\Data\", "/home/ann/.local/share/Shop/Drive C/Data/"),
        // This system's own are themselves, a name with a backslash or a colon in it too.
        ("/opt/shop/data.txt", "/opt/shop/data.txt"),
        (@"/opt/shop/odd\name", @"/opt/shop/odd\name"),
        ("/", "/"),
        ("", ""),
        ("new.txt", "new.txt"),
        // Another computer's folder is none of this one's.
        (@"\\server\share\a.txt", "//server/share/a.txt"),
    ], row =>
    {
        PathPlaces places = new Disk("Images/logo.png", "/opt/shop/data.txt", @"/opt/shop/odd\name", "/home/ann/.local/share/Shop/Drive C/Data/a.txt", "/tmp").Places();
        string here = places.Of(row.Written);
        Assert.True(here == row.Here, $"\"{row.Written}\" is taken for \"{here}\", not \"{row.Here}\"");
    });

    /// <summary>Two files whose names differ in letter case alone, which only such a disk holds, are each found by its own.</summary>
    [Fact]
    public void A_file_there_as_written_is_never_taken_for_another_and_costs_no_reading_of_its_folder()
    {
        Disk disk = new("/data/a.txt", "/data/A.txt");
        PathPlaces places = disk.Places();
        Assert.Equal("/data/a.txt", places.Of("/data/a.txt"));
        Assert.Equal("/data/A.txt", places.Of(@"/data\A.txt"));
        Assert.True(disk.Reads == 0, $"A file that is there as it is written had {disk.Reads} folders read for it");
    }

    /// <summary>What an app shows a person of a file on a drive is what it was given, to be written again, and it leads where that does.</summary>
    [Fact]
    public void A_path_on_a_drive_is_shown_by_it_and_leads_back() => Cases.Each<(string Here, string Shown)>(
    [
        ("/home/ann/.local/share/Shop/Drive C/Data/a.txt", @"C:\Data\a.txt"),
        ("/home/ann/.local/share/Shop/Drive D", @"D:\"),
        ("/home/ann/.local/share/Shop/Drive C/", @"C:\"),
        ("/home/ann/.local/share/Shop/Drive Case/a.txt", "/home/ann/.local/share/Shop/Drive Case/a.txt"),
        ("/home/ann/.local/share/Shop/s.xml", "/home/ann/.local/share/Shop/s.xml"),
        ("/home/ann/Documents/list.csv", "/home/ann/Documents/list.csv"),
    ], row =>
    {
        PathPlaces places = new Disk("/home/ann/.local/share/Shop/Drive C/Data/a.txt").Places();
        Assert.Equal(row.Shown, places.Shown(row.Here));
        Assert.Equal(row.Here.TrimEnd('/'), places.Of(places.Shown(row.Here)).TrimEnd('/'));
        // The folder worked in is told with its links followed.
        Assert.Equal(row.Shown.Replace("/home/ann/", "/var/home/ann/", StringComparison.Ordinal), places.Shown($"/var{row.Here}"));
    });

    /// <summary>A real folder's names, kept while they hold: a file made, renamed or gone after is told of at once, and of two alike the
    /// same one is always taken.</summary>
    [Fact]
    public void A_folders_names_are_kept_only_while_they_hold()
    {
        string folder = Directory.CreateTempSubdirectory("folder-names-").FullName;
        try
        {
            FolderNames names = new();
            File.WriteAllText(Path.Combine(folder, "Logo.png"), string.Empty);
            if (File.Exists(Path.Combine(folder, "LOGO.PNG")))
            {
                Assert.True(names.Alike(folder, "none") is null && names.Reads == 0, "a folder that takes any letter case was read for a file it has not");
                return;
            }
            // Changed long ago, as a folder an app looks in was.
            Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow.AddMinutes(-5));
            Assert.Equal("Logo.png", names.Alike(folder, "logo.PNG"));
            Assert.True(names.Alike(folder, "none") is null && names.Alike(folder, "LOGO.png") == "Logo.png" && names.Reads == 1, $"a folder nothing changed in was read {names.Reads} times");
            File.WriteAllText(Path.Combine(folder, "None"), string.Empty);
            Assert.Equal("None", names.Alike(folder, "none"));
            File.WriteAllText(Path.Combine(folder, "LOGO.png"), string.Empty);
            Assert.Equal("LOGO.png", names.Alike(folder, "logo.png"));
            File.Delete(Path.Combine(folder, "None"));
            Assert.Null(names.Alike(folder, "none"));
            // Looked through as it changes and read once it rests, a folder answers alike, a hidden file too.
            File.WriteAllText(Path.Combine(folder, ".Shop"), string.Empty);
            foreach (double minutes in (double[])[0, -5])
            {
                Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow.AddMinutes(minutes));
                Assert.Equal((".Shop", "LOGO.png", null), (names.Alike(folder, ".shop"), names.Alike(folder, "logo.png"), names.Alike(folder, "none")));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Files made, deleted, renamed and moved, and folders put in others' places, by the same moves each run: a name is found as the
    /// disk has it right then.</summary>
    [Fact]
    public void Whatever_changes_in_a_folder_its_names_are_as_the_disk_has_them()
    {
        string root = Directory.CreateTempSubdirectory("folder-names-").FullName;
        try
        {
            string[] folders = [.. new[] { "one", "two" }.Select(each => Directory.CreateDirectory(Path.Combine(root, each)).FullName)];
            File.WriteAllText(Path.Combine(root, "a"), string.Empty);
            if (File.Exists(Path.Combine(root, "A")))
            {
                return;
            }
            string[] written = ["x", "X", "yy", "Yy", "yY", "YY", ".h", ".H", "\u00e9", "\u00c9"];
            Random random = new(3592);
            FolderNames names = new();
            for (int round = 0; round < 3000; round++)
            {
                string Any() => Path.Combine(folders[random.Next(2)], written[random.Next(written.Length)]);
                string from = Any(), to = Any();
                switch (random.Next(40))
                {
                    case < 16:
                        File.WriteAllText(to, string.Empty);
                        break;
                    case < 28:
                        File.Delete(from);
                        break;
                    case < 38 when File.Exists(from):
                        File.Move(from, to, overwrite: true);
                        break;
                    case 38:
                        // The path leads to another folder than it did.
                        string aside = Path.Combine(root, $"aside{round}");
                        Directory.Move(folders[0], aside);
                        Directory.Move(folders[1], folders[0]);
                        Directory.Move(aside, folders[1]);
                        break;
                    case 39:
                        Directory.Delete(folders[1], recursive: true);
                        Directory.CreateDirectory(folders[1]);
                        break;
                }
                string folder = folders[random.Next(2)], wanted = written[random.Next(written.Length)];
                string? there = Directory.EnumerateFileSystemEntries(folder).Select(each => Path.GetFileName(each)).Where(each => each.Equals(wanted, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).FirstOrDefault();
                Assert.True(names.Alike(folder, wanted) == there, $"After move {round}, {wanted} is found as {names.Alike(folder, wanted) ?? "nothing"}, where the folder has {there ?? "nothing"}");
            }

            // An app that asks for each file before it makes it, as one that brings many in does.
            FolderNames asked = new();
            for (int i = 0; i < 200; i++)
            {
                Assert.Null(asked.Alike(folders[0], $"new{i}"));
                File.WriteAllText(Path.Combine(folders[0], $"New{i}"), string.Empty);
                Assert.Equal($"New{i}", asked.Alike(folders[0], $"new{i}"));
            }
            Assert.True(!OperatingSystem.IsLinux() || asked.Reads == 1, $"A folder that files are put in one by one was read {asked.Reads} times for 200 of them");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void What_a_search_answers_is_written_from_the_folder_the_app_gave() => Cases.Each<(string Given, string Here, string Answer, string Told)>(
    [
        (@"C:\Data", "/d/Drive C/Data", "/d/Drive C/Data/sub/a.txt", @"C:\Data\sub\a.txt"),
        (@"C:\Data\", "/d/Drive C/Data/", "/d/Drive C/Data/a.txt", @"C:\Data\a.txt"),
        (@"images\old", "Images/old", "Images/old/a.png", @"images\old\a.png"),
        ("images", "Images", "Images/a.png", "images/a.png"),
        ("/opt", "/opt", "/opt/a.png", "/opt/a.png"),
        (@"C:\Data", "/d/Drive C/Data", "/d/Drive C/Database/a.txt", "/d/Drive C/Database/a.txt"),
    ], row => Assert.Equal(row.Told, PathPlaces.Back(row.Given, row.Here, row.Answer)));
}
