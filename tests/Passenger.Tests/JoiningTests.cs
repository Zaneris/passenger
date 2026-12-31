using Passenger.App.Database;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.Vcs;
using Passenger.App.Workspace;

namespace Passenger.Tests;

/// <summary>What the person set for a folder before it was trusted joined with what its .passenger holds
/// (<see cref="Joining"/>): both are there after, the person's as it was, and what cannot stand beside it is told.</summary>
public sealed class JoiningTests
{
    private static readonly string One = Path.Combine(Path.GetTempPath(), "shop", "One.cs");
    private static readonly string Two = Path.Combine(Path.GetTempPath(), "shop", "Two.cs");

    [Fact]
    public void What_the_person_set_and_what_the_folder_brings_are_both_there_once_joined() => Cases.All(
        ("breakpoints join by file and line", Breakpoints_join_by_file_and_line),
        ("a breakpoint moved in before and removed since goes, one the folder's changed stays", What_was_removed_since_it_moved_in_goes_unless_the_folders_changed),
        ("a digit both use is the person's", A_digit_both_use_is_the_persons),
        ("a run configuration of a name both have is put beside the person's", A_run_configuration_of_a_name_both_have_is_put_beside),
        ("a configuration that runs one put beside follows it", A_configuration_that_runs_one_put_beside_follows_it),
        ("joining again what is joined already changes nothing", Joining_again_changes_nothing),
        ("the folder's tabs come after the person's", The_folders_tabs_come_after_the_persons),
        ("a connection both changed is put beside with its console", A_connection_both_changed_is_put_beside_with_its_console),
        ("held files and messages join by repository", Held_files_and_messages_join_by_repository));

    private void Breakpoints_join_by_file_and_line()
    {
        Joining joining = new();
        BreakpointsState joined = BreakpointsState.Joined(
            new() { Breakpoints = [new(One, 2), new(One, 4) { Condition = "mine" }] },
            new() { Breakpoints = [new(One, 4) { Condition = "theirs" }, new(Two, 4)] },
            new(), joining);
        Assert.Equal([(One, 2, null), (One, 4, "mine"), (Two, 4, null)], joined.Breakpoints.Select(b => (b.Path, b.Line, b.Condition)));
        Assert.True(joining.Said.Count == 1, "The line both have a breakpoint on kept the person's and nothing said that the folder's is another");
    }

    private void What_was_removed_since_it_moved_in_goes_unless_the_folders_changed()
    {
        BreakpointsState last = new() { Breakpoints = [new(One, 1), new(One, 2), new(One, 3)] };
        BreakpointsState own = new() { Breakpoints = [new(One, 3), new(Two, 9)] };
        BreakpointsState shared = new() { Breakpoints = [new(One, 1), new(One, 2) { Condition = "changed there" }] };
        BreakpointsState joined = BreakpointsState.Joined(own, shared, last, new());
        Assert.Equal([(Two, 9), (One, 2)], joined.Breakpoints.Select(b => (b.Path, b.Line)));
    }

    private void A_digit_both_use_is_the_persons()
    {
        Joining joining = new();
        BookmarksState joined = BookmarksState.Joined(new() { Bookmarks = [new(One, 0, '1')] }, new() { Bookmarks = [new(Two, 1, '1'), new(Two, 2, '2')] }, new(), joining);
        Assert.Equal([new(One, 0, '1'), new(Two, 1), new(Two, 2, '2')], joined.Bookmarks);
        Assert.Single(joining.Said);
    }

    private static RunConfiguration Shell(string name, string commands) => new() { Name = name, Kind = RunKind.Shell, TypedInPlace = true, Commands = commands };

