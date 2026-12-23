using Passenger.App.Welcome;
using Passenger.Core;

namespace Passenger.UnitTests.Launch;

/// <summary>Where a recent solution stands on disk (<see cref="RecentPlaces"/>): one in a worktree Git let go of was removed,
/// and is forgotten; any other gone may come back, and is marked.</summary>
public sealed class RecentPlacesTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-recent-places-").FullName);

    private string Repository => Path.Combine(root, "shop", ".git");

    private string Worktree => Path.Combine(root, "shop-orders");

    private string Solution => Path.Combine(Worktree, "src", "App.slnx");

    private string Kept => Path.Combine(Repository, "worktrees", "shop-orders");

    /// <summary>A repository's Git folder and a worktree's as git writes them, a solution in each.</summary>
    public RecentPlacesTests()
    {
        Write(Path.Combine(Repository, "HEAD"), "ref: refs/heads/main\n");
        Write(Path.Combine(Repository, "refs", "heads", "main"), "");
        Write(Path.Combine(Repository, "objects", "info", "packs"), "");
        Write(Path.Combine(Kept, "gitdir"), Path.Combine(Worktree, ".git") + "\n");
        Write(Path.Combine(Kept, "commondir"), "../..\n");
        Write(Path.Combine(Kept, "HEAD"), "ref: refs/heads/orders\n");
        Write(Path.Combine(Worktree, ".git"), $"gitdir: {Kept}\n");
        Write(Solution, "<Solution />\n");
        Write(Path.Combine(root, "shop", "App.slnx"), "<Solution />\n");
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void One_gone_is_forgotten_only_where_git_let_go_of_its_worktree()
    {
        RecentSolution entry = new() { Name = "App" };
        RecentPlace there = RecentPlaces.Of(Solution, entry);
        Assert.Equal(new RecentPlace(Missing: false, Repository, Worktree), there);
        Assert.Equal(new RecentPlace(Missing: false, Repository, null), RecentPlaces.Of(Path.Combine(root, "shop", "App.slnx"), entry));
        entry = entry with { Repository = there.Repository, Worktree = there.Worktree };

        // Its folder deleted alone: git lists it still, so it is away, not removed.
        Directory.Delete(Worktree, recursive: true);
        Assert.Equal(there with { Missing = true }, RecentPlaces.Of(Solution, entry));
        Assert.True(RecentPlaces.Of(Solution, new RecentSolution()) is { Missing: true, Removed: false }, "One gone, kept before its repository was known, was taken for a worktree's");

        Directory.Delete(Path.Combine(Repository, "worktrees"), recursive: true);
        Assert.Equal(there with { Missing = true, Removed = true }, RecentPlaces.Of(Solution, entry));

        // The repository away too, as with the drive they are on: nothing says the worktree was removed.
        Directory.Delete(Path.Combine(root, "shop"), recursive: true);
        Assert.Equal(there with { Missing = true }, RecentPlaces.Of(Solution, entry));
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
