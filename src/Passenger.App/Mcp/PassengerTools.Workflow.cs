using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using ModelContextProtocol.Server;
using Passenger.App.Database;
using Passenger.App.Migrations;
using Passenger.App.Packages;
using Passenger.App.Profiling;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Terminal;
using Passenger.Text;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App.Mcp;

/// <summary>The daily loop's tools: Git as the Commit and Git windows drive it, NuGet as its window does, and the IDE's
/// terminal, each through the window's own code so the agent and the person see one state.</summary>
public sealed partial class PassengerTools
{
    // Version control

    [McpServerTool(Name = McpTools.GitStatus, Title = "Changes, history and stashes", ReadOnly = true), Description(
        "what: changes, by default, log or stashes (the newest first, by index and commit).\n" +
        "changes: the branch (its upstream, and the commits it is ahead and behind as last fetched) and the files changed since the last commit, " +
        "a folder of untracked files as one entry with how many it holds (files); at most 200, more saying the rest; branches lists the branches and tags too. " +
        "Where Git is stopped for conflicts, conflicts says what is under way, which branches yours and theirs are (in a rebase yours is " +
        "the branch being rebased) and whether each side modified or deleted each file. underWay names a merge, rebase, cherry-pick or " +
        "revert still in progress, its conflicts resolved or not, or a rebase stopped at an edit, break or exec, where git_commit commits " +
        "and amends. staged and held say how much of a change git's index holds (what git_commit takes of it) and the Commit window holds back (left out): part or whole. " +
        "With path, a folder's changes alone, or a file's since the last commit as a unified diff (its own repository's, named where another): the editor's " +
        "text when it is open (unsaved changes included), else the file on disk, then what the index holds apart.\n" +
        "log: the newest commits (count, 20 by default, at most 500) of every branch, or of branch (or a tag), with their branches and tags and a signed one's " +
        "signature, and with files those each changed. With path, those from HEAD (or branch) that changed that file (through renames) or " +
        "folder, each with what it did there; with startLine and endLine, those lines. before, a commit listed, reads on from it.")]
    public async Task<object> GitStatus(string what = "changes", string? path = null, bool branches = false, int? count = null, int? startLine = null, int? endLine = null,
        string? before = null, string? branch = null, bool files = false, CancellationToken cancel = default) =>
        Chosen(McpTools.GitStatus, nameof(what), what, ["changes", "log", "stashes"],
            new Taken(nameof(path), path is not null, ["changes", "log"]), new Taken(nameof(branches), branches, ["changes"]), new Taken(nameof(count), count is not null, ["log"]),
            new Taken(nameof(startLine), startLine is not null, ["log"]), new Taken(nameof(endLine), endLine is not null, ["log"]), new Taken(nameof(before), before is not null, ["log"]),
            new Taken(nameof(branch), branch is not null, ["log"]), new Taken(nameof(files), files, ["log"])) switch
        {
            "log" => await VcsLog(count ?? 20, path, startLine, endLine, before, branch, files, cancel),
            "stashes" => await VcsStash("list", string.Empty, 0, null, cancel),
            _ => await VcsStatus(path, branches, cancel),
        };

    [McpServerTool(Name = McpTools.GitAct, Title = "Check out, stash or resolve", Destructive = true), Description(
        "action:\ncheckout a branch (with create, a new one from the head), open files taking what is on disk after; changes: bring (uncommitted changes go " +
        "along, as git carries them) or stash (put away first, new files too).\n" +
        "stash every uncommitted change, new files too, under message, open files saved first; pop or apply the stash index (the newest by default), or " +
        "commit's wherever it now is (pop drops it after); drop throws it away. Each answers the stashes there are then.\n" +
        "resolve a file in conflict (git_status lists them): take yours or theirs, that side's version whole (a side that deleted it deletes it), or give " +
        "text, the merged file to write. Once none is left, git_commit finishes a merge, cherry-pick or revert, and the Continue Rebase action " +
        "(ide_action) a rebase.")]
    public async Task<object> GitAct(string action, string? branch = null, bool create = false, string? changes = null, string? message = null, int? index = null,
        string? commit = null, string? path = null, string? take = null, string? text = null, CancellationToken cancel = default) =>
        Chosen(McpTools.GitAct, nameof(action), action, ["checkout", "stash", "pop", "apply", "drop", "resolve"],
            new Taken(nameof(branch), branch is not null, ["checkout"]), new Taken(nameof(create), create, ["checkout"]), new Taken(nameof(changes), changes is not null, ["checkout"]),
            new Taken(nameof(message), message is not null, ["stash"]), new Taken(nameof(index), index is not null, ["pop", "apply", "drop"]), new Taken(nameof(commit), commit is not null, ["pop", "apply", "drop"]),
            new Taken(nameof(path), path is not null, ["resolve"]), new Taken(nameof(take), take is not null, ["resolve"]), new Taken(nameof(text), text is not null, ["resolve"])) switch
        {
            "checkout" => await VcsCheckout(Needed(branch, McpTools.GitAct, "checkout", nameof(branch)), create, changes ?? "bring", cancel),
            "resolve" => await VcsResolve(Needed(path, McpTools.GitAct, "resolve", nameof(path)), take, text, cancel),
            string stash => await VcsStash(stash == "stash" ? "push" : stash, message ?? string.Empty, index ?? 0, commit, cancel),
        };

    private Task<object> VcsStatus(string? path, bool branches, CancellationToken cancel) => OnUi<object>(cancel, async () =>
    {
        if (path is null)
        {
            VcsController own = Session.Vcs;
            await own.Opened;
            await own.RefreshAsync();
            return await VcsChangesAsync(own, own.Repository ?? throw new InvalidOperationException(own.NoRepository.English), null, branches);
        }
        string full = Resolve(path);
        using FoundRepository found = await Session.RepositoryAtAsync(full);
        (VcsController vcs, Git repository) = Holding(found, full);
        // Read now, so a rename made a moment ago is measured from where the file was.
        await vcs.RefreshAsync();
        bool named = vcs.Changes.Any(c => PathNames.Same(c.Path, full) || c.From is { } from && PathNames.Same(from, full));
        // A folder whose every file was deleted is one still, as its changes name it.
        bool folder = Directory.Exists(full) || !File.Exists(full) && !named
            && vcs.Changes.Any(c => PathNames.IsUnder(c.Path, full) || c.From is { } from && PathNames.IsUnder(from, full));
        if (folder)
        {
            return await VcsChangesAsync(vcs, repository, full, branches);
        }
        return File.Exists(full) || named ? await VcsDiffAsync(vcs, repository, full, cancel)
            : throw new ArgumentException($"No file or folder {Relative(full)} is here, and no change names it");
    });

    /// <summary>The Git holding a path and its repository, as <paramref name="found"/> there; refused, saying why, where it is
    /// in none.</summary>
    private (VcsController Vcs, Git Repository) Holding(FoundRepository found, string full) =>
        found.Vcs is { Repository: { } repository } vcs ? (vcs, repository)
            : throw new InvalidOperationException(found.Refused?.English ?? $"{Relative(full)} is in no Git repository");

    /// <summary>Refuses a path the open folder's repository has nothing of where it is another repository's file, naming that
    /// one, or in none: <paramref name="tool"/> changes the open folder's repository alone.</summary>
    private async Task RefuseElsewhereAsync(string full, string tool)
    {
        using FoundRepository found = await Session.RepositoryAtAsync(full);
        (VcsController vcs, Git repository) = Holding(found, full);
        if (vcs != Session.Vcs)
        {
            throw new ArgumentException($"{Relative(full)} is in another repository, {repository.Root}: {tool} changes the open folder's alone{(Session.Vcs.Repository is { } own ? $", {own.Root}" : string.Empty)}");
        }
    }

    /// <summary>git_status's changes in a folder of the repository, or all of them: a folder of untracked files as one entry,
    /// at most <see cref="AgentAnswers.MostFiles"/>, then how many more there are.</summary>
    private async Task<VcsStatus> VcsChangesAsync(VcsController vcs, Git repository, string? folder, bool branches)
    {
        string scope = folder is null || PathNames.IsUnder(repository.Root, folder) ? repository.Root : folder;
        IReadOnlyList<FileChange> changes = vcs.Changes;
        IReadOnlyList<string> untracked = changes.Any(c => c.Kind == ChangeKind.Unversioned) ? await repository.UntrackedFoldersAsync() : [];
        ConflictSides sides = vcs.Sides;
        VcsConflicts? conflicts = vcs.Conflicts.Count == 0 ? null : new VcsConflicts(sides.Description.English, sides.Yours, sides.Theirs,
            [.. vcs.Conflicts.Select(c => new VcsConflict(Relative(c.Path), sides.YoursHas(c) ? "modified" : "deleted", sides.TheirsHas(c) ? "modified" : "deleted"))]);
        (IReadOnlyList<ListedChange> listed, string? more) = AgentAnswers.Listed(AgentAnswers.Gathered(changes, untracked, scope), AgentAnswers.MostFiles,
            "change", "git_status with a folder's path lists its own");
        await Session.HeldBack.ReadAgainAsync();
        Dictionary<FileChange, string> held = [];
        foreach (ListedChange c in listed.Where(c => c.Files is null))
        {
            try
            {
                if (await HeldNowAsync(vcs, c.Change) is { } now)
                {
                    held[c.Change] = now is { Diff: { } diff, Hunks: { } part } && part.Count < diff.Hunks.Count ? "part" : "whole";
                }
            }
            catch (GitUnreadException unread)
            {
                held[c.Change] = $"not known: {unread.Message}";
            }
        }
        (IReadOnlyList<BranchInfo> named, string? moreNamed) = branches
            ? AgentAnswers.Listed(BranchLists.Ordered((await repository.RecentBranchesAsync()).Branches, window.BranchFavorites), AgentAnswers.MostFiles, "branch", "git_status takes any by its name") : ([], null);
        return new VcsStatus(vcs.Branch, [.. listed.Select(Listed)], conflicts, vcs.Merge.UnderWay?.English)
        {
            Repository = vcs == Session.Vcs ? null : repository.Root,
            More = more,
            Upstream = vcs.Upstream,
            Ahead = vcs.Divergence?.Ahead,
            Behind = vcs.Divergence?.Behind,
            Branches = branches ? [.. named.Select(b => new VcsBranch(b.Name, b.Kind.ToString().ToLowerInvariant(), b.IsCurrent ? true : null, b.Upstream, b.UpstreamGone ? true : null, b.CheckedOutElsewhere))] : null,
            MoreBranches = moreNamed,
        };

        VcsChange Listed(ListedChange c) => c.Files is { } files
            ? new VcsChange(Relative(c.Change.Path) + Path.DirectorySeparatorChar, "unversioned", null) { Files = files }
            : new VcsChange(Relative(c.Change.Path), c.Change.Kind.ToString().ToLowerInvariant(), c.Change.From is { } from ? Relative(from) : null, c.Change.Uncommittable?.English)
            {
                Staged = c.Change.HoldsStaged ? c.Change.Staged.ToString().ToLowerInvariant() : null,
                Held = held.GetValueOrDefault(c.Change),
            };
    }

    /// <summary>What the Commit window holds back of a change, which a commit naming no file leaves out.</summary>
    private Task<HeldNow?> HeldNowAsync(VcsController vcs, FileChange change) =>
        vcs.Repository is not { } repository || Session.HeldBack.Of(repository, change) is null
            ? Task.FromResult<HeldNow?>(null) : Session.HeldBack.NowAsync(vcs, change, vcs.Merge.CommitsWhole);

    private Task<string> VcsResolve(string path, string? take, string? text, CancellationToken cancel) => OnUi(cancel, async () =>
    {
        VcsController vcs = Session.Vcs;
        await vcs.Opened;
        await vcs.RefreshAsync();
        string full = Resolve(path);
        if (vcs.Conflicts.FirstOrDefault(c => c.Path == full) is not { } conflict)
        {
            await RefuseElsewhereAsync(full, McpTools.GitAct);
            throw new ArgumentException(vcs.Conflicts.Count == 0 ? "No file is in conflict" : $"{Relative(full)} is not in conflict; {string.Join(", ", vcs.Conflicts.Select(c => Relative(c.Path)))} are");
        }
        VcsOutcome done = (take, text) switch
        {
            ("yours" or "theirs", null) => await vcs.AcceptAsync([conflict], yours: take == "yours"),
            (null, { } merged) => await vcs.ResolveAsync(full, merged),
            _ => throw new ArgumentException("Give take (yours or theirs) or text, the merged file, not both"),
        };
        if (done.Problem is { } failed)
        {
            throw new InvalidOperationException(failed.English);
        }
        int left = vcs.Conflicts.Count;
        return left == 0 ? $"{Relative(full)} resolved; no conflicts are left" : $"{Relative(full)} resolved; {Plural.Of(left, "file")} {Plural.Agreeing(left, "is", "are")} still in conflict";
    });

