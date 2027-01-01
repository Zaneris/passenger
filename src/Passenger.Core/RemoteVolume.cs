using System.Collections.Concurrent;

namespace Passenger.Core;

/// <summary>A volume another machine holds that the IDE works on: whether its host answers now. A host that is away keeps who
/// asks it waiting for as long as the system tries it, and in between has every file said not to be there at once, so a "not
/// there" of such a volume counts only once the volume has answered after it (<see cref="Answers"/>), and the window's thread
/// asks nothing of one but through <see cref="Near"/>. It is asked for its top folder alone, on a thread of its own, one
/// question at a time, as one may never come back; one with a folder or file open on it (<see cref="Work"/>) or away is asked
/// <see cref="Every"/> while a window is in front (<see cref="Heed"/>), and says as it goes and is back.</summary>
public sealed class RemoteVolume
{
    /// <summary>How long the volume has to answer before it counts as away: one that is there does within milliseconds.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    /// <summary>How long the window's thread waits for an answer before it goes on without, which no person notices.</summary>
    public static readonly TimeSpan AtOnce = TimeSpan.FromMilliseconds(100);

    /// <summary>How often a volume worked on is asked.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    /// <summary>How many names are kept as resolved on a volume; one more forgets them all.</summary>
    private const int Names = 20_000;

    private static readonly ConcurrentDictionary<string, RemoteVolume> Known = new(PathNames.Comparer);

    /// <summary>How many windows in front there are to ask for.</summary>
    private static int heeded;

    private readonly Lock gate = new();
    private readonly string root;
    private readonly Timer again;

    /// <summary>The paths resolved while the volume answered, each by the path asked for.</summary>
    private readonly ConcurrentDictionary<string, string> resolved = new(StringComparer.Ordinal);

    /// <summary>The question under way, under the gate; null for none.</summary>
    private Question? asking;
    private bool away;

    /// <summary>What asks for the window's thread, whether it did not answer in time, which stands until the volume is asked,
    /// and how many folders are open on the volume; under the gate.</summary>
    private Asker? asker;
    private bool doubted;
    private int worked;

    /// <summary>How many folders and files are open on such a volume: with none, a question of the disk costs what it does anywhere.</summary>
    private static int working;

    private RemoteVolume(string root, string name)
    {
        this.root = root;
        Name = name;
        again = new Timer(_ => AskAgain());
    }

    /// <summary>One question of the volume, and what came of it, null until something did.</summary>
    private sealed class Question
    {
        public bool? Answer { get; set; }

        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Whether the calling thread is the window's, as the app says.</summary>
    public static Func<bool> OnWindow { get; set; } = static () => false;

    /// <summary>What answers in the volumes' place, given a volume's top folder, for a test; null for the volumes themselves.</summary>
    public static Func<string, bool>? StandIn { get; set; }

    /// <summary>The volume of another machine's a path lies on, told without asking it anything; null for this machine's own.</summary>
    public static RemoteVolume? Of(string path) =>
        RemoteVolumes.RootOf(path) is { } root ? Known.GetOrAdd(root, static (root, path) => new RemoteVolume(root, RemoteVolumes.Of(path) ?? root), path) : null;

    /// <summary>What a person knows the volume by (<see cref="RemoteVolumes.Of"/>), a share's own name where it is no drive or mount.</summary>
    public string Name { get; }

    /// <summary>Whether the volume did not answer when it was last asked.</summary>
    public bool IsAway
    {
        get
        {
            lock (gate)
            {
                return away;
            }
        }
    }

    /// <summary>Whether a folder is open on the volume.</summary>
    public bool IsWorkedOn
    {
        get
        {
            lock (gate)
            {
                return worked > 0;
            }
        }
    }

