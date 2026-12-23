using System.Text;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>What git answers of a file in a revision and in the index, there, not there or not known, over repositories git
/// itself can't read in part: each of them has it say "missing", or exit as it does for a file that is not there.</summary>
[Collection(Beside.Name)]
public sealed class GitAnswersTests : IDisposable
{
    private readonly string root = PathNames.Canonical(TestFolders.Create("git-answers-"));

    public void Dispose() => TestFolders.Delete(root);

    [Fact]
    public async Task What_a_revision_has_is_there_not_there_or_not_known_whatever_of_the_repository_does_not_read()
    {
        List<string> wrong = [];
        await In("a whole repository", _ => Task.CompletedTask, "Shop.cs there, sub/Deep.cs there, none.cs not there, sub/none.cs not there, index there");
        await In("Shop.cs's own object gone", async f => Gone(f, await Named(f, "HEAD:Shop.cs")), "Shop.cs not known, sub/Deep.cs there, none.cs not there, sub/none.cs not there, index there");
        await In("Shop.cs's own object damaged", async f => Damaged(f, await Named(f, "HEAD:Shop.cs")), "Shop.cs not known, sub/Deep.cs there, none.cs not there, sub/none.cs not there, index there");
        await In("a folder's tree gone", async f => Gone(f, await Named(f, "HEAD:sub")), "Shop.cs there, sub/Deep.cs not known, none.cs not there, sub/none.cs not known, index there");
        await In("the commit's tree gone", async f => Gone(f, await Named(f, "HEAD^{tree}")), "Shop.cs not known, sub/Deep.cs not known, none.cs not known, sub/none.cs not known, index there");
        await In("the commit gone", async f => Gone(f, await Named(f, "HEAD")), "Shop.cs not known, sub/Deep.cs not known, none.cs not known, sub/none.cs not known, index there");
        await In("the branch's file damaged", f => Written(f, "refs/heads/main"), "Shop.cs not known, sub/Deep.cs not known, none.cs not known, sub/none.cs not known, index there");
        await In("the index damaged", f => Written(f, "index"), "Shop.cs there, sub/Deep.cs there, none.cs not there, sub/none.cs not there, index not known");
        await In("HEAD gone", f => { File.Delete(Path.Combine(f, ".git", "HEAD")); return Task.CompletedTask; }, "Shop.cs not known, sub/Deep.cs not known, none.cs not known, sub/none.cs not known, index not known");
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));

        async Task In(string what, Func<string, Task> broken, string expected)
        {
            string folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            File.WriteAllText(Path.Combine(folder, "Shop.cs"), "one\n");
            File.WriteAllText(Path.Combine(folder, "sub", "Deep.cs"), "two\n");
            await TestGit.InitAsync(folder);
            Git git = (await Git.OpenAsync(folder, TestContext.Current.CancellationToken)).Tree ?? throw new InvalidOperationException("The folder is no repository");
            await broken(folder);
            string said = string.Join(", ", [await Said(git, "Shop.cs"), await Said(git, "sub/Deep.cs"), await Said(git, "none.cs"), await Said(git, "sub/none.cs"), await Index(git)]);
            if (said != expected)
            {
                wrong.Add($"With {what}: {said}\n  not {expected}");
            }
        }
    }

    /// <summary>A repository whose HEAD's branch does not read is listed by git status as one with no commit yet, every file
    /// added: a status that was not read, unlike a new repository's.</summary>
    [Fact]
    public async Task A_branch_that_does_not_read_is_no_repository_before_its_first_commit()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string unborn = Path.Combine(root, "unborn");
        Directory.CreateDirectory(unborn);
        await TestGit.RunAsync(unborn, "init", "-q", "-b", "main");
        Git before = (await Git.OpenAsync(unborn, cancel)).Tree!;
        Assert.Null((await before.StatusAsync()).Head);
        Assert.Equal("Shop.cs not there", await Said(before, "Shop.cs"));
        Assert.Equal("sub/Deep.cs not there", await Said(before, "sub/Deep.cs"));

        string folder = Path.Combine(root, "damaged");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), "one\n");
        await TestGit.InitAsync(folder);
        Git git = (await Git.OpenAsync(folder, cancel)).Tree!;
        await Written(folder, "refs/heads/main");
        await Assert.ThrowsAsync<GitUnreadException>(git.StatusAsync);
    }

    private static async Task<string> Said(Git git, string name)
    {
        try
        {
            return $"{name} {(await git.BytesAtAsync("HEAD", Path.Combine([git.Root, .. name.Split('/')])) is null ? "not there" : "there")}";
        }
        catch (GitUnreadException unread)
        {
            return unread.Message.Length > 0 ? $"{name} not known" : $"{name} not known, without a word why";
        }
    }

    private static async Task<string> Index(Git git)
    {
        try
        {
            return $"index {((await git.IndexEntriesAsync([Path.Combine(git.Root, "Shop.cs")]))[0] is null ? "not there" : "there")}";
        }
        catch (GitUnreadException)
        {
            return "index not known";
        }
    }

    private static async Task<string> Named(string folder, string revision) => (await TestGit.RunAsync(folder, "rev-parse", revision)).Trim();

    private static string ObjectOf(string folder, string id)
    {
        string file = Path.Combine(folder, ".git", "objects", id[..2], id[2..]);
        File.SetAttributes(file, FileAttributes.Normal);
        return file;
    }

    private static void Gone(string folder, string id) => File.Delete(ObjectOf(folder, id));

    private static void Damaged(string folder, string id) => File.WriteAllBytes(ObjectOf(folder, id), Encoding.ASCII.GetBytes("junk"));

    private static Task Written(string folder, string file)
    {
        File.WriteAllText(Path.Combine([folder, ".git", .. file.Split('/')]), "junk\n");
        return Task.CompletedTask;
    }
}