    /// <summary>git_status of a file: its changes since its repository's last commit, as that was read just before, the
    /// repository named where it is not the open folder's.</summary>
    private async Task<string> VcsDiffAsync(VcsController vcs, Git repository, string full, CancellationToken cancel)
    {
        FileChange? change = vcs.Changes.FirstOrDefault(c => PathNames.Same(c.Path, full));
        string name = Named(full);
        // A renamed file's diff names where it was as well as where it is.
        string? from = change?.From is { } origin ? Named(origin) : null;
        // Git's own words for a change of mode come first, as its diff says it.
        string? mode = change?.Mode?.Unified;
        await vcs.KnownHeadAsync(full);
        if (await vcs.BinaryChangeAsync(full) is { } binary)
        {
            return Joined(mode, binary.Same ? null : binary.Unified(name, from));
        }
        // A side with no file (one new since the last commit, or one deleted) is /dev/null, as git names it.
        string? head = await vcs.HeadTextAsync(full);
        string? encoding = (await vcs.EncodingChangeAsync(full))?.English;
        bool breaksAlike = await vcs.BreaksStoredAlikeAsync(full);
        Passenger.App.Editors.OpenTexts texts = Editors.Texts();
        // Reading and comparing a large file would hold the person's window: the thread pool does both.
        (string diff, string? separators) = await BackgroundWork.Run(() =>
        {
            string? mine = texts.Text(full) ?? (File.Exists(full) ? string.Empty : null);
            return (LineDiff.Unified(head, mine, name, from, carriageReturns: !breaksAlike), LineDiff.SeparatorChanges(head ?? string.Empty, mine ?? string.Empty, breaksAlike)?.English);
        }, cancel);
        // What git's index holds of it, where it holds a change the person or a tool staged.
        string? staged = change is { HoldsStaged: true } && await vcs.IndexTextAsync(full) is { } index
            ? await BackgroundWork.Run(() => LineDiff.Unified(head, index, name, from, carriageReturns: !breaksAlike), cancel) : null;
        await Session.HeldBack.ReadAgainAsync();
        string? held;
        try
        {
            held = (change is null ? null : await HeldNowAsync(vcs, change)) switch
            {
                null => null,
                { Diff: { } whole, Hunks: { } part } when part.Count < whole.Hunks.Count =>
                    $"Held back in the Commit window, left out of a commit naming no file: {Plural.Listed([.. part.Select(PartialCommit.Placed)])}",
                _ => "Held back whole in the Commit window, left out of a commit naming no file",
            };
        }
        catch (GitUnreadException unread)
        {
            held = $"Some of its changes are held back in the Commit window, and which could not be read: {unread.Message}";
        }
        return Joined(held, mode, encoding, separators, diff.Length == 0 ? null : diff, staged is { Length: > 0 } ? $"Staged, git's index against the last commit:\n{staged}" : null);

        string Named(string path) => Session.Folder is { } folder && PathNames.Relative(path, folder) is { } below ? below : path;

        string Joined(params string?[] parts)
        {
            string said = parts.OfType<string>().ToArray() is { Length: > 0 } changes ? string.Join('\n', changes) : "No changes";
            return vcs == Session.Vcs ? said : $"In its own repository, {repository.Root}:\n{said}";
        }
    }

