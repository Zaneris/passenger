using System.Runtime.InteropServices;
using System.Text;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.UnitTests.Core;

/// <summary>The links of a folder that lead to another computer, told by what is written in them: each other computer once,
/// wherever in the folder its link lies and however it leads there, and none for a link that stays on this machine. The
/// other computers are folders of a stand-in share, but for the addresses the system itself takes for another's, which
/// are never asked.</summary>
[Collection(nameof(FoundPaths.StandInShare))]
public sealed class LinksAwayTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);
    private readonly string shop;
    private readonly string beside;
    private readonly string share;

    public LinksAwayTests()
    {
        shop = Folder(root, "shop");
        beside = Folder(root, "beside");
        share = Folder(root, "share");
        File.WriteAllText(Path.Combine(Folder(share, "one"), "App.slnx"), "<Solution />\n");
        File.WriteAllText(Path.Combine(Folder(share, "two"), "Program.cs"), "class Program;\n");
        FoundPaths.StandInShare = share;
    }

    public void Dispose()
    {
        FoundPaths.StandInShare = null;
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void A_folders_links_to_other_computers_are_told_with_none_of_them_followed() => Cases.AllApart<LinksAwayTests>(
        ("A link that stays in the folder or on this disk or leads nowhere or round is none", test => test.A_link_that_stays_on_this_disk_is_none()),
        ("A link anywhere in the folder is found and each computer told once by its first link", test => test.A_link_anywhere_in_the_folder_is_found()),
        ("A link that reaches another computer through others is found by where they end", test => test.A_link_that_leads_through_others_is_found()),
        ("A link is followed through names that are no UTF-8, which alone lead nowhere else", test => test.A_link_is_followed_through_names_that_are_no_text()),
        ("The links of many folders are all found", test => test.The_links_of_many_folders_are_all_found()),
        ("The addresses the system takes for another computers are told and never asked", test => test.The_systems_own_addresses_are_told()),
        ("A git folder above the folder that is a link away is found and makes no repository until trusted", test => test.A_git_folder_above_is_found()),
        ("A walk up reads a file through a link away only in a folder trusted", test => test.A_walk_up_reads_through_a_link_away_only_where_trusted()),
        ("A module a snapshot names is looked for on this machine alone", test => test.A_snapshots_module_is_looked_for_on_this_machine_alone()));

    private void A_snapshots_module_is_looked_for_on_this_machine_alone()
    {
        string here = Path.Combine(beside, "App.dll"), away = Path.Combine(share, "one", "App.dll");
        File.Copy(typeof(LinksAwayTests).Assembly.Location, here);
        File.Copy(here, away);

        Assert.Equal(here, MethodSources.OnDisk(here));
        Assert.Null(MethodSources.OnDisk(away));
    }

    private void A_link_that_stays_on_this_disk_is_none()
    {
        File.WriteAllText(Path.Combine(beside, "notes.txt"), "notes\n");
        File.WriteAllText(Path.Combine(Folder(shop, "src"), "Program.cs"), "class Program;\n");
        LinkFile(Path.Combine(shop, "Program.cs"), Path.Combine("src", "Program.cs"));
        LinkFile(Path.Combine(shop, "notes.txt"), Path.Combine(beside, "notes.txt"));
        LinkFile(Path.Combine(shop, "src", "up"), Path.Combine("..", "..", "beside"));
        LinkFile(Path.Combine(shop, "gone"), Path.Combine("nowhere", "at", "all"));
        LinkFile(Path.Combine(shop, "round"), "about");
        LinkFile(Path.Combine(shop, "about"), "round");

        Assert.Empty(Under(shop));
    }

    private void A_link_anywhere_in_the_folder_is_found()
    {
        LinkFile(Path.Combine(shop, "App.slnx"), Path.Combine(share, "one", "App.slnx"));
        LinkFile(Path.Combine(Folder(shop, ".git", "refs", "heads"), "main"), Path.Combine(share, "two", "main"));
        LinkFolder(Path.Combine(Folder(shop, "src", "deep"), "code"), Path.Combine("..", "..", "..", "share", "three", "code"));
        LinkFile(Path.Combine(shop, "Zoo.slnx"), Path.Combine(share, "one", "Zoo.slnx"));

        IReadOnlyList<LinkAway> found = Under(shop);

        Assert.Equal(
            [
                (Path.Combine(shop, ".git", "refs", "heads", "main"), "two"),
                (Path.Combine(shop, "App.slnx"), "one"),
                (Path.Combine(shop, "src", "deep", "code"), "three"),
            ],
            found.Select(link => (link.Link, link.Computer)));
        Assert.Equal(TextCuts.To(Path.Combine(share, "one"), LinksAway.LongestAddress), found[1].Address);
    }

    /// <summary>One through a link beside the folder, which the look does not enter, and one whose dots climb from where a
    /// folder's link leads, not from where it lies.</summary>
    private void A_link_that_leads_through_others_is_found()
    {
        LinkFolder(Path.Combine(beside, "far"), Path.Combine(share, "one"));
        LinkFile(Path.Combine(shop, "App.slnx"), Path.Combine("..", "beside", "far", "App.slnx"));
        Folder(root, "elsewhere", "inner");
        LinkFolder(Path.Combine(root, "elsewhere", "far"), Path.Combine(share, "two"));
        LinkFolder(Path.Combine(shop, "inner"), Path.Combine("..", "elsewhere", "inner"));
        LinkFile(Path.Combine(shop, "Program.cs"), Path.Combine("inner", "..", "far", "Program.cs"));

        Assert.Equal(["one", "two"], Under(shop).Select(link => link.Computer));
    }

    /// <summary>Names as an old repository has them, in Latin-1: a link through such a link, one in such a folder, and one that
    /// stays here. Linux alone: macOS' disks and Windows take no such name.</summary>
    private void A_link_is_followed_through_names_that_are_no_text()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }
        byte[] up = Raw(shop, "caf\u00E9"), stays = Raw(shop, "d\u00E9j\u00E0"), within = Raw(shop, "\u00E9t\u00E9"), deep = Raw(shop, "\u00E9t\u00E9/code");
        try
        {
            Assert.Equal(0, symlink([.. ".."u8, 0], up));
            Assert.Equal(0, symlink([.. "../beside"u8, 0], stays));
            Assert.Equal(0, mkdir(within, 0x1FF));
            Assert.Equal(0, symlink([.. "../../share/two/code"u8, 0], deep));
            Assert.Equal(0, symlink([.. Encoding.Latin1.GetBytes("caf\u00E9/share/one/App.slnx"), 0], Raw(shop, "App.slnx")));

            Assert.Equal([(Path.Combine(shop, "App.slnx"), "one"), (Path.Combine(shop, "\uFFFDt\uFFFD", "code"), "two")], Under(shop).Select(link => (link.Link, link.Computer)));
        }
        finally
        {
            // .NET's own delete finds none of them.
            foreach (byte[] made in (byte[][])[deep, up, stays])
            {
                _ = unlink(made);
            }
            _ = rmdir(within);
        }

        static byte[] Raw(string folder, string name) => [.. Encoding.UTF8.GetBytes(folder + "/"), .. Encoding.Latin1.GetBytes(name), 0];

        [DllImport("libc")] static extern int symlink(byte[] target, byte[] link);
        [DllImport("libc")] static extern int mkdir(byte[] path, uint mode);
        [DllImport("libc")] static extern int unlink(byte[] path);
        [DllImport("libc")] static extern int rmdir(byte[] path);
    }

    /// <summary>A path's text gives back the bytes it was made of, whatever they are, and is the name itself where that is text.</summary>
    [Fact]
    public void A_paths_text_gives_back_its_bytes()
    {
        Random random = new(5);
        for (int round = 0; round < 2000; round++)
        {
            byte[] bytes = new byte[random.Next(12)];
            random.NextBytes(bytes);
            Assert.Equal(bytes, LinksAway.BytesOf(LinksAway.PathOf(bytes)));
        }
        foreach (string name in (string[])["/home/ann/caf\u00E9", "/\u65E5\u672C/\U0001F600.cs", string.Empty])
        {
            Assert.Equal(name, LinksAway.PathOf(Encoding.UTF8.GetBytes(name)));
        }
    }

    private void The_links_of_many_folders_are_all_found()
    {
        for (int at = 0; at < 100; at++)
        {
            LinkFile(Path.Combine(Folder(shop, "packages", $"p{at}", "bin"), "tool"), Path.Combine(share, $"host{at}", "tool"));
        }

        Assert.Equal(100, Under(shop).Count);
    }

    /// <summary>A share as Windows names one in each way a link may, and a host under the automount root elsewhere; a drive
    /// named in the device namespace is this machine's.</summary>
    private void The_systems_own_addresses_are_told()
    {
        FoundPaths.StandInShare = null;
        if (!OperatingSystem.IsWindows())
        {
            LinkFile(Path.Combine(shop, "App.slnx"), "/net/passenger.invalid/share/App.slnx");
            LinkFile(Path.Combine(shop, "bin"), "//usr/bin");
            Assert.Equal([("/net/passenger.invalid", "passenger.invalid")], Under(shop).Select(link => (link.Address, link.Computer)));
            return;
        }
        LinkFile(Path.Combine(shop, "a"), @"\\passenger.invalid\share\App.slnx");
        LinkFile(Path.Combine(shop, "b"), @"\\?\UNC\other.invalid\share\App.slnx");
        LinkFile(Path.Combine(shop, "c"), @"\\?\" + Path.Combine(beside, "notes.txt"));
        Assert.Equal([(@"\\passenger.invalid\share", "passenger.invalid"), (@"\\other.invalid\share", "other.invalid")],
            Under(shop).Select(link => (link.Address, link.Computer)));
    }

    private void A_git_folder_above_is_found()
    {
        string below = Folder(shop, "src");
        File.WriteAllText(Path.Combine(Folder(share, "one", "git"), "HEAD"), "ref: refs/heads/main\n");
        LinkFolder(Path.Combine(shop, ".git"), Path.Combine(share, "one", "git"));

        Assert.Equal([Path.Combine(shop, ".git")], Under(below).Select(link => link.Link));
        Assert.Null(WorkspaceTrust.RepositoryOf(below));
        WorkspaceTrust.Trust([shop]);
        try
        {
            Assert.Equal(shop, WorkspaceTrust.RepositoryOf(below));
        }
        finally
        {
            WorkspaceTrust.TakeBack(shop);
        }
    }

    private void A_walk_up_reads_through_a_link_away_only_where_trusted()
    {
        LinkFile(Path.Combine(shop, "global.json"), Path.Combine(share, "one", "App.slnx"));
        LinkFolder(Path.Combine(shop, "tools"), Path.Combine(share, "two"));

        Assert.Null(FoldersUp.Found(shop, "global.json"));
        Assert.Null(FoldersUp.Found(shop, "tools/Program.cs"));
        WorkspaceTrust.Trust([shop]);
        try
        {
            Assert.NotNull(FoldersUp.Found(shop, "global.json"));
            Assert.NotNull(FoldersUp.Found(shop, "tools/Program.cs"));
        }
        finally
        {
            WorkspaceTrust.TakeBack(shop);
        }
    }

    private static IReadOnlyList<LinkAway> Under(string folder) => LinksAway.Under(folder, TestContext.Current.CancellationToken);

    private static string Folder(params string[] names) => Directory.CreateDirectory(Path.Combine(names)).FullName;

    private static void LinkFile(string link, string target) => Link(() => File.CreateSymbolicLink(link, target));

    private static void LinkFolder(string link, string target) => Link(() => Directory.CreateSymbolicLink(link, target));

    /// <summary>Makes a link, the test skipped where the system lets this user make none (Windows without Developer Mode).</summary>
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
}
