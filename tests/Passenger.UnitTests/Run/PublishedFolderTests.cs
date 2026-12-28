using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.UnitTests.Run;

/// <summary>What publishing an older project may take away, and where it may not publish: in a folder of the test's own alone.</summary>
public sealed class PublishedFolderTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_folder_holding_a_project_is_told_however_it_is_spelled()
    {
        string project = Write("repo/Site/Site.csproj", "<Project />");
        Directory.CreateDirectory(Path.Combine(root, "repo", "Site2"));
        Directory.CreateDirectory(Path.Combine(root, "repo", "Site", "out"));
        string site = Path.GetDirectoryName(project)!, repo = Path.GetDirectoryName(site)!;
        List<string> holding = [site, site + Path.DirectorySeparatorChar, Path.Combine(site, "out", ".."), Path.Combine(repo, "Site2", "..", "Site"), repo, root, Path.GetPathRoot(root)!];
        if (Directory.Exists(Path.Combine(repo, "SITE")))
        {
            holding.AddRange([Path.Combine(repo, "SITE"), repo.ToUpperInvariant()]);
        }
        if (Linked("link", site) is { } link)
        {
            holding.Add(link);
        }
        Assert.All(holding, folder => Assert.True(PublishedFolder.Holds(folder, [project]) == project, $"{folder} holds the project, which was not told"));
        // A folder whose name only begins as the project's does, one in the project's, and one not there yet.
        Assert.All([Path.Combine(repo, "Site2"), Path.Combine(site, "out"), Path.Combine(root, "elsewhere", "Site")], folder => Assert.Null(PublishedFolder.Holds(folder, [project])));
        // As a share or a drive standing for a folder is: another path altogether, with the project found below it.
        string mirrored = Write("share/Site/Site.csproj", "<Project />");
        Assert.Equal(project, PublishedFolder.Holds(Path.GetDirectoryName(Path.GetDirectoryName(mirrored))!, [project]));
    }

    [Fact]
    public void Only_what_an_earlier_publish_put_there_and_nobody_changed_goes()
    {
        string to = Path.Combine(root, "out"), list = Path.Combine(root, "obj", "list.txt");
        Write("out/theirs.txt", "theirs");
        foreach (string file in (string[])["a.txt", "old/b.txt", "changed.txt", "bin/c.dll"])
        {
            Write("out/" + file, file);
        }
        Settled([], others: true, PublishedFolder.Settle(list, to, ["a.txt", "old\\b.txt", "changed.txt", "bin\\c.dll"], clears: true));
        Write("out/changed.txt", "changed since");
        Settled(["old/b.txt"], others: true, PublishedFolder.Settle(list, to, ["a.txt", "bin/c.dll"], clears: true));
        Assert.Equal(["a.txt", "bin/c.dll", "changed.txt", "theirs.txt"], There(to));
        Assert.False(Directory.Exists(Path.Combine(to, "old")), "The folder left empty stayed");
    }

    [Fact]
    public void Without_the_profile_asking_nothing_goes_and_a_later_one_that_asks_still_knows()
    {
        string to = Path.Combine(root, "out"), list = Path.Combine(root, "obj", "list.txt");
        Write("out/a.txt", "a");
        Write("out/b.txt", "b");
        PublishedFolder.Settle(list, to, ["a.txt", "b.txt"], clears: false);
        Settled([], others: false, PublishedFolder.Settle(list, to, ["a.txt"], clears: false));
        Assert.Equal(["a.txt", "b.txt"], There(to));
        Settled(["b.txt"], others: false, PublishedFolder.Settle(list, to, ["a.txt"], clears: true));
        Assert.Equal(["a.txt"], There(to));
    }

    /// <summary>A list is a file anybody may have written: a name leading out of the folder, by itself or through a link, is passed over.</summary>
    [Fact]
    public void Nothing_outside_the_folder_goes_whatever_the_list_says()
    {
        string mine = Write("mine/keep.txt", "mine"), to = Path.Combine(root, "out"), list = Path.Combine(root, "obj", "list.txt");
        Directory.CreateDirectory(to);
        FileInfo file = new(mine);
        string stamp = $"{file.Length}|{file.LastWriteTimeUtc.Ticks}|";
        string?[] names = ["../mine/keep.txt", mine, "x/../../mine/keep.txt", Linked("out/linked", Path.GetDirectoryName(mine)!) is null ? null : "linked/keep.txt"];
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        File.WriteAllLines(list, names.OfType<string>().Select(name => stamp + name));
        Assert.Empty(PublishedFolder.Settle(list, to, [], clears: true).Gone);
        Assert.True(File.Exists(mine), "A file outside the folder was deleted");
    }

    private static void Settled(string[] gone, bool others, (IReadOnlyList<string> Gone, bool Others) said)
    {
        Assert.Equal(gone, said.Gone);
        Assert.Equal(others, said.Others);
    }

    private string Write(string file, string text)
    {
        string path = Path.Combine(root, Path.Combine(file.Split('/')));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A link to a folder, null where Windows lets none be made.</summary>
    private string? Linked(string name, string target)
    {
        string link = Path.Combine(root, Path.Combine(name.Split('/')));
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return link;
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string[] There(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => PathNames.Relative(f, folder)!).Order(StringComparer.Ordinal)];
}
