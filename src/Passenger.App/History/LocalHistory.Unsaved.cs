using System.Diagnostics;
using System.Globalization;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.History;

/// <summary>A changed file's text as typed so far, with the text it was last loaded or saved with, and how its save would
/// store both: taken on the window's thread, which reads none of it.</summary>
public sealed record UnsavedEdit(TextSnapshot Text, TextSnapshot Saved, System.Text.Encoding Encoding, bool HasBom, bool CrBreaks);

/// <summary>Text typed in a file whose Passenger ended before a save took it: its set and content in Local History, when it
/// was kept, and whether the file on disk is still as it was when it was typed.</summary>
public sealed record UnsavedText(string Path, long Set, DateTimeOffset Time, string Hash, bool AsTyped);

/// <summary>Text typed and not saved: kept as a line of its own beside the file's versions, never as what the file holds.
/// The last text a Passenger kept of a file stands for all it kept before, whose content goes at once, and goes itself once a
/// save takes it or the typing is undone. Left by a Passenger that ended (the system's session, a crash, a kill), it is the
/// next one's to say (<see cref="UnsavedAsync"/>), until answered (<see cref="AnswerUnsaved"/>), a version from then on.</summary>
public sealed partial class LocalHistory
{
    /// <summary>This process as its lines of the log name it, by its id and when it started, as an id comes again.</summary>
    private static readonly string Self = string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{StartOf(Environment.ProcessId)}");

    /// <summary>The queues writing now, of every history, which the process waits for as it ends (<see cref="AllLanded"/>).</summary>
    private static readonly HashSet<Task> Writing = [];

    /// <summary>The texts kept and not yet answered for, on the gate: one of a file for each Passenger that kept it, and
    /// where that file is since it moved.</summary>
    private readonly List<(HistoryEvent Kept, string Path)> unsaved = [];

    /// <summary>The files whose text this process still holds in an editor, on the gate.</summary>
    private readonly HashSet<string> typing = new(PathNames.Comparer);

    /// <summary>Other Passengers the log names, once found ended, on the gate.</summary>
    private readonly HashSet<string> ended = new(StringComparer.Ordinal);

    /// <summary>The content of texts this process kept that no longer count, to be let go of, on the queue.</summary>
    private readonly List<string> outdated = [];

    /// <summary>The text files were last loaded or saved with, by its hash, on the queue: read once for each.</summary>
    private readonly Dictionary<string, (TextSnapshot Text, string Hash)> savedAs = new(PathNames.Comparer);

    /// <summary>What a share's file was last found to hold, on the gate: when it was looked at, whether its host answered, its
    /// text's hash, and whether a look is out now.</summary>
    private readonly Dictionary<string, (DateTimeOffset At, bool Answered, string? Hash, bool Looking)> remote = new(PathNames.Comparer);

    /// <summary>How long what a share's file held stands before it is looked at again, and a host that did not answer is left.</summary>
    private static readonly TimeSpan LookStands = TimeSpan.FromSeconds(10), AwayStands = TimeSpan.FromMinutes(1);

    /// <summary>Done once every history has written what it was given.</summary>
    public static Task AllLanded()
    {
        lock (Writing)
        {
            return Task.WhenAll([.. Writing]);
        }
    }

    /// <summary>Keeps a changed file's text as it stands: whether the disk has it now, or had it already. Not kept for a file
    /// the history keeps nothing of, nor while it keeps nothing new.</summary>
    public Task<bool> KeepUnsaved(string path, UnsavedEdit edit)
    {
        if (!keepsNew || !KeepsUnsaved(path))
        {
            return Task.FromResult(false);
        }
        DateTimeOffset time = Keeping.Clock();
        TaskCompletionSource<bool> kept = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(() =>
        {
            bool stands = false;
            try
            {
                stands = RecordUnsaved(path, edit, time);
            }
            finally
            {
                kept.SetResult(stands);
            }
        });
        return kept.Task;
    }

