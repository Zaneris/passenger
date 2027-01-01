using Passenger.App.Vcs;
using Passenger.Core;

namespace Passenger.App.History;

/// <summary>What Local History leaves out of what other programs do: a build that makes its generated files again beside the
/// sources changes nothing a person looks for. A file Git ignores is the person's only once they opened or changed it in
/// Passenger, and is then kept as any other; and one deleted and back with the bytes it had was never changed, ignored or
/// not, however long it was gone: its deletion is listed only until it is back.</summary>
public sealed partial class LocalHistory
{
    private static readonly IReadOnlySet<string> None = new HashSet<string>();

    /// <summary>The files changed in Passenger, and those shown to the person there, on the gate.</summary>
    private readonly HashSet<string> edited = new(PathNames.Comparer);
    private readonly HashSet<string> opened = new(PathNames.Comparer);

    /// <summary>The last notice waiting for what Git ignores, on the gate: each is taken once the one before it is.</summary>
    private Task asking = Task.CompletedTask;

    /// <summary>A file was shown to the person: kept from now on, ignored or not.</summary>
    public void ShownToPerson(string path)
    {
        lock (gate)
        {
            if (opened.Contains(path) || edited.Contains(path))
            {
                return;
            }
        }
        if (Records(path))
        {
            DateTimeOffset time = Keeping.Clock();
            Enqueue(() => Append([new HistoryEvent(NewSet(), time, HistoryKind.Opened, path, null, null, null, null)]));
        }
    }

    /// <summary>Takes a notice of what another program did once git said which of its files it ignores, those not the person's
    /// given to <paramref name="record"/> to leave out: asked once for the whole notice, before the history's queue, which a
    /// slow git never holds up, and only of files git has not answered for.</summary>
    private void AskFirst(IgnoredFiles ignored, IReadOnlyList<string> paths, IReadOnlySet<string> came, Action<IReadOnlySet<string>> record)
    {
        lock (gate)
        {
            Task before = asking;
            asking = BackgroundWork.Run(async () =>
            {
                await before.Ended();
                IReadOnlySet<string> leftOut = None;
                try
                {
                    leftOut = await ignored.AmongAsync(MayBeIgnored(paths, came));
                }
                finally
                {
                    Enqueue(() => record(leftOut));
                }
            });
            IdeErrors.Observe(asking);
        }
    }

    /// <summary>Queues a job once every notice before it has been, the ones waiting for git among them.</summary>
    private void AfterAsks(Action job)
    {
        lock (gate)
        {
            if (asking.IsCompleted)
            {
                Enqueue(job);
                return;
            }
            Task before = asking;
            asking = BackgroundWork.Run(async () =>
            {
                await before.Ended();
                Enqueue(job);
            });
            IdeErrors.Observe(asking);
        }
    }

    /// <summary>The files a notice may list, but the person's: those written, those known that went with a folder, and those of
    /// a folder come, unless they are more than are read of one (<see cref="BulkArrivals"/>).</summary>
    private List<string> MayBeIgnored(IReadOnlyList<string> paths, IReadOnlySet<string> came)
    {
        List<string> files = [];
        foreach (string path in paths)
        {
            if (Directory.Exists(path))
            {
                files.AddRange(came.Contains(path) ? Walk(path).Take(BulkArrivals.AtOnce + 1) : []);
                continue;
            }
            files.Add(path);
            if (!File.Exists(path))
            {
                lock (gate)
                {
                    files.AddRange(known.Keys.Where(k => PathNames.IsUnder(k, path)));
                }
            }
        }
        lock (gate)
        {
            return [.. files.Where(file => !edited.Contains(file) && !opened.Contains(file))];
        }
    }

    /// <summary>The line of a file another program deleted and that is back with the bytes it had, or null for any other change.</summary>
    private HistoryEvent? Returned(string path, string? was, string? now, DateTimeOffset time)
    {
        lock (gate)
        {
            return was is null && now is not null && lastChange.TryGetValue(path, out HistoryEvent? last) && IsUndoneBy(last, now)
                ? new HistoryEvent(NewSet(), time, HistoryKind.Returned, path, null, null, now, null) : null;
        }
    }

