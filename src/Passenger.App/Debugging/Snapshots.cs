using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>A snapshot point's capture as the folder keeps it, for its debug session and after it: what the debugger read
/// (<see cref="SnapshotEvent"/>), the point it is of, the program it was taken in, and its number among the folder's, from
/// one. Its frames and values read as a stop's do, each row's members by their reference among its own.</summary>
public sealed class TakenSnapshot(SnapshotEvent taken, Words point, string program, int number, DapMoment? moment = null)
{
    /// <summary>The recorded moment it is, where it is one of a recording's rather than a snapshot point's capture.</summary>
    public DapMoment? Moment { get; } = moment;

    public SnapshotEvent Taken { get; } = taken;

    /// <summary>The point it is of as the Breakpoints window names it ("Program.cs:12"), else the place of its top frame as
    /// the Debug window's rows name one, else its breakpoint by number.</summary>
    public Words Point { get; } = point;

    /// <summary>The program it was taken in, as its Debug tab names it.</summary>
    public string Program { get; } = program;

    public int Number { get; } = number;

    /// <summary>How long the program was held for it.</summary>
    public TimeSpan Paused => TimeSpan.FromMilliseconds(Taken.PausedMilliseconds);

    /// <summary>Its thread as the Debug window's threads name it.</summary>
    public DapThread Thread => new(Taken.ThreadId, Taken.ThreadName ?? string.Empty) { NameWords = Taken.ThreadNameWords };

    /// <summary>Its frames, its thread's from the top.</summary>
    public IReadOnlyList<DapStackFrame> Frames => [.. Taken.Frames.Select(f => f.Frame)];

    /// <summary>The frame shown first: a recorded moment's step's own (<see cref="Chosen"/>), else the top one with a source,
    /// else the top one.</summary>
    public DapStackFrame? Top => Chosen > 0 && Chosen < Taken.Frames.Count ? Taken.Frames[Chosen].Frame
        : Frames.FirstOrDefault(f => f.Source?.Path is not null) ?? Frames.FirstOrDefault();

    /// <summary>Which of a recorded moment's frames a step through the recording stands at: 0 its own, 1 the one its call was
    /// made from, at the line making it.</summary>
    public int Chosen { get; init; }

    /// <summary>What a step through the recording says of where it stands, after its words; null for nothing more.</summary>
    public Words? Note { get; init; }

    /// <summary>For a recorded return, the call it returned from, whose arguments its words name; null where it is not read.</summary>
    public DapMoment? Call { get; init; }

    /// <summary>A frame's values as a past stop shows them: those read with it, after them at the line a step stands at in a
    /// caller what the call made there returned, as a step over a call shows it.</summary>
    public IReadOnlyList<DapVariable> ShownValues(DapStackFrame frame)
    {
        IReadOnlyList<DapVariable> rows = LocalsOf(frame);
        bool stepped = Chosen > 0 && Chosen < Taken.Frames.Count && Taken.Frames[Chosen].Frame.Id == frame.Id;
        return stepped && KeptReturned && LocalsOf(Taken.Frames[0].Frame) is [var returned, ..] ? [returned, .. rows] : rows;
    }

    /// <summary>Whether it is a recorded return whose value was read, its own frame's first row.</summary>
    public bool KeptReturned => Moment is { Kind: DapMomentKinds.Return } moment && moment.Said.Key == nameof(DebuggerWords.MomentReturnedValue);

    /// <summary>What its point reads at each snapshot (its Also read), each as its row says it, its value cut as a line's is
    /// ("total * 10 = 30 · seen.Count = 2"); empty for a point that reads nothing more.</summary>
    public string ReadSaid => string.Join(" · ", Taken.Asked.Select(v => $"{v.Name} = {InlineValues.Cut(v.ValueWords?.Said.Shown ?? v.Value)}"));

    /// <summary>The rows a reference names: a frame's locals, a row's members.</summary>
    public IReadOnlyList<DapVariable> Values(int reference) => Taken.Values.TryGetValue(reference, out IReadOnlyList<DapVariable>? rows) ? rows : [];

