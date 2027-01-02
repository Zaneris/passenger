using System.Diagnostics;
using System.Globalization;
using Passenger.Core;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>Breakpoints in a loop the recorder laid twice (<see cref="RecorderLayout.States.LoopsTwice"/>), once handing over
/// what it reads and once as it was. The runtime binds a breakpoint in the first of the two alone, so a method that holds one is
/// pinned to that: each of its loops goes over to it at its head. A call that runs in the other as the breakpoint is set, or
/// comes back into it from one it made, meets the breakpoint before: one is set for it in its machine code, by the call's own
/// frame, as each instantiation of a generic method has code of its own.</summary>
public partial class ManagedDebugger
{
    /// <summary>The program held to set breakpoints in the calls it runs, from the first of them that needs it: one method's calls
    /// are read on the threads that run it alone, each thread's once for all that one request sets.</summary>
    private sealed class CopiesHold(ManagedDebugger debugger) : IDisposable
    {
        private readonly List<(ModuleInfo Module, int Token, ICorDebugCode Code)> _running = [];
        private readonly HashSet<uint> _read = [];
        private bool _held;
        private bool _ran;
        private long _since;

        /// <summary>The machine code of the method planned at <paramref name="plan"/> that the calls running now have, the
        /// program held from here on; none, with nothing held, where no call of it runs.</summary>
        public IEnumerable<ICorDebugCode> CodeOf(ModuleInfo module, int token, long plan)
        {
            // By now each thread has seen the pin written before, or its call is told by its slot.
            Thread.Sleep(1);
            if (debugger._process is not { } process || RecorderSlots.Running(debugger._recorder!, plan) is not { Count: > 0 } threads || !Hold(process))
            {
                return [];
            }
            HashSet<ulong> seen = [];
            foreach (uint id in threads.Where(_read.Add))
            {
                if (debugger._threads.GetValueOrDefault((int)id)?.Thread is not { } thread)
                {
                    continue;
                }
                foreach (ICorDebugFrame frame in debugger.EnumerateFramesForThread(thread))
                {
                    if (frame is ICorDebugILFrame il && frame is ICorDebugNativeFrame native && debugger.FindModule(il.Function.Module) is { } of
                        && debugger.PlanLaidTwice(of, il.Function.Token) is not null && native.TryGetCode(out ICorDebugCode? code) is Cor.S_OK && code is not null)
                    {
                        _running.Add((of, il.Function.Token, code));
                    }
                }
            }
            return [.. _running.Where(each => each.Token == token && ReferenceEquals(each.Module, module)).Select(each => each.Code)
                .Where(code => code.TryGetAddress(out CORDB_ADDRESS address) is Cor.S_OK && seen.Add(address.Value))];
        }

        private bool Hold(ICorDebugProcess process)
        {
            if (!_held)
            {
                _ran = process.TryIsRunning(out bool running) is Cor.S_OK && running;
                _since = Stopwatch.GetTimestamp();
                _held = !_ran || debugger.TryStopProgram(process) is Cor.S_OK;
            }
            return _held;
        }

        public void Dispose()
        {
            debugger._copiesHold = null;
            if (_held && _ran && debugger._process is { } process)
            {
                debugger.TryContinueProgram(process);
                debugger._logger?.Invoke($"Held {Durations.Said(Stopwatch.GetElapsedTime(_since))} to set breakpoints, {Plural.Of(_read.Count, "thread")} running a loop laid twice read");
            }
        }
    }

    private CopiesHold? _copiesHold;

    /// <summary>Sets the breakpoints of one request in the calls running with one hold of the program for them all.</summary>
    private CopiesHold? HoldForCopies() => _copiesHold is null ? _copiesHold = new CopiesHold(this) : null;

    /// <summary>Has a breakpoint bound at <paramref name="offset"/> of a method stop the program in either copy of its loops.</summary>
    private void FollowIntoCopies(BreakpointManager.BreakpointInfo bp, ModuleInfo module, int token, int offset, ModuleMetadataReader.ResolvedBreakpoint source)
    {
        foreach (ICorDebugFunctionBreakpoint beside in SetInCopies(module, token, offset))
        {
            bp.Bindings.Add(new BreakpointManager.BreakpointBinding(beside, token, source, module));
        }
    }