    /// <summary>A file's text was saved, or its typing undone: what was kept of it here is no version, and goes.</summary>
    public void UnsavedGone(string path) => Enqueue(() =>
    {
        savedAs.Remove(path);
        lock (gate)
        {
            typing.Remove(path);
        }
        Append([.. UnsavedOf(path).Where(u => u.By == Self).Select(u => Gone(u, path))]);
    });

    /// <summary>A file closed with its text kept and its save never landed: no editor holds the text any more, so it is offered.</summary>
    public void LeftUnsaved(string path) => Enqueue(() =>
    {
        lock (gate)
        {
            changed |= typing.Remove(path);
        }
    });

    /// <summary>Has a share's file looked at anew, as its host has just answered; what it was found to hold stands until then.</summary>
    public void LookAnew(string path)
    {
        lock (gate)
        {
            if (remote.TryGetValue(path, out (DateTimeOffset At, bool Answered, string? Hash, bool Looking) last) && last.At != default)
            {
                remote[path] = last with { At = last.At - AwayStands };
            }
        }
    }

    /// <summary>What a share's file holds, as last looked at, asked apart from the queue, which a host that is away would hold up:
    /// null until the first look has answered, or had its moment.</summary>
    private (bool Answered, string? Hash)? OnShare(string path)
    {
        (DateTimeOffset At, bool Answered, string? Hash, bool Looking) last;
        lock (gate)
        {
            bool known = remote.TryGetValue(path, out last);
            if (known && (last.Looking || Keeping.Clock() - last.At < (last.Answered ? LookStands : AwayStands)))
            {
                return last.At == default ? null : (last.Answered, last.Hash);
            }
            remote[path] = last with { Looking = true };
        }
        IdeErrors.Observe(LookOnShareAsync(path));
        return last.At == default ? null : (last.Answered, last.Hash);
    }

    private async Task LookOnShareAsync(string path)
    {
        // Unheld: a host that is away keeps its thread for as long as the system tries it.
        Task<(bool Answered, string? Hash)> looking = BackgroundWork.UnheldThread(() =>
            ShareFiles.Look(path) is var answer && answer == ShareAnswer.There ? (true, ReadKept(path) is { } bytes ? Hash(bytes) : null) : (answer == ShareAnswer.Gone, (string?)null));
        if (await Task.WhenAny(looking, Task.Delay(Waits.Of(ShareFiles.Moment))).ConfigureAwait(false) != looking)
        {
            // Offered meanwhile, as of a host away.
            Take(path, (false, null), looking: true);
        }
        Take(path, await looking.ConfigureAwait(false), looking: false);
    }

    private void Take(string path, (bool Answered, string? Hash) found, bool looking) => Enqueue(() =>
    {
        lock (gate)
        {
            bool known = remote.TryGetValue(path, out (DateTimeOffset At, bool Answered, string? Hash, bool Looking) last);
            changed |= known && (last.At == default || (last.Answered, last.Hash) != found);
            if (known)
            {
                remote[path] = (Keeping.Clock(), found.Answered, found.Hash, looking);
            }
        }
    });

    /// <summary>The person answered for a file's text kept unsaved (put back, hidden, or let go of without a save): it is asked
    /// about no more, here or in any Passenger, and stays among the file's versions.</summary>
    /// <param name="upTo">The newest set answered for: what was typed since stays unsaved. None for all, this process's too.</param>
    public void AnswerUnsaved(string path, long? upTo = null)
    {
        DateTimeOffset time = Keeping.Clock();
        Enqueue(() =>
        {
            if (upTo is null)
            {
                lock (gate)
                {
                    typing.Remove(path);
                }
            }
            Append([.. UnsavedOf(path).Where(u => upTo is not { } last || u.Set <= last && !IsHeld(u, path))
                .Select(u => new HistoryEvent(NewSet(), time, HistoryKind.Answered, path, null, u.After, null, null) { By = u.By })]);
        });
    }

