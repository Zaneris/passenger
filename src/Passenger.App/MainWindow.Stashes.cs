using Passenger.App.Editors;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>Stashes as the Commit window's Stashes tab shows them: a stash's file beside what it was before the stash, and a
/// stash dropped once the person agrees, one command of global Undo that puts it back while git keeps its commit.</summary>
public partial class MainWindow
{
    /// <summary>What a stash did to a file: the head it was made on's text beside the stash's, both read-only; a new file it
    /// put away beside an empty side. Read in the repository the stash is of.</summary>
    public async Task<IDiffHost?> ShowStashDiffAsync(StashInfo stash, FileChange file, VcsController vcs)
    {
        if (vcs.Repository is null)
        {
            status.Text = vcs.NoRepository;
            return null;
        }
        bool untracked = file.Kind is ChangeKind.Unversioned;
        string from = file.From ?? file.Path;
        StashSaid said = stash.Said;
        Words title = VcsWords.StashDiffTitle(file.Name, said.Message);
        DiffContent waiting = DiffContent.Waiting(title, DiffKey(stash.Commit, from, file.Path), file.Path, () => ShowStashDiffAsync(stash, file, vcs));
        return await ReadDiffAsync(waiting, follows: false, async show =>
        {
            Task<FileVersion?> was = untracked || file.Kind is ChangeKind.Added ? Task.FromResult<FileVersion?>(null) : vcs.VersionAsync($"{stash.Commit}^1", from, file.Path);
            Task<FileVersion?> put = file.Kind is ChangeKind.Deleted ? Task.FromResult<FileVersion?>(null) : vcs.VersionAsync(untracked ? $"{stash.Commit}^3" : stash.Commit, file.Path, file.Path);
            (FileVersion? before, FileVersion? after) = (await was, await put);
            if (before is { IsBinary: true } || after is { IsBinary: true })
            {
                show(waiting.Saying(VcsWords.StashBinary(file.Name)));
                return;
            }
            TextDocument stashed = new(after?.Text ?? string.Empty);
            FileDiff diff = await ComparedAsync(before?.Text ?? string.Empty, stashed.Snapshot);
            Words left = untracked || file.Kind is ChangeKind.Added ? VcsWords.NotThereBefore : said.Branch is { } branch ? VcsWords.BranchAsItWas(branch) : VcsWords.BeforeTheStash;
            show(new DiffContent(title, waiting.Key, file.Path, null,
                () => Diffs.ForFile(file.Name, diff, stashed, null, (left, VcsWords.Stashed), from, file.Path,
                    (before is null ? null : VersionPlace($"{GitHashes.Short(stash.Commit)}^1", from),
                        after is null ? null : VersionPlace(untracked ? $"{GitHashes.Short(stash.Commit)}^3" : GitHashes.Short(stash.Commit)!, file.Path)))));
        });
    }

    /// <summary>Drop of a stash wherever they are listed, the one place that asks: dropped once the person agrees
    /// (<see cref="DropStashAsync"/>), what it came to said in the status bar. Whether they agreed.</summary>
    public async Task<bool> AskDropStashAsync(StashInfo stash, VcsController vcs)
    {
        if (await ConfirmAsync(VcsWords.DropStashTitle, VcsWords.DropStashAsked(stash.Said.Message, GitHashes.Short(stash.Commit)), VcsWords.DropAnswer, null, lasting: false))
        {
            await DropStashAsync(stash, vcs);
            return true;
        }
        return false;
    }

    /// <summary>A stash dropped, kept as one command of global Undo, whose Undo stores its commit back at the top of the list
    /// and whose Redo drops it again, the person's and an agent's alike; in the repository the stash is of.</summary>
    public async Task<VcsOutcome> DropStashAsync(StashInfo stash, VcsController vcs)
    {
        VcsOutcome dropped = await vcs.DropStashAsync(stash);
        if (!dropped.Succeeded || !IsOfFolder(vcs))
        {
            return dropped;
        }
        string name = stash.Said.Message;
        using CommandHistory.Recording made = Editors.Commands.Record(VcsWords.DropStashNamed(name));
        made.Also(new CommandHistory.Part(VcsWords.TheStash(name), _ => null, async redo => redo
            ? (await vcs.StashNowAsync(stash) is { } now ? (await vcs.DropStashAsync(now)).Problem : null)
            : await vcs.StashNowAsync(stash) is null ? await vcs.RestoreStashAsync(stash) : null));
        return dropped;
    }
}