    /// <summary>Done once the volume, away, is back: at once where it is not away, or no folder is open on it any more, whose
    /// close ends the wait.</summary>
    public async Task WaitBackAsync()
    {
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Back += End;
        Left += End;
        try
        {
            lock (gate)
            {
                if (!away || worked == 0)
                {
                    return;
                }
            }
            await ended.Task.ConfigureAwait(false);
        }
        finally
        {
            Back -= End;
            Left -= End;
        }

        void End() => ended.TrySetResult();
    }

    /// <summary>The last folder open on the volume was closed.</summary>
    private event Action? Left;

    /// <summary>The volume, away, has answered; raised on any thread.</summary>
    public event Action? Back;

    /// <summary>The volume no longer answers; raised on any thread.</summary>
    public event Action? Gone;

    /// <summary>A folder or file is open on the volume until disposed: it is asked from now on whether it is there, and the window's
    /// thread asks after its paths only as <see cref="Near"/> does.</summary>
    public IDisposable Work()
    {
        lock (gate)
        {
            if (worked++ == 0)
            {
                again.Change(Every, Every);
            }
        }
        if (Interlocked.Increment(ref working) == 1)
        {
            PathNames.Near = Resolved;
        }
        return new Letting(() =>
        {
            bool left;
            lock (gate)
            {
                left = --worked == 0;
                if (left && !away)
                {
                    again.Change(Timeout.Infinite, Timeout.Infinite);
                }
            }
            if (left)
            {
                Left?.Invoke();
            }
            if (Interlocked.Decrement(ref working) == 0)
            {
                PathNames.Near = null;
            }
        });
    }

    /// <summary>What <paramref name="ask"/> answers of a path, which may ask the disk. On the window's thread, of a path on a
    /// volume a folder or file is open on, it runs on another thread and is waited for at most <see cref="AtOnce"/>: past that, and
    /// while the volume is away, the answer is <paramref name="unknown"/>, which says what the caller does not knowing.</summary>
    public static T Near<T>(string path, Func<T> ask, T unknown)
    {
        if (Volatile.Read(ref working) == 0 || !OnWindow() || Of(path) is not { } volume)
        {
            return ask();
        }
        return volume.TryAsk(ask, out T? answer) ? answer : unknown;
    }

    /// <summary>Whether the volume a path lies on answers now, asked as <see cref="Near"/> asks, before work on the window's thread
    /// that asks the disk of many things; true of this machine's own and off the window's thread, where the work asks itself.</summary>
    public static bool Reaches(string path) => Near(path, () => Of(path)?.Answered() != false, false);

    /// <summary>Whether a file is there, as <see cref="Near"/> asks: <paramref name="unknown"/> where nothing is known.</summary>
    public static bool FileThere(string path, bool unknown = false) => Near(path, () => File.Exists(path), unknown);

    /// <inheritdoc cref="FileThere"/>
    public static bool FolderThere(string path, bool unknown = false) => Near(path, () => Directory.Exists(path), unknown);

    /// <summary>A path as the system names it, for <see cref="PathNames.Canonical"/> on the window's thread: as last resolved
    /// where the volume does not answer, else as given, which nothing keeps: no file or folder opens there meanwhile. Null where
    /// the caller may ask itself.</summary>
    private static string? Resolved(string full, Func<string, string> asks)
    {
        if (Of(full) is not { } volume)
        {
            return null;
        }
        // A drive a test takes for the volume keeps its letter, where the system names the folder it leads to.
        Func<string, string> ask = RemoteVolumes.StandIn is null ? asks : path => asks(path) is var named && Of(named) is null ? path : named;
        if (!OnWindow())
        {
            string found = ask(full);
            volume.Keep(full, found);
            return found;
        }
        // Resolved to itself, a path resolved to another before may be one the host, going, says is not there.
        string? known = volume.resolved.GetValueOrDefault(full);
        if (volume.TryAsk(() => ask(full) is var found && found == full && known is not null ? null : found, out string? told))
        {
            volume.Keep(full, told ?? full);
            return told ?? full;
        }
        return known ?? full;
    }