    /// <summary>The files another program deleted while the folder was open and put back as they were while it was not: found
    /// as the folder opens, by what they hold, as nobody was told of their return.</summary>
    private void TakeBack()
    {
        List<string> deleted;
        lock (gate)
        {
            deleted = [.. lastChange.Where(l => l.Value is { Kind: HistoryKind.Deleted, Name: ExternalChange }).Select(l => l.Key)];
        }
        DateTimeOffset time = Keeping.Clock();
        Append([.. deleted.Where(File.Exists).Select(file => ReadKept(file) is { } bytes ? Returned(file, null, Hash(bytes), time) : null).OfType<HistoryEvent>()]);
    }

    private static bool IsUndoneBy(HistoryEvent deleted, string now) =>
        deleted.Kind == HistoryKind.Deleted && deleted.Name == ExternalChange && deleted.Before == now;

    /// <summary>Takes in a file's return: the deletion before it is no change any more, under the gate.</summary>
    private bool TakeReturned(HistoryEvent kept)
    {
        known[kept.Path!] = kept.After;
        if (!lastChange.TryGetValue(kept.Path!, out HistoryEvent? last) || !IsUndoneBy(last, kept.After!))
        {
            return false;
        }
        events.Remove(last);
        lastChange.Remove(kept.Path!);
        if (events.FindLast(e => e.Kind is HistoryKind.Changed or HistoryKind.Created or HistoryKind.Deleted && PathNames.Same(e.Path!, kept.Path!)
            || e.Kind == HistoryKind.Moved && PathNames.Same(e.To!, kept.Path!)) is { } earlier)
        {
            lastChange[kept.Path!] = earlier;
        }
        changed = true;
        return true;
    }

    /// <summary>Takes in a file's first showing, no news to who looks at the history, under the gate; none of one changed in
    /// Passenger, which the log may have told only since the file was shown.</summary>
    private bool TakeOpened(HistoryEvent kept)
    {
        if (edited.Contains(kept.Path!) || !opened.Add(kept.Path!))
        {
            return false;
        }
        events.Add(kept);
        return true;
    }

    /// <summary>The files of a move, the person's still, under the gate.</summary>
    private void MoveOwn(string from, string to)
    {
        foreach (HashSet<string> persons in new[] { edited, opened })
        {
            foreach (string path in persons.Where(p => PathNames.Within(p, from)).ToList())
            {
                persons.Add(PathNames.Moved(path, from, to));
            }
        }
    }

    /// <summary>Whether an event may be taken back by a later line, which leaves both out of what is held.</summary>
    private static bool MayBeOutlived(HistoryEvent kept) =>
        kept.Kind is HistoryKind.Unsaved or HistoryKind.Returned || kept.Kind == HistoryKind.Deleted && kept.Name == ExternalChange;

    /// <summary>What says a file is the person's has been pruned with it: only what is left says so, under the gate.</summary>
    private void ForgetOwn()
    {
        edited.Clear();
        opened.Clear();
        foreach (HistoryEvent kept in events.Where(e => e.Path is not null))
        {
            switch (kept.Kind)
            {
                case HistoryKind.Opened:
                    opened.Add(kept.Path!);
                    break;
                case HistoryKind.Moved:
                    MoveOwn(kept.Path!, kept.To!);
                    break;
                case var _ when IsChangedHere(kept):
                    edited.Add(kept.Path!);
                    break;
            }
        }
    }

    /// <summary>Whether an event is a change made in Passenger, or by a program under the name of what the person ran.</summary>
    private static bool IsChangedHere(HistoryEvent kept) =>
        kept.Kind is HistoryKind.Changed or HistoryKind.Created or HistoryKind.Deleted or HistoryKind.Moved or HistoryKind.Unsaved && kept.Name != ExternalChange;
}