    [McpServerTool(Name = McpTools.GitCommit, Title = "Commit", Destructive = true), Description(
        "Commits the paths given (a folder's, every change under it, new files too), else all changes but the unversioned and those held back (saved first), each staged file as the index holds it, with message; amend changes the " +
        "last commit (with paths [], its message alone), push pushes after; signed and signed off as the Commit window does. lines maps a modified file to its lines to commit (\"3,12-14\", as git_status given " +
        "its path numbers its diff now), each changed line they name (a deletion beside one whole), the rest left uncommitted; with lines and no paths, only its files. " +
        "stage true stages the paths and lines given instead (false unstages them), each one Undo in the window. With movesFirst, where git would no " +
        "longer see a moved file as moved once committed with its edits, the moves go first in their own commit with that message. " +
        "Returns the commit (the moves' before it, where made) and how the push went; a refused push is an error with git's reason, the commit made all the same.")]
    public Task<string> VcsCommit(string? message = null, IReadOnlyList<string>? paths = null, Dictionary<string, string>? lines = null, bool amend = false, bool push = false,
        string? movesFirst = null, bool? stage = null, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        if (movesFirst?.Trim().Length == 0)
        {
            throw new ArgumentException("movesFirst is empty: it is the message of the moves' own commit", nameof(movesFirst));
        }
        VcsController vcs = Session.Vcs;
        await vcs.Opened;
        await vcs.RefreshAsync();
        // Every changed file by default, but those no commit takes here, each said with why.
        List<FileChange> passed = paths is null && lines is not { Count: > 0 } ? [.. vcs.Changes.Where(c => c.Kind is not ChangeKind.Unversioned && c.Uncommittable is not null)] : [];
        List<FileChange> chosen = paths is null
            ? lines is { Count: > 0 } ? [] : [.. vcs.Changes.Where(c => c.Kind is not ChangeKind.Unversioned && c.Uncommittable is null)]
            : [];
        foreach (string given in paths ?? [])
        {
            string full = Path.TrimEndingDirectorySeparator(Resolve(given));
            if (vcs.Changes.FirstOrDefault(c => PathNames.Same(c.Path, full)) is { } file)
            {
                chosen.Add(file);
                continue;
            }
            // A folder's path is every change under it, as git_status lists them there, its new files among them.
            FileChange[] under = [.. vcs.Changes.Where(c => PathNames.IsUnder(c.Path, full) || c.From is { } from && PathNames.IsUnder(from, full))];
            if (under.Length == 0)
            {
                await RefuseElsewhereAsync(full, McpTools.GitCommit);
                throw new ArgumentException($"{Relative(full)} has no changes to commit");
            }
            chosen.AddRange(under.Where(c => c.Uncommittable is null));
            passed.AddRange(under.Where(c => c.Uncommittable is not null));
        }
        chosen = [.. chosen.Distinct()];
        passed = [.. passed.Distinct()];
        Dictionary<string, PartialCommit> partial = new(PathNames.Comparer);
        // Each file whose every change the lines name: whole, but where a part of it is staged, which would go in alone.
        Dictionary<string, PartialCommit> whole = new(PathNames.Comparer);
        Dictionary<FileChange, PartialCommit> parts = [];
        List<string> left = [.. passed.Select(c => $"{Relative(c.Path)} ({c.Uncommittable?.English})")];
        foreach ((string given, string ranges) in lines ?? [])
        {
            string full = Resolve(given);
            if (vcs.Changes.FirstOrDefault(c => PathNames.Same(c.Path, full)) is not { } change)
            {
                await RefuseElsewhereAsync(full, McpTools.GitCommit);
                throw new ArgumentException($"{Relative(full)} has no changes to commit");
            }
            if (change.Uncommittable is { } uncommittable)
            {
                throw new ArgumentException(uncommittable.English);
            }
            if (!chosen.Contains(change))
            {
                chosen.Add(change);
            }
            PartialCommit some = await ChosenChangesAsync(vcs, change, ranges);
            if (some.Hunks.SequenceEqual(some.Diff.Hunks))
            {
                whole[full] = some;
            }
            else
            {
                partial[full] = some;
                parts[change] = some;
                int rest = some.Diff.Hunks.Count(h => !some.Hunks.Contains(h));
                left.Add($"{Plural.Of(rest, "change")} of {Relative(full)}");
            }
        }
        if (stage is { } staging)
        {
            return await StagedForAgentAsync(vcs, [.. chosen.Where(c => !parts.ContainsKey(c))], parts, staging);
        }
        // With nothing named, what the Commit window holds back stays out as its commit leaves it out, whole in a merge's commit.
        if (paths is null && lines is not { Count: > 0 })
        {
            await Session.HeldBack.ReadAgainAsync();
            foreach (FileChange change in chosen.ToArray())
            {
                if (await HeldNowAsync(vcs, change) is not { } held)
                {
                    continue;
                }
                if (held is not { Diff: { } diff, Hunks: { } kept } || kept.Count == diff.Hunks.Count)
                {
                    chosen.Remove(change);
                    left.Add($"{Relative(change.Path)} (held back in the Commit window)");
                }
                else
                {
                    partial[change.Path] = new PartialCommit(diff, [.. diff.Hunks.Where(h => !kept.Contains(h))], change.From);
                    left.Add($"{Plural.Of(kept.Count, "change")} of {Relative(change.Path)} (held back in the Commit window)");
                }
            }
        }
        foreach (FileChange change in chosen.Where(c => vcs.GoesInAsStaged(c, partial) && whole.ContainsKey(c.Path)))
        {
            partial[change.Path] = whole[change.Path];
        }
        // A file staged in part goes in as the index holds it, as the Commit window commits it, the rest left.
        left.AddRange(chosen.Where(c => c.Staged == StagedState.Part && vcs.GoesInAsStaged(c, partial)).Select(c => $"{Relative(c.Path)}'s changes not staged"));
        // The moves go first only where git would lose one, as the Commit window offers it.
        string? first = movesFirst is not null && !amend && (await vcs.LostMovesAsync(chosen, partial)).Count > 0 ? movesFirst : null;
        AgentCall.Say($"Committing {Plural.Of(chosen.Count, "file")}{(first is null ? string.Empty : ", their moves first")}{(push ? " and pushing" : string.Empty)}");
        CommitResult result = await vcs.CommitAsync(chosen, message ?? string.Empty, amend, push, ask: false, signing: new CommitSigning(SignOff: vcs.SignOff),
            partial: partial, movesFirst: first);
        if (!result.Commit.Succeeded)
        {
            // A rebase stopped for conflicts goes on by its own action, which an agent runs by its id.
            throw new InvalidOperationException(vcs.Merge is { Operation: MergeOperation.Rebase, Stop: null }
                ? $"{result.Commit.Message} (ide_action {AppActions.ContinueRebase} and {AppActions.AbortRebase})"
                : chosen.Count == 0 && left.Count > 0 && result.Commit.Message == Refusals.NoFilesChosenToCommit.English ? $"{result.Commit.Message}: {Plural.Listed(left)}"
                : result.Commit.Message);
        }
        string made = result.Made is { } head ? $"{head.Short} {head.Subject}" : result.Commit.Message;
        if (result.Moves is { } moves)
        {
            made = $"{moves.Short} {moves.Subject} (the moves), then {made}";
        }
        if (left.Count > 0)
        {
            made = $"{made}; left uncommitted: {Plural.Listed(left)}";
        }
        return result.Push switch
        {
            null => made,
            { Succeeded: true } pushed => $"{made}; {pushed.Message}",
            { } refused => throw new InvalidOperationException($"Committed {made}, but the push did not go: {refused.Message}"),
        };
    });

    /// <summary>git_commit's stage: the files named staged or unstaged whole, and the lines named of each file, each one command
    /// of Undo in the window, said as the window says it.</summary>
    private async Task<string> StagedForAgentAsync(VcsController vcs, IReadOnlyList<FileChange> whole, IReadOnlyDictionary<FileChange, PartialCommit> parts, bool stage)
    {
        if (vcs.WhyNotStage([.. whole, .. parts.Keys]) is { } refused)
        {
            throw new ArgumentException(refused.English);
        }
        string verb = stage ? "Stage" : "Unstage";
        List<string> said = [];
        if (whole.Count > 0)
        {
            string[] paths = [.. whole.SelectMany(c => c.From is { } from ? new[] { c.Path, from } : [c.Path])];
            said.Add(Done(await window.IndexChangedAsync(Core.Words.Verbatim($"{verb} {Plural.Listed([.. whole.Select(c => c.Name)])}"), paths, () => vcs.StageAsync(whole, stage))));
        }
        foreach ((FileChange change, PartialCommit chosen) in parts)
        {
            string[] paths = change.From is { } from ? [change.Path, from] : [change.Path];
            Core.Words part = VcsController.Said(chosen.Diff, chosen.Hunks);
            said.Add(Done(await window.IndexChangedAsync(stage ? VcsWords.StageChangesOf(part, Core.Words.Verbatim(change.Name)) : VcsWords.UnstageChangesOf(part, Core.Words.Verbatim(change.Name)), paths,
                () => stage ? vcs.StageChangesAsync(change.Path, chosen) : vcs.UnstageChangesAsync(change, chosen.Diff, chosen.Hunks))));
        }
        return string.Join("; ", said);

        static string Done(VcsOutcome outcome) => outcome.Succeeded ? outcome.Message : throw new InvalidOperationException(outcome.Message);
    }

    /// <summary>The changes of a file that git_commit's lines touch, as the Commit window's partial commit chooses them, of
    /// the file's text as the editor holds it (saved before the commit). Refused, saying why, where the file's changes cannot go in apart or the lines touch none of them.</summary>
    private async Task<PartialCommit> ChosenChangesAsync(VcsController vcs, FileChange change, string ranges)
    {
        string name = Relative(change.Path);
        if (!change.ChangesApart || await vcs.BinaryChangeAsync(change.Path) is not null)
        {
            throw new ArgumentException($"{name} is {change.Kind.ToString().ToLowerInvariant()}{(change.Mode is null ? string.Empty : ", its mode changed")}: "
                + "only a modified text file's changes go in apart; commit it whole with paths");
        }
        FileDiff diff = await vcs.WorkingDiffAsync(change.Path);
        (IReadOnlyList<DiffHunk> hunks, string? why) = PartialCommit.Touched(diff, ranges);
        return why is not null ? throw new ArgumentException($"{name}: {why} (git_status {name} shows them)")
            : new PartialCommit(diff, hunks, change.From);
    }

    private Task<ModelContextProtocol.Protocol.CallToolResult> VcsLog(int count, string? path, int? startLine, int? endLine,
        string? before, string? branch, bool files, CancellationToken cancel) => OnUi(cancel, async () =>
    {
        await Session.Vcs.Opened;
        string? full = path is null ? null : Resolve(path);
        using FoundRepository found = full is null ? new FoundRepository(Session.Vcs, null) : await Session.RepositoryAtAsync(full);
        (VcsController vcs, Git repository) = full is null
            ? (Session.Vcs, Session.Vcs.Repository ?? throw new InvalidOperationException(Session.Vcs.NoRepository.English)) : Holding(found, full);
        if (count < 1)
        {
            throw new ArgumentException($"count is {Numbers.Said(count)}: git_status lists 1 or more", nameof(count));
        }
        int most = Math.Min(count, 500);
        (int, int)? lines = (startLine, endLine) switch
        {
            (null, null) => null,
            (int first, int last) when path is not null && first >= 1 && last >= first => (first - 1, last - 1),
            _ => throw new ArgumentException("startLine and endLine come together, with a path, from 1 and the last at or after the first"),
        };
        if (branch is not null && lines is not null)
        {
            throw new ArgumentException("startLine and endLine number the checked out branch's file: leave branch out with them", nameof(branch));
        }
        IReadOnlyList<string>? revisions = branch is null ? null : [(await RefNamedAsync(repository, branch)).Ref.FullName];
        string? after = before is null ? null : await repository.CommitNamedAsync(before)
            ?? throw new ArgumentException($"before names {before}, which is no commit here: it takes the hash of a commit git_status listed", nameof(before));
        IReadOnlyDictionary<string, CommitSignature?> signatures;
        if (full is null)
        {
            if (files)
            {
                IReadOnlyList<HistoryCommit> changed = After(await repository.LogWithFilesAsync(await ReadingAsync(revisions), revisions), h => h.Commit.Hash);
                signatures = await vcs.Signatures.ReadAsync(repository, [.. changed.Select(h => h.Commit.Hash)]);
                return Held([.. changed.Select(h => Commit(h.Commit, h.Changes))], "commit", "a path narrows them to a file's or folder's", readOn: ReadOn);
            }
            IReadOnlyList<CommitInfo> commits = After(await repository.LogAsync(await ReadingAsync(revisions), revisions), c => c.Hash);
            signatures = await vcs.Signatures.ReadAsync(repository, [.. commits.Select(c => c.Hash)]);
            return Held([.. commits.Select(c => Commit(c, null))], "commit", "a path narrows them to a file's or folder's", readOn: ReadOn);
        }
        // Lines past the file's end are no lines at all, never ones not committed yet.
        if (lines is (_, int lastAsked) && !Directory.Exists(full)
            && (Editors.Find(full) is { HoldsText: true } open ? open.Text.Snapshot : Passenger.App.Editors.EditorArea.Read(full)) is { } text
            && lastAsked >= text.LineCount)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{Relative(full)} has {Plural.Of(text.LineCount, "line")}, as code_read numbers them: endLine {lastAsked + 1} is past its end"), nameof(endLine));
        }
        // Read now, so a rename made a moment ago is followed to where the last commit has the file.
        await vcs.RefreshAsync();
        HistoryScope scope = await window.HistoryScopeAsync(vcs, full, lines);
        IReadOnlyList<HistoryCommit> history = After(await repository.HistoryAsync(scope, await ReadingAsync(revisions ?? ["HEAD"]), revisions), h => h.Commit.Hash);
        signatures = await vcs.Signatures.ReadAsync(repository, [.. history.Select(h => h.Commit.Hash)]);
        return Held([.. history.Select(h => Commit(h.Commit, h.Changes))], "commit", "a path within narrows them to its own", readOn: ReadOn);

        // How many commits to read: count's, and with before every one that may come before it in the log of those revisions.
        async Task<int> ReadingAsync(IReadOnlyList<string>? of) => after is null ? most
            : await repository.LogDepthAsync(after, of) is int depth ? depth + most
            : throw new ArgumentException($"before names {before}, which is no commit here", nameof(before));

        // The commits after before's, at most count of them; those read where none is asked.
        IReadOnlyList<T> After<T>(IReadOnlyList<T> read, Func<T, string> hash)
        {
            if (after is null)
            {
                return read;
            }
            for (int at = 0; at < read.Count; at++)
            {
                if (hash(read[at]) == after)
                {
                    return [.. read.Skip(at + 1).Take(most)];
                }
            }
            throw new ArgumentException($"{before} is no commit of the history git_status lists{(path is null ? string.Empty : $" of {path}{(lines is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" lines {startLine} to {endLine}"))}")}", nameof(before));
        }

        static string ReadOn(VcsCommit last) => $"before {last.Hash} reads on";

        VcsCommit Commit(CommitInfo commit, IReadOnlyList<FileChange>? changes)
        {
            (IReadOnlyList<FileChange> listed, string? more) = changes is null ? ([], null)
                : AgentAnswers.Listed(changes, MostCommitFiles, "file", "git_status with a path within lists its own");
            return new(commit.Short, commit.Subject, commit.Author,
                Moments.Said(commit.Time),
                commit.Refs,
                changes is null ? null : [.. listed.Select(c => new VcsChange(Relative(c.Path), c.Kind.ToString().ToLowerInvariant(), c.From is { } from ? Relative(from) : null))])
            {
                Signature = signatures.GetValueOrDefault(commit.Hash)?.Said.English,
                More = more,
            };
        }
    });

    /// <summary>The branch or tag an agent names, as git lists them: a local branch before a remote's and a tag of its name; refused,
    /// naming the local branches, where there is none.</summary>
    private static async Task<BranchInfo> RefNamedAsync(Git repository, string name)
    {
        IReadOnlyList<BranchInfo> all = (await repository.RecentBranchesAsync()).Branches;
        return all.Where(b => b.Name == name || b.Ref.FullName == name).OrderBy(b => b.Kind).FirstOrDefault() ?? throw NoBranch(name, all);
    }

    private static InvalidOperationException NoBranch(string name, IReadOnlyList<BranchInfo> all, string then = "") =>
        new($"No branch {name} is here{then}; the local branches are {AgentAnswers.Named([.. all.Where(b => b.Kind == RefKind.Local).Select(b => b.Name)], "branch", "git_status with branches lists them")}");

    /// <summary>How many of a commit's files git_status names.</summary>
    private const int MostCommitFiles = 20;

    private Task<string> VcsCheckout(string branch, bool create, string changes, CancellationToken cancel) => OnUi(cancel, async () =>
    {
        if (changes is not ("bring" or "stash"))
        {
            throw new ArgumentException($"No changes '{changes}'; there are bring and stash", nameof(changes));
        }
        VcsController vcs = Session.Vcs;
        await vcs.Opened;
        // A branch named that git has not, nor a remote's of that name it would track, is said in words an agent goes on from.
        IReadOnlyList<BranchInfo> all = create ? [] : (await vcs.RecentBranchesAsync()).Branches;
        BranchInfo? named = all.Where(b => b.Name == branch).OrderBy(b => b.Kind).FirstOrDefault();
        if (all.Count > 0 && named is null && !all.Any(b => b.Kind == RefKind.Remote && b.Name.EndsWith($"/{branch}", StringComparison.Ordinal)))
        {
            throw NoBranch(branch, all, ": create true makes it from the head");
        }
        // Refused before anything is saved: a checkout writing out a file git stores through a filter that cannot run here.
        if (!create && await (named is null ? vcs.WhyNotCheckoutAsync(branch) : vcs.WhyNotCheckoutRefAsync(named, all)) is { } refused)
        {
            throw new InvalidOperationException(refused.English);
        }
        AgentCall.Say($"Checking out {branch}");
        Func<Task<VcsOutcome>> checkout = create ? () => vcs.NewBranchAsync(branch)
            // A remote's branch or a tag as the window checks one out: the local branch tracking it, or the tag's commit.
            : () => named is null ? vcs.CheckoutAsync(branch) : vcs.CheckoutRefAsync(named, all);
        StashInfo? stashed = null;
        VcsOutcome switched;
        if (changes == "stash" && (await vcs.ChangesSavedAsync()).Changes.Count > 0)
        {
            (switched, stashed) = await vcs.StashedCheckoutAsync(branch, checkout);
        }
        else
        {
            switched = await checkout();
        }
        if (switched.Problem is { } failed)
        {
            throw new InvalidOperationException(failed.English);
        }
        return stashed is null ? $"On {vcs.Branch}" : $"On {vcs.Branch}; the changes were stashed as stash@{{0}} ({stashed.Message})";
    });

    private Task<IReadOnlyList<StashSummary>> VcsStash(string action, string message, int index, string? commit, CancellationToken cancel) => OnUi<IReadOnlyList<StashSummary>>(cancel, async () =>
    {
        VcsController vcs = Session.Vcs;
        await vcs.Opened;
        if (vcs.Repository is null)
        {
            throw new InvalidOperationException(vcs.NoRepository.English);
        }
        if (action != "list")
        {
            IReadOnlyList<StashInfo> before = await vcs.StashesAsync();
            bool byCommit = !string.IsNullOrEmpty(commit);
            StashInfo? stash = byCommit
                ? before.FirstOrDefault(s => s.Commit.StartsWith(commit!, StringComparison.OrdinalIgnoreCase))
                : before.FirstOrDefault(s => s.Index == index);
            if (action != "push" && stash is null)
            {
                throw new InvalidOperationException(byCommit
                    ? $"No stash in the list has commit {commit}: it was popped or dropped since the list was read, or never was a stash"
                    : string.Create(CultureInfo.InvariantCulture, $"No stash {index}; there are {Numbers.Said(before.Count)}"));
            }
            // Refused before anything is saved: a stash or unstash of a file stored through a filter that cannot run here.
            if (action == "push")
            {
                await vcs.RefreshAsync();
            }
            if ((action == "push" ? vcs.WhyNotStash : action is "pop" or "apply" ? await vcs.WhyNotUnstashAsync(stash!) : null) is { } refused)
            {
                throw new InvalidOperationException(refused.English);
            }
            await SaveLandedAsync(cancel);
            VcsOutcome done = action switch
            {
                "push" => await vcs.StashAsync(message),
                "pop" or "apply" => await vcs.UnstashAsync(stash!, action == "pop"),
                "drop" => await window.DropStashAsync(stash!, vcs),
                _ => throw new UnreachableException($"No stash action is {action}"),
            };
            if (done.Problem is { } failed)
            {
                throw new InvalidOperationException(failed.English);
            }
        }
        return [.. (await vcs.StashesAsync()).Select(s => new StashSummary(s.Index, GitHashes.Short(s.Commit), s.Message, s.Time))];
    });

    // Packages

    [McpServerTool(Name = McpTools.NugetSearch, Title = "Search NuGet", ReadOnly = true), Description(
        "Packages a query finds on the feeds nuget.config enables (or feed), each with its newest version, downloads, feeds, " +
        "and each version, newest or in a project, that is vulnerable or deprecated, with why; one found alone " +
        "with its license, pages, release notes and dependencies too. With no query, project's packages (or every one's) with their updates. In a Unity project, the " +
        "registries of Packages/manifest.json (feed, one by name); the Unity registry finds whole names only.")]
    public Task<object> NuGetSearch(string? query = null, bool prerelease = false,
        [Description("A feed's name")] string? feed = null, string? project = null,
        CancellationToken cancel = default) => OnUi<object>(cancel, async () =>
    {
        FolderPackages packages = Session.Packages;
        if (string.IsNullOrWhiteSpace(query))
        {
            return await PackagesHadAsync(packages, project is null ? null : Project(project), prerelease, feed, cancel);
        }
        if (project is not null)
        {
            throw new ArgumentException("project lists what it has: give it with no query");
        }
        if (await packages.UnityListedAsync() is { } unity)
        {
            return await UnitySearchAsync(unity, query, prerelease, feed, cancel);
        }
        IReadOnlyList<PackageSummary> found = await (await packages.FeedAsync(feed)).SearchAsync(query, prerelease, cancel);
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed = await packages.InstalledAsync();
        Dictionary<string, string> names = packages.Projects.ToDictionary(p => p.Path, p => p.Name, PathNames.Comparer);
        // Each version asked of a package, with the projects that have it: the newest found, and the projects' own.
        Dictionary<string, List<(string Version, List<string> Projects)>> asked = new(StringComparer.OrdinalIgnoreCase);
        foreach (PackageSummary package in found)
        {
            List<(string Version, List<string> Projects)> versions = asked[package.Id] = [(package.Version, [])];
            foreach ((string path, IReadOnlyList<InstalledVersion> at) in installed.GetValueOrDefault(package.Id) ?? [])
            {
                foreach (string version in at.Select(v => v.Version).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    int i = versions.FindIndex(v => v.Version.Equals(version, StringComparison.OrdinalIgnoreCase));
                    if (i < 0)
                    {
                        versions.Add((version, []));
                        i = versions.Count - 1;
                    }
                    versions[i].Projects.Add(names.GetValueOrDefault(path) ?? Path.GetFileNameWithoutExtension(path));
                }
            }
        }
        AgentCall.Say("Reading which of the versions found are vulnerable or deprecated");
        string? details = found is [{ } one] ? Details(await packages.DetailsAsync(await packages.FeedAsync(feed), one.Id, one.Version)) : null;
        VulnerabilityData known = await packages.VulnerabilitiesAsync();
        (string Id, string Version)[] each = [.. asked.SelectMany(a => a.Value.Select(v => (a.Key, v.Version)))];
        await packages.DeprecationsReadAsync(each);
        AgentCall.Say(null);
        IReadOnlyList<string> unread = packages.DeprecationsUnknown(each);
        return found.Select(p => Found(p, asked[p.Id], known, unread, packages) with { Details = details }).ToArray();
    });

    /// <summary>The packages a project references, or every project's, each at its versions with the newest its feeds offer where
    /// that is newer, as the NuGet window's Updates tab moves it, and what is known against the versions had; a Unity project's
    /// as its manifest lists them.</summary>
    private async Task<object> PackagesHadAsync(FolderPackages packages, ProjectModel? only, bool prerelease, string? feed, CancellationToken cancel)
    {
        if (await packages.UnityListedAsync() is { } unity)
        {
            return unity.Problem is { } problem ? throw new RefusedException(problem)
                : unity.Packages.Select(p => new PackageHad(p.Name, [p.Version])).ToArray();
        }
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed = await packages.InstalledAsync();
        IReadOnlyList<ListedProject> projects = ListedProject.Of(packages.Projects.Where(p => only is null || p.Path == only.Path));
        (string Id, (ListedProject Project, IReadOnlyList<InstalledVersion> At)[] Had)[] each = [.. installed
            .Select(i => (i.Key, projects.Where(p => i.Value.ContainsKey(p.Path)).Select(p => (p, i.Value[p.Path])).ToArray())).Where(i => i.Item2.Length > 0).OrderBy(i => i.Key, StringComparer.OrdinalIgnoreCase)];
        AgentCall.Say("Asking the feeds for newer versions");
        IPackageFeed asked = await packages.FeedAsync(feed);
        VulnerabilityData known = await packages.VulnerabilitiesAsync();
        (string, string)[] versions = [.. each.SelectMany(e => e.Had.SelectMany(h => h.At).Select(v => v.Version).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Select(v => (e.Id, v)))];
        await packages.DeprecationsReadAsync(versions);
        IReadOnlyList<string> unread = packages.DeprecationsUnknown(versions);
        List<PackageHad> listed = [];
        foreach ((string Id, (ListedProject Project, IReadOnlyList<InstalledVersion> At)[] Had)[] batch in each.Chunk(4))
        {
            listed.AddRange(await Task.WhenAll(batch.Select(async package =>
            {
                (FeedVersions? answer, string? failed) = await AnsweredAsync(asked, package.Id, cancel);
                string[] updates = answer is null ? [] : By(package.Had.SelectMany(h => FolderPackages.UpdatesOf(h.Project.Project, package.Id, h.At, answer, prerelease)
                    .Select(u => (u.Within is { } within ? $"{u.Version} for {string.Join(", ", within)}" : u.Version, h.Project))));
                string[] had = [.. package.Had.SelectMany(h => h.At).Select(v => v.Version).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
                string[] vulnerable = [.. had.Select(v => (Version: v, Advisories: known.Of(package.Id, v))).Where(v => v.Advisories.Count > 0).Select(v => $"{v.Version}: {Vulnerability(v.Advisories)}")];
                string[] deprecated = [.. had.Select(v => (Version: v, Said: packages.DeprecationOf(package.Id, v))).Where(v => v.Said is not null).Select(v => $"{v.Version}: {Deprecated(v.Said!)}")];
                return new PackageHad(package.Id, By(package.Had.SelectMany(h => h.At.Select(v => v.Shown ?? "no version").Distinct(StringComparer.OrdinalIgnoreCase).Select(v => (v, h.Project)))))
                {
                    Updates = updates.Length > 0 ? updates : null,
                    Vulnerable = vulnerable.Length > 0 ? vulnerable : null,
                    Deprecated = deprecated.Length > 0 ? deprecated : null,
                    Unknown = string.Join("; ", new[] { failed, Unknown(known, unread) }.OfType<string>()) is { Length: > 0 } unknown ? unknown : null,
                };
            })));
        }
        AgentCall.Say(null);
        (IReadOnlyList<PackageHad> kept, string? more) = AgentAnswers.Within(listed, Size, AgentAnswers.MostCharacters, "package", "name a project");
        string? unseen = only is null ? ProjectLeftOut.Without(packages.LeftOut())?.English : null;
        if (AgentCall.Current is { } call && string.Join(". ", new[] { more, unseen is null ? null : Masked(unseen) }.OfType<string>()) is { Length: > 0 } left)
        {
            call.LeftOut = left;
        }
        return kept;

        // Each version once, with the projects it is of where every project was asked of.
        string[] By(IEnumerable<(string Version, ListedProject Project)> all) =>
            [.. all.GroupBy(v => v.Version, v => v.Project, StringComparer.OrdinalIgnoreCase).Select(g => only is not null ? g.Key : $"{g.Key} ({string.Join(", ", g.Select(p => p.Named.English))})")];

        static async Task<(FeedVersions? Answer, string? Failed)> AnsweredAsync(IPackageFeed feed, string id, CancellationToken cancel)
        {
            try
            {
                return ((await feed.VersionsEachAsync(id, prerelease: true, cancel)).Answered(), null);
            }
            catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
            {
                return (null, $"updates: {RefusedException.Of(failed).English}");
            }
        }
    }

    /// <summary>A version's details as nuget_search says them: its license, project page, release notes and dependencies
    /// by framework, that it states none, or the feeds that could not say.</summary>
    private static string Details(FeedDetails read)
    {
        if (read.Found is not { } found)
        {
            return read.Failed.Count > 0 ? $"not read: {string.Join("; ", read.Failed.Select(f => $"{f.Feed}: {f.Problem.English}"))}" : "no feed gave them";
        }
        if (found.StatesNothing)
        {
            return "states no license, project page, release notes or dependencies";
        }
        List<string> said = [];
        if (found.License is { } license)
        {
            said.Add($"license: {license.Expression ?? (license.File is { } file ? $"the file {file} in the package" : license.Page?.Address)}");
        }
        if (found.ProjectPage is { } page)
        {
            said.Add($"project page: {page.Address}");
        }
        if (found.ReleaseNotes is { } notes)
        {
            said.Add($"release notes: {AgentAnswers.Notes(notes)}");
        }
        if (found.Dependencies.Groups.Count > 0)
        {
            said.Add("dependencies: " + string.Join("; ", found.Dependencies.Groups.Select(g => $"{DependencyGroups.ShortName(g) ?? "any framework"}: "
                + (g.Packages.Count == 0 ? "none" : string.Join(", ", g.Packages.Select(p => $"{p.Id} {VersionRange.Said(p.Range).English}"))))));
        }
        return string.Join("; ", said);
    }

    /// <summary>A package found as nuget_search answers it: each version asked with a known vulnerability, or its owner
    /// deprecated, said with the projects that have it, and the feeds that could not say.</summary>
    private static PackageFound Found(PackageSummary package, List<(string Version, List<string> Projects)> versions, VulnerabilityData known,
        IReadOnlyList<string> unread, FolderPackages packages)
    {
        static string Of((string Version, List<string> Projects) at) => at.Projects.Count == 0 ? at.Version : $"{at.Version} ({string.Join(", ", at.Projects)})";
        List<string> vulnerable = [];
        List<string> deprecated = [];
        foreach ((string Version, List<string> Projects) at in versions)
        {
            if (known.Of(package.Id, at.Version) is { Count: > 0 } advisories)
            {
                vulnerable.Add($"{Of(at)}: {Vulnerability(advisories)}");
            }
            if (packages.DeprecationOf(package.Id, at.Version) is { } deprecation)
            {
                deprecated.Add($"{Of(at)}: {Deprecated(deprecation)}");
            }
        }
        return new PackageFound(package.Id, package.Version, package.Description, package.Authors, package.Downloads, package.Feeds)
        {
            Vulnerable = vulnerable.Count > 0 ? vulnerable : null,
            Deprecated = deprecated.Count > 0 ? deprecated : null,
            Unknown = Unknown(known, unread),
        };
    }

    /// <summary>A vulnerable version's word, as the package tools say it: its gravest advisory's severity and page, and how
    /// many more advisories there are.</summary>
    private static string Vulnerability(IReadOnlyList<Advisory> advisories) =>
        $"{advisories[0].Severity.ToString().ToLowerInvariant()} severity, {advisories[0].Address}"
            + (advisories.Count > 1 ? $" (and {Plural.Of(advisories.Count - 1, "more advisory", "more advisories")})" : string.Empty);

    /// <summary>A deprecated version's word, as the package tools say it: why, what to use instead and its owner's words.</summary>
    private static string Deprecated(Deprecation deprecation) => deprecation.Why.English
        + (deprecation.Instead is { } instead ? $"; use {instead.English} instead" : string.Empty)
        + (deprecation.Message.Length > 0 ? $"; {deprecation.Message}" : string.Empty);

    /// <summary>The feeds that could not say whether a version is vulnerable or deprecated; null where all said.</summary>
    private static string? Unknown(VulnerabilityData known, IReadOnlyList<string> unread)
    {
        List<string> unknown = [];
        if (known.Failed.Count > 0)
        {
            unknown.Add($"vulnerabilities: {string.Join(", ", known.Failed.Select(f => f.Feed))} did not answer");
        }
        if (unread.Count > 0)
        {
            unknown.Add($"deprecations: {string.Join(", ", unread)} did not answer");
        }
        return unknown.Count > 0 ? string.Join("; ", unknown) : null;
    }

    [McpServerTool(Name = McpTools.NugetInstall, Title = "Install or remove a package", Destructive = true), Description(
        "Adds a package to project at a version (else the newest the feeds' minimum publish age lets be chosen, a prerelease only " +
        "where project has one), or moves it to that version, from the folder's enabled nuget.config feeds, and restores; with remove, takes " +
        "it out. Answers the version installed, the files it changed, and whether that version is vulnerable, with the one that fixes it, or deprecated. " +
        "Moving one of EF Core's packages moves the project's others with it (with); another maker's provider it leaves behind " +
        "stays as it is, said with the version that fits. With framework, its own central version, else a reference there alone, as fixes a " +
        "vulnerable version it gets through other packages; the others stay. In a Unity project, the " +
        "package's line of Packages/manifest.json (a version, file: path or Git address), which Unity resolves; project is ignored.")]
    public Task<PackageChange> NuGetInstall(string project, string id, string? version = null, bool remove = false,
        [Description("A framework the project builds for, or several separated by ;")] string? framework = null, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        if (await Session.Packages.UnityListedAsync() is { } unity)
        {
            return await UnitySetAsync(unity, id, version, remove, cancel);
        }
        ProjectModel chosen = Project(project);
        string[] frameworks = framework?.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        if (remove && frameworks.Length > 0)
        {
            throw new ArgumentException("remove takes the package out of every framework: omit framework");
        }
        if (remove)
        {
            AgentCall.Follow(window.Actions.Work, FolderPackages.Changing);
            PackageOutcome removed = await Session.Packages.RemoveAsync(chosen, id);
            return new PackageChange(id, null, chosen.Name, Changed(removed)) { Said = SaidOf(removed, chosen, id) };
        }
        AgentCall.Say($"Finding {id} on the folder's feeds");
        IPackageFeed feeds = await Session.Packages.FeedAsync(null);
        FeedVersions? found = version is not null ? null : (await feeds.VersionsEachAsync(id, prerelease: true, cancel)).Answered();
        string at = version ?? (FolderPackages.OwnIn(chosen, id, frameworks) is { } own ? NewestOf(id, found!, own) : Newest(id, found!, await Session.Packages.HadAsync(chosen, id), feeds.Name));
        AgentCall.Say(null);
        AgentCall.Follow(window.Actions.Work, FolderPackages.Changing);
        if (frameworks.Length > 0)
        {
            PackageOutcome fixing = await Session.Packages.InstallAsync(chosen, id, at, frameworks: frameworks);
            return await WarnedAsync(new PackageChange(id, at, chosen.Name, Changed(fixing)) { Said = SaidOf(fixing, chosen, id) }, feeds, found, cancel);
        }
        EfUpdate weighed = await window.Migrations.UpdateAsync(chosen, id, at, null, cancel);
        PackageOutcome? put = weighed.AsAsked ? await Session.Packages.InstallAsync(chosen, id, at) : null;
        if (put is { Kept: not null })
        {
            // Each framework keeps its own version, so none is the one put in.
            return new PackageChange(id, null, chosen.Name, Changed(put)) { Said = SaidOf(put, chosen, id, weighed.Said?.English) };
        }
        PackageChange done = put is not null
            ? new PackageChange(id, at, chosen.Name, Changed(put)) { Said = SaidOf(put, chosen, id, weighed.Said?.English) }
            : weighed.Outcome is { } made ? new PackageChange(id, at, chosen.Name, Changed(made)) { With = weighed.With.Count > 0 ? weighed.With : null, Said = weighed.Said?.English }
            : throw new RefusedException(weighed.Said ?? Refusals.SolutionClosed);
        return await WarnedAsync(done, feeds, found, cancel);
    });

    /// <summary>nuget_search in a Unity project: what the registries its manifest names find, or the one named.</summary>
    private async Task<IReadOnlyList<PackageFound>> UnitySearchAsync(UnityListing unity, string query, bool prerelease, string? feed, CancellationToken cancel)
    {
        if (unity.Problem is { } unread)
        {
            throw new RefusedException(unread);
        }
        IReadOnlyList<(Core.Words Name, string Url)> registries = feed is null ? unity.Registries
            : [.. unity.Registries.Where(r => r.Name.English.Equals(feed, StringComparison.OrdinalIgnoreCase) || UnityRegistries.Same(r.Url, feed))];
        if (registries.Count == 0)
        {
            throw new ArgumentException($"The Unity project's manifest names no registry {feed}; it names {string.Join(", ", unity.Registries.Select(r => r.Name.English))}");
        }
        (IReadOnlyList<(UnityRegistryPackage Package, string Registry)> found, IReadOnlyList<Words> problems) =
            await Session.Packages.UnitySearchAsync(unity, registries, query, prerelease, cancel);
        if (found.Count == 0 && problems.Count > 0)
        {
            throw new RefusedException(problems.Aggregate(Clauses.Then));
        }
        return [.. found.Select(f => new PackageFound(f.Package.Name, f.Package.Version, f.Package.Description, string.Empty, 0,
            [unity.NameOf(f.Registry).English]))];
    }

    /// <summary>nuget_install in a Unity project: the package's manifest line set, at the newest version its registry has
    /// that the project's editor takes where none is given, or taken out.</summary>
    private async Task<PackageChange> UnitySetAsync(UnityListing unity, string id, string? version, bool remove, CancellationToken cancel)
    {
        if (unity.Problem is { } unread)
        {
            throw new RefusedException(unread);
        }
        string? given = remove ? null : version;
        if (!remove && given is null)
        {
            AgentCall.Say($"Finding {id} on {unity.Manifest.RegistryOf(id)}");
            (UnityPackageDocument? document, Words? why) = await Session.Packages.UnityDocumentAsync(unity, id, cancel);
            given = document?.NewestFor(unity.Editor, prerelease: false)
                ?? throw new RefusedException(why ?? UnityPackagesWords.NotInRegistry(Core.Words.Verbatim(id), unity.NameOf(unity.Manifest.RegistryOf(id))));
            AgentCall.Say(null);
        }
        AgentCall.Follow(window.Actions.Work, FolderPackages.Changing);
        return new PackageChange(id, given, Path.GetFileName(unity.Project), Changed(await Session.Packages.UnitySetAsync(unity, id, given)));
    }

    /// <summary>The version of a package nuget_install takes where none is named, as the project is offered them for what it
    /// has of it; refused, saying why, where every one is a prerelease or too new to be chosen, or there is none.</summary>
    private static string Newest(string id, FeedVersions found, IReadOnlyList<InstalledVersion> had, string feed)
    {
        if (found.Offered(prereleases: false).For(had).FirstOrDefault() is { } offered)
        {
            return offered;
        }
        throw new ArgumentException(new OfferedVersions(found.Versions, Prereleases: false).For(had).FirstOrDefault() is { } young
            ? $"{id} {young} {found.TooNew[young].English}, and so is every version of it: name the version to take it"
            : found.Versions.FirstOrDefault() is { } newest ? $"Every version of {id} is a prerelease, the newest {newest}: name the version to take it"
            : $"{feed} has no package {id}");
    }

    /// <summary>The newest version offered in the line the frameworks asked for are kept to (<see cref="FrameworkVersions"/>),
    /// as the NuGet window's Update moves them; refused where they have it.</summary>
    private string NewestOf(string id, FeedVersions found, FrameworkVersion own) =>
        FrameworkVersions.Moving(FrameworkVersions.Of(Session.Packages.Projects, id), found.Offered(prereleases: false))
            .FirstOrDefault(v => v.Line == own.Line && PathNames.Same(v.File, own.File))?.MovesTo
            ?? throw new ArgumentException($"{id} {own.At.Shown} is the newest of the line {own.Named} keeps to: name a version to take another");

    /// <summary>What a package change says beyond its files, after <paramref name="said"/>: that it moved the package by its
    /// central version alone, what became of the central version of one removed, and the projects it reached that do not restore with it; null for nothing.</summary>
    private static string? SaidOf(PackageOutcome outcome, ProjectModel project, string id, string? said = null)
    {
        string? central = outcome is { Done: true, Central: { } file }
            ? $"{project.Name} gets {id} only through others, pinned to its version in {file.English}: that version moved, for every project that gets it, and no reference was added" : null;
        return string.Join("; ", ((string?[])[said, central, outcome.Along?.English, outcome.Kept?.English, outcome.Unrestored?.English]).OfType<string>()) is { Length: > 0 } beside ? beside : null;
    }

    /// <summary>A package put in, with what nuget_search says of its version: its gravest known advisory and the least
    /// version above it that none affects, why its owner deprecated it, and the feeds that could not say.</summary>
    private async Task<PackageChange> WarnedAsync(PackageChange done, IPackageFeed feeds, FeedVersions? found, CancellationToken cancel)
    {
        FolderPackages packages = Session.Packages;
        (string Id, string Version)[] put = [(done.Package, done.Version!)];
        AgentCall.Say($"Reading whether {done.Package} {done.Version} is vulnerable or deprecated");
        VulnerabilityData known = await packages.VulnerabilitiesAsync();
        await packages.DeprecationsReadAsync(put);
        string? vulnerable = null;
        if (known.Of(done.Package, done.Version!) is { Count: > 0 } advisories)
        {
            string fixedIn;
            try
            {
                found ??= await feeds.VersionsEachAsync(done.Package, prerelease: true, cancel);
                fixedIn = known.FixedVersion(done.Package, done.Version!, found.Answered().Offered(prereleases: false)) is { } fix
                    ? $"fixed in {fix}" : "no version without a known vulnerability is offered";
            }
            catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
            {
                // The package is in: a feed failing now leaves the fix unsaid, never the change unanswered.
                fixedIn = $"the versions that may fix it could not be read: {failed.Message}";
            }
            vulnerable = $"{Vulnerability(advisories)}; {fixedIn}";
        }
        AgentCall.Say(null);
        return done with
        {
            Vulnerable = vulnerable,
            Deprecated = packages.DeprecationOf(done.Package, done.Version!) is { } deprecation ? Deprecated(deprecation) : null,
            Unknown = Unknown(known, packages.DeprecationsUnknown(put)),
        };
    }

    /// <summary>The files a package change wrote, named as the answer names them (the window's change took them into the
    /// editors and read the projects again); one refused, or that dotnet failed, is an error saying why and what became of
    /// the files it wrote.</summary>
    private IReadOnlyList<string> Changed(PackageOutcome outcome) =>
        outcome.Refused is { } why ? throw new RefusedException(why)
        : outcome.Done ? [.. outcome.Changed.Select(Relative)]
        : throw new InvalidOperationException(string.Join('\n', [.. outcome.Said.TakeLast(15).Select(s => s.English), .. outcome.Left is { } left ? [left.English] : Array.Empty<string>()]));

    // The profiler

    /// <summary>How many of profile's longest async operations say what they awaited, how deep, and how many awaited things
    /// each level names.</summary>
    private const int AsyncOpened = 5;
    private const int AsyncDepth = 8;
    private const int AsyncAwaitedEach = 5;

    /// <summary>The methods of async operations and what they awaited, as deep as profile's answer names them.</summary>
    private static IEnumerable<Passenger.Profiler.MethodCode?> AsyncCodes(IReadOnlyList<Passenger.Profiler.AsyncNode> operations)
    {
        Stack<(Passenger.Profiler.AsyncNode Node, int Depth)> left = new(operations.Select((o, i) => (o, i < AsyncOpened ? AsyncDepth : 0)));
        while (left.TryPop(out (Passenger.Profiler.AsyncNode Node, int Depth) at))
        {
            yield return at.Node.Method?.Code;
            if (at.Depth > 0 && at.Node.AwaitsAny)
            {
                foreach (Passenger.Profiler.AsyncNode awaited in LongestAwaited(at.Node))
                {
                    left.Push((awaited, at.Depth - 1));
                }
            }
        }
    }

    /// <summary>What an operation awaited that took the most time, as many as profile names, in the turn they came.</summary>
    private static IEnumerable<Passenger.Profiler.AsyncNode> LongestAwaited(Passenger.Profiler.AsyncNode node) =>
        node.Awaited.Select((a, i) => (Node: a, Turn: i)).OrderByDescending(a => a.Node.TotalMs).Take(AsyncAwaitedEach).OrderBy(a => a.Turn).Select(a => a.Node);

    /// <summary>Why profile takes no memory snapshot without seconds: it is read from the program as it runs.</summary>
    public const string MemoryWithoutSeconds = "A memory snapshot is read from the program as it runs, once seconds have passed; "
        + "without seconds the profile lasts until the program ends, when there is no heap to read: give seconds with memory";

    [McpServerTool(Name = McpTools.RunProfile, Title = "Profile a configuration", Destructive = true), Description(
        "Profiles a configuration from its start until it ends or for seconds (then the snapshot; it runs on " +
        "until stop). Returns hot spots by own time, the folder's lines by time, the busiest thread's hot path, the async operations and " +
        "what each awaited, and for an Avalonia app its frames and the controls heaviest to lay out, with their XAML lines. With attach, " +
        "records from now instead, left running: " +
        "the debugged program, else Run's, or container's .NET program.")]
    public Task<ProfileInfo> Profile(
        string? configuration = null,
        string? arguments = null,
        int? seconds = null,
        [Description("How many hot spots")] int top = 25,
        [Description("With seconds: a memory snapshot too, the heap's types by size")] bool memory = false,
        bool attach = false,
        string? container = null,
        string? resource = null,
        bool? terminal = null,
        CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        ProjectSession current = Session;
        if (resource is not null && container is not null)
        {
            throw new ArgumentException("Name resource or container, not both");
        }
        if (resource is not null)
        {
            NoTerminalFor(terminal);
        }
        if (attach && terminal is not null)
        {
            throw new ArgumentException("An attached profiler profiles the program already running where it runs: omit terminal");
        }
        if (attach && (arguments is not null || configuration is not null && resource is null))
        {
            throw new ArgumentException("An attached profiler profiles the program already running: name no configuration or arguments");
        }
        if (container is not null && !attach)
        {
            throw new ArgumentException("A container's program is profiled as it runs: give attach with container");
        }
        if (memory && seconds is null)
        {
            throw new ArgumentException(MemoryWithoutSeconds);
        }
        using Choosing? choice = !attach && resource is null ? Choose(configuration) : null;
        if (choice is not null)
        {
            UseTerminal(Session.Configurations.Chosen?.Name ?? string.Empty, terminal);
        }
        AgentCall.Follow(window.Actions.Work, AppActions.Profile, AppActions.Build, AppActions.AttachProfiler, AppActions.RunProgram, AppActions.MemorySnapshot);
        using (LaunchBuild built = new(Builds))
        {
            Task<Words?> started = resource is not null ? ProfileResource()
                : !attach ? window.ProfileAsync(arguments)
                : container is null ? window.AttachProfilerAsync()
                : window.AttachProfilerAsync(await ProfiledIn(container));
            if (await started.WaitAsync(cancel) is { } problem)
            {
                throw new InvalidOperationException(WithBuildErrors(problem.English, built.Ended));
            }
        }
        choice?.Began = true;
        if (resource is not null && (Session != current || current.IsEnded))
        {
            throw new InvalidOperationException("The workspace changed while starting the resource profiler");
        }
        AgentCall.Say(seconds is { } lasting ? string.Create(CultureInfo.InvariantCulture, $"Profiling for {Math.Clamp(lasting, 1, 3600)} s") : "Profiling until the program ends (10 minutes at most)");
        Passenger.Profiler.ProfilingSession running = Session.Profiling!;
        // An Avalonia app's inspector, which records its frames; null for any other program, and for one Profile did not start.
        LiveTree.LiveApp? inspected = attach ? null : Session.ProfiledApp;
        IReadOnlyList<HeapTypeInfo>? heap = null;
        string? heapNote = null;
        if (seconds is { } limit)
        {
            await When(() => running.HasExited, TimeSpan.FromSeconds(Math.Clamp(limit, 1, 3600)), cancel, Ends(running.ExitedAsync()), Ends(running.PutAway));
            CheckProfileTarget();
            if (memory && running.HasExited)
            {
                heapNote = "The program ended before its memory snapshot, which is taken once seconds have passed";
            }
            else if (memory)
            {
                (Passenger.Profiler.MemorySnapshot? taken, heapNote) = await window.MemorySnapshotUnaskedAsync(cancel);
                if (taken is not null)
                {
                    heap = [.. taken.Types.Take(Math.Clamp(top, 1, 200)).Select(t => new HeapTypeInfo(t.Name, t.Count, t.Bytes))];
                }
            }
        }
        else
        {
            await When(() => running.HasExited, TimeSpan.FromMinutes(10), cancel, Ends(running.ExitedAsync()), Ends(running.PutAway));
        }
        AgentCall.Say("Reading the profile");
        CheckProfileTarget();
        // A program paused in the debugger ends its recording only as it goes on, which the agent waiting here cannot ask for.
        if (window.LetGoHeldProfile() is { } held)
        {
            throw new InvalidOperationException(held.English);
        }
        SnapshotRead read = await window.SnapshotAsync();
        CheckProfileTarget(snapshotCompleted: true);
        Passenger.Profiler.Snapshot snapshot = read.Snapshot ?? throw new InvalidOperationException(read.Message.English);
        List<ProfileFrame> path = [];
        if (snapshot.Threads.FirstOrDefault() is { } busiest)
        {
            path.Add(Frame(busiest.NameSaid, busiest.Total, busiest.Self));
            for (Passenger.Profiler.CallNode at = busiest; at.Children.Count > 0 && path.Count < 80;)
            {
                at = at.Ordered[0];
                path.Add(Frame(at.NameSaid, at.Total, at.Self));
            }
        }
        // The folder's own methods by their place, from their PDBs (read in its container for a program there).
        IReadOnlyList<Passenger.Profiler.HotSpot> spots = [.. snapshot.HotSpots.Take(Math.Clamp(top, 1, 200))];
        IReadOnlyList<Passenger.Profiler.AsyncNode> operations = [.. snapshot.Async.Take(Math.Clamp(top, 1, 200))];
        IReadOnlyDictionary<Passenger.Profiler.MethodCode, (string File, int Line)> sources =
            await Passenger.Profiler.MethodSources.FindAsync(snapshot, spots.Select(h => h.Code).Concat(AsyncCodes(operations)).OfType<Passenger.Profiler.MethodCode>().Distinct(), cancel);
        Func<string, TextSnapshot?> texts = CSharp.ServerPlaces.Texts(Editors);
        return new ProfileInfo(
            Math.Round(snapshot.Duration.TotalMilliseconds),
            snapshot.Samples,
            snapshot.Threads.Count,
            [.. spots.Select(h => Frame(h.NameSaid, h.Total, h.Self) with { Source = Source(h.Code) })],
            path,
            snapshot.TracePath,
            heap)
        {
            HeapNote = heapNote,
            Lines = window.ProfilerView is { } shown && shown.Snapshot == snapshot && shown.OwnLines.Count > 0
                ? [.. shown.OwnLines.Take(Math.Clamp(top, 1, 200)).Select(l => Frame(l.Spot.NameSaid, l.Spot.Total, l.Spot.Self) with { Source = Placed(l.File, l.Line) })] : null,
            Build = snapshot.BuiltAs?.Configuration,
            Optimized = snapshot.BuiltAs?.Optimized,
            CutShort = snapshot.CutShort is null ? null : read.Message.English,
            Held = Profiling.ProfilerView.HeldSaid(snapshot)?.English,
            Frames = snapshot.UiFrames.Count == 0 && Passenger.Profiler.UiFrames.RanAvalonia(snapshot.HotSpots) && Profiling.FramesView.WhyNone(snapshot) is { } unrecorded
                ? new UiFramesInfo(0, 0, 0, 0, 0, []) { Why = unrecorded.English }
                : UiFramesOf(snapshot.UiFrames, Math.Clamp(top, 1, 200), inspected),
            Godot = GameFramesOf(snapshot, Math.Clamp(top, 1, 200)),
            Unity = UnityFramesOf(snapshot, Math.Clamp(top, 1, 200)),
            Async = AsyncOf(),
            // A program Profile started that said it needs a terminal, as the Profiler window offers one.
            NeedsTerminal = Builds.RunNeed is { Profiled: true } need && !attach
                ? $"{need.Said.English}: {McpTools.RunProfile} with terminal true profiles it in a Terminal tab" : null,
        };

        ProfileFrame Frame(string method, int total, int self) =>
            new(method, (int)Math.Round(snapshot.Milliseconds(total)), (int)Math.Round(snapshot.Milliseconds(self)));

        string? Source(Passenger.Profiler.MethodCode? method)
        {
            if (method is not { } code || !sources.TryGetValue(code, out (string File, int Line) at) || Session.Folder is not { } folder)
            {
                return null;
            }
            string file = PathNames.Canonical(at.File);
            return PathNames.IsUnder(file, folder) ? Placed(file, at.Line) : null;
        }

        // The PDB's line is its compiler's, counted apart from the editor's in a file holding a break only it counts.
        string Placed(string file, int line) =>
            string.Create(CultureInfo.InvariantCulture, $"{Relative(file)}:{CSharp.ServerPlaces.PositionOfCompiled(file, texts(file), new Lsp.LspPosition(line - 1, 0)).Line + 1}");

        // The async operations, the longest first; what the first few awaited, a few deep, each level's longest few.
        AsyncOperationsInfo AsyncOf()
        {
            Words? none = operations.Count > 0 ? null : Profiling.AsyncView.NoneRecorded(snapshot);
            return new AsyncOperationsInfo(snapshot.Async.Sum(o => o.Count), snapshot.Async.Count, [.. operations.Select((o, i) => AsyncOperation(o, i < AsyncOpened ? AsyncDepth : 0))])
            {
                Why = none?.English,
                LostEvents = snapshot.LostEvents > 0 ? snapshot.LostEvents : null,
                LeftOut = snapshot.AsyncLeftOut is { } cut ? Profiling.AsyncView.LeftOut(cut).English : null,
            };
        }

        AsyncOperationInfo AsyncOperation(Passenger.Profiler.AsyncNode node, int depth) => new(
            node is { Kind: Passenger.Profiler.AwaitedKind.Operation, Method: { } method } ? method.Name : Profiling.AsyncView.NameOf(node).English,
            node.Count, Math.Round(node.LongestMs, 1), Math.Round(node.TotalMs, 1), Math.Round(node.AwaitingMs, 1))
        {
            RunningMs = node.Kind == Passenger.Profiler.AwaitedKind.Operation ? Math.Round(node.RunningMs, 1) : null,
            Unended = node.Unended > 0 ? node.Unended : null,
            Source = Source(node.Method?.Code),
            Awaited = depth > 0 && node.AwaitsAny ? [.. LongestAwaited(node).Select(a => AsyncOperation(a, depth - 1))] : null,
        };

        // A compose service as it runs, else its configuration started for it profiled; else an Aspire resource.
        async Task<Words?> ProfileResource()
        {
            if (await ComposeTargetAsync(resource!, configuration, starts: !attach, cancel) is { } compose)
            {
                return arguments is not null ? throw new ArgumentException("A compose service runs as its compose files say; omit arguments")
                    : compose.Start is null ? await ProfileRunningServiceAsync(compose)
                    : await StartComposeServiceAsync(compose, global::Passenger.App.Run.RunStart.Profile, cancel);
            }
            return await ProfileAspireTarget();
        }

        Task<Words?> ProfileRunningServiceAsync(ComposeTarget compose)
        {
            Debuggable(compose, global::Passenger.App.Run.RunStart.Profile);
            return window.ServiceActionAsync(AppActions.ServiceProfile, compose.Service);
        }

        async Task<string?> ProfileAspireTarget()
        {
            (Aspire.AspireSelection selection, bool launched) = await PrepareAspireResource(resource!, configuration,
                attach ? null : global::Passenger.App.Run.RunStart.Profile, arguments, cancel);
            return launched ? null : await window.RunAspireToolResourceAsync(selection, "profile", cancel);
        }

        void CheckProfileTarget(bool snapshotCompleted = false)
        {
            if (resource is not null && (Session != current || current.IsEnded || current.Profiling != (snapshotCompleted ? null : running)))
            {
                throw new InvalidOperationException("The workspace or resource profile changed");
            }
        }
    });

    /// <summary>The .NET program running in a container for the profiler, as Attach to Process lists it: the one there, or
    /// a refusal naming them.</summary>
    private async Task<DotnetProcess> ProfiledIn(string container)
    {
        IReadOnlyList<DotnetProcess> there = [.. (await window.AttachableAsync()).Where(p => p.Container == container)];
        List<DotnetProcess> reachable = [.. there.Where(p => p.WhyNot is null)];
        return reachable switch
        {
            [{ } only] => only,
            [] when there.Count > 0 => throw new InvalidOperationException($"No program in {container} can be profiled: {there[0].WhyNot?.English}"),
            [] => throw new InvalidOperationException($"No .NET program runs in a container named {container}; debug_state of processes lists those there are"),
            _ => throw new InvalidOperationException($"{Numbers.Said(reachable.Count)} .NET programs run in {container} ({string.Join(", ", reachable.Select(p => p.Program))}): "
                + "attach the debugger to the one to profile (debug_start with attach), then run_profile with attach alone"),
        };
    }

    /// <summary>A Godot game's frames as the profile tool says them, as the Frames page does: their times, GDScript's functions
    /// by their own time, and the C# the engine called sampled in the same frames; null for any other program.</summary>
    private static GameFramesInfo? GameFramesOf(Passenger.Profiler.Snapshot snapshot, int top)
    {
        if (snapshot.Game is not { Kind: Passenger.Profiler.FrameEngine.Godot } game)
        {
            return null;
        }
        IReadOnlyList<Passenger.Profiler.GameFrame> frames = snapshot.GameFrames;
        if (frames.Count == 0)
        {
            return new GameFramesInfo(0, 0, 0, 0, 0, 0, [], []) { Why = game.Why?.English ?? "Godot sent no frames while the game was profiled" };
        }
        Passenger.Profiler.GameJoin joined = snapshot.Joined(frames);
        double[] times = [.. frames.Select(f => f.FrameMs).Order()];
        return new GameFramesInfo(frames.Count, Math.Round(Passenger.Profiler.UiFrames.Percentile(times, 0.5), 2), Math.Round(times[^1], 2),
            Math.Round(frames.Sum(f => Math.Max(0, f.FrameMs - f.ProcessMs)), 1), Math.Round(frames.Sum(f => f.ScriptMs), 1), Math.Round(joined.FrameMs.Sum(), 1),
            [.. game.Spots(frames).Take(top).Select(s => new ScriptFunctionInfo(s.Function.Name, s.Function.IsEngineCall ? null : string.Create(CultureInfo.InvariantCulture, $"{s.Function.File}:{s.Function.Line}"),
                s.Calls, Math.Round(s.SelfMs, 2), Math.Round(s.TotalMs, 2)))],
            [.. joined.CSharp.Take(top).Select(m => new ProfileFrame(m.NameSaid, (int)Math.Round(m.Total * joined.SampleMs), (int)Math.Round(m.Self * joined.SampleMs)))])
        {
            Drawn = game.Draws ? null : "The game ran headless, so Godot drew nothing: no render stages",
            Slowest = SlowestOf(snapshot, frames.MaxBy(f => f.FrameMs)!),
        };
    }

    /// <summary>A Unity Editor's Play mode's frames as the profile tool says them, as the Frames page does: their times, each
    /// category of Unity's work and its costliest markers by their own time; null for any other program.</summary>
    private static UnityFramesInfo? UnityFramesOf(Passenger.Profiler.Snapshot snapshot, int top)
    {
        if (snapshot.Game is not { Kind: Passenger.Profiler.FrameEngine.Unity } game)
        {
            return null;
        }
        IReadOnlyList<Passenger.Profiler.GameFrame> frames = snapshot.GameFrames;
        if (frames.Count == 0)
        {
            return new UnityFramesInfo(0, 0, 0, 0, 0, 0, 0, 0, []) { Why = (game.Why ?? Profiling.ProfilingWords.NoUnityFrames).English };
        }
        double[] times = [.. frames.Select(f => f.FrameMs).Order()];
        return new UnityFramesInfo(frames.Count, Math.Round(Passenger.Profiler.UiFrames.Percentile(times, 0.5), 2), Math.Round(times[^1], 2),
            Of(Passenger.Profiler.EngineWork.Physics), Of(Passenger.Profiler.EngineWork.Scripts), Of(Passenger.Profiler.EngineWork.Rendering), Of(Passenger.Profiler.EngineWork.Engine),
            Math.Round(frames.Sum(f => f.EditorMs), 1),
            [.. game.MarkerSpots(frames).Where(s => s.Marker.Work is not (Passenger.Profiler.EngineWork.Waiting or Passenger.Profiler.EngineWork.Editor)).Take(top)
                .Select(s => new UnityMarkerInfo(s.Marker.Shown, s.Marker.Category, s.Thread.ToString(), s.Calls, Math.Round(s.SelfMs, 2), Math.Round(s.TotalMs, 2)))]);

        double Of(Passenger.Profiler.EngineWork work) => Math.Round(frames.Sum(f => game.WorkMs(f, work)), 1);
    }

    /// <summary>A game's slowest frame as the Frames page's link opens it: its number and time, and the function that spent
    /// the most time in itself in it, GDScript's or C#'s, as the call tree of the frame alone chooses it.</summary>
    private static SlowFrameInfo SlowestOf(Passenger.Profiler.Snapshot snapshot, Passenger.Profiler.GameFrame frame)
    {
        Passenger.Profiler.Snapshot within = snapshot.Within(frame.StartMs, frame.EndMs);
        Passenger.Profiler.CallNode? costliest = Profiling.ProfilerView.Costliest(within.Calls().Tops);
        return new SlowFrameInfo(frame.Number, Math.Round(frame.FrameMs, 2), costliest?.NameSaid, costliest is null ? null : costliest.Script is not null ? "GDScript" : "C#",
            costliest is null ? 0 : Math.Round(within.Milliseconds(costliest.Self), 2), costliest?.Script is { } function ? string.Create(CultureInfo.InvariantCulture, $"{function.File}:{function.Line}") : null);
    }

    /// <summary>An Avalonia app's frames as the profile tool says them, the heaviest controls first; for an app the
    /// inspector was given that recorded none, none and why; null for any other program.</summary>
    private UiFramesInfo? UiFramesOf(IReadOnlyList<Passenger.Profiler.UiFrame> frames, int top, LiveTree.LiveApp? inspected)
    {
        if (frames.Count == 0)
        {
            return inspected is null ? null : new UiFramesInfo(0, 0, 0, 0, 0, [])
            {
                Why = inspected?.ProcessId is null
                    ? "The app's inspector never connected: it had not started its UI when the snapshot was taken"
                    : "The app drew no frame while it was profiled: profile it for longer, or until it has shown its window",
            };
        }
        double[] times = [.. frames.Select(f => f.DurationMs).Order()];
        Func<string, TextSnapshot?> texts = CSharp.ServerPlaces.Texts(Editors);
        IReadOnlyList<Passenger.Profiler.LayoutCost> types = Passenger.Profiler.UiFrames.ByType(frames);
        IEnumerable<Passenger.Profiler.LayoutCost> controls = types.SelectMany(type => type.Controls);
        Passenger.Profiler.UiFrame longest = frames.MaxBy(f => f.DurationMs)!;
        double start = frames.Min(f => f.StartMs);
        return new UiFramesInfo(frames.Count, Math.Round(Passenger.Profiler.UiFrames.Percentile(times, 0.5), 1), Math.Round(times[^1], 1), Math.Round(frames.Sum(f => f.LayoutMs), 1),
            Math.Round(frames.Sum(f => f.RecordMs + f.CompositeMs), 1),
            [.. controls.OrderByDescending(c => c.Work.SelfMs).Take(top).Select(Layout)])
        {
            MeasureMs = Math.Round(frames.Sum(f => f.MeasureMs), 1),
            ArrangeMs = Math.Round(frames.Sum(f => f.ArrangeMs), 1),
            RecordMs = Math.Round(frames.Sum(f => f.RecordMs), 1),
            CompositeMs = Math.Round(frames.Sum(f => f.CompositeMs), 1),
            Types = [.. types.Take(top).Select(t => new TypeLayoutInfo(t.Name, t.Controls.Count, t.Work.Measures, Math.Round(t.Work.MeasureMs, 1), t.Work.Arranges,
                Math.Round(t.Work.ArrangeMs, 1), Math.Round(t.Work.SelfMs, 1), [.. t.Controls.Take(5).Select(Layout)]))],
            Longest = new FrameInfo(longest.Number, Math.Round(longest.StartMs - start, 1), Math.Round(longest.DurationMs, 1), longest.MeasurePasses, longest.ArrangePasses,
                longest.Measures, longest.Arranges, Math.Round(longest.MeasureMs, 1), Math.Round(longest.ArrangeMs, 1), Math.Round(longest.RecordMs, 1),
                Math.Round(longest.CompositeMs, 1)),
        };

        ControlLayoutInfo Layout(Passenger.Profiler.LayoutCost c) => new(c.Name, c.Work.Measures, Math.Round(c.Work.MeasureMs, 1),
            c.Work.Arranges, Math.Round(c.Work.ArrangeMs, 1), Math.Round(c.Work.SelfMs, 1),
            c.Control?.File is { } file ? string.Create(CultureInfo.InvariantCulture, $"{Relative(file)}:{LiveTree.AppPlaces.LineOf(c.Control, texts)}") : null);
    }

    // The terminal

    [McpServerTool(Name = McpTools.TerminalRun, Title = "Run in the terminal", Destructive = true), Description(
        "Types a command into a shell of the agents' own in the IDE's Terminal window (its Agent Shell tab, started if need be) " +
        "and presses Enter, then waits up to waitSeconds for the shell to prompt again and returns what it printed, saying so " +
        "where the command still runs. While a terminal configuration's program this agent ran (run) runs in its tab, the line goes to it.")]
    public Task<string> TerminalRun(string command, int waitSeconds = 15, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        (TerminalSession shell, SemaphoreSlim turn) = await TerminalTurnAsync(cancel);
        IAsyncDisposable? running = null;
        try
        {
            if (Session.Folder is { } folder)
            {
                string[] projects = [.. Session.Projects.Select(p => p.Folder).Distinct(PathNames.Comparer)];
                IReadOnlyCollection<string> found = window.Database.FoundFiles;
                running = await AgentReach.CommandAsync(PathNames.Canonical(folder), () => [.. found, .. DatabaseDiscovery.SettingsIn(projects)], cancel);
            }
            (string printed, bool ended) = await TypedAsync(shell, command, waitSeconds, atShell: shell == window.TerminalPanel.AgentShell, cancel);
            if (!ended && running is not null)
            {
                EndsWith(shell, running);
                running = null;
            }
            (string shown, int left) = AgentAnswers.LastLines(Masked(printed), AgentAnswers.MostCharacters - WordsRoom);
            return left == 0 ? shown : $"{AgentAnswers.More(left, "line", AgentAnswers.RunAgain)}\n{shown}";
        }
        finally
        {
            if (running is not null)
            {
                await running.DisposeAsync();
            }
            turn.Release();
        }
    });

    /// <summary>An agent's command still running as its call answers is its own until the terminal marks it ended, or ends
    /// (one marking no command's end, until it ends).</summary>
    private static void EndsWith(TerminalSession shell, IAsyncDisposable running)
    {
        EventHandler<int>? ended = null;
        ended = (_, _) =>
        {
            shell.CommandEnded -= ended;
            shell.Exited -= ended;
            IdeErrors.Observe(running.DisposeAsync().AsTask());
        };
        shell.CommandEnded += ended;
        shell.Exited += ended;
    }

    /// <summary>Each terminal's turns: one agent's command typed and answered at a time, by whichever agent, so no
    /// answer holds another's output.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TerminalSession, SemaphoreSlim> TerminalTurns = new();

    /// <summary>The terminal this agent's command goes to, with its turn there, which the caller gives back: a terminal
    /// configuration's program this agent ran, else the Agent Shell; one that ended while the call waited its turn gives
    /// way to the one that is there now.</summary>
    private async Task<(TerminalSession Shell, SemaphoreSlim Turn)> TerminalTurnAsync(CancellationToken cancel)
    {
        while (true)
        {
            // A program a person runs, or another agent, never takes this agent's line.
            TerminalSession shell = (Builds.LastBeside ?? Session.RunProgram) is global::Passenger.App.Run.TerminalRun { IsRunning: true, StartedBy: { } starter } program && starter == connection
                ? program.Session
                : await Terminal(cancel);
            SemaphoreSlim turn = TerminalTurns.GetValue(shell, _ => new SemaphoreSlim(1, 1));
            if (!turn.Wait(0))
            {
                AgentCall.Current?.Waits("Waiting for an earlier command in the terminal to finish");
                await turn.WaitAsync(cancel);
                AgentCall.Current?.Waited(shell.IsRunning ? "its turn" : "the terminal ended");
            }
            if (shell.IsRunning)
            {
                return (shell, turn);
            }
            turn.Release();
        }
    }

    /// <summary>Types a command into a terminal and presses Enter, then answers what it printed once it has ended (the
    /// terminal prompts again, or its program ended), or once <paramref name="waitSeconds"/> have passed, saying then that it
    /// still runs, and whether it ended. A shell (<paramref name="atShell"/>) prompting otherwise than it did (a cd's new
    /// folder) has ended the command once quiet with nothing it started in front of it (<see cref="DotnetProcesses.ShellInFront"/>).</summary>
    private static async Task<(string Printed, bool Ended)> TypedAsync(TerminalSession shell, string command, int waitSeconds, bool atShell, CancellationToken cancel)
    {
        TerminalScreen screen = shell.Screen;
        // By its number, which stays the line's own as the scrollback's oldest drop past its limit.
        long before = screen.ScreenTop + screen.CursorRow;
        long from = before;
        int erasures = screen.Erasures;
        string prompt = ToolWindows.TerminalPanel.Prompt(screen);
        int version = screen.Version;
        shell.Write(command + "\r");
        TimeSpan limit = TimeSpan.FromSeconds(Math.Clamp(waitSeconds, 1, 600));
        AgentCall.Say($"Waiting up to {Durations.Said(limit)} for the terminal's command to finish");
        Deadline until = Deadline.In(limit);
        long last = Stopwatch.GetTimestamp();
        long looked = last;
        bool answered = false;
        bool ended = false;
        while (!ended && !until.Passed && shell.IsRunning)
        {
            await Task.Delay(100, cancel);
            if (screen.Erasures != erasures)
            {
                // A clear's rows keep their numbers: what follows it is read from the screen's top, past the command's line.
                erasures = screen.Erasures;
                from = screen.ErasedTop;
                before = from - 1;
            }
            if (screen.Version != version)
            {
                version = screen.Version;
                last = Stopwatch.GetTimestamp();
                answered = true;
                continue;
            }
            string now = ToolWindows.TerminalPanel.Prompt(screen);
            if (!answered || screen.ScreenTop + screen.CursorRow <= before || now.Trim().Length == 0)
            {
                continue;
            }
            TimeSpan quiet = Stopwatch.GetElapsedTime(last);
            if (prompt.Length > 0 && now == prompt)
            {
                ended = quiet > TimeSpan.FromMilliseconds(200);
            }
            else if (atShell && quiet > TimeSpan.FromSeconds(2) && Stopwatch.GetElapsedTime(looked) > TimeSpan.FromSeconds(1) && shell.ProcessId is int id)
            {
                looked = Stopwatch.GetTimestamp();
                ended = await BackgroundWork.Run(() => DotnetProcesses.ShellInFront(id), cancel) == true;
            }
        }
        string printed = string.Join('\n', screen.TextOf(Math.Max(from, screen.FirstLine), screen.ScreenTop + screen.CursorRow)).TrimEnd();
        return ended || !shell.IsRunning ? (printed, true)
            : ($"{printed}\nStill running after {Durations.Said(limit)}: {McpTools.RunOutput} of terminal shows what it prints from here, and the next {McpTools.TerminalRun}'s line goes to it", false);
    }

    /// <summary>The shell of the agents' own (<see cref="ToolWindows.TerminalPanel.AgentShell"/>) at its first prompt, one
    /// starting for another call taken up: one started shown with the keys in an agent's own IDE, behind the person's tab
    /// beside them. Throws saying why where it could not start.</summary>
    private async Task<TerminalSession> Terminal(CancellationToken cancel)
    {
        ToolWindows.TerminalPanel terminal = window.TerminalPanel;
        TerminalSession? had = terminal.AgentShell;
        Task<(TerminalSession Shell, string? Problem)> ready = terminal.AgentShellAsync(show: !Beside);
        if (terminal.AgentShell != had)
        {
            // Its tab made first, so a window opened for it starts no shell of its own.
            window.ShowToolWindow(ToolWindowIds.Terminal);
        }
        bool waits = !ready.IsCompleted;
        if (waits)
        {
            AgentCall.Current?.Waits("Waiting for the Agent Shell's shell to start and prompt");
        }
        (TerminalSession shell, string? problem) = await ready.WaitAsync(cancel);
        if (waits)
        {
            AgentCall.Current?.Waited(problem ?? "prompted");
        }
        return problem is null ? shell : throw new InvalidOperationException(problem);
    }

    /// <summary>One of the folder's projects as an agent names it (<see cref="NamedProject"/>).</summary>
    private ProjectModel Project(string project)
    {
        string named = NamedProject(project);
        return Session.Projects.First(p => p.Path == named);
    }

    /// <summary>The project file an agent names, as a person would (<see cref="NamedProjects.Of"/>), else by its path: one
    /// of the folder's projects or, with <paramref name="searched"/>, of those Find in Files lists. Every tool taking a
    /// project looks it up here, refused naming the choices where the name is none of theirs or several's.</summary>
    private string NamedProject(string project, bool searched = false)
    {
        IReadOnlyList<ProjectModel> projects = searched ? [.. window.SearchedProjects.Select(p => p.Model)] : Session.Projects;
        // A path is held to what the agent may reach, a name to the folder's.
        if (AgentProjects.Named(projects, project, Session.Folder, paths: false) is { } named)
        {
            return named.Path;
        }
        string full = Resolve(project);
        if (projects.FirstOrDefault(p => PathNames.Same(p.Path, full)) is { } at)
        {
            return at.Path;
        }
        IReadOnlyList<ProjectModel> unloaded = [.. (Session.Workspace?.Projects ?? []).Where(p => Session.Unloaded.Contains(p.Path))];
        if ((AgentProjects.Named(unloaded, project, Session.Folder, paths: false) ?? unloaded.FirstOrDefault(p => PathNames.Same(p.Path, full))) is { } left)
        {
            throw new RefusedException(Session.WhyNotLoaded(left.Path));
        }
        throw new ArgumentException($"No project {project}; the folder has {string.Join(", ", projects.Select(p => p.Shown))}");
    }
}

