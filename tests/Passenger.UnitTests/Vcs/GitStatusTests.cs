using System.Text;
using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>A status read from git's bytes where they lie: every kind of entry git's porcelain writes read as the files,
/// conflicts and stages it names, and a status of thousands of files costing no more for each than its path.</summary>
public class GitStatusTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "repo");

    [Fact]
    public void A_status_is_read_from_gits_bytes_as_the_changes_conflicts_and_branch_git_names_each_file_costing_no_more_than_its_path() => Cases.All(
        ("each kind of entry is read as the file change git means", Each_kind_of_entry_is_read_as_the_file_change_git_means),
        ("how much of each change the index holds is read with a move held alone", How_much_of_each_change_the_index_holds_is_read_with_a_move_held_alone),
        ("a first commit to come and a detached head name no commit and no branch", A_first_commit_to_come_and_a_detached_head_name_no_commit_and_no_branch),
        ("a branchs upstream is read with whether HEAD is its commit and none said where it is gone", A_branchs_upstream_is_read_with_whether_HEAD_is_its_commit_and_none_said_where_it_is_gone),
        ("a status of thousands of files costs each file no more than its path", A_status_of_thousands_of_files_costs_each_file_no_more_than_its_path));

    private void Each_kind_of_entry_is_read_as_the_file_change_git_means()
    {
        string written = string.Join('\0',
            "# branch.oid 0123456789abcdef0123456789abcdef01234567",
            "# branch.head main",
            "1 .M N... 100644 100644 100644 aaaa bbbb src/Shop.cs",
            "1 A. N... 000000 100644 100644 0000 cccc src/New File.cs",
            "1 D. N... 100644 000000 000000 dddd 0000 src/Gone.cs",
            "1 .M N... 100644 100644 100755 eeee eeee tools/run.sh",
            "1 .M SCMU 160000 160000 160000 ffff ffff lib/sub",
            "2 R. N... 100644 100644 100644 1111 1111 R100 src/Renamed.cs", "src/Old.cs",
            "u UU N... 100644 100644 100644 100644 b1 b2 b3 src/Both.cs",
            "u DU N... 100644 000000 100644 100644 c1 0000 c3 src/Theirs.cs",
            "? notes/todo café.txt",
            "? src/Shop.cs.passenger-save.user",
            "! logs/",
            "! src/app.log",
            string.Empty);

        Git.StatusRead read = Git.StatusOf(Encoding.UTF8.GetBytes(written), new Git.DiskNames(Root));

        Assert.Equal(("main", "0123456789abcdef0123456789abcdef01234567"), (read.Branch, read.Head));
        Assert.Equal([Full("logs"), Full("src/app.log")], read.Ignored);
        Assert.Equal(
        [
            new FileChange(Full("src/Shop.cs"), ChangeKind.Modified),
            new FileChange(Full("src/New File.cs"), ChangeKind.Added) { Staged = StagedState.Whole, AddedAs = "cccc" },
            new FileChange(Full("src/Gone.cs"), ChangeKind.Deleted) { Staged = StagedState.Whole },
            new FileChange(Full("tools/run.sh"), ChangeKind.Modified, Mode: new ModeChange("100644", "100755")),
            new FileChange(Full("lib/sub"), ChangeKind.Modified,
                Submodule: SubmoduleChange.Submodule | SubmoduleChange.Commit | SubmoduleChange.Modified | SubmoduleChange.Untracked) { Moved = new SubmoduleMove("ffff", null, []) },
            new FileChange(Full("src/Renamed.cs"), ChangeKind.Renamed, Full("src/Old.cs")) { Staged = StagedState.Whole, MovedOnlyInIndex = true },
            new FileChange(Full("src/Both.cs"), ChangeKind.Conflicted),
            new FileChange(Full("src/Theirs.cs"), ChangeKind.Conflicted),
            new FileChange(Full("notes/todo café.txt"), ChangeKind.Unversioned),
        ], read.Changes);
        Assert.Equal([new GitConflict(Full("src/Both.cs"), true, true, true), new GitConflict(Full("src/Theirs.cs"), true, false, true)], read.Conflicts);
        string[][] stages = [["b1", "b2", "b3"], ["c1", "c3"]];
        Assert.Equal(stages, read.Stages);
    }

    /// <summary>How much of each change the index holds is read from its two letters: nothing, part (the working tree changed
    /// it further) or all of it; a rename whose blob and mode are the last commit's holds the move alone.</summary>
    private void How_much_of_each_change_the_index_holds_is_read_with_a_move_held_alone()
    {
        string written = string.Join('\0',
            "1 .M N... 100644 100644 100644 aaaa aaaa src/Unstaged.cs",
            "1 MM N... 100644 100644 100644 aaaa bbbb src/Part.cs",
            "1 M. N... 100644 100644 100644 aaaa cccc src/Whole.cs",
            "1 AM N... 000000 100644 100644 0000 dddd src/Added.cs",
            "2 RM N... 100644 100644 100644 1111 1111 R100 src/Moved.cs", "src/Was.cs",
            "2 RM N... 100644 100644 100644 1111 2222 R90 src/Edited.cs", "src/Before.cs",
            string.Empty);

        Git.StatusRead read = Git.StatusOf(Encoding.UTF8.GetBytes(written), new Git.DiskNames(Root));

        Assert.Equal(
        [
            (StagedState.None, false, false),
            (StagedState.Part, false, true),
            (StagedState.Whole, false, true),
            (StagedState.Part, false, true),
            (StagedState.Part, true, false),
            (StagedState.Part, false, true),
        ], read.Changes.Select(c => (c.Staged, c.MovedOnlyInIndex, c.HoldsStaged)));
    }

    private void A_first_commit_to_come_and_a_detached_head_name_no_commit_and_no_branch()
    {
        Git.StatusRead read = Git.StatusOf("# branch.oid (initial)\0# branch.head (detached)\0"u8, new Git.DiskNames(Root));
        Assert.Equal((null, null), (read.Branch, read.Head));
        Assert.Empty(read.Changes);
    }

    private void A_branchs_upstream_is_read_with_whether_HEAD_is_its_commit_and_none_said_where_it_is_gone()
    {
        Assert.Equal(("origin/main", true), Upstream("# branch.head main\0# branch.upstream origin/main\0# branch.ab +0 -0\0"u8));
        Assert.Equal(("origin/main", false), Upstream("# branch.head main\0# branch.upstream origin/main\0# branch.ab +? -?\0"u8));
        Assert.Equal(("upstream/feature", false), Upstream("# branch.head main\0# branch.upstream upstream/feature\0# branch.ab +2 -0\0"u8));
        Assert.Equal(("origin/main", null), Upstream("# branch.head main\0# branch.upstream origin/main\0"u8));
        Assert.Equal((null, null), Upstream("# branch.head main\0"u8));

        static (string?, bool?) Upstream(ReadOnlySpan<byte> written)
        {
            Git.StatusRead read = Git.StatusOf(written, new Git.DiskNames(Root));
            return (read.Upstream, read.Even);
        }
    }

    private void A_status_of_thousands_of_files_costs_each_file_no_more_than_its_path()
    {
        byte[] few = Untracked(200);
        byte[] many = Untracked(2_200);
        Git.StatusOf(few, new Git.DiskNames(Root));
        long fewBytes = Measured(few);
        long manyBytes = Measured(many);

        long each = (manyBytes - fewBytes) / 2_000;
        int path = 22 + 2 * Full("new/levels/forest/more/Untracked1000.txt").Length;
        Assert.True(each <= path + 128,
            $"Each of 2,000 more untracked files cost a status read {each:N0} bytes, past its {path:N0}-byte path and its change: a large untracked folder costs every status read its output again");
    }

    private static long Measured(byte[] output)
    {
        Git.DiskNames names = new(Root);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Git.StatusRead read = Git.StatusOf(output, names);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(read);
        return allocated;
    }

    /// <summary>A status of this many untracked files, each named as long as the others.</summary>
    private static byte[] Untracked(int count) =>
        Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1_000, count).Select(i => $"? new/levels/forest/more/Untracked{i % 10_000:D4}.txt\0")));

    private static string Full(string relative) => Path.GetFullPath(Path.Combine(Root, relative));
}
