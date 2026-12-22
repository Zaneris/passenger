using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>The order Open Worktree… lists its rows in (<see cref="WorktreeRow.Ordered"/>) and when Passenger last opened
/// each worktree, from the recent list's paths (<see cref="WorktreeRow.LastOpened"/>): a solution below a worktree's top
/// counts for it, one inside a nested worktree for the nested one alone, the latest opening wins, and a row with no time
/// known, or of the same time as another, keeps git's order.</summary>
public class WorktreeRowTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly string Top = PathNames.Canonical(Path.Combine(Path.GetTempPath(), "passenger-unit-shop"));

    private static WorktreeInfo Tree(string below, bool main = false) => new(below.Length == 0 ? Top : Path.Combine(Top, below), "0285f32", null, main);

    private static WorktreeRow Row(string name, DateTimeOffset? used, bool here = false) => new(Words.Code(name), Words.Code(name), Tree(name), here, Used: used);

    private static string Order(params WorktreeRow[] rows) => string.Join(", ", WorktreeRow.Ordered(rows).Select(r => r.Label.English));

    [Fact]
    public void Open_Worktrees_rows_are_ordered_by_when_each_was_last_used_and_an_opening_counts_for_the_deepest_worktree_holding_it() => Cases.All(
        ("this windows row is first then the last used first", This_windows_row_is_first_then_the_last_used_first),
        ("a row with no time known comes after the rest in gits order", A_row_with_no_time_known_comes_after_the_rest_in_gits_order),
        ("rows of the same time keep gits order", Rows_of_the_same_time_keep_gits_order),
        ("a solution below a worktrees top counts for it and its latest opening wins", A_solution_below_a_worktrees_top_counts_for_it_and_its_latest_opening_wins),
        ("an opening inside a nested worktree counts for the nested one alone", An_opening_inside_a_nested_worktree_counts_for_the_nested_one_alone),
        ("a path outside every worktree counts for none", A_path_outside_every_worktree_counts_for_none),
        ("a row follows its worktrees removal and leaves once it has gone", A_row_follows_its_worktrees_removal_and_leaves_once_it_has_gone));

    private void This_windows_row_is_first_then_the_last_used_first() =>
        Assert.Equal("here, new, old", Order(Row("old", Noon.AddHours(-2)), Row("new", Noon), Row("here", Noon.AddDays(-9), here: true)));

    private void A_row_with_no_time_known_comes_after_the_rest_in_gits_order() =>
        Assert.Equal("new, old, main, unread", Order(Row("main", null), Row("old", Noon.AddHours(-2)), Row("unread", null), Row("new", Noon)));

    private void Rows_of_the_same_time_keep_gits_order() =>
        Assert.Equal("later, b, a, c", Order(Row("b", Noon), Row("a", Noon), Row("later", Noon.AddMinutes(1)), Row("c", Noon)));

    private void A_solution_below_a_worktrees_top_counts_for_it_and_its_latest_opening_wins()
    {
        WorktreeInfo main = Tree("", main: true);
        WorktreeInfo feature = Tree("feature");
        IReadOnlyDictionary<WorktreeInfo, DateTimeOffset> opened = WorktreeRow.LastOpened([main, feature],
        [
            new(Path.Combine(feature.Folder, "src", "App.slnx"), Noon),
            new(feature.Folder, Noon.AddHours(-1)),
            new(Path.Combine(feature.Folder, "tools"), Noon.AddHours(-3)),
        ]);
        Assert.Equal(Noon, opened[feature]);
    }

    private void An_opening_inside_a_nested_worktree_counts_for_the_nested_one_alone()
    {
        WorktreeInfo main = Tree("", main: true);
        WorktreeInfo nested = Tree(Path.Combine("worktrees", "feature"));
        IReadOnlyDictionary<WorktreeInfo, DateTimeOffset> opened = WorktreeRow.LastOpened([main, nested],
            [new(Path.Combine(nested.Folder, "src", "App.slnx"), Noon), new(Path.Combine(Top, "src", "App.slnx"), Noon.AddHours(-1))]);
        Assert.Equal(Noon, opened[nested]);
        Assert.True(opened[main] == Noon.AddHours(-1), $"The main worktree's last opening reads {opened[main]:O}: one inside the worktree nested in it was counted for it too, so it would be listed as used when the nested one was");
    }

    private void A_row_follows_its_worktrees_removal_and_leaves_once_it_has_gone()
    {
        IReadOnlyList<WorktreeRow> rows = [Row("main", Noon), Row("one", Noon), Row("two", Noon)];
        rows = WorktreeRow.Following(rows, w => w.Name == "one" ? new WorktreeRemoval() : null);
        Assert.Equal("main, one going, two", string.Join(", ", rows.Select(r => $"{r.Label.English}{(r.Going ? " going" : "")}")));
        Assert.Equal(["main", "two"], WorktreeRow.Following(rows, _ => null).Select(r => r.Label.English));
        rows = WorktreeRow.Following(rows, w => w.Name == "one" ? new WorktreeRemoval(Words.Code("held")) : null);
        Assert.True(rows is [_, { Going: false, Removal.Stayed.English: "held" }, _], "A worktree that stayed is not listed with why");
        Assert.Equal(3, WorktreeRow.Following(rows, _ => null).Count);
    }

    private void A_path_outside_every_worktree_counts_for_none() =>
        Assert.Empty(WorktreeRow.LastOpened([Tree("", main: true), Tree("feature")], [new(Top + "-other", Noon), new(Path.GetDirectoryName(Top)!, Noon)]));
}
