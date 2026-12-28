namespace Passenger.Debugger.Models.Response;

/// <summary>What a moment of a recording is: a call of the user's code entered, its arguments read, or one returning, its
/// value read in its caller; an exception thrown in the user's code (or reaching it), or caught there; or one of the
/// person's breakpoints passed by, its frame's values read.</summary>
public enum MomentKind
{
    Call,
    Return,
    Thrown,
    Caught,
    Passed,
}

/// <summary>A moment a recording kept, as its timeline lists it: its number in the session's recording, from one; what it
/// is, on which thread and when; the method's frame where it stood (a call at its first line, a return at its last); how
/// many recorded calls it ran inside; and what happened, in words ("Add(2, 3)", "Add() returned 5").</summary>
public sealed record RecordedMoment(int Index, MomentKind Kind, int ThreadId, MomentTime At, StackFrameInfo Place, int Depth, Core.Words Said)
{
    /// <summary>For a call or its return, the line of its caller's frame the call was made at; null where no caller was kept.</summary>
    public int? CalledAt { get; init; }

    /// <summary>For an exception a catch took thrown again (its throw;), the number of the moment it was first thrown at; null
    /// for any other moment.</summary>
    public int? FirstThrown { get; init; }
}

/// <summary>When a moment was: by the wall clock; on the program's own clock, the time it ran from its recorder's load, the
/// time the debugger held it left out (a stop, a condition's or a tracepoint's hit, an evaluation); and that time held, so
/// two moments' difference in <see cref="Ran"/> is the time the program ran between them, in <see cref="Held"/> the time the
/// debugger held it.</summary>
public readonly record struct MomentTime(DateTimeOffset Wall, TimeSpan Ran, TimeSpan Held);

/// <summary>A recording's timeline on a thread: whether the session records now, its moments oldest first, how many older
/// ones it let go to keep within its bounds (<see cref="MostMoments"/>, <see cref="MostBytes"/> of values), how many it
/// recorded in all, and how many recorded calls the stopped thread stands in, the depth a moment kept where it stands would
/// have.</summary>
public sealed record RecordedTimeline(bool Recording, IReadOnlyList<RecordedMoment> Moments, int Dropped, int Recorded, int MostMoments, long MostBytes, int StopDepth)
{
    /// <summary>When the program stopped, as its moments' <see cref="MomentTime.Ran"/> says a time; null where it stands
    /// stopped for nothing the debugger heard, or records nothing.</summary>
    public MomentTime? Stopped { get; init; }

    /// <summary>What the program left unrecorded since it started: calls past each method's limit, deeper calls, and the calls
    /// of methods the recorder had no room to follow.</summary>
    public RecordedLeftOut LeftOut { get; init; } = new(0, 0, null, 0, 0);

    /// <summary>Why a program started to record records none of its calls; null where it records, or was not started to.</summary>
    public Core.Words? Unrecorded { get; init; }
}

/// <summary>The calls a recording left out: <see cref="PastLimit"/> past the limit of <see cref="CallsASecond"/> a method records
/// a second (0 for none), most of them <see cref="Most"/>'s, <see cref="Deeper"/> deeper than the <see cref="Depth"/> a thread's
/// are followed, one inside another, and every call of <see cref="Unhooked"/> methods past the <see cref="MostMethods"/> it follows.</summary>
public sealed record RecordedLeftOut(long PastLimit, int CallsASecond, string? Most, long Deeper, int Depth, long Unhooked = 0, int MostMethods = 0);

/// <summary>When Did This Change?'s answer: the moment to go to (none where the recording can't tell), and what is said there, or
/// why it can't.</summary>
public sealed record ChangeFound(RecordedMoment? Place, Core.Words Said);
