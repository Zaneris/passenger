using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>What Git's folder holds of a repository's state, by which a late word of a change is known for one read already:
/// alike only while nothing in it changed, whatever its files' times say.</summary>
public sealed class GitStateTests : IDisposable
{
    private const string One = "1111111111111111111111111111111111111111";
    private const string Two = "2222222222222222222222222222222222222222";

    private readonly string git = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-git-state-").FullName);

    public GitStateTests()
    {
        Write("HEAD", "ref: refs/heads/main\n");
        Write("index", "DIRC the index");
        Write("packed-refs", $"{One} refs/tags/packed\n");
        Write("refs/heads/main", $"{One}\n");
    }

    public void Dispose() => Directory.Delete(git, recursive: true);

    [Fact]
    public void Only_a_change_of_what_git_keeps_is_one_whatever_its_files_times_say()
    {
        UInt128 read = Held();
        Assert.Equal(read, Held());
        File.SetLastWriteTimeUtc(At("HEAD"), DateTime.UnixEpoch);
        Write("refs/heads/main.lock", $"{Two}\n");
        Write("logs/HEAD", "what git writes beside its state");
        Assert.Equal(read, Held());

        Cases.All(
            ("a ref rewritten in one tick of the clock", () => Changes(read, "refs/heads/main", $"{Two}\n")),
            ("a packed ref rewritten in one tick of the clock", () => Changes(read, "packed-refs", $"{Two} refs/tags/packed\n")),
            ("another branch of a name as long checked out in one tick", () => Changes(read, "HEAD", "ref: refs/heads/next\n")),
            ("the index written again as long in one tick", () => Changes(read, "index", "DIRC and later")),
            ("a ref made", () => Changes(read, "refs/tags/made", $"{One}\n")),
            ("a table of a reftable repository made", () => Changes(read, "reftable/tables.list", "one.ref\n")),
            ("a merge that changes no file begun", () => Changes(read, "MERGE_HEAD", $"{Two}\n")),
            ("a rebase stopped at a commit", () => Changes(read, "rebase-merge/stopped-sha", $"{Two}\n")));
        Write("rebase-apply/0001", "a patch of a rebase, which says nothing of where it stands");
        Assert.Equal(read, Held());

        Assert.NotEqual(read, GitState.Held([git], "another working tree"));
        Assert.NotEqual(GitState.Held([git], "a", "b"), GitState.Held([git], "ab", ""));
    }

    /// <summary>What moves and is put back between two looks leaves what is held as it was, and is told by the folders' times,
    /// which a file git keeps beside its state leaves alone.</summary>
    [Fact]
    public void What_moved_and_moved_back_between_two_looks_is_told()
    {
        Cases.All(
            ("a merge begun and gone", () => MovesBack("MERGE_HEAD", ".")),
            ("a branch made and deleted", () => MovesBack("refs/heads/made", "refs/heads")),
            ("a rebase's stop and its next step", () => MovesBack("rebase-merge/stopped-sha", "rebase-merge")),
            ("another worktree's lock put and taken off", () => MovesBack("worktrees/other/locked", "worktrees/other")));
        UInt128 written = GitState.Written([git]);
        Write("logs/refs/heads/main", "what git writes beside its state");
        Assert.Equal(written, GitState.Written([git]));
    }

    /// <summary>A file made in a folder last written long ago, then taken away again.</summary>
    private void MovesBack(string name, string folder)
    {
        Directory.CreateDirectory(At(folder));
        Directory.CreateDirectory(At("logs/refs/heads"));
        Directory.SetLastWriteTimeUtc(At(folder), DateTime.UnixEpoch);
        (UInt128 held, UInt128 written) = (Held(), GitState.Written([git]));
        Assert.Equal(written, GitState.Written([git]));
        Write(name, $"{Two}\n");
        File.Delete(At(name));
        Assert.Equal(held, Held());
        Assert.NotEqual(written, GitState.Written([git]));
    }

    /// <summary>A file changed, its length kept where it was there and its times always, then put back: what git keeps is
    /// another while it is changed, and what was read once it is back, as there is nothing new to read.</summary>
    private void Changes(UInt128 read, string name, string next)
    {
        string? before = File.Exists(At(name)) ? File.ReadAllText(At(name)) : null;
        DateTime written = before is null ? DateTime.UnixEpoch : File.GetLastWriteTimeUtc(At(name));
        Write(name, next);
        File.SetLastWriteTimeUtc(At(name), written);
        Assert.True(before is null || before.Length == next.Length, "The case changes a length, which it is to keep");
        Assert.NotEqual(read, Held());
        if (before is null)
        {
            File.Delete(At(name));
        }
        else
        {
            Write(name, before);
        }
        Assert.Equal(read, Held());
    }

    private UInt128 Held() => GitState.Held([git]);

    private string At(string name) => Path.Combine([git, .. name.Split('/')]);

    private void Write(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(name))!);
        File.WriteAllText(At(name), text);
    }
}