/// <summary>A branch or tag as git_status lists one: its name, what it is (local, remote, tag), what a local one tracks, whether that is
/// gone from its remote, and the other worktree's folder that has it checked out.</summary>
public sealed record VcsBranch(string Name, string Kind, bool? Current = null, string? Upstream = null, bool? UpstreamGone = null, string? Worktree = null);

/// <summary>The branch, the changed files, what stopped for conflicts and what is under way, conflicts or none.</summary>
public sealed record VcsStatus(string? Branch, IReadOnlyList<VcsChange> Changes, VcsConflicts? Conflicts = null, string? UnderWay = null)
{
    /// <summary>The repository's top, where it is another than the open folder's.</summary>
    public string? Repository { get; init; }

    /// <summary>How many changes past the first ones listed were left out, and how to read them.</summary>
    public string? More { get; init; }

    /// <summary>The branches and tags where asked for, in every list's order: the one checked out, the favourites, those committed to
    /// last, the rest by name.</summary>
    public IReadOnlyList<VcsBranch>? Branches { get; init; }

    /// <summary>How many more branches and tags there are, left out.</summary>
    public string? MoreBranches { get; init; }

    /// <summary>The upstream the branch tracks (origin/main), if any.</summary>
    public string? Upstream { get; init; }

    /// <summary>The commits the branch has that its upstream lacks, as last fetched; none where its upstream is gone.</summary>
    public int? Ahead { get; init; }

