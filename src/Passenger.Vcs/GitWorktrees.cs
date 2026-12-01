using System.Globalization;

namespace Passenger.Vcs;

/// <summary>A file a branch changed since it went apart from the current one: where it is, how it changed, and how many
/// lines it added and removed (0 and 0 for a binary file).</summary>
public sealed record BranchFile(string Path, ChangeKind Kind, int Added, int Removed);

/// <summary>Branches worked in apart and landed back, as Agent mode has an agent's work done: a worktree of a branch of
/// its own beside the tree, what the branch changed, whether it lands, and its landing as one commit squashed from it onto
/// the current branch, made and signed as the person's config has a commit made.</summary>
public sealed partial class Git
{
    /// <summary>A branch checked out in a worktree at <paramref name="path"/>: made from <paramref name="from"/> where there
    /// is none yet, else the branch as it stands (its earlier work kept, as a change sent back is built again).</summary>
    public async Task<GitResult> AddWorktreeAsync(string path, string branch, string from = "HEAD")
    {
        bool had = (await RunAsync(Root, ["rev-parse", "--verify", "--quiet", "refs/heads/" + branch], answers: [1])).Succeeded;
        return await RunAsync(Root, had ? ["worktree", "add", path, branch] : ["worktree", "add", "-b", branch, path, from]);
    }

    /// <summary>A worktree taken out with whatever it holds, and its branch deleted, whether or not it was merged: what the
    /// person wanted of it has landed, or they dropped it.</summary>
    public async Task<GitResult> RemoveWorktreeAsync(string path, string branch)
    {
        GitResult removed = await RunAsync(Root, ["worktree", "remove", "--force", path]);
        if (!removed.Succeeded && Directory.Exists(path))
        {
            return removed;
        }
        return await RunAsync(Root, ["branch", "-D", branch]);
    }

    /// <summary>The commit the current branch and <paramref name="branch"/> went apart at; null where they share none.</summary>
    public async Task<string?> MergeBaseAsync(string branch)
    {
        GitResult based = await RunAsync(Root, ["merge-base", "HEAD", branch], answers: [1]);
        return based.Succeeded && based.Output.Trim() is { Length: > 0 } hash ? hash : null;
    }

    /// <summary>The files <paramref name="branch"/> changed since it went apart from the current branch, in git's order;
    /// none where they share no commit.</summary>
    public async Task<IReadOnlyList<BranchFile>> BranchFilesAsync(string branch)
    {
        if (await MergeBaseAsync(branch) is not { } from)
        {
            return [];
        }
        GitResult kinds = await RunAsync(Root, ["diff", "--name-status", "--no-renames", "-z", from, branch, "--"]);
        GitResult counts = await RunAsync(Root, ["diff", "--numstat", "--no-renames", "-z", from, branch, "--"]);
        if (!kinds.Succeeded || !counts.Succeeded)
        {
            return [];
        }
        Dictionary<string, (int Added, int Removed)> lines = new(StringComparer.Ordinal);
        foreach (string entry in counts.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = entry.Split('\t', 3);
            if (parts.Length == 3)
            {
                lines[parts[2]] = (Count(parts[0]), Count(parts[1]));
            }
        }
        List<BranchFile> files = [];
        string[] said = kinds.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i + 1 < said.Length; i += 2)
        {
            ChangeKind kind = said[i] switch
            {
                "A" => ChangeKind.Added,
                "D" => ChangeKind.Deleted,
                _ => ChangeKind.Modified,
            };
            (int added, int removed) = lines.GetValueOrDefault(said[i + 1]);
            files.Add(new BranchFile(said[i + 1], kind, added, removed));
        }
        return files;
    }

    /// <summary>Why <paramref name="branch"/> cannot land on the current branch now, in the person's words; null where it
    /// can: it would conflict with what the current branch has since, or the person's own changes not committed (or files not
    /// yet added) touch files it changes.</summary>
    public async Task<string?> WhyNotLandedAsync(string branch)
    {
        if (await BranchAsync() is null)
        {
            return "The folder has no branch checked out to land on: check one out first";
        }
        IReadOnlyList<BranchFile> files = await BranchFilesAsync(branch);
        if (files.Count == 0)
        {
            return $"{branch} changed nothing to land";
        }
        GitResult merged = await RunAsync(Root, ["merge-tree", "--write-tree", "--no-messages", "HEAD", branch], answers: [1, 129]);
        if (merged.Code == 129)
        {
            // Before Git 2.38 merge-tree has no --write-tree: its older form prints the merge, conflicts marked in it.
            string? since = (await MergeBaseAsync(branch))?.Trim();
            GitResult old = since is { Length: > 0 } ? await RunAsync(Root, ["merge-tree", since, "HEAD", branch], answers: [1]) : merged;
            if (since is not { Length: > 0 } || old.Code != 0)
            {
                return "Couldn't check whether it lands cleanly: update Git to 2.38 or newer";
            }
            if (old.Output.Contains("+<<<<<<<", StringComparison.Ordinal))
            {
                return $"{branch} conflicts with what the current branch has since: it needs building again on top of it";
            }
        }
        else if (merged.Code == 1)
        {
            return $"{branch} conflicts with what the current branch has since: it needs building again on top of it";
        }
        // The landing's commit takes the whole index, so what the person staged would go with it.
        if ((await RunAsync(Root, ["diff", "--cached", "--quiet"], answers: [1])).Code == 1)
        {
            return "You have changes staged for your own commit: commit or unstage them first, so they don't land with it";
        }
        GitResult mine = await RunAsync(Root, ["diff", "--name-only", "--no-renames", "-z", "HEAD", "--"]);
        GitResult added = await RunAsync(Root, ["ls-files", "--others", "--exclude-standard", "-z"]);
        HashSet<string> touched = [.. mine.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries), .. added.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)];
        string[] both = [.. files.Select(f => f.Path).Where(touched.Contains)];
        return both.Length == 0 ? null
            : $"Your own changes not yet committed touch {(both.Length == 1 ? both[0] : $"{both.Length} files it changes, {both[0]} among them")}: commit or stash them first";
    }

    /// <summary><paramref name="branch"/> landed on the current branch as one commit of all it changed, named
    /// <paramref name="message"/> and signed as the person's config has it; the files it writes told first
    /// (<see cref="Writing"/>). A squash that fails puts the tree back as it was.</summary>
    public Task<GitResult> LandSquashedAsync(string branch, string message, Signer? signer = null) =>
        WritingOutAsync(() => MergedAsync(branch), async () =>
        {
            GitResult squashed = await RunAsync(Root, ["merge", "--squash", "--end-of-options", branch]);
            if (!squashed.Succeeded)
            {
                await RunAsync(Root, ["reset", "--merge"]);
                return squashed;
            }
            using CommitFile file = CommitFile.Message(message);
            return await RunSignedAsync(["commit", "-F", file.Path, .. signer?.Signing.After ?? []], signer, NoEditor);
        });

    /// <summary>Everything a worktree's tree holds now committed on its branch, unsigned (an agent's working commit: the
    /// landing alone is the person's); nothing made where nothing changed.</summary>
    public async Task<GitResult> CommitAllAsync(string message)
    {
        GitResult added = await RunAsync(Root, ["add", "-A"]);
        if (!added.Succeeded || (await RunAsync(Root, ["diff", "--cached", "--quiet"], answers: [1])).Code == 0)
        {
            return added;
        }
        using CommitFile file = CommitFile.Message(message);
        return await RunAsync(Root, ["commit", "--no-gpg-sign", "-F", file.Path], environment: NoEditor);
    }

    private static int Count(string said) => int.TryParse(said, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;
}