    /// <summary>Keeps what a path was resolved to, where that is another: one the volume, going, said was not there is itself.</summary>
    private void Keep(string full, string found)
    {
        if (string.Equals(full, found, StringComparison.Ordinal))
        {
            return;
        }
        if (resolved.Count >= Names)
        {
            resolved.Clear();
        }
        resolved[full] = found;
    }

    /// <summary>Asks on the volume's own thread for the window's, unless it is away or did not answer last time.</summary>
    private bool TryAsk<T>(Func<T> ask, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T answer)
    {
        Asker asking;
        lock (gate)
        {
            if (away || doubted)
            {
                answer = default;
                return false;
            }
            asking = asker ??= new Asker();
        }
        if (asking.TryAsk(() => Sure(ask), Waits.Of(AtOnce), out (bool Answered, T? Answer) told))
        {
            answer = told.Answer!;
            if (told.Answered)
            {
                return true;
            }
            Ask();
            return false;
        }
        answer = default;
        lock (gate)
        {
            // Its thread waits on in the system, and ends as that lets go of it.
            asker = null;
            doubted = true;
        }
        Ask();
        return false;
    }

    /// <summary>What the disk answers, a "not there" or nothing believed only where the volume answers after it; a stand-in's host
    /// that is away answers nothing.</summary>
    private (bool Answered, T? Answer) Sure<T>(Func<T> ask)
    {
        if (StandIn is not null && !Answered())
        {
            return (false, default);
        }
        try
        {
            T answer = ask();
            return EqualityComparer<T>.Default.Equals(answer, default) && !Answered() ? (false, default) : (true, answer);
        }
        catch (IOException)
        {
            if (Answered())
            {
                throw;
            }
            return (false, default);
        }
    }

    /// <summary>A thread that answers one question after another for the window's, until one is not answered in time or none
    /// has come for a while.</summary>
    private sealed class Asker
    {
        private static readonly TimeSpan Idle = TimeSpan.FromSeconds(30);

        private readonly Lock starting = new();
        private readonly SemaphoreSlim asked = new(0);
        private Action? question;
        private bool runs;
        private volatile bool left;

        public bool TryAsk<T>(Func<T> ask, TimeSpan limit, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T answer)
        {
            T? told = default;
            System.Runtime.ExceptionServices.ExceptionDispatchInfo? failed = null;
            // Not disposed where it is not answered in time, as its answer sets it whenever it comes.
            ManualResetEventSlim answered = new();
            Volatile.Write(ref question, () =>
            {
                try
                {
                    told = ask();
                }
                catch (Exception refused)
                {
                    failed = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(refused);
                }
                finally
                {
                    answered.Set();
                }
            });
            lock (starting)
            {
                asked.Release();
                if (!runs)
                {
                    runs = true;
                    UnawaitedWork.Observe(BackgroundWork.UnheldThread(Run));
                }
            }
            if (!answered.Wait(limit))
            {
                left = true;
                answer = default;
                return false;
            }
            answered.Dispose();
            failed?.Throw();
            answer = told!;
            return true;
        }

        private void Run()
        {
            while (!left)
            {
                if (asked.Wait(Idle))
                {
                    Interlocked.Exchange(ref question, null)?.Invoke();
                    continue;
                }
                lock (starting)
                {
                    if (asked.CurrentCount == 0)
                    {
                        runs = false;
                        return;
                    }
                }
            }
        }
    }

    /// <summary>Asks the volume now, waiting for its answer at most <see cref="Patience"/>; never on the window's thread.</summary>
    public bool Answers()
    {
        Question question = Ask();
        Blocking.Until(Ended(question));
        return AnsweredBy(question);
    }

    /// <summary><see cref="Answers"/>, awaited; from any thread.</summary>
    public async Task<bool> AnswersAsync()
    {
        Question question = Ask();
        await Ended(question).ConfigureAwait(false);
        return AnsweredBy(question);
    }