    private void A_run_configuration_of_a_name_both_have_is_put_beside()
    {
        Joining joining = new();
        RunConfigurationsState joined = RunConfigurationsState.Joined(
            new() { Configurations = [Shell("Shop", "echo mine"), Shell("Same", "echo same")], Selected = "Shop" },
            new() { Configurations = [Shell("shop", "echo theirs"), Shell("Same", "echo same"), Shell("Web", "echo web")], Selected = "Web" },
            new(), joining);
        Assert.Equal(["echo mine", "echo same", "echo web", "echo theirs"], joined.Configurations.Select(c => c.Commands));
        Assert.Equal(joined.Configurations.Count, joined.Configurations.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal("Shop", joined.Configurations[0].Name);
        Assert.Equal("Shop", joined.Selected);
        Assert.Single(joining.Said);
    }

    private void A_configuration_that_runs_one_put_beside_follows_it()
    {
        Joining joining = new();
        RunConfigurationsState joined = RunConfigurationsState.Joined(
            new() { Configurations = [Shell("Shop", "echo mine"), Shell("Mine", "echo") with { Before = ["Shop"] }] },
            new() { Configurations = [Shell("Shop", "echo theirs"), Shell("Web", "echo web") with { Before = ["Shop"] }] },
            new(), joining);
        string put = Assert.Single(joined.Configurations, c => c.Commands == "echo theirs").Name;
        Assert.Equal([put], joined.Configurations.Single(c => c.Name == "Web").Before);
        Assert.Equal(["Shop"], joined.Configurations.Single(c => c.Name == "Mine").Before);
    }

    private void Joining_again_changes_nothing()
    {
        RunConfigurationsState own = new() { Configurations = [Shell("Shop", "echo mine")] };
        RunConfigurationsState once = RunConfigurationsState.Joined(own, new() { Configurations = [Shell("Shop", "echo theirs")] }, new(), new());
        Joining again = new();
        RunConfigurationsState twice = RunConfigurationsState.Joined(own, once, new(), again);
        Assert.Equal(once.Configurations.Select(c => (c.Name, c.Commands)), twice.Configurations.Select(c => (c.Name, c.Commands)));
        Assert.Empty(again.Said);
    }

    private void The_folders_tabs_come_after_the_persons()
    {
        WorkspaceState joined = WorkspaceState.Joined(
            new() { Editors = new() { Tabs = [new(One, 3, 0)], Current = true }, RecentFiles = [One], UnloadedProjects = ["a.csproj"] },
            new() { Editors = new() { Tabs = [new(Two, 0, 0), new(One, 7, 0)], Current = true }, RecentFiles = [Two, One], UnloadedProjects = ["b.csproj"] },
            new(), new());
        Assert.Equal([(One, 3), (Two, 0)], joined.Editors!.AllTabs.Select(t => (t.Path, t.Line)));
        Assert.Equal(0, joined.Editors.Shown);
        Assert.Equal([One, Two], joined.RecentFiles);
        Assert.Equal(["a.csproj", "b.csproj"], joined.UnloadedProjects);
    }

    private void A_connection_both_changed_is_put_beside_with_its_console()
    {
        Guid id = Guid.NewGuid();
        Joining joining = new();
        DatabaseState joined = DatabaseState.Joined(
            new() { Connections = [new(id, "Shop", DatabaseKind.Sqlite, "Data Source=mine.db")], Consoles = new() { [One] = id } },
            new() { Connections = [new(id, "Shop", DatabaseKind.Sqlite, "Data Source=theirs.db")], Consoles = new() { [Two] = id } },
            new(), joining);
        Assert.Equal(["Data Source=mine.db", "Data Source=theirs.db"], joined.Connections.Select(c => c.ConnectionString));
        Assert.NotEqual(joined.Connections[0].Name, joined.Connections[1].Name);
        Assert.Equal(id, joined.Consoles[One]);
        Assert.Equal(joined.Connections[1].Id, joined.Consoles[Two]);
        Assert.Single(joining.Said);
    }

    private void Held_files_and_messages_join_by_repository()
    {
        CommitState joined = CommitState.Joined(new() { SignOff = true, Messages = new() { ["shop"] = ["mine"] } },
            new() { Messages = new() { ["shop"] = ["theirs", "mine"], ["tools"] = ["other"] } }, new(), new());
        Assert.True(joined.SignOff);
        Assert.Equal(["mine", "theirs"], joined.Messages["shop"]);
        Assert.Equal(["other"], joined.Messages["tools"]);
        FindScopeState scope = Joining.Whole<FindScopeState>(new(), new() { RecentDirectories = [One] }, new());
        Assert.Equal([One], scope.RecentDirectories);
    }
}