    /// <summary>The commits its upstream has that the branch lacks, as last fetched.</summary>
    public int? Behind { get; init; }
}

/// <summary>What stopped for conflicts, the branches yours and theirs are, and the files in conflict.</summary>
public sealed record VcsConflicts(string Operation, string? Yours, string? Theirs, IReadOnlyList<VcsConflict> Files);

/// <summary>A file in conflict, and whether yours and theirs modified or deleted it.</summary>
public sealed record VcsConflict(string Path, string Yours, string Theirs);

/// <summary>A changed file, and where it is a submodule whose own files alone changed, why it has nothing to commit here.</summary>
public sealed record VcsChange(string Path, string Kind, string? From, string? Uncommittable = null)
{
    /// <summary>A folder of untracked files listed as one: how many files it holds.</summary>
    public int? Files { get; init; }

    /// <summary>How much of the change git's index holds, part or whole; null for none (or its move alone).</summary>
    public string? Staged { get; init; }

    /// <summary>How much of the change the Commit window holds back, part or whole, which a commit naming no file leaves
    /// out; null for none.</summary>
    public string? Held { get; init; }
}

/// <summary>A commit as git_status lists it; with a path, what it did there.</summary>
public sealed record VcsCommit(string Hash, string Subject, string Author, string Date, IReadOnlyList<string> Refs, IReadOnlyList<VcsChange>? Changes = null)
{
    /// <summary>How many more of its files there were left out, and how to read them.</summary>
    public string? More { get; init; }

