using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.App.CSharp;

/// <summary>What another program wrote in the documents the server reads from disk, which it holds as they were until the
/// folder's watcher tells it of the write, a moment later (longer on a loaded machine) or never where the system dropped the
/// change: taken in before an agent's question of the code (<see cref="TakeInWrittenAsync"/>), so the answer is of the
/// files as they stand, and followed for what counts the code unasked (<see cref="FollowWrittenAsync"/>), which waits for
/// the server's word, never where commands wait.</summary>
public sealed partial class CSharpService
{
    /// <summary>The session the last look was of, and when it began on the wall clock, as a file's write is: the next looks at
    /// what was written since.</summary>
    private (RoslynSession Session, DateTime Began)? writtenLook;

    /// <summary>The text of each file another program wrote that the server was last seen to hold as the disk has it, by its
    /// fingerprint (none where it holds no document of it), in the session of <see cref="tookInOf"/>: a text the server took
    /// in counts as a change of its answers once (<see cref="WrittenLately.TookIn"/>), however many looks find it written.</summary>
    private Dictionary<string, string?> tookIn = new(PathNames.Comparer);
    private RoslynSession? tookInOf;

    /// <summary>How often a file told the server is asked of again until it holds it as the disk has it.</summary>
    private static readonly TimeSpan ReadingEvery = TimeSpan.FromMilliseconds(50);

    /// <summary>The session the follow's last look was of (<see cref="FollowWrittenAsync"/>), when it began on the wall clock,
    /// and the number of the latest change heard then: its next look is of what was written or heard since, apart from the
    /// commands' (<see cref="writtenLook"/>).</summary>
    private (RoslynSession Session, DateTime Began, long Heard)? followedLook;

    /// <summary>The files written on disk the follow last found the server holding otherwise than the disk.</summary>
    private HashSet<string> followedUnread = new(PathNames.Comparer);

    /// <summary>The follow under way, let go by the next or as the service ends.</summary>
    private CancellationTokenSource? following;

    /// <summary>How many times the server said its solution moved other than by an open file's text (<see cref="Moved"/>),
    /// and what waits for the next time.</summary>
    private long moves;
    private TaskCompletionSource? nextMove;

    /// <summary>How long the follow waits for the server's word before it asks anyway, doubled at each such ask.</summary>
    private static TimeSpan AskedUntoldAfter => Waits.Of(TimeSpan.FromSeconds(1));

    /// <summary>How many times the follow asks the server with no word from it while it holds anything written otherwise than
    /// the disk, however many looks find more: after them, it asks only at a word.</summary>
    public const int AskedUntold = 4;

    /// <summary>How many more times the follow may ask with no word from the server, and after how long, until it is found
    /// to hold as the disk has them all the files the follow waits for.</summary>
    private (int Left, TimeSpan Apart) untold;

