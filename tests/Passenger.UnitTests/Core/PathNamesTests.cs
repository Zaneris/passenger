using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>How the IDE compares, shows and walks paths: a folder's files and nothing beside it whose name begins the same, a
/// path shown from the open folder, letter case as the system's file systems take it, a "~/" as the person's home, and a
/// path as the system names it, through links.</summary>
public class PathNamesTests
{
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\x" : "/x";

    /// <summary>Whether two names differing only in letter case are one, as the system's file systems take them.</summary>
    private static readonly bool CaseBlind = !OperatingSystem.IsLinux();

    [Fact]
    public void Paths_are_compared_shown_and_walked_one_way_by_whole_names_canonically() => Cases.All(
        ("A path is under a folder only past a separator after its whole name", A_path_is_under_a_folder_only_past_a_separator_after_its_whole_name),
        ("Below a folder is the names from it down and nothing for the folder or a path outside", Below_a_folder_is_the_names_from_it_down_and_nothing_for_the_folder_or_a_path_outside),
        ("A path below a folder is its names in forward slashes the folder itself a dot and one outside none", A_path_below_a_folder_is_its_names_in_forward_slashes_the_folder_itself_a_dot_and_one_outside_none),
        ("A moved folder takes the paths in it along and leaves one beside it whose name begins the same", A_moved_folder_takes_the_paths_in_it_along_and_leaves_one_beside_it_whose_name_begins_the_same),
        ("A path is shown from the open folder the folder by its name and anything else whole", A_path_is_shown_from_the_open_folder_the_folder_by_its_name_and_anything_else_whole),
        ("Extensions and the systems own files are known in any letter case", Extensions_and_the_systems_own_files_are_known_in_any_letter_case),
        ("A tilde and separator at a paths start is the persons home and nothing else is", A_tilde_and_separator_at_a_paths_start_is_the_persons_home_and_nothing_else_is),
        ("A path not there yet keeps its missing names below the canonical folder that is", A_path_not_there_yet_keeps_its_missing_names_below_the_canonical_folder_that_is),
        ("A files canonical path and its name in a walk follow links and a renamed folder", A_files_canonical_path_and_its_name_in_a_walk_follow_links_and_a_renamed_folder),
        ("A path already canonical is made canonical and walked with no copy", A_path_already_canonical_is_made_canonical_and_walked_with_no_copy),
        ("A walk gives each folders files by name nearest folder first leaving out the systems files and folders not entered", A_walk_gives_each_folders_files_by_name_nearest_folder_first_leaving_out_the_systems_files_and_folders_not_entered),
        ("A walk of folders goes through a link to a folder outside it unless told not to", A_walk_of_folders_goes_through_a_link_to_a_folder_outside_it_unless_told_not_to));

    private void A_path_is_under_a_folder_only_past_a_separator_after_its_whole_name()
    {
        string app = At("app");
        Assert.True(PathNames.IsUnder(At("app", "src", "A.cs"), app));
        Assert.True(PathNames.IsUnder(At("app", "A.cs"), app + Path.DirectorySeparatorChar));
        Assert.True(PathNames.IsUnder(app + "/A.cs", app));
        Assert.False(PathNames.IsUnder(At("app2", "A.cs"), app));
        Assert.False(PathNames.IsUnder(app, app));
        Assert.False(PathNames.IsUnder(app + Path.DirectorySeparatorChar, app));
        Assert.Equal(CaseBlind, PathNames.IsUnder(At("App", "A.cs"), app));
        Assert.Equal(CaseBlind, PathNames.Same(At("App"), app));
    }

    private void Below_a_folder_is_the_names_from_it_down_and_nothing_for_the_folder_or_a_path_outside()
    {
        Assert.Equal(Path.Join("src", "A.cs"), PathNames.Below(At("app", "src", "A.cs"), At("app")).ToString());
        Assert.Equal(string.Empty, PathNames.Below(At("app"), At("app")).ToString());
        Assert.Equal(string.Empty, PathNames.Below(At("app2", "A.cs"), At("app")).ToString());
    }