    /// <summary>Its signature in a sentence that begins with what it is worth (Good, Unverified, Bad, Expired); null where
    /// it is unsigned.</summary>
    public string? Signature { get; init; }
}

/// <summary>A frame of a profile: a method, the milliseconds with it on the stack, and those in it alone; for a hot spot in
/// the folder's own code, where the method is (path:line).</summary>
public sealed record ProfileFrame(string Method, int TotalMs, int SelfMs, string? Source = null);

public sealed record ProfileInfo(double DurationMs, int Samples, int Threads, IReadOnlyList<ProfileFrame> HotSpots, IReadOnlyList<ProfileFrame> HotPath, string Trace, IReadOnlyList<HeapTypeInfo>? Heap = null)
{
    /// <summary>Why there is no heap when a memory snapshot was asked for, what taking it put into the program's output, or
    /// what a snapshot read from the runtime's own heap dump lacks.</summary>
    public string? HeapNote { get; init; }

    /// <summary>The folder's own lines by their time, a library's counted to the line that called it; null where the run holds
    /// none.</summary>
    public IReadOnlyList<ProfileFrame>? Lines { get; init; }

    /// <summary>The configuration the program was built in (Debug); null where it is not known.</summary>
    public string? Build { get; init; }

    /// <summary>Whether the compiler optimized it: its times are no Release build's where it did not.</summary>
    public bool? Optimized { get; init; }

