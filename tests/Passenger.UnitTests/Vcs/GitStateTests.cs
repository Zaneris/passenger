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
            ("a table of a reftable repository made", () => Changes(read, "reftable/tables.list", "one.ref\n")));

        Assert.NotEqual(read, GitState.Held([git], "another working tree"));
        Assert.NotEqual(GitState.Held([git], "a", "b"), GitState.Held([git], "ab", ""));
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
