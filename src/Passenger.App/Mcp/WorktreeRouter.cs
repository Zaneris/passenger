using System.Text.Json;
using ModelContextProtocol.Protocol;
using Passenger.Core;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App.Mcp;

/// <summary>Where an agent's calls are answered, read from the places each names before its tool sees them: by the open
/// folder, or by another worktree of its repository (<see cref="Elsewhere"/>), as agents that share one connection each work
/// in one of their own. Only a worktree git lists for the repository counts, whose own files lead back to it as each call
/// comes, and only once the repository is trusted, by the one rule opening it goes by (<see cref="WorkspaceTrust.TrustsWorktree"/>).
/// Git is asked only where a call names a place in a folder that says it is another of them. One a connection; any thread.</summary>
internal sealed class WorktreeRouter
{
    private readonly SemaphoreSlim reading = new(1, 1);

    /// <summary>The repository's worktrees as last listed, with what git kept of them then (<see cref="Git.LinkedWorktreesStamp"/>):
    /// never a list git could not give.</summary>
    private (Git Repository, string Stamp, IReadOnlyList<string> Folders)? listed;

    /// <summary>The worktrees calls were sent to, each with its repository's common folder, whose trust they stand on.</summary>
    private readonly Dictionary<string, string> sent = new(PathNames.Comparer);

    /// <summary>What a call comes to: sent to <paramref name="There"/>, else, where that is null, refused; the words refuse
    /// it either way, to whatever does not go there.</summary>
    internal sealed record Routed(Elsewhere? There, string Refused);

    /// <summary>What a window says of a worktree a call names: what it has open itself, and why nothing answers about that
    /// worktree (a window of the person's there lets no agent in), or null.</summary>
    internal sealed record Asked(string? Opened, string? Refused);

    /// <summary>Where a call of <paramref name="tool"/> goes on from <paramref name="folder"/>, the open one (canonical), whose
    /// window <paramref name="ask"/> asks of the worktree named; null where the open folder answers it, as every call that
    /// names no place. <paramref name="beside"/> a person, one that would ask them goes only to a window of theirs. A call sent
    /// here for a worktree (<see cref="Elsewhere.MarkOf"/>) is answered for this one alone, or refused.</summary>
    public async Task<Routed?> RouteAsync(Tool tool, CallToolRequestParams call, string? folder, Func<string, Task<Asked>> ask, bool beside, CancellationToken cancel)
    {
        string? own = folder is null ? null : WorkspaceTrust.WorkTreeOf(folder);
        string? mark = Elsewhere.MarkOf(call);
        if (mark is not null && (own is null || !PathNames.Same(mark, own)))
        {
            return new Routed(null, $"This call was sent for the worktree at {mark}, and the Passenger it reached is on {folder ?? "no folder"}, so it is not answered.");
        }
        if (own is null || McpTools.OfTheOpenFolder.Contains(tool.Name) || Worktrees.CommonOf(own) is not { } common)
        {
            return null;
        }
        IReadOnlyList<Named> places = PlacesOf(call.Arguments, folder!);
        // The folders over each place that say they are worktrees of this repository, the nearest first, up to the open one's.
        string[][] saying = [.. places.Select(place => WorkspaceTrust.WorkTreeTops(place.Path).TakeWhile(top => !PathNames.Same(top, own))
            .Where(top => Elsewhere.IsThere(top, common)).ToArray())];
        if (saying.All(tops => tops.Length == 0))
        {
            return null;
        }
        (IReadOnlyList<string> trees, string? unread) = await ListedAsync(own, cancel);
        if (trees.Count == 0)
        {
            return new Routed(null, $"{places[Array.FindIndex(saying, tops => tops.Length > 0)].Path} is in {saying.First(tops => tops.Length > 0)[0]}, which says it is another worktree of {own}'s "
                + $"repository, and git did not list its worktrees{(unread is null ? string.Empty : $" ({unread})")}, so whose code that is can't be told. A later call asks git again.");
        }
        string[] of = [.. saying.Select(tops => tops.FirstOrDefault(top => trees.Contains(top, PathNames.Comparer)) ?? own)];
        if (of.All(tree => PathNames.Same(tree, own)))
        {
            // A folder that only says it is one: the open folder's, or its to refuse.
            return null;
        }
        if (mark is not null || of.Distinct(PathNames.Comparer).Count() > 1)
        {
            return new Routed(null, $"{tool.Name} names places that are not all in one worktree ({string.Join(", ", places.Select(place => $"{place.Argument} {place.Path}"))}), "
                + "and a call is answered about one. Give each in full: a relative path is the open folder's.");
        }
        string worktree = of[0];
        Asked asked = await ask(worktree);
        Dictionary<string, JsonElement> full = InFull(call.Arguments!, places);
        string where = $"{places[0].Path} is {(PathNames.Same(places[0].Path, worktree) ? string.Empty : $"in {worktree}, ")}another worktree of {own}'s repository";
        (string? opens, string? cannot) = asked.Refused is { } refused ? (null, refused)
            : Opens(PathNames.Relative(asked.Opened ?? folder!, own) ?? PathNames.Relative(folder!, own) ?? ".", own, worktree);
        // Known first as one calls go to, then asked of, and last of all, so trust taken back at any moment is heard here or by what is told of it.
        lock (sent)
        {
            sent[worktree] = common;
        }
        if (!Elsewhere.IsThere(worktree, common))
        {
            return new Routed(null, $"{places[0].Path} was in {worktree}, another worktree of {own}'s repository, which is there no longer.");
        }
        if (!WorkspaceTrust.TrustsWorktree(worktree, common))
        {
            lock (sent)
            {
                sent.Remove(worktree);
            }
            return new Routed(asked.Refused is null ? new Elsewhere(worktree, common, places[0].Path, null, full) : null,
                $"{where}, which the person has not trusted, so Passenger answers nothing about it.");
        }
        if (cannot is not null)
        {
            return new Routed(asked.Refused is null ? new Elsewhere(worktree, common, places[0].Path, null, full) : null, $"{where}. {cannot}");
        }
        if (beside && ConnectedTool.Asks(tool) && !ConnectedTool.ChangesNothing(tool, call.Arguments))
        {
            return new Routed(new Elsewhere(worktree, common, places[0].Path, null, full),
                $"{where}, and {tool.Name} changes something, which the person is asked first in a window of theirs, and none is on it. Change the file on disk yourself, which "
                + "Passenger's answers about it take in, or ask them to open the worktree in a window of its own.");
        }
        return new Routed(new Elsewhere(worktree, common, places[0].Path, opens, full),
            $"{where}, which this connection to Passenger, made by an older version, does not go to. Reconnect the agent to Passenger to go on (/mcp in Claude Code).");
    }