    /// <summary>A path below a folder is written in forward slashes, a backslash a separator only on Windows and elsewhere a
    /// letter of a name; the folder itself is ".", a path outside it none, and only a route climbs out by "..".</summary>
    private void A_path_below_a_folder_is_its_names_in_forward_slashes_the_folder_itself_a_dot_and_one_outside_none()
    {
        Assert.Equal("src/A.cs", PathNames.Relative(At("app", "src", "A.cs"), At("app")));
        Assert.Equal("src/A.cs", PathNames.Relative(At("app", "src", "A.cs"), At("app") + Path.DirectorySeparatorChar));
        Assert.Equal(OperatingSystem.IsWindows() ? "src/a/b.css" : @"src/a\b.css", PathNames.Relative(At("app", "src", @"a\b.css"), At("app")));
        Assert.Equal(".", PathNames.Relative(At("app"), At("app")));
        Assert.Equal(".", PathNames.Relative(At("app") + Path.DirectorySeparatorChar, At("app")));
        Assert.Null(PathNames.Relative(At("app2", "A.cs"), At("app")));
        Assert.Null(PathNames.Relative(At("app", "..", "lib", "A.cs"), At("app")));
        Assert.Equal(CaseBlind ? "A.cs" : null, PathNames.Relative(At("App", "A.cs"), At("app")));
        Assert.Equal("../lib/A.cs", PathNames.Route(At("lib", "A.cs"), At("app")));
        Assert.Equal("src/A.cs", PathNames.Route(At("app", "src", "A.cs"), At("app")));
        Assert.Equal(".", PathNames.Route(At("app"), At("app")));
        Assert.Equal(OperatingSystem.IsWindows() ? "a/b.css" : @"a\b.css", PathNames.Slashed(@"a\b.css"));
        Assert.Equal(OperatingSystem.IsWindows() ? @"\\nas\src\a b" : "//nas/src/a b", PathNames.Unslashed("//nas/src/a b"));
    }

    private void A_moved_folder_takes_the_paths_in_it_along_and_leaves_one_beside_it_whose_name_begins_the_same()
    {
        Assert.Equal(At("app", "lib", "A.cs"), PathNames.Moved(At("app", "src", "A.cs"), At("app", "src"), At("app", "lib")));
        Assert.Equal(At("app", "lib"), PathNames.Moved(At("app", "src"), At("app", "src"), At("app", "lib")));
        Assert.Equal(At("app", "src2", "A.cs"), PathNames.Moved(At("app", "src2", "A.cs"), At("app", "src"), At("app", "lib")));
        Assert.True(PathNames.Within(At("app"), At("app")));
        Assert.False(PathNames.Within(At("app2"), At("app")));
    }

    private void A_path_is_shown_from_the_open_folder_the_folder_by_its_name_and_anything_else_whole()
    {
        string app = At("app");
        Assert.Equal(Path.Join("src", "A.cs"), PathNames.Shown(At("app", "src", "A.cs"), app));
        Assert.Equal(Path.Join("src", "A.cs"), PathNames.Shown(At("app", "src", "A.cs"), app + Path.DirectorySeparatorChar));
        Assert.Equal("app", PathNames.Shown(app, app));
        Assert.Equal("app", PathNames.Shown(app + Path.DirectorySeparatorChar, app));
        Assert.Equal(At("app2", "A.cs"), PathNames.Shown(At("app2", "A.cs"), app));
        Assert.Equal(At("app", "A.cs"), PathNames.Shown(At("app", "A.cs"), null));
        Assert.Equal(At("app", "A.cs"), PathNames.Shown(At("app", "A.cs"), string.Empty));
    }

