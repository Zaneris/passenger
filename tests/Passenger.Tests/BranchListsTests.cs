using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>The one order of every list of branches and tags, and what a typed name finds in it (<see cref="BranchLists"/>).</summary>
public class BranchListsTests
{
    private static BranchInfo Branch(string name, RefKind kind = RefKind.Local, bool current = false) =>
        new(new GitRef((kind switch { RefKind.Local => "refs/heads/", RefKind.Remote => "refs/remotes/", _ => "refs/tags/" }) + name, name, kind), "0285f32", current);

    [Fact]
    public void The_branch_checked_out_stands_first_then_the_favourites_those_used_last_the_rest_by_name_and_the_tags()
    {
        // Given with the one committed to last first, as git lists them.
        List<BranchInfo> given = [.. Enumerable.Range(0, BranchLists.Recent).Select(i => Branch($"recent-{BranchLists.Recent - i:00}")), Branch("zebra"), Branch("v2", RefKind.Tag), Branch("ant"), Branch("main"),
            Branch("starred"), Branch("here", current: true), Branch("origin/z", RefKind.Remote), Branch("origin/main", RefKind.Remote), Branch("v1", RefKind.Tag)];
        GitBranchesState favorites = new() { Favorites = ["refs/heads/starred"] };
        string[] ordered = [.. BranchLists.Ordered(given, favorites).Select(b => b.Name)];
        string[] expected = ["here", "main", "starred", .. Enumerable.Range(0, BranchLists.Recent).Select(i => $"recent-{BranchLists.Recent - i:00}"), "ant", "zebra", "origin/main", "origin/z", "v1", "v2"];
        Assert.True(ordered.SequenceEqual(expected), $"The branches stand as [{string.Join(", ", ordered)}], where they should as [{string.Join(", ", expected)}]");
    }

    [Theory]
    [InlineData("log", "feature/log-in, catalogue, lift-old-gate")]
    [InlineData("in log", "feature/log-in")]
    [InlineData("LOG", "feature/log-in, catalogue, lift-old-gate")]
    [InlineData("nothing", "")]
    [InlineData("", "catalogue, lift-old-gate, feature/log-in")]
    public void A_typed_name_finds_a_words_start_first_then_a_piece_then_letters_in_order(string typed, string found) =>
        Assert.Equal(found, string.Join(", ", BranchLists.Found(["catalogue", "lift-old-gate", "feature/log-in"], typed, name => name)));
}