    /// <summary>A frame's locals as they were read, none where they were not.</summary>
    public IReadOnlyList<DapVariable> LocalsOf(DapStackFrame frame) =>
        Taken.Frames.FirstOrDefault(f => f.Frame.Id == frame.Id) is { Locals: > 0 } read ? Values(read.Locals) : [];

    /// <summary>How many moments the program had recorded, where it is a recorded moment and that was read.</summary>
    public int? Recorded { get; init; }

    /// <summary>When the program stopped, on its own clock as its moments' (<see cref="TimelineResponse.Stopped"/>), where
    /// that was read.</summary>
    public double? Stopped { get; init; }

    /// <summary>The thread the program stopped on, where it is a recorded moment.</summary>
    public int? StopThread { get; init; }

    /// <summary>What it is, plainly. A snapshot: when it was taken and how long the program was held for it ("Snapshot 3 of
    /// Program.cs:12, taken at 14:02:11.532 on Main Thread. The program was held 1.3 ms."). A recorded moment: its number of
    /// those recorded, what happened and how long before the stop, its thread only where the stop's is another ("Moment 54
    /// of 54 · PriceAsync() returned 24.50 · 600 ms before the stop").</summary>
    public Words Said => Moment is { } recorded ? Note is { } note ? DebuggingWords.MomentNoted(MomentSaid(recorded), note) : MomentSaid(recorded)
        : DebuggingWords.SnapshotSaid(number: Numbers.Words(Number), point: Point, time: Time, thread: ThreadWords, paused: Durations.Words(Paused));

    private Words MomentSaid(DapMoment recorded)
    {
        string kind = recorded.Kind == DapMomentKinds.Call ? recorded.Kind : "other";
        // A return named by its call's arguments, so returns of one method at one line tell apart.
        Words what = Call is { } call && KeptReturned && LocalsOf(Taken.Frames[0].Frame) is [var returned, ..]
            ? DebuggerWords.MomentReturnedValue(call.Said.Said, InlineValues.Cut(returned.Value)) : recorded.Said.Said;
        Words said = Recorded is int all
            ? DebuggingWords.MomentOf(kind: kind, index: Numbers.Words(recorded.Index), recorded: Numbers.Words(all), what: what)
            : DebuggingWords.MomentNumbered(kind: kind, index: Numbers.Words(recorded.Index), what: what);
        if (Stopped is double stopped)
        {
            said = DebuggingWords.MomentBeforeStop(said, Durations.Words(recorded.Before(stopped)));
        }
        return StopThread is int stop && stop != recorded.ThreadId ? DebuggingWords.MomentOnThread(said, ThreadName) : said;
    }

    private Words ThreadWords => Taken.ThreadNameWords?.Said ?? (string.IsNullOrEmpty(Taken.ThreadName) ? DebuggingWords.ThreadNumbered(ThreadId) : Taken.ThreadName);

    private string ThreadId => Taken.ThreadId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Why a frame below its top shows no values: what it reads.</summary>
    public Words Unread(DapStackFrame frame) => Moment is not null ? DebuggingWords.RecordingReadsOwnFrame
        : frame.PresentationHint == FrameHints.Subtle ? DebuggingWords.SnapshotReadsUserCode : DebuggingWords.SnapshotReadsTopFrames;

    /// <summary>When it was taken, to the millisecond, by the machine's clock where Passenger runs.</summary>
    public Words Time => Moments.Words(Taken.At, MomentParts.ClockMilliseconds);

    /// <summary>Its thread as a person reads it.</summary>
    public Words ThreadName => Taken.ThreadNameWords is { } named ? DebuggingWords.ThreadNamed(named.Said, ThreadId)
        : string.IsNullOrEmpty(Taken.ThreadName) ? DebuggingWords.ThreadNumbered(ThreadId) : DebuggingWords.ThreadNamed(Taken.ThreadName, ThreadId);
}