    /// <summary>Pins a method's loops to the copy the runtime binds breakpoints in, and sets one at <paramref name="offset"/> of its IL
    /// in the other copy for each call running now; none for a method whose loops are laid once, or not compiled yet.</summary>
    internal IReadOnlyList<ICorDebugFunctionBreakpoint> SetInCopies(ModuleInfo module, int token, int offset)
    {
        if (!Pin(module, token) || PlanLaidTwice(module, token) is not { } plan)
        {
            return [];
        }
        List<ICorDebugFunctionBreakpoint> set = [];
        using CopiesHold? own = HoldForCopies();
        try
        {
            foreach (ICorDebugCode code in _copiesHold!.CodeOf(module, token, plan))
            {
                foreach (int at in OtherPlaces(code, offset))
                {
                    ICorDebugFunctionBreakpoint beside = code.CreateBreakpoint(at);
                    beside.Activate(true);
                    set.Add(beside);
                }
            }
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"A breakpoint was not set in every copy of its loop that runs: {error.Message}");
        }
        return set;
    }

    /// <summary>Has a method's loops run in the copy the runtime binds breakpoints in; false where no recorder lays loops twice.
    /// Said before it is asked whether the method is compiled, so one compiled meanwhile runs so from its start; and for a stop
    /// at a method's start alone, which only calls still to come meet.</summary>
    private bool Pin(ModuleInfo module, int token)
    {
        if (PlanOf(module, token) is not { } plan)
        {
            return false;
        }
        _recorder!.Write8(plan + RecorderLayout.Plan.Pinned, 1);
        Interlocked.MemoryBarrier();
        return true;
    }

    /// <summary>A method no breakpoint is in any more lets its loops run in whichever copy the recorder wants.</summary>
    private void Unpin(IEnumerable<BreakpointManager.BreakpointBinding> gone)
    {
        foreach ((ModuleInfo module, int token) in gone.Select(binding => (binding.Module, binding.MethodToken)).Distinct())
        {
            if (PlanOf(module, token) is { } plan
                && !_breakpointManager.GetAllBreakpoints().Any(bp => bp.Bindings.Any(binding => binding.MethodToken == token && ReferenceEquals(binding.Module, module))))
            {
                _recorder!.Write8(plan + RecorderLayout.Plan.Pinned, 0);
            }
        }
    }

    /// <summary>Whether the recorder moved a method's IL as it was compiled.</summary>
    private bool Moved(ModuleInfo module, int token) => Planned(module, token) is { } plan && FlagsOf(plan).HasFlag(RecorderLayout.PlanFlags.Moved);

    /// <summary>Has the recorder leave the code an update gave methods as it is, which is compiled once the program goes on.</summary>
    private void LeaveCodeOf(ModuleInfo module, IReadOnlyList<int> methods)
    {
        foreach (long plan in methods.Select(method => Planned(module, method)).OfType<long>())
        {
            RecorderLayout.PlanFlags left = FlagsOf(plan) & ~(RecorderLayout.PlanFlags.Moved | RecorderLayout.PlanFlags.LoopsTwice) | RecorderLayout.PlanFlags.Untold;
            _recorder!.Write8(plan + RecorderLayout.Plan.Flags, (byte)left);
        }
    }

    /// <summary>Whether a method is one line with no local, which the recorder leaves as it is.</summary>
    private bool IsOneLine(ModuleInfo module, int token) => Planned(module, token) is { } plan && !FlagsOf(plan).HasFlag(RecorderLayout.PlanFlags.Moved)
        && _recorder!.Read8(plan + RecorderLayout.Plan.Wanted) == (byte)RecorderLayout.Told.Nothing;

    private RecorderLayout.PlanFlags FlagsOf(long plan) => (RecorderLayout.PlanFlags)_recorder!.Read8(plan + RecorderLayout.Plan.Flags);

    /// <summary>Where the plan of a recorded method lies; null where the recorder lays no loop twice.</summary>
    private long? PlanOf(ModuleInfo module, int token) => _recorder is { } region && (region.State & RecorderLayout.States.LoopsTwice) != 0 ? Planned(module, token) : null;

    private long? Planned(ModuleInfo module, int token) => _recorder is { } region
        && _plannedModules.FirstOrDefault(planned => ReferenceEquals(planned.Value, module)) is { Value: not null } entry ? RecorderPlans.PlanOf(region, entry.Key, token) : null;

    /// <summary><see cref="PlanOf"/> of a method compiled with a loop laid twice.</summary>
    private long? PlanLaidTwice(ModuleInfo module, int token) =>
        PlanOf(module, token) is { } plan && FlagsOf(plan).HasFlag(RecorderLayout.PlanFlags.LoopsTwice) ? plan : null;

    /// <summary>What the map gives the start of a function's machine code for its IL's offset (CorDebugIlToNativeMappingTypes.PROLOG).</summary>
    private const uint Prolog = unchecked((uint)-2);

    /// <summary>The machine code's places for an offset of the IL but those the runtime binds its breakpoint at: the first in the method's own
    /// code and in each handler's, a function of its own that a loop round it lays twice too, and that begins with a prolog in the map.</summary>
    private static IEnumerable<int> OtherPlaces(ICorDebugCode code, int offset)
    {
        if (code.TryGetILToNativeMapping(0, out uint count, null) is not Cor.S_OK || count == 0)
        {
            return [];
        }
        COR_DEBUG_IL_TO_NATIVE_MAP[] map = new COR_DEBUG_IL_TO_NATIVE_MAP[count];
        if (code.TryGetILToNativeMapping(count, out count, map) is not Cor.S_OK)
        {
            return [];
        }
        List<int> others = [];
        bool bound = false;
        foreach (COR_DEBUG_IL_TO_NATIVE_MAP each in map.OrderBy(each => each.nativeStartOffset))
        {
            if (each.ilOffset == Prolog)
            {
                bound = false;
            }
            else if (each.ilOffset == (uint)offset)
            {
                if (bound)
                {
                    others.Add((int)each.nativeStartOffset);
                }
                bound = true;
            }
        }
        return others;
    }
}
