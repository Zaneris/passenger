using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>The frames a recording's hit reads: its thread's stack walked from the leaf only as far as the hit asks, where
/// the thread's chains, and a frame's caller, walk the whole stack and its native frames first, which held the program
/// for most of each recorded call's time.</summary>
public partial class ManagedDebugger
{
    /// <summary>The frames of the recording's hit being taken, read as far as it asked; null outside one, and for a hit read
    /// as any stop's frames are (<see cref="WalkedFrom"/>).</summary>
    private HitFrames? _hitFrames;

    /// <summary>How many hits a recording took from their walks, and how many frames those walks read.</summary>
    private (int Hits, int Frames) _walked;

    /// <summary>A hit's thread's frames from its leaf, each read once the hit asks past the one before; a native frame
    /// ends the run of managed frames, as it ends a chain, so the last managed frame before it has no caller.</summary>
    private sealed class HitFrames(int threadId, ICorDebugStackWalk walk, ICorDebugILFrame leaf)
    {
        private readonly List<ICorDebugFrame> _read = [leaf];
        private bool _ended;

        public int ThreadId => threadId;

        public ICorDebugILFrame Leaf => leaf;

        /// <summary>How many frames it has read.</summary>
        public int Count => _read.Count;

        /// <summary>Whether the frame is one this walk read, whose caller it reads.</summary>
        public bool Read(ICorDebugFrame frame) => _read.Contains(frame, ReferenceEqualityComparer.Instance);

        /// <summary>The frame that called one this walk read, null where its run of managed frames ends.</summary>
        public ICorDebugFrame? CallerOf(ICorDebugFrame frame)
        {
            int at = _read.FindIndex(read => ReferenceEquals(read, frame));
            while (_read.Count <= at + 1 && !_ended)
            {
                if (walk.TryNext() is not Cor.S_OK || walk.TryGetFrame(out ICorDebugFrame? next) is not Cor.S_OK || next is null)
                {
                    _ended = true;
                    break;
                }
                _read.Add(next);
            }
            return at + 1 < _read.Count ? _read[at + 1] : null;
        }
    }

    /// <summary>The frames of a recording's hit on <paramref name="thread"/>, walked from its leaf; null where its frames
    /// are read as any stop's: through the relay, where an evaluation left running stands above the stop, where a step
    /// stopped in hidden code, and where the leaf is no frame of the user's code shown.</summary>
    private HitFrames? WalkedFrom(ICorDebugThread thread)
    {
        if (_throughRelay || EvalStatus.Abandoned.ContainsKey(thread.Id) || _steppedIntoHidden == thread.Id || thread is not ICorDebugThread3 walking)
        {
            return null;
        }
        try
        {
            return walking.TryCreateStackWalk(out ICorDebugStackWalk? walk) is Cor.S_OK && walk is not null
                && walk.TryGetFrame(out ICorDebugFrame? leaf) is Cor.S_OK && leaf is ICorDebugILFrame code && !IsHiddenFrame(code)
                ? new HitFrames(thread.Id, walk, code)
                : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"The stack of thread {thread.Id} is read whole: {error.Message}");
            return null;
        }
    }

    /// <summary>The frame a recording's hit stands in: its walk's leaf, else the thread's top frame as a stop reads it.</summary>
    private ICorDebugFrame? HitTop(ICorDebugThread thread) => _hitFrames is { } hit && hit.ThreadId == thread.Id ? hit.Leaf : TopFrame(thread);

    /// <summary>The frame that called <paramref name="frame"/>: from the hit's walk where it read the frame, else as the
    /// frame's chain says; null for none.</summary>
    private ICorDebugFrame? CallerOf(ICorDebugFrame frame)
    {
        if (_hitFrames is { } hit && hit.Read(frame))
        {
            return hit.CallerOf(frame);
        }
        return frame.TryGetCaller(out ICorDebugFrame? up) is Cor.S_OK ? up : null;
    }
}