    /// <summary>That the program's trace stops short of the run's end (its program ended before its session did: crashed or
    /// killed), what it holds coming before; null for a whole trace.</summary>
    public string? CutShort { get; init; }

    /// <summary>How a program on .NET Framework was sampled, which its times are the longer by; null for any other.</summary>
    public string? Held { get; init; }

    /// <summary>What the program said it needs a terminal for, and how to give it one; null where it said nothing of one.</summary>
    public string? NeedsTerminal { get; init; }

    /// <summary>An Avalonia app's frames, as the Frames page shows them; null for any other program.</summary>
    public UiFramesInfo? Frames { get; init; }

    /// <summary>A Godot game's frames as Godot's own profiler measured them, joined with the samples; null for any other program.</summary>
    public GameFramesInfo? Godot { get; init; }

    /// <summary>A Unity Editor's Play mode's frames, as Unity's own profiler measured them.</summary>
    public UnityFramesInfo? Unity { get; init; }

    /// <summary>The async operations, as the Async page lists them.</summary>
    public AsyncOperationsInfo? Async { get; init; }
}

/// <summary>A profile's async operations: how many runs of how many methods, and the longest operations.</summary>
public sealed record AsyncOperationsInfo(int Runs, int Operations, IReadOnlyList<AsyncOperationInfo> Longest)
{
    /// <summary>Which async methods are not listed, and why.</summary>
    public string Unlisted => Profiling.ProfilingWords.AsyncNotListed.English;

