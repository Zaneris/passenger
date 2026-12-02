using Passenger.Debugger.Models.Response;

namespace Passenger.Debugger;

/// <summary>Step back debugging's calls: what a recording kept of each call's and return's moment, which the Timeline's view
/// of one method reads its rows, overview and trend from.</summary>
public partial class ManagedDebugger
{
    /// <summary>A kept moment's top rows (a call's arguments; a return's value first, then its call's arguments) and the frame
    /// its call was made from; null once let go.</summary>
    public (IReadOnlyList<VariableInfo> Rows, StackFrameInfo? Caller)? ValuesAt(int index) =>
        Find(index) is { } kept ? (kept.TopRows, kept.Callers.Count > 0 ? kept.Callers[0] : null) : null;
}