    /// <summary>What a Passenger opens to answer about <paramref name="worktree"/>: the solution, project or folder at the path
    /// <paramref name="below"/> it at which it is open in <paramref name="own"/>, the open folder's work tree, or the folder of a
    /// solution or project the worktree lacks; else why it opens none: the worktree lacks that folder, and more than is open
    /// is never opened, or it leads out of the worktree.</summary>
    private static (string? Opens, string? WhyNot) Opens(string below, string own, string worktree)
    {
        string there = below == "." ? worktree : Path.Combine(worktree, below);
        string? found = Path.Exists(there) ? there : WorkspaceModel.Opens(there) && Path.GetDirectoryName(there) is { } holding && Directory.Exists(holding) ? holding : null;
        return found is null ? (null, $"It has no {below}, which is what is open of {own}, so nothing of it is open to answer about.")
            : WhyNotOpened(found, worktree) is { } outside ? (null, outside) : (found, null);
    }

    /// <summary>Why a Passenger that answers about a worktree does not open a path for it: the folder, or a solution or project
    /// it is or its folder may be opened as, lies outside the worktree once every link on the way is followed; null where it
    /// opens it.</summary>
    internal static string? WhyNotOpened(string opens, string worktree)
    {
        string[] files = File.Exists(opens) ? [opens] : [.. Directory.EnumerateFiles(opens).Where(WorkspaceModel.Opens)];
        return files.Prepend(opens).Concat(files.Where(SolutionFilter.Is).Select(filter => SolutionFilter.Read(filter)?.Solution).OfType<string>())
            .Where(path => !PathNames.Within(PathNames.Canonical(path), worktree))
            .Select(path => $"{path} leads out of the worktree, to {PathNames.Canonical(path)}, so it is not opened to answer about it.").FirstOrDefault();
    }

    /// <summary>Whether a call may be another worktree's: it has an argument that names places, or a mark that says so.</summary>
    public static bool Asks(CallToolRequestParams call) =>
        Elsewhere.MarkOf(call) is not null || call.Arguments is { } arguments && arguments.Keys.Any(McpTools.Places.ContainsKey);

    /// <summary>Whether calls of this connection were sent to a worktree: its agent, or one that shares it, works in one.</summary>
    public bool Sends
    {
        get
        {
            lock (sent)
            {
                return sent.Count > 0;
            }
        }
    }