    /// <summary>Why there are none, when there are none.</summary>
    public string? Why { get; init; }

    /// <summary>How many events the runtime dropped from the trace, its buffers full, so runs or awaits may be missing.</summary>
    public long? LostEvents { get; init; }

    /// <summary>What a read past its room left out to keep the longest, how many and why; null where it kept all.</summary>
    public string? LeftOut { get; init; }
}

/// <summary>An async method's runs, each from its first await to its end (or what they awaited: a method's runs, a task of no
/// operation, no task): how many, the longest, all of them added up and the time awaiting; the time running, the runs the
/// trace ended first, the method's place in the folder's code, and what they awaited in turn.</summary>
public sealed record AsyncOperationInfo(string Operation, int Runs, double LongestMs, double TotalMs, double AwaitingMs)
{
    public double? RunningMs { get; init; }

    public int? Unended { get; init; }

    public string? Source { get; init; }

    public IReadOnlyList<AsyncOperationInfo>? Awaited { get; init; }
}

/// <summary>A Godot game's frames in a profile: how many, their time at the median and the longest, the time in physics,
/// GDScript's own and the C# the engine called (sampled) in all, the script functions by their own time (a call into Godot's
/// API has no source), and the C# methods by their time in all, sampled in the same frames.</summary>
public sealed record GameFramesInfo(int Count, double MedianMs, double LongestMs, double PhysicsMs, double GDScriptMs, double CSharpMs,
    IReadOnlyList<ScriptFunctionInfo> GDScript, IReadOnlyList<ProfileFrame> CSharp)
{
    /// <summary>How the two languages are joined: by frame, not by call.</summary>
    public string Joined => Profiling.GodotFramesLook.Joined.English;

    /// <summary>Why there are none, when there are none.</summary>
    public string? Why { get; init; }

    /// <summary>Why it has no render stages, when it drew nothing.</summary>
    public string? Drawn { get; init; }

    /// <summary>The slowest frame, on what it spent.</summary>
    public SlowFrameInfo? Slowest { get; init; }
}

/// <summary>A Unity Editor's Play mode's frames in a profile: how many, their time at the median and the longest, the main
/// thread's time in physics, C#, rendering and the rest of Unity in all, the editor's own, and the markers by their own time.</summary>
public sealed record UnityFramesInfo(int Count, double MedianMs, double LongestMs, double PhysicsMs, double CSharpMs, double RenderingMs, double EngineMs, double EditorMs,
    IReadOnlyList<UnityMarkerInfo> Markers)
{
    /// <summary>How Unity's times and the samples differ.</summary>
    public string Joined => Profiling.UnityFramesLook.Joined.English;

    /// <summary>Why there are none, when there are none.</summary>
    public string? Why { get; init; }
}

/// <summary>A marker of Unity's profiler in some frames: its name, category and kind of thread, its calls, and its own time and
/// time in all.</summary>
public sealed record UnityMarkerInfo(string Name, string Category, string Thread, int Calls, double SelfMs, double TotalMs);

/// <summary>A game's slowest frame: its number and time, and the function, GDScript's or C#'s (its language), that spent the
/// most time in itself in it, with that time and a GDScript function's res:// place; none where the frame held none.</summary>
public sealed record SlowFrameInfo(int Frame, double Ms, string? Costliest, string? Language, double CostliestMs, string? Source);

/// <summary>A script function in a game's frames: its name, its res:// place, its calls, and its own time and time in all.</summary>
public sealed record ScriptFunctionInfo(string Name, string? Source, int Calls, double SelfMs, double TotalMs);

/// <summary>An Avalonia app's frames in a profile: how many, their UI thread's time at the median and at the longest, the time
/// measuring and arranging and recording what to render in all, and the controls heaviest in layout by their own time.</summary>
public sealed record UiFramesInfo(int Count, double MedianMs, double LongestMs, double LayoutMs, double RenderMs, IReadOnlyList<ControlLayoutInfo> Heaviest)
{
    /// <summary>Why there are none, when there are none.</summary>
    public string? Why { get; init; }

    /// <summary>The time measuring, arranging, recording what to render and in the compositor, in all, as the Frames page's summary says.</summary>
    public double? MeasureMs { get; init; }

    public double? ArrangeMs { get; init; }

    public double? RecordMs { get; init; }

    public double? CompositeMs { get; init; }

    /// <summary>The Frames page's layout table: each control type by its own time, the heaviest first, with its heaviest controls.</summary>
    public IReadOnlyList<TypeLayoutInfo>? Types { get; init; }

    /// <summary>The longest frame, as the Frames page says it when it is chosen.</summary>
    public FrameInfo? Longest { get; init; }
}

/// <summary>A control type's layout in a profile, as the Frames page's table has it: its controls, their measures and arranges with
/// their time, their own time, and the heaviest of them.</summary>
public sealed record TypeLayoutInfo(string Type, int ControlCount, int Measures, double MeasureMs, int Arranges, double ArrangeMs, double OwnMs,
    IReadOnlyList<ControlLayoutInfo> Controls);

/// <summary>One frame: its number, when it began from the first frame, its UI thread's time, its passes, measures and arranges, and its
/// time measuring, arranging, recording what to render and in the compositor.</summary>
public sealed record FrameInfo(int Number, double AtMs, double DurationMs, int MeasurePasses, int ArrangePasses, int Measures, int Arranges,
    double MeasureMs, double ArrangeMs, double RecordMs, double CompositeMs);

/// <summary>A control's layout in a profile: Type#Name, its measures and arranges with their time, its own time without
/// what it measured or arranged in turn, and its XAML's file:line when the app's build recorded it.</summary>
public sealed record ControlLayoutInfo(string Control, int Measures, double MeasureMs, int Arranges, double ArrangeMs, double OwnMs, string? Xaml);

/// <summary>A type on the heap of a memory snapshot: its live objects and their bytes.</summary>
public sealed record HeapTypeInfo(string Type, int Count, long Bytes);

/// <summary>A package nuget_search found: what the feeds say of it, and of its newest version and those the projects have,
/// each with a known vulnerability (its gravest advisory) or that its owner deprecated (why, what to use instead and their
/// words), with the projects that have it.</summary>
public sealed record PackageFound(string Id, string Version, string Description, string Authors, long Downloads, IReadOnlyList<string> Feeds)
{
    /// <summary>Null for none.</summary>
    public IReadOnlyList<string>? Vulnerable { get; init; }

    /// <summary>Null for none.</summary>
    public IReadOnlyList<string>? Deprecated { get; init; }

    /// <summary>The feeds that could not say whether a version is vulnerable or deprecated; null where all said.</summary>
    public string? Unknown { get; init; }

    /// <summary>Of the one package a search found, its version's license, project page, release notes and dependencies;
    /// null where it found several.</summary>
    public string? Details { get; init; }
}

/// <summary>A package the projects have, as nuget_search with no query answers it: its versions, each with the projects that have
/// it, and what they are to be updated to, what is known against them as <see cref="PackageFound"/> says it.</summary>
public sealed record PackageHad(string Id, IReadOnlyList<string> Versions)
{
    /// <summary>The newest version offered each project that has an older one; null for none.</summary>
    public IReadOnlyList<string>? Updates { get; init; }

    /// <summary>Null for none.</summary>
    public IReadOnlyList<string>? Vulnerable { get; init; }

    /// <summary>Null for none.</summary>
    public IReadOnlyList<string>? Deprecated { get; init; }

    /// <summary>The feeds that could not say what is newer, vulnerable or deprecated; null where all said.</summary>
    public string? Unknown { get; init; }
}

/// <summary>What nuget_install did: the package, the version installed (none for a removal), the project, and
/// the files it changed.</summary>
public sealed record PackageChange(string Package, string? Version, string Project, IReadOnlyList<string> Changed)
{
    /// <summary>The packages that moved with it, each with its version: the rest of EF Core's set; null for none.</summary>
    public IReadOnlyList<string>? With { get; init; }

    /// <summary>What the change says beyond its files: what moved with it, and a provider of EF Core it left behind.</summary>
    public string? Said { get; init; }

    /// <summary>The version's gravest known advisory and the version that fixes it; null for none.</summary>
    public string? Vulnerable { get; init; }

    /// <summary>Why its owner deprecated the version, what to use instead and their words; null where they did not.</summary>
    public string? Deprecated { get; init; }

    /// <summary>The feeds that could not say whether the version is vulnerable or deprecated; null where all said.</summary>
    public string? Unknown { get; init; }
}

/// <summary>A stash as the git_act tool lists it: its place, its commit (short), what it says and when it was made.</summary>
public sealed record StashSummary(int Index, string Commit, string Message, DateTimeOffset Time);