    /// <summary>The texts kept unsaved by Passengers that have ended and not answered for, the newest of each file: one the
    /// file came to hold after all goes instead. A share's is told of once its file was looked at, or its host had a moment to
    /// answer (<see cref="Changed"/>).</summary>
    public Task<IReadOnlyList<UnsavedText>> UnsavedAsync()
    {
        TaskCompletionSource<IReadOnlyList<UnsavedText>> found = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(() =>
        {
            List<UnsavedText> left = [];
            try
            {
                CatchUp();
                List<HistoryEvent> saved = [];
                foreach (IGrouping<string, (HistoryEvent Kept, string Path)> file in Left().GroupBy(u => u.Path, PathNames.Comparer))
                {
                    string? now;
                    if (FoundPaths.IsRemote(file.Key))
                    {
                        if (OnShare(file.Key) is not { } there)
                        {
                            continue;
                        }
                        now = there.Hash;
                    }
                    else
                    {
                        now = ReadKept(file.Key) is { } bytes ? Hash(bytes) : null;
                    }
                    saved.AddRange(file.Where(u => u.Kept.After == now).Select(u => Gone(u.Kept, file.Key)));
                    if (file.Where(u => u.Kept.After != now).Select(u => u.Kept).MaxBy(u => u.Time) is { } last)
                    {
                        left.Add(new UnsavedText(file.Key, last.Set, last.Time, last.After!, now is not null && now == last.Before));
                    }
                }
                Append(saved);
            }
            finally
            {
                found.SetResult(left);
            }
        });
        return found.Task;
    }

    /// <summary>The line taking away what a Passenger kept of a file's unsaved text.</summary>
    private HistoryEvent Gone(HistoryEvent kept, string path) =>
        new(NewSet(), Keeping.Clock(), HistoryKind.Unsaved, path, null, null, null, null) { By = kept.By };

    private bool RecordUnsaved(string path, UnsavedEdit edit, DateTimeOffset time)
    {
        byte[] bytes = Stored(edit.Text);
        if (!IsText(bytes))
        {
            return false;
        }
        if (!savedAs.TryGetValue(path, out (TextSnapshot Text, string Hash) saved) || !ReferenceEquals(saved.Text, edit.Saved))
        {
            savedAs[path] = saved = (edit.Saved, Hash(Stored(edit.Saved)));
        }
        lock (gate)
        {
            typing.Add(path);
        }
        string hash = Hash(bytes);
        if (UnsavedOf(path).Any(u => u.By == Self && u.After == hash))
        {
            return true;
        }
        Store(bytes);
        Append([new HistoryEvent(NewSet(), time, HistoryKind.Unsaved, path, null, saved.Hash, hash, null) { By = Self }]);
        return true;

        // As a save stores it: in UTF-8 where the file's encoding does not hold the text.
        byte[] Stored(TextSnapshot text)
        {
            string written = text.ToString();
            return FileText.Unheld(edit.Encoding, written) is null
                ? FileText.Encoded(written, edit.Encoding, edit.HasBom, edit.CrBreaks)
                : FileText.Encoded(written, new System.Text.UTF8Encoding(false), false, edit.CrBreaks);
        }
    }

    /// <summary>The texts kept of a file and not yet answered for, whichever Passenger kept each.</summary>
    private List<HistoryEvent> UnsavedOf(string path)
    {
        lock (gate)
        {
            return [.. unsaved.Where(u => PathNames.Same(u.Path, path)).Select(u => u.Kept)];
        }
    }

    /// <summary>The texts not yet answered for whose Passenger holds them no more.</summary>
    private List<(HistoryEvent Kept, string Path)> Left()
    {
        List<(HistoryEvent Kept, string Path)> all;
        lock (gate)
        {
            all = [.. unsaved];
        }
        return [.. all.Where(u => !IsHeld(u.Kept, u.Path))];
    }

