using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>Which side of a merge stays as others have it: a migration of the other side is the one made again on top.</summary>
public sealed class MergeSidesTests
{
    [Theory]
    // A feature branch with main merged in: main's stays.
    [InlineData(MergeOperation.Merge, "colour", "", false, false)]
    [InlineData(MergeOperation.None, "colour", "main", false, false)]
    // The branch others work from with a feature merged in: its own stays.
    [InlineData(MergeOperation.Merge, "main", "", false, true)]
    [InlineData(MergeOperation.Merge, "master", "", false, true)]
    [InlineData(MergeOperation.None, "develop", "develop", false, true)]
    // Where a remote names another, main is a branch like any.
    [InlineData(MergeOperation.Merge, "main", "develop", false, false)]
    // A pull on it: what comes in is what others have.
    [InlineData(MergeOperation.Merge, "main", "main", true, false)]
    [InlineData(MergeOperation.Merge, null, "main", false, false)]
    // A commit put on HEAD is the one made again, whatever branch it is on.
    [InlineData(MergeOperation.Rebase, null, "main", false, true)]
    [InlineData(MergeOperation.CherryPick, "colour", "main", true, true)]
    public void Heads_side_stays_where_others_have_it(MergeOperation operation, string? branch, string defaults, bool othersShared, bool stays) =>
        Assert.Equal(stays, MergeSides.HeadStays(operation, branch, defaults.Split(' ', StringSplitOptions.RemoveEmptyEntries), othersShared));
}
