namespace Passenger.Dap;

/// <summary>How far a step through a recording goes: to the moment beside the one shown (Into), past a call's inside to the
/// nearest moment at the depth shown or shallower (Over), or out of the call holding the moment shown, back to that call or
/// forward past its end (Out).</summary>
public enum MomentStep
{
    Into,
    Over,
    Out,
}

/// <summary>Steps through a thread's recorded moments, oldest first, as its timeline nests them (<see cref="DapMoment.Depth"/>):
/// a call and its return at the call's depth, what ran inside it deeper. A place is a moment's index in the list, its count
/// for the live stop one step past the newest, which stands at the depth its timeline says (<see cref="TimelineResponse.StopDepth"/>).</summary>
public static class MomentSteps
{
    /// <summary>Where a step back from <paramref name="from"/>, standing at <paramref name="depth"/>, goes; null where the
    /// recording keeps nothing it goes to: no moment before, none at the depth or shallower, or no call holding it.</summary>
    public static int? Back(IReadOnlyList<DapMoment> moments, int from, int depth, MomentStep step)
    {
        for (int at = Math.Min(from, moments.Count) - 1; at >= 0; at--)
        {
            DapMoment moment = moments[at];
            if (step == MomentStep.Into || (step == MomentStep.Over && moment.Depth <= depth))
            {
                return at;
            }
            // The first moment shallower than the one shown is the call holding it, unless that call was let go.
            if (step == MomentStep.Out && moment.Depth < depth)
            {
                return moment.Kind == DapMomentKinds.Call ? at : null;
            }
        }
        return null;
    }

    /// <summary>Where the exception a thread stopped on was thrown, and the call it was thrown in, among the thread's moments:
    /// the newest throw, unless a catch came after it (the exception stopped on was then thrown where nothing records), and
    /// the call a step back out of it goes to; null where no throw of it is recorded.</summary>
    public static (int Thrown, int? Call)? Throw(IReadOnlyList<DapMoment> moments)
    {
        for (int at = moments.Count - 1; at >= 0; at--)
        {
            switch (moments[at].Kind)
            {
                case DapMomentKinds.Caught:
                    return null;
                case DapMomentKinds.Thrown:
                    return (at, Back(moments, at, moments[at].Depth, MomentStep.Out));
            }
        }
        return null;
    }

    /// <summary>Where a step forward from <paramref name="from"/>, standing at <paramref name="depth"/>, goes: the live stop
    /// (the moments' count) where no moment after it is one it goes to.</summary>
    public static int Forward(IReadOnlyList<DapMoment> moments, int from, int depth, MomentStep step)
    {
        for (int at = from + 1; at < moments.Count; at++)
        {
            if (step == MomentStep.Into || (step == MomentStep.Over ? moments[at].Depth <= depth : moments[at].Depth < depth))
            {
                return at;
            }
        }
        return moments.Count;
    }
}
