using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.App.CSharp;

/// <summary>What another program wrote in the documents the server reads from disk, which it holds as they were until the
/// folder's watcher tells it of the write, a moment later (longer on a loaded machine) or never where the system dropped the
/// change: taken in before an agent's question of the code (<see cref="TakeInWrittenAsync"/>), so the answer is of the
/// files as they stand.</summary>
public sealed partial class CSharpService
{
    /// <summary>The session the last look was of, and when it began on the wall clock, as a file's write is: the next looks at
    /// what was written since.</summary>
    private (RoslynSession Session, DateTime Began)? writtenLook;

    /// <summary>The text of each file another program wrote that the server was last seen to hold as the disk has it, by its
    /// fingerprint (none where it holds no document of it), in the session the last look was of: a text the server took in
    /// counts as a change of its answers once (<see cref="WrittenLately.TookIn"/>), however many looks find it written.</summary>
    private Dictionary<string, string?> tookIn = new(PathNames.Comparer);

    /// <summary>How often a file told the server is asked of again until it holds it as the disk has it.</summary>
    private static readonly TimeSpan ReadingEvery = TimeSpan.FromMilliseconds(50);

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
        HashSet<string> open = new([.. documents.Where(d => d.Value.Lsp is not null).Select(d => d.Key.Path)], PathNames.Comparer);
        WrittenLately lately;
        IReadOnlyList<Roslyn.Extension.TextHeld> texts;
        try
        {
            lately = await asked.WrittenSinceAsync(since, cancel);
            List<string> asking = [.. lately.Written.Select(w => w.Path).Concat(lately.Changed.Select(c => c.Path))
                .Distinct(PathNames.Comparer).Where(p => !open.Contains(p))];
            texts = asking.Count == 0 ? [] : await asked.HeldTextsAsync(asking, cancel);
        }
        catch (LanguageServerFailed)
        {
            // A server gone, or one refusing, is said as it is; its answer is as of what it holds.
            return null;
        }
        if (writtenLook?.Session != asked)
        {
            tookIn = new(PathNames.Comparer);
        }
        writtenLook = (asked, began);
        Dictionary<string, string?> held = texts.ToDictionary(t => t.Path, t => t.Hash, PathNames.Comparer);
        List<string> unread = await Unread(texts, cancel);
        HashSet<string> heard = new(asked.Server.WatchedFiles.Changing().Paths, PathNames.Comparer);
        List<FileEvent> untold = [.. unread.Where(p => !heard.Contains(p))
            .Select(p => new FileEvent(PathNames.Canonical(p), File.Exists(p) ? FileChangeType.Changed : FileChangeType.Deleted))];
        if (untold.Count > 0)
        {
            // Matched against every watcher, so off the window's thread.
            await BackgroundWork.Run(() => asked.Server.WatchedFiles.TellFound(untold), cancel);
        }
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
        // Taken in a while after it was told of them: a pull asked meanwhile is of the text before, however the count stood.
        if (session == asked && held.Where(h => !unread.Contains(h.Key, PathNames.Comparer) && (!tookIn.TryGetValue(h.Key, out string? counted) || counted != h.Value))
            .ToList() is [_, ..] taken)
        {
            foreach ((string path, string? text) in taken)
            {
                tookIn[path] = text;
            }
            lately.TookIn();
        }
        return unread.Count > 0 && session == asked ? unread[0] : null;
    }

    /// <summary>The files of these the server holds otherwise than the disk has them, gone from it among them, each read off
    /// the window's thread, as they may be of any size.</summary>
    private static Task<List<string>> Unread(IReadOnlyList<Roslyn.Extension.TextHeld> texts, CancellationToken cancel) =>
        BackgroundWork.Run(() => texts.Where(t => t.Hash is { } hash && (HeldTexts.OnDisk(t.Path, hash) == false || !File.Exists(t.Path))).Select(t => t.Path).ToList(), cancel);
}