    /// <summary>Whether a call the open folder answers names no place while an agent on this connection works in a worktree,
    /// which it may be taken to be of: a build or a test run that passes there says nothing of the worktree's code.</summary>
    public bool OpenFolderAlone(Tool tool, CallToolRequestParams call, string folder) =>
        Sends && Elsewhere.MarkOf(call) is null && !McpTools.OfNoFolder.Contains(tool.Name) && PlacesOf(call.Arguments, folder).Count == 0;

    /// <summary>Whether a worktree calls were sent to is trusted no longer, those then forgotten: what answers there ends.</summary>
    public bool TrustTakenBack()
    {
        lock (sent)
        {
            if (sent.All(each => WorkspaceTrust.TrustsWorktree(each.Key, each.Value)))
            {
                return false;
            }
            sent.Clear();
            return true;
        }
    }

    /// <summary>A place an argument names: as given, and in full.</summary>
    internal sealed record Named(string Argument, string Given, string Path);

    /// <summary>The places a call's arguments name (<see cref="McpTools.Places"/>), each in full as its tool would take it; one
    /// the disk may not be asked about is none, and its tool's to refuse.</summary>
    private static IReadOnlyList<Named> PlacesOf(IDictionary<string, JsonElement>? arguments, string folder) =>
        [.. (arguments ?? new Dictionary<string, JsonElement>()).Where(argument => McpTools.Places.ContainsKey(argument.Key))
            .SelectMany(argument => Texts(argument.Value).Select(given => (argument.Key, Given: given)))
            .Where(place => Path.IsPathFullyQualified(place.Given) || McpTools.Places[place.Key] && !Path.IsPathRooted(place.Given))
            .Select(place => (place.Key, place.Given, Full: Path.Combine(folder, place.Given)))
            .Where(place => FoundPaths.Askable(place.Full, [folder]))
            .Select(place => new Named(place.Key, place.Given, PathNames.Canonical(place.Full)))];

    /// <summary>A call's arguments that name places, each as it was given but with those places in full.</summary>
    private static Dictionary<string, JsonElement> InFull(IDictionary<string, JsonElement> arguments, IReadOnlyList<Named> places) =>
        places.GroupBy(place => place.Argument, StringComparer.Ordinal).ToDictionary(named => named.Key, named =>
        {
            JsonElement given = arguments[named.Key];
            string Full(string text) => named.FirstOrDefault(place => place.Given == text)?.Path ?? text;
            return given.ValueKind switch
            {
                JsonValueKind.Array => JsonSerializer.SerializeToElement(Texts(given).Select(Full)),
                JsonValueKind.Object => JsonSerializer.SerializeToElement(given.EnumerateObject().GroupBy(each => Full(each.Name), StringComparer.Ordinal)
                    .ToDictionary(each => each.Key, each => each.Last().Value, StringComparer.Ordinal)),
                _ => JsonSerializer.SerializeToElement(named.First().Path),
            };
        }, StringComparer.Ordinal);

    /// <summary>The words an argument gives: its own, each of a list's, or the names an object keys its values by.</summary>
    private static IEnumerable<string> Texts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() is { Length: > 0 } text ? [text] : [],
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Texts),
        JsonValueKind.Object => value.EnumerateObject().Select(each => each.Name),
        _ => [],
    };

    /// <summary>The worktrees of the repository whose work tree is <paramref name="own"/>, itself among them: git asked again
    /// once what it keeps of them has changed, or where it could not say before. None where it can't, saying why, or does not
    /// list <paramref name="own"/>.</summary>
    private async Task<(IReadOnlyList<string> Folders, string? Unread)> ListedAsync(string own, CancellationToken cancel)
    {
        await reading.WaitAsync(cancel);
        try
        {
            if (listed is { } last && PathNames.Same(last.Repository.Root, own) && last.Repository.LinkedWorktreesStamp == last.Stamp)
            {
                return (last.Folders, null);
            }
            listed = null;
            GitLookup lookup = await Git.OpenAsync(own, cancel);
            if (lookup.Tree is not { } repository)
            {
                return ([], lookup.Refused?.English);
            }
            string stamp = repository.LinkedWorktreesStamp;
            (IReadOnlyList<string> folders, Words? unread) = await repository.WorktreeFoldersAsync();
            if (folders.Count > 0)
            {
                listed = (repository, stamp, folders);
            }
            return (folders, unread?.English);
        }
        finally
        {
            reading.Release();
        }
    }
}
