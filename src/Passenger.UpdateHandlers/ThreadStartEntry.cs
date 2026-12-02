using System.Reflection;

namespace Passenger.UpdateHandlers;

/// <summary>Makes the entry the runtime starts each new thread through (Thread.StartCallback's precode) anywhere but first in
/// a page of precodes, before the program starts a thread. A debugger traces that entry as every thread starts, and the
/// runtime reads the bytes just before it as it does, which ends the program where nothing is committed before the page;
/// recording compiles every method (enter and leave hooks keep ReadyToRun code out), which moves where the entry falls. Held
/// to .NET 9 and 10 (<see cref="Wire.PlacedOn"/>), which make the entry as the first thread starts and trace the call through
/// it (8 makes it as it starts, 11 calls it unmanaged), and to finding the precodes laid out as on those as it runs: it makes
/// two or three of its own just before the entry, which the program would make a moment later. Its name and its method's are
/// <see cref="Wire.Placer"/>'s and <see cref="Wire.Place"/>'s.</summary>
internal static class ThreadStartEntry
{
    /// <summary>The least size of the runtime's pages of precodes, the system's page where that is larger.</summary>
    private const int LeastPage = 16 * 1024;

    /// <summary>The most a precode takes, past which two made in turn are not laid out as read here.</summary>
    private const int MostStep = 64;

    /// <summary>Asks the addresses of two methods below, each made then as a precode after the one before; where the next
    /// would open a page, a third's opens it first; then the thread start's, made next.</summary>
    public static void Place()
    {
        if (!Wire.PlacedOn.Contains(Environment.Version.Major)
            || typeof(Thread).GetMethod("StartCallback", BindingFlags.NonPublic | BindingFlags.Instance) is not { } start)
        {
            return;
        }
        RuntimeMethodHandle entry = start.MethodHandle;
        RuntimeMethodHandle first = Pad(nameof(Pad0));
        RuntimeMethodHandle second = Pad(nameof(Pad1));
        RuntimeMethodHandle third = Pad(nameof(Pad2));
        nint page = Math.Max(LeastPage, Environment.SystemPageSize);
        nint made = first.GetFunctionPointer();
        nint next = second.GetFunctionPointer();
        // The second opened a page, which the entry goes on in.
        if ((next & (page - 1)) != 0)
        {
            nint step = next - made;
            if (step <= 0 || step > MostStep || (next & ~(page - 1)) != (made & ~(page - 1)))
            {
                return;
            }
            if (next + 2 * step > (next & ~(page - 1)) + page)
            {
                third.GetFunctionPointer();
            }
        }
        entry.GetFunctionPointer();
    }

    private static RuntimeMethodHandle Pad(string name) => typeof(ThreadStartEntry).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!.MethodHandle;

    private static int Pad0() => 0;

    private static int Pad1() => 1;

    private static int Pad2() => 2;
}