    private static Task Ended(Question question) => Task.WhenAny(question.Ended.Task, Task.Delay(Waits.Of(Patience)));

    /// <summary>What a question was answered, one not answered in time as a volume away.</summary>
    private bool AnsweredBy(Question question)
    {
        lock (gate)
        {
            if (question.Answer is { } answer)
            {
                return answer;
            }
            if (!GoneAway())
            {
                return false;
            }
        }
        Gone?.Invoke();
        return false;
    }

    /// <summary>Has the volumes worked on or away asked while it is held, as a window in front does: at once, and then
    /// <see cref="Every"/>; with none held none is asked.</summary>
    public static IDisposable Heed()
    {
        if (Interlocked.Increment(ref heeded) == 1)
        {
            foreach (RemoteVolume volume in Known.Values)
            {
                volume.AskAgain();
            }
        }
        return new Letting(() => Interlocked.Decrement(ref heeded));
    }

    /// <summary>What is let go of once.</summary>
    private sealed class Letting(Action letGo) : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                letGo();
            }
        }
    }

    /// <summary>Asks a volume a folder is open on, or one away for whoever waits to hear that it is back.</summary>
    private void AskAgain()
    {
        bool wanted;
        lock (gate)
        {
            wanted = worked > 0 || away && Back is not null;
        }
        if (wanted && Volatile.Read(ref heeded) > 0)
        {
            Ask();
        }
    }

    /// <summary>Asks the volume now, as something said that its host went, without waiting.</summary>
    public void Doubt() => Ask();

    /// <summary>The question under way, or one begun now.</summary>
    private Question Ask()
    {
        lock (gate)
        {
            if (asking is { } waiting)
            {
                return waiting;
            }
            Question question = asking = new Question();
            UnawaitedWork.Observe(BackgroundWork.UnheldThread(() => Take(question, Answered())));
            UnawaitedWork.Observe(TakeForAwayAsync(question));
            return question;
        }
    }

    /// <summary>Takes the volume for away once a question has waited its time, whoever waits on it.</summary>
    private async Task TakeForAwayAsync(Question question)
    {
        await Ended(question).ConfigureAwait(false);
        AnsweredBy(question);
    }

    private void Take(Question question, bool answer)
    {
        bool back;
        bool gone = false;
        lock (gate)
        {
            (question.Answer, asking) = (answer, null);
            back = answer && away;
            if (answer)
            {
                away = doubted = false;
                again.Change(worked > 0 ? Every : Timeout.InfiniteTimeSpan, worked > 0 ? Every : Timeout.InfiniteTimeSpan);
            }
            else
            {
                gone = GoneAway();
            }
        }
        question.Ended.SetResult();
        if (back)
        {
            Back?.Invoke();
        }
        else if (gone)
        {
            Gone?.Invoke();
        }
    }

    /// <summary>The volume does not answer: asked again from now on; whether it did until now. Under the gate.</summary>
    private bool GoneAway()
    {
        if (away)
        {
            return false;
        }
        away = true;
        again.Change(Every, Every);
        return true;
    }

    /// <summary>Whether the volume's top folder is told of, one the person may not read too. A share taken off this machine
    /// leaves the folder it was mounted on, which is no answer of its own.</summary>
    private bool Answered()
    {
        if (StandIn is { } answers)
        {
            return answers(root);
        }
        try
        {
            File.GetAttributes(root);
        }
        catch (UnauthorizedAccessException)
        {
            // Its host said no.
        }
        catch (IOException)
        {
            return false;
        }
        return OperatingSystem.IsWindows() || RemoteVolumes.IsMounted(root);
    }
}

/// <summary>A write refused as the share it goes to isn't answering: an IOException, so every writer's failure says it, its words
/// kept (<see cref="Why"/>).</summary>
public sealed class ShareAwayException(string share) : IOException(RemoteVolumeWords.NotAnswering(share).English), IWordedFailure
{
    public Words Why { get; } = RemoteVolumeWords.NotAnswering(share);
}
