using System.Collections.Concurrent;

namespace Passenger.Core;

/// <summary>A volume another machine holds that the IDE works on: whether its host answers now. A host that is away keeps who
/// asks it waiting for as long as the system tries it, and in between has every file said not to be there at once, so a "not
/// there" of such a volume counts only once the volume has answered after it (<see cref="Answers"/>). It is asked for its top
/// folder alone, on a thread of its own, one question at a time, as one may never come back; away, it is asked again
/// <see cref="Every"/> while a window is in front (<see cref="Heed"/>), and says as it is back.</summary>
public sealed class RemoteVolume
{
    /// <summary>How long the volume has to answer before it counts as away: one that is there does within milliseconds.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    /// <summary>How often a volume away is asked again.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    private static readonly ConcurrentDictionary<string, RemoteVolume> Known = new(PathNames.Comparer);

    /// <summary>How many windows in front there are to ask for.</summary>
    private static int heeded;

    private readonly Lock gate = new();
    private readonly string root;
    private readonly Timer again;

    /// <summary>The question under way, under the gate; null for none.</summary>
    private Question? asking;
    private bool away;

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

    /// <summary>The volume, away, has answered; raised on any thread.</summary>
    public event Action? Back;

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
            GoneAway();
        }
        return false;
    }

    /// <summary>Has the volumes that are away asked again while it is held, as a window in front does: at once, and then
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
        return new Heeding();
    }

    private sealed class Heeding : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                Interlocked.Decrement(ref heeded);
            }
        }
    }

    /// <summary>Asks a volume away once more, for whoever waits to hear that it is back.</summary>
    private void AskAgain()
    {
        if (IsAway && Back is not null && Volatile.Read(ref heeded) > 0)
        {
            Ask();
        }
    }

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
            return question;
        }
    }

    private void Take(Question question, bool answer)
    {
        bool back;
        lock (gate)
        {
            (question.Answer, asking) = (answer, null);
            back = answer && away;
            if (answer)
            {
                away = false;
                again.Change(Timeout.Infinite, Timeout.Infinite);
            }
            else
            {
                GoneAway();
            }
        }
        question.Ended.SetResult();
        if (back)
        {
            Back?.Invoke();
        }
    }

    /// <summary>The volume does not answer: asked again from now on, under the gate.</summary>
    private void GoneAway()
    {
        if (!away)
        {
            away = true;
            again.Change(Every, Every);
        }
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