    /// <summary>Whether an editor still holds the text kept of a file: this process's, or another Passenger's that runs.</summary>
    private bool IsHeld(HistoryEvent kept, string path)
    {
        lock (gate)
        {
            if (kept.By == Self)
            {
                return typing.Contains(path);
            }
            if (kept.By is null || ended.Contains(kept.By))
            {
                return false;
            }
        }
        if (kept.By.Split('-') is [var id, var started] && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int process)
            && DotnetProcesses.Runs(process) && StartOf(process).ToString(CultureInfo.InvariantCulture) == started)
        {
            return true;
        }
        lock (gate)
        {
            ended.Add(kept.By);
        }
        return false;
    }

    /// <summary>When a process started, in whole seconds, which every process reads alike; 0 for one gone.</summary>
    private static long StartOf(int process) => DotnetProcesses.StartedAt(process) is { } at ? (long)Math.Round(at.Subtract(DateTime.UnixEpoch).TotalSeconds) : 0;

    /// <summary>Takes in a line of unsaved text or its answer, under the gate; false for no news. A Passenger's later text of a
    /// file takes the place of its earlier one, and one with no content takes that away.</summary>
    private bool TakeUnsaved(HistoryEvent kept)
    {
        if (kept.Kind == HistoryKind.Answered)
        {
            changed |= unsaved.RemoveAll(u => PathNames.Same(u.Path, kept.Path!) && u.Kept.By == kept.By && u.Kept.After == kept.Before) > 0;
            events.Add(kept);
            return true;
        }
        int at = unsaved.FindIndex(u => PathNames.Same(u.Path, kept.Path!) && u.Kept.By == kept.By);
        if (at >= 0)
        {
            HistoryEvent earlier = unsaved[at].Kept;
            if (earlier.Set >= kept.Set)
            {
                return false;
            }
            unsaved.RemoveAt(at);
            events.Remove(earlier);
            if (earlier.By == Self)
            {
                outdated.Add(earlier.After!);
            }
        }
        // What is typed here is no news to who looks at the history.
        changed |= kept.By != Self;
        if (kept.After is not null)
        {
            edited.Add(kept.Path!);
            unsaved.Add((kept, kept.Path!));
            events.Add(kept);
        }
        return at >= 0 || kept.After is not null;
    }

    /// <summary>The files of a move, its unsaved texts with them, under the gate.</summary>
    private void MoveUnsaved(string from, string to)
    {
        for (int i = 0; i < unsaved.Count; i++)
        {
            if (PathNames.Within(unsaved[i].Path, from))
            {
                unsaved[i] = (unsaved[i].Kept, PathNames.Moved(unsaved[i].Path, from, to));
            }
        }
        foreach (string path in typing.Where(t => PathNames.Within(t, from)).ToList())
        {
            typing.Remove(path);
            typing.Add(PathNames.Moved(path, from, to));
        }
    }

    /// <summary>Lets go of the texts the log no longer has, written again by another Passenger's prune since they were
    /// read, under the gate.</summary>
    private void ForgetUnsaved(IReadOnlySet<string> logged)
    {
        foreach ((HistoryEvent kept, _) in unsaved.Where(u => !logged.Contains(Key(u.Kept))).ToList())
        {
            events.Remove(kept);
        }
        changed |= unsaved.RemoveAll(u => !logged.Contains(Key(u.Kept))) > 0;
    }

    /// <summary>Deletes the content of the texts of this process that no longer count, but what a version names too, while the
    /// history is held for the change that took their place.</summary>
    private void LetGoOfOutdated()
    {
        HashSet<string> named;
        lock (gate)
        {
            named = new(events.SelectMany(e => new[] { e.Before, e.After }).OfType<string>(), StringComparer.Ordinal);
        }
        foreach (string hash in outdated.Where(h => !named.Contains(h)))
        {
            File.Delete(BlobPath(hash));
        }
        outdated.Clear();
    }

    /// <summary>What an onlooker sees of the events, under the gate: no answers, and no text an editor still holds.</summary>
    private List<HistoryEvent> Shown()
    {
        HashSet<HistoryEvent> held = new(unsaved.Where(u => IsHeld(u.Kept, u.Path)).Select(u => u.Kept), ReferenceEqualityComparer.Instance);
        return [.. events.Where(e => e.Kind is not (HistoryKind.Answered or HistoryKind.Opened) && !held.Contains(e))];
    }
}
