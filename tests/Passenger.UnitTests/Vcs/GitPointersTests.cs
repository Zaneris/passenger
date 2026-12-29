using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>What of a repository's own files leads git to another machine, told from their text: each way git reads a path on a share
/// out of its configuration, and none of what it takes for an address, a pattern or a path of this machine; and the files that name
/// one folder for another. A share's path is told alike on every system.</summary>
public sealed class GitPointersTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("git-pointers-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void A_configurations_value_on_a_share_is_told_however_it_is_written()
    {
        foreach ((string settings, string? key) in ((string, string?)[])
        [
            ("[core]\n\tattributesFile = //host/share/x\n", "attributesFile"), ("[core]\n\texcludesfile=\\\\\\\\host\\\\share\n", "excludesfile"), ("[core]\n\texcludesFile = \"//host/x\"\n", "excludesFile"),
            ("[core]\n\texcludesFile = /\"/\"host/x\n", "excludesFile"), ("[core]\n\texcludesFile = /\\\n/host/x\n", "excludesFile"), ("[core]\r\n\texcludesFile = \\\r\n//host/x\r\n", "excludesFile"),
            ("[core] excludesFile = //host/x\n", "excludesFile"), ("[core]\n\texcludesFile \t= \t/\\\\host/x\n", "excludesFile"), ("[core]\n\texcludesFile = :(optional)//host/x\n", "excludesFile"),
            ("[core]\n\texcludesFile = \\\\\\\\?\\\\UNC\\\\host\\\\x\n", "excludesFile"), ("[some \"new = one\"]\n\tthing = //host/x\n", "thing"), ("[core]\n\ta = url=//b\n\texcludesFile = //host/url = //x\n", "excludesFile"),
            ("[INCLUDE]\n\tpath = near\n", "include"), ("[includeIf \"onbranch:x\"]\n\tpath = near\n", "include"),
            ("[remote \"origin\"]\n\turl = //host/share/a.git\n\tpushurl = \\\\\\\\host\\\\a.git\n[url \"//host/\"]\n\tinsteadOf = //other/\n", null),
            ("[remote \"origin\"]\n\turl = https://host/a.git\n\tfetch = +refs/heads/*:refs/remotes/origin/*\n[core]\n\texcludesFile = /home/a//b\n\thooksPath = .git//hooks\n\tbare = false\n", null),
            (string.Empty, null),
        ])
        {
            Assert.True(GitPointers.InSettings(settings) == key, $"{settings}: {GitPointers.InSettings(settings) ?? "nothing"}, where it is {key ?? "nothing"}");
        }
    }

    [Fact]
    public void A_configuration_of_nothing_but_slashes_is_read_at_once()
    {
        // Read again from each '=' to its line's end, a larger one would take hours.
        Assert.Null(GitPointers.InSettings("[a]\n\tb = " + string.Concat(Enumerable.Repeat("=/a", 50_000))));
    }

    [Fact]
    public void Files_that_name_one_folder_for_another_are_followed_on_this_machine_and_told_where_they_lead_away()
    {
        string git = Repository("tree/.git"), far = "//host/share/x";
        Assert.Null(GitPointers.Away(Made("tree/a/b")));

        Assert.Equal(Written("tree/.git/objects/info/alternates", $"{far}\n"), GitPointers.Away(In("tree")));
        string other = Repository("other/.git");
        Written("tree/.git/objects/info/alternates", $"# a list\n{Path.Combine(other, "objects")}\n");
        Assert.Null(GitPointers.Away(In("tree")));
        Assert.Equal(Written("other/.git/objects/info/alternates", $"{far}\n"), GitPointers.Away(In("tree")));
        Written("other/.git/objects/info/alternates", "\n");
        Assert.Equal(Written("tree/.git/objects/info/alternates", "\"\\057\\057host\"\n"), GitPointers.Away(In("tree")));
        File.Delete(In("tree/.git/objects/info/alternates"));

        Assert.Equal(Written("tree/.git/worktrees/w/gitdir", $"{far}/.git\n"), GitPointers.Away(In("tree")));
        Written("tree/.git/worktrees/w/gitdir", "/nowhere/.git\n");
        Assert.Equal($"{Written("tree/.git/config.worktree", $"[core]\n\texcludesFile = {far}\n")}: excludesFile", GitPointers.Away(In("tree")));
        File.Delete(In("tree/.git/config.worktree"));

        Assert.Equal(Written("tree/.git/commondir", $"{far}\n"), GitPointers.Away(In("tree")));
        Written("tree/.git/commondir", other);
        Assert.Null(GitPointers.Away(In("tree")));
        Assert.Equal($"{Written("other/.git/config", "[include]\n\tpath = x\n")}: include", GitPointers.Away(In("tree")));
        File.Delete(In("tree/.git/commondir"));

        Made("linked");
        Assert.Equal(Written("linked/.git", $"gitdir: {far}\n"), GitPointers.Away(In("linked")));
        Written("linked/.git", $"gitdir: {git}\n");
        Assert.Null(GitPointers.Away(In("linked")));
        Written("linked/.git", $"gitdir: {other}\n");
        Assert.Equal($"{In("other/.git/config")}: include", GitPointers.Away(In("linked")));
    }

    [Fact]
    public void A_repository_git_cant_use_is_passed_over_for_the_one_above_it_and_no_further()
    {
        Repository("top/.git");
        string settings = Written("top/.git/config", "[core]\n\texcludesFile = //host/x\n");
        string inner = Repository("top/inner/.git");
        Assert.Null(GitPointers.Away(In("top/inner")));
        Written("top/inner/.git/HEAD", "no branch");
        Assert.Equal($"{settings}: excludesFile", GitPointers.Away(In("top/inner")));
        Assert.True(Directory.Exists(inner));
    }

    private string In(string path) => Path.GetFullPath(path, folder);

    private string Made(string path) => Directory.CreateDirectory(In(path)).FullName;

    private string Written(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(In(path))!);
        File.WriteAllText(In(path), text);
        return In(path);
    }

    private string Repository(string path)
    {
        Made(path + "/objects");
        Made(path + "/refs");
        Written(path + "/HEAD", "ref: refs/heads/main\n");
        Written(path + "/config", "[core]\n\tbare = false\n");
        return In(path);
    }
}