    /// <summary>Takes in what was written on disk that the server may hold as it was: each document it reads from disk
    /// written or gone since the last look (or its start), and each file heard changed, that it holds otherwise than the
    /// disk (one gone still held), those no watcher heard told it as found, all waited for until it holds them as the disk
    /// has them, up to <paramref name="within"/> from its start (<paramref name="waiting"/> told the first meanwhile). Null
    /// once it does, or where it cannot say (not loaded, no Passenger extension); else the first it does not.</summary>
    public async Task<string?> TakeInWrittenAsync(TimeSpan within, Action<string?>? waiting, CancellationToken cancel)
    {
        UiThread.Check();
        if (session is not { IsLoaded: true, Server.ExtensionProblem: null } asked)
        {
            return null;
        }
        Deadline until = Deadline.In(within);
        DateTime began = DateTime.UtcNow;
        DateTime since = (writtenLook is { } last && last.Session == asked ? last.Began : asked.Server.WatchedFiles.Since) - ServerWatches.Rounding;
        HashSet<string> open = OpenPaths();
        WrittenLately lately;
        IReadOnlyList<Roslyn.Extension.TextHeld> texts;
        try
        {
            lately = await asked.WrittenSinceAsync(since, cancel);
            texts = await HeldOfAsync(asked, lately, [], open, cancel);
        }
        catch (LanguageServerFailed)
        {
            // A server gone, or one refusing, is said as it is; its answer is as of what it holds.
            return null;
        }
        writtenLook = (asked, began);
        Dictionary<string, string?> held = texts.ToDictionary(t => t.Path, t => t.Hash, PathNames.Comparer);
        List<string> unread = await Unread(texts, cancel);
        HashSet<string> heard = new(asked.Server.WatchedFiles.Changing().Paths, PathNames.Comparer);
        await TellUnheardAsync(asked, unread.Where(p => !heard.Contains(p)), cancel);
        bool waited = unread.Count > 0;
        if (waited)
        {
            waiting?.Invoke(unread[0]);
        }
        try
        {
            while (unread.Count > 0 && !until.Passed && session == asked)
            {
                await Task.Delay(ReadingEvery, cancel);
                IReadOnlyList<Roslyn.Extension.TextHeld> again = await asked.HeldTextsAsync(unread, cancel);
                foreach (Roslyn.Extension.TextHeld text in again)
                {
                    held[text.Path] = text.Hash;
                }
                unread = await Unread(again, cancel);
            }
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
        finally
        {
            if (waited)
            {
                waiting?.Invoke(null);
            }
        }
        // Those it holds open are the editor's, not the disk's: left as they were.
        lately.Settle([.. unread, .. open], unread);
        Counted(asked, lately, held, unread);
        return unread.Count > 0 && session == asked ? unread[0] : null;
    }

    /// <summary>Follows what was written on disk for what counts the code unasked (the signposts), never a command: one look
    /// now at what was written or heard since its last, then, while the server holds any of it otherwise than the disk,
    /// another only at the server's word that its solution moved after it was told of one (<see cref="Moved"/>), and short of
    /// that word a few times, further apart each time. <paramref name="takenIn"/> is called each time more was found taken in,
    /// or once where it cannot say. Done once the first look is: what follows holds nothing; nothing is settled.</summary>
    public async Task FollowWrittenAsync(Action takenIn)
    {
        UiThread.Check();
        following?.Cancel();
        following = null;
        if (disposed || session is not { IsLoaded: true, Server.ExtensionProblem: null } asked)
        {
            takenIn();
            return;
        }
        CancellationTokenSource mine = following = new();
        long seen = moves;
        DateTime began = DateTime.UtcNow;
        (DateTime since, long heardAfter) = followedLook is { } last && last.Session == asked ? (last.Began, last.Heard) : (asked.Server.WatchedFiles.Since, 0);
        HashSet<string> before = followedLook?.Session == asked ? followedUnread : [];
        if (before.Count == 0)
        {
            untold = (AskedUntold, AskedUntoldAfter);
        }
        HashSet<string> open = OpenPaths();
        WrittenLately lately;
        IReadOnlyList<Roslyn.Extension.TextHeld> texts;
        List<string> unread;
        try
        {
            lately = await asked.WrittenSinceAsync(since - ServerWatches.Rounding, heardAfter, mine.Token);
            texts = await HeldOfAsync(asked, lately, before, open, mine.Token);
            unread = await Unread(texts, mine.Token);
            if (following != mine)
            {
                return;
            }
            followedLook = (asked, began, lately.AsOf);
            await TellUnheardAsync(asked, unread.Where(p => !asked.Server.WatchedFiles.IsChanging(p)), mine.Token);
        }
        catch (LanguageServerFailed)
        {
            // A server refusing cannot say what it took in: counted as it stands.
            takenIn();
            return;
        }
        catch (OperationCanceledException) when (mine.IsCancellationRequested)
        {
            // A later follow begun, which looks at this one's files too.
            return;
        }
        followedUnread = new(unread, PathNames.Comparer);
        if (Counted(asked, lately, texts.ToDictionary(t => t.Path, t => t.Hash, PathNames.Comparer), unread) || unread.Count == 0)
        {
            takenIn();
        }
        if (unread.Count > 0 && following == mine)
        {
            IdeErrors.Observe(FollowUnreadAsync(asked, lately, mine, seen, takenIn));
        }
    }

    /// <summary>What the follow's first look found unread, asked of again only at the server's word that its solution moved
    /// after it was told of one of them, or short of it <see cref="AskedUntold"/> times; ends once none is left, or as the
    /// follow is let go, and holds nothing meanwhile.</summary>
    private async Task FollowUnreadAsync(RoslynSession asked, WrittenLately lately, CancellationTokenSource mine, long seen, Action takenIn)
    {
        WatchedFiles watched = asked.Server.WatchedFiles;
        HashSet<string> awaited = new(followedUnread, PathNames.Comparer);
        HashSet<string> sent = new(PathNames.Comparer);
        EventHandler<IReadOnlyList<FileEvent>> onSent = (_, changes) =>
        {
            lock (sent)
            {
                sent.UnionWith(changes.Select(c => c.Path).Where(awaited.Contains));
            }
        };
        watched.Sent += onSent;
        // Let go of at once as the follow is, so a server kept for another window keeps nothing of this one.
        using CancellationTokenRegistration letGo = mine.Token.Register(() => watched.Sent -= onSent);
        HashSet<string> told = new(followedUnread.Where(p => watched.ToldAt(p) is not null), PathNames.Comparer);
        try
        {
            while (followedUnread.Count > 0 && session == asked && following == mine)
            {
                bool word = await MoveAsync(seen, untold.Left > 0 ? untold.Apart : Timeout.InfiniteTimeSpan, mine.Token);
                seen = moves;
                lock (sent)
                {
                    told.UnionWith(sent);
                    sent.Clear();
                }
                told.IntersectWith(followedUnread);
                if (word && told.Count == 0)
                {
                    continue;
                }
                if (!word)
                {
                    untold = (untold.Left - 1, untold.Apart * 2);
                }
                IReadOnlyList<Roslyn.Extension.TextHeld> again = await asked.HeldTextsAsync([.. followedUnread], mine.Token);
                List<string> unread = await Unread(again, mine.Token);
                if (following != mine || session != asked)
                {
                    return;
                }
                bool fewer = unread.Count < followedUnread.Count;
                followedUnread = new(unread, PathNames.Comparer);
                if (Counted(asked, lately, again.ToDictionary(t => t.Path, t => t.Hash, PathNames.Comparer), unread) || fewer)
                {
                    takenIn();
                }
            }
        }
        catch (LanguageServerFailed)
        {
            // A server gone or refusing: what is counted is asked again as it comes back.
        }
        catch (OperationCanceledException) when (mine.IsCancellationRequested)
        {
            // Let go: the service ended, or a later follow looks at these files too.
        }
        finally
        {
            watched.Sent -= onSent;
        }
    }

    /// <summary>The server said its solution moved other than by an open file's text (its diagnostics refreshed, its projects
    /// loaded), as it does a while after it took in a file written on disk: the follow under way looks again.</summary>
    private void Moved(RoslynSession from)
    {
        if (session != from)
        {
            return;
        }
        moves++;
        nextMove?.TrySetResult();
        nextMove = null;
    }

    /// <summary>Whether the server said its solution moved since <paramref name="seen"/> of its words, waiting for the next up
    /// to <paramref name="within"/>.</summary>
    private async Task<bool> MoveAsync(long seen, TimeSpan within, CancellationToken cancel)
    {
        if (moves > seen)
        {
            return true;
        }
        Task next = (nextMove ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        try
        {
            await next.WaitAsync(within, cancel);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>The paths of the documents the server holds open, which are the editor's, not the disk's.</summary>
    private HashSet<string> OpenPaths() => new([.. documents.Where(d => d.Value.Lsp is not null).Select(d => d.Key.Path)], PathNames.Comparer);

    /// <summary>The texts the server holds of what a look found written or heard changed, and of <paramref name="also"/>, but
    /// those it holds open.</summary>
    private static async Task<IReadOnlyList<Roslyn.Extension.TextHeld>> HeldOfAsync(RoslynSession asked, WrittenLately lately, IEnumerable<string> also,
        HashSet<string> open, CancellationToken cancel)
    {
        List<string> asking = [.. lately.Written.Select(w => w.Path).Concat(lately.Changed.Select(c => c.Path)).Concat(also)
            .Distinct(PathNames.Comparer).Where(p => !open.Contains(p))];
        return asking.Count == 0 ? [] : await asked.HeldTextsAsync(asking, cancel);
    }

    /// <summary>Tells the server of files found held otherwise than the disk that no watcher heard changed.</summary>
    private static async Task TellUnheardAsync(RoslynSession asked, IEnumerable<string> unheard, CancellationToken cancel)
    {
        List<FileEvent> untold = [.. unheard.Select(p => new FileEvent(PathNames.Canonical(p), File.Exists(p) ? FileChangeType.Changed : FileChangeType.Deleted))];
        if (untold.Count > 0)
        {
            // Matched against every watcher, so off the window's thread.
            await BackgroundWork.Run(() => asked.Server.WatchedFiles.TellFound(untold), cancel);
        }
    }

    /// <summary>Counts the server's answers moved once for the texts a look found taken in that no look found before: it took
    /// them in a while after it was told of them, so a pull asked meanwhile is of the text before, however the count stood.
    /// Whether any was.</summary>
    private bool Counted(RoslynSession asked, WrittenLately lately, Dictionary<string, string?> held, IReadOnlyCollection<string> unread)
    {
        if (tookInOf != asked)
        {
            tookIn = new(PathNames.Comparer);
            tookInOf = asked;
        }
        if (session != asked || held.Where(h => !unread.Contains(h.Key, PathNames.Comparer) && (!tookIn.TryGetValue(h.Key, out string? counted) || counted != h.Value))
            .ToList() is not [_, ..] taken)
        {
            return false;
        }
        foreach ((string path, string? text) in taken)
        {
            tookIn[path] = text;
        }
        lately.TookIn();
        return true;
    }

    /// <summary>The files of these the server holds otherwise than the disk has them, gone from it among them, each read off
    /// the window's thread, as they may be of any size. One a project names and nobody wrote is held as an empty text for good.</summary>
    private static Task<List<string>> Unread(IReadOnlyList<Roslyn.Extension.TextHeld> texts, CancellationToken cancel) =>
        BackgroundWork.Run(() => texts.Where(t => t.Hash is { } hash && (HeldTexts.OnDisk(t.Path, hash) == false || hash != NoText && !File.Exists(t.Path))).Select(t => t.Path).ToList(), cancel);

    private static readonly string NoText = Roslyn.Extension.TextHash.Of(string.Empty);
}