    private void Extensions_and_the_systems_own_files_are_known_in_any_letter_case()
    {
        Assert.True(PathNames.HasExtension(At("A.CS"), [".csproj", ".cs"]));
        Assert.False(PathNames.HasExtension(At("A.csproj"), [".cs"]));
        Assert.False(PathNames.HasExtension(At("cs"), [".cs"]));
        Assert.True(PathNames.IsSystemFile(".DS_Store"));
        Assert.True(PathNames.IsSystemFile("THUMBS.DB"));
        Assert.False(PathNames.IsSystemFile("DS_Store"));
    }

    /// <summary>A "~/" at a path's start (git's config, a program's output) is the person's home folder, "~\" too on Windows;
    /// a "~" anywhere else, or one naming another person's home, is no home of theirs.</summary>
    private void A_tilde_and_separator_at_a_paths_start_is_the_persons_home_and_nothing_else_is()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal(Path.Combine(home, ".ssh/id_ed25519.pub"), PathNames.Expanded("~/.ssh/id_ed25519.pub"));
        Assert.Equal(OperatingSystem.IsWindows() ? Path.Combine(home, @".ssh\id.pub") : null, PathNames.Expanded(@"~\.ssh\id.pub"));
        Assert.Null(PathNames.Expanded("~"));
        Assert.Null(PathNames.Expanded("~other/.ssh/id.pub"));
        Assert.Null(PathNames.Expanded("keys/~/id.pub"));
    }

    private void A_path_not_there_yet_keeps_its_missing_names_below_the_canonical_folder_that_is()
    {
        using Folder folder = new();
        string canonical = PathNames.Canonical(folder.Path);
        Assert.Equal(canonical, PathNames.Canonical(canonical));
        Assert.Equal(Path.Join(canonical, "not", "There.cs"), PathNames.Canonical(Path.Join(folder.Path, "not", "There.cs")));
        Assert.Equal(Path.Join(canonical, "b"), PathNames.Canonical(Path.Join(folder.Path, "a", "..", "b")));
    }

    /// <summary>What the folder's watcher asks of each file it hears of: its canonical path, and as a walk names it, its own
    /// name in its folder's canonical path. Through a linked folder, of a file that is a link, and of one gone with the
    /// folder it was in, renamed, each is what resolving its folder then joining its name gives.</summary>
    private void A_files_canonical_path_and_its_name_in_a_walk_follow_links_and_a_renamed_folder()
    {
        using Folder folder = new();
        folder.Write(Path.Join("src", "Shop", "Cart.cs"), Path.Join("src", "Shop", "Order.cs"));
        string root = PathNames.Canonical(folder.Path);
        string shop = Path.Join(root, "src", "Shop");
        Link(() => Directory.CreateSymbolicLink(Path.Join(root, "linked"), Path.Join(root, "src")));
        Link(() => File.CreateSymbolicLink(Path.Join(shop, "Basket.cs"), "Cart.cs"));

        string ordinary = Path.Join(shop, "Cart.cs");
        string throughLink = Path.Join(root, "linked", "Shop", "Order.cs");
        string aLink = Path.Join(shop, "Basket.cs");
        Assert.Equal((ordinary, ordinary), Placed(ordinary));
        Assert.Equal((Path.Join(shop, "Order.cs"), Path.Join(shop, "Order.cs")), Placed(throughLink));
        Assert.Equal((ordinary, aLink), Placed(aLink));

        Directory.Move(Path.Join(root, "src"), Path.Join(root, "code"));
        string gone = Path.Join(root, "src", "Shop", "Cart.cs");
        Assert.Equal((gone, gone), Placed(gone));
        string goneThroughLink = Path.Join(root, "linked", "Shop", "Order.cs");
        Assert.Equal((goneThroughLink, goneThroughLink), Placed(goneThroughLink));

        // What the watcher made of each before: the path resolved, and its folder resolved with its name joined.
        static (string Canonical, string Walked) Placed(string path)
        {
            string canonical = PathNames.Canonical(path);
            string walked = PathNames.Walked(path, canonical);
            Assert.Equal(Path.Join(PathNames.Canonical(Path.GetDirectoryName(path)!), Path.GetFileName(path)), walked);
            return (canonical, walked);
        }
    }

    /// <summary>A path already as the system spells it, as nearly every path the watcher hears is, costs no string to make
    /// canonical or to name as a walk does: each of a burst's thousands of events would pay one.</summary>
    private void A_path_already_canonical_is_made_canonical_and_walked_with_no_copy()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own name for a file is asked of a handle, into a buffer of its own");
        using Folder folder = new();
        folder.Write(Path.Join("src", "Shop", "Cart.cs"));
        string file = Path.Join(PathNames.Canonical(folder.Path), "src", "Shop", "Cart.cs");
        Assert.Same(file, PathNames.Walked(file, PathNames.Canonical(file)));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            PathNames.Walked(file, PathNames.Canonical(file));
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated == 0, $"Making a canonical path canonical and naming it as a walk does 1,000 times allocated {allocated:N0} bytes, which every file the watcher hears pays");
    }

    private void A_walk_gives_each_folders_files_by_name_nearest_folder_first_leaving_out_the_systems_files_and_folders_not_entered()
    {
        using Folder folder = new();
        folder.Write("b.txt", "a.txt", ".DS_Store", Path.Join("sub", "c.txt"), Path.Join("sub", "deeper", "d.txt"), Path.Join("skip", "e.txt"),
            Path.Join("also", "f.txt"));
        string root = PathNames.Canonical(folder.Path);
        string Shown(string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
        Assert.Equal([".: a.txt b.txt", "also: also/f.txt", "sub: sub/c.txt", "sub/deeper: sub/deeper/d.txt"],
            PathNames.FilesUnder(folder.Path, f => Path.GetFileName(f) != "skip").Select(f => $"{Shown(f.Folder)}: {string.Join(' ', f.Files.Select(Shown))}"));
        Assert.Equal([folder.Path, Path.Join(folder.Path, "also"), Path.Join(folder.Path, "sub"), Path.Join(folder.Path, "sub", "deeper")],
            PathNames.FoldersUnder(folder.Path, f => Path.GetFileName(f) != "skip"));
    }

    /// <summary>A walk of folders the build output is found by passes over links, told apart as a listing reaches them
    /// without their attributes: a link taken for a folder would be walked into.</summary>
    private void A_walk_of_folders_goes_through_a_link_to_a_folder_outside_it_unless_told_not_to()
    {
        using Folder folder = new();
        using Folder outside = new();
        folder.Write(Path.Join("sub", "c.txt"));
        outside.Write(Path.Join("deeper", "d.txt"));
        Link(() => Directory.CreateSymbolicLink(Path.Join(folder.Path, "far"), outside.Path));
        Assert.Equal([folder.Path, Path.Join(folder.Path, "far"), Path.Join(folder.Path, "sub"), Path.Join(folder.Path, "far", "deeper")],
            PathNames.FoldersUnder(folder.Path, _ => true));
        Assert.Equal([folder.Path, Path.Join(folder.Path, "sub")], PathNames.FoldersUnder(folder.Path, _ => true, throughLinks: false));
    }

    private static string At(params string[] names) => Path.Join([Root, .. names]);

    private static void Link(Func<FileSystemInfo> make)
    {
        try
        {
            make();
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Windows lets this user make no symlink: {refused.Message}");
        }
    }

    /// <summary>A folder of the test's own under the system's temporary folder, gone when the test is.</summary>
    private sealed class Folder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("passenger-unit-").FullName;

        public void Write(params string[] files)
        {
            foreach (string file in files)
            {
                string full = System.IO.Path.Join(Path, file);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
                File.WriteAllText(full, file);
            }
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
